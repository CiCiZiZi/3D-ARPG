using UnityEngine;

namespace Game.Characters.Controllers
{
    internal readonly struct Stage4InputSnapshot
    {
        internal Stage4InputSnapshot(in Stage3InputSnapshot stage3, Stage4InputFrame.Buttons held, Vector3 aimWorldDirection)
        {
            Stage3 = stage3;
            Held = held;
            AimWorldDirection = aimWorldDirection;
        }

        internal Stage3InputSnapshot Stage3 { get; }

        internal Stage4InputFrame.Buttons Held { get; }

        internal Vector3 AimWorldDirection { get; }
    }
}
