using System;
using UnityEngine;

namespace Game.Characters.Movement
{
    [CreateAssetMenu(menuName = "Game/Characters/Movement Config", fileName = "MovementConfig")]
    public sealed class MovementConfig : ScriptableObject
    {
        private const double FixedPointUnit = 65536d;

        [Header("地面速度（m/s）")]
        [SerializeField] private float _slowWalkSpeed = 2f;

        [SerializeField] private float _walkSpeed = 2.5f;

        [SerializeField] private float _runSpeed = 6f;

        [SerializeField] private float _stealthSpeedMultiplier = (float)(45875 / FixedPointUnit);

        [SerializeField] private float _movementSpeedScale = 1f;

        [SerializeField] private float _characterScale = 1f;

        [Header("输入与加速")]
        [SerializeField] private float _slowWalkInputThreshold = (float)(6553 / FixedPointUnit);

        [SerializeField] private float _walkRunInputThreshold = (float)(42596 / FixedPointUnit);

        [SerializeField] private float _acceleration = 80f;

        [SerializeField] private float _deceleration = 40f;

        [SerializeField] private float _airDeceleration = 40f;

        [SerializeField] private Vector2[] _airDecelerationKeys =
        {
            new Vector2(100f, 1f),
            new Vector2((float)(20861122 / FixedPointUnit), (float)(217797 / FixedPointUnit)),
            new Vector2((float)(37842752 / FixedPointUnit), (float)(584809 / FixedPointUnit)),
            new Vector2((float)(53535188 / FixedPointUnit), (float)(1241049 / FixedPointUnit)),
            new Vector2((float)(65373204 / FixedPointUnit), (float)(2656907 / FixedPointUnit))
        };

        [SerializeField] private bool _use2DAcceleration;

        [SerializeField] private bool _useInputAveraging = true;

        [SerializeField] private bool _useDirectionSmoothing;

        [SerializeField] private float _directionSmoothTime = 0.25f;

        [SerializeField] private float _directionSmoothMaxRadSpeed = 180f;

        [Header("转向")]
        [SerializeField] private float _rotationChangeSpeed = 720f;

        [SerializeField] private float _heroTurnAngle = 120f;

        [SerializeField] private float _sourceMaxPlanarSpeed;

        [SerializeField] private float _minimalIdleTurnAngle = 10f;

        [SerializeField] private TurnRule[] _genericTurns = Array.Empty<TurnRule>();

        [Header("自然下落")]
        [SerializeField] private float _gravity = 34f;

        [SerializeField] private float _maxFallingSpeed = 25f;

        [SerializeField] private float _startFallingMinHeight = 0.5f;

        [SerializeField] private int _sourceMinUngroundedFrames = 2;

        [SerializeField] private float _fallDamageStartHeight = 7.5f;

        [SerializeField] private float _fallKillHeight = 10f;

        [SerializeField] private float _fallDamageMultiplier = 0.5f;

        [Header("胶囊与探地（m）")]
        [SerializeField] private float _radius = (float)(26214 / FixedPointUnit);

        [SerializeField] private float _height = (float)(122552 / FixedPointUnit);

        [SerializeField] private float _controllerRadiusOverride;

        [SerializeField] private bool _footAtRoot = true;

        [SerializeField] private float _skinWidth = (float)(5242 / FixedPointUnit);

        [SerializeField] private float _groundDetectionSkinWidth = (float)(6553 / FixedPointUnit);

        [SerializeField] private float _edgeProbeRadius = (float)(9830 / FixedPointUnit);

        [SerializeField] private float _minMovementSnap = (float)(3276 / FixedPointUnit);

        [Header("坡面与墙面")]
        [SerializeField] private float _controllerSlopeCos = 0.5f;

        [SerializeField] private float _controllerWallCos = 0.5f;

        [SerializeField] private float _movementSlopeCos = (float)(39321 / FixedPointUnit);

