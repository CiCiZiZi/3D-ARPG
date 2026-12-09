using UnityEngine;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class CameraController : MonoBehaviour
    {
        [Header("跟随目标")]
        [SerializeField] private Transform _target;

        private Vector3 _offset;

        private Quaternion _viewRotation;

        public Vector3 PlanarForward { get; private set; } = Vector3.forward;

        public Vector3 PlanarRight { get; private set; } = Vector3.right;

        private void Awake()
        {
            BindTarget(_target);
        }

        private void LateUpdate()
        {
            if (_target != null)
            {
                transform.SetPositionAndRotation(_target.position + _offset, _viewRotation);
            }

            PublishBasis();
        }

        public void BindTarget(Transform target)
        {
            _target = target;
            _viewRotation = transform.rotation;
            if (target != null)
            {
                _offset = transform.position - target.position;
            }

            PublishBasis();
        }

        internal static Vector3 ResolvePlanarForward(Vector3 forward, Vector3 up, Vector3 previous)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude >= 1e-8f)
            {
                return forward.normalized;
            }

            up.y = 0f;
            if (up.sqrMagnitude >= 1e-8f)
            {
                return up.normalized;
            }

            previous.y = 0f;
            return previous.sqrMagnitude >= 1e-8f ? previous.normalized : Vector3.forward;
        }

        private void PublishBasis()
        {
            PlanarForward = ResolvePlanarForward(transform.forward, transform.up, PlanarForward);
            PlanarRight = Vector3.Cross(Vector3.up, PlanarForward).normalized;
        }
    }
}
