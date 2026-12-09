using System;
using UnityEngine;
using Game.Characters.Movement;

namespace Game.World
{
    [DisallowMultipleComponent]
    public sealed class MovingPlatformComponent : MonoBehaviour
    {
        [Header("平台与局部轨迹")]
        [SerializeField] private Stage4World _world;

        [SerializeField] private int _stableId;

        [SerializeField] private MovingPlatformComponent _parent;

        [SerializeField] private TrackMode _mode = TrackMode.PingPong;

        [SerializeField] private Vector3[] _points = { Vector3.zero, new Vector3(4f, 0f, 0f) };

        [SerializeField] private float _segmentSeconds = 2f;

        [Header("绕局部 Y 轴旋转")]
        [SerializeField] private bool _rotate;

        [SerializeField] private float _yawPeriod = 4f;

        private Collider _surface;

        private Vector3 _origin;

        private Quaternion _restRotation;

        private bool _hasOrigin;

        private double _translationTime;

        private double _yawTime;

        private Pose _previous;

        private Pose _current;

        public int StableId => _stableId;

        internal int ColliderId { get; private set; }

        private void Awake()
        {
            _surface = GetComponent<Collider>();
        }

        private void OnEnable()
        {
            ValidateTrack();
            if (_surface == null || _surface.isTrigger)
            {
                throw new InvalidOperationException("移动平台需要同一物体上的实体碰撞体。");
            }

            ColliderId = _surface.GetInstanceID();
            if (!_hasOrigin)
            {
                _origin = transform.localPosition;
                _restRotation = transform.localRotation;
                _hasOrigin = true;
            }

            _previous = _current = new Pose(transform.position, transform.rotation);
            _world?.RegisterPlatform(this);
        }

        private void OnDisable()
        {
            _world?.UnregisterPlatform(this);
        }

        internal void ValidateTrack()
        {
            if (_stableId <= 0 || !float.IsFinite(_segmentSeconds) || _segmentSeconds <= 0f
                || !float.IsFinite(_yawPeriod) || _yawPeriod <= 0f || _points == null
                || (_mode == TrackMode.PingPong && _points.Length != 2)
                || (_mode == TrackMode.AutomaticLooping && (_points.Length < 2 || !_points[0].Equals(_points[_points.Length - 1])))
                || (_mode != TrackMode.PingPong && _mode != TrackMode.AutomaticLooping && _mode != TrackMode.AutomaticLooping360))
            {
                throw new ArgumentException("平台需要正的 ID 和时长、两个往返端点或首尾相同的循环轨。");
            }

            foreach (Vector3 point in _points)
            {
                if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z))
                {
                    throw new ArgumentException("平台的局部轨迹必须为有限向量。");
                }
            }

            ValidateParent();
        }

        internal void Advance(float rawDt)
        {
            _previous = _current;
            if (rawDt > 0f)
            {
                Vector3 offset = AdvanceTranslation(rawDt);
                float yaw = AdvanceYaw(rawDt);
                transform.SetLocalPositionAndRotation(_origin + offset, _restRotation * Quaternion.Euler(0f, yaw, 0f));
            }

            // 子台在父台更新后才读取世界位姿。_current 始终是上一步记录的世界快照。
            _current = new Pose(transform.position, transform.rotation);
        }

        internal void ResetFixture()
        {
            _translationTime = 0d;
            _yawTime = 0d;
            transform.SetLocalPositionAndRotation(_origin, _restRotation);
            _previous = _current = new Pose(transform.position, transform.rotation);
        }

        internal PlatformMotionSample Sample(Vector3 previousFoot)
        {
            if (_previous.position.Equals(_current.position) && _previous.rotation.Equals(_current.rotation))
            {
                return new PlatformMotionSample(StableId, _previous, _current, Vector3.zero, 0f);
            }

            Vector3 local = Quaternion.Inverse(_previous.rotation) * (previousFoot - _previous.position);
            Vector3 delta = _current.position + _current.rotation * local - previousFoot;
            Vector3 before = Vector3.ProjectOnPlane(_previous.rotation * Vector3.forward, Vector3.up);
            Vector3 after = Vector3.ProjectOnPlane(_current.rotation * Vector3.forward, Vector3.up);
            float yaw = Vector3.SignedAngle(before, after, Vector3.up);
            return new PlatformMotionSample(StableId, _previous, _current, delta, yaw);
        }

        private void ValidateParent()
        {
            MovingPlatformComponent slow = this;
            MovingPlatformComponent fast = this;
            while (fast._parent != null && fast._parent._parent != null)
            {
                slow = slow._parent;
                fast = fast._parent._parent;
                if (slow == fast)
                {
                    throw new ArgumentException("平台父子轨迹不可循环引用。");
                }
            }

            if (_parent != null && (!transform.IsChildOf(_parent.transform) || _parent == this))
            {
                throw new ArgumentException("父平台必须是当前平台的 Transform 祖先。");
            }
        }

        private Vector3 AdvanceTranslation(float dt)
        {
            if (_mode == TrackMode.AutomaticLooping360)
            {
                return Vector3.zero;
            }

            bool pingPong = _mode == TrackMode.PingPong;
            int segments = pingPong ? 2 : _points.Length - 1;
            _translationTime = (_translationTime + dt) % ((double)_segmentSeconds * segments);
            double step = _translationTime / _segmentSeconds;
            int segment = (int)step;
            int next = pingPong ? 1 - segment : segment + 1;
            float blend = ClimbConfig.Smooth01((float)(step - segment));
            return _points[segment] + (_points[next] - _points[segment]) * blend;
        }

        private float AdvanceYaw(float dt)
        {
            if (!_rotate && _mode != TrackMode.AutomaticLooping360)
            {
                return 0f;
            }

            _yawTime = (_yawTime + dt) % _yawPeriod;
            return (float)(360.0 * (_yawTime / _yawPeriod));
        }

        public enum TrackMode
        {
            AutomaticLooping = 3,
            AutomaticLooping360 = 4,
            PingPong = 5
        }
    }
}
