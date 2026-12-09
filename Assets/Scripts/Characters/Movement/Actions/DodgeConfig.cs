using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Movement
{
    [CreateAssetMenu(menuName = "Game/Characters/Dodge Config")]
    public sealed class DodgeConfig : ScriptableObject
    {
        internal const float DefaultReleaseWindow = 0.25f;

        [Header("输入消歧与方向")]
        [SerializeField] private float _buttonReleaseWindow = DefaultReleaseWindow;

        [SerializeField] private bool _enableQuickStepDoubleTapToRoll = true;

        [SerializeField] private float _buttonDoubleTapWindow = 0.35f;

        [SerializeField] private float _doubleTapAngleThreshold = 80f;

        [SerializeField] private float _useLastValidMoveInputWindowForQuickstep = 0.20f;

        [SerializeField] private int _quickStepDirections = 8;

        [SerializeField] private float _minDistanceToTargetForFrontStep = 3f;

        [Header("闪避变体")]
        [SerializeField] private Definition[] _definitions =
        {
            CreateQuickStep(),
            CreateFastRoll(),
            CreateNormalRoll(),
            CreateFatRoll()
        };

        public float ButtonReleaseWindow => _buttonReleaseWindow;

        public bool EnableQuickStepDoubleTapToRoll => _enableQuickStepDoubleTapToRoll;

        public float ButtonDoubleTapWindow => _buttonDoubleTapWindow;

        public float DoubleTapAngleThreshold => _doubleTapAngleThreshold;

        public float UseLastValidMoveInputWindowForQuickstep => _useLastValidMoveInputWindowForQuickstep;

        public int QuickStepDirections => _quickStepDirections;

        public float MinDistanceToTargetForFrontStep => _minDistanceToTargetForFrontStep;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("闪避配置的输入、时窗、位移曲线或入场速度归一化无效。", this);
            }
        }

        internal bool IsValid()
        {
            if (!ActionConfig.IsNonNegative(ButtonReleaseWindow) || !ActionConfig.IsNonNegative(ButtonDoubleTapWindow)
                || !(DoubleTapAngleThreshold >= 0f && DoubleTapAngleThreshold <= 180f) || QuickStepDirections != 8
                || !ActionConfig.IsNonNegative(UseLastValidMoveInputWindowForQuickstep)
                || !ActionConfig.IsNonNegative(MinDistanceToTargetForFrontStep) || _definitions == null || _definitions.Length != 4)
            {
                return false;
            }

            for (int index = 0; index < _definitions.Length; index++)
            {
                bool quickStep = index == 0;
                if (_definitions[index] == null || !_definitions[index].IsValid(quickStep))
                {
                    return false;
                }
            }

            return true;
        }

        public Definition GetDefinition(DodgeVariant variant)
        {
            return variant >= DodgeVariant.QuickStep && variant <= DodgeVariant.FatRoll ? _definitions[(int)variant - 1] : null;
        }

        private static Definition CreateQuickStep()
        {
            return new Definition(0.658f, 0.55f, 0.75f, 8f, 250f, 720f, 8f, 0.40f,
                new ActionConfig.Window[]
                {
                    new ActionConfig.Window(10, ActionTypeFlags.All, 0.2f, 0.658f),
                    new ActionConfig.Window(4, ActionTypeFlags.QuickDodge, 0.483f, 0.658f),
                    new ActionConfig.Window(4, (ActionTypeFlags)989, 0.467f, 0.658f),
                    new ActionConfig.Window(4, ActionTypeFlags.Melee, 0.183f, 0.658f),
                    new ActionConfig.Window(7, ActionTypeFlags.All, 0f, 0.267f),
                    new ActionConfig.Window(31, ActionTypeFlags.All, 0f, 0.657f),
                    new ActionConfig.Window(2, ActionTypeFlags.All, 0.617f, 0.658f)
                },
                new Vector2[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.1f, 0.85f),
                    new Vector2(0.25f, 1.9f),
                    new Vector2(0.42f, 2.9f),
                    new Vector2(0.56f, 3.5f),
                    new Vector2(0.658f, 3.7414f)
                });
        }

        private static Definition CreateFastRoll()
        {
            return new Definition(0.994f, 1.4f, 0.15f, 8f, 250f, 360f, 12f, 0.40f,
                new ActionConfig.Window[]
                {
                    new ActionConfig.Window(35, ActionTypeFlags.All, 0.017f, 0.317f),
                    new ActionConfig.Window(10, ActionTypeFlags.Melee, 0.1f, 0.994f),
                    new ActionConfig.Window(4, ActionTypeFlags.Melee | ActionTypeFlags.Dodge, 0.417f, 0.994f),
                    new ActionConfig.Window(2, ActionTypeFlags.All, 0.467f, 0.994f),
                    new ActionConfig.Window(7, ActionTypeFlags.All, 0f, 0.367f)
                },
                new Vector2[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.017f, 0.02f),
                    new Vector2(0.15f, 0.7f),
                    new Vector2(0.317f, 2.38f),
                    new Vector2(0.45f, 3.65f),
                    new Vector2(0.51f, 3.92f),
                    new Vector2(0.561f, 3.9721f),
                    new Vector2(0.994f, 3.9721f)
                });
        }

        private static Definition CreateNormalRoll()
        {
            return new Definition(1.067f, 1.4f, 0.15f, 8f, 250f, 360f, 8f, 0.40f,
                new ActionConfig.Window[]
                {
                    new ActionConfig.Window(35, ActionTypeFlags.All, 0.067f, 0.333f),
                    new ActionConfig.Window(10, ActionTypeFlags.Melee, 0.233f, 1.067f),
                    new ActionConfig.Window(4, ActionTypeFlags.Melee | ActionTypeFlags.Dodge, 0.567f, 1.067f),
                    new ActionConfig.Window(2, ActionTypeFlags.All, 0.6f, 1.067f),
                    new ActionConfig.Window(7, ActionTypeFlags.All, 0f, 0.35f)
                },
                new Vector2[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.067f, 0.14f),
                    new Vector2(0.15f, 0.52f),
                    new Vector2(0.333f, 2.2f),
                    new Vector2(0.5f, 3.65f),
                    new Vector2(0.6f, 3.98f),
                    new Vector2(0.633f, 3.9996f),
                    new Vector2(1.067f, 3.9996f)
                });
        }

        private static Definition CreateFatRoll()
        {
            return new Definition(2.500f, 0.8f, 0.15f, 8f, 170f, 200f, 8f, 0.50f,
                new ActionConfig.Window[]
                {
                    new ActionConfig.Window(35, ActionTypeFlags.All, 0.15f, 0.333f),
                    new ActionConfig.Window(10, ActionTypeFlags.Melee, 0.217f, 2.5f),
                    new ActionConfig.Window(4, ActionTypeFlags.Melee | ActionTypeFlags.Dodge, 0.883f, 2.5f),
                    new ActionConfig.Window(2, ActionTypeFlags.All, 0.967f, 2.5f),
                    new ActionConfig.Window(7, ActionTypeFlags.All, 0.017f, 0.35f)
                },
                new Vector2[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0.15f, 0.25f),
                    new Vector2(0.333f, 1.05f),
                    new Vector2(0.6f, 2.05f),
                    new Vector2(1f, 3.4f),
                    new Vector2(1.55f, 5.05f),
                    new Vector2(1.72f, 5.25f),
                    new Vector2(1.833f, 5.3013f),
                    new Vector2(2.5f, 5.3013f)
                });
        }

        [Serializable]
        public sealed class Definition
        {
            [SerializeField] private float _duration;

            [SerializeField] private float _rootMotionMultiplier;

            [SerializeField] private float _rootMotionBlendDuration;

            [SerializeField] private float _initialSpeed;

            [SerializeField] private float _directionControl;

            [SerializeField] private float _endFacingSpeed;

            [SerializeField] private float _startupCost;

            [SerializeField] private float _recoveryFreeze;

            [SerializeField] private bool _clearQueuedActionOnEnter;

            [SerializeField] private ActionConfig.Window[] _windows;

            [SerializeField] private Vector2[] _distanceKeys;

            public float Duration => _duration;

            public float RootMotionMultiplier => _rootMotionMultiplier;

            public float RootMotionBlendDuration => _rootMotionBlendDuration;

            public float InitialSpeed => _initialSpeed;

            public float DirectionControl => _directionControl;

            public float EndFacingSpeed => _endFacingSpeed;

            public float StartupCost => _startupCost;

            public float RecoveryFreeze => _recoveryFreeze;

            public bool ClearQueuedActionOnEnter => _clearQueuedActionOnEnter;

            public ReadOnlySpan<ActionConfig.Window> Windows => _windows;

            public ReadOnlySpan<Vector2> DistanceKeys => _distanceKeys;

            internal Definition(float duration, float rootMotionMultiplier, float rootMotionBlendDuration, float initialSpeed,
                float directionControl, float endFacingSpeed, float startupCost, float recoveryFreeze,
                ActionConfig.Window[] windows, Vector2[] distanceKeys)
            {
                _duration = duration;
                _rootMotionMultiplier = rootMotionMultiplier;
                _rootMotionBlendDuration = rootMotionBlendDuration;
                _initialSpeed = initialSpeed;
                _directionControl = directionControl;
                _endFacingSpeed = endFacingSpeed;
                _startupCost = startupCost;
                _recoveryFreeze = recoveryFreeze;
                _windows = windows;
                _distanceKeys = distanceKeys;
            }

            internal bool IsValid(bool quickStep)
            {
                if (!ActionConfig.HasValidKeys(DistanceKeys, Duration) || !(RootMotionBlendDuration > 0f)
                    || !ActionConfig.IsNonNegative(RootMotionBlendDuration) || !ActionConfig.IsNonNegative(RootMotionMultiplier)
                    || !ActionConfig.IsNonNegative(InitialSpeed) || !ActionConfig.IsNonNegative(DirectionControl)
                    || !ActionConfig.IsNonNegative(EndFacingSpeed) || !ActionConfig.IsNonNegative(StartupCost)
                    || !ActionConfig.IsNonNegative(RecoveryFreeze) || Windows.Length == 0)
                {
                    return false;
                }

                foreach (ActionConfig.Window window in Windows)
                {
                    if (!(window.Start >= 0f && window.Start < window.End && window.End <= Duration))
                    {
                        return false;
                    }
                }

                // 用最大入场速度校验归一化分子，涵盖从静止到满速进入的全部翻滚。
                double target = (double)RootMotionMultiplier * DistanceKeys[DistanceKeys.Length - 1].y;
                return WeightedDistance(Duration, quickStep) > 0d && target >= InitialSpeed * EntryIntegral(Duration, quickStep);
            }

            internal double WeightedDistance(double time, bool quickStep)
            {
                double result = 0d;
                for (int index = 1; index < DistanceKeys.Length; index++)
                {
                    Vector2 left = DistanceKeys[index - 1];
                    Vector2 right = DistanceKeys[index];
                    double end = Math.Min(time, right.x);
                    if (end <= left.x)
                    {
                        break;
                    }

                    double slope = ((double)right.y - left.y) / ((double)right.x - left.x);
                    double blended = EntryIntegral(end, quickStep) - EntryIntegral(left.x, quickStep);
                    result += RootMotionMultiplier * slope * (end - left.x - blended);
                }

                return result;
            }

            internal double EntryIntegral(double time, bool quickStep)
            {
                double blend = RootMotionBlendDuration;
                double t = Math.Min(Math.Max(0d, time), blend);
                return quickStep ? blend * (1d - Math.Pow(1d - t / blend, 5d)) / 5d : t - t * t / (2d * blend);
            }
        }
    }
}
