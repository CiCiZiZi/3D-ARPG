using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class TargetableMarker : MonoBehaviour, ITargetable
    {
        [Header("目标标记")]
        [SerializeField] private int _stableId = 1;

        [SerializeField] private Faction _faction = Faction.Enemy;

        [SerializeField] private bool _isAlive = true;

        [SerializeField] private bool _isTargetable = true;

        [SerializeField] private bool _isBoss;

        [SerializeField] private float _weight = 1f;

        [SerializeField] private Transform _aimPoint;

        private bool _anchorInitialized;

        public Character Owner { get; private set; }

        public int StableId => _stableId;

        public Faction Faction => Owner != null ? Owner.Faction : _faction;

        public bool IsAlive => Owner != null ? Owner.IsAlive : _isAlive;

        public bool IsTargetable => _isTargetable && isActiveAndEnabled;

        public bool IsBoss => _isBoss;

        public Transform AimPoint => _aimPoint;

        public float Weight => _weight;

        private void OnEnable()
        {
            InitializeAimPoint();
        }

        internal void BindCharacter(Character owner)
        {
            Owner = owner;
        }

        internal void InitializeAimPoint()
        {
            if (_anchorInitialized)
            {
                return;
            }

            _anchorInitialized = true;
            if (_aimPoint == null)
            {
                _aimPoint = new GameObject("AimPoint").transform;
                _aimPoint.SetParent(transform, false);
                _aimPoint.position = transform.position + Vector3.up;
            }
        }
    }
}
