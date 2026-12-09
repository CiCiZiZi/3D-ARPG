using System;
using UnityEngine;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Movement;
using Game.Characters.Stats;
using Game.Items;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterCombatComponent : CharacterComponentBase
    {
        [Header("共用战斗规则与角色配置")]
        [SerializeField] private CombatConfig _config;

        [SerializeField] private PoiseConfig _poise;

        [SerializeField] private DeathConfig _death;

        [SerializeField] private WeaponComponent _weapon;

        [SerializeField] private ShieldDefinition _shield;

        [Header("角色独立覆盖")]
        [SerializeField] private bool _overridePoiseDefense;

        [SerializeField] private float _poiseDefense;

        [SerializeField] private bool _overrideMaxInterruption;

        [SerializeField] private float _maxInterruption = 100f;

        [SerializeField] private bool _overrideMaxStagger;

        [SerializeField] private float _maxStagger = 100f;

        [SerializeField] private bool _overrideShield;

        [SerializeField] private ShieldDefinition _instanceShield;

        [Header("角色战斗轮廓")]
        [SerializeField] private bool _overrideRadius;

        [SerializeField] private float _radius = 0.40f;

        private CharacterHurtboxComponent[] _hurtboxes;

        private int[] _colliderIds;

        private HitKey[] _keys;

        private int _keyCount;

        private ulong _attackExecution;

        private float _interruptionFreeze;

        private float _staggerFreeze;

        private float _cooldownSkip;

        private HitReactionRequest _bestReaction;

        private bool _trainingResetPending;

        private ShieldDefinition _nextShield;

        private bool _nextHighPoise;

        private float? _nextBodyRadius;

        private WeaponDefinition _equippedWeapon;

        private ShieldDefinition _equippedShield;

        private ItemDefinition _effectiveOffhand;

        private bool _offhandHeld;

        private bool _offhandMustRelease;

        private bool _torchRaised;

        public event Action<float, float, float, float> PoiseChanged;

        public event Action<ParrySucceededEvent> ParrySucceeded;

        internal event Action<bool> TorchRaisedChanged;

        public WeaponDefinition Weapon => Owner?.Equipment != null ? _equippedWeapon : _weapon?.Definition;

        public ShieldDefinition Shield => Owner?.Equipment != null ? _equippedShield : (_overrideShield ? _instanceShield : _shield);

        public float Interruption { get; private set; }

        public float MaxInterruption => _overrideMaxInterruption ? _maxInterruption : _poise.MaxInterruption;

        public float Stagger { get; private set; }

        public float MaxStagger => _overrideMaxStagger ? _maxStagger : _poise.MaxStagger;

        public float PoiseDefense
        {
            get
            {
                float baseline = _overridePoiseDefense ? _poiseDefense : _poise.PoiseDefense;
                return Owner?.Stats?.GetStat(StatType.PoiseDefense, baseline) ?? baseline;
            }
        }

        public uint LifeGeneration => Owner.LifeGeneration;

        internal CombatConfig Config => _config;

        internal PoiseConfig Poise => _poise;

        internal DeathConfig Death => _death;

        internal float Radius => _overrideRadius ? _radius : _config.SeparationRadius;

        internal HitboxComponent Hitbox => _weapon?.Hitbox;

        internal WeaponDefinition ReactionWeapon => Weapon ?? _weapon?.Definition;

        internal ShieldDefinition OffhandHoldProfile => Shield ?? _effectiveOffhand?.HoldProfile;

        internal bool HasEffectiveTorch => _effectiveOffhand != null && _effectiveOffhand.Glow;

        internal WeaponDefinition OffhandWeapon => HasEffectiveTorch ? _effectiveOffhand.Weapon : null;

        internal float TorchRaiseDuration => _effectiveOffhand?.TorchRaiseDuration ?? 0f;

        internal bool TorchRaised => _torchRaised;

        internal bool OffhandMustRelease => _offhandMustRelease;

        internal bool SuppressReleasedOffhandParry { get; private set; }

        internal TargetableMarker Marker { get; private set; }

        internal ReadOnlySpan<CharacterHurtboxComponent> Hurtboxes => _hurtboxes;

        internal ReadOnlySpan<int> ColliderIds => _colliderIds;

        internal bool ContinuousBlock { get; private set; }

        internal float ParryCooldown { get; private set; }

        internal int HitCount => _keyCount;

        internal int HitKeyOverflowCount { get; private set; }

        internal float InterruptionFreeze => _interruptionFreeze;

        internal float StaggerFreeze => _staggerFreeze;

        internal bool Settled => Owner.Motor.Supported && Owner.Motor.Mode == LocomotionMode.Grounded
            && Mathf.Abs(Owner.Motor.VerticalSpeed) <= _death.SettledVerticalSpeed;

        internal bool HasValidLoadout => _config != null && _config.IsValid() && _poise != null && _poise.IsValid()
            && _death != null && _death.IsValid() && _weapon?.Definition != null && _weapon.Definition.IsValid() && Hitbox != null
            && (Shield == null || Shield.IsValid()) && Hurtboxes.Length > 0 && ActionConfig.IsNonNegative(PoiseDefense)
            && CombatConfig.Positive(MaxInterruption) && CombatConfig.Positive(MaxStagger) && CombatConfig.Positive(Radius);

        protected override void OnInitialize()
        {
            if (_weapon == null)
            {
                _weapon = FindOwnedChild<WeaponComponent>();
            }

            _weapon?.Bind(this);
            Marker = FindOwnedChild<TargetableMarker>();
            Marker?.BindCharacter(Owner);
            _hurtboxes = GetComponentsInChildren<CharacterHurtboxComponent>(true);
            int owned = 0;
            foreach (CharacterHurtboxComponent body in _hurtboxes)
            {
                if (body.GetComponentInParent<Character>(true) != Owner)
                {
                    continue;
                }

                body.Bind(Owner);
                for (int j = 0; j < owned; j++)
                {
                    if (_hurtboxes[j].PartId == body.PartId)
                    {
                        throw new InvalidOperationException("同角色收击部位编号必须唯一。");
                    }
                }

                _hurtboxes[owned++] = body;
            }

            if (owned != _hurtboxes.Length)
            {
                Array.Resize(ref _hurtboxes, owned);
            }

            _colliderIds = new int[owned];
            for (int i = 0; i < owned; i++)
            {
                _colliderIds[i] = _hurtboxes[i].Receiver.GetInstanceID();
            }

            if (_config != null)
            {
                _keys = new HitKey[_config.HitKeyCapacity];
            }
        }

        public override void ResetComponent()
        {
            if (_trainingResetPending)
            {
                _overrideShield = true;
                _instanceShield = _nextShield;
                _overridePoiseDefense = _nextHighPoise;
                _poiseDefense = _nextHighPoise ? 5f : 0f;
                foreach (var body in _hurtboxes)
                {
                    body.SetTrainingRadius(_nextBodyRadius);
                }

                _trainingResetPending = false;
            }

            BeginAttack(0);
            ContinuousBlock = false;
            _offhandHeld = false;
            _offhandMustRelease = false;
            SuppressReleasedOffhandParry = false;
            SetTorchRaised(false);
            _bestReaction = default;
            ParryCooldown = 0f;
            _cooldownSkip = 0f;
            Interruption = Stagger = _interruptionFreeze = _staggerFreeze = 0f;
            if (!Owner.ResettingResources)
            {
                PublishPoise();
            }
        }

        internal void ResetTrainingProfile(ShieldDefinition shield, bool highPoise, float? bodyRadius = null)
        {
            _nextShield = shield;
            _nextHighPoise = highPoise;
            _nextBodyRadius = bodyRadius;
            _trainingResetPending = true;
            Owner.ResetCharacter();
        }

        internal void ApplyEquipment(in EquipmentSnapshot snapshot)
        {
            WeaponDefinition weapon = snapshot.Right?.Weapon;
            ItemDefinition offhand = snapshot.EffectiveLeft;
            bool handChanged = weapon != _equippedWeapon || offhand != _effectiveOffhand;
            _equippedWeapon = weapon;
            _effectiveOffhand = offhand;
            _equippedShield = offhand?.Shield;
            if (handChanged)
            {
                _offhandMustRelease |= _offhandHeld;
                EndShieldHold();
                SetTorchRaised(false);
            }
        }

        internal void SetTorchRaised(bool raised)
        {
            raised &= Owner.IsAlive && !_offhandMustRelease && _effectiveOffhand != null && _effectiveOffhand.Glow;
            if (_torchRaised == raised)
            {
                return;
            }

            _torchRaised = raised;
            if (!Owner.ResettingResources)
            {
                TorchRaisedChanged?.Invoke(raised);
            }
        }

        internal void EndTorchHold()
        {
            _offhandMustRelease |= _offhandHeld;
            ContinuousBlock = false;
            SetTorchRaised(false);
        }

        internal void BeginAttack(ulong executionId)
        {
            Array.Clear(_keys, 0, _keyCount);
            _keyCount = 0;
            _attackExecution = executionId;
        }

        internal bool IsHostile(Character other)
        {
            return other != null && other != Owner && other.Faction != Faction.Neutral
                && Owner.Faction != Faction.Neutral && other.Faction != Owner.Faction;
        }

        internal bool AlreadyHit(ulong id, int subId, Character target)
        {
            if (_attackExecution != id || id == 0)
            {
                return true;
            }

            for (int i = 0; i < _keyCount; i++)
            {
                if (_keys[i].SubId == subId && _keys[i].Target == target)
                {
                    return true;
                }
            }

            return false;
        }

        internal bool TryQueueHit(in DamageRequest request)
        {
            if (!Owner.IsAlive || request.Attacker != Owner || !IsHostile(request.Target) || !request.Target.IsAlive
                || Owner.Simulation == null || Owner.Simulation != request.Target.Simulation
                || AlreadyHit(request.ActionExecutionId, request.SubDamageId, request.Target))
            {
                return false;
            }

            if (_keyCount == _keys.Length)
            {
                HitKeyOverflowCount++;
                Owner.Simulation.Damage.AbortBatch(request.ActionExecutionId, request.ParentSequence);
                return false;
            }

            if (!Owner.Simulation.Damage.Enqueue(in request))
            {
                return false;
            }

            _keys[_keyCount++] = new HitKey(request.SubDamageId, request.Target);
            return true;
        }

        internal RpgStrikeSnapshot CaptureStrike(ItemId sourceItem, DamageDelivery delivery, DamageSchool school,
            DamageFlags flags, bool isCharged, float focusOnHitBase)
        {
            if (delivery == DamageDelivery.Melee && Owner.StatusEffects?.HasWeaponOil(sourceItem) == true)
            {
                school = DamageSchool.Heat;
            }

            StatType category = delivery switch
            {
                DamageDelivery.Melee or DamageDelivery.Arrow => isCharged ? StatType.ChargedAttackDamage : StatType.NormalAttackDamage,
                DamageDelivery.WeaponRune => StatType.RuneDamage,
                _ => StatType.Damage
            };
            StatType buildupType = school switch
            {
                DamageSchool.Heat => StatType.BurnBuildupDealt,
                DamageSchool.Cold => StatType.FrostBuildupDealt,
                DamageSchool.Electric => StatType.ShockBuildupDealt,
                DamageSchool.Plague => StatType.InfectionBuildupDealt,
                _ => StatType.BuildupDealt
            };
            CharacterStatsComponent stats = Owner.Stats;
            StatValue value = stats?.EvaluateDamageModifier(category, school) ?? StatValue.Identity;
            return new RpgStrikeSnapshot(sourceItem, school, delivery, flags, value.Base, value.Percentage,
                value.CompoundingPercentage, stats?.GetStat(buildupType) ?? 1f, focusOnHitBase,
                stats?.GetStat(StatType.FireDamageOverTime) ?? 1f);
        }

        internal DefenseSnapshot CaptureDefense()
        {
            CharacterAction action = Owner.Actions.ActiveAction;
            CombatPresentationSnapshot view = action?.CombatPresentation ?? default;
            Phase phase = action is ParryAction parry && !parry.StartupAuthorized ? Phase.None : view.Phase;
            ShieldDefinition shield = Shield;
            bool blocking = shield != null && ContinuousBlock && (view.Phase == Phase.Held || view.Reaction == Reaction.Block);
            float shieldArmor = shield == null ? 0f
                : Owner.Stats?.GetStat(StatType.ShieldArmor, shield.BaseShieldArmor) ?? shield.BaseShieldArmor;
            float armour = Owner.Actions.IsInterruptible ? 0f : action switch
            {
                AttackAction attack => attack.Definition.PowerArmour,
                CastRuneAction rune => rune.PowerArmour,
                _ => 0f
            };
            float dt = Owner.Simulation != null ? Owner.Simulation.StepSeconds(Owner) : 0f;
            float yaw = Owner.Rotation.PreviewFrameYaw(dt);
            return new DefenseSnapshot(Owner.StableId, LifeGeneration, Owner.Actions.ActiveExecutionId,
                action?.Request.Kind ?? ActionRequestKind.None, phase, action?.Elapsed ?? 0f,
                Owner.Motor.FootPosition, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, Owner.Actions.IsInvincible,
                blocking, shield, Owner.Health.BodyArmor, shieldArmor, PoiseDefense, armour);
        }

        internal void ObserveOffhand(in CombatInputFrame frame)
        {
            _offhandHeld = frame.OffhandHeld;
            SuppressReleasedOffhandParry = _offhandMustRelease && frame.OffhandReleased;
            if (frame.OffhandReleased || !frame.OffhandHeld)
            {
                ContinuousBlock = false;
                _offhandMustRelease = false;
                SetTorchRaised(false);
            }
        }

        internal void BeginShieldHold() => ContinuousBlock = !_offhandMustRelease && Owner.Controller.CurrentInput.Combat.BlockHeld;

        internal void EndShieldHold() => ContinuousBlock = false;

        internal void StartParryCooldown(float alreadyElapsed)
        {
            ParryCooldown = _config.ParryCooldown;
            _cooldownSkip = alreadyElapsed;
        }

        internal void AwardParry(Character attacker, ulong id)
        {
            ParrySucceeded?.Invoke(new ParrySucceededEvent(Owner, attacker, id, _config.BaseFocusReward));
        }

        internal void ApplyResult(in DamageResult result)
        {
            if (Owner.Actions.ActiveAction is BlockAction block && block.IsTorch)
            {
                Owner.Actions.CancelTorchHoldOnImpact();
            }

            if (!Owner.IsAlive)
            {
                return;
            }

            if (result.StaggerDamage > 0f)
            {
                Stagger += result.StaggerDamage;
                _staggerFreeze = _poise.StaggerFreeze;
                if (result.Reaction.Kind != Reaction.Parried)
                {
                    Interruption += Mathf.Max(0f, result.InterruptionDamage);
                    _interruptionFreeze = _poise.InterruptionFreeze;
                }

                if (result.StaggerApplied)
                {
                    Interruption = Stagger = _interruptionFreeze = _staggerFreeze = 0f;
                }
                else if (result.InterruptionApplied)
                {
                    Interruption = _interruptionFreeze = 0f;
                }

                PublishPoise();
            }

            if (DamageSystem.ReactionPriority(result.Reaction.Kind) > DamageSystem.ReactionPriority(_bestReaction.Kind))
            {
                _bestReaction = result.Reaction;
            }
        }

        internal void DiscardReaction() => _bestReaction = default;

        internal void CommitReaction()
        {
            HitReactionRequest chosen = _bestReaction;
            _bestReaction = default;
            if (Owner.IsAlive && chosen.Kind != Reaction.None)
            {
                Owner.Actions.ForceEnterHitReaction(in chosen);
            }
        }

        internal void TickResources(float simDt)
        {
            if (simDt <= 0f)
            {
                return;
            }

            ParryCooldown = Mathf.Max(0f, ParryCooldown - Mathf.Max(0f, simDt - _cooldownSkip));
            _cooldownSkip = 0f;
            float oldI = Interruption;
            float oldS = Stagger;
            _interruptionFreeze = Mathf.Max(0f, _interruptionFreeze - simDt);
            _staggerFreeze = Mathf.Max(0f, _staggerFreeze - simDt);
            if (_interruptionFreeze == 0f)
            {
                Interruption = Mathf.Max(0f, Interruption - _poise.DecayPerSecond * simDt);
            }

            if (_staggerFreeze == 0f)
            {
                Stagger = Mathf.Max(0f, Stagger - _poise.DecayPerSecond * simDt);
            }

            if (oldI != Interruption || oldS != Stagger)
            {
                PublishPoise();
            }
        }

        internal void OnOwnerDied()
        {
            BeginAttack(0);
            ContinuousBlock = false;
            SetTorchRaised(false);
            _bestReaction = default;
            foreach (CharacterHurtboxComponent body in Hurtboxes)
            {
                body.SetReceivable(false);
            }
        }

        internal void RestoreHurtboxes()
        {
            foreach (CharacterHurtboxComponent body in Hurtboxes)
            {
                body.SetReceivable(true);
            }
        }

        private T FindOwnedChild<T>() where T : Component
        {
            foreach (T child in GetComponentsInChildren<T>(true))
            {
                if (child.GetComponentInParent<Character>(true) == Owner)
                {
                    return child;
                }
            }

            return null;
        }

        internal void PublishPoise() => PoiseChanged?.Invoke(Interruption, MaxInterruption, Stagger, MaxStagger);

        private readonly struct HitKey
        {
            internal int SubId { get; }

            internal Character Target { get; }

            internal HitKey(int subId, Character target)
            {
                SubId = subId;
                Target = target;
            }
        }
    }
}
