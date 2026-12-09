using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Movement
{
    [CreateAssetMenu(menuName = "Game/Characters/Jump Config")]
    public sealed class JumpConfig : ScriptableObject
    {
        internal const float DefaultReactionHeight = 4f;

        [Header("自动跳探测")]
        [SerializeField] private float _inputMagnitudeSquaredThreshold = 4096f / 65536f;

        [SerializeField] private float _planarSpeedThreshold = 4.238236246880889f;

        [SerializeField] private float _directionDotThreshold = 0.25f;

        [SerializeField] private float _gapZOffset = 0.90f;

        [SerializeField] private float _rayStartHeight = 0.20f;

        [SerializeField] private float _gapRayLength = 1.70f;

        [SerializeField] private Vector3 _boxHalfExtents = new Vector3(0.20f, 0.85f, 0.50f);

        [SerializeField] private float _boxBottomClearance = 0.01f;

        [SerializeField] private bool _allowManualJumpKey = false;

        [Header("受控起跳与着地")]
        [SerializeField] private float _initialForwardSpeed = 6f;

        [SerializeField] private float _initialVerticalSpeed = 3.97f;

        [SerializeField] private float _inAirSeconds = 1.25f;

        [SerializeField] private float _minimumLandingAge = 0.10f;

        [SerializeField] private float _fastJumpFallReactionHeight = DefaultReactionHeight;

        [SerializeField] private float _startupCost = 0f;

        [SerializeField] private float _recoveryFreeze = 0f;

        [SerializeField] private bool _clearQueuedActionOnEnter = true;

        [Header("累计前向位移与重力倍率")]
        [SerializeField] private Vector2[] _distanceKeys =
        {
            new Vector2(0f, 0f),
            new Vector2(0.1f, 0.6f),
            new Vector2(0.25f, 1.5f),
            new Vector2(0.5f, 2.95f),
            new Vector2(0.75f, 4.3f),
            new Vector2(1f, 5.55f),
            new Vector2(1.25f, 6.65f)
        };

        [SerializeField] private Vector2[] _gravityKeys =
        {
            new Vector2(0f, 0f),
            new Vector2(0.05f, 0.8f),
            new Vector2(0.12f, 0.96f),
            new Vector2(0.25f, 1f),
            new Vector2(1.25f, 1f)
        };

        public float InputMagnitudeSquaredThreshold => _inputMagnitudeSquaredThreshold;

        public float PlanarSpeedThreshold => _planarSpeedThreshold;

        public float DirectionDotThreshold => _directionDotThreshold;

        public float GapZOffset => _gapZOffset;

        public float RayStartHeight => _rayStartHeight;

        public float GapRayLength => _gapRayLength;

        public Vector3 BoxHalfExtents => _boxHalfExtents;

        public float BoxBottomClearance => _boxBottomClearance;

        public bool AllowManualJumpKey => _allowManualJumpKey;

        public float InitialForwardSpeed => _initialForwardSpeed;

        public float InitialVerticalSpeed => _initialVerticalSpeed;

        public float InAirSeconds => _inAirSeconds;

        public float MinimumLandingAge => _minimumLandingAge;

        public float FastJumpFallReactionHeight => _fastJumpFallReactionHeight;

        public float StartupCost => _startupCost;

        public float RecoveryFreeze => _recoveryFreeze;

        public bool ClearQueuedActionOnEnter => _clearQueuedActionOnEnter;

        public ReadOnlySpan<Vector2> DistanceKeys => _distanceKeys;

        public ReadOnlySpan<Vector2> GravityKeys => _gravityKeys;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("跳跃探测几何、时序、费用或分段曲线无效。", this);
            }
        }

        internal bool IsValid()
        {
            return ActionConfig.HasValidKeys(GravityKeys, InAirSeconds) && ActionConfig.HasValidKeys(DistanceKeys, InAirSeconds)
                && GravityKeys[GravityKeys.Length - 1].y == 1f && ActionConfig.IsUnit(InputMagnitudeSquaredThreshold)
                && DirectionDotThreshold >= -1f && DirectionDotThreshold <= 1f && ActionConfig.IsNonNegative(PlanarSpeedThreshold)
                && ActionConfig.IsNonNegative(GapZOffset) && ActionConfig.IsNonNegative(RayStartHeight)
                && Positive(GapRayLength) && ActionConfig.IsNonNegative(BoxBottomClearance)
                && Positive(BoxHalfExtents.x) && Positive(BoxHalfExtents.y) && Positive(BoxHalfExtents.z)
                && Positive(InitialVerticalSpeed) && ActionConfig.IsNonNegative(InitialForwardSpeed)
                && MinimumLandingAge >= 0f && MinimumLandingAge <= InAirSeconds && ActionConfig.IsNonNegative(FastJumpFallReactionHeight)
                && ActionConfig.IsNonNegative(StartupCost) && ActionConfig.IsNonNegative(RecoveryFreeze);
        }

        private static bool Positive(float value)
        {
            return value > 0f && !float.IsInfinity(value);
        }
    }
}
