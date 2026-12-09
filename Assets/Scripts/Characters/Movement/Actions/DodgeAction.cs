using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Movement
{
    public sealed class DodgeAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        private readonly DodgeConfig _config;

        private DodgeConfig.Definition _profile;

        private MotionCurve _curve;

        private Vector3 _entryForward;

        private float _midStart;

        private float _midEnd;

        internal double StartInputTime => Request.InputTime;

        internal Vector3 InitialDirection { get; private set; }

        internal bool StartedFast { get; private set; }

        internal float DirectionFacingAngleDelta { get; private set; }

        public override bool ClearQueuedActionOnEnter => _profile != null && _profile.ClearQueuedActionOnEnter;

        protected override float Duration => _profile.Duration;

        protected override ReadOnlySpan<ActionConfig.Window> Windows => _profile == null ? default : _profile.Windows;

        internal DodgeAction(Character owner, DodgeConfig config) : base(owner)
        {
            _config = config;
        }

        public override float GetStartupCost(in ActionRequest request) => _config.GetDefinition(request.Variant).StartupCost;

        public override float GetRecoveryFreeze(in ActionRequest request) => _config.GetDefinition(request.Variant).RecoveryFreeze;

        public float GetStaminaRecoveryMultiplier(float actionTime) => CanInterruptByMovement(actionTime) ? 1f : 0f;

        internal static float PlanarAngle(Vector3 from, Vector3 to)
        {
            double cross = (double)from.z * to.x - (double)from.x * to.z;
            double dot = (double)from.x * to.x + (double)from.z * to.z;
            return (float)(Math.Atan2(Math.Abs(cross), dot) * (180d / Math.PI));
        }

        internal bool CanDerive(Vector3 direction, double inputTime)
        {
            direction.y = 0f;
            double age = inputTime - StartInputTime;
            return IsActive && StartedFast && Request.Variant == DodgeVariant.QuickStep && _config.EnableQuickStepDoubleTapToRoll
                && Owner.WeightClass == WeightClass.Fast && Owner.Motor.Mode == LocomotionMode.Grounded
                && age >= 0d && (float)age <= _config.ButtonDoubleTapWindow && direction.sqrMagnitude > 1e-8f
                && PlanarAngle(InitialDirection, direction) <= _config.DoubleTapAngleThreshold;
        }

        internal Vector3 ResolveQuickStep(Vector3 direction)
        {
            direction.y = 0f;
            if (!(direction.sqrMagnitude > 1e-8f))
            {
                return Vector3.zero;
            }

            Vector3 forward = Owner.Rotation.Forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float angle = Mathf.Atan2(Vector3.Dot(direction, right), Vector3.Dot(direction, forward)) * Mathf.Rad2Deg;
            float spacing = 360f / _config.QuickStepDirections;
            int slot = Mathf.FloorToInt(Mathf.Abs(angle) / spacing + 0.5f);
            float quantized = Mathf.Sign(angle) * slot * spacing;
            if (slot == 0 && Owner.Targeting != null && Owner.Targeting.TryGetTargetOffset(out Vector3 target)
                && target.sqrMagnitude < _config.MinDistanceToTargetForFrontStep * _config.MinDistanceToTargetForFrontStep)
            {
                float side = angle == 0f ? Vector3.Dot(target, right) : angle;
                quantized = side < 0f ? -spacing : spacing;
            }

            return Quaternion.AngleAxis(quantized, Vector3.up) * forward;
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            return _config.GetDefinition(request.Variant) != null;
        }

        protected override void OnStart(in ActionRequest request)
        {
            _profile = _config.GetDefinition(request.Variant);
            _entryForward = Owner.Rotation.Forward;
            InitialDirection = Direction;
            StartedFast = Owner.WeightClass == WeightClass.Fast;
            DirectionFacingAngleDelta = Vector3.SignedAngle(_entryForward, InitialDirection, Vector3.up);
            bool quick = request.Variant == DodgeVariant.QuickStep;
            float speed = quick ? _profile.InitialSpeed
                : Mathf.Clamp(Vector3.Dot(Owner.Motor.PlanarActualVelocity, InitialDirection), 0f, _profile.InitialSpeed);
            _curve = new MotionCurve(_profile, quick, speed);
            foreach (ActionConfig.Window window in Windows)
            {
                if (window.Id == 35)
                {
                    _midStart = window.Start;
                    _midEnd = window.End;
                    break;
                }
            }
        }

        protected override void Tick(float simDt)
        {
            Owner.Movement.BlockMoveThisFrame();
            Vector3 initial = Direction;
            Vector3 input = Owner.Controller != null && Owner.Controller.isActiveAndEnabled ? Owner.Controller.WorldMoveDirection : Vector3.zero;
            Vector3 target = Vector3.zero;
            bool hasTarget = Owner.Targeting != null && Owner.Targeting.TryGetTargetOffset(out target) && target.sqrMagnitude > 1e-8f;
            float bodyYaw = Owner.Rotation.YawDegrees;
            Vector3 displacement;
            if (Request.Variant == DodgeVariant.QuickStep)
            {
                displacement = Travel(Elapsed, StepEndTime, Elapsed == 0f ? Vector3.zero : input);
                Vector3 facing = hasTarget ? target : _entryForward;
                bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, Yaw(facing), _profile.EndFacingSpeed * (StepEndTime - Elapsed));
                SubmitYaw(bodyYaw);
            }
            else
            {
                displacement = AdvanceRoll(input, hasTarget, target, ref bodyYaw);
            }

            Vector3 average = StepRate == 1f && simDt <= 1e-5f ? initial * (float)_curve.Speed(Elapsed)
                : displacement / RealStepSeconds;
            Owner.Movement.SetOverrideVelocityThisFrame(average, Direction * ((float)_curve.Speed(StepEndTime) * StepRate));
        }

        protected override void OnEnd()
        {
            // 跨过整个起身段的大步仍有平均位移，不能让 Motor 的本步实测速成为下一步自主初速。
            if (Request.Variant != DodgeVariant.QuickStep && Owner.Movement.Gait == Gait.Idle)
            {
                Owner.Movement.ClearAutonomousMotion();
            }

            ClearMotion();
        }

        protected override void OnCancel(ActionCancelReason reason)
        {
            ClearMotion();
        }

        private Vector3 AdvanceRoll(Vector3 input, bool hasTarget, Vector3 target, ref float bodyYaw)
        {
            Vector3 displacement = Vector3.zero;
            float time = Elapsed;
            while (time < StepEndTime)
            {
                bool start = time < _midStart;
                bool mid = !start && time < _midEnd;
                float end = start ? Mathf.Min(_midStart, StepEndTime) : mid ? Mathf.Min(_midEnd, StepEndTime) : StepEndTime;
                displacement += Travel(time, end, start ? Vector3.zero : input);
                if (!start)
                {
                    float targetYaw = mid ? Yaw(Direction) - DirectionFacingAngleDelta : Yaw(hasTarget ? target : Direction);
                    float speed = !mid && hasTarget ? _profile.EndFacingSpeed : _profile.DirectionControl;
                    bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, targetYaw, speed * (end - time));
                }

                time = end;
            }

            if (StepEndTime <= _midStart)
            {
                Owner.Rotation.BlockTurnThisFrame();
            }
            else
            {
                SubmitYaw(bodyYaw);
            }

            return displacement;
        }

        private Vector3 Travel(float start, float end, Vector3 input)
        {
            Vector3 middle = Direction;
            if (input.sqrMagnitude > 1e-8f)
            {
                float from = Yaw(Direction);
                float next = Mathf.MoveTowardsAngle(from, Yaw(input), _profile.DirectionControl * (end - start));
                float arc = Mathf.DeltaAngle(from, next);
                Direction = FromYaw(next);
                middle = FromYaw(from + arc * 0.5f);
            }

            return middle * (float)(_curve.Distance(end) - _curve.Distance(start));
        }

        private void SubmitYaw(float bodyYaw)
        {
            // 子段已依次限速，B2 只提交一次合成后的步末朝向。
            Owner.Rotation.RequestFacingThisFrame(FacingSource.Action, FromYaw(bodyYaw), 720f);
        }

        private void ClearMotion()
        {
            _profile = null;
            _curve = default;
            _entryForward = Vector3.zero;
            InitialDirection = Vector3.zero;
            StartedFast = false;
            DirectionFacingAngleDelta = 0f;
            _midStart = 0f;
            _midEnd = 0f;
        }

        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        private static Vector3 FromYaw(float yaw) => Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward;

        internal readonly struct MotionCurve
        {
            private readonly DodgeConfig.Definition _profile;

            private readonly bool _quick;

            private readonly double _initialSpeed;

            private readonly double _scale;

            internal MotionCurve(DodgeConfig.Definition profile, bool quick, float initialSpeed)
            {
                _profile = profile;
                _quick = quick;
                _initialSpeed = initialSpeed;
                ReadOnlySpan<Vector2> keys = profile.DistanceKeys;
                double target = (double)profile.RootMotionMultiplier * keys[keys.Length - 1].y;
                _scale = (target - initialSpeed * profile.EntryIntegral(profile.Duration, quick))
                    / profile.WeightedDistance(profile.Duration, quick);
            }

            internal double Distance(float time)
            {
                double t = Mathf.Clamp(time, 0f, _profile.Duration);
                return _initialSpeed * _profile.EntryIntegral(t, _quick) + _scale * _profile.WeightedDistance(t, _quick);
            }

            internal double Speed(float time)
            {
                if (time < 0f || time > _profile.Duration)
                {
                    return 0d;
                }

                double b = 1d - Math.Min(Math.Max(0d, time) / _profile.RootMotionBlendDuration, 1d);
                if (_quick)
                {
                    b *= b;
                    b *= b;
                }

                ReadOnlySpan<Vector2> keys = _profile.DistanceKeys;
                int index = 1;
                while (index < keys.Length - 1 && time >= keys[index].x)
                {
                    index++;
                }

                Vector2 left = keys[index - 1];
                Vector2 right = keys[index];
                double slope = ((double)right.y - left.y) / ((double)right.x - left.x);
                return _initialSpeed * b + _scale * (1d - b) * _profile.RootMotionMultiplier * slope;
            }
        }
    }
}
