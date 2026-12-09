using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Presentation;
using Game.Items;
using Game.World;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;

namespace Game.Characters.Interaction.Actions
{
    internal sealed class InteractAction : CharacterAction
    {
        private const float QueueWindow = 0.10f;

        private const float ToolStamina = 5f;

        private const float ToolFreeze = 0.50f;

        private InteractableComponent _target;

        private uint _version;

        private uint _generation;

        private InteractionKind _kind;

        private ItemId _tool;

        private int _whisperPhase;

        private float _duration;

        private float _queueStart;

        private float _anchor;

        private float _grabStart;

        private float _exitAt;

        private float _exitDuration;

        private bool _openPending;

        private bool _loopFrame;

        private bool _openExitRequested;

        private bool _anchorResolved;

        protected override float Duration => _duration;

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                Phase phase = Phase.InteractEnter;
                float start = 0f;
                float length = _duration;
                if (_kind == InteractionKind.Chest)
                {
                    (phase, start, length) = ChestPhase();
                }
                else if (_kind == InteractionKind.Whisper && _whisperPhase != 0)
                {
                    phase = Phase.InteractLoop;
                }

                float time = Mathf.Max(0f, Elapsed - start);
                return new RpgPresentationSnapshot(ExecutionId, phase, _tool, time, length, time / length,
                    interaction: _kind, chestGrab: _kind == InteractionKind.Chest && !_openPending);
            }
        }

        internal InteractAction(Character owner) : base(owner)
        {
        }

        public override bool AllowsActionQueueing(float actionTime) =>
            _anchorResolved && actionTime >= _queueStart && actionTime < Duration;

        public override bool CanInterruptByAction(ActionTypeFlags incomingType, float actionTime) =>
            (_anchorResolved || (_kind == InteractionKind.Chest && _grabStart > 0f && !_openPending))
                && (incomingType & (ActionTypeFlags.Dodge | ActionTypeFlags.QuickDodge)) != 0;

        public override float GetStartupCost(in ActionRequest request) =>
            request.Stage4.Target.Kind == InteractionKind.ResourceNode ? ToolStamina : 0f;

        public override float GetRecoveryFreeze(in ActionRequest request) =>
            request.Stage4.Target.Kind == InteractionKind.ResourceNode ? ToolFreeze : -1f;

        internal bool TryExitChest(InteractableComponent target)
        {
            if (target != _target || _kind != InteractionKind.Chest || _openPending || _anchorResolved || _grabStart == 0f)
            {
                return false;
            }

            _openExitRequested = true;
            return true;
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            InteractableComponent target = request.Stage4.Target;
            if (!Owner.Motor.Supported || Owner.Motor.IsSourceFalling || target == null
                || target.StateVersion != request.Stage4.TargetVersion
                || (request.Stage4.TargetGeneration != 0 && target.Generation != request.Stage4.TargetGeneration)
                || !target.CanInteract(Owner))
            {
                return false;
            }

            if (target.Kind == InteractionKind.ResourceNode && Owner.Interaction.ResolveTool(target.ResourceTool) == ItemId.None)
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.ToolRequired, ItemId.None, target.ResourceTool);
                return false;
            }

            return true;
        }

        protected override void OnStart(in ActionRequest request)
        {
            _target = request.Stage4.Target;
            _version = request.Stage4.TargetVersion;
            _generation = _target.Generation;
            _kind = _target.Kind;
            _tool = ItemId.None;
            _whisperPhase = _target.Activated ? 1 : 0;
            _openPending = _kind == InteractionKind.Chest && _target.Chest == InteractableComponent.ChestState.Closed;
            _loopFrame = _openExitRequested = _anchorResolved = false;
            _grabStart = _openPending ? InteractableComponent.ChestOpenEnter : 0f;
            _exitAt = float.PositiveInfinity;
            _exitDuration = InteractableComponent.ChestGrabExit;
            ConfigureTimeline();
            _queueStart = Duration - QueueWindow;
            Owner.Movement.SuppressSprintThisFrame();
        }

        protected override void PrepareStep(float simDt)
        {
            _loopFrame = false;
            if (_openExitRequested)
            {
                _openExitRequested = false;
                _anchorResolved = true;
                _exitAt = Elapsed;
                _exitDuration = InteractableComponent.ChestOpenExit;
                _duration = _exitAt + _exitDuration;
                _queueStart = Duration - QueueWindow;
            }
        }

        protected override void Tick(float simDt)
        {
            Owner.Movement.BlockMoveThisFrame();
            Owner.Movement.SuppressSprintThisFrame();
            if (_target == null || !Owner.Motor.Supported || Owner.Motor.IsSourceFalling || !_target.CanContinue(Owner)
                || (!_anchorResolved && (_target.StateVersion != _version || _target.Generation != _generation)))
            {
                Owner.Actions.CancelCurrent(ActionCancelReason.LostGround);
                return;
            }

            if (_kind != InteractionKind.Whisper)
            {
                Owner.Rotation.RequestAttackFacingThisFrame(Direction, 180f);
            }

            if (_openPending && StepEndTime >= _grabStart && !OpenChest())
            {
                Owner.Actions.CancelCurrent(ActionCancelReason.Replaced);
                return;
            }

            if (!_anchorResolved && StepEndTime >= _anchor)
            {
                _anchorResolved = true;
                CommitAnchor();
            }
        }

        protected override void OnEnd() => ReleaseInteraction(true);

        protected override void OnCancel(ActionCancelReason reason) =>
            ReleaseInteraction(reason is not (ActionCancelReason.Died or ActionCancelReason.Reset));

        private void ConfigureTimeline()
        {
            switch (_kind)
            {
                case InteractionKind.Whisper:
                    _duration = InteractableComponent.WhisperDuration;
                    _anchor = InteractableComponent.WhisperAnchor;
                    break;
                case InteractionKind.Chest:
                    _anchor = _grabStart + InteractableComponent.ChestGrabEnter;
                    _duration = _anchor + InteractableComponent.ChestGrabExit;
                    break;
                case InteractionKind.ResourceNode:
                    (_duration, _anchor) = _target.ResourceTool switch
                    {
                        FarmToolType.Axe => (162747f / 65536f, 62259f / 65536f),
                        FarmToolType.Pickaxe => (163840f / 65536f, 64443f / 65536f),
                        _ => (177020f / 65536f, 169301f / 65536f)
                    };
                    _tool = Owner.Interaction.ResolveTool(_target.ResourceTool);
                    Owner.Interaction.BeginToolVisual(_tool, ExecutionId);
                    break;
                case InteractionKind.Pickup:
                    _duration = InteractableComponent.PickupDuration;
                    _anchor = InteractableComponent.PickupAnchor;
                    break;
            }
        }

        private (Phase Phase, float Start, float Length) ChestPhase()
        {
            if (_openPending)
            {
                return (Phase.InteractEnter, 0f, _grabStart);
            }

            if (_anchorResolved)
            {
                return (Phase.InteractExit, _exitAt, _exitDuration);
            }

            return (_loopFrame ? Phase.InteractLoop : Phase.InteractEnter, _grabStart, InteractableComponent.ChestGrabEnter);
        }

        private bool OpenChest()
        {
            if (!_target.TryOpenChest(Owner, _version, ExecutionId))
            {
                return false;
            }

            _version = _target.StateVersion;
            _openPending = false;
            _loopFrame = true;
            return true;
        }

        private void CommitAnchor()
        {
            switch (_kind)
            {
                case InteractionKind.Whisper:
                    if (!_target.TryCommit(Owner, _version, ExecutionId, _whisperPhase))
                    {
                        Owner.Actions.CancelCurrent(ActionCancelReason.Replaced);
                    }

                    break;
                case InteractionKind.Chest:
                    _exitAt = _anchor;
                    CommitLoot();
                    break;
                case InteractionKind.Pickup:
                    CommitLoot();
                    break;
                case InteractionKind.ResourceNode:
                    float time = Mathf.Max(0f, _anchor - Elapsed) / StepRate;
                    var impact = new ResourceImpactRequest(_target, _generation, Owner, Owner.LifeGeneration,
                        ExecutionId, 0, time, _tool, InteractableComponent.ToolDamage);
                    Owner.Simulation.World.TryQueueResourceImpact(in impact);
                    break;
            }
        }

        private void CommitLoot()
        {
            if (!_target.TryTakeLoot(Owner, _version, ExecutionId))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.InventoryFull, _target.PickupItem);
            }
        }

        private void ReleaseInteraction(bool suppressSprint)
        {
            Owner.Interaction.EndToolVisual(ExecutionId);
            if (suppressSprint)
            {
                Owner.Interaction.SuppressSprint();
            }
        }
    }
}
