using UnityEngine;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Presentation;
using Game.Items;
using Game.World;
using BowMode = Game.Characters.Core.Stage4ActionCommand.BowMode;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;

namespace Game.Characters.Combat.Actions
{
    internal sealed class BowAimAction : CharacterAction
    {
        private const float MuzzleHeight = 1.35f;

        private const float MuzzleOffset = 0.35f;

        private const float ArrowRadius = 0.05f;

        private const float ArrowLifetime = 3f;

        private const float FollowDelay = 0.10f;

        private const float AimEnterDuration = 0.166667f;

        private ProjectileSystem _pool;

        private ProjectileLease _stagedArrow;

        private InventoryReservation _stagedAmmo;

        private ProjectileLease _arrow;

        private InventoryReservation _ammo;

        private ItemDefinition.BowProfile _profile;

        private BowMode _mode;

        private float _releaseAt;

        private float _targetYaw;

        private float _yaw;

        private float _pitch;

        private Vector3 _lastAim;

        private bool _releaseRequested;

        private bool _charged;

        private bool _shotResolved;

        private bool _launched;

        internal float Charge
        {
            get
            {
                if (_mode != BowMode.Aim)
                {
                    return 0f;
                }

                float held = Mathf.Min(Elapsed, _releaseAt);
                return _charged || held >= _profile.Windup ? 1f : Mathf.Clamp01(_profile.ChargeSpeed
                    * Mathf.Max(0f, held - (_profile.Windup - 1f / _profile.ChargeSpeed)));
            }
        }

        private bool FollowWindow => _mode == BowMode.Quickshot && _launched && Elapsed >= _profile.QuickRelease + FollowDelay;

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                if (_mode != BowMode.Aim || !float.IsPositiveInfinity(_releaseAt))
                {
                    return new RpgPresentationSnapshot(ExecutionId, Phase.BowRelease, ItemId.ShortBow,
                        Elapsed - _releaseAt, Duration - _releaseAt, _charged ? 1f : 0f, _mode);
                }

