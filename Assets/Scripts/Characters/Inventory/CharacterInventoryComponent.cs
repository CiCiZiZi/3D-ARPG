using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Items;

namespace Game.Characters.Inventory
{
    [DisallowMultipleComponent]
    public sealed class CharacterInventoryComponent : CharacterComponentBase
    {
        internal const int SlotCount = 24;

        internal const int QuickSlotCount = 3;

        internal const float FoodCooldownDuration = 8f;

        [Header("初始背包与快捷栏")]
        [SerializeField] private InitialStack[] _initialItems = Array.Empty<InitialStack>();

        [SerializeField] private ItemId _initialFood;

        [SerializeField] private ItemId[] _initialQuick = new ItemId[QuickSlotCount];

        [SerializeField] private bool _infiniteArrows;

        private readonly ItemStack[] _slots = new ItemStack[SlotCount];

        private readonly ItemStack[] _scratch = new ItemStack[SlotCount];

        private readonly InventoryReservation[] _reservations = new InventoryReservation[SlotCount];

        private readonly int[] _reservedCounts = new int[SlotCount];

        private readonly ItemId[] _quickSlots = new ItemId[QuickSlotCount];

        private readonly uint[] _quickRevisions = new uint[QuickSlotCount];

        private uint _nextReservation;

        private double _foodCooldown;

        public event Action InventoryChanged;

        public event Action<float> FoodCooldownChanged;

        public int Capacity => SlotCount;

        public bool InfiniteArrows => _infiniteArrows;

        public ItemId FoodSlot { get; private set; }

        public float FoodCooldownRemaining => (float)_foodCooldown;

        public int SelectedQuickIndex { get; private set; }

        internal uint FoodSlotRevision { get; private set; }

        protected override void OnInitialize()
        {
            foreach (InitialStack entry in _initialItems)
            {
                if (!TryStore(_slots, entry.Item, entry.Count))
                {
                    throw new InvalidOperationException($"Stage 4 初始背包无效：{entry.Item} × {entry.Count}。");
                }
            }

            if (!CanAssignShortcut(_initialFood, ItemDefinition.ItemKind.Food) || _initialQuick.Length != QuickSlotCount)
            {
                throw new InvalidOperationException("Stage 4 初始饮食格或快捷格无效。");
            }

            FoodSlot = _initialFood;
            for (int index = 0; index < QuickSlotCount; index++)
            {
                if (!CanAssignShortcut(_initialQuick[index], ItemDefinition.ItemKind.Consumable))
                {
                    throw new InvalidOperationException($"Stage 4 初始快捷格无效：{index}。");
                }

                _quickSlots[index] = _initialQuick[index];
            }
        }

        public override void ResetComponent()
        {
            ClearReservations();
            _foodCooldown = 0d;
        }

        public ItemStack GetSlot(int index) => _slots[index];

        public int Count(ItemId item)
        {
            int total = 0;
            foreach (ItemStack stack in _slots)
            {
                if (stack.Item == item)
                {
                    total += stack.Count;
                }
            }

            return total;
        }

        public ItemId GetQuickSlot(int index) => _quickSlots[index];

        public bool SetQuickSlot(int index, ItemId item)
        {
            if ((uint)index >= QuickSlotCount || !CanAssignShortcut(item, ItemDefinition.ItemKind.Consumable))
            {
                return false;
            }

            if (_quickSlots[index] != item)
            {
                _quickSlots[index] = item;
                _quickRevisions[index]++;
                NotifyChanged();
            }

            return true;
        }

        public bool SelectQuickSlot(int index)
        {
            if ((uint)index >= QuickSlotCount)
            {
                return false;
            }

            if (SelectedQuickIndex != index)
            {
                SelectedQuickIndex = index;
                NotifyChanged();
            }

            return true;
        }

        public bool SetFoodSlot(ItemId item)
        {
            if (!CanAssignShortcut(item, ItemDefinition.ItemKind.Food))
            {
                return false;
            }

            if (FoodSlot != item)
            {
                FoodSlot = item;
                FoodSlotRevision++;
                NotifyChanged();
            }

            return true;
        }

