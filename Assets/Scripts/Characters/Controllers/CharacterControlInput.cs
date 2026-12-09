using UnityEngine;

namespace Game.Characters.Controllers
{
    public readonly struct CharacterControlInput
    {
        public Vector2 MoveAxis { get; }

        public bool RunHeld { get; }

        public bool StealthRequested { get; }

        public bool SprintButtonHeld { get; }

        public bool TapReleased { get; }

        public bool HeldOverThreshold { get; }

        public bool DedicatedDodgePressed { get; }

        public bool ManualJumpPressed { get; }

        public bool LockPressed { get; }

        public Vector2 TargetSwitchAxis { get; }

        public int TargetSwitchButtons { get; }

        internal int TargetSwitchHeldMask { get; }

        public double InputTime { get; }

        public double SprintHoldTime { get; }

        public CombatInputFrame Combat { get; }

        internal Stage4InputFrame Stage4 { get; }

        private float ReleaseWindow { get; }

        public CharacterControlInput(Vector2 moveAxis, bool runHeld, bool stealthRequested)
            : this(moveAxis, runHeld, stealthRequested, runHeld, false, runHeld, false, false, false,
                Vector2.zero, 0, 0d, 0d, 0f)
        {
        }

        internal CharacterControlInput(Vector2 moveAxis, bool runHeld, bool stealthRequested, bool sprintButtonHeld,
            bool tapReleased, bool heldOverThreshold, bool dedicatedDodgePressed, bool manualJumpPressed,
            bool lockPressed, Vector2 targetSwitchAxis, int targetSwitchButtons, double inputTime,
            double sprintHoldTime, float releaseWindow, int targetSwitchHeldMask = 0)
            : this(moveAxis, runHeld, stealthRequested, sprintButtonHeld, tapReleased, heldOverThreshold,
                dedicatedDodgePressed, manualJumpPressed, lockPressed, targetSwitchAxis, targetSwitchButtons,
                inputTime, sprintHoldTime, releaseWindow, targetSwitchHeldMask, default)
        {
        }

        internal CharacterControlInput(Vector2 moveAxis, bool runHeld, bool stealthRequested, bool sprintButtonHeld,
            bool tapReleased, bool heldOverThreshold, bool dedicatedDodgePressed, bool manualJumpPressed,
            bool lockPressed, Vector2 targetSwitchAxis, int targetSwitchButtons, double inputTime,
            double sprintHoldTime, float releaseWindow, int targetSwitchHeldMask, in CombatInputFrame combat)
            : this(moveAxis, runHeld, stealthRequested, sprintButtonHeld, tapReleased, heldOverThreshold,
                dedicatedDodgePressed, manualJumpPressed, lockPressed, targetSwitchAxis, targetSwitchButtons,
                inputTime, sprintHoldTime, releaseWindow, targetSwitchHeldMask, combat, default)
        {
        }

        internal CharacterControlInput(Vector2 moveAxis, bool runHeld, bool stealthRequested, bool sprintButtonHeld,
            bool tapReleased, bool heldOverThreshold, bool dedicatedDodgePressed, bool manualJumpPressed,
            bool lockPressed, Vector2 targetSwitchAxis, int targetSwitchButtons, double inputTime,
            double sprintHoldTime, float releaseWindow, int targetSwitchHeldMask, in CombatInputFrame combat,
            in Stage4InputFrame stage4)
        {
            Combat = combat;
            Stage4 = stage4;
            MoveAxis = Vector2.ClampMagnitude(moveAxis, 1f);
            RunHeld = runHeld;
            StealthRequested = stealthRequested;
            SprintButtonHeld = sprintButtonHeld;
            TapReleased = tapReleased;
            HeldOverThreshold = heldOverThreshold;
            DedicatedDodgePressed = dedicatedDodgePressed;
            ManualJumpPressed = manualJumpPressed;
            LockPressed = lockPressed;
            TargetSwitchAxis = targetSwitchAxis;
            TargetSwitchButtons = targetSwitchButtons;
            TargetSwitchHeldMask = targetSwitchHeldMask;
            InputTime = inputTime;
            SprintHoldTime = sprintHoldTime;
            ReleaseWindow = releaseWindow;
        }

        internal CharacterControlInput WithoutStealth()
        {
            return new CharacterControlInput(MoveAxis, RunHeld, false, SprintButtonHeld, TapReleased, HeldOverThreshold,
                DedicatedDodgePressed, ManualJumpPressed, LockPressed, TargetSwitchAxis, TargetSwitchButtons,
                InputTime, SprintHoldTime, ReleaseWindow, TargetSwitchHeldMask, Combat, Stage4);
        }

        internal CharacterControlInput WithoutEdges()
        {
            return new CharacterControlInput(MoveAxis, RunHeld, StealthRequested, SprintButtonHeld, false, HeldOverThreshold,
                false, false, false, TargetSwitchAxis, 0, InputTime, SprintHoldTime, ReleaseWindow, TargetSwitchHeldMask,
                Combat.WithoutEdges(), Stage4.WithoutEdges());
        }

        public bool IsBlockingRun(bool hasTarget)
        {
            return hasTarget && SprintButtonHeld && SprintHoldTime > 0d && SprintHoldTime < ReleaseWindow;
        }
    }
}
