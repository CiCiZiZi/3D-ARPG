using System;
using Game.Characters.Core;
using Game.Items;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;

namespace Game.Characters.Combat.Actions
{
    public sealed class ParryAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        private ShieldDefinition _shield;

        private bool _success;

        private float _successOffset;

        internal bool StartupAuthorized { get; private set; }

        protected override float Duration => _success ? _successOffset + _shield.SuccessDuration : _shield.AttemptDuration;

        internal override CombatPresentationSnapshot CombatPresentation => new CombatPresentationSnapshot(null, _shield, default,
            default, _success ? Phase.Success : Phase.Attempt, default, _success ? Elapsed - _successOffset : Elapsed,
            _success ? _shield.SuccessDuration : _shield.AttemptDuration, false);

        internal ParryAction(Character owner) : base(owner)
        {
        }

        public override float GetStartupCost(in ActionRequest request) => Owner.Combat.Config.ParryStartupCost;

        public override float GetRecoveryFreeze(in ActionRequest request) => 0f;

        public float GetStaminaRecoveryMultiplier(float actionTime)
        {
            return (!_success || actionTime >= _successOffset) && CanInterruptByMovement(actionTime) ? 1f : 0f;
        }

        internal bool TryEnterSuccess(ulong expectedExecutionId)
        {
            if (_success || !IsActive || expectedExecutionId != ExecutionId || !StartupAuthorized)
            {
                return false;
            }

            _success = true;
            _successOffset = Elapsed;
            return true;
        }

        internal override bool InWindow(int id, float time, ActionTypeFlags incoming = ActionTypeFlags.All)
        {
            ReadOnlySpan<ActionConfig.Window> windows = _success ? _shield.SuccessWindows : _shield.AttemptWindows;
            foreach (ActionConfig.Window w in windows)
            {
                if (w.Id == id && time >= OnExecutionClock(w.Start) && time < OnExecutionClock(w.End)
                    && (id != 4 || (w.Mask & incoming) != 0))
                {
                    return true;
                }
            }

            return false;
        }

        internal override float NextRecoveryBoundary(float time, float end)
        {
            if (_success && time < _successOffset && _successOffset < end)
            {
                return _successOffset;
            }

            ReadOnlySpan<ActionConfig.Window> windows = _success ? _shield.SuccessWindows : _shield.AttemptWindows;
            foreach (ActionConfig.Window w in windows)
            {
                float start = OnExecutionClock(w.Start);
                float stop = OnExecutionClock(w.End);
                if (start > time && start < end)
                {
                    end = start;
                }

                if (stop > time && stop < end)
                {
                    end = stop;
                }
            }

            return end;
        }

        protected override bool MeetsStartConditions(in ActionRequest request) => Owner.Combat.Shield != null && Owner.Combat.ParryCooldown <= 0f;

        protected override void OnStart(in ActionRequest request)
        {
            _shield = Owner.Combat.Shield;
            _success = false;
            _successOffset = 0f;
            StartupAuthorized = PaidStartup || Owner.Stamina.InfiniteStamina || GetStartupCost(in request) == 0f;
        }

        protected override void Tick(float simDt)
        {
            Owner.Movement.BlockMoveThisFrame();
            Owner.Rotation.BlockTurnThisFrame();
        }

        private float OnExecutionClock(float original) => _success ? _successOffset + (original - _shield.AttemptDuration) : original;
    }
}
