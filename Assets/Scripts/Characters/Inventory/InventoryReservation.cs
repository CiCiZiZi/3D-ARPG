using Game.Items;

namespace Game.Characters.Inventory
{
    internal readonly struct InventoryReservation
    {
        internal InventoryReservation(int slot, ItemId item, ulong executionId, uint lifeGeneration, uint revision)
        {
            Slot = slot;
            Item = item;
            ExecutionId = executionId;
            LifeGeneration = lifeGeneration;
            Revision = revision;
        }

        internal int Slot { get; }

        internal ItemId Item { get; }

        internal ulong ExecutionId { get; }

        internal uint LifeGeneration { get; }

        internal uint Revision { get; }
    }
}
