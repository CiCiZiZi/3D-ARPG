using Game.Items;

namespace Game.Characters.Interaction
{
    public readonly struct Stage4Feedback
    {
        public Stage4Feedback(Reason code, ItemId item, FarmToolType tool, float remaining)
        {
            Code = code;
            Item = item;
            Tool = tool;
            Remaining = remaining;
        }

        public Reason Code { get; }

        public ItemId Item { get; }

        public FarmToolType Tool { get; }

        public float Remaining { get; }

        public enum Reason
        {
            None = 0,
            InventoryFull,
            FoodOnCooldown,
            NoAmmo,
            PoolFull,
            ToolRequired,
            NoWhisperRegistered,
            BlockedDestination,
            IncompatibleSlot,
            ActionBusy,
            NoFocus,
            WrongWeapon
        }
    }
}
