using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Stats;
using Game.Items;

namespace Game.Characters.Equipment
{
    [DisallowMultipleComponent]
    public sealed class CharacterEquipmentComponent : CharacterComponentBase
    {
        private const int SlotsPerHand = 3;

        private const int SlotCount = (int)EquipmentSlot.ToolShovel + 1;

        [Header("物品目录与初始穿戴")]
        [SerializeField] private ItemDefinition[] _items = Array.Empty<ItemDefinition>();

        [SerializeField] private ItemDefinition[] _initialEquipment = new ItemDefinition[SlotCount];

        private readonly ItemDefinition[] _catalog = new ItemDefinition[(int)ItemId.ExcavatedLoot + 1];

        private readonly ItemDefinition[] _equipped = new ItemDefinition[SlotCount];

        private int _rightIndex;

        private int _leftIndex;

        private uint _loadoutVersion = 1;

        private bool _committing;

        public event Action<EquipmentSnapshot> EquipmentChanged;

        public EquipmentSnapshot Current { get; private set; }

        internal uint LoadoutVersion => _loadoutVersion;

        internal ItemId SelectedRightId => _equipped[(int)EquipmentSlot.RightHand0 + _rightIndex]?.Id ?? ItemId.None;

        protected override void OnInitialize()
        {
            foreach (ItemDefinition item in _items)
            {
                int id = (int)item.Id;
                if (id <= 0 || id >= _catalog.Length || _catalog[id] != null || item.MaxItemsInStack is < 1 or > 99
                    || !float.IsFinite(item.Weight) || item.Weight < 0f)
                {
                    throw new InvalidOperationException($"Stage 4 物品定义无效或重复：{item.name}。");
                }

                _catalog[id] = item;
                _ = item.Modifiers;
            }

            for (int index = 0; index < _initialEquipment.Length; index++)
            {
                ItemDefinition item = _initialEquipment[index];
                if (item == null)
                {
                    continue;
                }

                if (!item.Accepts((EquipmentSlot)index) || FindItem(item.Id) != item || FindEquippedSlot(item.Id) >= 0)
                {
                    throw new InvalidOperationException($"Stage 4 初装槽 {index} 与 {item.name} 不匹配。");
                }

                _equipped[index] = item;
            }
        }

        public override void ResetComponent()
        {
            Owner.Actions?.DiscardEquipmentRequests(_loadoutVersion);
        }

        public ItemDefinition GetEquipped(EquipmentSlot slot)
        {
            return (uint)slot < SlotCount ? _equipped[(int)slot] : null;
        }

        public bool TryEquip(EquipmentSlot slot, ItemId item)
        {
            ItemDefinition incoming = FindItem(item);
            if (incoming == null || !incoming.Accepts(slot) || !CanChange())
            {
                return false;
            }

            int destination = (int)slot;
            int source = FindEquippedSlot(item);
            if (source == destination)
            {
                return false;
            }

            ItemDefinition outgoing = _equipped[destination];
            bool swapped = source >= 0 && outgoing != null && outgoing.Accepts((EquipmentSlot)source);
            ItemId take = source < 0 ? item : ItemId.None;
            ItemId store = swapped || outgoing == null ? ItemId.None : outgoing.Id;
            bool inventoryChanged = take != ItemId.None || store != ItemId.None;
            if (inventoryChanged && !Owner.Inventory.TryExchange(take, store))
            {
                return false;
            }

            if (source >= 0)
            {
                _equipped[source] = swapped ? outgoing : null;
            }

            _equipped[destination] = incoming;
            CommitChange(inventoryChanged);
            return true;
        }

        public bool TryUnequip(EquipmentSlot slot)
        {
            ItemDefinition item = GetEquipped(slot);
            if (item == null || !CanChange() || !Owner.Inventory.TryExchange(ItemId.None, item.Id))
            {
                return false;
            }

            _equipped[(int)slot] = null;
            CommitChange(true);
            return true;
        }

        internal bool TryApplyTrainingArmor(ReadOnlySpan<ItemId> armor)
        {
            int right = (int)EquipmentSlot.RightHand0 + _rightIndex;
            int left = (int)EquipmentSlot.LeftHand0 + _leftIndex;
            if (armor.Length != (int)EquipmentSlot.Hands - (int)EquipmentSlot.Head + 1 || !CanChange())
            {
                return false;
            }

            Span<ItemId> take = stackalloc ItemId[armor.Length];
            Span<ItemId> store = stackalloc ItemId[armor.Length + 2];
            bool changed = _equipped[right] != null || _equipped[left] != null;
            store[0] = _equipped[right]?.Id ?? ItemId.None;
            store[1] = _equipped[left]?.Id ?? ItemId.None;
            for (int i = 0; i < armor.Length; i++)
            {
                EquipmentSlot slot = EquipmentSlot.Head + i;
                ItemId current = _equipped[(int)slot]?.Id ?? ItemId.None;
                bool replace = current != armor[i];
                if (replace && armor[i] != ItemId.None && FindItem(armor[i])?.Accepts(slot) != true)
                {
                    return false;
                }

                take[i] = replace ? armor[i] : ItemId.None;
                store[i + 2] = replace ? current : ItemId.None;
                changed |= replace;
            }

            if (!changed)
            {
                return true;
            }

            if (!Owner.Inventory.TryExchange(take, store))
            {
                return false;
            }

            _equipped[right] = _equipped[left] = null;
            for (int i = 0; i < armor.Length; i++)
            {
                _equipped[(int)EquipmentSlot.Head + i] = FindItem(armor[i]);
            }

            CommitChange(true);
            return true;
        }

