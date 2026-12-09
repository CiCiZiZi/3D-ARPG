using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Movement
{
    public sealed class JumpAction : CharacterAction
    {
        private readonly JumpConfig _config;

        private readonly ActionConfig.Window[] _windows;

        private readonly Collider[] _boxHits = new Collider[16];

        private readonly RaycastHit[] _rayHits = new RaycastHit[16];

        public override bool ClearQueuedActionOnEnter => _config.ClearQueuedActionOnEnter;

        protected override float Duration => _config.InAirSeconds;

        protected override ReadOnlySpan<ActionConfig.Window> Windows => _windows;

        internal JumpAction(Character owner, JumpConfig config) : base(owner)
        {
            _config = config;
            _windows = new[]
            {
                new ActionConfig.Window(10, ActionTypeFlags.All, 0f, config.InAirSeconds),
                new ActionConfig.Window(36, ActionTypeFlags.All, 0f, config.InAirSeconds)
            };
        }

        public override float GetStartupCost(in ActionRequest request) => _config.StartupCost;

        public override float GetRecoveryFreeze(in ActionRequest request) => _config.RecoveryFreeze;

        internal void TryQueueAutomatic(float simDt)
        {
            if (simDt <= 0f || !CanAttemptAutomatic())
            {
                return;
            }

            Vector3 direction = ProbeDirection(Owner.Motor.PlanarActualVelocity.normalized,
                Owner.Controller.WorldMoveDirection, _config.DirectionDotThreshold);
            if (GapIsClear(direction))
            {
                Owner.Actions.TrySubmit(new ActionRequest(ActionRequestKind.AutoJump, DodgeVariant.None, ActionTypeFlags.Default,
                    ActionConfig.AutoJumpPriority, direction, Owner.Controller.CurrentInput.InputTime, 0));
            }
        }

        internal static Vector3 ProbeDirection(Vector3 velocityDirection, Vector3 inputDirection, float dotThreshold)
        {
            return Vector3.Dot(velocityDirection, inputDirection) < dotThreshold ? inputDirection : velocityDirection;
        }

        internal static bool MeetsSpeedAndInput(float inputSquared, float speed, JumpConfig config)
        {
            return inputSquared > config.InputMagnitudeSquaredThreshold && speed > config.PlanarSpeedThreshold;
        }

        internal static void Sample(JumpConfig config, float time, out double distance, out double speed)
        {
            ReadOnlySpan<Vector2> keys = config.DistanceKeys;
            float t = Mathf.Clamp(time, 0f, config.InAirSeconds);
            int index = 1;
            while (index < keys.Length - 1 && t >= keys[index].x)
            {
                index++;
            }

            Vector2 left = keys[index - 1];
            Vector2 right = keys[index];
            speed = ((double)right.y - left.y) / ((double)right.x - left.x);
            distance = left.y + speed * ((double)t - left.x);
            if (time != t)
            {
                speed = 0d;
            }
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            if (request.Kind == ActionRequestKind.ManualJump)
            {
                return Owner.Actions.AllowsManualJump;
            }

            return request.Kind == ActionRequestKind.AutoJump && CanAttemptAutomatic() && GapIsClear(request.Direction.normalized);
        }

        protected override void OnStart(in ActionRequest request)
        {
            Owner.Motor.RequestJumpThisFrame(ExecutionId, _config);
        }

        protected override void Tick(float simDt)
        {
            Sample(_config, Elapsed, out double start, out double startSpeed);
            Sample(_config, StepEndTime, out double end, out double endSpeed);
            float average = (float)(StepRate == 1f && simDt <= 1e-5f ? startSpeed : (end - start) / RealStepSeconds);
            Owner.Movement.BlockMoveThisFrame();
            Owner.Movement.SetOverrideVelocityThisFrame(Direction * average, Direction * ((float)endSpeed * StepRate));
            Owner.Rotation.BlockTurnThisFrame();
        }

        private bool CanAttemptAutomatic()
        {
            CharacterMotorComponent motor = Owner.Motor;
            return Owner.Actions.ActiveExecutionId == 0 && !Owner.Actions.PendingRequest.HasValue && motor.Mode == LocomotionMode.Grounded
                && Owner.Movement.SprintRequestedThisFrame && Owner.Movement.PreviousStepGait == Gait.Run
                && motor.LastStepSeconds > 1e-5f && Owner.Controller != null && Owner.Controller.isActiveAndEnabled
                && MeetsSpeedAndInput(Owner.Controller.CurrentInput.MoveAxis.sqrMagnitude, motor.PlanarActualVelocity.magnitude, _config);
        }

        private bool GapIsClear(Vector3 direction)
        {
            Vector3 foot = Owner.Motor.FootPosition;
            Vector3 ahead = foot + direction * _config.GapZOffset;
            MovementConfig movement = Owner.Movement.Config;
            int rayMask = movement.GroundMask.value | movement.SolidMask.value;
            Vector3 origin = ahead + Vector3.up * _config.RayStartHeight;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit first, _config.GapRayLength, rayMask, QueryTriggerInteraction.Ignore))
            {
                if (!Owner.Motor.IsOwn(first.collider))
                {
                    return false;
                }

                // 自身附件可能盖住射线上的静态地面，复查同一射线的其余命中。
                int hits = Physics.RaycastNonAlloc(origin, Vector3.down, _rayHits, _config.GapRayLength, rayMask, QueryTriggerInteraction.Ignore);
                if (hits == _rayHits.Length)
                {
                    return false;
                }

                for (int index = 0; index < hits; index++)
                {
                    if (!Owner.Motor.IsOwn(_rayHits[index].collider))
                    {
                        return false;
                    }
                }
            }

            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
            return BoxIsClear(foot, rotation, movement.SolidMask) && BoxIsClear(ahead, rotation, movement.SolidMask);
        }

        private bool BoxIsClear(Vector3 foot, Quaternion rotation, int mask)
        {
            Vector3 center = foot + Vector3.up * (_config.BoxHalfExtents.y + _config.BoxBottomClearance);
            int hits = Physics.OverlapBoxNonAlloc(center, _config.BoxHalfExtents, _boxHits, rotation, mask, QueryTriggerInteraction.Ignore);
            if (hits == _boxHits.Length)
            {
                return false;
            }

            for (int index = 0; index < hits; index++)
            {
                if (!Owner.Motor.IsOwn(_boxHits[index]))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