                Phase phase = Elapsed < AimEnterDuration ? Phase.BowAim
                    : Elapsed >= _profile.Windup ? Phase.BowFullHold : Phase.BowWindup;
                float time = phase == Phase.BowFullHold ? Elapsed - _profile.Windup : Elapsed;
                return new RpgPresentationSnapshot(ExecutionId, phase, ItemId.ShortBow, time, _profile.Windup, Charge, _mode);
            }
        }

        protected override float Duration => _mode switch
        {
            BowMode.Quickshot => _profile.QuickDuration,
            BowMode.FollowUp => _profile.FollowDuration,
            _ => _releaseAt + (_charged ? _profile.ChargedResolve : _profile.Resolve)
        };

        internal BowAimAction(Character owner) : base(owner)
        {
        }

        public override bool AllowsActionQueueing(float actionTime) => actionTime >= Duration - 0.10f;

        public override bool CanInterruptByAction(ActionTypeFlags type, float actionTime)
        {
            return (type & (ActionTypeFlags.Dodge | ActionTypeFlags.QuickDodge)) != 0
                || (type == ActionTypeFlags.Ranged && FollowWindow)
                || AllowsActionQueueing(actionTime);
        }

        internal bool CanQueueFollowUp(uint pressId)
        {
            return FollowWindow && pressId != Request.Stage4.PressId;
        }

        internal override bool TryReserveStartup(in ActionRequest request, ulong executionId)
        {
            ProjectileSystem pool = Owner.Simulation?.World?.Projectiles;
            if (pool == null || !pool.TryReserve(ProjectileKind.Arrow, Owner, Owner.LifeGeneration, executionId, out _stagedArrow))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.PoolFull, ItemId.ShortBow);
                return false;
            }

            _stagedAmmo = default;
            if (!Owner.Inventory.InfiniteArrows && !Owner.Inventory.TryReserve(ItemId.StandardArrow, executionId, out _stagedAmmo))
            {
                pool.Release(in _stagedArrow);
                _stagedArrow = default;
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.NoAmmo, ItemId.StandardArrow);
                return false;
            }

            return true;
        }

        internal override void CommitStartup(ulong executionId)
        {
            _pool = Owner.Simulation.World.Projectiles;
            _arrow = _stagedArrow;
            _ammo = _stagedAmmo;
            _stagedArrow = default;
            _stagedAmmo = default;
        }

        internal override void ReleaseStartup(ulong executionId)
        {
            if (_stagedArrow.ExecutionId == executionId)
            {
                Owner.Simulation?.World?.Projectiles.Release(in _stagedArrow);
                Owner.Inventory.Release(in _stagedAmmo);
                _stagedArrow = default;
                _stagedAmmo = default;
            }
        }

        internal override void ObserveControl()
        {
            if (_mode == BowMode.Aim && float.IsPositiveInfinity(_releaseAt))
            {
                Stage4InputFrame input = Owner.Controller.CurrentInput.Stage4;
                _releaseRequested |= (input.Held & Stage4InputFrame.Buttons.Aim) == 0
                    || input.AimPressId != Request.Stage4.PressId || (input.Released & Stage4InputFrame.Buttons.Aim) != 0;
            }
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            return request.Stage4.Mode != BowMode.None && Owner.Motor.Supported
                && Owner.Equipment?.Current.Right?.Id == ItemId.ShortBow;
        }

        protected override void OnStart(in ActionRequest request)
        {
            _profile = Owner.Equipment.Current.Right.Bow;
            _mode = request.Stage4.Mode;
            _releaseAt = _mode == BowMode.Aim ? float.PositiveInfinity : 0f;
            _yaw = _targetYaw = Owner.Rotation.YawDegrees;
            _pitch = 0f;
            _lastAim = Direction;
            _releaseRequested = _charged = _shotResolved = _launched = false;
            ObserveControl();
        }

        protected override void PrepareStep(float simDt)
        {
            if (float.IsPositiveInfinity(_releaseAt) || (_mode != BowMode.Aim && !_shotResolved))
            {
                UpdateAim(simDt);
            }

            if (_releaseRequested && float.IsPositiveInfinity(_releaseAt))
            {
                _charged = Elapsed >= _profile.Windup;
                _releaseAt = Elapsed;
            }
        }

        protected override void Tick(float simDt)
        {
            float cap = float.IsPositiveInfinity(_releaseAt) ? 2f : _charged ? 0f : 1.5f;
            Owner.Movement.LimitSpeedThisFrame(cap);
            Vector3 forward = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Owner.Rotation.RequestAttackFacingThisFrame(forward, _profile.MaxYawSpeed * simDt);
            if (!_shotResolved && StepEndTime >= ShotAnchor())
            {
                _shotResolved = true;
                LaunchArrow(Mathf.Max(0f, ShotAnchor() - Elapsed) / StepRate, forward);
            }
        }

        protected override void OnEnd() => ReturnReservations();

        protected override void OnCancel(ActionCancelReason reason) => ReturnReservations();

        private float ShotAnchor()
        {
            return _mode switch
            {
                BowMode.Quickshot => _profile.QuickRelease,
                BowMode.FollowUp => _profile.FollowRelease,
                _ => _releaseAt + (_charged ? _profile.ChargedRelease : _profile.Release)
            };
        }

        private void UpdateAim(float dt)
        {
            Vector3 facing = Owner.Controller.CurrentInput.Stage4.AimWorldDirection;
            if (facing.sqrMagnitude == 0f && Owner.Controller is PlayerController player)
            {
                facing = player.AimWorldDirection;
            }

            ITargetable hard = Owner.Targeting?.HardTarget;
            if (hard != null && hard.IsAlive && hard.IsTargetable)
            {
                facing = hard.AimPoint.position - Chest();
            }
            else
            {
                facing.y = 0f;
            }

            if (facing.sqrMagnitude > 1e-8f)
            {
                _lastAim = facing;
            }

            Vector3 aim = hard != null && hard.IsAlive && hard.IsTargetable
                ? _lastAim : new Vector3(_lastAim.x, 0f, _lastAim.z);
            float xz = Mathf.Sqrt(aim.x * aim.x + aim.z * aim.z);
            float wanted = xz > 0f ? Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg : _targetYaw;
            _targetYaw += Mathf.DeltaAngle(_targetYaw, wanted) * (1f - Mathf.Exp(-dt / _profile.TargetSmoothTime));
            float delta = Mathf.DeltaAngle(_yaw, _targetYaw) * (1f - Mathf.Exp(-dt / _profile.SmoothTime));
            float budget = _profile.MaxYawSpeed * dt;
            _yaw += Mathf.Clamp(delta, -budget, budget);
            _pitch = Mathf.Atan2(aim.y, xz);
        }

        private void LaunchArrow(float offset, Vector3 forward)
        {
            CharacterInventoryComponent inventory = Owner.Inventory;
            bool consumesAmmo = _ammo.Revision != 0;
            bool hasAmmo = !consumesAmmo || inventory.CanCommit(in _ammo);
            if (!hasAmmo || !_pool.CanLaunch(in _arrow))
            {
                var reason = hasAmmo ? Stage4Feedback.Reason.PoolFull : Stage4Feedback.Reason.NoAmmo;
                ReturnReservations();
                Owner.Actions.ReportStage4Feedback(reason, ItemId.StandardArrow);
                return;
            }

            ProjectileLaunch launch = BuildLaunch(offset, forward);
            if (!_pool.TryLaunch(in _arrow, in launch, false))
            {
                ReturnReservations();
                return;
            }

            _launched = true;
            _arrow = default;
            if (consumesAmmo)
            {
                inventory.Commit(in _ammo, false);
                _ammo = default;
                inventory.PublishCurrent();
            }

            _pool.PublishCurrent();
        }

        private ProjectileLaunch BuildLaunch(float offset, Vector3 forward)
        {
            Vector3 origin = Chest();
            Vector3 direction = forward * Mathf.Cos(_pitch) + Vector3.up * Mathf.Sin(_pitch);
            int mask = Owner.Combat.Config.StaticMask;
            bool obstructed = Physics.CheckSphere(origin, ArrowRadius, mask, QueryTriggerInteraction.Ignore)
                || Physics.SphereCast(origin, ArrowRadius, direction, out _, MuzzleOffset, mask, QueryTriggerInteraction.Ignore);
            float speed = _charged ? 60f : 30f;
            float baseline = _charged ? 28f : 14f;
            float focusGain = Owner.Equipment.Current.Right.Weapon.FocusGainOnHit;
            RpgStrikeSnapshot strike = Owner.Combat.CaptureStrike(ItemId.ShortBow, DamageDelivery.Arrow,
                DamageSchool.Physical, DamageFlags.None, _charged, focusGain);
            return new ProjectileLaunch(origin + direction * MuzzleOffset, direction * speed, ArrowRadius, ArrowLifetime,
                0f, offset, strike, baseline, _charged ? 2f : 1f, false, obstructed, _charged);
        }

        private Vector3 Chest() => Owner.Simulation.StartFoot(Owner) + Vector3.up * MuzzleHeight;

        private void ReturnReservations()
        {
            _pool?.Release(in _arrow);
            Owner.Inventory.Release(in _ammo);
            _arrow = default;
            _ammo = default;
        }
    }
}