        internal void SetInfiniteArrows(bool enabled)
        {
            if (_infiniteArrows != enabled)
            {
                _infiniteArrows = enabled;
                NotifyChanged();
            }
        }

        internal uint GetQuickSlotRevision(int index) => _quickRevisions[index];

        internal bool TryAddAll(ReadOnlySpan<ItemStack> items) => TryAddAll(items, true);

        internal bool TryAddAll(ReadOnlySpan<ItemStack> items, bool publish)
        {
            Array.Copy(_slots, _scratch, SlotCount);
            bool changed = false;
            foreach (ItemStack stack in items)
            {
                if (!TryStore(_scratch, stack.Item, stack.Count))
                {
                    return false;
                }

                changed |= stack.Count > 0;
            }

            if (changed)
            {
                Array.Copy(_scratch, _slots, SlotCount);
                if (publish)
                {
                    NotifyChanged();
                }
            }

            return true;
        }

        internal int RemoveAvailable(ItemId item, int count)
        {
            int removed = 0;
            for (int index = 0; index < SlotCount && removed < count; index++)
            {
                ItemStack stack = _slots[index];
                if (stack.Item == item && stack.Count > _reservedCounts[index])
                {
                    int amount = Mathf.Min(stack.Count - _reservedCounts[index], count - removed);
                    _slots[index] = stack.Count == amount ? default : new ItemStack(item, stack.Count - amount);
                    removed += amount;
                }
            }

            if (removed > 0)
            {
                NotifyChanged();
            }

            return removed;
        }

        internal bool TryExchange(ItemId take, ItemId store)
        {
            Span<ItemId> incoming = stackalloc ItemId[1] { take };
            Span<ItemId> outgoing = stackalloc ItemId[1] { store };
            return TryExchange(incoming, outgoing);
        }

        internal bool TryExchange(ReadOnlySpan<ItemId> take, ReadOnlySpan<ItemId> store)
        {
            Array.Copy(_slots, _scratch, SlotCount);
            foreach (ItemId item in take)
            {
                if (item == ItemId.None)
                {
                    continue;
                }

                int index = FindAvailableStack(_scratch, item);
                if (index < 0)
                {
                    return false;
                }

                RemoveOne(_scratch, index);
            }

            foreach (ItemId item in store)
            {
                if (item != ItemId.None && !TryStore(_scratch, item, 1))
                {
                    return false;
                }
            }

            Array.Copy(_scratch, _slots, SlotCount);
            return true;
        }

        internal bool HasAvailable(ItemId item) => item != ItemId.None && FindAvailableStack(item) >= 0;

        internal ItemId FindAvailableTool(FarmToolType tool)
        {
            for (int index = 0; index < SlotCount; index++)
            {
                ItemStack stack = _slots[index];
                if (stack.Count > _reservedCounts[index] && Owner.Equipment.FindItem(stack.Item)?.CollectionTool == tool)
                {
                    return stack.Item;
                }
            }

            return ItemId.None;
        }

        internal bool TryReserve(ItemId item, ulong executionId, out InventoryReservation reservation)
        {
            reservation = default;
            if (item == ItemId.None || executionId == 0 || !Owner.IsAlive || Owner.ResettingResources)
            {
                return false;
            }

            int slot = FindAvailableStack(item);
            int tokenIndex = -1;
            for (int index = 0; index < _reservations.Length; index++)
            {
                ulong reservedFor = _reservations[index].ExecutionId;
                if (reservedFor == executionId)
                {
                    return false;
                }

                if (tokenIndex < 0 && reservedFor == 0)
                {
                    tokenIndex = index;
                }
            }

            if (slot < 0 || tokenIndex < 0)
            {
                return false;
            }

            reservation = new InventoryReservation(slot, item, executionId, Owner.LifeGeneration, checked(++_nextReservation));
            _reservations[tokenIndex] = reservation;
            _reservedCounts[slot]++;
            return true;
        }

        internal bool CanCommit(in InventoryReservation reservation)
        {
            return Owner.IsAlive && !Owner.ResettingResources && FindReservation(in reservation) >= 0;
        }

        internal bool Commit(in InventoryReservation reservation) => Commit(in reservation, true);

