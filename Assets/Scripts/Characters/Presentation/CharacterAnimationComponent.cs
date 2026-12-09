using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Items;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;
using State = Game.Characters.Presentation.CombatAnimationState;

namespace Game.Characters.Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimationComponent : CharacterComponentBase
    {
        private const float QuickOffset = 4364f / 65536f;

        private const float RollOffset = 10918f / 65536f;

        private static readonly string[] StateNames =
        {
            "Base Layer.Ground",
            "Base Layer.GroundCombat",
            "Base Layer.Stealth",
            "Base Layer.AirborneStart",
            "Base Layer.AirborneLoop",
            "Base Layer.QuickStep",
            "Base Layer.FastRollStart",
            "Base Layer.FastRollEnd",
            "Base Layer.NormalRollStart",
            "Base Layer.NormalRollEnd",
            "Base Layer.FatRollStart",
            "Base Layer.FatRollEnd",
            "Base Layer.Jump",
            "Base Layer.JumpLandLight",
            "Base Layer.JumpLandHeavy",
            "Base Layer.RunTurnLeft180",
            "Base Layer.RunTurnRight180"
        };

        private static readonly string[] ParameterNames =
        {
            "Speed", "Lean", "Direction", "Grounded", "Stealth",
            "MoveDirFwd", "MoveDirRgt", "MoveSpeedFwd", "MoveSpeedRgt",
            "Combat", "QuickStepDirection", "RollDirection", "LandingSpeed", "CombatLocomotion"
        };

        private static readonly int ActionSpeed = Animator.StringToHash("ActionSpeed");

        private static readonly int DirectionSpeed = Animator.StringToHash("DirectionSpeed");

        [Header("阶段 3 战斗表现")]
        [SerializeField] private AnimationClip[] _combatClips;

        [SerializeField] private TrailRenderer _bladeTrail;

        [SerializeField] private GameObject _woodenShieldView;

        [SerializeField] private GameObject _greatshieldView;

        [Header("阶段 4 持械动作")]
        [SerializeField] private AnimationClip[] _stage4Clips;

        private Stage4AnimationPlayback _rpg;

        private int _rpgGroundHash;

        private int[] _combatHashes;

        private int _shieldLayer;

        private int _directionLayer;

        private bool _stage3;

        private bool _ownsBase;

        private bool _corpse;

        private bool _frostPose;

        private ActionPresentationSnapshot _lastCombat;

        private readonly int[] _hashes = new int[ParameterNames.Length];

        private readonly bool[] _present = new bool[ParameterNames.Length];

        private readonly float[] _distance = new float[20];

        private readonly float[] _time = new float[20];

        private Animator _animator;

        private CharacterMovementComponent _movement;

        private CharacterMotorComponent _motor;

        private MovementConfig _config;

        private readonly int[] _stateHashes = new int[StateNames.Length];

        private bool _parametersCached;

        private bool _stage2;

        private ulong _presentedId;

        private ulong _landingId;

        private View _view;

        private float _remaining;

        private float _quickClipLength = 50f / 60f;

        private int _cursor;

        private Vector3 _lastPosition;

        private Vector2 _previousXZ;

        private float _speed;

        private float _blendedSpeed;

        private float _lean;

        private float _direction;

        private float _speedDamp;

        private float _leanDamp;

        private float _directionDamp;

        public float CurrentLinearSpeed { get; private set; }

        public float SpeedTarget { get; private set; }

        public float LeanTarget { get; private set; }

        public float DirectionTarget { get; private set; }

        public float SlopeAngle { get; private set; }

        internal int CombatEntryCount { get; private set; }

        private bool IsLanding => _view == View.JumpLandLight || _view == View.JumpLandHeavy;

        private bool IsTurn => _view == View.RunTurnLeft180 || _view == View.RunTurnRight180;

        private bool IsRollEnd => _view == View.FastRollEnd || _view == View.NormalRollEnd || _view == View.FatRollEnd;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (IsInitialized && !_parametersCached)
            {
                CacheParameters();
            }
        }

        protected override void OnInitialize()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            _movement = Owner.Movement;
            _motor = Owner.Motor;
            _config = _movement?.Config;
            CacheParameters();
            ResetComponent();
        }

        public override void ResetComponent()
        {
            ResetHistory(transform.position);
            if (_stage3 && _corpse && !Owner.IsAlive && !Owner.ResettingResources)
            {
                return;
            }

            _rpg?.Reset();
            _rpgGroundHash = 0;
            _previousXZ = Vector2.zero;
            SpeedTarget = LeanTarget = DirectionTarget = SlopeAngle = 0f;
            _speed = _blendedSpeed = _lean = _direction = 0f;
            _speedDamp = _leanDamp = _directionDamp = 0f;
            _presentedId = 0;
            _landingId = 0;
            _remaining = 0f;
            _animator.speed = 1f;
            WriteFloat(Channel.Speed, 0f);
            WriteFloat(Channel.Lean, 0f);
            WriteFloat(Channel.Direction, 0f);
            WriteBool(Channel.Grounded, _motor != null && _motor.Mode == LocomotionMode.Grounded);
            WriteBool(Channel.Stealth, false);
            if (_config != null && _config.EnableDirectionalParameters)
            {
                WriteDirectional(Vector3.zero, Vector3.forward);
            }

            if (_stage3)
            {
                _lastCombat = default;
                _corpse = _ownsBase = false;
                _frostPose = false;
                ResetCombatLayers();
                SetTrail(false, true);
                RefreshShieldView();
            }

            if (_stage2)
            {
                WriteFloat(Channel.Combat, 0f);
                WriteFloat(Channel.QuickStepDirection, 0f);
                WriteFloat(Channel.RollDirection, 0f);
                WriteFloat(Channel.LandingSpeed, 0f);
                WriteBool(Channel.CombatLocomotion, false);
                _view = _motor.Mode == LocomotionMode.Grounded ? View.Ground : View.AirborneStart;
                _animator.Play(_stateHashes[(int)_view], 0, 0f);
            }
        }

        internal void Tick(float simDt, float localTimeScale)
        {
            _animator.speed = localTimeScale * Owner.StatusTimeScale;
            if (_stage3 && SyncFrostPose())
            {
                return;
            }

            if (!(simDt > 0f) || !IsFinite(simDt))
            {
                if (_stage3)
                {
                    ActionPresentationSnapshot action = Owner.Actions.GetPresentationSnapshot();
                    if (!Owner.IsAlive || action.Kind == ActionRequestKind.HitReaction
                        || action.Kind == ActionRequestKind.Death || action.Combat.Phase == Phase.Success
                        || action.Rpg.Phase == RpgPresentationSnapshot.PhaseKind.ReturnSuccess)
                    {
                        if (!SyncStage4(in action, _motor.Mode == LocomotionMode.Grounded))
                        {
                            SyncCombat(in action);
                        }
                    }
                }

                return;
            }

            SampleLinearSpeed(transform.position, simDt);
            bool airborne = _motor.IsSourceFalling || _motor.Mode == LocomotionMode.Airborne;
            bool climbing = _motor.Mode == LocomotionMode.Climbing;
            Vector3 velocity = _movement.PlanarVelocity;
            float scale = _config.CompensateEntityScale ? _config.CharacterScale : 1f;
            SampleTargets(climbing ? Vector3.zero : velocity, climbing ? Vector3.zero : _motor.ActualVelocity,
                airborne, _movement.MovementWeightMultiplier,
                scale, _config.MaxLeanVelocityAngleChangeSpeed, simDt);
            if (_stage2)
            {
                UpdateStage2(simDt);
            }

            SmoothParameters(simDt);
            WriteBool(Channel.Grounded, _motor.Mode == LocomotionMode.Grounded);
            WriteBool(Channel.Stealth, _movement.IsStealth);
            if (_config.EnableDirectionalParameters)
            {
                WriteDirectional(velocity, Owner.Rotation.Forward);
            }

            if (_config.UseSlopePostprocess)
            {
                UpdateSlope(_motor.ActualVelocity);
            }
        }

        internal void ResetHistory(Vector3 position)
        {
            Array.Clear(_distance, 0, _distance.Length);
            Array.Clear(_time, 0, _time.Length);
            _cursor = 0;
            CurrentLinearSpeed = 0f;
            _lastPosition = position;
        }

        internal void SampleLinearSpeed(Vector3 position, float dt)
        {
            float distance = Vector3.Distance(position, _lastPosition);
            if (!(dt > 0f) || !IsFinite(dt) || !IsFinite(distance))
            {
                return;
            }

            double totalDistance = distance;
            double totalTime = dt;
            for (int index = 0; index < _distance.Length; index++)
            {
                if (index != _cursor)
                {
                    totalDistance += _distance[index];
                    totalTime += _time[index];
                }
            }

            float speed = totalDistance == 0d || totalTime <= 0d
                ? 0f
                : (float)Math.Round(totalDistance / totalTime, 1, MidpointRounding.ToEven);
            if (IsFinite(speed))
            {
                _distance[_cursor] = distance;
                _time[_cursor] = dt;
                _cursor = (_cursor + 1) % _distance.Length;
                CurrentLinearSpeed = speed;
                _lastPosition = position;
            }
        }

        internal void SampleTargets(Vector3 velocity, Vector3 actual, bool airborne, float weight,
            float scale, float leanRate, float dt)
        {
            if (airborne)
            {
                actual.y = 0f;
            }

            SpeedTarget = weight > 0f && scale > 0f
                ? Mathf.Clamp(Mathf.Min(velocity.magnitude, actual.magnitude) / weight / scale, 0f, 10f)
                : 0f;
            Vector2 current = new Vector2(velocity.x, velocity.z);
            float angle = _previousXZ.sqrMagnitude > 0f && current.sqrMagnitude > 0f
                ? Vector2.SignedAngle(_previousXZ, current)
                : 0f;
            LeanTarget = dt > 1e-5f && leanRate > 0f ? Mathf.Clamp(angle / dt / leanRate, -1f, 1f) : 0f;
            DirectionTarget = 0f;
            _previousXZ = current;
        }

        private void CacheParameters()
        {
            if (_parametersCached || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int index = 0; index < ParameterNames.Length; index++)
            {
                int hash = Animator.StringToHash(ParameterNames[index]);
                _hashes[index] = hash;
                AnimatorControllerParameterType type = index == (int)Channel.Grounded || index == (int)Channel.Stealth
                    || index == (int)Channel.CombatLocomotion
                    ? AnimatorControllerParameterType.Bool
                    : AnimatorControllerParameterType.Float;
                foreach (AnimatorControllerParameter parameter in parameters)
                {
                    if (parameter.nameHash == hash && parameter.type == type)
                    {
                        _present[index] = true;
                        break;
                    }
                }
            }

            _stage2 = Owner.Actions != null || Owner.Targeting != null || Owner.Stamina != null;
            for (int index = (int)Channel.Combat; index < ParameterNames.Length; index++)
            {
                _stage2 &= _present[index];
            }

            for (int index = 0; index < StateNames.Length; index++)
            {
                _stateHashes[index] = Animator.StringToHash(StateNames[index]);
            }

            _shieldLayer = Owner.Combat != null ? _animator.GetLayerIndex("ShieldUpper") : -1;
            _stage3 = Owner.Combat != null && _shieldLayer >= 0 && Array.Exists(parameters,
                parameter => parameter.nameHash == ActionSpeed && parameter.type == AnimatorControllerParameterType.Float);
            if (_stage3)
            {
                _directionLayer = _animator.GetLayerIndex("HitDirection");
                string[] names = Enum.GetNames(typeof(State));
                _combatHashes = new int[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    string layer = i >= (int)State.FrontMidAdditive ? "HitDirection."
                        : i >= (int)State.ShieldHeld ? "ShieldUpper." : "Base Layer.";
                    _combatHashes[i] = Animator.StringToHash(layer + names[i]);
                }

                _stateHashes[(int)View.Ground] = Animator.StringToHash("Base Layer.GroundArmed");
                _stateHashes[(int)View.GroundCombat] = Animator.StringToHash("Base Layer.GroundArmedCombat");
                _stateHashes[(int)View.AirborneLoop] = Animator.StringToHash("Base Layer.Airborne");
            }

            if (_stage2)
            {
                foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
                {
                    if (clip.name == "quickStepFront" && clip.length > 0f)
                    {
                        _quickClipLength = clip.length;
                        break;
                    }
                }
            }

            if (_stage3 && Owner.Equipment != null && _stage4Clips != null && _stage4Clips.Length > 0)
            {
                _rpg = new Stage4AnimationPlayback(_animator, _stage4Clips);
            }

            _parametersCached = true;
        }

        private void UpdateStage2(float dt)
        {
            ActionPresentationSnapshot action = Owner.Actions != null ? Owner.Actions.GetPresentationSnapshot() : default;
            if (action.Variant != DodgeVariant.None)
            {
                // 地面树只消费自主步速，闪避覆盖位移期间让原步态平滑衰减。
                SpeedTarget = 0f;
                if (!action.IsActive && _movement.Gait == Gait.Idle)
                {
                    _speed = _blendedSpeed = _speedDamp = 0f;
                }
            }

            JumpLandingSnapshot landing = Owner.Actions != null ? Owner.Actions.GetLandingSnapshot() : default;
            bool newLanding = landing.LandingId != 0 && landing.LandingId != _landingId;
            _landingId = landing.LandingId;
            bool grounded = _motor.Mode == LocomotionMode.Grounded;
            bool combat = Owner.Stamina?.IsInCombat == true || Owner.Targeting?.HasHostileTarget == true;
            bool strafe = combat && grounded && !_movement.IsStealth && _movement.Gait != Gait.Run;
            WriteFloat(Channel.Combat, combat ? 1f : 0f);
            WriteBool(Channel.CombatLocomotion, strafe);
            Vector3 planar = _motor.PlanarActualVelocity;
            bool lowerBody = _stage3 && (action.Kind == ActionRequestKind.Block || action.Combat.Reaction == Reaction.Block
                || Stage4AnimationPlayback.UsesUpperItem(in action));
            if (strafe && (!action.IsActive || lowerBody) && planar.sqrMagnitude >= 1e-8f)
            {
                DirectionTarget = Vector3.SignedAngle(Owner.Rotation.Forward, planar, -Vector3.up);
            }

            if (SyncStage4(in action, grounded) || (_stage3 && SyncCombat(in action)))
            {
                return;
            }

            if (action.IsActive && !lowerBody)
            {
                PresentAction(in action);
                return;
            }

            bool exitingAction = _presentedId != 0;
            _presentedId = 0;
            if (!grounded)
            {
                if (exitingAction || IsTurn || IsLanding)
                {
                    Enter(View.AirborneStart, IsTurn ? 0f : 0.05f);
                }

                _view = View.AirborneStart;
                return;
            }

            if (newLanding && Owner.IsAlive)
            {
                WriteFloat(Channel.LandingSpeed, landing.PlanarSpeed);
                Enter(landing.IsHeavy ? View.JumpLandHeavy : View.JumpLandLight, 0.06f);
                _remaining = landing.IsHeavy ? 1.050f : 0.4835f;
                return;
            }

            PresentGround(strafe, exitingAction, dt);
        }

        private bool SyncStage4(in ActionPresentationSnapshot action, bool grounded)
        {
            if (_rpg == null)
            {
                return false;
            }

            bool torch = Owner.IsAlive && Owner.Combat.HasEffectiveTorch;
            ItemId right = Owner.Equipment.Current.Right?.Id ?? ItemId.None;
            if (_rpg.Sync(in action, right, torch, grounded))
            {
                _animator.SetLayerWeight(_shieldLayer, 0f);
                _animator.SetLayerWeight(_directionLayer, 0f);
                _lastCombat = default;
                _ownsBase = true;
                _presentedId = action.ExecutionId;
                _remaining = 0f;
                SetTrail(action.Kind == ActionRequestKind.Attack && TrackOpen(action.Combat));
                return true;
            }

            if (_ownsBase && _lastCombat.ExecutionId == 0)
            {
                _ownsBase = false;
                SetTrail(false);
                _animator.SetFloat(ActionSpeed, 1f);
            }

            return false;
        }

        private bool SyncCombat(in ActionPresentationSnapshot action)
        {
            CombatPresentationSnapshot combat = action.Combat;
            bool dead = combat.DeathFinished || !Owner.IsAlive;
            bool shatter = action.Rpg.Shatter;
            if (dead && _corpse)
            {
                if (shatter && combat.LocalTime >= combat.LogicalDuration)
                {
                    _animator.SetLayerWeight(_directionLayer, 0f);
                }

                return true;
            }

            bool active = dead || (action.IsActive && combat.Phase != Phase.None);
            if (!active)
            {
                if (_lastCombat.ExecutionId != 0)
                {
                    ResetCombatLayers();
                    SetTrail(false);
                    _lastCombat = default;
                }

                _ownsBase = false;
                return false;
            }

            State state = dead ? State.Death : SelectState(in combat);
            bool upper = state >= State.ShieldHeld && state <= State.BlockHitNoKick;
            float weight = upper ? ShieldWeight(in combat) : 0f;
            _animator.SetLayerWeight(_shieldLayer, weight);
            SetTrail(action.IsActive && TrackOpen(in combat));
            if (!_corpse && (dead || !SameEntry(in action)))
            {
                bool directional = shatter || (combat.Reaction >= Reaction.Medium && combat.Reaction <= Reaction.Stagger);
                _animator.SetLayerWeight(_directionLayer, directional ? 1f : 0f);
                PlayCombat(state, upper ? _shieldLayer : 0, in combat, shatter);
                if (directional)
                {
                    State additive = State.FrontMidAdditive + (int)combat.Direction;
                    _animator.SetFloat(DirectionSpeed, _combatClips[(int)additive].length / combat.LogicalDuration);
                    _animator.Play(_combatHashes[(int)additive], _directionLayer, Mathf.Clamp01(combat.LocalTime / combat.LogicalDuration));
                }

                if (!upper)
                {
                    _presentedId = action.ExecutionId;
                    _remaining = 0f;
                }

                _lastCombat = action;
                _ownsBase = !upper;
                _corpse = dead;
            }

            return _ownsBase;
        }

        private bool SameEntry(in ActionPresentationSnapshot action)
        {
            CombatPresentationSnapshot a = action.Combat;
            CombatPresentationSnapshot b = _lastCombat.Combat;
            return action.ExecutionId == _lastCombat.ExecutionId && action.Kind == _lastCombat.Kind
                && a.Phase == b.Phase && a.Attack == b.Attack && a.Shield == b.Shield
                && a.Reaction == b.Reaction && a.Direction == b.Direction;
        }

        private State SelectState(in CombatPresentationSnapshot combat)
        {
            bool great = combat.Shield != null && combat.Shield.ShieldType == 34;
            if (combat.Attack != null)
            {
                return (State)combat.Attack.MoveId;
            }

            switch (combat.Phase)
            {
                case Phase.Attempt:
                    return great ? State.ParryAttemptGreat : State.ParryAttempt;
                case Phase.Success:
                    return great ? State.ParrySuccessGreat : State.ParrySuccess;
                case Phase.Warmup:
                case Phase.Held:
                case Phase.Release:
                    return great ? (combat.Phase == Phase.Release ? State.GreatShieldRelease : State.GreatShieldHeld) : State.ShieldHeld;
                case Phase.KnockdownFall:
                    return Owner.Actions.ActiveAction is HitReactionAction hit && hit.KnockedUp ? State.KnockdownFall : State.KnockdownGround;
                case Phase.KnockdownHold:
                    return State.KnockdownHold;
                case Phase.KnockdownGetUp:
                    return State.KnockdownGetUp;
            }

            switch (combat.Reaction)
            {
                case Reaction.Block:
                    return combat.Shield != null && combat.LogicalDuration == combat.Shield.NoKickbackReactionDuration
                        ? State.BlockHitNoKick : State.BlockHit;
                case Reaction.BrokenBlock:
                    return State.BrokenBlock;
                case Reaction.Recoiled:
                    return RecoilState(combat.LogicalDuration);
                case Reaction.Parried:
                    return State.Parried;
                case Reaction.Medium:
                case Reaction.Heavy:
                case Reaction.Massive:
                case Reaction.Stagger:
                    return State.Medium + ((int)combat.Reaction - (int)Reaction.Medium);
                default:
                    return State.LightFront + (int)combat.Direction;
            }
        }

        private State RecoilState(float duration)
        {
            var sword = Owner.Combat.ReactionWeapon;
            if (duration != sword.RecoiledDuration)
            {
                ReadOnlySpan<float> fallback = sword.RecoilFallbackDurations;
                if (duration == fallback[0])
                {
                    return State.RecoilShort;
                }

                if (duration == fallback[2] || duration == fallback[3])
                {
                    return duration == fallback[2] ? State.RecoilLong : State.RecoilVeryLong;
                }
            }

            return State.Recoiled;
        }

        private bool SyncFrostPose()
        {
            bool frozen = Owner.IsAlive && Owner.StatusEffects?.IsFrozen == true;
            if (_frostPose != frozen)
            {
                _frostPose = frozen;
                _animator.SetLayerWeight(_directionLayer, frozen ? 1f : 0f);
                if (frozen)
                {
                    _animator.SetFloat(DirectionSpeed, 1f);
                    _animator.Play(_combatHashes[(int)State.FrontMidAdditive], _directionLayer, 0.5f);
                    SetTrail(false);
                }
                else
                {
                    _lastCombat = default;
                }
            }

            return frozen;
        }

        private void PlayCombat(State state, int layer, in CombatPresentationSnapshot combat, bool shatter)
        {
            float length = _combatClips[(int)state].length;
            bool align = shatter || (state != State.Death && state != State.KnockdownHold
                && (state < State.ShieldHeld || state >= State.BlockHit));
            float duration = state == State.Death && !shatter ? length : combat.LogicalDuration;
            _animator.SetFloat(ActionSpeed, align && duration > 0f ? length / duration : 1f);
            float start = (align || state == State.Death) && duration > 0f ? Mathf.Clamp01(combat.LocalTime / duration) : 0f;
            _animator.Play(_combatHashes[(int)state], layer, start);
            CombatEntryCount++;
        }

        private static float ShieldWeight(in CombatPresentationSnapshot combat)
        {
            if (combat.Phase == Phase.Warmup)
            {
                return combat.Shield.WarmupDuration > 0f ? Mathf.Clamp01(combat.LocalTime / combat.Shield.WarmupDuration) : 1f;
            }

            if (combat.Phase == Phase.Release)
            {
                return combat.Shield.ReleaseDuration > 0f ? 1f - Mathf.Clamp01(combat.LocalTime / combat.Shield.ReleaseDuration) : 0f;
            }

            return 1f;
        }

        private static bool TrackOpen(in CombatPresentationSnapshot combat)
        {
            if (combat.Attack != null)
            {
                for (int i = 0; i < combat.Attack.TrackCount; i++)
                {
                    if (combat.Attack.TryGetTrack(i, out var track) && track.Contains(combat.LocalTime))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void SetTrail(bool open, bool reset = false)
        {
            if (_bladeTrail != null && (reset || _bladeTrail.emitting != open))
            {
                _bladeTrail.Clear();
                _bladeTrail.emitting = open;
            }
        }

        private void ResetCombatLayers()
        {
            _animator.SetFloat(ActionSpeed, 1f);
            _animator.SetFloat(DirectionSpeed, 1f);
            _animator.SetLayerWeight(_shieldLayer, 0f);
            _animator.SetLayerWeight(_directionLayer, 0f);
        }

        private void RefreshShieldView()
        {
            if (Owner.Equipment != null)
            {
                return;
            }

            int type = Owner.Combat.Shield != null ? Owner.Combat.Shield.ShieldType : 0;
            if (_woodenShieldView != null)
            {
                _woodenShieldView.SetActive(type == 31);
            }

            if (_greatshieldView != null)
            {
                _greatshieldView.SetActive(type == 34);
            }
        }

        private void PresentAction(in ActionPresentationSnapshot action)
        {
            bool quick = action.Variant == DodgeVariant.QuickStep;
            bool entering = _presentedId != action.ActiveExecutionId;
            if (action.Variant != DodgeVariant.None && (quick || entering || !IsRollEnd))
            {
                float angle = Vector3.SignedAngle(Owner.Rotation.Forward, action.Direction, Vector3.up);
                WriteFloat(quick ? Channel.QuickStepDirection : Channel.RollDirection, angle);
            }

            View start = StartView(action.Variant);
            if (entering)
            {
                float offset = quick ? QuickOffset : (start == View.Jump ? 0f : RollOffset);
                float normalized = quick ? offset * 1.15f / _quickClipLength : start == View.FatRollStart
                    ? offset / 2f : offset * (start == View.FastRollStart ? 1.10f : 1f) / 0.8f;
                int hash = _stateHashes[(int)start];
                bool same = _view == start || _animator.GetCurrentAnimatorStateInfo(0).fullPathHash == hash
                    || (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).fullPathHash == hash);
                if (same)
                {
                    _animator.Play(hash, 0, Mathf.Clamp01(normalized));
                    _view = start;
                    _remaining = 0f;
                }
                else
                {
                    Enter(start, IsTurn ? 0f : 0.05f, offset);
                }

                _presentedId = action.ActiveExecutionId;
            }

            if (_view == View.FastRollStart && action.Elapsed >= 0.561f)
            {
                Enter(View.FastRollEnd, 0.04f);
            }
            else if (_view == View.NormalRollStart && action.Elapsed >= 0.633f)
            {
                Enter(View.NormalRollEnd, 0.04f);
            }
            else if (_view == View.FatRollStart && action.Elapsed >= 1.833f)
            {
                Enter(View.FatRollEnd, 0.04f);
            }
        }

        private void PresentGround(bool strafe, bool exitingAction, float dt)
        {
            bool finite = IsLanding || IsTurn;
            if (finite)
            {
                _remaining -= dt;
            }

            bool moving = Owner.Controller != null && Owner.Controller.isActiveAndEnabled
                && Owner.Controller.CurrentInput.MoveAxis.magnitude > _config.SlowWalkInputThreshold;
            if (IsLanding && _remaining > 0f && Owner.IsAlive && !moving)
            {
                return;
            }

            TurnMatch.Side side = _movement.TurnMatch.StartedSide;
            if (Owner.IsAlive && side != TurnMatch.Side.None)
            {
                View next = side == TurnMatch.Side.Left ? View.RunTurnLeft180 : View.RunTurnRight180;
                if (_rpg != null && Owner.Combat.HasEffectiveTorch)
                {
                    _animator.CrossFadeInFixedTime(_rpg.TorchTurnHash(side == TurnMatch.Side.Left), 0.05f, 0);
                    _view = next;
                    _remaining = 0.716667f;
                }
                else
                {
                    Enter(next, 0.05f);
                    _remaining = 0.816667f;
                }

                return;
            }

            if (IsTurn && _remaining > 0f && Owner.IsAlive)
            {
                return;
            }

            View ground = _movement.IsStealth ? View.Stealth : (strafe ? View.GroundCombat : View.Ground);
            if (exitingAction || finite || (_rpg != null && GroundHash(ground) != _rpgGroundHash))
            {
                Enter(ground, 0.12f);
            }

            _view = ground;
        }

        private void Enter(View state, float transition, float offset = 0f)
        {
            bool grounded = state is View.Ground or View.GroundCombat or View.Stealth;
            int hash = grounded ? GroundHash(state) : _stateHashes[(int)state];
            _animator.CrossFadeInFixedTime(hash, transition, 0, offset);
            _rpgGroundHash = grounded ? hash : 0;
            _view = state;
            _remaining = 0f;
        }

        private int GroundHash(View state)
        {
            int standard = _stateHashes[(int)state];
            return _rpg == null ? standard : Stage4AnimationPlayback.GroundHash(Owner.Equipment.Current.Right?.Id ?? ItemId.None,
                state == View.Stealth, state == View.GroundCombat, standard);
        }

        private static View StartView(DodgeVariant variant)
        {
            switch (variant)
            {
                case DodgeVariant.QuickStep:
                    return View.QuickStep;
                case DodgeVariant.FastRoll:
                    return View.FastRollStart;
                case DodgeVariant.NormalRoll:
                    return View.NormalRollStart;
                case DodgeVariant.FatRoll:
                    return View.FatRollStart;
                default:
                    return View.Jump;
            }
        }

        private void WriteFloat(Channel channel, float value)
        {
            int index = (int)channel;
            if (_present[index])
            {
                _animator.SetFloat(_hashes[index], value);
            }
        }

        private void WriteBool(Channel channel, bool value)
        {
            int index = (int)channel;
            if (_present[index])
            {
                _animator.SetBool(_hashes[index], value);
            }
        }

        private void WriteDirectional(Vector3 velocity, Vector3 forward)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 direction = velocity.normalized;
            WriteFloat(Channel.MoveDirFwd, Mathf.Clamp(Vector3.Dot(direction, forward), -1f, 1f));
            WriteFloat(Channel.MoveDirRgt, Mathf.Clamp(Vector3.Dot(direction, right), -1f, 1f));
            WriteFloat(Channel.MoveSpeedFwd, Vector3.Dot(velocity, forward));
            WriteFloat(Channel.MoveSpeedRgt, Vector3.Dot(velocity, right));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void SmoothParameters(float dt)
        {
            _blendedSpeed = _config.BlendSpeedParameter
                ? Mathf.Lerp(_blendedSpeed, SpeedTarget, _config.BlendSpeedParameterSpeed * dt)
                : SpeedTarget;
            _speed = Mathf.SmoothDamp(_speed, _blendedSpeed, ref _speedDamp, _config.SpeedSmoothTime, Mathf.Infinity, dt);
            _lean = Mathf.SmoothDamp(_lean, LeanTarget, ref _leanDamp, _config.LeanSmoothTime, Mathf.Infinity, dt);
            _direction = Mathf.SmoothDampAngle(_direction, DirectionTarget, ref _directionDamp,
                _config.AngleSmoothTime, Mathf.Infinity, dt);
            WriteFloat(Channel.Speed, Mathf.Clamp(_speed, 0f, 10f));
            WriteFloat(Channel.Lean, Mathf.Clamp(_lean, -1f, 1f));
            WriteFloat(Channel.Direction, _stage2 ? Mathf.DeltaAngle(0f, _direction) : Mathf.Clamp(_direction, -180f, 180f));
        }

        private void UpdateSlope(Vector3 velocity)
        {
            if (!_motor.Supported)
            {
                SlopeAngle = 0f;
            }
            else if (velocity.magnitude > 6554f / 65536f)
            {
                Vector3 unit = velocity.normalized;
                Vector3 planar = new Vector3(unit.x, 0f, unit.z).normalized;
                SlopeAngle = Vector3.SignedAngle(unit, planar, Owner.transform.right);
            }
        }

        private enum Channel
        {
            Speed,
            Lean,
            Direction,
            Grounded,
            Stealth,
            MoveDirFwd,
            MoveDirRgt,
            MoveSpeedFwd,
            MoveSpeedRgt,
            Combat,
            QuickStepDirection,
            RollDirection,
            LandingSpeed,
            CombatLocomotion
        }

        private enum View
        {
            Ground,
            GroundCombat,
            Stealth,
            AirborneStart,
            AirborneLoop,
            QuickStep,
            FastRollStart,
            FastRollEnd,
            NormalRollStart,
            NormalRollEnd,
            FatRollStart,
            FatRollEnd,
            Jump,
            JumpLandLight,
            JumpLandHeavy,
            RunTurnLeft180,
            RunTurnRight180
        }
    }
}
