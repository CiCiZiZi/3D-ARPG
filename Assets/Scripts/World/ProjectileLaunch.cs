using UnityEngine;
using Game.Characters.Combat;

namespace Game.World
{
    internal readonly struct ProjectileLaunch
    {
        internal ProjectileLaunch(Vector3 position, Vector3 initialVelocity, float radius, float lifetime, float gravity,
            float frameOffset, in RpgStrikeSnapshot strike, float baseDamage, float poiseDamage, bool knockdown, bool obstructed = false,
            bool charged = false)
        {
            Position = position;
            InitialVelocity = initialVelocity;
            Radius = radius;
            Lifetime = lifetime;
            Gravity = gravity;
            FrameOffset = frameOffset;
            Strike = strike;
            BaseDamage = baseDamage;
            PoiseDamage = poiseDamage;
            Knockdown = knockdown;
            Obstructed = obstructed;
            Charged = charged;
        }

        internal Vector3 Position { get; }

        internal Vector3 InitialVelocity { get; }

        internal float Radius { get; }

        internal float Lifetime { get; }

        internal float Gravity { get; }

        internal float FrameOffset { get; }

        internal RpgStrikeSnapshot Strike { get; }

        internal float BaseDamage { get; }

        internal float PoiseDamage { get; }

        internal bool Knockdown { get; }

        internal bool Obstructed { get; }

        internal bool Charged { get; }
    }
}
