using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public sealed class DeathConfig : ScriptableObject
    {
        [Header("死亡收尾")]
        [SerializeField] private float _deathDuration = 1.50f;

        [SerializeField] private float _settledVerticalSpeed = 0.01f;

        [SerializeField] private bool _holdFinalPose = true;

        [SerializeField] private bool _keepEntity = true;

        public float DeathDuration => _deathDuration;

        public float SettledVerticalSpeed => _settledVerticalSpeed;

        public bool HoldFinalPose => _holdFinalPose;

        public bool KeepEntity => _keepEntity;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("死亡时长须为有限正数，停稳阈值须为有限非负数。", this);
            }
        }

        public bool IsValid()
        {
            return DeathDuration > 0f && ActionConfig.IsNonNegative(DeathDuration)
                && ActionConfig.IsNonNegative(SettledVerticalSpeed);
        }
    }
}
