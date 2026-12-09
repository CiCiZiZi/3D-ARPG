namespace Game.Characters.Controllers
{
    public readonly struct Stage3InputSnapshot
    {
        public Stage2InputSnapshot Movement { get; }

        public bool AttackHeld { get; }

        public bool OffhandHeld { get; }

        public bool DedicatedParryHeld { get; }

        public Stage3InputSnapshot(in Stage2InputSnapshot movement, bool attackHeld, bool offhandHeld, bool dedicatedParryHeld)
        {
            Movement = movement;
            AttackHeld = attackHeld;
            OffhandHeld = offhandHeld;
            DedicatedParryHeld = dedicatedParryHeld;
        }
    }
}
