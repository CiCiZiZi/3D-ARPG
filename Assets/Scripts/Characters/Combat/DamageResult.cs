using Game.Characters.Core;

namespace Game.Characters.Combat
{
    internal readonly struct DamageResult
    {
        public int SourceIndex { get; }

        public Character Target { get; }

        public Outcome Result { get; }

        public float HpSpent { get; }

        public float StaminaSpent { get; }

        public float InterruptionDamage { get; }

        public float StaggerDamage { get; }

        public bool InterruptionApplied { get; }

        public bool StaggerApplied { get; }

        public bool BrokenBlock { get; }

        public bool Died { get; }

        public HitReactionRequest Reaction { get; }

        public DamageSchool School { get; }

        public DamageFlags Flags { get; }

        public float BuildupApplied { get; }

        public bool FrozenShatter { get; }

        public float AmountTaken => HpSpent;

        internal DamageResult(int sourceIndex, Character target, Outcome result, float hpSpent, float staminaSpent,
            float interruptionDamage, float staggerDamage, bool interruptionApplied,
            bool staggerApplied, bool brokenBlock, bool died, HitReactionRequest reaction)
            : this(sourceIndex, target, result, hpSpent, staminaSpent, interruptionDamage, staggerDamage,
                interruptionApplied, staggerApplied, brokenBlock, died, reaction, DamageSchool.Physical, DamageFlags.None, 0f, false)
        {
        }

        internal DamageResult(int sourceIndex, Character target, Outcome result, float hpSpent, float staminaSpent,
            float interruptionDamage, float staggerDamage, bool interruptionApplied, bool staggerApplied, bool brokenBlock,
            bool died, HitReactionRequest reaction, DamageSchool school, DamageFlags flags, float buildupApplied, bool frozenShatter)
        {
            SourceIndex = sourceIndex;
            Target = target;
            Result = result;
            HpSpent = hpSpent;
            StaminaSpent = staminaSpent;
            InterruptionDamage = interruptionDamage;
            StaggerDamage = staggerDamage;
            InterruptionApplied = interruptionApplied;
            StaggerApplied = staggerApplied;
            BrokenBlock = brokenBlock;
            Died = died;
            Reaction = reaction;
            School = school;
            Flags = flags;
            BuildupApplied = buildupApplied;
            FrozenShatter = frozenShatter;
        }

        internal enum Outcome
        {
            Hit,
            Blocked,
            Invulnerable,
            Parried,
            Recoiled
        }
    }
}
