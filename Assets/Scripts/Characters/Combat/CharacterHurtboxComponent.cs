using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CharacterHurtboxComponent : MonoBehaviour
    {
        [Header("以部位足点为原点的竖直圆柱")]
        [SerializeField] private int _partId;

        [SerializeField] private float _radius = 26214f / 65536f;

        [SerializeField] private float _height = 122552f / 65536f;

        private BoxCollider _collider;

        private float? _trainingRadius;

        public Character Owner { get; private set; }

        public int PartId => _partId;

        internal Collider Receiver => _collider;

        internal float Radius => (_trainingRadius ?? _radius) * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));

        internal float Height => _height * Mathf.Abs(transform.lossyScale.y);

        private void Awake()
        {
            _collider = GetComponent<BoxCollider>();
        }

        internal void Bind(Character owner)
        {
            if (_collider == null)
            {
                _collider = GetComponent<BoxCollider>();
            }

            if (_partId < 0 || !CombatConfig.Positive(_radius) || !CombatConfig.Positive(_height))
            {
                throw new System.InvalidOperationException("收击部位需要非负稳定编号与正的圆柱尺寸。");
            }

            Owner = owner;
            _collider.isTrigger = true;
            SetTrainingRadius(_trainingRadius);
            SetReceivable(owner != null);
        }

        internal void SetTrainingRadius(float? radius)
        {
            _trainingRadius = radius;
            float diameter = 2f * (radius ?? _radius);
            _collider.size = new Vector3(diameter, _height, diameter);
            _collider.center = Vector3.up * (_height * 0.5f);
        }

        internal void SetReceivable(bool enabled)
        {
            if (_collider == null)
            {
                TryGetComponent(out _collider);
            }

            if (_collider != null)
            {
                _collider.enabled = enabled;
            }
        }

        internal bool IntersectsCylinder(Vector3 start, Vector3 end, float horizontalPadding, float verticalPadding)
        {
            Vector3 foot = transform.position;
            Vector3 delta = end - start;
            float low = foot.y - verticalPadding;
            float high = foot.y + Height + verticalPadding;
            float from = 0f;
            float to = 1f;
            if (delta.y == 0f)
            {
                if (start.y < low || start.y > high)
                {
                    return false;
                }
            }
            else
            {
                float a = (low - start.y) / delta.y;
                float b = (high - start.y) / delta.y;
                from = Mathf.Max(from, Mathf.Min(a, b));
                to = Mathf.Min(to, Mathf.Max(a, b));
                if (from > to)
                {
                    return false;
                }
            }

            Vector2 origin = new Vector2(start.x - foot.x, start.z - foot.z);
            Vector2 axis = new Vector2(delta.x, delta.z);
            float t = axis.sqrMagnitude > 0f ? Mathf.Clamp(-Vector2.Dot(origin, axis) / axis.sqrMagnitude, from, to) : from;
            Vector2 closest = origin + t * axis;
            double radius = (double)Radius + horizontalPadding;
            return (double)closest.x * closest.x + (double)closest.y * closest.y <= radius * radius;
        }
    }
}
