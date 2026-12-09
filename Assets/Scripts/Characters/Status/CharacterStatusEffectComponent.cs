using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Characters.Stats;
using Game.Items;

namespace Game.Characters.Status
{
    [DisallowMultipleComponent]
    public sealed class CharacterStatusEffectComponent : CharacterComponentBase
    {
        internal const float Epsilon = 1e-5f;

        private const int SlotCount = 4;

        private const int MaxModifiers = 32;

        private const int NoModifierSlot = -2;

        private const int StatusMovementKey = -128;

        private const float MaxDuration = 600f;

        private const float Q = StatusEffectConfig.Q;

        [Header("异常配置")]
        [SerializeField] private StatusEffectConfig _config;

        private readonly Slot[] _slots = new Slot[SlotCount];

        private readonly TimedModifier[] _modifiers = new TimedModifier[MaxModifiers + 2];

        private int _modifierCount;

        private int _changedSlots;

        public event Action<StatusSnapshot> StatusChanged;

        public float TimeScaleMulti
        {
            get
            {
                float slowDown = Owner.Stats.GetStat(StatType.SlowDown);
                return IsFrozen ? Epsilon : Mathf.Max(Epsilon, 1f - slowDown * 0.01f);
            }
        }

        public bool IsFrozen => _slots[(int)DamageBuildupType.Frost].Active;

        internal double NextModifierExpiry
        {
            get
            {
                double next = double.PositiveInfinity;
                for (int i = 0; i < _modifierCount; i++)
                {
                    next = Math.Min(next, _modifiers[i].Remaining);
                }

                return next;
            }
        }

        protected override void OnInitialize()
        {
            if (_config == null || _config.FrostGrace == null || _config.InfectionFlammable == null || Owner.Stats == null)
            {
                throw new InvalidOperationException("异常组件需要状态配置、两项内置修饰器和角色属性。");
            }

            Owner.Stats.MarkDirty();
        }

        public override void ResetComponent()
        {
            Array.Clear(_modifiers, 0, _modifierCount);
            _modifierCount = 0;
            ClearSlots();
            Owner.Movement.RemoveSpeedMultiplier(StatusMovementKey);
            Owner.Stats.MarkDirty();
        }

        public StatusSnapshot GetStatus(DamageBuildupType type)
        {
            Owner.Stats.RebuildIfDirty();
            return Snapshot((int)type);
        }

        internal bool IsActive(DamageBuildupType type) => GetStatus(type).Active;

        internal float ApplyBuildup(DamageBuildupType type, float amount, in DamageRequest source)
        {
            if (!Owner.IsAlive || !(amount > 0f) || !float.IsFinite(amount))
            {
                return 0f;
            }

            Owner.Stats.RebuildIfDirty();
            int index = (int)type;
            ref Slot slot = ref _slots[index];
            if (!(slot.Threshold > 0f) || (slot.Active && _config.GetProfile(type).IgnoreWhenActive))
            {
                return 0f;
            }

            double before = slot.Level;
            double after = Math.Min(slot.Threshold, before + amount);
            slot.Level = (float)after >= slot.Threshold ? slot.Threshold : after;
            float added = (float)(slot.Level - before);
            if (added > 0f)
            {
                slot.Source = source;
                slot.SinceLastAdd = 0d;
                MarkSlotChanged(index, type == DamageBuildupType.Infection);
                if (!slot.Active && slot.Level >= slot.Threshold)
                {
                    Activate(index, ref slot);
                }

                CommitChanges();
            }

            return Mathf.Max(0f, added);
        }

        internal bool CanApply(ModifierDefinition definition, ItemId sourceItem)
        {
            if (!Owner.IsAlive || definition == null || !(definition.Duration > 0f) || !float.IsFinite(definition.Duration))
            {
                return false;
            }

            if (definition.Group == ModifierExclusiveGroup.WeaponOil
                && (sourceItem is not (ItemId.Sword or ItemId.Greatsword) || CurrentWeapon() != sourceItem))
            {
                return false;
            }

            return FindModifierSlot(definition, IsBuiltIn(definition) ? ItemId.None : sourceItem, out _) != NoModifierSlot;
        }

        internal bool TryApply(ModifierDefinition definition, ItemId sourceItem)
        {
            return CanApply(definition, sourceItem)
                && SetModifier(definition, IsBuiltIn(definition) ? ItemId.None : sourceItem, definition.Duration);
        }

        internal bool HasWeaponOil(ItemId sourceItem)
        {
            if (sourceItem is not (ItemId.Sword or ItemId.Greatsword) || CurrentWeapon() != sourceItem)
            {
                return false;
            }

            for (int i = 0; i < _modifierCount; i++)
            {
                if (_modifiers[i].Definition.Group == ModifierExclusiveGroup.WeaponOil)
                {
                    return _modifiers[i].SourceItem == sourceItem;
                }
            }

            return false;
        }