        internal bool Commit(in InventoryReservation reservation, bool publish)
        {
            int tokenIndex = FindReservation(in reservation);
            if (tokenIndex < 0 || !Owner.IsAlive || Owner.ResettingResources)
            {
                return false;
            }

            ClearReservation(tokenIndex);
            RemoveOne(_slots, reservation.Slot);
            if (publish)
            {
                NotifyChanged();
            }

            return true;
        }

        internal void Release(in InventoryReservation reservation)
        {
            int tokenIndex = FindReservation(in reservation);
            if (tokenIndex >= 0)
            {
                ClearReservation(tokenIndex);
            }
        }

        internal void ClearReservations()
        {
            Array.Clear(_reservations, 0, _reservations.Length);
            Array.Clear(_reservedCounts, 0, _reservedCounts.Length);
        }

        internal void StartFoodCooldown()
        {
            _foodCooldown = FoodCooldownDuration;
            PublishFoodCooldown();
        }

        internal void Tick(float simDt)
        {
            if (_foodCooldown > 0d && simDt > 0f)
            {
                _foodCooldown = Math.Max(0d, _foodCooldown - simDt);
                PublishFoodCooldown();
            }
        }

        internal void PublishFoodCooldown() => FoodCooldownChanged?.Invoke(FoodCooldownRemaining);

        internal void PublishCurrent() => InventoryChanged?.Invoke();

        private bool TryStore(ItemStack[] slots, ItemId item, int count)
        {
            if (count == 0)
            {
                return true;
            }

            ItemDefinition definition = Owner.Equipment.FindItem(item);
            if (count < 0 || definition == null)
            {
                return false;
            }

            int limit = definition.MaxItemsInStack;
            for (int index = 0; index < SlotCount && count > 0; index++)
            {
                ItemStack stack = slots[index];
                if (stack.Item == item && stack.Count < limit)
                {
                    int added = Mathf.Min(limit - stack.Count, count);
                    slots[index] = new ItemStack(item, stack.Count + added);
                    count -= added;
                }
            }

            for (int index = 0; index < SlotCount && count > 0; index++)
            {
                if (slots[index].Count == 0)
                {
                    int added = Mathf.Min(limit, count);
                    slots[index] = new ItemStack(item, added);
                    count -= added;
                }
            }

            return count == 0;
        }

        private int FindAvailableStack(ItemId item) => FindAvailableStack(_slots, item);

        private int FindAvailableStack(ItemStack[] slots, ItemId item)
        {
            for (int index = 0; index < SlotCount; index++)
            {
                if (slots[index].Item == item && slots[index].Count > _reservedCounts[index])
                {
                    return index;
                }
            }

            return -1;
        }

        private int FindReservation(in InventoryReservation reservation)
        {
            if (reservation.Revision == 0 || reservation.LifeGeneration != Owner.LifeGeneration)
            {
                return -1;
            }

            for (int index = 0; index < _reservations.Length; index++)
            {
                ref readonly InventoryReservation current = ref _reservations[index];
                if (current.Revision == reservation.Revision && current.ExecutionId == reservation.ExecutionId
                    && current.Item == reservation.Item && current.Slot == reservation.Slot
                    && current.LifeGeneration == reservation.LifeGeneration)
                {
                    return index;
                }
            }

            return -1;
        }

        private void ClearReservation(int tokenIndex)
        {
            _reservedCounts[_reservations[tokenIndex].Slot]--;
            _reservations[tokenIndex] = default;
        }

        private bool CanAssignShortcut(ItemId item, ItemDefinition.ItemKind kind)
        {
            return item == ItemId.None || Owner.Equipment.FindItem(item)?.Kind == kind;
        }

        private void NotifyChanged()
        {
            if (!Owner.ResettingResources)
            {
                PublishCurrent();
            }
        }

        private static void RemoveOne(ItemStack[] slots, int index)
        {
            ItemStack stack = slots[index];
            slots[index] = stack.Count == 1 ? default : new ItemStack(stack.Item, stack.Count - 1);
        }

        [Serializable]
        private struct InitialStack
        {
            [SerializeField] private ItemId _item;

            [SerializeField] private int _count;

            internal ItemId Item => _item;

            internal int Count => _count;
        }
    }
}
