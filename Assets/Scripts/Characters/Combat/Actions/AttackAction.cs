using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Items;
using RpgPhase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;

namespace Game.Characters.Combat.Actions
{
    public sealed class AttackAction : CharacterAction, IStaminaRecoveryModifyingAction, HitboxComponent.ISweepSource
    {
        private AttackDefinition _entry;

        private bool _delivered;

        private bool _charged;

        private bool _released;

        private float _deliveryAt;

        private float _frameStart;

        private Vector3 _foot;

        private Vector3 _targetFoot;

        private float _radii;

        private Vector3 _aim;

        private Vector3 _lastToTarget;

        private bool _hasTarget;

        internal AttackDefinition Definition { get; private set; }

        internal WeaponDefinition ActiveWeapon { get; private set; }

        internal float FrameLocalStart => _frameStart - _deliveryAt;

        internal bool Charged => _charged;

        internal AttackCommand Command => Request.Attack;

        ulong HitboxComponent.ISweepSource.ExecutionId => ExecutionId;

        AttackDefinition HitboxComponent.ISweepSource.Definition => Definition;

        WeaponDefinition HitboxComponent.ISweepSource.ActiveWeapon => ActiveWeapon;

        float HitboxComponent.ISweepSource.FrameLocalStart => FrameLocalStart;

        private bool UsesLogicRoot => _entry.HasLogicRoot || Definition.HasLogicRoot;

        private AttackRoute TurnRoute => UsesLogicRoot && Command.Route == AttackRoute.Quickstep ? AttackRoute.Run : Command.Route;

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                if (Request.Kind == ActionRequestKind.OffhandAttack)
                {
                    return new RpgPresentationSnapshot(ExecutionId, RpgPhase.TorchAttack, ItemId.Torch,
                        Elapsed, Duration, 0f);
                }

                if (!UsesLogicRoot)
                {
                    return default;
                }