        internal void Tick(float simDt)
        {
            double remaining = simDt;
            double offset = 0d;
            while (remaining > 0d && Owner.IsAlive)
            {
                double step = Math.Min(remaining, NextModifierExpiry);
                Tick(step, (float)offset);
                remaining -= step;
                offset += step;
            }
        }

        internal void Tick(double simDt, float sampleOffset)
        {
            if (!(simDt > 0d) || !Owner.IsAlive)
            {
                return;
            }

            Owner.Stats.RebuildIfDirty();
            AdvanceModifiers(simDt);
            for (int i = 0; i < SlotCount; i++)
            {
                TickSlot(i, simDt, sampleOffset);
            }

            CommitChanges();
        }

        internal void ClearBuildup(DamageBuildupType type)
        {
            ClearSlot((int)type);
            CommitChanges();
        }

        internal void ApplyInfectionFlammable() => TryApply(_config.InfectionFlammable, ItemId.None);

        internal void ClearNegative()
        {
            ClearSlots();
            for (int i = _modifierCount - 1; i >= 0; i--)
            {
                ModifierDefinition definition = _modifiers[i].Definition;
                if (definition.IsNegative || definition == _config.FrostGrace)
                {
                    RemoveModifierAt(i);
                }
            }

            CommitChanges();
        }

        internal void OnOwnerDied()
        {
            ClearSlots();
            for (int i = _modifierCount - 1; i >= 0; i--)
            {
                if (_modifiers[i].Definition.RemoveOnDeath)
                {
                    RemoveModifierAt(i);
                }
            }

            Owner.Movement.RemoveSpeedMultiplier(StatusMovementKey);
            CommitChanges();
        }

        internal void AccumulateStats(StatValue[] values)
        {
            ItemId weapon = CurrentWeapon();
            for (int i = 0; i < _modifierCount; i++)
            {
                ref readonly TimedModifier modifier = ref _modifiers[i];
                if (modifier.Definition.Group == ModifierExclusiveGroup.WeaponOil && modifier.SourceItem != weapon)
                {
                    continue;
                }

                foreach (StatModification stat in modifier.Definition.Stats)
                {
                    values[(int)stat.Type] = values[(int)stat.Type].Add(in stat);
                }
            }

            if (IsFrozen)
            {
                AddStat(values, new StatModification(StatType.SlowDown, 100f, 0f, 0f));
                AddStat(values, new StatModification(StatType.ElementalDamageTaken, 0f, -32768 * Q, 0f));
                AddStat(values, new StatModification(StatType.StaggerTaken, 0f, 0f, -65536 * Q));
            }

            StatusSnapshot infection = Snapshot((int)DamageBuildupType.Infection);
            if (infection.Level > 0f)
            {
                float healing = infection.Active ? -32768 * Q : Mathf.Lerp(-3276 * Q, -19660 * Q, infection.Normalized);
                AddStat(values, new StatModification(StatType.Healing, 0f, healing, 0f));
            }
        }

        internal void ReconcileThresholds(float expectedHealth, in StatValue coefficient)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                ref Slot slot = ref _slots[i];
                float baseValue = _config.GetProfile((DamageBuildupType)i).Coefficient;
                float threshold = expectedHealth * new StatValue(baseValue, 1f, 1f).Add(coefficient).Final;
                if (slot.Threshold == threshold)
                {
                    continue;
                }

