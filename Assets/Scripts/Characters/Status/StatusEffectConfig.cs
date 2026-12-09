using UnityEngine;

namespace Game.Characters.Status
{
    public sealed class StatusEffectConfig : ScriptableObject
    {
        internal const float Q = 1f / 65536f;

        internal const float FrostGraceInterval = 6554 * Q;

        private static readonly BuildupProfile[] Profiles =
        {
            new BuildupProfile(0.40f, 3f, 6553 * Q, 13107 * Q, false),
            new BuildupProfile(0.50f, 3f, 6553 * Q, 13107 * Q, true),
            new BuildupProfile(0.40f, 3f, 6554 * Q, 65536 * Q, true),
            new BuildupProfile(0.50f, 3f, 6553 * Q, 3277 * Q, false)
        };

        [Header("异常触发修饰器")]
        [SerializeField] private ModifierDefinition _frostGrace;

        [SerializeField] private ModifierDefinition _infectionFlammable;

        internal ModifierDefinition FrostGrace => _frostGrace;

        internal ModifierDefinition InfectionFlammable => _infectionFlammable;

        public BuildupProfile GetProfile(DamageBuildupType type) => Profiles[(int)type];

        public readonly struct BuildupProfile
        {
            internal BuildupProfile(float coefficient, float drainDelay, float accumulatingRate, float activeRate, bool ignoreWhenActive)
            {
                Coefficient = coefficient;
                DrainDelay = drainDelay;
                AccumulatingRate = accumulatingRate;
                ActiveRate = activeRate;
                IgnoreWhenActive = ignoreWhenActive;
            }

            public float Coefficient { get; }

            public float DrainDelay { get; }

            public float AccumulatingRate { get; }

            public float ActiveRate { get; }

            public bool IgnoreWhenActive { get; }
        }
    }
}
