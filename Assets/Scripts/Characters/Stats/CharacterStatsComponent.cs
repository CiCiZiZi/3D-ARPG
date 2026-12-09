using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Characters.Status;

namespace Game.Characters.Stats
{
    [DisallowMultipleComponent]
    public sealed class CharacterStatsComponent : CharacterComponentBase
    {
        private const int MaxModifiers = 32;

        private static readonly StatClass[] Classes =
        {
            new StatClass(0f), // MaxHealth
            new StatClass(1f), // HealthCap
            new StatClass(0f), // HealthRegen
            new StatClass(0f), // HealthDrain
            new StatClass(1f), // Healing
            new StatClass(0f), // HealthRally
            new StatClass(0f), // MaxStamina
            new StatClass(1f), // StaminaCap
            new StatClass(0f), // StaminaRegen
            new StatClass(1f), // RunSPRecoveryMulti
            new StatClass(0f), // StaminaCost
            new StatClass(0f, StatType.StaminaCost), // ActionStaminaCost
            new StatClass(0f, StatType.StaminaCost, StatType.ActionStaminaCost), // AttackStaminaCost
            new StatClass(0f, StatType.StaminaCost), // RunStaminaCost
            new StatClass(0f), // MaxFocus
            new StatClass(1f), // FocusCap
            new StatClass(0f), // FocusRegen
            new StatClass(0f), // FocusDrain
            new StatClass(1f), // FocusGain
            new StatClass(0f), // FocusGainOnHit

            new StatClass(0f), // EquipmentLoad
            new StatClass(0f), // EquippedWeight
            new StatClass(1f), // MovementSpeed
            new StatClass(0f), // SlowDown

            new StatClass(1f), // OverallDamageDealt
            new StatClass(0f, StatType.OverallDamageDealt), // Damage
            new StatClass(0f, StatType.OverallDamageDealt, StatType.Damage), // AttackDamage
            new StatClass(0f, StatType.OverallDamageDealt, StatType.Damage, StatType.AttackDamage), // NormalAttackDamage
            new StatClass(0f, StatType.OverallDamageDealt, StatType.Damage, StatType.AttackDamage), // ChargedAttackDamage
            new StatClass(0f, StatType.OverallDamageDealt, StatType.Damage), // RuneDamage
            new StatClass(0f), // FireDamage
            new StatClass(0f), // IceDamage
            new StatClass(0f), // LightningDamage
            new StatClass(0f), // PlagueDamage
            new StatClass(1f), // FireDamageOverTime

            new StatClass(0f), // Armor
            new StatClass(0f, StatType.Armor), // PhysicalArmor
            new StatClass(0f), // ShieldArmor
            new StatClass(0f, StatType.Armor), // ElementalArmor
            new StatClass(0f, StatType.Armor, StatType.ElementalArmor), // FireArmor
            new StatClass(0f, StatType.Armor, StatType.ElementalArmor), // IceArmor
            new StatClass(0f, StatType.Armor, StatType.ElementalArmor), // LightningArmor
            new StatClass(0f, StatType.Armor, StatType.ElementalArmor), // PlagueArmor
            new StatClass(1f), // DamageTaken
            new StatClass(1f, StatType.DamageTaken), // PhysicalDamageTaken
            new StatClass(1f, StatType.DamageTaken), // ElementalDamageTaken
            new StatClass(1f, StatType.DamageTaken, StatType.ElementalDamageTaken), // FireDamageTaken
            new StatClass(1f, StatType.DamageTaken, StatType.ElementalDamageTaken), // IceDamageTaken
            new StatClass(1f, StatType.DamageTaken, StatType.ElementalDamageTaken), // LightningDamageTaken
            new StatClass(1f, StatType.DamageTaken, StatType.ElementalDamageTaken), // PlagueDamageTaken
            new StatClass(1f, StatType.DamageTaken), // BleedDamageTaken
            new StatClass(0f), // PoiseDefense
            new StatClass(1f), // StaggerTaken

            new StatClass(1f), // BuildupThresholdCoefficient
            new StatClass(1f), // BuildupDealt
            new StatClass(1f, StatType.BuildupDealt), // BurnBuildupDealt
            new StatClass(1f, StatType.BuildupDealt), // FrostBuildupDealt
            new StatClass(1f, StatType.BuildupDealt), // ShockBuildupDealt
            new StatClass(1f, StatType.BuildupDealt), // InfectionBuildupDealt
            new StatClass(0f), // BuildupResistance
            new StatClass(0f, StatType.BuildupResistance), // BurnBuildupResistance
            new StatClass(0f, StatType.BuildupResistance), // FrostBuildupResistance
            new StatClass(0f, StatType.BuildupResistance), // ShockBuildupResistance
            new StatClass(0f, StatType.BuildupResistance), // InfectionBuildupResistance
            new StatClass(1f), // BuildupRecoveryRate
            new StatClass(1f, StatType.BuildupRecoveryRate), // BurnBuildupRecoveryRate
            new StatClass(1f, StatType.BuildupRecoveryRate), // FrostBuildupRecoveryRate
            new StatClass(1f, StatType.BuildupRecoveryRate), // ShockBuildupRecoveryRate
            new StatClass(1f, StatType.BuildupRecoveryRate), // InfectionBuildupRecoveryRate
        };