                slot.Threshold = threshold;
                MarkSlotChanged(i, i == (int)DamageBuildupType.Infection && slot.Level > 0d);
                if (!(threshold > 0f))
                {
                    ClearSlot(i);
                }
                else if (slot.Level >= threshold)
                {
                    slot.Level = threshold;
                    if (!slot.Active)
                    {
                        Activate(i, ref slot);
                    }
                }
            }
        }

        internal void SyncMovementRate()
        {
            float rate = Owner.IsAlive ? TimeScaleMulti : 1f;
            if (rate == 1f)
            {
                Owner.Movement.RemoveSpeedMultiplier(StatusMovementKey);
            }
            else
            {
                Owner.Movement.SetSpeedMultiplier(StatusMovementKey, rate);
            }
        }

        internal void PublishCurrent()
        {
            Owner.Stats.RebuildIfDirty();
            SyncMovementRate();
            _changedSlots = (1 << SlotCount) - 1;
            PublishChanges();
        }

        internal void PublishChanges()
        {
            if (!Owner.IsInitialized || Owner.ResettingResources || _changedSlots == 0)
            {
                return;
            }

            int changed = _changedSlots;
            _changedSlots = 0;
            for (int i = 0; i < SlotCount; i++)
            {
                if ((changed & (1 << i)) != 0)
                {
                    StatusChanged?.Invoke(Snapshot(i));
                }
            }
        }

        private StatusSnapshot Snapshot(int index)
        {
            ref readonly Slot slot = ref _slots[index];
            return new StatusSnapshot((DamageBuildupType)index, (float)slot.Level, slot.Threshold, slot.Active, (float)slot.SinceLastAdd);
        }

        private ItemId CurrentWeapon() => Owner.Equipment?.SelectedRightId ?? ItemId.None;

        private bool SetModifier(ModifierDefinition definition, ItemId item, double duration)
        {
            int index = FindModifierSlot(definition, item, out bool refresh);
            if (index == NoModifierSlot)
            {
                return false;
            }

            if (refresh)
            {
                ref TimedModifier modifier = ref _modifiers[index];
                if (definition.Stacking == ModifierDefinition.DurationStacking.AddDuration)
                {
                    duration += modifier.Remaining;
                }

                if (modifier.Definition != definition)
                {
                    Owner.Stats.MarkDirty();
                }

                modifier = new TimedModifier(definition, item, Math.Min(MaxDuration, duration));
                return true;
            }

            if (index >= 0)
            {
                RemoveModifierAt(index);
            }

            InsertModifier(definition, item, Math.Min(MaxDuration, duration));
            return true;
        }

        private int FindModifierSlot(ModifierDefinition definition, ItemId item, out bool refresh)
        {
            int exclusive = -1;
            int ordinaryCount = 0;
            refresh = false;
            for (int i = 0; i < _modifierCount; i++)
            {
                ref readonly TimedModifier modifier = ref _modifiers[i];
                if (modifier.Definition.StableId == definition.StableId && modifier.SourceItem == item)
                {
                    refresh = true;
                    return i;
                }

                if (definition.Group != ModifierExclusiveGroup.None && modifier.Definition.Group == definition.Group)
                {
                    exclusive = i;
                }

                ordinaryCount += IsBuiltIn(modifier.Definition) ? 0 : 1;
            }

            if (exclusive < 0 && (_modifierCount == _modifiers.Length
                || (!IsBuiltIn(definition) && ordinaryCount == MaxModifiers)))
            {
                return NoModifierSlot;
            }

            return exclusive;
        }

        private bool IsBuiltIn(ModifierDefinition definition)
        {
            return definition == _config.FrostGrace || definition == _config.InfectionFlammable;
        }

        private void InsertModifier(ModifierDefinition definition, ItemId item, double duration)
        {
            int index = _modifierCount;
            // 同 ID 的新实例插在已有实例之后，刷新替换时不改变原位置。
            while (index > 0 && _modifiers[index - 1].Definition.StableId > definition.StableId)
            {
                _modifiers[index] = _modifiers[index - 1];
                index--;
            }

            _modifiers[index] = new TimedModifier(definition, item, duration);
            _modifierCount++;
            Owner.Stats.MarkDirty();
        }

        private void RemoveModifierAt(int index)
        {
            _modifierCount--;
            Array.Copy(_modifiers, index + 1, _modifiers, index, _modifierCount - index);
            _modifiers[_modifierCount] = default;
            Owner.Stats.MarkDirty();
        }

        private void TickSlot(int index, double simDt, float sampleOffset)
        {
            ref Slot slot = ref _slots[index];
            if (!(slot.Level > 0d))
            {
                return;
            }

            var type = (DamageBuildupType)index;
            StatusEffectConfig.BuildupProfile profile = _config.GetProfile(type);
            double delay = slot.Active ? 0d : Math.Max(0d, profile.DrainDelay - slot.SinceLastAdd);
            StatType rateType = (StatType)((int)StatType.BurnBuildupRecoveryRate + index);
            double rate = (double)slot.Threshold * Math.Max(0f,
                Owner.Stats.ReadCurrentStat(rateType, slot.Active ? profile.ActiveRate : profile.AccumulatingRate));
            double emptyAt = rate > 0d ? delay + slot.Level / rate : double.PositiveInfinity;
            bool empties = emptyAt <= simDt;
            double ageAtEnd = slot.StageAge + Math.Min(simDt, emptyAt);
            if (type == DamageBuildupType.Burn)
            {
                QueueBurnTicks(in slot, ageAtEnd, empties, delay, rate, sampleOffset);
            }
            else if (type == DamageBuildupType.Frost && slot.Active)
            {
                RefreshFrostGrace(slot.StageAge, ageAtEnd, empties, simDt);
            }

            if (empties)
            {
                ClearSlot(index);
                return;
            }

            double loss = Math.Max(0d, simDt - delay) * rate;
            slot.Level -= loss;
            slot.SinceLastAdd += simDt;
            slot.StageAge = ageAtEnd;
            MarkSlotChanged(index, index == (int)DamageBuildupType.Infection && loss > 0d);
        }

        private void QueueBurnTicks(in Slot slot, double ageAtEnd, bool empties, double delay, double drainRate, float sampleOffset)
        {
            CharacterSimulationManager scene = Owner.Simulation;
            Character source = slot.Source.Attacker;
            if (scene == null || source == null || source.Simulation != scene || source.LifeGeneration != slot.Source.AttackerGeneration)
            {
                return;
            }

            for (double tick = Math.Floor(slot.StageAge) + 1d; tick <= ageAtEnd && (!empties || tick < ageAtEnd); tick++)
            {
                double offset = tick - slot.StageAge;
                double level = slot.Level - Math.Max(0d, offset - delay) * drainRate;
                float fraction = slot.Active ? 3277 * Q : Mathf.Lerp(655 * Q, 2621 * Q, (float)(level / slot.Threshold));
                float damage = Owner.Stats.ExpectedHealth * fraction * Mathf.Max(0f, slot.Source.Strike.FireDotMultiplier);
                if (!scene.Damage.EnqueuePeriodic(Owner, in slot.Source, sampleOffset + (float)offset, damage))
                {
                    break;
                }
            }
        }

        private void RefreshFrostGrace(double start, double end, bool empties, double simDt)
        {
            double interval = StatusEffectConfig.FrostGraceInterval;
            double refreshAt = Math.Floor(end / interval) * interval;
            if (empties && refreshAt >= end)
            {
                refreshAt -= interval;
            }

            if (refreshAt > start)
            {
                ModifierDefinition grace = _config.FrostGrace;
                double remaining = grace.Duration - (simDt - (refreshAt - start));
                if (remaining > 0d)
                {
                    SetModifier(grace, ItemId.None, remaining);
                }
            }
        }

        private void AdvanceModifiers(double simDt)
        {
            for (int i = _modifierCount - 1; i >= 0; i--)
            {
                _modifiers[i].Remaining -= simDt;
                if (_modifiers[i].Remaining <= 0d)
                {
                    RemoveModifierAt(i);
                }
            }
        }

        private void Activate(int index, ref Slot slot)
        {
            slot.Active = true;
            slot.StageAge = 0d;
            MarkSlotChanged(index, true);
            if (index == (int)DamageBuildupType.Frost)
            {
                Owner.Movement.ClearStatusMotionIntents();
                Owner.Rotation.BlockTurnThisFrame();
                Owner.Motor.ClearStatusSlide();
                SetModifier(_config.FrostGrace, ItemId.None, _config.FrostGrace.Duration);
            }
            else if (index == (int)DamageBuildupType.Shock)
            {
                Owner.Simulation?.Damage.EnqueueCascade(Owner, in slot.Source, DamageSchool.Electric, 1f, 0.08f);
            }
        }

        private void ClearSlots()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                ClearSlot(i);
            }
        }

        private void ClearSlot(int index)
        {
            ref Slot slot = ref _slots[index];
            if (slot.Level > 0d || slot.Active)
            {
                float threshold = slot.Threshold;
                slot = default;
                slot.Threshold = threshold;
                MarkSlotChanged(index, true);
            }
        }

        private void MarkSlotChanged(int index, bool affectsStats)
        {
            _changedSlots |= 1 << index;
            if (affectsStats && (index == (int)DamageBuildupType.Frost || index == (int)DamageBuildupType.Infection))
            {
                Owner.Stats.MarkDirty();
            }
        }

        private void CommitChanges()
        {
            Owner.Stats.RebuildIfDirty();
            if (!Owner.Stats.IsPublishing)
            {
                PublishChanges();
            }
        }

        private static void AddStat(StatValue[] values, in StatModification stat)
        {
            values[(int)stat.Type] = values[(int)stat.Type].Add(in stat);
        }

        private struct Slot
        {
            internal double Level;

            internal float Threshold;

            internal double SinceLastAdd;

            internal double StageAge;

            internal bool Active;

            internal DamageRequest Source;
        }

        private struct TimedModifier
        {
            internal TimedModifier(ModifierDefinition definition, ItemId sourceItem, double remaining)
            {
                Definition = definition;
                SourceItem = sourceItem;
                Remaining = remaining;
            }

            internal ModifierDefinition Definition { get; }

            internal ItemId SourceItem { get; }

            internal double Remaining;
        }
    }
}
