using UnityEngine;
using Game.Characters.Core;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game.Characters.Combat.Actions
{
    public sealed class HitReactionAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        private HitReactionRequest _reaction;

        private float _getUpAt;

        internal Reaction Kind => _reaction.Kind;

        internal bool KnockedUp => _reaction.KnockUpSpeed > 0f;

        protected override float Duration => Kind == Reaction.Knockdown ? _getUpAt + Owner.Combat.Poise.GetUpDuration : _reaction.Duration;

        internal override CombatPresentationSnapshot CombatPresentation
        {
            get
            {
                Phase phase = Kind != Reaction.Knockdown ? Phase.Hit : Elapsed >= _getUpAt ? Phase.KnockdownGetUp
                    : Elapsed >= _reaction.Duration ? Phase.KnockdownHold : Phase.KnockdownFall;
                float local = phase == Phase.KnockdownGetUp ? Elapsed - _getUpAt : Mathf.Min(Elapsed, _reaction.Duration);
                float duration = phase == Phase.KnockdownGetUp ? Owner.Combat.Poise.GetUpDuration : _reaction.Duration;
                return new CombatPresentationSnapshot(null, Owner.Combat.Shield, default, Kind, phase, _reaction.Direction,
                    local, duration, false);
            }
        }

        internal HitReactionAction(Character owner) : base(owner)
        {
        }

        internal void Configure(in HitReactionRequest reaction) => _reaction = reaction;

        public override bool AllowsActionQueueing(float time) => time >= Duration - 0.10f && time < Duration;

        public float GetStaminaRecoveryMultiplier(float actionTime)
        {
            return Kind == Reaction.Block || Kind == Reaction.BrokenBlock || Kind == Reaction.Recoiled || Kind == Reaction.Parried ? 0f : 0.50f;
        }

        protected override void OnStart(in ActionRequest request)
        {
            _getUpAt = float.PositiveInfinity;
            if (Kind == Reaction.Knockdown && _reaction.KnockUpSpeed > 0f)
            {
                Owner.Motor.RequestKnockupThisFrame(ExecutionId, _reaction.KnockUpSpeed);
            }

            if (Kind == Reaction.BrokenBlock)
            {
                Owner.Stamina.FreezeRecovery(_reaction.Duration);
            }

            SubmitConstraints();
        }

        internal override bool CanFinishMotionStep(bool landed)
        {
            if (Kind == Reaction.Knockdown && float.IsPositiveInfinity(_getUpAt)
                && Elapsed >= _reaction.Duration && Owner.Combat.Settled)
            {
                _getUpAt = Elapsed;
            }

            return AtEnd;
        }

        protected override void PrepareStep(float simDt)
        {
            if (Kind == Reaction.Knockdown && float.IsPositiveInfinity(_getUpAt)
                && Elapsed + simDt >= _reaction.Duration && Owner.Combat.Settled)
            {
                _getUpAt = Mathf.Max(Elapsed, _reaction.Duration);
            }
        }

        protected override void Tick(float simDt)
        {
            SubmitConstraints();
            CombatConfig config = Owner.Combat.Config;
            float kick = config.GetKickDisplacement(_reaction.KickDistance, StepEndTime)
                - config.GetKickDisplacement(_reaction.KickDistance, Elapsed);
            Owner.Movement.AddDisplacementThisFrame(_reaction.TravelDirection * kick);
        }

        private void SubmitConstraints()
        {
            Owner.Movement.BlockMoveThisFrame();
            Owner.Rotation.BlockTurnThisFrame();
        }
    }
}