        internal bool TryCycle(bool mainHand, bool offHand)
        {
            if ((!mainHand && !offHand) || !CanChange())
            {
                return false;
            }

            if (mainHand)
            {
                _rightIndex = (_rightIndex + 1) % SlotsPerHand;
            }

            if (offHand)
            {
                _leftIndex = (_leftIndex + 1) % SlotsPerHand;
            }

            CommitChange(false);
            return true;
        }

        internal ItemDefinition FindItem(ItemId item)
        {
            return (uint)item < _catalog.Length ? _catalog[(int)item] : null;
        }

        internal StatsConversionFlags ExtractEquipmentStats(StatValue[] values)
        {
            GetHands(out ItemDefinition right, out ItemDefinition selectedLeft, out bool hidden);
            StatsConversionFlags conversion = Accumulate(right, values);
            if (!hidden)
            {
                conversion |= Accumulate(selectedLeft, values);
            }

            for (int index = (int)EquipmentSlot.Head; index <= (int)EquipmentSlot.Hands; index++)
            {
                conversion |= Accumulate(_equipped[index], values);
            }

            for (int index = (int)EquipmentSlot.Ring0; index <= (int)EquipmentSlot.Ring2; index++)
            {
                conversion |= Accumulate(_equipped[index], values);
            }

            return conversion;
        }

        internal void ReconcileLoad()
        {
            float weight = Owner.Stats.GetStat(StatType.EquippedWeight);
            float load = Owner.Stats.GetStat(StatType.EquipmentLoad);
            float ratio = CalculateLoadRatio(weight, load);
            WeightClass weightClass = ClassifyLoad(ratio);
            GetHands(out ItemDefinition right, out ItemDefinition selectedLeft, out bool hidden);
            bool newVersion = Current.Version != _loadoutVersion;
            Current = new EquipmentSnapshot(_loadoutVersion, _rightIndex, _leftIndex, right, selectedLeft,
                hidden ? null : selectedLeft, hidden, weight, ratio, weightClass);
            Owner.ApplyEquipmentWeight(weightClass);
            if (newVersion)
            {
                Owner.Actions?.DiscardEquipmentRequests(_loadoutVersion);
                Owner.Combat?.ApplyEquipment(Current);
            }
        }

        internal void PublishChanges(in EquipmentSnapshot previous)
        {
            if (previous.Version != Current.Version || previous.EquippedWeight != Current.EquippedWeight
                || previous.LoadRatio != Current.LoadRatio)
            {
                PublishCurrent();
            }
        }

        internal void PublishCurrent() => EquipmentChanged?.Invoke(Current);

        internal static float CalculateLoadRatio(float weight, float load) => load <= 0f ? float.PositiveInfinity : weight / load;

        internal static WeightClass ClassifyLoad(float ratio)
        {
            return ActionConfig.ClassifyWeight(ratio);
        }

        internal static bool LeftHandHiddenByRightHand(ItemDefinition right, ItemDefinition left)
        {
            if (left == null)
            {
                return false;
            }

            return left.QuiverType != 0
                ? right == null || right.WeaponType != 26
                : right != null && right.HandType is HandType.TwoHandedMeleeWeapon or HandType.RangedMainHandWeapon;
        }

        private bool CanChange()
        {
            return !_committing && !Owner.Stats.IsPublishing && !Owner.ResettingResources && Owner.LocalTimeScale > 0f
                && Owner.IsAlive && Owner.Actions?.ActiveAction == null && Owner.Motor.Supported
                && Owner.Motor.Mode == LocomotionMode.Grounded;
        }

        private int FindEquippedSlot(ItemId item)
        {
            for (int index = 0; index < _equipped.Length; index++)
            {
                if (_equipped[index] != null && _equipped[index].Id == item)
                {
                    return index;
                }
            }

            return -1;
        }

        private void CommitChange(bool inventoryChanged)
        {
            _committing = true;
            try
            {
                _loadoutVersion++;
                Owner.Stats.MarkDirty();
                Owner.Stats.RebuildIfDirty();
                if (inventoryChanged)
                {
                    Owner.Inventory.PublishCurrent();
                }
            }
            finally
            {
                _committing = false;
            }
        }

        private void GetHands(out ItemDefinition right, out ItemDefinition left, out bool hidden)
        {
            right = _equipped[(int)EquipmentSlot.RightHand0 + _rightIndex];
            left = _equipped[(int)EquipmentSlot.LeftHand0 + _leftIndex];
            hidden = LeftHandHiddenByRightHand(right, left);
        }

        private static StatsConversionFlags Accumulate(ItemDefinition item, StatValue[] values)
        {
            if (item == null)
            {
                return 0;
            }

            int weight = (int)StatType.EquippedWeight;
            values[weight] = values[weight].Add(new StatModification(StatType.EquippedWeight, item.Weight, 0f, 0f));
            foreach (StatModification modifier in item.Modifiers)
            {
                int index = (int)modifier.Type;
                values[index] = values[index].Add(in modifier);
            }

            return item.Conversion;
        }
    }
}
