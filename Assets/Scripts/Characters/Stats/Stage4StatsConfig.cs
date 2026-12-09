using System;
using UnityEngine;

namespace Game.Characters.Stats
{
    public sealed class Stage4StatsConfig : ScriptableObject
    {
        [Header("角色属性底表")]
        [SerializeField] private StatModification.Serialized[] _baseStats = Array.Empty<StatModification.Serialized>();

        [Header("平衡标尺")]
        [SerializeField] private float _expectedHealth = 100f;

        [SerializeField] private float _expectedDamage = 14f;

        [SerializeField] private bool _isBoss;

        private StatModification[] _decodedStats;

        public ReadOnlySpan<StatModification> BaseStats => _decodedStats ??= StatModification.Serialized.Decode(_baseStats);

        public float ExpectedHealth => _expectedHealth;

        public float ExpectedDamage => _expectedDamage;

        public bool IsBoss => _isBoss;

        private void OnValidate()
        {
            _decodedStats = null;
        }

        internal bool IsValid()
        {
            if (!float.IsFinite(ExpectedHealth) || ExpectedHealth < 0f || !float.IsFinite(ExpectedDamage) || ExpectedDamage < 0f)
            {
                return false;
            }

            foreach (StatModification stat in BaseStats)
            {
                if ((uint)stat.Type >= (uint)StatType.Count || !float.IsFinite(stat.Flat) || stat.Flat < 0f
                    || !float.IsFinite(stat.Additive) || !float.IsFinite(stat.CompoundingDelta))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
