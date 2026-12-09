using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Presentation;
using Game.Items;
using RpgPhase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;

namespace Game.Characters.Combat.Actions
{
    public sealed class BlockAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        private const ActionTypeFlags HeldInterrupts = ActionTypeFlags.Melee | ActionTypeFlags.Parry
            | ActionTypeFlags.Dodge | ActionTypeFlags.QuickDodge;

        private ShieldDefinition _shield;

        private float _heldAt;

        private float _releasedAt;

        internal bool IsTorch { get; private set; }

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                if (!IsTorch)
                {
                    return default;
                }

                Phase phase = PhaseAt(Elapsed);
                RpgPhase kind = phase == Phase.Held ? RpgPhase.TorchHeld
                    : phase == Phase.Warmup ? RpgPhase.TorchWarmup : RpgPhase.Idle;
                return new RpgPresentationSnapshot(ExecutionId, kind, ItemId.Torch,
                    phase == Phase.Held ? Elapsed - _heldAt : Elapsed, _heldAt, 0f);
            }
        }

        protected override float Duration => _releasedAt + _shield.ReleaseDuration;

        internal override CombatPresentationSnapshot CombatPresentation
        {
            get
            {
                Phase phase = PhaseAt(Elapsed);
                float start = phase == Phase.Release ? _releasedAt : phase == Phase.Held ? _heldAt : 0f;
                float duration = phase == Phase.Release ? _shield.ReleaseDuration : phase == Phase.Warmup ? _heldAt : 0f;
                return IsTorch ? default : new CombatPresentationSnapshot(null, _shield, default, default, phase, default, Elapsed - start, duration, false);
            }
        }

        internal BlockAction(Character owner) : base(owner)
        {
        }

        public override bool AllowsActionQueueing(float actionTime) => PhaseAt(actionTime) == Phase.Held;

        public override bool CanInterruptByAction(ActionTypeFlags type, float time)
        {
            return PhaseAt(time) == Phase.Held && (type & HeldInterrupts) != 0;
        }

        public float GetStaminaRecoveryMultiplier(float actionTime) => actionTime < _releasedAt ? _shield.StaminaRecoveryMultiplier : 1f;

        internal override float NextRecoveryBoundary(float time, float end)
        {
            float next = base.NextRecoveryBoundary(time, end);
            if (_heldAt > time && _heldAt < next)
            {
                next = _heldAt;
            }

            return _releasedAt > time && _releasedAt < next ? _releasedAt : next;
        }

        internal override void ObserveControl()
        {
            if (!Owner.Combat.ContinuousBlock && float.IsPositiveInfinity(_releasedAt))
            {
                _releasedAt = Elapsed;
            }
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            return Owner.Combat.OffhandHoldProfile != null && !Owner.Combat.OffhandMustRelease && Owner.Controller.CurrentInput.Combat.BlockHeld
                && (!request.SkipWarmup || Owner.Combat.ContinuousBlock);
        }

        protected override void OnStart(in ActionRequest request)
        {
            _shield = Owner.Combat.OffhandHoldProfile;
            IsTorch = Owner.Combat.HasEffectiveTorch;
            _heldAt = IsTorch ? Owner.Combat.TorchRaiseDuration : request.SkipWarmup ? 0f : _shield.WarmupDuration;
            _releasedAt = float.PositiveInfinity;
            Owner.Combat.BeginShieldHold();
        }

        protected override void Tick(float simDt)
        {
            if (!_shield.AllowMoving)
            {
                Owner.Movement.BlockMoveThisFrame();
            }

            if (!_shield.AllowRunning)
            {
                Owner.Movement.SuppressSprintThisFrame();
            }

            Owner.Rotation.ScaleTurnThisFrame(_shield.RotationSpeedMultiplier);
            if (IsTorch && PhaseAt(StepEndTime) == Phase.Held)
            {
                Owner.Combat.SetTorchRaised(true);
            }
        }

        protected override void OnEnd()
        {
            if (IsTorch)
            {
                Owner.Combat.EndTorchHold();
            }
        }

        protected override void OnCancel(ActionCancelReason reason) => OnEnd();

        private Phase PhaseAt(float time)
        {
            return time >= _releasedAt ? Phase.Release : time < _heldAt ? Phase.Warmup : Phase.Held;
        }
    }
}
