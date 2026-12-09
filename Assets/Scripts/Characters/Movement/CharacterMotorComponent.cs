using System;
using UnityEngine;
using Game.Characters.Core;
using Game.World;

namespace Game.Characters.Movement
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class CharacterMotorComponent : CharacterComponentBase
    {
        private const int QueryCapacity = 64;

        [Header("平地标定（米，0 使用胶囊半径加皮肤厚度）")]
        [SerializeField] private float _contactRadiusOverride;

        private readonly RaycastHit[] _probeHits = new RaycastHit[QueryCapacity];

        private readonly RaycastHit[] _sweepHits = new RaycastHit[QueryCapacity];

        private readonly BlockingContact[] _blockingContacts = new BlockingContact[6 * QueryCapacity + 1];

        private readonly Collider[] _nearby = new Collider[QueryCapacity];

        private readonly Collider[] _overlaps = new Collider[QueryCapacity];

        private CharacterController _capsule;

        private MovementConfig _config;

        private float _effectiveContactRadius;

        private float _stepOffset;

        private float _slopeTangent;

        private double _offTime;

        private float _sourceStartY;

        private float _ledgeY;

        private float _lastSupportedFootY;

        private float _slideSpeed;

        private Vector3 _slideDirection;

        private Vector3 _edgeVelocity;

        private bool _publicAirEpisodeOpen;

        private MotionStep _pending;

        private JumpConfig _pendingJump;

        private ulong _pendingJumpId;

        private ulong _pendingKnockupId;

        private ulong _launchedKnockupId;

        private float _pendingKnockupSpeed;

        private bool _knockupAirborne;

        private JumpConfig _jumpProfile;

        private double _jumpAge;

        private float _minimumLandingAge;

        private CollisionFlags _lastMoveFlags;

        private Collider _wallSurface;

        private Vector3 _wallDirection;

        private int _wallContactAge;

        private ulong _climbExecutionId;

        private uint _climbGeneration;

        private ClimbPlan _climbPlan;

        private Vector3 _climbExpectedFoot;

        private Vector3 _climbDelta;

        private bool _climbComplete;

        private float _preClimbStepOffset;

        private bool _restoredClimbStepOffset;

        private Collider _supportSurface;

        private PlatformMotionSample _platformStep;

        private float _platformRawDt;

        private int _lastPlatformId;

        private Vector3 _lastPlatformVelocity;

        private Vector3 _platformCarryXZ;

        private float _platformCarryY;

        private bool _hasPlatformCarryY;

        public event Action LeftGround;

        public event Action<LandingSample> Landed;

        public LocomotionMode Mode { get; private set; }

        public bool Supported { get; private set; }

        public bool NearGround { get; private set; }

        public Vector3 GroundNormal { get; private set; } = Vector3.up;

        public bool IsSourceFalling { get; internal set; }

        public Vector3 ActualVelocity { get; private set; }

        public float VerticalSpeed { get; private set; }

        public Vector3 FootPosition => Foot;

        public Vector3 PlanarActualVelocity => new Vector3(ActualVelocity.x, 0f, ActualVelocity.z);

        public Vector3 LastDisplacement { get; private set; }

        internal Vector3 LastOrdinaryDisplacement { get; private set; }

        public float LastStepSeconds { get; private set; }

        internal ulong JumpEpisodeExecutionId { get; private set; }

        public float EffectiveContactRadius => _effectiveContactRadius;

        public float SlideSpeed => _slideSpeed;

        internal int RidingPlatformId => _lastPlatformId;

        internal Vector3 PlatformCarryVelocity => _platformCarryXZ;

#if UNITY_EDITOR
        internal MotionStep LastSubmittedStep { get; private set; }

        internal int SubmissionCount { get; private set; }

        internal int MoveWorldCount { get; private set; }
#endif

        private int StaticQueryMask => Owner.Combat != null && Owner.Combat.Config != null ? Owner.Combat.Config.StaticMask.value : -1;

        private int GroundQueryMask => _config.GroundMask.value & StaticQueryMask;

        private int SolidQueryMask => _config.SolidMask.value & StaticQueryMask;

        private Vector3 BottomCenter => transform.TransformPoint(_capsule.center)
            - Vector3.up * (_capsule.height * 0.5f - _capsule.radius);

        private Vector3 Foot => BottomCenter - Vector3.up * _capsule.radius;

        private float ObstacleRadius => _capsule.radius + _config.SkinWidth + _config.ContactEpsilon;

        protected override void OnInitialize()
        {
            _capsule = GetComponent<CharacterController>();
            _config = Owner.Movement?.Config;
            if (_config == null)
            {
                return;
            }

            float radius = _config.ControllerRadiusOverride > 0f ? _config.ControllerRadiusOverride : _config.Radius;
            _capsule.height = _config.Height;
            _capsule.radius = radius;
            _capsule.center = _config.FootAtRoot ? Vector3.up * (_config.Height * 0.5f) : Vector3.zero;
            _capsule.skinWidth = _config.SkinWidth;
            _capsule.slopeLimit = Mathf.Acos(_config.MovementSlopeCos) * Mathf.Rad2Deg;
            _slopeTangent = Mathf.Tan(_capsule.slopeLimit * Mathf.Deg2Rad);
            _stepOffset = Mathf.Min(2f * _config.GroundDetectionSkinWidth, _capsule.height - 2f * _capsule.radius);
            _capsule.minMoveDistance = _config.MinMoveDistance;
            _effectiveContactRadius = _contactRadiusOverride > 0f ? _contactRadiusOverride : radius + _config.SkinWidth;
            ResetComponent();
        }

        public override void ResetComponent()
        {
            if (_config == null)
            {
                return;
            }

            _pending = default;
            _pendingKnockupId = 0;
            _launchedKnockupId = 0;
            _knockupAirborne = false;
            _pendingJump = null;
            _pendingJumpId = 0;
            _jumpProfile = null;
            _jumpAge = 0d;
            JumpEpisodeExecutionId = 0;
            if (_climbExecutionId != 0)
            {
                ExitClimbing(_climbExecutionId, false);
            }

            if (!_restoredClimbStepOffset)
            {
                _capsule.stepOffset = _stepOffset;
            }

            _wallSurface = null;
            ClearPlatformMotion();
            ClearMotionSample();
            VerticalSpeed = 0f;
            ClearSlide();
            _edgeVelocity = Vector3.zero;
            _offTime = 0d;
            IsSourceFalling = false;
            _publicAirEpisodeOpen = false;
            _ledgeY = _lastSupportedFootY = _sourceStartY = Foot.y;
            SetGround(Probe(BottomCenter, _config.GroundDetectionSkinWidth));
            Mode = Supported ? LocomotionMode.Grounded : LocomotionMode.Airborne;
        }

        public void Teleport(Vector3 position) => Teleport(position, 0);

        internal void Teleport(Vector3 position, ulong preserveReturnExecutionId)
        {
            if (Owner.Simulation != null && Owner.Simulation.DeferTeleport(Owner, position, preserveReturnExecutionId))
            {
                return;
            }

            bool preserveReturn = Owner.Actions != null && Owner.Actions.CanPreserveReturn(preserveReturnExecutionId);
            if (Owner.Actions != null && (Owner.IsAlive || Owner.Combat == null))
            {
                if (preserveReturn)
                {
                    Owner.Actions.ClearPendingRequest();
                }
                else
                {
                    Owner.Actions.CancelCurrent(ActionCancelReason.Teleport);
                }

                Owner.Movement.BeginFrameIntent();
                Owner.Rotation.BeginFrameIntent();
            }

            Owner.Targeting?.ClearTargets();
            Owner.Movement.ClearPreviousStepGait();
            TeleportPosition(position);
            if (!preserveReturn)
            {
                Owner.Animation?.ResetComponent();
            }
        }

        internal Vector3 RootPositionAtFoot(Vector3 foot) => transform.position + (foot - Foot);

        internal void PlaceAtRespawn(Vector3 position) => TeleportPosition(position);

        internal bool CanOccupyFootPose(Vector3 foot)
        {
            float radius = _capsule.radius - _config.ContactEpsilon;
            Vector3 lower = foot + Vector3.up * _capsule.radius;
            Vector3 upper = lower + Vector3.up * (_capsule.height - 2f * _capsule.radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, _overlaps,
                SolidQueryMask | (1 << gameObject.layer), QueryTriggerInteraction.Ignore);
            bool clear = count < _overlaps.Length;
            for (int i = 0; i < count; i++)
            {
                clear &= IsOwn(_overlaps[i]);
                _overlaps[i] = null;
            }

            return clear;
        }

        private void TeleportPosition(Vector3 position)
        {
            _capsule.enabled = false;
            transform.position = position;
            _capsule.enabled = true;
            if (Owner.Simulation == null)
            {
                Physics.SyncTransforms();
            }
            else
            {
                Owner.Simulation.SynchronizePoseChanges();
            }

            ResetComponent();
        }

        public bool CalibrateOnFlatGround()
        {
            float reach = _capsule.radius + _stepOffset + 2f * _config.SkinWidth;
            if (!RayGround(BottomCenter, reach, out RaycastHit hit) || hit.normal.y < 0.9999f)
            {
                return false;
            }

            MoveWorld(Vector3.down * reach);
            if (!RayGround(BottomCenter, reach, out hit) || hit.normal.y < 0.9999f)
            {
                return false;
            }

            float measured = Vector3.Dot(BottomCenter - hit.point, hit.normal);
            if (measured <= 0f)
            {
                return false;
            }

            _contactRadiusOverride = _effectiveContactRadius = measured;
            ResetComponent();
            return true;
        }

        internal bool IsOwn(Collider other)
        {
            return other == _capsule || other.transform.IsChildOf(transform);
        }

        internal void ClearMotionSample()
        {
            LastDisplacement = Vector3.zero;
            LastOrdinaryDisplacement = Vector3.zero;
            LastStepSeconds = 0f;
            ActualVelocity = Vector3.zero;
        }

        internal void ClearStatusSlide()
        {
            ClearSlide();
            StopJumpDrive(_pendingJumpId != 0 ? _pendingJumpId : JumpEpisodeExecutionId);
        }

        internal void RequestJumpThisFrame(ulong executionId, JumpConfig profile)
        {
            if (executionId != 0 && profile != null && Owner.Actions?.ActiveExecutionId == executionId)
            {
                _pendingJumpId = executionId;
                _pendingJump = profile;
            }
        }

        internal void RequestKnockupThisFrame(ulong executionId, float verticalSpeed)
        {
            if (verticalSpeed > 0f && float.IsFinite(verticalSpeed) && IsActiveHitReaction(executionId)
                && executionId != _launchedKnockupId)
            {
                _pendingKnockupId = executionId;
                _pendingKnockupSpeed = verticalSpeed;
            }
        }

        internal void StopJumpDrive(ulong executionId)
        {
            if (executionId == 0)
            {
                return;
            }

            if (_pendingKnockupId == executionId)
            {
                _pendingKnockupId = 0;
            }

            if (_pendingJumpId == executionId)
            {
                _pendingJumpId = 0;
                _pendingJump = null;
            }

            if (JumpEpisodeExecutionId == executionId && Mode == LocomotionMode.Airborne)
            {
                _jumpProfile = null;
                IsSourceFalling = true;
            }
        }

        internal bool TryGetWallDirection(out Vector3 worldDirection)
        {
            bool valid = _wallContactAge <= 1 && _wallSurface != null && _wallSurface.enabled
                && _wallSurface.gameObject.activeInHierarchy;
            worldDirection = valid ? _wallDirection : Vector3.zero;
            return valid;
        }

        internal bool TryFindClimbEdge(Vector3 direction, out ClimbPlan plan)
        {
            plan = default;
            if (!Supported || Mode != LocomotionMode.Grounded)
            {
                return false;
            }

            direction = HorizontalNormal(direction);
            float facing = Vector3.Dot(Owner.Rotation.Forward, direction);
            Vector3 foot = Foot;
            Vector3 origin = foot + Vector3.up * (ClimbConfig.MinHeight * 0.5f);
            if (!FindClimbWall(origin, direction, out RaycastHit wall))
            {
                return false;
            }

            Vector3 target = wall.point + direction * (EffectiveContactRadius + _capsule.skinWidth);
            if (!TryReadClimbTop(target, foot.y, ClimbConfig.MaxHeight + ClimbConfig.MinimalClearance,
                out float top, wall.collider.bounds.max.y))
            {
                return false;
            }

            target.y = top;
            float height = top - foot.y;
            float clearance = ReadClimbClearance(target);
            if (!ClimbConfig.IsEdgeGeometry(height, wall.distance, facing, clearance)
                || !HasEdgePath(foot, target))
            {
                return false;
            }

            plan = new ClimbPlan(foot, target, HorizontalNormal(wall.normal), null, LadderState.Inactive,
                ClimbConfig.SelectEdge(height), Owner.LifeGeneration);
            return true;
        }

        internal bool CanStartClimb(in ClimbPlan plan)
        {
            if (Mode != LocomotionMode.Grounded || !Supported
                || (Foot - plan.StartFoot).sqrMagnitude > ClimbConfig.PoseTolerance * ClimbConfig.PoseTolerance)
            {
                return false;
            }

            if (plan.EdgeIndex >= 0)
            {
                return plan.Version == Owner.LifeGeneration && HasClimbTop(plan.TargetFoot)
                    && HasEdgePath(Foot, plan.TargetFoot);
            }

            return plan.Ladder != null && plan.Ladder.CanAttach(plan.Version, plan.EntryState)
                && CanOccupyFootPose(plan.TargetFoot) && IsClimbPathClear(Foot, plan.TargetFoot);
        }

        internal bool TryEnterClimbing(ulong executionId, in ClimbPlan plan)
        {
            if (executionId == 0 || !CanStartClimb(in plan))
            {
                return false;
            }

            _climbExecutionId = executionId;
            _climbGeneration = Owner.LifeGeneration;
            _climbPlan = plan;
            _climbExpectedFoot = plan.StartFoot;
            _preClimbStepOffset = _capsule.stepOffset;
            _capsule.stepOffset = 0f;
            _restoredClimbStepOffset = false;
            if (plan.Ladder != null)
            {
                plan.Ladder.Attach(Owner, executionId);
            }

            ClearPlatformMotion();
            ClearSlide();
            _edgeVelocity = Vector3.zero;
            _wallSurface = null;
            _publicAirEpisodeOpen = false;
            _offTime = 0d;
            VerticalSpeed = 0f;
            IsSourceFalling = false;
            Mode = LocomotionMode.Climbing;
            Supported = NearGround = false;
            GroundNormal = Vector3.up;
            return true;
        }

        internal void SubmitClimb(ulong executionId, in ClimbPlan plan, Vector3 delta, bool complete)
        {
            if (executionId != 0 && executionId == _climbExecutionId && _climbGeneration == Owner.LifeGeneration
                && _climbPlan.Version == plan.Version && _climbPlan.Ladder == plan.Ladder && _climbPlan.EdgeIndex == plan.EdgeIndex)
            {
                _climbDelta = delta;
                _climbComplete = complete;
            }
        }

        internal void ExitClimbing(ulong executionId, bool tryGrounded)
        {
            if (executionId == 0 || executionId != _climbExecutionId)
            {
                return;
            }

            if (_climbPlan.Ladder != null)
            {
                _climbPlan.Ladder.Release(Owner, executionId);
            }

            _climbPlan = default;
            _climbExecutionId = 0;
            _climbDelta = Vector3.zero;
            _climbComplete = false;
            _capsule.stepOffset = _preClimbStepOffset;
            _restoredClimbStepOffset = true;
            SetGround(tryGrounded ? Probe(BottomCenter, _config.GroundDetectionSkinWidth) : default);
            Mode = Supported ? LocomotionMode.Grounded : LocomotionMode.Airborne;
            _ledgeY = _lastSupportedFootY = _sourceStartY = Foot.y;
        }

        internal bool IsClimbPathClear(Vector3 start, Vector3 end)
        {
            return PreviewCapsule(BottomCenter + (start - Foot), end - start, null) >= 1f;
        }

        internal void PreparePlatformMotion(Stage4World world, float rawDt)
        {
            if (!Owner.IsAlive || Mode == LocomotionMode.Climbing)
            {
                return;
            }

            if (world != null && Supported && _supportSurface != null && _supportSurface.enabled
                && world.TryGetPlatform(_supportSurface.GetInstanceID(), out MovingPlatformComponent platform))
            {
                PlatformMotionSample sample = platform.Sample(Foot);
                SetPlatformStep(in sample, rawDt);
            }
            else if (_lastPlatformId != 0)
            {
                BeginPlatformCarry();
            }

            Owner.Rotation.RequestPlatformYawThisFrame(_platformStep.YawDelta);
        }

        internal void SetPlatformStep(in PlatformMotionSample sample, float rawDt)
        {
            _platformStep = sample;
            _platformRawDt = rawDt;
            if (sample.StableId != 0)
            {
                _lastPlatformId = sample.StableId;
                _lastPlatformVelocity = rawDt > 1e-5f ? sample.FootDelta / rawDt : Vector3.zero;
                _platformCarryXZ = Vector3.zero;
                _hasPlatformCarryY = false;
            }
        }

        internal void ClearPlatformMotion()
        {
            _supportSurface = null;
            _platformStep = default;
            _platformRawDt = 0f;
            _lastPlatformId = 0;
            _lastPlatformVelocity = Vector3.zero;
            _platformCarryXZ = Vector3.zero;
            _platformCarryY = 0f;
            _hasPlatformCarryY = false;
        }

        internal void Submit(in MotionStep step)
        {
            _pending = step;
#if UNITY_EDITOR
            LastSubmittedStep = step;
            SubmissionCount++;
#endif
        }

        internal void Tick(float simDt)
        {
            MotionStep step = _pending;
            _pending = default;
            LastOrdinaryDisplacement = Vector3.zero;
            PlatformMotionSample platform = _platformStep;
            _platformStep = default;
            if (simDt <= 0f)
            {
                _pendingJump = null;
                _pendingJumpId = 0;
                if (platform.StableId != 0)
                {
                    TickPlatform(default, in platform, 0f);
                }

                return;
            }

            if (Mode == LocomotionMode.Climbing)
            {
                TickClimb(simDt);
                return;
            }

            _restoredClimbStepOffset = false;
            _wallContactAge = Mathf.Min(2, _wallContactAge + 1);
            ConsumeJumpRequest();
            ConsumeKnockupRequest();
            if (platform.StableId != 0)
            {
                TickPlatform(in step, in platform, simDt);
                return;
            }

            if (_hasPlatformCarryY)
            {
                VerticalSpeed += _platformCarryY;
                _hasPlatformCarryY = false;
            }

            if (_platformCarryXZ.sqrMagnitude > 0f)
            {
                step = new MotionStep(step.PlanarVelocity, step.PlanarDisplacement, step.ExtraDisplacement + _platformCarryXZ * simDt,
                    step.HasAutonomousDisplacement);
            }

            TickTerrain(in step, simDt);
        }

        private void TickTerrain(in MotionStep step, float simDt)
        {
            Vector3 start = transform.position;
            bool wasSupported = Supported;
            float planarTravel = Mathf.Max(step.PlanarVelocity.magnitude * simDt,
                new Vector2(step.PlanarDisplacement.x, step.PlanarDisplacement.z).magnitude);
            float budget = Mathf.Min(_stepOffset, _config.GroundDetectionSkinWidth + planarTravel * _slopeTangent);
            float reach = Mathf.Max(_config.GroundDetectionSkinWidth, budget);
            GroundProbe before = ProbeAndRecover(reach);
            bool carried = !_knockupAirborne && JumpEpisodeExecutionId == 0 && IsSupported(before.Support);
            MoveHorizontal(in step, before, carried, reach);
            if (_jumpProfile != null)
            {
                TickDrivenJump(start, simDt, reach);
                return;
            }

            GroundProbe ground = ProbeAndRecover(reach);
            if (carried && VerticalSpeed <= 0f && step.ExtraDisplacement.y <= 0f
                && ground.Support.Exists && ground.Support.Gap > _config.ContactEpsilon && ground.Support.VerticalGap <= budget)
            {
                MoveWorld(Vector3.down * ground.Support.VerticalGap);
                ground = ProbeAndRecover(reach);
            }

            float impactSpeed = VerticalSpeed;
            if (_knockupAirborne || JumpEpisodeExecutionId != 0 || (!IsSupported(ground.Support) && !ground.RecoveryLimited) || VerticalSpeed > 0f)
            {
                Vector3 requested = step.PlanarDisplacement + step.ExtraDisplacement;
                float remaining = simDt;
                if (_knockupAirborne && VerticalSpeed > 0f)
                {
                    float gravity = _config.Gravity * Owner.Movement.GravityMultiplier;
                    float ascent = gravity > 0f ? VerticalSpeed / gravity : remaining;
                    if (ascent > 0f && ascent < remaining)
                    {
                        ground = AdvanceVertical(ground, requested, ascent, reach);
                        remaining -= ascent;
                    }
                }

                ground = AdvanceVertical(ground, requested, remaining, reach);
                impactSpeed = VerticalSpeed;
            }

            FinishGroundMotion(ground, start, wasSupported, impactSpeed, simDt);
        }

        internal static SurfaceKind Classify(float ny, float slopeCos, float wallCos)
        {
            if (ny >= slopeCos)
            {
                return SurfaceKind.Support;
            }

            return ny <= wallCos ? SurfaceKind.Wall : SurfaceKind.Steep;
        }

        internal static float IntegrateFall(ref float speed, float gravity, float limit, float dt)
        {
            float initial = Mathf.Max(speed, -limit);
            speed = initial;
            if (gravity <= 0f)
            {
                return initial * dt;
            }

            float tau = Mathf.Min(dt, Mathf.Max(0f, (initial + limit) / gravity));
            speed = Mathf.Max(-limit, initial - gravity * dt);
            return initial * tau - 0.5f * gravity * tau * tau - limit * (dt - tau);
        }

        internal static float IntegrateSlide(ref float speed, float gravity, float ny, float limit, float dt)
        {
            float acceleration = gravity * Mathf.Sqrt(Mathf.Max(0f, 1f - ny * ny));
            return IntegrateTravel(ref speed, acceleration, limit, dt);
        }

        internal static LandingSample MakeLanding(float sourceDrop, float geometricDrop, MovementConfig config)
        {
            if (sourceDrop <= config.FallDamageStartHeight)
            {
                return new LandingSample(sourceDrop, geometricDrop, 0f, FallBand.Safe);
            }

            if (sourceDrop >= config.FallKillHeight)
            {
                return new LandingSample(sourceDrop, geometricDrop, 1f, FallBand.Lethal);
            }

            float severity = (sourceDrop - config.FallDamageStartHeight)
                / (config.FallKillHeight - config.FallDamageStartHeight) * config.FallDamageMultiplier;
            return new LandingSample(sourceDrop, geometricDrop, severity, FallBand.DamageRange);
        }

        internal static float IntegrateJumpGravity(ref float speed, double gravity, double limit,
            double weight, double slope, double h)
        {
            double initial = Math.Max(speed, -limit);
            double tau = gravity > 0d ? Math.Min(h, TimeToSpeed((initial + limit) / gravity, weight, slope)) : h;
            double fall = gravity * (weight * tau * tau / 2d + slope * tau * tau * tau / 6d);
            speed = (float)Math.Max(-limit, initial - gravity * (weight * h + slope * h * h / 2d));
            return (float)(initial * tau - fall - limit * (h - tau));
        }

        private bool FindClimbWall(Vector3 origin, Vector3 direction, out RaycastHit wall)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, _sweepHits, ClimbConfig.MaxDistance,
                SolidQueryMask, QueryTriggerInteraction.Ignore);
            wall = default;
            if (count == _sweepHits.Length)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _sweepHits[i];
                if (hit.distance > 0f && (wall.distance == 0f || hit.distance < wall.distance)
                    && Mathf.Abs(hit.normal.y) <= _config.MovementWallCos && !IsOwn(hit.collider))
                {
                    wall = hit;
                }
            }

            return wall.distance > 0f;
        }

        private bool TryReadClimbTop(Vector3 target, float baseY, float reach, out float top, float maxSurfaceY = float.PositiveInfinity)
        {
            Vector3 origin = new Vector3(target.x, baseY + reach, target.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _probeHits, reach + _config.ContactEpsilon,
                GroundQueryMask, QueryTriggerInteraction.Ignore);
            top = float.NegativeInfinity;
            if (count == _probeHits.Length)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _probeHits[i];
                if (hit.distance > 0f && hit.normal.y >= _config.MovementSlopeCos && !IsOwn(hit.collider))
                {
                    float y = hit.collider is BoxCollider && hit.normal.Equals(Vector3.up) ? hit.collider.bounds.max.y : hit.point.y;
                    if (y <= maxSurfaceY)
                    {
                        top = Mathf.Max(top, y);
                    }
                }
            }

            return float.IsFinite(top);
        }

        private float ReadClimbClearance(Vector3 top)
        {
            int count = Physics.RaycastNonAlloc(top, Vector3.up, _probeHits, ClimbConfig.MinimalClearance,
                SolidQueryMask, QueryTriggerInteraction.Ignore);
            float clearance = count < _probeHits.Length ? ClimbConfig.MinimalClearance : 0f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _probeHits[i];
                if (hit.distance > 0f && !IsOwn(hit.collider))
                {
                    clearance = Mathf.Min(clearance, hit.distance);
                }
            }

            return clearance;
        }

        private bool HasEdgePath(Vector3 start, Vector3 target)
        {
            Vector3 landing = target + Vector3.up * _capsule.skinWidth;
            Vector3 lifted = new Vector3(start.x, landing.y, start.z);
            return CanOccupyFootPose(landing) && IsClimbPathClear(start, lifted) && IsClimbPathClear(lifted, landing);
        }

        private bool HasClimbTop(Vector3 target)
        {
            return TryReadClimbTop(target, target.y - ClimbConfig.PoseTolerance, 2f * ClimbConfig.PoseTolerance, out float top)
                && Mathf.Abs(top - target.y) <= ClimbConfig.PoseTolerance && ReadClimbClearance(target) >= ClimbConfig.MinimalClearance
                && CanOccupyFootPose(target + Vector3.up * _capsule.skinWidth);
        }

        private void TickClimb(float dt)
        {
            Vector3 start = transform.position;
            ulong id = _climbExecutionId;
            bool edge = _climbPlan.EdgeIndex >= 0;
            bool valid = _climbGeneration == Owner.LifeGeneration && (edge ? HasClimbTop(_climbPlan.TargetFoot)
                : _climbPlan.Ladder != null && _climbPlan.Ladder.IsAttached(Owner, id, _climbPlan.Version));
            if (!valid || (Owner.StatusEffects?.IsFrozen == true && (Owner.Actions?.ActiveAction?.StepRate ?? 1f) > Owner.StatusTimeScale))
            {
                ExitClimbing(id, false);
                PublishMotion(start, dt);
                return;
            }

            _climbExpectedFoot += _climbDelta;
            if (_climbDelta.sqrMagnitude > 0f)
            {
                MoveWorld(_climbDelta);
            }

            _climbDelta = Vector3.zero;
            if (_climbComplete)
            {
                bool grounded = TrySettleClimb(_climbExpectedFoot.y);
                ExitClimbing(id, grounded);
            }
            else if ((Foot - _climbExpectedFoot).sqrMagnitude > ClimbConfig.PoseTolerance * ClimbConfig.PoseTolerance)
            {
                ExitClimbing(id, false);
            }

            PublishMotion(start, dt);
        }

        private bool TrySettleClimb(float expectedY)
        {
            Contact support = Probe(BottomCenter, _config.GroundDetectionSkinWidth).Support;
            if (!support.Exists || Mathf.Abs(support.HeightAt(Foot) + _capsule.skinWidth - expectedY)
                > _capsule.skinWidth + ClimbConfig.PoseTolerance)
            {
                return false;
            }

            if (support.VerticalGap > _config.ContactEpsilon && support.VerticalGap <= _config.GroundDetectionSkinWidth)
            {
                MoveWorld(Vector3.down * support.VerticalGap);
            }

            return true;
        }

        private float PreviewCapsule(Vector3 bottom, Vector3 delta, Collider support)
        {
            float distance = delta.magnitude;
            if (distance <= 0f)
            {
                return 1f;
            }

            Vector3 direction = delta / distance;
            Vector3 top = bottom + Vector3.up * (_capsule.height - 2f * _capsule.radius);
            int count = Physics.CapsuleCastNonAlloc(bottom, top, _capsule.radius - _config.ContactEpsilon, direction,
                _sweepHits, distance, SolidQueryMask, QueryTriggerInteraction.Ignore);
            float allowed = count < _sweepHits.Length ? distance : 0f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _sweepHits[i];
                if (hit.distance > 0f && !IsOwn(hit.collider) && Vector3.Dot(hit.normal, direction) < 0f
                    && (hit.collider != support || hit.normal.y < _config.MovementSlopeCos))
                {
                    allowed = Mathf.Min(allowed, hit.distance);
                }
            }

            return allowed / distance;
        }

        private void RememberWallContact(Vector3 bottom, Contact steep, bool steepContact, float distance, int count)
        {
            Collider surface = steepContact && Mathf.Abs(steep.Normal.y) <= _config.MovementWallCos ? steep.Surface : null;
            Vector3 normal = steep.Normal;
            float best = surface != null ? 0f : float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                BlockingContact contact = _blockingContacts[i];
                Vector3 offset = contact.Point - bottom;
                offset.y = 0f;
                float squared = offset.sqrMagnitude;
                float reach = ObstacleRadius + distance + _config.ContactEpsilon;
                if (squared <= reach * reach && squared < best && Mathf.Abs(contact.Normal.y) <= _config.MovementWallCos)
                {
                    best = squared;
                    surface = contact.Surface;
                    normal = contact.Normal;
                }
            }

            if (surface != null)
            {
                _wallSurface = surface;
                _wallDirection = -HorizontalNormal(normal);
                _wallContactAge = 0;
            }
        }

        private void TickPlatform(in MotionStep step, in PlatformMotionSample sample, float dt)
        {
            Vector3 start = transform.position;
            bool wasSupported = Supported;
            Collider support = _supportSurface;
            float reach = _config.GroundDetectionSkinWidth;
            Vector3 offset = sample.FootDelta;
            GroundProbe follow = Probe(BottomCenter + offset, reach);
            bool launching = JumpEpisodeExecutionId != 0 || _knockupAirborne || VerticalSpeed > 0f;
            Vector3 ordinary = step.PlanarDisplacement;
            if (!launching && IsSupported(follow.Support) && ordinary.sqrMagnitude > 0f)
            {
                ordinary = Vector3.ProjectOnPlane(ordinary, follow.Support.Normal).normalized * ordinary.magnitude;
            }

            Vector3 extra = step.ExtraDisplacement;
            if (dt > 0f)
            {
                GroundProbe destination = Probe(BottomCenter + offset + ordinary + extra, reach);
                extra.y += PlatformVerticalStep(destination.Support, reach, launching, dt);
            }

            float fraction = PreviewCapsule(BottomCenter, offset + ordinary + extra, support);
            Vector3 delta = fraction * (offset + ordinary + extra);
            bool hitCeiling = false;
            if (delta.sqrMagnitude > 0f)
            {
                MoveWorld(delta);
                hitCeiling = delta.y > 0f && (_lastMoveFlags & CollisionFlags.Above) != 0;
                if (hitCeiling && VerticalSpeed > 0f)
                {
                    VerticalSpeed = 0f;
                }
            }

            Vector3 actual = transform.position - start;
            if (step.HasAutonomousDisplacement)
            {
                LastOrdinaryDisplacement = ProveOrdinaryDisplacement(actual, ordinary * fraction, (offset + extra) * fraction);
            }

            GroundProbe ground = Probe(BottomCenter, reach);
            if (dt > 0f)
            {
                FinishGroundMotion(ground, start, wasSupported, VerticalSpeed, dt);
            }
            else
            {
                SetGround(ground);
                PublishMotion(start, _platformRawDt);
            }

            if (launching || !Supported)
            {
                BeginPlatformCarry(launching, hitCeiling);
            }
            else if (ground.Support.Surface != support)
            {
                _lastPlatformId = 0;
                _lastPlatformVelocity = Vector3.zero;
            }
        }

        private float PlatformVerticalStep(Contact destination, float reach, bool launching, float dt)
        {
            if (!launching && destination.Exists && Mathf.Abs(destination.VerticalGap) <= reach)
            {
                return -destination.VerticalGap;
            }

            float gravity = _config.Gravity * Owner.Movement.GravityMultiplier;
            float speed = VerticalSpeed;
            float distance;
            if (_jumpProfile != null)
            {
                double cursor = _jumpAge;
                double end = cursor + dt;
                distance = 0f;
                while (cursor < end)
                {
                    double next = end;
                    GetGravitySegment(_jumpProfile.GravityKeys, cursor, ref next, out double weight, out double slope);
                    distance += IntegrateJumpGravity(ref speed, gravity, _config.MaxFallingSpeed, weight, slope, next - cursor);
                    cursor = next;
                }
            }
            else
            {
                distance = IntegrateFall(ref speed, gravity, _config.MaxFallingSpeed, dt);
            }

            VerticalSpeed = speed;
            return distance;
        }

        private static Vector3 ProveOrdinaryDisplacement(Vector3 actual, Vector3 ordinary, Vector3 other)
        {
            Vector3 direction = actual.normalized;
            float possible = Mathf.Max(0f, Vector3.Dot(ordinary, direction));
            float measured = Mathf.Max(0f, actual.magnitude - Mathf.Max(0f, Vector3.Dot(other, direction)));
            return direction * Mathf.Min(possible, measured);
        }

        private void BeginPlatformCarry(bool launching = false, bool hitCeiling = false)
        {
            _platformCarryXZ = new Vector3(_lastPlatformVelocity.x, 0f, _lastPlatformVelocity.z);
            _platformCarryY = _lastPlatformVelocity.y;
            if (hitCeiling && _platformCarryY > 0f)
            {
                _platformCarryY = 0f;
            }

            _hasPlatformCarryY = !launching && _platformCarryY != 0f;
            if (launching)
            {
                // 这一帧已走过平台纵向差。只把速度并入起跳结果，下一步才积分。
                VerticalSpeed += _platformCarryY;
            }

            _lastPlatformId = 0;
            _lastPlatformVelocity = Vector3.zero;
        }

        private void FinishGroundMotion(GroundProbe ground, Vector3 start, bool wasSupported, float impactSpeed, float simDt)
        {
            SetGround(ground);
            if (JumpEpisodeExecutionId != 0)
            {
                _jumpAge += simDt;
                Supported &= impactSpeed <= 0f && _jumpAge >= _minimumLandingAge;
                GroundNormal = Supported ? ground.Support.Normal : Vector3.up;
            }

            if (Supported)
            {
                _platformCarryXZ = Vector3.zero;
                _hasPlatformCarryY = false;
            }

            if (_knockupAirborne && impactSpeed > 0f)
            {
                Supported = false;
                NearGround = false;
                GroundNormal = Vector3.up;
            }

            if (Supported || (!_knockupAirborne && JumpEpisodeExecutionId == 0 && ground.RecoveryLimited))
            {
                VerticalSpeed = Mathf.Max(0f, VerticalSpeed);
                ClearSlide();
                _edgeVelocity = Vector3.zero;
            }
            else if (!ground.SteepContact)
            {
                ClearSlide();
            }

            if (ground.SteepContact)
            {
                _capsule.stepOffset = 0f;
            }

            PublishMotion(start, simDt);
            UpdateEpisode(wasSupported, ground.RecoveryLimited, impactSpeed, simDt);
        }

        private bool IsActiveHitReaction(ulong executionId)
        {
            CharacterAction action = Owner.Actions?.ActiveAction;
            return executionId != 0 && action != null && action.ExecutionId == executionId
                && action.Request.Kind == ActionRequestKind.HitReaction;
        }

        private void ConsumeKnockupRequest()
        {
            ulong id = _pendingKnockupId;
            _pendingKnockupId = 0;
            if (id == 0 || !IsActiveHitReaction(id))
            {
                return;
            }

            _launchedKnockupId = id;
            if (Supported && Mode == LocomotionMode.Grounded)
            {
                _ledgeY = _sourceStartY = Foot.y;
                _offTime = 0d;
                _publicAirEpisodeOpen = false;
                IsSourceFalling = false;
            }

            _knockupAirborne = true;
            _jumpProfile = null;
            JumpEpisodeExecutionId = 0;
            _edgeVelocity = Vector3.zero;
            ClearSlide();
            Supported = false;
            NearGround = false;
            GroundNormal = Vector3.up;
            VerticalSpeed = _pendingKnockupSpeed;
            Mode = LocomotionMode.Airborne;
            _capsule.stepOffset = 0f;
        }

        private void ConsumeJumpRequest()
        {
            JumpConfig profile = _pendingJump;
            ulong id = _pendingJumpId;
            _pendingJump = null;
            _pendingJumpId = 0;
            if (profile == null || Mode != LocomotionMode.Grounded || Owner.Actions?.ActiveExecutionId != id)
            {
                return;
            }

            _jumpProfile = profile;
            JumpEpisodeExecutionId = id;
            _jumpAge = 0d;
            _minimumLandingAge = profile.MinimumLandingAge;
            _ledgeY = _sourceStartY = Foot.y;
            _offTime = 0d;
            _edgeVelocity = Vector3.zero;
            ClearSlide();
            IsSourceFalling = false;
            Supported = false;
            NearGround = false;
            GroundNormal = Vector3.up;
            VerticalSpeed = profile.InitialVerticalSpeed;
            Mode = LocomotionMode.Airborne;
            _capsule.stepOffset = 0f;
            _publicAirEpisodeOpen = true;
            LeftGround?.Invoke();
        }

        private void TickDrivenJump(Vector3 start, float dt, float reach)
        {
            double time = _jumpAge;
            double end = time + dt;
            double gravity = _config.Gravity * Owner.Movement.GravityMultiplier;
            ReadOnlySpan<Vector2> keys = _jumpProfile.GravityKeys;
            while (time < end)
            {
                time = MoveJumpSlice(keys, time, end, gravity);
                if (VerticalSpeed <= 0f && time >= _minimumLandingAge && IsSupported(Probe(BottomCenter, reach).Support))
                {
                    break;
                }
            }

            _jumpAge = time;
            GroundProbe ground = ProbeAndRecover(reach);
            SetGround(ground);
            float impact = VerticalSpeed;
            Supported &= impact <= 0f && _jumpAge >= _minimumLandingAge;
            if (Supported)
            {
                VerticalSpeed = 0f;
                _platformCarryXZ = Vector3.zero;
                _hasPlatformCarryY = false;
            }
            else
            {
                NearGround &= impact <= 0f && _jumpAge >= _minimumLandingAge;
                GroundNormal = Vector3.up;
            }

            PublishMotion(start, dt);
            UpdateEpisode(false, false, impact, dt);
        }

        private double MoveJumpSlice(ReadOnlySpan<Vector2> keys, double time, double end, double gravity)
        {
            GetGravitySegment(keys, time, ref end, out double weight, out double slope);
            if (time < _minimumLandingAge)
            {
                end = Math.Min(end, _minimumLandingAge);
            }

            // 在顶点也分步，使一次长步内的上顶、再下落分别进入碰撞求解。
            double h = end - time;
            if (VerticalSpeed > 0f && gravity > 0d)
            {
                double apex = TimeToSpeed(VerticalSpeed / gravity, weight, slope);
                if (apex < h && time + apex > time)
                {
                    end = time + apex;
                    h = end - time;
                }
            }

            float speed = VerticalSpeed;
            float dy = IntegrateJumpGravity(ref speed, gravity, _config.MaxFallingSpeed, weight, slope, h);
            MoveWorld(Vector3.up * dy);
            VerticalSpeed = dy > 0f && (_lastMoveFlags & CollisionFlags.Above) != 0 ? 0f : speed;
            return end;
        }

        private static void GetGravitySegment(ReadOnlySpan<Vector2> keys, double time, ref double end,
            out double weight, out double slope)
        {
            for (int index = 1; index < keys.Length; index++)
            {
                Vector2 right = keys[index];
                if (time < right.x)
                {
                    Vector2 left = keys[index - 1];
                    slope = ((double)right.y - left.y) / ((double)right.x - left.x);
                    weight = left.y + slope * (time - left.x);
                    end = Math.Min(end, right.x);
                    return;
                }
            }

            weight = keys[keys.Length - 1].y;
            slope = 0d;
        }

        private static double TimeToSpeed(double integral, double weight, double slope)
        {
            if (integral <= 0d)
            {
                return 0d;
            }

            // 有理化的最小非负根也涵盖线性重力段，零加速度时没有交点。
            double denominator = weight + Math.Sqrt(weight * weight + 2d * slope * integral);
            return denominator > 0d ? 2d * integral / denominator : double.PositiveInfinity;
        }

        private void PublishMotion(Vector3 start, float dt)
        {
            LastDisplacement = transform.position - start;
            LastStepSeconds = dt;
            ActualVelocity = dt > 1e-5f ? LastDisplacement / dt : Vector3.zero;
        }

        private static float IntegrateTravel(ref float speed, float acceleration, float limit, float dt)
        {
            float initial = Mathf.Clamp(speed, 0f, limit);
            speed = initial;
            if (acceleration <= 0f)
            {
                return initial * dt;
            }

            float tau = Mathf.Min(dt, (limit - initial) / acceleration);
            speed = Mathf.Min(limit, initial + acceleration * dt);
            return initial * tau + 0.5f * acceleration * tau * tau + limit * (dt - tau);
        }

        private void ClearSlide()
        {
            _slideSpeed = 0f;
            _slideDirection = Vector3.zero;
        }

        private bool IsSupported(Contact surface)
        {
            return surface.IsContact(_config.ContactEpsilon);
        }

        private void SetGround(GroundProbe probe)
        {
            Contact surface = probe.Support;
            Supported = IsSupported(surface);
            _supportSurface = Supported ? surface.Surface : null;
            NearGround = Supported || probe.RecoveryLimited || (surface.Exists && surface.Gap > _config.ContactEpsilon
                && surface.VerticalGap <= _config.GroundDetectionSkinWidth);
            GroundNormal = Supported ? surface.Normal : Vector3.up;
        }

        private GroundProbe Probe(Vector3 bottom, float budget)
        {
            float lift = _config.GroundDetectionSkinWidth;
            float radius = _capsule.radius - _config.SkinWidth;
            // 内球与外球的半径差在陡面上需要更长的竖直探测距离。
            float distance = lift + Mathf.Max(0f, _effectiveContactRadius - radius) / Mathf.Min(_config.MovementSlopeCos, 0.2f) + budget;
            int count = Physics.SphereCastNonAlloc(bottom + Vector3.up * lift, radius, Vector3.down, _probeHits,
                distance, GroundQueryMask | SolidQueryMask, QueryTriggerInteraction.Ignore);
            GroundProbe result = default;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _probeHits[index];
                if (hit.distance <= 0f || IsOwn(hit.collider))
                {
                    continue;
                }

                Vector3 normal = hit.normal;
                Vector3 point = hit.point;
                float gap = (hit.distance - lift) * normal.y + radius - _effectiveContactRadius;
                // 边缘球扫法线可能插值；替换法线时，改用同一射线的点和法线测距。
                bool faceVerified = TryGroundFace(hit, bottom, lift, out RaycastHit face);
                if (faceVerified)
                {
                    normal = face.normal;
                    point = face.point;
                    gap = Vector3.Dot(bottom - face.point, normal) - _effectiveContactRadius;
                }

                int layer = 1 << hit.collider.gameObject.layer;
                if (Classify(normal.y, _config.MovementSlopeCos, _config.MovementWallCos) == SurfaceKind.Support)
                {
                    if ((layer & GroundQueryMask) != 0
                        && CoversSupportPoint(hit, bottom, point, normal, gap, faceVerified))
                    {
                        result.Support.KeepHighestSupport(hit.collider, hit.distance, point, normal, gap, Owner.Simulation?.World != null);
                    }
                }
                else if ((layer & SolidQueryMask) != 0)
                {
                    result.Steep.KeepNearest(hit.collider, hit.distance, point, normal, gap);
                }
            }

            if (count > 0 && !IsSupported(result.Support))
            {
                FindWalkableEdgeSupport(bottom, budget, ref result);
            }

            result.SteepContact = result.Steep.IsContact(_config.ContactEpsilon) || IsSteepPlaneSkinContact(result.Steep, bottom);
            return result;
        }

        private bool IsSteepPlaneSkinContact(Contact steep, Vector3 bottom)
        {
            if (!steep.Exists || steep.Normal.y <= 0f || steep.Gap < -_config.SkinWidth || steep.Gap >= -_config.ContactEpsilon)
            {
                return false;
            }

            // 投影仍落在真实陡面上时，皮肤层内的接触可以承接沿坡滑落。
            Vector3 normal = steep.Normal;
            Vector3 contact = bottom - Vector3.Dot(bottom - steep.Point, normal) * normal;
            return CoversProjectedPoint(steep.Surface, contact, normal);
        }

        private bool TryGroundFace(RaycastHit hit, Vector3 bottom, float lift, out RaycastHit face)
        {
            float epsilon = _config.ContactEpsilon;
            Ray ray = new Ray(hit.point + Vector3.up * lift, Vector3.down);
            if (hit.collider.Raycast(ray, out face, 2f * lift)
                && (face.point - hit.point).sqrMagnitude <= epsilon * epsilon)
            {
                return true;
            }

            Vector3 inset = HorizontalNormal(hit.point - bottom) * epsilon;
            ray.origin += inset;
            return inset.sqrMagnitude > 0f && hit.collider.Raycast(ray, out face, 2f * lift)
                && Mathf.Abs(Vector3.Dot(hit.point - face.point, face.normal)) <= epsilon;
        }

        private void FindWalkableEdgeSupport(Vector3 bottom, float budget, ref GroundProbe probe)
        {
            // 两张可行面在凸脊相接时，承重点是胶囊外球与棱线的切点。
            float lift = _config.GroundDetectionSkinWidth + _config.SkinWidth / _config.MovementSlopeCos;
            int count = Physics.SphereCastNonAlloc(bottom + Vector3.up * lift, _effectiveContactRadius,
                Vector3.down, _sweepHits, lift + budget, GroundQueryMask, QueryTriggerInteraction.Ignore);
            Contact crest = default;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _sweepHits[index];
                if (hit.distance <= 0f || IsOwn(hit.collider))
                {
                    continue;
                }

                Vector3 offset = bottom - hit.point;
                float distance = offset.magnitude;
                if (distance <= 0f || offset.y < distance * _config.MovementSlopeCos)
                {
                    continue;
                }

                Vector3 normal = offset / distance;
                float gap = distance - _effectiveContactRadius;
                if (gap < -_config.SkinWidth || gap > budget * normal.y)
                {
                    continue;
                }

                Contact below = probe.Support;
                Vector3 inward = -HorizontalNormal(normal);
                bool stepLip = below.Exists && below.Gap > _config.ContactEpsilon
                    && hit.point.y > below.HeightAt(hit.point) + _config.ContactEpsilon
                    && inward.sqrMagnitude > 0f && CanStep(hit.collider, hit.point, inward, below);
                if (stepLip || HasCrestFaces(hit.point, normal))
                {
                    crest.KeepNearest(hit.collider, hit.distance, hit.point, normal, gap, radial: true);
                }
            }

            if (crest.Exists && (!probe.Support.Exists || crest.VerticalGap < probe.Support.VerticalGap))
            {
                probe.Support = crest;
            }
        }

        private bool HasCrestFaces(Vector3 point, Vector3 normal)
        {
            float step = 0.5f * _config.ContactEpsilon;
            Vector3 across = HorizontalNormal(normal) * step;
            return (across.sqrMagnitude > 0f && HasCrestFacesAcross(point, across))
                || HasCrestFacesAcross(point, Vector3.right * step)
                || HasCrestFacesAcross(point, Vector3.forward * step);
        }

        private bool HasCrestFacesAcross(Vector3 point, Vector3 across)
        {
            return TryCrestFace(point, across, out RaycastHit forward)
                && TryCrestFace(point, -across, out RaycastHit back)
                && Vector3.Dot(forward.normal - back.normal, across) > 0f;
        }

        private bool TryCrestFace(Vector3 crest, Vector3 across, out RaycastHit face)
        {
            float lift = across.magnitude * _slopeTangent + _config.ContactEpsilon;
            return RayGround(crest + across + Vector3.up * lift, 2f * lift, out face)
                && face.normal.y >= _config.MovementSlopeCos
                && Mathf.Abs(Vector3.Dot(crest - face.point, face.normal)) <= _config.ContactEpsilon;
        }

        private bool CoversSupportPoint(RaycastHit sweep, Vector3 bottom, Vector3 point, Vector3 normal, float gap,
            bool faceVerified)
        {
            Vector3 contact = bottom - Vector3.Dot(bottom - point, normal) * normal;
            float epsilon = _config.ContactEpsilon;
            if (CoversProjectedPoint(sweep.collider, contact, normal))
            {
                return true;
            }

            // 只延伸脚下顶面的安全边缘；较高的台阶顶棱不能参与抬升解穿。
            Vector3 overhang = contact - sweep.point;
            overhang.y = 0f;
            return faceVerified && Mathf.Abs(gap) <= epsilon
                && overhang.sqrMagnitude <= _config.EdgeProbeRadius * _config.EdgeProbeRadius;
        }

        private bool CoversProjectedPoint(Collider surface, Vector3 contact, Vector3 normal)
        {
            float epsilon = _config.ContactEpsilon;
            return surface.Raycast(new Ray(contact + normal * epsilon, -normal), out RaycastHit face, 2f * epsilon)
                && Vector3.Dot(face.normal, normal) >= 0.9999f;
        }

        private bool RayGround(Vector3 origin, float length, out RaycastHit nearest)
        {
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _probeHits, length,
                GroundQueryMask, QueryTriggerInteraction.Ignore);
            nearest = default;
            float best = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _probeHits[index];
                if (!IsOwn(hit.collider) && hit.distance < best)
                {
                    nearest = hit;
                    best = hit.distance;
                }
            }

            return best < float.PositiveInfinity;
        }

        private void MoveWorld(Vector3 delta)
        {
#if UNITY_EDITOR
            MoveWorldCount++;
#endif
            _lastMoveFlags = _capsule.Move(delta);
        }

        private GroundProbe ProbeAndRecover(float reach)
        {
            return RecoverGround(Probe(BottomCenter, reach), reach);
        }

        private GroundProbe RecoverGround(GroundProbe probe, float reach)
        {
            if (probe.Support.Exists && probe.Support.Gap < -_config.ContactEpsilon)
            {
                MoveWorld(Vector3.up * -probe.Support.VerticalGap);
                probe = Probe(BottomCenter, reach);
                // 只在尝试解穿后保留皮肤层内的近地状态，实支撑仍由 ContactEpsilon 判定。
                probe.RecoveryLimited = probe.Support.Exists && probe.Support.Gap >= -_config.SkinWidth
                    && probe.Support.Gap < -_config.ContactEpsilon;
            }

            return probe;
        }

        private void MoveHorizontal(in MotionStep step, GroundProbe before, bool carried, float reach)
        {
            Vector3 start = transform.position;
            bool startedOnSteep = before.SteepContact;
            if (step.PlanarDisplacement.sqrMagnitude > 0f || step.ExtraDisplacement.sqrMagnitude == 0f)
            {
                MoveHorizontalPart(step.PlanarDisplacement, Vector3.zero, before, carried, reach, startedOnSteep);
                LastOrdinaryDisplacement = transform.position - start;
            }

            if (step.ExtraDisplacement.sqrMagnitude > 0f)
            {
                if (step.PlanarDisplacement.sqrMagnitude > 0f)
                {
                    before = Probe(BottomCenter, reach);
                    carried &= IsSupported(before.Support);
                }

                MoveHorizontalPart(Vector3.zero, step.ExtraDisplacement, before, carried, reach, startedOnSteep);
            }
        }

        private void MoveHorizontalPart(Vector3 planar, Vector3 extra, GroundProbe before, bool carried, float reach, bool startedOnSteep)
        {
            if (carried && planar.sqrMagnitude > 0f)
            {
                Vector3 projected = Vector3.ProjectOnPlane(planar, before.Support.Normal).normalized * planar.magnitude;
                GroundProbe landing = Probe(BottomCenter + projected + extra, reach);
                if (landing.Support.Exists && Mathf.Abs(landing.Support.VerticalGap) <= reach)
                {
                    planar = projected;
                }
            }

            Vector3 move = planar + extra;
            Vector3 horizontal = new Vector3(move.x, 0f, move.z);
            float length = horizontal.magnitude;
            bool blocked = FilterObstacles(ref horizontal, before, carried, out Vector3 approach);
            _capsule.stepOffset = _knockupAirborne || JumpEpisodeExecutionId != 0 || blocked || startedOnSteep || before.SteepContact ? 0f : _stepOffset;
            float fraction = length > 0f ? Mathf.Clamp01(approach.magnitude / length) : 0f;
            if (approach.sqrMagnitude > 0f)
            {
                MoveWorld(approach + Vector3.up * (move.y * fraction));
            }

            float rise = planar.y * (1f - fraction);
            if (blocked && carried && rise > 0f)
            {
                Vector3 normal = before.Support.Normal;
                float tangentRise = -(normal.x * horizontal.x + normal.z * horizontal.z) / normal.y;
                rise = Mathf.Clamp(tangentRise, 0f, rise);
            }

            float up = rise + extra.y * (1f - fraction);
            Vector3 delta = new Vector3(horizontal.x, up, horizontal.z);
            if (delta.sqrMagnitude > 0f)
            {
                MoveWorld(delta);
            }
        }

        private bool FilterObstacles(ref Vector3 horizontal, GroundProbe before, bool carried, out Vector3 approach)
        {
            approach = Vector3.zero;
            float length = horizontal.magnitude;
            Vector3 direction = length > 0f ? horizontal / length : Vector3.zero;
            Vector3 bottom = BottomCenter;
            Vector3 top = bottom + Vector3.up * (_capsule.height - 2f * _capsule.radius);
            int normalCount = 0;
            float nearest = length;
            bool canReachStep = !_knockupAirborne && JumpEpisodeExecutionId == 0 && (carried || (before.Support.Exists && before.Support.Gap > 0f
                && before.Support.VerticalGap <= _stepOffset && !IsSourceFalling));
            if (length > 0f)
            {
                CollectTouchingObstacles(bottom, top, direction, before.Support, canReachStep, ref normalCount, ref nearest);
                CollectSweptObstacles(bottom, top, direction, length, before.Support, canReachStep, ref normalCount, ref nearest);
            }

            Contact steep = before.Steep;
            if (before.SteepContact
                && (HasSeparatedFaces(steep.Surface) || !HasBlockingSurface(steep.Surface, normalCount)))
            {
                Vector3 normal = ObstacleNormal(steep.Surface, steep.Point, steep.Normal, direction);
                if (IsBlockingFace(steep.Surface, bottom, steep.Point, steep.Normal, before.Support, canReachStep, ref normal)
                    && AddBlockingNormal(steep.Surface, steep.Point, normal, ref normalCount) && Vector3.Dot(direction, normal) < 0f)
                {
                    nearest = 0f;
                }
            }

            if (Owner.Actions?.ClimbConfig != null)
            {
                RememberWallContact(bottom, steep, before.SteepContact, nearest, normalCount);
            }

            // 立面切向仍可能压入凸角，已确认的径向逼近也要关闭台阶抬升。
            if (nearest >= length && AllowsDirection(horizontal, normalCount))
            {
                return false;
            }

            approach = direction * nearest;
            Vector3 tangent = ClipAgainstAll(horizontal - approach, normalCount);
            horizontal = KeepCornerClearance(bottom + approach, top + approach, tangent, normalCount);
            horizontal = Vector3.ClampMagnitude(horizontal, length - nearest);
            return true;
        }

        private void CollectTouchingObstacles(Vector3 bottom, Vector3 top, Vector3 direction, Contact support,
            bool canReachStep, ref int normalCount, ref float nearest)
        {
            float radius = ObstacleRadius;
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, _nearby,
                SolidQueryMask, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                Collider other = _nearby[index];
                if (IsOwn(other))
                {
                    continue;
                }

                if (TryTouchingObstacle(other, bottom, top, radius, direction, support, canReachStep,
                    out Vector3 point, out Vector3 normal, out bool corner)
                    && AddBlockingNormal(other, point, normal, ref normalCount)
                    && ApproachesObstacle(direction, normal, bottom - point, corner))
                {
                    nearest = 0f;
                }

                if (HasSeparatedFaces(other))
                {
                    CollectTouchingFaces(other, bottom, top, radius, direction, support, canReachStep, ref normalCount, ref nearest);
                }
            }
        }

        private bool TryTouchingObstacle(Collider surface, Vector3 bottom, Vector3 top, float radius, Vector3 direction,
            Contact support, bool canReachStep, out Vector3 point, out Vector3 normal, out bool corner)
        {
            corner = false;
            bool exact = surface is BoxCollider || surface is SphereCollider || surface is CapsuleCollider
                || (surface is MeshCollider mesh && mesh.convex);
            Vector3 closest = exact ? surface.ClosestPoint(bottom) : surface.bounds.ClosestPoint(bottom);
            Vector3 radial = bottom - closest;
            Vector3 across = -HorizontalNormal(radial);
            if (exact && across.sqrMagnitude > 0f && radial.sqrMagnitude <= radius * radius)
            {
                bool isBoxCorner = TryBoxCorner(surface, bottom, out _, out Vector3 boxFace);
                Vector3 face = isBoxCorner ? boxFace : ObstacleNormal(surface, closest, radial.normalized, across);
                if (IsBlockingFace(surface, bottom, closest, radial, support, canReachStep, ref face))
                {
                    point = closest;
                    normal = isBoxCorner ? boxFace : face;
                    corner = isBoxCorner;
                    return true;
                }
            }

            bool found = TryTouchingFace(surface, bottom, top, radius, across, closest.y, support, canReachStep, out RaycastHit hit, out normal)
                || TryTouchingFace(surface, bottom, top, radius, direction, closest.y, support, canReachStep, out hit, out normal);
            point = hit.point;
            return found;
        }

        private bool TryTouchingFace(Collider surface, Vector3 bottom, Vector3 top, float radius, Vector3 direction,
            float closestY, Contact support, bool canReachStep, out RaycastHit face, out Vector3 normal)
        {
            face = default;
            normal = Vector3.zero;
            if (direction.sqrMagnitude == 0f)
            {
                return false;
            }

            // 初始重叠不能从胶囊扫掠得到有效点；直接在胶囊截面复核立面，网格和凸体走同一条路径。
            float low = bottom.y - _capsule.radius + _config.ContactEpsilon;
            if (canReachStep)
            {
                // 下坡时保留射线行程末端的低侧，跨步高度由命中的实际接触点复核。
                float level = Mathf.Min(support.HeightAt(bottom), support.HeightAt(bottom + direction * radius));
                low = Mathf.Max(low, level + _stepOffset + _config.ContactEpsilon);
            }

            float nearFace = Mathf.Clamp(closestY - 0.5f * _config.ContactEpsilon, low, Mathf.Max(low, top.y));
            return RayBlockingFace(surface, bottom, top, nearFace, radius, direction, support, canReachStep, out face, out normal)
                || (nearFace > low && RayBlockingFace(surface, bottom, top, low, radius, direction, support, canReachStep, out face, out normal))
                || RayBlockingFace(surface, bottom, top, bottom.y, radius, direction, support, canReachStep, out face, out normal)
                || RayBlockingFace(surface, bottom, top, (bottom.y + top.y) * 0.5f, radius, direction, support, canReachStep, out face, out normal)
                || RayBlockingFace(surface, bottom, top, top.y, radius, direction, support, canReachStep, out face, out normal);
        }

        private bool RayBlockingFace(Collider surface, Vector3 bottom, Vector3 top, float height, float radius,
            Vector3 direction, Contact support, bool canReachStep, out RaycastHit hit, out Vector3 normal)
        {
            hit = default;
            normal = Vector3.zero;
            float offset = height - Mathf.Clamp(height, bottom.y, top.y);
            float extent = radius * radius - offset * offset;
            if (extent <= 0f || !surface.Raycast(new Ray(new Vector3(bottom.x, height, bottom.z), direction),
                out hit, Mathf.Sqrt(extent)))
            {
                return false;
            }

            normal = hit.normal;
            return normal.y < _config.MovementSlopeCos
                && IsBlockingFace(surface, bottom, hit.point, hit.normal, support, canReachStep, ref normal);
        }

        private void CollectTouchingFaces(Collider surface, Vector3 bottom, Vector3 top, float radius, Vector3 direction,
            Contact support, bool canReachStep, ref int normalCount, ref float nearest)
        {
            Vector3 side = Vector3.Cross(Vector3.up, direction);
            CollectTouchingFace(surface, bottom, top, radius, direction, direction, support, canReachStep, ref normalCount, ref nearest);
            CollectTouchingFace(surface, bottom, top, radius, side, direction, support, canReachStep, ref normalCount, ref nearest);
            CollectTouchingFace(surface, bottom, top, radius, -side, direction, support, canReachStep, ref normalCount, ref nearest);
            CollectTouchingFace(surface, bottom, top, radius, -direction, direction, support, canReachStep, ref normalCount, ref nearest);
        }

        private void CollectTouchingFace(Collider surface, Vector3 bottom, Vector3 top, float radius, Vector3 direction,
            Vector3 requested, Contact support, bool canReachStep, ref int normalCount, ref float nearest)
        {
            float innerRadius = _capsule.radius;
            float reach = Mathf.Sqrt(2f * (radius * radius - innerRadius * innerRadius));
            int count = Physics.CapsuleCastNonAlloc(bottom, top, innerRadius, direction, _sweepHits, reach,
                1 << surface.gameObject.layer, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _sweepHits[index];
                Vector3 axis = new Vector3(bottom.x, Mathf.Clamp(hit.point.y, bottom.y, top.y), bottom.z);
                // 小胶囊避开初始重叠，只采纳原位置的外胶囊已经接触的面。
                if (hit.collider != surface || hit.distance <= 0f || (axis - hit.point).sqrMagnitude > radius * radius)
                {
                    continue;
                }

                Vector3 normal = ObstacleNormal(surface, hit.point, hit.normal, direction);
                if (IsBlockingFace(surface, bottom, hit.point, hit.normal, support, canReachStep, ref normal)
                    && AddBlockingNormal(surface, hit.point, normal, ref normalCount))
                {
                    if (Vector3.Dot(requested, normal) < 0f)
                    {
                        nearest = 0f;
                    }

                    return;
                }
            }
        }

        private void CollectSweptObstacles(Vector3 bottom, Vector3 top, Vector3 direction, float length, Contact support,
            bool canReachStep, ref int normalCount, ref float nearest)
        {
            int count = Physics.CapsuleCastNonAlloc(bottom, top, ObstacleRadius, direction, _sweepHits,
                length + _config.ContactEpsilon, SolidQueryMask, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _sweepHits[index];
                if (hit.distance <= 0f || IsOwn(hit.collider)
                    || (!HasSeparatedFaces(hit.collider) && HasBlockingSurface(hit.collider, normalCount)))
                {
                    continue;
                }

                Vector3 normal = ObstacleNormal(hit.collider, hit.point, hit.normal, direction);
                if (!IsBlockingFace(hit.collider, bottom, hit.point, hit.normal, support, canReachStep, ref normal))
                {
                    continue;
                }

                Vector3 impact = bottom + direction * hit.distance;
                Vector3 point = hit.point;
                bool isBoxCorner = TryBoxCorner(hit.collider, impact, out Vector3 corner, out Vector3 boxFace);
                if (isBoxCorner)
                {
                    point.x = corner.x;
                    point.z = corner.z;
                    normal = boxFace;
                }

                if (AddBlockingNormal(hit.collider, point, normal, ref normalCount)
                    && ApproachesObstacle(direction, normal, impact - point, isBoxCorner))
                {
                    nearest = Mathf.Min(nearest, Mathf.Max(0f, hit.distance - _config.ContactEpsilon));
                }
            }
        }

        private static bool ApproachesObstacle(Vector3 direction, Vector3 normal, Vector3 radial, bool corner)
        {
            return Vector3.Dot(direction, normal) < 0f || (corner && Vector3.Dot(direction, radial) < 0f);
        }

        private static bool TryBoxCorner(Collider surface, Vector3 bottom, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = default;
            if (!(surface is BoxCollider box) || box.transform.up.y < 0.9999f)
            {
                return false;
            }

            Vector3 local = box.transform.InverseTransformPoint(bottom) - box.center;
            Vector3 half = box.size * 0.5f;
            float beyondX = Mathf.Abs(local.x) - half.x;
            float beyondZ = Mathf.Abs(local.z) - half.z;
            if (beyondX <= 0f || beyondZ <= 0f)
            {
                return false;
            }

            Vector3 scale = box.transform.lossyScale;
            // 两面都在胶囊侧边时选朝向胶囊的一面，避免擦角时在相邻立面之间切换。
            normal = beyondX * Mathf.Abs(scale.x) >= beyondZ * Mathf.Abs(scale.z)
                ? box.transform.right * Mathf.Sign(local.x)
                : box.transform.forward * Mathf.Sign(local.z);
            point = box.ClosestPoint(bottom);
            return true;
        }

        private bool IsBlockingFace(Collider other, Vector3 bottom, Vector3 point, Vector3 radial,
            Contact support, bool canReachStep, ref Vector3 normal)
        {
            Vector3 inward = -HorizontalNormal(radial);
            if (canReachStep && inward.sqrMagnitude > 0f)
            {
                float level = support.HeightAt(point);
                float epsilon = _config.ContactEpsilon;
                if (point.y < level - epsilon || (point.y <= level + epsilon && HasCrestFaces(point, radial)))
                {
                    return false;
                }

                // 在可跨步顶高之上截取立面；从胶囊轴向棱角内侧发射，避免斜擦时只取到顶角法线。
                Vector3 origin = new Vector3(bottom.x, level + _stepOffset + _config.ContactEpsilon, bottom.z);
                Vector3 across = point + inward * _config.ContactEpsilon - origin;
                across.y = 0f;
                if (across.sqrMagnitude > 0f && other.Raycast(new Ray(origin, across), out RaycastHit face,
                    across.magnitude + _config.SkinWidth) && face.normal.y < _config.MovementSlopeCos)
                {
                    normal = face.normal;
                    return true;
                }

                if (CanStep(other, point, inward, support))
                {
                    return false;
                }
            }

            return normal.y < _config.MovementSlopeCos;
        }

        private static Vector3 HorizontalNormal(Vector3 normal)
        {
            normal.y = 0f;
            return normal.normalized;
        }

        private static bool HasSeparatedFaces(Collider surface)
        {
            return surface is TerrainCollider || (surface is MeshCollider mesh && !mesh.convex);
        }

        private bool HasBlockingSurface(Collider surface, int count)
        {
            for (int index = 0; index < count; index++)
            {
                if (_blockingContacts[index].Surface == surface)
                {
                    return true;
                }
            }

            return false;
        }

        private bool AddBlockingNormal(Collider surface, Vector3 point, Vector3 normal, ref int count)
        {
            normal.y = 0f;
            if (normal.sqrMagnitude == 0f)
            {
                return false;
            }

            normal.Normalize();
            for (int index = 0; index < count; index++)
            {
                BlockingContact existing = _blockingContacts[index];
                if (existing.Surface == surface && Vector3.Dot(existing.Normal, normal) >= 0.9999f)
                {
                    return false;
                }
            }

            _blockingContacts[count++] = new BlockingContact(surface, point, normal);
            return true;
        }

        private Vector3 ClipAgainstAll(Vector3 requested, int count)
        {
            if (AllowsDirection(requested, count))
            {
                return requested;
            }

            // XZ 可行域是半平面的交集；最近解在某条公共可行边界上，或为零。
            Vector3 best = Vector3.zero;
            float bestLength = 0f;
            for (int index = 0; index < count; index++)
            {
                Vector3 normal = _blockingContacts[index].Normal;
                Vector3 tangent = new Vector3(-normal.z, 0f, normal.x);
                float length = Vector3.Dot(requested, tangent);
                if (length < 0f)
                {
                    tangent = -tangent;
                    length = -length;
                }

                if (length > bestLength && AllowsDirection(tangent, count))
                {
                    bestLength = length;
                    best = tangent * length;
                }
            }

            return best;
        }

        private Vector3 KeepCornerClearance(Vector3 bottom, Vector3 top, Vector3 tangent, int count)
        {
            Vector3 adjusted = tangent;
            for (int index = 0; index < count; index++)
            {
                Vector3 point = _blockingContacts[index].Point;
                Vector3 normal = _blockingContacts[index].Normal;
                float height = point.y - Mathf.Clamp(point.y, bottom.y, top.y);
                Vector3 offset = new Vector3(bottom.x - point.x, 0f, bottom.z - point.z);
                float alongNormal = Vector3.Dot(offset, normal);
                if (alongNormal <= 0f || Mathf.Abs(height) >= _effectiveContactRadius)
                {
                    continue;
                }

                Vector3 origin = new Vector3(bottom.x, point.y - _config.ContactEpsilon, bottom.z);
                Ray ray = new Ray(origin, -normal);
                if (_blockingContacts[index].Surface.Raycast(ray, out RaycastHit face, _effectiveContactRadius)
                    && face.normal.y < _config.MovementSlopeCos)
                {
                    continue;
                }

                // 凸角处沿复核立面滑行时，保留胶囊到锐棱的径向净空。
                float clearance = -Vector3.Dot(offset, adjusted) / alongNormal;
                if (clearance > 0f)
                {
                    adjusted += normal * Mathf.Min(clearance, tangent.magnitude);
                }
            }

            return ClipAgainstAll(adjusted, count);
        }

        private bool AllowsDirection(Vector3 direction, int count)
        {
            for (int index = 0; index < count; index++)
            {
                if (Vector3.Dot(direction, _blockingContacts[index].Normal) < -1e-6f)
                {
                    return false;
                }
            }

            return true;
        }

        private bool CanStep(Collider obstacle, Vector3 point, Vector3 direction, Contact support)
        {
            // 在立面处量支撑面与顶面的高差；坡顶处胶囊中心仍在坡下方。
            float level = support.HeightAt(point);
            float epsilon = _config.ContactEpsilon;
            Vector3 origin = point + direction * _config.SkinWidth;
            origin.y = level + _stepOffset + epsilon;
            if (!obstacle.Raycast(new Ray(origin, Vector3.down), out RaycastHit top, _stepOffset + 2f * epsilon)
                || top.normal.y < _config.MovementSlopeCos)
            {
                return false;
            }

            float rise = top.point.y - level;
            if (rise < -epsilon || rise > _stepOffset)
            {
                return false;
            }

            Vector3 lower = top.point + Vector3.up * (_capsule.radius + epsilon);
            Vector3 upper = lower + Vector3.up * (_capsule.height - 2f * _capsule.radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, _capsule.radius - _config.SkinWidth,
                _overlaps, SolidQueryMask, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                if (!IsOwn(_overlaps[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private Vector3 ObstacleNormal(Collider obstacle, Vector3 point, Vector3 normal, Vector3 direction)
        {
            float skin = _config.SkinWidth;
            Vector3 seed = point - Vector3.up * _config.ContactEpsilon;
            Ray ray = new Ray(seed - direction * skin, direction);
            if (direction.sqrMagnitude > 0f && obstacle.Raycast(ray, out RaycastHit face, 2f * skin))
            {
                return face.normal;
            }

            Vector3 inward = -HorizontalNormal(normal);
            ray = new Ray(seed - inward * skin, inward);
            return inward.sqrMagnitude > 0f && obstacle.Raycast(ray, out face, 2f * skin) ? face.normal : normal;
        }

        private GroundProbe AdvanceVertical(GroundProbe ground, Vector3 requested, float dt, float reach)
        {
            float gravity = _config.Gravity * Owner.Movement.GravityMultiplier;
            Contact steep = ground.Steep;
            if (ground.SteepContact && steep.Normal.y > 0f
                && !IsSupported(ground.Support) && VerticalSpeed <= 0f)
            {
                Vector3 direction = Vector3.ProjectOnPlane(Vector3.down, steep.Normal).normalized;
                Vector3 incoming = _slideDirection.sqrMagnitude > 0f ? _slideSpeed * _slideDirection : ActualVelocity;
                _slideSpeed = Vector3.Dot(incoming, direction);
                float travel = IntegrateSlide(ref _slideSpeed, gravity, steep.Normal.y, _config.MaxFallingSpeed, dt);
                _slideDirection = direction;
                VerticalSpeed = _slideSpeed * direction.y;
                _edgeVelocity = Vector3.zero;
                _capsule.stepOffset = 0f;
                MoveWorld(direction * travel);
                return ProbeAndRecover(reach);
            }

            ClearSlide();
            float speed = VerticalSpeed;
            float distance = IntegrateFall(ref speed, gravity, _config.MaxFallingSpeed, dt);
            VerticalSpeed = speed;
            float startY = BottomCenter.y;
            MoveWorld(Vector3.up * distance);
            if ((_knockupAirborne || JumpEpisodeExecutionId != 0) && distance > 0f && (_lastMoveFlags & CollisionFlags.Above) != 0)
            {
                VerticalSpeed = 0f;
            }

            Vector3 bottom = BottomCenter;
            float descent = startY - bottom.y;
            float remaining = -descent - distance;
            // 沿圆棱滑动时，垂直步可能交替受阻和完成；接触还在就延续切向速度。
            bool probingEdge = remaining > -distance * 0.5f || _edgeVelocity.sqrMagnitude > 0f;
            GroundProbe afterFall = Probe(bottom, reach);
            bool supportContact = afterFall.Support.Exists && afterFall.Support.Gap <= _config.ContactEpsilon;
            if (!supportContact && distance < 0f && remaining > 1e-5f && TryRecoverSteepLanding(afterFall, descent))
            {
                _edgeVelocity = Vector3.zero;
                return ProbeAndRecover(reach);
            }

            if (distance < 0f && probingEdge && !supportContact && !afterFall.SteepContact && ReleaseHangingEdge(requested, gravity, dt))
            {
                // 外胶囊承受被截断的下落分量，脱棱时只继承实际下降的速度。
                VerticalSpeed = Mathf.Clamp((BottomCenter.y - startY) / dt, speed, 0f);
                return ProbeAndRecover(reach);
            }

            _edgeVelocity = Vector3.zero;
            return RecoverGround(afterFall, reach);
        }

        private bool TryRecoverSteepLanding(GroundProbe probe, float descent)
        {
            if (!probe.SteepContact || probe.Steep.Gap >= -_config.ContactEpsilon)
            {
                return false;
            }

            // 竖直恢复只回收本次下落的行程。未抬升的陡面仍可承接滑落。
            float rise = -probe.Steep.VerticalGap;
            if (rise > descent)
            {
                return false;
            }

            MoveWorld(Vector3.up * rise);
            return true;
        }

        private bool ReleaseHangingEdge(Vector3 requested, float gravity, float dt)
        {
            Vector3 projection = EdgeSlideAcceleration(BottomCenter, requested, out bool touching);
            if (!touching)
            {
                return false;
            }

            Vector3 direction = projection.normalized;
            float speed = Vector3.Dot(_edgeVelocity, direction);
            float travel = IntegrateTravel(ref speed, projection.magnitude * gravity, _config.MaxFallingSpeed, dt);
            _edgeVelocity = direction * speed;
            if (travel > 0f)
            {
                _capsule.stepOffset = 0f;
                MoveWorld(direction * travel);
            }

            return true;
        }

        private Vector3 EdgeSlideAcceleration(Vector3 bottom, Vector3 requested, out bool touching)
        {
            float radius = ObstacleRadius;
            float lift = radius + _config.GroundDetectionSkinWidth;
            int count = Physics.SphereCastNonAlloc(bottom + Vector3.up * lift, radius, Vector3.down, _sweepHits,
                lift + _config.SkinWidth, SolidQueryMask, QueryTriggerInteraction.Ignore);
            Vector3 acceleration = Vector3.zero;
            float total = 0f;
            int contacts = 0;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _sweepHits[index];
                Vector3 offset = bottom - hit.point;
                Vector3 outward = new Vector3(offset.x, 0f, offset.z);
                if (hit.distance <= 0f || IsOwn(hit.collider) || offset.y <= 0f || offset.sqrMagnitude > radius * radius
                    || outward.sqrMagnitude <= 1e-10f)
                {
                    continue;
                }

                if (AddBlockingNormal(hit.collider, hit.point, outward, ref contacts))
                {
                    // 已确认无实支撑。用锐棱接触点计算重力沿接触切面的水平分量。
                    Vector3 projected = outward * (offset.y / offset.sqrMagnitude);
                    acceleration += projected;
                    total += projected.magnitude;
                }
            }

            touching = contacts > 0;
            if (!touching)
            {
                return Vector3.zero;
            }

            Vector3 slide = ClipAgainstAll(acceleration / contacts, contacts);
            if (slide.sqrMagnitude < 1e-6f && contacts > 1)
            {
                slide = EdgeGuide(requested, contacts) * (total / contacts);
            }

            return slide;
        }

        private Vector3 EdgeGuide(Vector3 requested, int contacts)
        {
            Vector3 guide = ClipAgainstAll(HorizontalNormal(requested), contacts);
            if (guide.sqrMagnitude < 1e-6f)
            {
                guide = ClipAgainstAll(_edgeVelocity.normalized, contacts);
            }

            if (guide.sqrMagnitude < 1e-6f)
            {
                guide = ClipAgainstAll(HorizontalNormal(transform.forward), contacts);
            }

            if (guide.sqrMagnitude >= 1e-6f)
            {
                return guide.normalized;
            }

            // 对侧压力抵消且无切向输入时，按世界轴定向挑选仍有净空的切向。
            for (int index = 0; index < contacts; index++)
            {
                Vector3 tangent = Vector3.Cross(Vector3.up, _blockingContacts[index].Normal);
                if (tangent.z < 0f || (tangent.z == 0f && tangent.x < 0f))
                {
                    tangent = -tangent;
                }

                if (AllowsDirection(tangent, contacts))
                {
                    return tangent;
                }

                if (AllowsDirection(-tangent, contacts))
                {
                    return -tangent;
                }
            }

            return Vector3.zero;
        }

        private void UpdateEpisode(bool wasSupported, bool recoveryLimited, float impactSpeed, float dt)
        {
            float y = Foot.y;
            if (JumpEpisodeExecutionId == 0 && wasSupported && !Supported)
            {
                _ledgeY = _lastSupportedFootY;
            }

            if (Supported)
            {
                _lastSupportedFootY = y;
            }

            _offTime = NearGround ? 0d : _offTime + dt;
            if (!_knockupAirborne && JumpEpisodeExecutionId == 0 && !NearGround && !IsSourceFalling && _offTime >= _config.SourceFallDelay
                && (!RayGround(Foot, 10f, out RaycastHit floor) || floor.distance >= _config.StartFallingMinHeight))
            {
                IsSourceFalling = true;
                _sourceStartY = y;
            }

            if (Mode == LocomotionMode.Airborne)
            {
                if (recoveryLimited && !_knockupAirborne && !_publicAirEpisodeOpen && impactSpeed <= 0f)
                {
                    Mode = LocomotionMode.Grounded;
                    IsSourceFalling = false;
                }
                else if (Supported && impactSpeed <= 0f)
                {
                    float drop = IsSourceFalling || JumpEpisodeExecutionId != 0 ? Mathf.Max(0f, _sourceStartY - y) : 0f;
                    LandingSample sample = MakeLanding(drop, Mathf.Max(0f, _ledgeY - y), _config);
                    bool publish = _publicAirEpisodeOpen;
                    _publicAirEpisodeOpen = false;
                    Mode = LocomotionMode.Grounded;
                    IsSourceFalling = false;
                    if (JumpEpisodeExecutionId != 0 || _knockupAirborne)
                    {
                        _knockupAirborne = false;
                        _capsule.stepOffset = _stepOffset;
                    }

                    if (publish && (Owner.IsAlive || Owner.Combat == null))
                    {
                        Landed?.Invoke(sample);
                    }

                    JumpEpisodeExecutionId = 0;
                    _jumpProfile = null;
                }
            }
            else if (NearGround)
            {
                IsSourceFalling = false;
                _sourceStartY = y;
            }
            else if (_offTime >= _config.UngroundedGraceSeconds)
            {
                Mode = LocomotionMode.Airborne;
                _publicAirEpisodeOpen = true;
                if (Owner.IsAlive || Owner.Combat == null)
                {
                    LeftGround?.Invoke();
                }
            }
        }

        internal enum SurfaceKind
        {
            Support,
            Steep,
            Wall
        }

        private readonly struct BlockingContact
        {
            public Collider Surface { get; }

            public Vector3 Point { get; }

            public Vector3 Normal { get; }

            public BlockingContact(Collider surface, Vector3 point, Vector3 normal)
            {
                Surface = surface;
                Point = point;
                Normal = normal;
            }
        }

        private struct Contact
        {
            private float _distance;

            private bool _radial;

            public Collider Surface { get; private set; }

            public Vector3 Normal { get; private set; }

            public Vector3 Point { get; private set; }

            public float Gap { get; private set; }

            public bool Exists => _distance > 0f;

            public float VerticalGap => Gap / Normal.y;

            public bool IsContact(float epsilon)
            {
                return Exists && Mathf.Abs(Gap) <= epsilon;
            }

            public float HeightAt(Vector3 point)
            {
                return _radial ? Point.y : point.y - Vector3.Dot(point - Point, Normal) / Normal.y;
            }

            public void KeepHighestSupport(Collider surface, float distance, Vector3 point, Vector3 normal, float gap,
                bool preferNested = false)
            {
                // 内球在不同坡角上的命中顺序可能与外球相反；比较外球到两张面的竖直余隙。
                float verticalGap = gap / normal.y;
                if (!Exists || verticalGap < VerticalGap || (preferNested && verticalGap == VerticalGap
                    && surface.transform != Surface.transform && surface.transform.IsChildOf(Surface.transform)))
                {
                    Set(surface, distance, point, normal, gap, false);
                }
            }

            public void KeepNearest(Collider surface, float distance, Vector3 point, Vector3 normal, float gap, bool radial = false)
            {
                if (!Exists || distance < _distance)
                {
                    Set(surface, distance, point, normal, gap, radial);
                }
            }

            private void Set(Collider surface, float distance, Vector3 point, Vector3 normal, float gap, bool radial)
            {
                _distance = distance;
                _radial = radial;
                Surface = surface;
                Point = point;
                Normal = normal;
                Gap = gap;
            }
        }

        private struct GroundProbe
        {
            internal Contact Support;

            internal Contact Steep;

            internal bool SteepContact;

            internal bool RecoveryLimited;
        }
    }
}
