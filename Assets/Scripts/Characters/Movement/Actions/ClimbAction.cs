using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Presentation;
using Game.Items;
using Game.World;

namespace Game.Characters.Movement.Actions
{
    internal sealed class ClimbAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        internal const float KickCommitTime = 0.60f;

        internal const float SlideEntryTime = 10f / 60f;

        private const float SlideIdleTime = 40f / 60f;

        private const float KickDuration = 74f / 60f;

        private const float AlignmentSpeed = 4f;

        private const float ExitQueueWindow = 0.10f;

        private const double CycleTravel = ClimbConfig.LadderCycleTravel;

        private const double ClimbAcceleration = 7.0;

        private const double SlideAcceleration = 20.0;

        private const double SlideMaxSpeed = 6.0;

        private readonly ClimbConfig _config;

        private ClimbPlan _plan;

        private ClimbConfig.EdgeProfile _edge;

        private bool _greatsword;

        private bool _entered;

        private bool _complete;

        private LadderState _state;

        private RpgPresentationSnapshot.LadderSegment _segment;

        private double _stateTime;

        private double _phase;

        private double _axisDistance;

        private double _axisSpeed;

        private Vector3 _expectedFoot;

        private Vector3 _transitionStart;

        protected override float Duration => _plan.EdgeIndex >= 0 ? _edge.Duration : float.PositiveInfinity;

        internal override RpgPresentationSnapshot RpgPresentation => BuildPresentation();

        internal ClimbAction(Character owner) : base(owner)
        {
            _config = owner.Actions.ClimbConfig;
        }

        public float GetStaminaRecoveryMultiplier(float actionTime) => 0f;

        public override bool AllowsActionQueueing(float actionTime)
        {
            if (_plan.EdgeIndex >= 0)
            {
                return actionTime >= _edge.InterruptibleTime && actionTime < _edge.Duration;
            }

            return IsLadderExit && _stateTime >= StateDuration - ExitQueueWindow && _stateTime < StateDuration;
        }

