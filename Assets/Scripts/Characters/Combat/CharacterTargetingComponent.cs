using System;
using UnityEngine;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterTargetingComponent : CharacterComponentBase
    {
        private const int Capacity = 64;

        [Header("锁定配置与场景目标")]
        [SerializeField] private TargetingConfig _config;

        [SerializeField] private Camera _camera;

        [SerializeField] private TargetableMarker[] _initialTargets = Array.Empty<TargetableMarker>();

        [SerializeField] private bool _forbidLockon;

        private readonly TargetableMarker[] _targets = new TargetableMarker[Capacity];

        private readonly Candidate[] _candidates = new Candidate[Capacity];

        private readonly Plane[] _frustumPlanes = new Plane[6];

        private TargetableMarker _hard;

        private TargetableMarker _soft;

        private CameraController _cameraRig;

        private int _count;

        private double _clock;

        private double _outsideSeconds;

        private Vector3 _previousSwitch;

        private Vector3 _planarForward = Vector3.forward;

        private bool _reselectHard;

        private bool _pendingLockToggle;

        private int _pendingSwitch;

        public ITargetable HardTarget => _hard != null ? _hard : null;

        public ITargetable SoftTarget => _soft != null ? _soft : null;

        public ITargetable CurrentTarget => _hard != null ? _hard : SoftTarget;

        public bool HasHostileTarget => Eligible(_hard != null ? _hard : _soft);

        public bool IsLockonForbidden => !Owner.IsAlive || _forbidLockon;

        internal TargetingConfig Config => _config;

        internal bool WasTargetChangeInputReleased { get; private set; } = true;

        internal double LastHardChangeTime { get; private set; }

        protected override void OnInitialize()
        {
            SetCamera(_camera != null ? _camera : Camera.main);
            foreach (TargetableMarker marker in _initialTargets)
            {
                RegisterTarget(marker);
            }
        }

        public override void ResetComponent()
        {
            ClearTargets();
            _clock = 0d;
            LastHardChangeTime = 0d;
        }

        public bool RegisterTarget(TargetableMarker marker)
        {
            if (marker == null || marker.StableId <= 0)
            {
                return false;
            }

            for (int index = _count - 1; index >= 0; index--)
            {
                if (_targets[index] == null)
                {
                    RemoveAt(index);
                }
                else if (_targets[index].StableId == marker.StableId)
                {
                    return false;
                }
            }

            if (_count == Capacity)
            {
                return false;
            }

            marker.InitializeAimPoint();
            _targets[_count++] = marker;
            return true;
        }

        public void UnregisterTarget(TargetableMarker marker)
        {
            for (int index = 0; index < _count; index++)
            {
                if (!ReferenceEquals(_targets[index], marker))
                {
                    continue;
                }

                RemoveAt(index);
                if (ReferenceEquals(_hard, marker))
                {
                    SetHard(null);
                    _reselectHard = true;
                }

                if (ReferenceEquals(_soft, marker))
                {
                    _soft = null;
                    _outsideSeconds = 0d;
                }

                return;
            }
        }

        internal void SetCamera(Camera camera)
        {
            _camera = camera;
            _cameraRig = camera != null ? camera.GetComponent<CameraController>() : null;
        }

        internal void ClearSwitchMemory()
        {
            _previousSwitch = Vector3.zero;
            WasTargetChangeInputReleased = true;
            _pendingLockToggle = false;
            _pendingSwitch = 0;
        }

        internal void ClearTargets()
        {
            SetHard(null);
            _soft = null;
            _outsideSeconds = 0d;
            _reselectHard = false;
            ClearSwitchMemory();
        }

        internal void Tick(in CharacterControlInput input, Vector3 worldMoveDirection, float simDt)
        {
            bool hadHard = !ReferenceEquals(_hard, null) || _reselectHard;
            if (IsLockonForbidden || (input.LockPressed && hadHard))
            {
                ClearTargets();
                return;
            }

            _pendingLockToggle ^= input.LockPressed;
            if (input.TargetSwitchButtons != 0)
            {
                _pendingSwitch = input.TargetSwitchButtons;
            }

            if (simDt <= 0f)
            {
                return;
            }

            _clock += simDt;
            if (_camera != null)
            {
                GeometryUtility.CalculateFrustumPlanes(_camera, _frustumPlanes);
                _planarForward = _cameraRig != null ? _cameraRig.PlanarForward
                    : CameraController.ResolvePlanarForward(_camera.transform.forward, _camera.transform.up, _planarForward);
            }

            Vector3 intent = worldMoveDirection.sqrMagnitude > 1e-8f ? worldMoveDirection.normalized : Owner.Rotation.Forward;
            bool toggle = _pendingLockToggle;
            int switchEdge = _pendingSwitch;
            _pendingLockToggle = false;
            _pendingSwitch = 0;
            if (toggle || _reselectHard || (hadHard && !CanKeepHard()))
            {
                SetHard(FindBest(Search.Hard, intent, _hard, Vector3.zero));
                _reselectHard = false;
                _soft = null;
                _outsideSeconds = 0d;
                ClearSwitchMemory();
                return;
            }

            if (_hard != null)
            {
                _soft = null;
                _outsideSeconds = 0d;
                SwitchHard(in input, switchEdge, intent);
            }
            else
            {
                UpdateSoft(intent, simDt);
            }
        }

        internal void SubmitFacingIntent(bool sprintApproved)
        {
            if (!sprintApproved && TryGetTargetOffset(out Vector3 offset))
            {
                Owner.Rotation.RequestFacingThisFrame(FacingSource.LockOn, offset, _config.LockOnFacingSpeed);
            }
        }

        internal bool TryGetTargetOffset(out Vector3 offset)
        {
            TargetableMarker target = _hard != null ? _hard : _soft;
            if (!Eligible(target))
            {
                offset = Vector3.zero;
                return false;
            }

            offset = target.AimPoint.position - Owner.Motor.FootPosition;
            offset.y = 0f;
            return true;
        }

        private void RemoveAt(int index)
        {
            _targets[index] = _targets[--_count];
            _targets[_count] = null;
        }

        private void SetHard(TargetableMarker target)
        {
            if (!ReferenceEquals(_hard, target))
            {
                LastHardChangeTime = _clock;
                _hard = target;
            }
        }

        private bool CanKeepHard()
        {
            if (!Eligible(_hard))
            {
                return false;
            }

            Vector3 anchor = _hard.AimPoint.position;
            Vector3 offset = anchor - Owner.Motor.FootPosition;
            offset.y = 0f;
            return _hard.IsBoss || (offset.sqrMagnitude <= _config.HardRadius * _config.HardRadius && InFrustum(anchor));
        }

        private void SwitchHard(in CharacterControlInput input, int button, Vector3 intent)
        {
            Vector2 axis = input.TargetSwitchAxis;
            bool neutral = axis.sqrMagnitude <= _config.SwitchDeadzone * _config.SwitchDeadzone;
            if (neutral && input.TargetSwitchHeldMask == 0)
            {
                WasTargetChangeInputReleased = true;
            }

            if (button == 0 && neutral)
            {
                return;
            }

            Vector3 right = Vector3.Cross(Vector3.up, _planarForward);
            Vector3 direction = button == 0 ? (right * axis.x + _planarForward * axis.y).normalized
                : (button == 1 ? -right : right);
            if (!WasTargetChangeInputReleased && Vector3.Dot(direction, _previousSwitch) >= 0f)
            {
                return;
            }

            _previousSwitch = direction;
            WasTargetChangeInputReleased = neutral && input.TargetSwitchHeldMask == 0;
            TargetableMarker next = FindBest(Search.Switch, intent, _hard, direction);
            if (next != null)
            {
                SetHard(next);
            }
        }

        private void UpdateSoft(Vector3 intent, float dt)
        {
            if (Eligible(_soft))
            {
                Vector3 anchor = _soft.AimPoint.position;
                Vector3 offset = anchor - Owner.Motor.FootPosition;
                if (InSoftKeepRange(offset) && !InFrustum(anchor))
                {
                    _outsideSeconds += dt;
                    if (_outsideSeconds < _config.SoftFrustumGrace)
                    {
                        return;
                    }

                    _soft = null;
                }
            }

            _outsideSeconds = 0d;
            _soft = FindBest(Search.Soft, intent, null, Vector3.zero);
        }

        private TargetableMarker FindBest(Search search, Vector3 intent, TargetableMarker excluded, Vector3 switchDirection)
        {
            int count = 0;
            float highest = float.NegativeInfinity;
            for (int index = 0; index < _count; index++)
            {
                TargetableMarker target = _targets[index];
                if (target != excluded && Eligible(target)
                    && TryScore(target, search, intent, switchDirection, out Candidate candidate))
                {
                    _candidates[count++] = candidate;
                    highest = Mathf.Max(highest, candidate.Score);
                }
            }

            // 先确定全局最高分，避免同分容差随注册顺序逐个累积。
            TargetableMarker best = null;
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                Candidate candidate = _candidates[index];
                _candidates[index] = default;
                if (highest - candidate.Score <= _config.TieTolerance && (candidate.Distance < nearest
                    || (candidate.Distance == nearest && candidate.Target.StableId < best.StableId)))
                {
                    best = candidate.Target;
                    nearest = candidate.Distance;
                }
            }

            return best;
        }

        private bool TryScore(TargetableMarker target, Search search, Vector3 intent, Vector3 switchDirection, out Candidate candidate)
        {
            candidate = default;
            Vector3 anchor = target.AimPoint.position;
            Vector3 foot = Owner.Motor.FootPosition;
            Vector3 offset = anchor - foot;
            bool soft = search == Search.Soft;
            bool retained = soft && target == _soft;
            float radius = soft ? (retained ? _config.SoftKeepRadius : _config.SoftRadius) : _config.HardRadius;
            float height = offset.y;
            offset.y = 0f;
            float distance = offset.magnitude;
            float above = retained ? _config.SoftKeepHeight : (soft ? _config.SoftHeightAbove : _config.HardHeightAbove);
            float below = retained ? _config.SoftKeepHeight : (soft ? _config.SoftHeightBelow : _config.HardHeightBelow);
            if (distance > radius || height > above || height < -below || !InFrustum(anchor))
            {
                return false;
            }

            float halfCone = (soft ? _config.SoftConeAngle : _config.HardConeAngle) * 0.5f;
            float angle = Vector3.Angle(intent, offset);
            if (!retained && angle > halfCone)
            {
                return false;
            }

            if (search == Search.Switch)
            {
                Vector3 between = anchor - _hard.AimPoint.position;
                between.y = 0f;
                if (Vector3.Dot(between, switchDirection) <= 0f)
                {
                    return false;
                }

                angle = Vector3.Angle(switchDirection, between);
                halfCone = 90f;
            }

            Vector3 origin = foot + Vector3.up * _config.LosStartHeight;
            Vector3 ray = anchor - origin;
            float length = ray.magnitude;
            if (length > 1e-6f && Physics.Raycast(origin, ray / length, length, Owner.Movement.Config.SolidMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            candidate = new Candidate(target, distance, _config.Score(target.Weight, distance, radius, angle, halfCone, retained));
            return true;
        }

        private bool InSoftKeepRange(Vector3 offset)
        {
            float height = offset.y;
            offset.y = 0f;
            return Mathf.Abs(height) <= _config.SoftKeepHeight && offset.sqrMagnitude <= _config.SoftKeepRadius * _config.SoftKeepRadius;
        }

        private bool InFrustum(Vector3 anchor)
        {
            if (_camera == null)
            {
                return false;
            }

            for (int index = 0; index < _frustumPlanes.Length; index++)
            {
                if (_frustumPlanes[index].GetDistanceToPoint(anchor) < 0f)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Eligible(TargetableMarker target)
        {
            return target != null && target.IsAlive && target.IsTargetable && target.Faction == Faction.Enemy && target.AimPoint != null;
        }

        private enum Search
        {
            Hard,
            Soft,
            Switch
        }

        private readonly struct Candidate
        {
            internal TargetableMarker Target { get; }

            internal float Distance { get; }

            internal float Score { get; }

            internal Candidate(TargetableMarker target, float distance, float score)
            {
                Target = target;
                Distance = distance;
                Score = score;
            }
        }
    }
}
