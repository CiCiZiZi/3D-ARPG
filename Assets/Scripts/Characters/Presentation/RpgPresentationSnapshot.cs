using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Items;
using Game.World;

namespace Game.Characters.Presentation
{
    internal readonly struct RpgPresentationSnapshot
    {
        internal RpgPresentationSnapshot(ulong executionId, PhaseKind phase, ItemId item,
            float time, float duration, float progress, ulong failureExecutionId, bool shatter)
            : this(executionId, phase, item, time, duration, progress, default, default, failureExecutionId, 0f, shatter)
        {
        }

        internal RpgPresentationSnapshot(ulong executionId, PhaseKind phase, ItemId item,
            float time, float duration, float progress, Stage4ActionCommand.BowMode mode = default,
            RuneDefinition.RuneKind rune = default, ulong failureExecutionId = 0, float failureRemaining = 0f, bool shatter = false,
            InteractionKind interaction = default, bool chestGrab = false, int edgeIndex = -1,
            LadderState ladder = LadderState.Inactive, LadderSegment ladderMotion = LadderSegment.None)
        {
            ExecutionId = executionId;
            Phase = phase;
            Item = item;
            Time = time;
            Duration = duration;
            Progress = progress;
            Mode = mode;
            Rune = rune;
            FailureExecutionId = failureExecutionId;
            FailureRemaining = failureRemaining;
            Shatter = shatter;
            Interaction = interaction;
            ChestGrab = chestGrab;
            EdgeIndex = edgeIndex;
            Ladder = ladder;
            LadderMotion = ladderMotion;
        }

        internal RpgPresentationSnapshot(ulong executionId, PhaseKind phase, ItemId item, float time, float duration,
            float progress, ulong failureExecutionId, bool shatter, int edgeIndex, LadderState ladder, LadderSegment ladderMotion)
            : this(executionId, phase, item, time, duration, progress, default, default, failureExecutionId, 0f, shatter,
                default, false, edgeIndex, ladder, ladderMotion)
        {
        }

        internal ulong ExecutionId { get; }

        internal PhaseKind Phase { get; }

        internal ItemId Item { get; }

        internal float Time { get; }

        internal float Duration { get; }

        internal float Progress { get; }

        internal Stage4ActionCommand.BowMode Mode { get; }

        internal RuneDefinition.RuneKind Rune { get; }

        internal ulong FailureExecutionId { get; }

        internal float FailureRemaining { get; }

        internal bool Shatter { get; }

        internal InteractionKind Interaction { get; }

        internal bool ChestGrab { get; }

        internal int EdgeIndex { get; }

        internal LadderState Ladder { get; }

        internal LadderSegment LadderMotion { get; }

        internal RpgPresentationSnapshot WithReturnFailure(ulong executionId, float remaining)
        {
            return new RpgPresentationSnapshot(ExecutionId, Phase, Item, Time, Duration, Progress, Mode, Rune,
                executionId, remaining, Shatter, Interaction, ChestGrab, EdgeIndex, Ladder, LadderMotion);
        }

        internal enum PhaseKind
        {
            Idle,
            TorchWarmup,
            TorchHeld,
            TorchAttack,
            BowAim,
            BowWindup,
            BowFullHold,
            BowRelease,
            MeleeWindup,
            MeleeStartup,
            MeleeActive,
            MeleeRecovery,
            RuneCast,
            ReturnStart,
            ReturnLoop,
            ReturnSuccess,
            ReturnFail,
            InteractEnter,
            InteractLoop,
            FrozenShatter,
            ItemStart,
            ItemAim,
            ItemCommit,
            InteractExit,
            Edge,
            Ladder
        }

        internal enum LadderSegment
        {
            None,
            SlowDown,
            SlideEnter,
            SlideToIdleRight,
            SlideToIdleLeft
        }
    }
}
