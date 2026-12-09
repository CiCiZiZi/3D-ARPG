using UnityEngine;

namespace Game.World
{
    internal readonly struct PlatformMotionSample
    {
        internal int StableId { get; }

        internal Pose Previous { get; }

        internal Pose Current { get; }

        internal Vector3 FootDelta { get; }

        internal float YawDelta { get; }

        internal PlatformMotionSample(int stableId, Pose previous, Pose current, Vector3 footDelta, float yawDelta)
        {
            StableId = stableId;
            Previous = previous;
            Current = current;
            FootDelta = footDelta;
            YawDelta = yawDelta;
        }
    }
}