        [Header("属性底表")]
        [SerializeField] private Stage4StatsConfig _config;

        private readonly StatValue[] _values = new StatValue[(int)StatType.Count];

        private readonly ActiveModifier[] _modifiers = new ActiveModifier[MaxModifiers];

        private int _modifierCount;

        private StatsConversionFlags _conversion;

        private bool _publishing;

        public event Action StatsChanged;

        public bool IsDirty { get; private set; } = true;

        public float ExpectedHealth => _config.ExpectedHealth;

        public float ExpectedDamage => _config.ExpectedDamage;

        internal bool IsBoss => _config.IsBoss;

        internal bool IsPublishing => _publishing;

        internal float EffectiveMaxFocus => Mathf.Floor(GetStat(StatType.MaxFocus) + 0.5f) * GetStat(StatType.FocusCap);

        protected override void OnInitialize()
        {
            ValidateConfig(_config);
            RebuildIfDirty();
        }

        public override void ResetComponent()
        {
            Array.Clear(_modifiers, 0, _modifierCount);
            _modifierCount = 0;
            MarkDirty();
            RebuildIfDirty();
        }

        public float GetStat(StatType type) => GetStat(type, Classes[(int)type].DefaultBase);

        public float GetStat(StatType type, float baseValue)
        {
            RebuildIfDirty();
            return ReadCurrentStat(type, baseValue);
        }

        internal float ReadCurrentStat(StatType type, float baseValue) => Clamp(type, Evaluate(type, baseValue).Final);

        internal StatValue EvaluateDamageModifier(StatType primaryCategory, DamageSchool school)
        {
            RebuildIfDirty();
            StatValue result = Evaluate(primaryCategory, 0f);
            StatType schoolType = school switch
            {
                DamageSchool.Heat => StatType.FireDamage,
                DamageSchool.Cold => StatType.IceDamage,
                DamageSchool.Electric => StatType.LightningDamage,
                DamageSchool.Plague => StatType.PlagueDamage,
                _ => StatType.Count
            };

            return schoolType == StatType.Count ? result : result.Add(_values[(int)schoolType]);
        }

        internal void SetConfig(Stage4StatsConfig config)
        {
            ValidateConfig(config);
            _config = config;
            MarkDirty();
        }

        internal void MarkDirty() => IsDirty = true;

        internal bool TrySetModifier(int definitionId, uint additionOrder, ReadOnlyMemory<StatModification> stats,
            StatsConversionFlags conversion = 0)
        {
            int index = FindModifier(definitionId, additionOrder);
            if (index == _modifierCount || !_modifiers[index].Matches(definitionId, additionOrder))
            {
                if (_modifierCount == _modifiers.Length)
                {
                    return false;
                }

                Array.Copy(_modifiers, index, _modifiers, index + 1, _modifierCount - index);
                _modifierCount++;
            }

            _modifiers[index] = new ActiveModifier(definitionId, additionOrder, stats, conversion);
            MarkDirty();
            return true;
        }

        internal bool RemoveModifier(int definitionId, uint additionOrder)
        {
            int index = FindModifier(definitionId, additionOrder);
            if (index == _modifierCount || !_modifiers[index].Matches(definitionId, additionOrder))
            {
                return false;
            }

            _modifierCount--;
            Array.Copy(_modifiers, index + 1, _modifiers, index, _modifierCount - index);
            _modifiers[_modifierCount] = default;
            MarkDirty();
            return true;
        }

        internal void RebuildIfDirty()
        {
            if (!IsDirty || _publishing)
            {
                return;
            }

            CharacterStatusEffectComponent status = Owner.StatusEffects;
            if (status != null && !status.IsInitialized)
            {
                status = null;
            }

            do
            {
                RebuildValues(status);
                IsDirty = false;
                status?.ReconcileThresholds(ExpectedHealth, in _values[(int)StatType.BuildupThresholdCoefficient]);
            }
            while (IsDirty);

            if (Owner.IsInitialized && !Owner.ResettingResources)
            {
                PublishRebuild(status);
            }
        }