        [SerializeField] private float _movementWallCos = 0.5f;

        [SerializeField] private bool _flattenWallCollisions;

        [Header("离地宽限与参考频率")]
        [SerializeField] private float _ungroundedGraceSeconds = 0.10f;

        [SerializeField] private float _referenceHz = 60f;

        [Header("静态地形层")]
        [SerializeField] private LayerMask _groundMask = -1;

        [SerializeField] private LayerMask _solidMask = -1;

        [Header("动画表现")]
        [SerializeField] private bool _useSlopePostprocess;

        [SerializeField] private bool _blendSpeedParameter;

        [SerializeField] private bool _compensateEntityScale;

        [SerializeField] private bool _enableDirectionalParameters;

        [SerializeField] private float _blendSpeedParameterSpeed = 2f;

        [SerializeField] private float _maxLeanVelocityAngleChangeSpeed = 180f;

        [SerializeField] private float _speedSmoothTime = 0.2f;

        [SerializeField] private float _leanSmoothTime = 0.15f;

        [SerializeField] private float _angleSmoothTime = 0.1f;

        public float SlowWalkSpeed => _slowWalkSpeed;

        public float WalkSpeed => _walkSpeed;

        public float RunSpeed => _runSpeed;

        public float StealthSpeedMultiplier => _stealthSpeedMultiplier;

        public float MovementSpeedScale => _movementSpeedScale;

        public float CharacterScale => _characterScale;

        public float SlowWalkInputThreshold => _slowWalkInputThreshold;

        public float WalkRunInputThreshold => _walkRunInputThreshold;

        public float Acceleration => _acceleration;

        public float Deceleration => _deceleration;

        public float AirDeceleration => _airDeceleration;

        public Vector2[] AirDecelerationKeys => (Vector2[])_airDecelerationKeys.Clone();

        public bool Use2DAcceleration => _use2DAcceleration;

        public bool UseInputAveraging => _useInputAveraging;

        public bool UseDirectionSmoothing => _useDirectionSmoothing;

        public float DirectionSmoothTime => _directionSmoothTime;

        public float DirectionSmoothMaxRadSpeed => _directionSmoothMaxRadSpeed;

        public float RotationChangeSpeed => _rotationChangeSpeed;

        public float HeroTurnAngle => _heroTurnAngle;

        public float SourceMaxPlanarSpeed => _sourceMaxPlanarSpeed;

        public float MinimalIdleTurnAngle => _minimalIdleTurnAngle;

        public TurnRule[] GenericTurns => (TurnRule[])_genericTurns.Clone();

        public float Gravity => _gravity;

        public float MaxFallingSpeed => _maxFallingSpeed;

        public float StartFallingMinHeight => _startFallingMinHeight;

        public int SourceMinUngroundedFrames => _sourceMinUngroundedFrames;

        public float FallDamageStartHeight => _fallDamageStartHeight;

        public float FallKillHeight => _fallKillHeight;

        public float FallDamageMultiplier => _fallDamageMultiplier;

        public float Radius => _radius;

        public float Height => _height;

        public float ControllerRadiusOverride => _controllerRadiusOverride;

        public bool FootAtRoot => _footAtRoot;

        public float SkinWidth => _skinWidth;

        public float GroundDetectionSkinWidth => _groundDetectionSkinWidth;

        public float EdgeProbeRadius => _edgeProbeRadius;

        public float MinMovementSnap => _minMovementSnap;

        public float ControllerSlopeCos => _controllerSlopeCos;

        public float ControllerWallCos => _controllerWallCos;

        public float MovementSlopeCos => _movementSlopeCos;

        public float MovementWallCos => _movementWallCos;

        public bool FlattenWallCollisions => _flattenWallCollisions;

        public float UngroundedGraceSeconds => _ungroundedGraceSeconds;

        public float ReferenceHz => _referenceHz;

        public LayerMask GroundMask => _groundMask;

        public LayerMask SolidMask => _solidMask;

