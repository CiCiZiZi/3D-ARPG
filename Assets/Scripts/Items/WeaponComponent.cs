using UnityEngine;
using Game.Characters.Combat;

namespace Game.Items
{
    [DisallowMultipleComponent]
    public sealed class WeaponComponent : MonoBehaviour
    {
        [Header("武器与拖尾挂点")]
        [SerializeField] private WeaponDefinition _definition;

        [SerializeField] private Transform _trailStartPoint;

        [SerializeField] private Transform _trailEndPoint;

        public WeaponDefinition Definition => _definition;

        public Transform TrailStartPoint => _trailStartPoint;

        public Transform TrailEndPoint => _trailEndPoint;

        internal HitboxComponent Hitbox { get; private set; }

        internal void Bind(CharacterCombatComponent owner)
        {
            Hitbox = GetComponentInChildren<HitboxComponent>(true);
            if (_trailStartPoint == null || _trailEndPoint == null)
            {
                foreach (Transform point in GetComponentsInChildren<Transform>(true))
                {
                    if (point.name == "TrailStartPoint")
                    {
                        _trailStartPoint = point;
                    }
                    else if (point.name == "TrailEndPoint")
                    {
                        _trailEndPoint = point;
                    }
                }
            }

            Hitbox?.Bind(owner, this);
        }
    }
}
