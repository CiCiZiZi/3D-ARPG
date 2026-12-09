using Game.Items;

namespace Game.Characters.Inventory
{
    public readonly struct ItemStack
    {
        public ItemStack(ItemId item, int count)
        {
            Item = item;
            Count = count;
        }

        public ItemId Item { get; }

        public int Count { get; }
    }
}
