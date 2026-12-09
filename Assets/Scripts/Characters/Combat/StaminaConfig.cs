using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    [CreateAssetMenu(menuName = "Game/Characters/Stamina Config")]
    public sealed class StaminaConfig : ScriptableObject
    {
        [Header("耐力、冲刺与恢复")]
        [SerializeField] private float _maxStamina = 50f;

        [SerializeField] private float _baseRecoveryPerSecond = 35f;

        [SerializeField] private float _runCostPerSecond = 10f;

        [SerializeField] private bool _freeRunOutOfCombat = true;

        [SerializeField] private float _runDisplacementGate = 6554f / 65536f;

        [SerializeField] private bool _allowNegativeStamina = true;

        [Header("恢复冻结与解锁")]
        [SerializeField] private float _defaultRecoveryFreeze = 0.50f;

        [SerializeField] private float _minimalNoSPPunishmentSeconds = 0.55f;

        [SerializeField] private float _maximalNoSPPunishmentSeconds = 2f;

        [SerializeField] private float _runUnlockStamina = 10f;

        public float MaxStamina => _maxStamina;

        public float BaseRecoveryPerSecond => _baseRecoveryPerSecond;

        public float RunCostPerSecond => _runCostPerSecond;

        public bool FreeRunOutOfCombat => _freeRunOutOfCombat;

        public float RunDisplacementGate => _runDisplacementGate;

        public bool AllowNegativeStamina => _allowNegativeStamina;

        public float DefaultRecoveryFreeze => _defaultRecoveryFreeze;

        public float MinimalNoSPPunishmentSeconds => _minimalNoSPPunishmentSeconds;

        public float MaximalNoSPPunishmentSeconds => _maximalNoSPPunishmentSeconds;

        public float RunUnlockStamina => _runUnlockStamina;

        private void OnValidate()
        {
            if (!ActionConfig.IsNonNegative(MaxStamina) || MaxStamina == 0f || !ActionConfig.IsNonNegative(BaseRecoveryPerSecond)
                || !ActionConfig.IsNonNegative(RunCostPerSecond) || !ActionConfig.IsNonNegative(RunDisplacementGate)
                || !ActionConfig.IsNonNegative(DefaultRecoveryFreeze) || !ActionConfig.IsNonNegative(MinimalNoSPPunishmentSeconds)
                || !ActionConfig.IsNonNegative(MaximalNoSPPunishmentSeconds) || MaximalNoSPPunishmentSeconds < MinimalNoSPPunishmentSeconds
                || !ActionConfig.IsNonNegative(RunUnlockStamina) || RunUnlockStamina >= MaxStamina)
            {
                Debug.LogError("耐力配置要求正容量、有限非负费用与冻结时间，且解锁值小于容量。", this);
            }
        }
    }
}
