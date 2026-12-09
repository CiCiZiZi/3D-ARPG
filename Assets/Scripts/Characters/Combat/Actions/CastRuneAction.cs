using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Interaction;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Items;
using Game.World;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using RuneKind = Game.Characters.Combat.RuneDefinition.RuneKind;

namespace Game.Characters.Combat.Actions
{
    internal sealed class CastRuneAction : CharacterAction, HitboxComponent.ISweepSource
    {
        internal const float ReturnFailDuration = 0.50f;

        private const float ReturnStartDuration = 1.50f;

        private const float ReturnLoopClipDuration = 0.50f;

        private const float QueueWindow = 0.10f;

        private RuneDefinition _rune;

        private WeaponDefinition _weapon;

        private ulong _reservedExecution;

        private float _reservedCost;

        private Quaternion _facing;

        private Vector3 _foot;

        private Vector3 _targetFoot;

        private float _stopRadius;

        private Vector3 _lastToTarget;

        private bool _waitingForReturn;

        private float? _failureStart;

        internal CastRuneAction(Character owner) : base(owner)
        {
        }

        internal bool IsReturnSuccess { get; private set; }

        internal bool CanCommitReturn => IsActive && _waitingForReturn;

        internal bool CanCancelReturn => IsActive && _rune.Kind == RuneKind.Return && !IsReturnSuccess && !_failureStart.HasValue;

        internal bool IsReturnFail => _failureStart.HasValue;

        internal float PowerArmour => Elapsed < Mathf.Min(_rune.DodgeCancelStart, _rune.ActionCancelStart) ? _rune.PowerArmour : 0f;

        protected override float Duration => _failureStart is float time ? time + ReturnFailDuration : _rune.Duration;

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                if (_rune.Kind != RuneKind.Return)
                {
                    return Present(Phase.RuneCast, Elapsed, Duration);
                }

                if (_failureStart is float failTime)
                {
                    return Present(Phase.ReturnFail, Elapsed - failTime, ReturnFailDuration);
                }

                if (IsReturnSuccess)
                {
                    return Present(Phase.ReturnSuccess, Elapsed - _rune.Anchor, _rune.Duration - _rune.Anchor);
                }

