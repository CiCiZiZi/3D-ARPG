using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Movement
{
    // 负责控制角色自身的朝向，让角色根据移动方向或者其他行为指定的方向进行旋转。
    [DisallowMultipleComponent]
    public sealed class CharacterRotationComponent : CharacterComponentBase
    {
        private const float MinimumDirectionSquared = 0.5625f; // 设置最小方向向量长度平方阈值，0.5625等于0.75的平方

        private const float MinimumStepRadians = 65f / 65536f; // 设置最小旋转步长，防止单帧旋转角度过小

        private bool _frameTurnBlocked; // 记录当前帧是否禁止角色旋转

        private Vector3 _actionDirection;

        private Vector3 _lockDirection;

        private bool _hasAttackFacing;

        private Vector3 _attackDirection;

        private float _attackAngleBudget;

        private float _turnMultiplier = 1f;

        private float _actionTurnSpeed;

        private float _lockTurnSpeed;

        private float _platformYaw;

        public float YawDegrees { get; private set; } // 保存角色当前绕Y轴旋转的角度，单位为度

        public Vector3 Forward => Quaternion.Euler(0f, YawDegrees, 0f) * Vector3.forward; // 根据当前Y轴旋转角度计算角色面朝的世界方向

        protected override void OnInitialize()
        {
            ResetComponent();
        }

        public override void ResetComponent()
        {
            BeginFrameIntent();
            YawDegrees = transform.eulerAngles.y;
        }

        internal void BeginFrameIntent()
        {
            _frameTurnBlocked = false;
            _turnMultiplier = 1f;
            _hasAttackFacing = false;
            _actionDirection = Vector3.zero;
            _lockDirection = Vector3.zero;
            _platformYaw = 0f;
        }

        internal void BlockTurnThisFrame()
        {
            _frameTurnBlocked = true;
        }

        internal void RequestFacingThisFrame(FacingSource source, Vector3 worldDirection, float maxDegreesPerSecond)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude <= 1e-8f)
            {
                return;
            }

            float speed = Mathf.Clamp(maxDegreesPerSecond, 0f, 720f);
            if (source == FacingSource.Action)
            {
                _actionDirection = worldDirection.normalized;
                _actionTurnSpeed = speed;
            }
            else if (source == FacingSource.LockOn)
            {
                _lockDirection = worldDirection.normalized;
                _lockTurnSpeed = speed;
            }
        }

        internal void RequestAttackFacingThisFrame(Vector3 worldDirection, float maxDeltaDegrees)
        {
            _hasAttackFacing = true;
            _attackDirection = worldDirection;
            _attackAngleBudget = maxDeltaDegrees;
        }

        internal float PreviewAttackYaw(Vector3 worldDirection, float maxDeltaDegrees)
        {
            worldDirection.y = 0f;
            if (_frameTurnBlocked || Owner.Motor.IsSourceFalling || Owner.StatusEffects?.IsFrozen == true || !(maxDeltaDegrees > 0f)
                || worldDirection.sqrMagnitude <= 1e-8f)
            {
                return YawDegrees;
            }

            return TurnTowards(worldDirection, maxDeltaDegrees);
        }

        internal void ScaleTurnThisFrame(float multiplier) => _turnMultiplier = multiplier;

        internal void RequestPlatformYawThisFrame(float deltaYaw) => _platformYaw = deltaYaw;

        internal float PreviewFrameYaw(float simDt) => ResolveYaw(simDt, true);

        internal void ApplyTeleportRotation(Quaternion rotation) => CommitYaw(rotation.eulerAngles.y);

        internal void Tick(float simDt)
        {
            float yaw = ResolveYaw(simDt, false) + _platformYaw;
            CommitYaw(_platformYaw == 0f ? yaw : Mathf.Repeat(yaw, 360f));
        }

        private float ResolveYaw(float simDt, bool preview)
        {
            if (simDt <= 0f || _frameTurnBlocked || Owner.Motor.IsSourceFalling || Owner.StatusEffects?.IsFrozen == true)
            {
                return YawDegrees;
            }

            if (_hasAttackFacing)
            {
                return PreviewAttackYaw(_attackDirection, _attackAngleBudget);
            }

            CharacterMovementComponent movement = Owner.Movement;
            float actionDt = simDt * Owner.StatusTimeScale;
            Vector3 direction;
            float maxDegrees;
            if (_actionDirection.sqrMagnitude > 0f)
            {
                direction = _actionDirection;
                maxDegrees = _actionTurnSpeed * actionDt;
            }
            else if (_lockDirection.sqrMagnitude > 0f)
            {
                direction = _lockDirection;
                maxDegrees = _lockTurnSpeed * actionDt;
            }
            else
            {
                direction = preview ? movement.PreviewAutonomousFacingDirection(simDt)
                    : (movement.HasFacingOverride ? movement.DesiredFacing : movement.PlanarVelocity);
                float deltaRad = Mathf.Min(720f, movement.Config.RotationChangeSpeed) * Mathf.Deg2Rad * actionDt;
                if (direction.sqrMagnitude < MinimumDirectionSquared || deltaRad <= MinimumStepRadians)
                {
                    return YawDegrees;
                }

                maxDegrees = deltaRad * Mathf.Rad2Deg;
            }

            return TurnTowards(direction, Mathf.Min(maxDegrees * _turnMultiplier, 720f * actionDt));
        }

        private float TurnTowards(Vector3 direction, float maxDegrees)
        {
            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            return Mathf.Repeat(Mathf.MoveTowardsAngle(YawDegrees, targetYaw, maxDegrees), 360f);
        }

        private void CommitYaw(float yaw)
        {
            if (yaw != YawDegrees)
            {
                YawDegrees = yaw;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }
    }
}
