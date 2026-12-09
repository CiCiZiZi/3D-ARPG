using UnityEngine;

namespace Game.Characters.Controllers
{
    public readonly struct Stage2InputSnapshot
    {
        public Vector2 MoveAxis { get; }

        public bool SprintHeld { get; }

        public bool DodgeHeld { get; }

        public bool JumpHeld { get; }

        public bool LockHeld { get; }

        public bool CrouchHeld { get; }

        public Vector2 TargetSwitchAxis { get; }

        public int TargetSwitchButtonMask { get; }

        public Stage2InputSnapshot(Vector2 moveAxis,
            bool sprintHeld,
            bool dodgeHeld,
            bool jumpHeld,
            bool lockHeld,
            bool crouchHeld,
            Vector2 targetSwitchAxis,
            int targetSwitchButtonMask)
        {
            MoveAxis = moveAxis;
            SprintHeld = sprintHeld;
            DodgeHeld = dodgeHeld;
            JumpHeld = jumpHeld;
            LockHeld = lockHeld;
            CrouchHeld = crouchHeld;
            TargetSwitchAxis = targetSwitchAxis;
            TargetSwitchButtonMask = targetSwitchButtonMask;
        }
    }
}
