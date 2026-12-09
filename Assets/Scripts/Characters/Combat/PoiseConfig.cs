using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public sealed class PoiseConfig : ScriptableObject
    {
        [Header("双槽容量、防御与衰减")]
        [SerializeField] private float _poiseDefense = 0f;

        [SerializeField] private float _maxInterruption = 100f;

        [SerializeField] private float _maxStagger = 100f;

        [SerializeField] private float _interruptionFreeze = 2f;

        [SerializeField] private float _staggerFreeze = 6f;

        [SerializeField] private float _decayPerSecond = 30f;

        [Header("削韧与防御曲线")]
        [SerializeField] private Vector2[] _interruptionDamageCurve =
        {
            new Vector2(0f, 0f),
            new Vector2(0.5f, 25f),
            new Vector2(1f, 100f),
            new Vector2(2f, 125f),
            new Vector2(3f, 150f),
            new Vector2(4f, 175f),
            new Vector2(5f, 200f)
        };

        [SerializeField] private Vector2[] _staggerDamageCurve =
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 10f),
            new Vector2(2f, 25f),
            new Vector2(3f, 50f),
            new Vector2(4f, 80f),
            new Vector2(5f, 120f)
        };

        [SerializeField] private Vector2[] _interruptionResistanceCurve =
        {
            new Vector2(0f, 0f),
            new Vector2(5f, 0.9f)
        };

        [SerializeField] private Vector2[] _staggerResistanceCurve =
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0.1f),
            new Vector2(2f, 0.2f),
            new Vector2(3f, 0.35f),
            new Vector2(4f, 0.5f),
            new Vector2(5f, 0.7f)
        };

        [Header("受击与起身时长")]
        [SerializeField] private float _lightDuration = 0.640030f;

        [SerializeField] private float _mediumDuration = 1.354156f;

        [SerializeField] private float _heavyDuration = 2.399994f;

        [SerializeField] private float _massiveDuration = 2.399994f;

        [SerializeField] private float _staggerDuration = 2.399994f;

        [SerializeField] private float _knockdownDuration = 1.766663f;

        [SerializeField] private float _getUpDuration = 0.50f;

        public float PoiseDefense => _poiseDefense;

        public float MaxInterruption => _maxInterruption;

        public float MaxStagger => _maxStagger;

        public float InterruptionFreeze => _interruptionFreeze;

        public float StaggerFreeze => _staggerFreeze;

        public float DecayPerSecond => _decayPerSecond;

        public ReadOnlySpan<Vector2> InterruptionDamageCurve => _interruptionDamageCurve;

        public ReadOnlySpan<Vector2> StaggerDamageCurve => _staggerDamageCurve;

        public ReadOnlySpan<Vector2> InterruptionResistanceCurve => _interruptionResistanceCurve;

        public ReadOnlySpan<Vector2> StaggerResistanceCurve => _staggerResistanceCurve;

        public float LightDuration => _lightDuration;

        public float MediumDuration => _mediumDuration;

        public float HeavyDuration => _heavyDuration;

        public float MassiveDuration => _massiveDuration;

        public float StaggerDuration => _staggerDuration;

        public float KnockdownDuration => _knockdownDuration;

        public float GetUpDuration => _getUpDuration;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("韧性配置要求正容量、升序曲线及有效反应时长。", this);
            }
        }

        public bool IsValid()
        {
            return ActionConfig.IsNonNegative(PoiseDefense) && CombatConfig.Positive(MaxInterruption)
                && CombatConfig.Positive(MaxStagger) && ActionConfig.IsNonNegative(InterruptionFreeze)
                && ActionConfig.IsNonNegative(StaggerFreeze) && ActionConfig.IsNonNegative(DecayPerSecond)
                && CombatConfig.ValidCurve(InterruptionDamageCurve, false) && CombatConfig.ValidCurve(StaggerDamageCurve, false)
                && CombatConfig.ValidCurve(InterruptionResistanceCurve, true) && CombatConfig.ValidCurve(StaggerResistanceCurve, true)
                && CombatConfig.Positive(LightDuration) && CombatConfig.Positive(MediumDuration)
                && CombatConfig.Positive(HeavyDuration) && CombatConfig.Positive(MassiveDuration)
                && CombatConfig.Positive(StaggerDuration) && CombatConfig.Positive(KnockdownDuration)
                && CombatConfig.Positive(GetUpDuration);
        }

        public void EvaluatePoise(float poiseDamage, float totalDefense, out float interruptionDamage, out float staggerDamage)
        {
            EvaluatePoise(poiseDamage, totalDefense, 0f, out interruptionDamage, out staggerDamage);
        }

        public void EvaluatePoise(float poiseDamage, float totalDefense, float extraStagger,
            out float interruptionDamage, out float staggerDamage)
        {
            float stagger = CombatConfig.EvaluateCurve(StaggerDamageCurve, poiseDamage) + extraStagger;
            staggerDamage = Mathf.Max(0f, stagger * (1f - CombatConfig.EvaluateCurve(StaggerResistanceCurve, totalDefense)));
            interruptionDamage = staggerDamage > 0f ? CombatConfig.EvaluateCurve(InterruptionDamageCurve, poiseDamage)
                * (1f - CombatConfig.EvaluateCurve(InterruptionResistanceCurve, totalDefense)) : 0f;
        }

        public static int ClampPoiseLevelValue(float poiseDamage)
        {
            return Mathf.CeilToInt(Mathf.Clamp(poiseDamage, 0f, 5f));
        }

        public float GetPoiseReactionDuration(int level)
        {
            switch (level)
            {
                case 2:
                    return LightDuration;
                case 3:
                    return MediumDuration;
                case 4:
                    return HeavyDuration;
                case 5:
                    return MassiveDuration;
                default:
                    return 0f;
            }
        }
    }
}
