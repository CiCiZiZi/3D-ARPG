using Game.Items;

namespace Game.Characters.Combat
{
    public readonly struct CombatPresentationSnapshot
    {
        public AttackDefinition Attack { get; }

        public ShieldDefinition Shield { get; }

        public AttackRoute Route { get; }

        public ReactionKind Reaction { get; }

        public PhaseKind Phase { get; }

        public HitDirection Direction { get; }

        public float LocalTime { get; }

        public float LogicalDuration { get; }

        public bool DeathFinished { get; }

        public CombatPresentationSnapshot(AttackDefinition attack, ShieldDefinition shield, AttackRoute route, ReactionKind reaction,
            PhaseKind phase, HitDirection direction, float localTime, float logicalDuration,
            bool deathFinished)
        {
            Attack = attack;
            Shield = shield;
            Route = route;
            Reaction = reaction;
            Phase = phase;
            Direction = direction;
            LocalTime = localTime;
            LogicalDuration = logicalDuration;
            DeathFinished = deathFinished;
        }

        public enum ReactionKind
        {
            None,
            Light,
            Medium,
            Heavy,
            Massive,
            Stagger,
            Knockdown,
            Block,
            BrokenBlock,
            Recoiled,
            Parried,
            FailedParry,
            Death
        }

        public enum PhaseKind
        {
            None,
            Windup,
            Normal,
            Charge,
            Warmup,
            Held,
            Release,
            Attempt,
            Success,
            Hit,
            KnockdownFall,
            KnockdownHold,
            KnockdownGetUp,
            Death
        }
    }
}
