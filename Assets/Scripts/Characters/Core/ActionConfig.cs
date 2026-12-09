using System;
using UnityEngine;
using Game.Characters.Movement;

namespace Game.Characters.Core
{
    [CreateAssetMenu(menuName = "Game/Characters/Action Config")]
    public sealed class ActionConfig : ScriptableObject
    {
        public const int AutoJumpPriority = 10;

        public const int AutoClimbPriority = 11;

        public const int AttackPriority = 15;

        public const int BowAimPriority = 16;

        public const int InteractPriority = 18;

        public const int UseItemPriority = 19;

        public const int ManualJumpPriority = 20;

        public const int CastRunePriority = 24;

        public const int ParryPriority = 25;

        public const int ClimbPriority = 27;

        public const int DodgePriority = 30;

        public const int DerivedRollPriority = 40;

        public const int BlockPriority = 45;

        public const int TrainingBreakHeavyPriority = 50;

        [Header("单槽预输入（模拟秒）")]
        [SerializeField] private float _queueTtl = 0.25f;

        [Header("程序化后摇比例")]
        [SerializeField] private float _inputQueueingOffsetRecoveryPercentage = 0f;

        [SerializeField] private float _attackInterruptByMovementRecoveryPercentage = 0.18f;

        [SerializeField] private float _attackInterruptByActionRecoveryPercentage = 0.18f;

        [SerializeField] private float _attackInterruptByAttackRecoveryPercentage = 0.05f;

        [SerializeField] private float _comboEndInterruptByMovementRecoveryPercentage = 0.50f;

        [SerializeField] private float _comboEndInterruptByActionRecoveryPercentage = 0.50f;

        [SerializeField] private float _comboEndInterruptByAttackRecoveryPercentage = 0.50f;

        [Header("负重档（Fast、Normal、Heavy、Encumbered）")]
        [SerializeField] private WeightProfile[] _weights =
        {
            new WeightProfile(1.10f, true, 1.20f),
            new WeightProfile(1f, true, 1f),
            new WeightProfile(0.90f, true, 0.80f),
            new WeightProfile(0.85f, false, 0.60f)
        };

        public float QueueTtl => _queueTtl;

        public float InputQueueingOffsetRecoveryPercentage => _inputQueueingOffsetRecoveryPercentage;

        public float AttackInterruptByMovementRecoveryPercentage => _attackInterruptByMovementRecoveryPercentage;

        public float AttackInterruptByActionRecoveryPercentage => _attackInterruptByActionRecoveryPercentage;

        public float AttackInterruptByAttackRecoveryPercentage => _attackInterruptByAttackRecoveryPercentage;

        public float ComboEndInterruptByMovementRecoveryPercentage => _comboEndInterruptByMovementRecoveryPercentage;

        public float ComboEndInterruptByActionRecoveryPercentage => _comboEndInterruptByActionRecoveryPercentage;

        public float ComboEndInterruptByAttackRecoveryPercentage => _comboEndInterruptByAttackRecoveryPercentage;

        private void OnValidate()
        {
            if (!(QueueTtl > 0f) || float.IsInfinity(QueueTtl) || _weights == null || _weights.Length != 4
                || !IsUnit(InputQueueingOffsetRecoveryPercentage) || !IsUnit(AttackInterruptByMovementRecoveryPercentage)
                || !IsUnit(AttackInterruptByActionRecoveryPercentage) || !IsUnit(AttackInterruptByAttackRecoveryPercentage)
                || !IsUnit(ComboEndInterruptByMovementRecoveryPercentage) || !IsUnit(ComboEndInterruptByActionRecoveryPercentage)
                || !IsUnit(ComboEndInterruptByAttackRecoveryPercentage))
            {
                Debug.LogError("动作配置需要正的 TTL、四个负重档和 [0,1] 内的后摇比例。", this);
                return;
            }

            foreach (WeightProfile weight in _weights)
            {
                if (!IsNonNegative(weight.SpeedMultiplier) || !IsNonNegative(weight.RecoveryMultiplier))
                {
                    Debug.LogError("负重移速和回复倍率必须是有限非负数。", this);
                }
            }
        }

        public WeightProfile GetWeightProfile(WeightClass weightClass)
        {
            return _weights[(int)weightClass];
        }

        public static WeightClass ClassifyWeight(float ratio)
        {
            if (ratio <= 0.35f)
            {
                return WeightClass.Fast;
            }

            if (ratio <= 0.60f)
            {
                return WeightClass.Normal;
            }

            return ratio <= 1f ? WeightClass.Heavy : WeightClass.Encumbered;
        }

        internal static bool IsNonNegative(float value)
        {
            return value >= 0f && !float.IsInfinity(value);
        }

        internal static bool IsUnit(float value)
        {
            return value >= 0f && value <= 1f;
        }

        internal static bool HasValidKeys(ReadOnlySpan<Vector2> keys, float endTime)
        {
            if (keys.Length < 2 || !keys[0].Equals(Vector2.zero) || keys[keys.Length - 1].x != endTime)
            {
                return false;
            }

            for (int index = 1; index < keys.Length; index++)
            {
                if (!IsNonNegative(keys[index].x) || !IsNonNegative(keys[index].y)
                    || keys[index].x <= keys[index - 1].x || keys[index].y < keys[index - 1].y)
                {
                    return false;
                }
            }

            return true;
        }

        [Serializable]
        public struct WeightProfile
        {
            [SerializeField] private float _speedMultiplier;

            [SerializeField] private bool _normalLoad;

            [SerializeField] private float _recoveryMultiplier;

            public float SpeedMultiplier => _speedMultiplier;

            public bool NormalLoad => _normalLoad;

            public float RecoveryMultiplier => _recoveryMultiplier;

            public WeightProfile(float speedMultiplier, bool normalLoad, float recoveryMultiplier)
            {
                _speedMultiplier = speedMultiplier;
                _normalLoad = normalLoad;
                _recoveryMultiplier = recoveryMultiplier;
            }
        }

        [Serializable]
        public struct Window
        {
            [SerializeField] private int _id;

            [SerializeField] private ActionTypeFlags _mask;

            [SerializeField] private float _start;

            [SerializeField] private float _end;

            public int Id => _id;

            public ActionTypeFlags Mask => _mask;

            public float Start => _start;

            public float End => _end;

            public Window(int id, ActionTypeFlags mask, float start, float end)
            {
                _id = id;
                _mask = mask;
                _start = start;
                _end = end;
            }

            public bool Contains(float time)
            {
                return time >= _start && time < _end;
            }
        }
    }
}
