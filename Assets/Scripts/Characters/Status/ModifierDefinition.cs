using System;
using UnityEngine;
using Game.Characters.Stats;

namespace Game.Characters.Status
{
    public sealed class ModifierDefinition : ScriptableObject
    {
        [Header("修饰器定义")]
        [SerializeField] private int _stableId;

        [SerializeField] private float _duration;

        [SerializeField] private DurationStacking _stacking;

        [SerializeField] private ModifierExclusiveGroup _group;

        [SerializeField] private bool _removeOnDeath;

        [SerializeField] private bool _isNegative;

        [SerializeField] private StatModification.Serialized[] _stats = Array.Empty<StatModification.Serialized>();

        private StatModification[] _decodedStats;

        public int StableId => _stableId;

        public float Duration => _duration;

        public DurationStacking Stacking => _stacking;

        public ModifierExclusiveGroup Group => _group;

        public bool RemoveOnDeath => _removeOnDeath;

        public bool IsNegative => _isNegative;

        public ReadOnlySpan<StatModification> Stats => StatMemory.Span;

        internal ReadOnlyMemory<StatModification> StatMemory => _decodedStats ??= StatModification.Serialized.Decode(_stats);

        private void OnEnable() => _ = StatMemory;

        private void OnValidate() => _decodedStats = StatModification.Serialized.Decode(_stats);

        public enum DurationStacking
        {
            RefreshDuration = 0,
            AddDuration = 1
        }
    }
}