        internal override bool CanFinishMotionStep(bool landed) => !_entered || _complete;

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            return Owner.StatusEffects?.IsFrozen != true && Owner.Motor.CanStartClimb(request.Stage4.Climb);
        }

        protected override void OnStart(in ActionRequest request)
        {
            _plan = request.Stage4.Climb;
            _greatsword = Owner.Equipment?.Current.Right?.Id == ItemId.Greatsword;
            _edge = _plan.EdgeIndex >= 0 ? _config.GetEdge(_plan.EdgeIndex, _greatsword) : default;
            _axisDistance = _plan.EntryState == LadderState.GetOnBottom || _plan.Ladder == null ? 0d : AxisLength;
            _phase = _axisSpeed = _stateTime = 0d;
            _complete = false;
            _state = _plan.EntryState;
            _segment = RpgPresentationSnapshot.LadderSegment.None;
            _expectedFoot = _transitionStart = _plan.StartFoot;
            _entered = Owner.Motor.TryEnterClimbing(ExecutionId, in _plan);
            Owner.Movement.ClearAutonomousMotion();
        }

        protected override void Tick(float simDt)
        {
            if (!_entered)
            {
                return;
            }

            Owner.Movement.BlockMoveThisFrame();
            float rotationSpeed = _plan.EdgeIndex >= 0 ? _edge.RotationSpeed : _state == LadderState.KickDown ? 360f : 720f;
            Owner.Rotation.RequestFacingThisFrame(FacingSource.Action, -_plan.Outward, rotationSpeed);
            Vector3 before = _expectedFoot;
            if (_plan.EdgeIndex >= 0)
            {
                AdvanceEdge();
            }
            else
            {
                float axis = Owner.Controller != null ? Owner.Controller.CurrentInput.MoveAxis.y : 0f;
                bool sprint = Owner.Controller != null && Owner.Controller.CurrentInput.SprintButtonHeld;
                AdvanceLadder(simDt, axis, sprint);
            }

            Owner.Motor.SubmitClimb(ExecutionId, in _plan, _expectedFoot - before, _complete);
        }

        protected override void OnEnd()
        {
            Owner.Motor.ExitClimbing(ExecutionId, false);
            Owner.Movement.ClearPreviousStepGait();
        }

        protected override void OnCancel(ActionCancelReason reason)
        {
            Owner.Motor.ExitClimbing(ExecutionId, false);
            Owner.Movement.ClearAutonomousMotion();
            Owner.Movement.ClearPreviousStepGait();
        }

        private bool IsLadderExit => _state is LadderState.GetOffTop or LadderState.GetOffBottom;

        private float AxisLength => Vector3.Distance(_plan.Ladder.Bottom, _plan.Ladder.Top);

        private float StateDuration => _state switch
        {
            LadderState.GetOnTopFromRight or LadderState.GetOnTopFromLeft => 79f / 60f,
            LadderState.GetOnBottom => 28f / 60f,
            LadderState.GetOffTop => 72f / 60f,
            LadderState.GetOffBottom => 22f / 60f,
            LadderState.KickDown => KickDuration,
            _ => 0f
        };

        private void AdvanceEdge()
        {
            float liftedY = _plan.TargetFoot.y + Owner.Movement.Config.SkinWidth;
            float y = _plan.StartFoot.y + (liftedY - _plan.StartFoot.y) * ClimbConfig.Smooth01(StepEndTime / _edge.ScalableYEnd);
            float progress = ClimbConfig.Smooth01((StepEndTime - _edge.ScalableYEnd) / (_edge.Duration - _edge.ScalableYEnd));
            _expectedFoot = _plan.StartFoot + (_plan.TargetFoot - _plan.StartFoot) * progress;
            _expectedFoot.y = y;
            _complete = StepEndTime >= _edge.Duration;
        }

        private void AdvanceLadder(double remaining, float axis, bool sprint)
        {
            while (remaining > 0d && !_complete)
            {
                if (_plan.Ladder == null || !_plan.Ladder.IsAttached(Owner, ExecutionId, _plan.Version))
                {
                    _complete = true;
                    return;
                }

                if (_state == LadderState.KickDown)
                {
                    AdvanceKick(remaining);
                    return;
                }

                if (StateDuration > 0f)
                {
                    remaining = AdvanceTransition(remaining);
                    continue;
                }

                remaining = AdvanceOnLadder(remaining, axis, sprint);
            }
        }

        private double AdvanceTransition(double remaining)
        {
            float duration = StateDuration;
            double used = Math.Min(remaining, Math.Max(0d, duration - _stateTime));
            _stateTime += used;
            if (IsLadderExit)
            {
                Vector3 exit = _state == LadderState.GetOffTop ? _plan.Ladder.ExitTop : _plan.Ladder.ExitBottom;
                _expectedFoot = _transitionStart + (exit - _transitionStart) * ClimbConfig.Smooth01((float)(_stateTime / duration));
                _complete = _stateTime >= duration;
            }
            else
            {
                _expectedFoot = Vector3.MoveTowards(_expectedFoot, _plan.TargetFoot, AlignmentSpeed * (float)used);
                if (_stateTime >= duration)
                {
                    if ((_plan.TargetFoot - _expectedFoot).sqrMagnitude >= ClimbConfig.PoseTolerance * ClimbConfig.PoseTolerance)
                    {
                        _expectedFoot = Vector3.MoveTowards(_expectedFoot, _plan.TargetFoot, AlignmentSpeed * (float)(remaining - used));
                        return 0d;
                    }

                    SetIdle();
                }
            }

            return remaining - used;
        }

        private void AdvanceKick(double dt)
        {
            double previous = _stateTime;
            _stateTime = Math.Min(KickDuration, _stateTime + dt);
            if (previous < KickCommitTime && _stateTime >= KickCommitTime)
            {
                _plan.Ladder.Deploy(ExecutionId);
            }

            _complete = _stateTime >= KickDuration;
        }

        private double AdvanceOnLadder(double remaining, float axis, bool sprint)
        {
            bool up = axis >= ClimbConfig.DirectionThreshold;
            bool down = axis <= -ClimbConfig.DirectionThreshold;
            if (_segment is RpgPresentationSnapshot.LadderSegment.SlideToIdleRight
                or RpgPresentationSnapshot.LadderSegment.SlideToIdleLeft)
            {
                double used = Math.Min(remaining, SlideIdleTime - _stateTime);
                _stateTime += used;
                if (_stateTime >= SlideIdleTime)
                {
                    SetIdle();
                }

                return remaining - used;
            }

            if (down && sprint)
            {
                return AdvanceSlide(remaining);
            }

            if (!up && !down)
            {
                if (_state == LadderState.SlidingDown)
                {
                    _segment = IsRightFootDown ? RpgPresentationSnapshot.LadderSegment.SlideToIdleRight
                        : RpgPresentationSnapshot.LadderSegment.SlideToIdleLeft;
                    _stateTime = _axisSpeed = 0d;
                    return remaining;
                }

                SetIdle();
                return 0d;
            }

            return AdvanceCycle(remaining, down, up && sprint);
        }

        private double AdvanceCycle(double remaining, bool down, bool fast)
        {
            double speed = _config.LadderSpeed(down, fast);
            if (_state == LadderState.SlidingDown)
            {
                _axisSpeed = Math.Max(_axisSpeed, -speed);
            }

            _state = LadderState.Climbing;
            _segment = down ? RpgPresentationSnapshot.LadderSegment.SlowDown : RpgPresentationSnapshot.LadderSegment.None;
            double target = down ? -speed : speed;
            bool reversing = _axisSpeed * target < 0d;
            double dt = reversing ? Math.Min(remaining, Math.Abs(_axisSpeed) / ClimbAcceleration) : remaining;
            target = reversing ? 0d : target;
            double initial = _axisSpeed;
            double distance = IntegrateSpeed(ref _axisSpeed, target, ClimbAcceleration, dt);
            bool movingDown = reversing ? distance < 0d : down;
            LadderState curve = movingDown ? LadderState.GetOffBottom : LadderState.Climbing;
            double endPhase = _phase + Math.Abs(distance) / CycleTravel;
            double height = AxisLength;
            double startPhase = _phase;
            bool atEnd = _config.ClipLadderPhase(curve, fast, _phase, ref endPhase, _axisDistance, height,
                Math.Sign(distance), out double travel);
            _phase = endPhase;
            SetAxisDistance(Math.Clamp(_axisDistance + travel, 0d, height));
            if (atEnd)
            {
                bool top = _axisDistance == height;
                if (top != down)
                {
                    double used = FindTravelTime(initial, target, ClimbAcceleration, (_phase - startPhase) * CycleTravel, dt);
                    BeginExit(top);
                    return remaining - used;
                }

                _axisSpeed = 0d;
            }

            return remaining - dt;
        }

        private double AdvanceSlide(double remaining)
        {
            if (_state != LadderState.SlidingDown)
            {
                _state = LadderState.SlidingDown;
                _segment = RpgPresentationSnapshot.LadderSegment.SlideEnter;
                _stateTime = _axisSpeed = 0d;
            }

            if (_segment == RpgPresentationSnapshot.LadderSegment.SlideEnter)
            {
                double used = Math.Min(remaining, SlideEntryTime - _stateTime);
                _stateTime += used;
                if (_stateTime >= SlideEntryTime)
                {
                    _segment = RpgPresentationSnapshot.LadderSegment.None;
                }

                return remaining - used;
            }

            double initial = _axisSpeed;
            double distance = -IntegrateSpeed(ref _axisSpeed, -SlideMaxSpeed, SlideAcceleration, remaining);
            if (distance >= _axisDistance)
            {
                double used = FindTravelTime(initial, -SlideMaxSpeed, SlideAcceleration, _axisDistance, remaining);
                _phase += _axisDistance / CycleTravel;
                SetAxisDistance(0d);
                BeginExit(false);
                return remaining - used;
            }

            _phase += distance / CycleTravel;
            SetAxisDistance(_axisDistance - distance);
            return 0d;
        }

        internal static double IntegrateSpeed(ref double speed, double target, double acceleration, double dt)
        {
            double direction = Math.Sign(target - speed);
            double ramp = Math.Min(dt, Math.Abs(target - speed) / acceleration);
            double next = ramp >= Math.Abs(target - speed) / acceleration ? target : speed + direction * acceleration * ramp;
            double distance = (speed + next) * (0.5 * ramp) + next * (dt - ramp);
            speed = next;
            return distance;
        }

        private static double FindTravelTime(double initial, double target, double acceleration, double distance, double upper)
        {
            double lower = 0d;
            for (int i = 0; i < 40; i++)
            {
                double mid = (lower + upper) * 0.5;
                double speed = initial;
                if (Math.Abs(IntegrateSpeed(ref speed, target, acceleration, mid)) >= distance)
                {
                    upper = mid;
                }
                else
                {
                    lower = mid;
                }
            }

            return upper;
        }

        private void SetAxisDistance(double distance)
        {
            _axisDistance = distance;
            Vector3 bottom = _plan.Ladder.Bottom;
            Vector3 axis = _plan.Ladder.Top - bottom;
            _expectedFoot = bottom + axis * (float)(distance / axis.magnitude) + _plan.Outward * LadderComponent.DistanceFromLadder;
        }

        private void BeginExit(bool top)
        {
            _state = top ? LadderState.GetOffTop : LadderState.GetOffBottom;
            _segment = RpgPresentationSnapshot.LadderSegment.None;
            _transitionStart = _expectedFoot;
            _stateTime = _axisSpeed = 0d;
        }

        private void SetIdle()
        {
            _state = IsRightFootDown ? LadderState.IdleRightFootDown : LadderState.IdleLeftFootDown;
            _segment = RpgPresentationSnapshot.LadderSegment.None;
            _stateTime = _axisSpeed = 0d;
        }

        private bool IsRightFootDown => _phase - Math.Floor(_phase) < 0.5d;

        private RpgPresentationSnapshot BuildPresentation()
        {
            if (_plan.EdgeIndex >= 0)
            {
                return new RpgPresentationSnapshot(ExecutionId, RpgPresentationSnapshot.PhaseKind.Edge,
                    _greatsword ? ItemId.Greatsword : default, Elapsed, _edge.Duration,
                    Elapsed / _edge.Duration, 0, false, _plan.EdgeIndex, LadderState.Inactive, _segment);
            }

            float duration = _segment switch
            {
                RpgPresentationSnapshot.LadderSegment.SlideEnter => SlideEntryTime,
                RpgPresentationSnapshot.LadderSegment.SlideToIdleLeft
                    or RpgPresentationSnapshot.LadderSegment.SlideToIdleRight => SlideIdleTime,
                _ => StateDuration
            };
            float progress = duration > 0f ? Mathf.Clamp01((float)(_stateTime / duration)) : (float)(_phase - Math.Floor(_phase));
            return new RpgPresentationSnapshot(ExecutionId, RpgPresentationSnapshot.PhaseKind.Ladder, default,
                (float)_stateTime, duration, progress, 0, false, -1, _state, _segment);
        }
    }
}
