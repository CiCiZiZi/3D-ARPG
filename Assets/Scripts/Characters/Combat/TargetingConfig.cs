using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    [CreateAssetMenu(menuName = "Game/Characters/Targeting Config")]
    public sealed class TargetingConfig : ScriptableObject
    {
        [Header("硬锁获取")]
        [SerializeField] private float _hardRadius = 20f;

        [SerializeField] private float _hardHeightAbove = 10f;

        [SerializeField] private float _hardHeightBelow = 10f;

        [SerializeField] private float _hardConeAngle = 360f;

        [Header("软锁获取与维持")]
        [SerializeField] private float _softRadius = 8f;

        [SerializeField] private float _softHeightAbove = 4f;

        [SerializeField] private float _softHeightBelow = 3f;

        [SerializeField] private float _softConeAngle = 180f;

        [SerializeField] private float _softKeepRadius = 20f;

        [SerializeField] private float _softKeepHeight = 20f;

        [SerializeField] private float _softStickiness = 0.25f;

        [SerializeField] private float _softBias = 0.10f;

        [SerializeField] private float _softFrustumGrace = 1.50f;

        [Header("评分、切换与朝向")]
        [SerializeField] private float _angleConstant = 0.25f;

        [SerializeField] private float _angleQuadratic = 0.75f;

        [SerializeField] private float _tieTolerance = 1e-6f;

        [SerializeField] private float _switchDeadzone = 0.35f;

        [SerializeField] private float _losStartHeight = 1.20f;

        [SerializeField] private float _lockOnFacingSpeed = 720f;

        public float HardRadius => _hardRadius;

        public float HardHeightAbove => _hardHeightAbove;

        public float HardHeightBelow => _hardHeightBelow;

        public float HardConeAngle => _hardConeAngle;

        public float SoftRadius => _softRadius;

        public float SoftHeightAbove => _softHeightAbove;

        public float SoftHeightBelow => _softHeightBelow;

        public float SoftConeAngle => _softConeAngle;

        public float SoftKeepRadius => _softKeepRadius;

        public float SoftKeepHeight => _softKeepHeight;

        public float SoftStickiness => _softStickiness;

        public float SoftBias => _softBias;

        public float SoftFrustumGrace => _softFrustumGrace;

        public float AngleConstant => _angleConstant;

        public float AngleQuadratic => _angleQuadratic;

        public float TieTolerance => _tieTolerance;

        public float SwitchDeadzone => _switchDeadzone;

        public float LosStartHeight => _losStartHeight;

        public float LockOnFacingSpeed => _lockOnFacingSpeed;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("锁定半径、锥角、高度、评分或朝向参数无效。", this);
            }
        }

        internal bool IsValid()
        {
            return Positive(HardRadius) && Positive(SoftRadius) && Positive(SoftKeepRadius) && SoftKeepRadius >= SoftRadius
                && HardConeAngle > 0f && HardConeAngle <= 360f && SoftConeAngle > 0f && SoftConeAngle <= 360f
                && ActionConfig.IsNonNegative(HardHeightAbove) && ActionConfig.IsNonNegative(HardHeightBelow)
                && ActionConfig.IsNonNegative(SoftHeightAbove) && ActionConfig.IsNonNegative(SoftHeightBelow)
                && ActionConfig.IsNonNegative(SoftKeepHeight) && ActionConfig.IsNonNegative(SoftFrustumGrace)
                && ActionConfig.IsUnit(SoftStickiness) && ActionConfig.IsNonNegative(SoftBias)
                && ActionConfig.IsNonNegative(AngleConstant) && ActionConfig.IsNonNegative(AngleQuadratic)
                && ActionConfig.IsNonNegative(TieTolerance) && ActionConfig.IsUnit(SwitchDeadzone)
                && ActionConfig.IsNonNegative(LosStartHeight) && LockOnFacingSpeed >= 0f && LockOnFacingSpeed <= 720f;
        }

        internal float Score(float weight, float distance, float radius, float angle, float halfCone, bool retained)
        {
            float theta = retained ? Mathf.Min(angle, (1f - SoftStickiness) * halfCone) : angle;
            float alignment = Mathf.Clamp01(1f - theta / halfCone);
            float distanceWeight = Mathf.Clamp01(1f - distance / radius);
            return weight * distanceWeight * (AngleConstant + AngleQuadratic * alignment * alignment) + (retained ? SoftBias : 0f);
        }

        private static bool Positive(float value)
        {
            return value > 0f && !float.IsInfinity(value);
        }
    }
}