        private void RebuildValues(CharacterStatusEffectComponent status)
        {
            Array.Fill(_values, StatValue.Identity);
            _conversion = 0;
            AccumulateBase();
            if (Owner.Equipment != null)
            {
                _conversion |= Owner.Equipment.ExtractEquipmentStats(_values);
            }

            for (int index = 0; index < _modifierCount; index++)
            {
                ref readonly ActiveModifier modifier = ref _modifiers[index];
                Accumulate(modifier.Stats.Span);
                _conversion |= modifier.Conversion;
            }

            status?.AccumulateStats(_values);
        }

        private StatValue Evaluate(StatType type, float baseValue)
        {
            var value = new StatValue(baseValue, 1f, 1f).Add(_values[(int)Map(type)]);
            foreach (StatType parent in Classes[(int)type].Parents)
            {
                value = value.Add(_values[(int)parent]);
            }

            return value;
        }

        private void AccumulateBase()
        {
            if (Owner.Health != null)
            {
                _values[(int)StatType.MaxHealth] = new StatValue(Owner.Health.BaseMaxHP, 1f, 1f);
                _values[(int)StatType.Armor] = new StatValue(Owner.Health.BaseBodyArmor, 1f, 1f);
            }

            Accumulate(_config.BaseStats);
        }

        private void Accumulate(ReadOnlySpan<StatModification> stats)
        {
            foreach (StatModification stat in stats)
            {
                int index = (int)stat.Type;
                _values[index] = _values[index].Add(in stat);
            }
        }

        private void PublishRebuild(CharacterStatusEffectComponent status)
        {
            _publishing = true;
            try
            {
                status?.SyncMovementRate();
                float previousMaxHP = Owner.Health != null ? Owner.Health.MaxHP : 0f;
                var previousEquipment = Owner.Equipment?.Current ?? default;
                Owner.Health?.ReconcileStatLimits();
                Owner.Stamina?.ReconcileStatLimits();
                Owner.Equipment?.ReconcileLoad();
                Owner.Focus?.ReconcileStatLimits();

                if (Owner.Health != null && Owner.Health.MaxHP != previousMaxHP)
                {
                    Owner.Health.PublishCurrent();
                }

                Owner.Stamina?.PublishStatChanges();
                Owner.Equipment?.PublishChanges(in previousEquipment);
                status?.PublishChanges();
                StatsChanged?.Invoke();
            }
            finally
            {
                _publishing = false;
            }
        }

        private int FindModifier(int definitionId, uint additionOrder)
        {
            int index = 0;
            while (index < _modifierCount && _modifiers[index].Precedes(definitionId, additionOrder))
            {
                index++;
            }

            return index;
        }

        private StatType Map(StatType type)
        {
            if (_conversion != StatsConversionFlags.MaxHealth_MaxFocus)
            {
                return type;
            }

            return type switch
            {
                StatType.MaxHealth => StatType.MaxFocus,
                StatType.MaxFocus => StatType.MaxHealth,
                StatType.HealthCap => StatType.FocusCap,
                StatType.FocusCap => StatType.HealthCap,
                _ => type
            };
        }

        private static float Clamp(StatType type, float value)
        {
            if (type is StatType.HealthCap or StatType.StaminaCap or StatType.FocusCap
                || type is >= StatType.BuildupResistance and <= StatType.InfectionBuildupResistance)
            {
                return Mathf.Clamp01(value);
            }

            if (type is StatType.Healing or StatType.MaxFocus or StatType.RunSPRecoveryMulti or StatType.MovementSpeed
                || type is >= StatType.Armor and <= StatType.PlagueArmor
                || type is >= StatType.StaminaCost and <= StatType.RunStaminaCost)
            {
                return Mathf.Max(0f, value);
            }

            return value;
        }

        private static void ValidateConfig(Stage4StatsConfig config)
        {
            if (config == null || !config.IsValid())
            {
                throw new InvalidOperationException("Stage 4 属性底表缺失或有非法数值。");
            }
        }

        private readonly struct StatClass
        {
            private readonly StatType[] _parents;

            internal StatClass(float defaultBase, params StatType[] parents)
            {
                DefaultBase = defaultBase;
                _parents = parents;
            }

            internal float DefaultBase { get; }

            internal ReadOnlySpan<StatType> Parents => _parents;
        }

        private readonly struct ActiveModifier
        {
            private readonly int _definitionId;

            private readonly uint _additionOrder;

            internal ActiveModifier(int definitionId, uint additionOrder, ReadOnlyMemory<StatModification> stats,
                StatsConversionFlags conversion)
            {
                _definitionId = definitionId;
                _additionOrder = additionOrder;
                Stats = stats;
                Conversion = conversion;
            }

            internal ReadOnlyMemory<StatModification> Stats { get; }

            internal StatsConversionFlags Conversion { get; }

            internal bool Matches(int definitionId, uint order) => _definitionId == definitionId && _additionOrder == order;

            internal bool Precedes(int definitionId, uint order)
            {
                return _definitionId < definitionId || (_definitionId == definitionId && _additionOrder < order);
            }
        }
    }
}
