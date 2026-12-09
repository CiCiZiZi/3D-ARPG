using UnityEngine;

namespace Game.Characters.Movement
{
    public readonly struct MotionStep
    {
        public Vector3 PlanarVelocity { get; }

        public Vector3 PlanarDisplacement { get; }

        public Vector3 ExtraDisplacement { get; }

        internal bool HasAutonomousDisplacement { get; }

        public MotionStep(Vector3 planarVelocity, Vector3 planarDisplacement, Vector3 extraDisplacement)
            : this(planarVelocity, planarDisplacement, extraDisplacement, true)
        {
        }

        internal MotionStep(Vector3 planarVelocity, Vector3 planarDisplacement, Vector3 extraDisplacement, bool hasAutonomousDisplacement)
        {
            PlanarVelocity = planarVelocity;
            PlanarDisplacement = planarDisplacement;
            ExtraDisplacement = extraDisplacement;
            HasAutonomousDisplacement = hasAutonomousDisplacement;
        }
    }
}
