using UnityEngine;
using Game.World;

namespace Game.Characters.Movement
{
    internal readonly struct ClimbPlan
    {
        internal Vector3 StartFoot { get; }

        internal Vector3 TargetFoot { get; }

        internal Vector3 Outward { get; }

        internal LadderComponent Ladder { get; }

        internal LadderState EntryState { get; }

        internal int EdgeIndex { get; }

        internal uint Version { get; }

        internal ClimbPlan(Vector3 startFoot, Vector3 targetFoot, Vector3 outward, LadderComponent ladder,
            LadderState entryState, int edgeIndex, uint version)
        {
            StartFoot = startFoot;
            TargetFoot = targetFoot;
            Outward = outward;
            Ladder = ladder;
            EntryState = entryState;
            EdgeIndex = edgeIndex;
            Version = version;
        }
    }
}