                return Elapsed < ReturnStartDuration
                    ? Present(Phase.ReturnStart, Elapsed, ReturnStartDuration)
                    : Present(Phase.ReturnLoop, Elapsed - ReturnStartDuration, ReturnLoopClipDuration);
            }
        }

        ulong HitboxComponent.ISweepSource.ExecutionId => ExecutionId;

        AttackDefinition HitboxComponent.ISweepSource.Definition => _rune.Attack;

        WeaponDefinition HitboxComponent.ISweepSource.ActiveWeapon => _weapon;

        float HitboxComponent.ISweepSource.FrameLocalStart => Elapsed;

        public override bool AllowsActionQueueing(float actionTime)
        {
            return (_rune.Kind != RuneKind.Return || IsReturnSuccess)
                && actionTime >= Duration - QueueWindow && actionTime < Duration;
        }

        public override bool CanInterruptByAction(ActionTypeFlags incomingType, float actionTime)
        {
            bool dodge = (incomingType & (ActionTypeFlags.Dodge | ActionTypeFlags.QuickDodge)) != 0;
            return _rune.Kind != RuneKind.Return
                && (dodge ? actionTime >= _rune.DodgeCancelStart : _weapon != null && actionTime >= _rune.ActionCancelStart);
        }

        internal override bool TryReserveStartup(in ActionRequest request, ulong executionId)
        {
            _reservedCost = request.Stage4.Rune.FocusCost;
            _reservedExecution = executionId;
            return executionId != 0;
        }

        internal override void CommitStartup(ulong executionId)
        {
            if (_reservedExecution != executionId || !Owner.Focus.TrySpend(_reservedCost))
            {
                throw new InvalidOperationException("符文启动预留与已校验的专注余额不符。");
            }

            ReleaseStartup(executionId);
        }

        internal override void ReleaseStartup(ulong executionId)
        {
            if (_reservedExecution == executionId)
            {
                _reservedExecution = 0;
                _reservedCost = 0f;
            }
        }

        internal bool TryCancelReturn()
        {
            if (!CanCancelReturn)
            {
                return false;
            }

            BeginReturnFailure(Elapsed);
            return true;
        }

        internal void NotifyReturnCommitted(ulong executionId)
        {
            if (CanCommitReturn && ExecutionId == executionId)
            {
                _waitingForReturn = false;
                IsReturnSuccess = true;
            }
        }

        internal void FailReturn(Stage4Feedback.Reason reason)
        {
            if (TryCancelReturn())
            {
                Owner.Actions.ReportStage4Feedback(reason, ItemId.None);
            }
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            RuneDefinition rune = request.Stage4.Rune;
            if (rune == null || !Owner.Motor.Supported)
            {
                return false;
            }

            if (rune.RequiredWeapon != ItemId.None && (Owner.Equipment.Current.Right?.Id != rune.RequiredWeapon
                || Owner.Equipment.LoadoutVersion != request.Stage4.LoadoutVersion || Owner.Combat.Weapon == null))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.WrongWeapon, rune.RequiredWeapon);
                return false;
            }

            if (rune.Kind == RuneKind.Return && !Owner.Interaction.IsRegistered(request.Stage4.Target))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.NoWhisperRegistered, ItemId.None);
                return false;
            }

            if (!Owner.Focus.CanSpend(rune.FocusCost))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.NoFocus, rune.RequiredWeapon);
                return false;
            }

            return true;
        }

        protected override void OnStart(in ActionRequest request)
        {
            _rune = request.Stage4.Rune;
            _weapon = _rune.RequiredWeapon != ItemId.None ? Owner.Combat.Weapon : null;
            _facing = Quaternion.LookRotation(Direction);
            if (_weapon != null)
            {
                Owner.Combat.BeginAttack(ExecutionId);
            }
        }

        protected override void Tick(float simDt)
        {
            Owner.Movement.BlockMoveThisFrame();
            if (_weapon != null)
            {
                TickWeaponRune(simDt);
            }
            else if (_rune.Kind == RuneKind.Heal && Elapsed < _rune.Anchor && StepEndTime >= _rune.Anchor)
            {
                Owner.Health.Heal(Owner.Stats.GetStat(StatType.Healing, 40f));
            }
            else if (CanCancelReturn && !_waitingForReturn && StepEndTime >= _rune.Anchor)
            {
                SubmitReturn();
            }
        }

        protected override void OnEnd() => ClearCast();

        protected override void OnCancel(ActionCancelReason reason) => ClearCast();

        Pose HitboxComponent.ISweepSource.RootAt(float time) => new Pose(_foot + Displacement(time), _facing);

        float HitboxComponent.ISweepSource.NextMotionKey(float time, float end) => _rune.Attack.NextLogicRootKey(time, end);

        float HitboxComponent.ISweepSource.TurnRadians(float from, float to) => 0f;

        private RpgPresentationSnapshot Present(Phase phase, float time, float duration)
        {
            return new RpgPresentationSnapshot(ExecutionId, phase, _rune.RequiredWeapon, time, duration,
                time / duration, rune: _rune.Kind);
        }

        private void TickWeaponRune(float simDt)
        {
            CharacterSimulationManager scene = Owner.Simulation;
            _foot = scene != null ? scene.StartFoot(Owner) : Owner.Motor.FootPosition;
            SetTarget(scene);
            Owner.Rotation.RequestAttackFacingThisFrame(Direction, Mathf.Min(180f, 720f * simDt));
            Vector3 velocity = RootVelocity(StepEndTime);
            Vector3 average = StepRate == 1f && StepEndTime == Elapsed ? velocity : Displacement(StepEndTime) / RealStepSeconds;
            Owner.Movement.SetOverrideVelocityThisFrame(average, StepEndTime < Duration ? velocity * StepRate : Vector3.zero);

            RpgStrikeSnapshot strike = Owner.Combat.CaptureStrike(_rune.RequiredWeapon, DamageDelivery.WeaponRune,
                _rune.School, DamageFlags.SpecialAttack, false, _weapon.FocusGainOnHit);
            Owner.Combat.Hitbox.TickSweep(_rune.Attack, ExecutionId, Elapsed, StepEndTime, in strike);
        }

        private void SetTarget(CharacterSimulationManager scene)
        {
            Character target = Owner.Targeting?.CurrentTarget is TargetableMarker marker ? marker.Owner : null;
            _stopRadius = 0f;
            if (target != null && target.IsAlive && Owner.Combat.IsHostile(target) && target.Simulation == scene)
            {
                _targetFoot = scene != null ? scene.StartFoot(target) : target.Motor.FootPosition;
                _stopRadius = _rune.Attack.OptimalDistance + Owner.Combat.Radius + target.Combat.Radius;
                Vector3 toTarget = _targetFoot - _foot;
                toTarget.y = 0f;
                _lastToTarget = toTarget.normalized;
            }
        }

        private Vector3 Displacement(float time)
        {
            AttackDefinition attack = _rune.Attack;
            Vector3 result = Vector3.zero;
            float from = Elapsed;
            while (from < time)
            {
                float end = attack.NextLogicRootKey(from, time);
                Vector3 delta = PlanarWorld(attack.EvaluateLogicRoot(end) - attack.EvaluateLogicRoot(from));
                result += _stopRadius > 0f
                    ? AttackAction.LimitRootTravel(_foot + result, delta, _targetFoot, _stopRadius, _lastToTarget, Direction)
                    : delta;
                from = end;
            }

            return AttackAction.ClipRootToWorld(Owner, _foot, result);
        }

        private Vector3 RootVelocity(float time)
        {
            Vector3 velocity = PlanarWorld(_rune.Attack.LogicRootVelocity(time));
            return _stopRadius > 0f
                ? AttackAction.LimitRootAtBoundary(_foot + Displacement(time), velocity, _targetFoot, _stopRadius, _lastToTarget, Direction)
                : velocity;
        }

        private Vector3 PlanarWorld(Vector3 local)
        {
            local.y = 0f;
            return _facing * local;
        }

        private void SubmitReturn()
        {
            InteractableComponent whisper = Request.Stage4.Target;
            if (!Owner.Interaction.IsRegistered(whisper))
            {
                BeginReturnFailure(_rune.Anchor);
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.NoWhisperRegistered, ItemId.None);
                return;
            }

            if (!whisper.TryGetSafeSpawnPose(Owner, out Pose pose))
            {
                BeginReturnFailure(_rune.Anchor);
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.BlockedDestination, ItemId.None);
                return;
            }

            _waitingForReturn = true;
            if (Owner.Simulation != null && Owner.Simulation.QueueReturnTeleport(Owner, pose.position, ExecutionId))
            {
                StepEndTime = _rune.Anchor;
            }
            else
            {
                BeginReturnFailure(_rune.Anchor);
            }
        }

        private void BeginReturnFailure(float time)
        {
            _waitingForReturn = false;
            _failureStart = time;
            StepEndTime = Mathf.Min(StepEndTime, Duration);
        }

        private void ClearCast()
        {
            _rune = null;
            _weapon = null;
            _waitingForReturn = false;
            _failureStart = null;
            IsReturnSuccess = false;
        }
    }
}