        public bool UseSlopePostprocess => _useSlopePostprocess;

        public bool BlendSpeedParameter => _blendSpeedParameter;

        public bool CompensateEntityScale => _compensateEntityScale;

        public bool EnableDirectionalParameters => _enableDirectionalParameters;

        public float BlendSpeedParameterSpeed => _blendSpeedParameterSpeed;

        public float MaxLeanVelocityAngleChangeSpeed => _maxLeanVelocityAngleChangeSpeed;

        public float SpeedSmoothTime => _speedSmoothTime;

        public float LeanSmoothTime => _leanSmoothTime;

        public float AngleSmoothTime => _angleSmoothTime;

        public float InputWindowSeconds => 8f / ReferenceHz;

        public float SourceFallDelay => SourceMinUngroundedFrames / ReferenceHz;

        public float StepOffset => Mathf.Min(2f * GroundDetectionSkinWidth, Height - 2f * Radius);

        public float MinMoveDistance => 0f;

        public float ProbeRadius => Radius - SkinWidth;

        public float ContactEpsilon => 0.01f;

        public float EffectiveContactRadius => Radius + SkinWidth;

        // 热路径读取底层连续数据；公开数组快照允许调用方独立持有。
        internal ReadOnlySpan<Vector2> AirDecelerationKeySpan => _airDecelerationKeys;

        internal ReadOnlySpan<TurnRule> GenericTurnSpan => _genericTurns;

        private void OnValidate()
        {
            if (!(0f <= _slowWalkInputThreshold && _slowWalkInputThreshold < _walkRunInputThreshold
                && _walkRunInputThreshold <= 1f))
            {
                Debug.LogError("输入阈值必须满足 0 ≤ SlowWalkInputThreshold < WalkRunInputThreshold ≤ 1。", this);
            }

            if (!(_radius > 0f && _height >= 2f * _radius) || !IsFinite(_height))
            {
                Debug.LogError("胶囊尺寸必须有限且满足 Height ≥ 2 × Radius > 0。", this);
            }

            if (!(_skinWidth > 0f && _skinWidth < _radius))
            {
                Debug.LogError("碰撞皮肤厚度必须满足 0 < SkinWidth < Radius。", this);
            }

            if (!(_referenceHz > 0f) || !IsFinite(_referenceHz))
            {
                Debug.LogError("ReferenceHz 必须为有限正数。", this);
            }

            if (!IsNonnegative(_acceleration) || !IsNonnegative(_deceleration)
                || !IsNonnegative(_airDeceleration) || !IsNonnegative(_gravity))
            {
                Debug.LogError("Acceleration、Deceleration、AirDeceleration 和 Gravity 必须为有限非负数。", this);
            }

            if (!(_fallKillHeight > _fallDamageStartHeight) || !IsFinite(_fallKillHeight) || !IsFinite(_fallDamageStartHeight))
            {
                Debug.LogError("跌落阈值必须有限且满足 FallKillHeight > FallDamageStartHeight。", this);
            }

            ValidateAirDecelerationKeys();
        }

        private void ValidateAirDecelerationKeys()
        {
            if (_airDecelerationKeys == null || _airDecelerationKeys.Length != 5)
            {
                Debug.LogError("AirDecelerationKeys 必须含 5 个控制点。", this);
                return;
            }

            float previousX = float.NegativeInfinity;
            for (int index = 0; index < _airDecelerationKeys.Length; index++)
            {
                Vector2 key = _airDecelerationKeys[index];
                if (!IsFinite(key.x) || key.x <= previousX || !IsNonnegative(key.y))
                {
                    Debug.LogError($"AirDecelerationKeys[{index}] 无效，横坐标必须有限且严格递增，减速倍率必须有限且非负。", this);
                    return;
                }

                previousX = key.x;
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsNonnegative(float value)
        {
            return IsFinite(value) && value >= 0f;
        }
    }
}