                float local = _delivered ? Elapsed - _deliveryAt : Elapsed;
                RpgPhase phase = !_delivered ? RpgPhase.MeleeWindup : local < Definition.ActiveStart ? RpgPhase.MeleeStartup
                    : local < Definition.RecoveryStart ? RpgPhase.MeleeActive : RpgPhase.MeleeRecovery;
                return new RpgPresentationSnapshot(ExecutionId, phase, ItemId.Greatsword, local,
                    _delivered ? Definition.Duration : _entry.WindupEnd, 0f);
            }
        }

        internal override CombatPresentationSnapshot CombatPresentation => new CombatPresentationSnapshot(Definition,
            Owner.Combat.Shield, Command.Route, default, !_delivered ? Phase.Windup : _charged ? Phase.Charge : Phase.Normal,
            default, _delivered ? Elapsed - _deliveryAt : Elapsed, _delivered ? Definition.Duration : _entry.WindupEnd, false);

        protected override bool UseProceduralInterrupts => _delivered;

        protected override float Duration => _delivered ? _deliveryAt + Definition.Duration : _entry.WindupEnd;

        protected override float FirstActiveTime => _delivered ? _deliveryAt + Definition.FirstActiveTime : -1f;

        protected override float LastActiveTime => _delivered ? _deliveryAt + Definition.LastActiveTime : -1f;

        protected override float RecoveryTimeOffset => Definition.RecoveryTimeOffset;

        protected override bool IsComboEnd => Definition.IsComboEnd;

        internal AttackAction(Character owner) : base(owner)
        {
        }

        public override float GetStartupCost(in ActionRequest request) => ResolveWeapon(in request)?.BaseAttackStaminaCost ?? 0f;

        public override float GetRecoveryFreeze(in ActionRequest request)
        {
            float freeze = ResolveWeapon(in request)?.StartupFreeze ?? -1f;
            return freeze >= 0f ? freeze : Owner.Combat?.Config.AttackRecoveryFreeze ?? -1f;
        }

        public float GetStaminaRecoveryMultiplier(float actionTime) => CanInterruptByMovement(actionTime) ? 1f : 0f;

        internal override void ObserveControl()
        {
            if (!_entry.IsWindup)
            {
                return;
            }

            var frame = Owner.Controller.CurrentInput.Combat;
            _released |= !(frame.AttackHeld && frame.AttackPressId == Command.PressId);
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            return (request.Kind != ActionRequestKind.OffhandAttack || Owner.Motor.Supported) && Resolve(in request) != null;
        }

        protected override void OnStart(in ActionRequest request)
        {
            ActiveWeapon = ResolveWeapon(in request);
            _entry = Resolve(in request);
            if (request.Kind == ActionRequestKind.OffhandAttack)
            {
                Owner.Combat.EndTorchHold();
            }

            Definition = _entry;
            _delivered = !_entry.IsWindup;
            _charged = _delivered && _entry.IsChargedDelivery;
            _deliveryAt = 0f;
            _released = false;
            _lastToTarget = Vector3.zero;
            Owner.Combat.BeginAttack(ExecutionId);
            ObserveControl();
        }

        protected override void PrepareStep(float simDt)
        {
            _frameStart = Elapsed;
            _foot = Owner.Simulation != null ? Owner.Simulation.StartFoot(Owner) : Owner.Motor.FootPosition;
            Character target = Command.Target;
            if (target == null && Owner.Targeting?.CurrentTarget is TargetableMarker marker)
            {
                target = marker.Owner;
            }

            _hasTarget = target != null && target.Combat != null && target.IsAlive && Owner.Combat.IsHostile(target) && target.Simulation == Owner.Simulation;
            _aim = Direction;
            if (_hasTarget)
            {
                _radii = Owner.Combat.Radius + target.Combat.Radius;
                _targetFoot = target.Simulation != null ? target.Simulation.StartFoot(target) : target.Motor.FootPosition;
                Vector3 offset = Planar(_targetFoot - _foot);
                if (offset.sqrMagnitude > 0f)
                {
                    _lastToTarget = _aim = offset.normalized;
                }
            }

            if (_delivered)
            {
                return;
            }

            ObserveControl();
            float next = _released ? Mathf.Max(Elapsed, _entry.Window11Start) : _entry.WindupEnd;
            if (Elapsed + simDt >= next)
            {
                _deliveryAt = next;
                _charged = next >= _entry.Window12Start;
                Definition = _charged ? _entry.Charge : _entry.Normal;
                _delivered = true;
            }
        }

        protected override void Tick(float simDt)
        {
            float localEnd = StepEndTime - _deliveryAt;
            Owner.Movement.BlockMoveThisFrame();
            Owner.Rotation.RequestAttackFacingThisFrame(_aim, AngularBudget(StepEndTime));
            if (UsesLogicRoot)
            {
                ApplyLogicMotion(localEnd, simDt);
                if (_delivered)
                {
                    Owner.Combat.Hitbox.TickSweep(Definition, ExecutionId, Mathf.Max(0f, FrameLocalStart), localEnd);
                }

                return;
            }

            if (!_delivered)
            {
                Owner.Movement.SetOverrideVelocityThisFrame(Vector3.zero, Vector3.zero);
                return;
            }

            Vector3 displacement = DisplacementAt(localEnd);
            Vector3 endVelocity = ForwardAt(localEnd) * SlopeAt(localEnd);
            if (_hasTarget)
            {
                endVelocity = LimitAtBoundary(_foot + displacement, endVelocity);
            }

            Vector3 average = StepRate == 1f && simDt <= 1e-5f ? AnalyticAverage(localEnd, simDt)
                : displacement / RealStepSeconds;
            Owner.Movement.SetOverrideVelocityThisFrame(average, StepEndTime >= Duration ? Vector3.zero : endVelocity * StepRate);
            Owner.Combat.Hitbox.TickSweep(Definition, ExecutionId, Mathf.Max(0f, FrameLocalStart), localEnd);
        }

        internal Pose RootAt(float localTime)
        {
            float yaw = Owner.Rotation.PreviewAttackYaw(_aim, AngularBudget(localTime + _deliveryAt));
            return new Pose(_foot + DisplacementAt(localTime), Quaternion.Euler(0f, yaw, 0f));
        }

        internal float NextMotionKey(float time, float end)
        {
            float a = Definition.FirstActiveTime;
            float b = Definition.LastActiveTime;
            float next = Earlier(time, end, a);
            next = Earlier(time, next, b);
            next = Earlier(time, next, b + 0.18f * (Definition.Duration - b));
            CombatConfig cfg = Owner.Combat.Config;
            float turnEnd = a - cfg.TurnEndLead;
            next = Earlier(time, next, Mathf.Max(0f, turnEnd - cfg.TurnWindowLength));
            return Definition.NextLogicRootKey(time, Earlier(time, next, turnEnd));
        }

        internal float TurnRadians(float from, float to)
        {
            float a = Owner.Rotation.PreviewAttackYaw(_aim, AngularBudget(from + _deliveryAt));
            float b = Owner.Rotation.PreviewAttackYaw(_aim, AngularBudget(to + _deliveryAt));
            return Mathf.Abs(Mathf.DeltaAngle(a, b)) * Mathf.Deg2Rad;
        }

        Pose HitboxComponent.ISweepSource.RootAt(float time) => RootAt(time);

        float HitboxComponent.ISweepSource.NextMotionKey(float time, float end) => NextMotionKey(time, end);

        float HitboxComponent.ISweepSource.TurnRadians(float from, float to) => TurnRadians(from, to);

        private WeaponDefinition ResolveWeapon(in ActionRequest request)
        {
            return request.Kind == ActionRequestKind.OffhandAttack ? Owner.Combat?.OffhandWeapon : Owner.Combat?.Weapon;
        }

        private AttackDefinition Resolve(in ActionRequest request)
        {
            AttackCommand command = request.Attack;
            WeaponDefinition weapon = ResolveWeapon(in request);
            if (weapon == null)
            {
                return null;
            }

            return command.TrainingOverride != null ? command.TrainingOverride : weapon.GetAttack(command.Route, command.ComboIndex);
        }

        private float AngularBudget(float absoluteTime)
        {
            CombatConfig config = Owner.Combat.Config;
            float budget = 0f;
            if (_entry.IsWindup && (!_delivered || _frameStart < _deliveryAt))
            {
                float end = _delivered ? Mathf.Min(absoluteTime, _deliveryAt) : absoluteTime;
                budget = config.GetAttackAngleBudget(_entry.Normal.FirstActiveTime, _frameStart, end, TurnRoute, true);
            }

            if (_delivered && absoluteTime > _deliveryAt)
            {
                budget += config.GetAttackAngleBudget(Definition.FirstActiveTime, Mathf.Max(0f, FrameLocalStart),
                    absoluteTime - _deliveryAt, TurnRoute, false);
            }

            return budget;
        }

        private Vector3 ForwardAt(float localTime)
        {
            float yaw = Owner.Rotation.PreviewAttackYaw(_aim, AngularBudget(_deliveryAt + localTime));
            return Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        }

        private Vector3 DisplacementAt(float time)
        {
            if (UsesLogicRoot)
            {
                return ClipToWorld(IntegrateLogic(time));
            }

            Vector3 result = Vector3.zero;
            float from = Mathf.Max(0f, FrameLocalStart);
            while (from < time)
            {
                float end = NextMotionKey(from, time);
                float distance = Definition.EvaluateLunge(end) - Definition.EvaluateLunge(from);
                Vector3 delta = IntegratedHeading(from, end) * distance;
                result += _hasTarget ? LimitTravel(_foot + result, delta) : delta;
                from = end;
            }

            return ClipToWorld(result);
        }

        private void ApplyLogicMotion(float localEnd, float dt)
        {
            Vector3 displacement = DisplacementAt(localEnd);
            Vector3 localVelocity = Definition.LogicRootVelocity(localEnd);
            Vector3 velocity = OrientLogic(localVelocity, ForwardAt(localEnd));
            if (_hasTarget)
            {
                velocity = LimitAtBoundary(_foot + displacement, velocity);
            }

            Vector3 average = Vector3.zero;
            if (dt > 0f)
            {
                // 用实际时间和解析分段位移处理小步，不从静止端点反推运动方向。
                average = StepRate != 1f || StepEndTime > _frameStart ? displacement / RealStepSeconds
                    : ClipToWorld(velocity * dt) / dt;
            }

            Owner.Movement.SetOverrideVelocityThisFrame(average, StepEndTime >= Duration ? Vector3.zero : velocity * StepRate);
        }

        private Vector3 IntegrateLogic(float localEnd)
        {
            Vector3 result = Vector3.zero;
            if (_entry.IsWindup)
            {
                float end = _delivered ? _deliveryAt : localEnd;
                result = AddLogicSlice(_entry, _frameStart, end, -_deliveryAt, result);
            }

            if (_delivered)
            {
                result = AddLogicSlice(Definition, Mathf.Max(0f, FrameLocalStart), localEnd, 0f, result);
            }

            return result;
        }

        private Vector3 AddLogicSlice(AttackDefinition attack, float start, float end, float localOffset, Vector3 result)
        {
            while (start < end)
            {
                float boundary = attack.NextLogicRootKey(start, end);
                if (localOffset == 0f && _delivered)
                {
                    boundary = NextMotionKey(start, boundary);
                }

                Vector3 local = attack.LogicRootVelocity(start) * (float)((double)boundary - start);
                Vector3 heading = IntegratedHeading(start + localOffset, boundary + localOffset);
                Vector3 delta = OrientLogic(local, heading);
                result += _hasTarget ? LimitTravel(_foot + result, delta) : delta;
                start = boundary;
            }

            return result;
        }

        private static Vector3 OrientLogic(Vector3 local, Vector3 forward)
        {
            return forward * local.z + Vector3.Cross(Vector3.up, forward) * local.x;
        }

        private Vector3 AnalyticAverage(float end, float dt)
        {
            Vector3 average = Vector3.zero;
            float from = Mathf.Max(0f, FrameLocalStart);
            while (from < end)
            {
                float next = NextMotionKey(from, end);
                Vector3 velocity = IntegratedHeading(from, next) * SlopeAt(from);
                if (_hasTarget)
                {
                    velocity = LimitAtBoundary(_foot + DisplacementAt(from), velocity);
                }

                // 只按正步内各解析段所占的比例加权，跨交付的 Windup 部分速度为零。
                average += velocity * Mathf.Clamp01((float)(((double)next - from) / dt));
                from = next;
            }

            return average;
        }

        private Vector3 IntegratedHeading(float start, float end)
        {
            Vector3 first = ForwardAt(start);
            Vector3 last = ForwardAt(end);
            float angle = Vector3.SignedAngle(first, last, Vector3.up) * Mathf.Deg2Rad;
            if (Mathf.Abs(angle) < 1e-5f)
            {
                return (first + last) * 0.5f;
            }

            float allowed = (AngularBudget(end + _deliveryAt) - AngularBudget(start + _deliveryAt)) * Mathf.Deg2Rad;
            float rotating = allowed > 0f ? Mathf.Clamp01(Mathf.Abs(angle) / allowed) : 0f;
            Vector3 right = Vector3.Cross(Vector3.up, first);
            Vector3 mean = (first * Mathf.Sin(angle) + right * (1f - Mathf.Cos(angle))) / angle;
            return mean * rotating + last * (1f - rotating);
        }

        private Vector3 LimitTravel(Vector3 position, Vector3 delta)
        {
            return LimitRootTravel(position, delta, _targetFoot, Definition.OptimalDistance + _radii, _lastToTarget, Direction);
        }

        internal static Vector3 LimitRootTravel(Vector3 position, Vector3 delta, Vector3 targetFoot, float radius,
            Vector3 lastToTarget, Vector3 facing)
        {
            Vector3 offset = Planar(targetFoot - position);
            if (offset.sqrMagnitude <= radius * radius)
            {
                return LimitRootAtBoundary(position, delta, targetFoot, radius, lastToTarget, facing);
            }

            float length = delta.magnitude;
            if (length == 0f)
            {
                return delta;
            }

            Vector3 dir = delta / length;
            float along = Vector3.Dot(offset, dir);
            float disc = along * along - (offset.sqrMagnitude - radius * radius);
            if (disc < 0f || along <= 0f)
            {
                return delta;
            }

            float entry = along - Mathf.Sqrt(disc);
            if (entry >= length)
            {
                return delta;
            }

            Vector3 first = dir * Mathf.Max(0f, entry);
            Vector3 normal = Planar(targetFoot - (position + first)).normalized;
            return first + (delta - first) * (1f - Mathf.Clamp01(Vector3.Dot(dir, normal)));
        }

        private Vector3 LimitAtBoundary(Vector3 position, Vector3 velocity)
        {
            return LimitRootAtBoundary(position, velocity, _targetFoot, Definition.OptimalDistance + _radii, _lastToTarget, Direction);
        }

        internal static Vector3 LimitRootAtBoundary(Vector3 position, Vector3 velocity, Vector3 targetFoot, float radius,
            Vector3 lastToTarget, Vector3 facing)
        {
            Vector3 offset = Planar(targetFoot - position);
            if (offset.sqrMagnitude > radius * radius)
            {
                return velocity;
            }

            Vector3 normal = offset.sqrMagnitude > 0f ? offset.normalized : lastToTarget;
            if (normal.sqrMagnitude == 0f)
            {
                normal = facing;
            }

            return velocity * (1f - Mathf.Clamp01(Vector3.Dot(velocity.normalized, normal)));
        }

        private Vector3 ClipToWorld(Vector3 delta) => ClipRootToWorld(Owner, _foot, delta);

        internal static Vector3 ClipRootToWorld(Character owner, Vector3 foot, Vector3 delta)
        {
            float length = delta.magnitude;
            if (length == 0f)
            {
                return delta;
            }

            MovementConfig movement = owner.Movement.Config;
            float radius = movement.Radius;
            Vector3 bottom = foot + Vector3.up * (radius + movement.SkinWidth);
            Vector3 top = bottom + Vector3.up * Mathf.Max(0f, movement.Height - 2f * radius);
            Vector3 direction = delta / length;
            if (Physics.CapsuleCast(bottom, top, radius, direction, out RaycastHit hit, length,
                owner.Combat.Config.StaticMask, QueryTriggerInteraction.Ignore))
            {
                return direction * Mathf.Max(0f, hit.distance - movement.SkinWidth);
            }

            return delta;
        }

        private float SlopeAt(float time)
        {
            float a = Definition.FirstActiveTime;
            float b = Definition.LastActiveTime;
            float settle = b + 0.18f * (Definition.Duration - b);
            if (time < a)
            {
                return Definition.LungePeak * 0.45f / a;
            }

            if (time < b)
            {
                return Definition.LungePeak * 0.55f / (b - a);
            }

            return time < settle ? (Definition.LungeEnd - Definition.LungePeak) / (settle - b) : 0f;
        }

        private static Vector3 Planar(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static float Earlier(float t, float end, float key) => key > t && key < end ? key : end;
    }
}
