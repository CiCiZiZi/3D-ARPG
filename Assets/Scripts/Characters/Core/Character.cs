using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Characters.Status;

[assembly: InternalsVisibleTo("Game.Editor")]
[assembly: InternalsVisibleTo("Game.EditModeTests")]
[assembly: InternalsVisibleTo("Game.PlayModeTests")]

namespace Game.Characters.Core
{
    [DisallowMultipleComponent]
    public sealed class Character : MonoBehaviour
    {
        [Header("角色身份")]
        [SerializeField] private Faction _faction = Faction.Player;

        [SerializeField] private int _stableId = 1;

        [Header("阶段 2 负重覆盖")]
        [SerializeField] private WeightClass _weightClass = WeightClass.Normal;

        private bool _initialized;

        private bool _useInternalUpdate = true;

        private CharacterControllerBase _controller;

        private CharacterActionComponent _actions;

        private CharacterStaminaComponent _stamina;

        private CharacterTargetingComponent _targeting;

        private ActionConfig _actionConfig;

        private WeightClass? _appliedWeight;

        private CharacterMovementComponent _movement;

        private CharacterRotationComponent _rotation;

        private CharacterMotorComponent _motor;

        private CharacterAnimationComponent _animation;

        private CharacterModelComponent _model;

        private float _hitstopTimer;

        private float _localTimeScale = 1f;

        public Faction Faction => _faction;

        public bool IsAlive { get; private set; }

        //  是否让 Character 自己负责每一帧更新角色身上的组件。 意思是之后可能是有一个 CharacterManager，来去管理所有的Character进行更新的。
        public bool UseInternalUpdate
        {
            get => Simulation == null && _useInternalUpdate;
            set => _useInternalUpdate = value;
        }

        public CharacterHealthComponent Health { get; private set; }

        public CharacterCombatComponent Combat { get; private set; }

        public CharacterFocusComponent Focus { get; private set; }

        public CharacterRuneComponent Runes { get; private set; }

        public CharacterStatusEffectComponent StatusEffects { get; private set; }

        public CharacterStatsComponent Stats { get; private set; }

        public CharacterEquipmentComponent Equipment { get; private set; }

        public CharacterInventoryComponent Inventory { get; private set; }

        public CharacterInteractionComponent Interaction { get; private set; }

        public bool IsBoss => Stats != null && Stats.IsBoss;

        public int StableId => _stableId;

        public uint LifeGeneration { get; private set; } = 1;

        internal CharacterSimulationManager Simulation { get; set; }

        internal float LocalTimeScale => GameplayPaused ? 0f : _localTimeScale;

        internal float StatusTimeScale => StatusEffects?.TimeScaleMulti ?? 1f;

        internal bool IsInitialized => _initialized;

        internal bool ResettingResources { get; private set; }

        public CharacterControllerBase Controller => _controller;

        public CharacterActionComponent Actions => _actions;

        public CharacterStaminaComponent Stamina => _stamina;

        public CharacterTargetingComponent Targeting => _targeting;

        public WeightClass WeightClass => _weightClass;

        internal bool GameplayPaused { get; private set; }

        public CharacterMovementComponent Movement => _movement;

        public CharacterRotationComponent Rotation => _rotation;

        public CharacterMotorComponent Motor => _motor;

        public CharacterAnimationComponent Animation => _animation;

        private void Awake()
        {
            InitializeComponents();
        }

        private void OnEnable()
        {
            BindHealth();
        }

        private void OnDisable()
        {
            Simulation?.Unregister(this);
            if (Health != null)
            {
                Health.Died -= HandleDied;
            }
        }

        private void OnDestroy()
        {
            Simulation?.Unregister(this);
        }

        private void Update()
        {
            if (!UseInternalUpdate)
            {
                return;
            }

            float rawDt = Time.deltaTime;
            if (rawDt <= 0f)
            {
                return;
            }

            float simDt = AdvanceLocalTime(rawDt);
            TickControlAndAction(rawDt, simDt);
            TickLocomotionAndResources(simDt);
            TickPresentation(simDt, _localTimeScale);
        }

        // 通过这个去触发角色的顿帧的。如果当前角色已经是在顿帧的话，那么就是判断 新的顿帧和原来的顿帧时间的。
        public void TriggerHitstop(float duration)
        {
            if (duration > _hitstopTimer)
            {
                _hitstopTimer = duration;
            }
        }

        public void SetWeightClassOverride(WeightClass weightClass)
        {
            if (weightClass < WeightClass.Fast || weightClass > WeightClass.Encumbered)
            {
                throw new System.ArgumentOutOfRangeException(nameof(weightClass));
            }

            if (Equipment == null)
            {
                _weightClass = weightClass;
            }
        }

        internal void ApplyEquipmentWeight(WeightClass weightClass)
        {
            _weightClass = weightClass;
            if (!ResettingResources)
            {
                ApplyWeight();
            }
        }

        public void SetGameplayPaused(bool paused)
        {
            if (GameplayPaused == paused)
            {
                return;
            }

            GameplayPaused = paused;
            _controller?.ClearPendingInput();
            _actions?.ClearPendingRequest();
            _stamina?.SetRunButtonHeld(false);
            _targeting?.ClearSwitchMemory();
            _movement?.ClearPreviousStepGait();
            _motor?.ClearMotionSample();
        }

        public void ResetCharacter()
        {
            if (Simulation != null && Simulation.DeferReset(this))
            {
                return;
            }

            ResetCharacter(null);
        }

        internal void ResetCharacterAtSpawn(in Pose spawn) => ResetCharacter(spawn);

        internal void ExchangeStableId(Character other) => (_stableId, other._stableId) = (other._stableId, _stableId);

        private void ResetCharacter(Pose? spawn)
        {
            bool combatReset = Combat != null;
            if (ResettingResources || (combatReset && !_initialized))
            {
                return;
            }

            ResettingResources = combatReset || Stats != null;
            try
            {
                _actions?.ResetComponent();
                Simulation?.World?.Projectiles.ReleaseOwner(this, LifeGeneration);
                _controller?.ResetComponent();
                StatusEffects?.ResetComponent();
                Inventory?.ResetComponent();
                Equipment?.ResetComponent();
                Stats?.ResetComponent();
                Health?.ResetComponent();
                _stamina?.ResetComponent();
                Focus?.ResetComponent();
                Combat?.ResetComponent();
                if (Equipment != null)
                {
                    Equipment.ReconcileLoad();
                    Combat?.ApplyEquipment(Equipment.Current);
                }

                Runes?.ResetComponent();
                Interaction?.ResetComponent();
                _targeting?.ResetComponent();
                _movement?.ResetComponent();
                _rotation?.ResetComponent();
                if (spawn is Pose pose)
                {
                    _motor.PlaceAtRespawn(_motor.RootPositionAtFoot(pose.position));
                    _rotation.ApplyTeleportRotation(pose.rotation);
                }
                else
                {
                    _motor?.ResetComponent();
                }

                _appliedWeight = null;
                ApplyWeight();
                _model?.ResetComponent();
                _animation?.ResetComponent();

                _hitstopTimer = 0f;
                _localTimeScale = 1f;
                Combat?.RestoreHurtboxes();
                LifeGeneration = checked(LifeGeneration + 1);
                IsAlive = true;
                Simulation?.SynchronizePoseChanges();
            }
            finally
            {
                ResettingResources = false;
            }

            if (combatReset || Stats != null)
            {
                PublishResources();
            }
        }

        internal void InitializeComponents()
        {
            if (_initialized)
            {
                return;
            }

            Health = GetComponent<CharacterHealthComponent>();
            Combat = GetComponent<CharacterCombatComponent>();
            Stats = GetComponent<CharacterStatsComponent>();
            Equipment = GetComponent<CharacterEquipmentComponent>();
            Inventory = GetComponent<CharacterInventoryComponent>();
            Focus = GetComponent<CharacterFocusComponent>();
            Runes = GetComponent<CharacterRuneComponent>();
            StatusEffects = GetComponent<CharacterStatusEffectComponent>();
            Interaction = GetComponent<CharacterInteractionComponent>();
            _controller = GetComponent<CharacterControllerBase>();
            _actions = GetComponent<CharacterActionComponent>();
            _stamina = GetComponent<CharacterStaminaComponent>();
            _targeting = GetComponent<CharacterTargetingComponent>();
            _actionConfig = _actions?.Config;
            _movement = GetComponent<CharacterMovementComponent>();
            _rotation = GetComponent<CharacterRotationComponent>();
            _motor = GetComponent<CharacterMotorComponent>();

            // 2、查找角色子节点上的组件。
            CharacterComponentBase[] ownedComponents = GetComponentsInChildren<CharacterComponentBase>(true);
            for (int index = 0; index < ownedComponents.Length; index++)
            {
                CharacterComponentBase component = ownedComponents[index];
                if (component.GetComponentInParent<Character>(true) != this)// 发现这个组件上面的 Character脚本 不是当前的脚本
                {
                    ownedComponents[index] = null;
                }
                else if (_animation == null && component is CharacterAnimationComponent animation) // 动画组件特殊进行处理一下的。
                {
                    _animation = animation;
                }
                else if (_model == null && component is CharacterModelComponent model)
                {
                    _model = model;
                }
            }

            if (Stats != null)
            {
                Equipment?.Initialize(this);
                Inventory?.Initialize(this);
                Stats.Initialize(this);
                Health?.Initialize(this);
                _stamina?.Initialize(this);
                Focus?.Initialize(this);
                Combat?.Initialize(this);
            }

            foreach (CharacterComponentBase component in ownedComponents)
            {
                if (component != _model)
                {
                    component?.Initialize(this);
                }
            }

            // 4、检查必需组件是否齐全。
            if (!ValidateRequiredComponents())
            {
                enabled = false;
                return;
            }

            Equipment?.ReconcileLoad();
            ApplyWeight();
            _model?.Initialize(this);
            Stats?.RebuildIfDirty();
            _initialized = true;
            IsAlive = true;
            BindHealth();
            if (Stats != null)
            {
                PublishResources();
            }
        }

        // 处理角色顿帧的。如果角色当前正在顿帧的话，那么这个就是没有的。
        internal float AdvanceLocalTime(float rawDt)
        {
            if (GameplayPaused)
            {
                return 0f;
            }

            if (_hitstopTimer > 0f)
            {
                _hitstopTimer = Mathf.Max(0f, _hitstopTimer - rawDt);
            }

            _localTimeScale = _hitstopTimer > 0f ? 0f : 1f;
            return rawDt * _localTimeScale;
        }

        internal void TickControlAndAction(float rawDt, float simDt)
        {
            _movement?.BeginFrameIntent();
            _rotation?.BeginFrameIntent();

            if (GameplayPaused)
            {
                return;
            }

            if (IsAlive)
            {
                TickStage4Temporal(simDt);
            }

            if (IsAlive)
            {
                ApplyWeight();
                CharacterControllerBase controller = _controller != null && _controller.isActiveAndEnabled ? _controller : null;
                controller?.Tick(rawDt, simDt);
                _targeting?.Tick(controller?.CurrentInput ?? default, controller?.WorldMoveDirection ?? Vector3.zero, simDt);
                Combat?.ObserveOffhand(controller?.CurrentInput.Combat ?? default);
                Interaction?.Tick(simDt);
                controller?.PostTargetingTick(simDt);
            }

            _actions?.Tick(simDt);
        }

        internal void TickStage4Temporal(float simDt)
        {
            if (!(simDt > 0f) || Stats == null)
            {
                return;
            }

            Stats.RebuildIfDirty();
            if (StatusEffects == null)
            {
                Health?.TickRally(simDt);
                Health?.TickRecovery(simDt);
                Focus?.Tick(simDt);
                Inventory?.Tick(simDt);
                return;
            }

            double remaining = simDt;
            double offset = 0d;
            while (remaining > 0d && IsAlive)
            {
                double expiry = StatusEffects.NextModifierExpiry;
                double step = Math.Min(remaining, expiry);
                TickStage4Slice(step, (float)offset, expiry <= remaining);
                offset += step;
                remaining -= step;
            }

            Inventory?.Tick(simDt);
        }

        internal void TickLocomotionAndResources(float simDt)
        {
            simDt = GameplayPaused ? 0f : simDt;
            _movement?.Tick(simDt);

            if (IsAlive)
            {
                _rotation?.Tick(simDt);
            }

            _motor?.Tick(simDt);
            _actions?.FinishMotionStep(simDt);
            if (IsAlive)
            {
                _stamina?.Tick(simDt);
                Combat?.TickResources(simDt);
            }
        }

        internal void TickPresentation(float simDt, float localTimeScale)
        {
            _animation?.Tick(GameplayPaused ? 0f : simDt, GameplayPaused ? 0f : localTimeScale);
        }

        internal void HandleDied()
        {
            if (!IsAlive)
            {
                return;
            }

            IsAlive = false;
            Inventory?.ClearReservations();
            Interaction?.ClearOnDeath();
            _targeting?.ClearTargets();
            _controller?.ClearPendingInput();
            _stamina?.SetRunButtonHeld(false);
            _hitstopTimer = 0f;
            _localTimeScale = 1f;
            _movement?.BeginFrameIntent();
            _rotation?.BeginFrameIntent();
            _motor?.ClearPlatformMotion();
            StatusEffects?.OnOwnerDied();
            Health?.ClearRally();
            if (Combat != null)
            {
                Combat.OnOwnerDied();
                _actions.ForceEnterDeath();
            }
            else
            {
                _actions?.CancelCurrent(ActionCancelReason.Died);
            }
        }

        private void BindHealth()
        {
            if (Health != null && isActiveAndEnabled)
            {
                Health.Died -= HandleDied;
                Health.Died += HandleDied;
            }
        }

        private void PublishResources()
        {
            Health?.PublishCurrent();
            if (Stats != null)
            {
                Health?.PublishRally();
            }

            _stamina?.PublishCurrent();
            Focus?.PublishCurrent();
            Combat?.PublishPoise();
            Equipment?.PublishCurrent();
            Inventory?.PublishCurrent();
            Inventory?.PublishFoodCooldown();
            StatusEffects?.PublishCurrent();
            _model?.PublishModel();
        }

        private void TickStage4Slice(double step, float offset, bool expires)
        {
            if (expires)
            {
                // 到期点先提交新词缀，经过的区间仍使用到期前的回复速率。
                float healthRate = Health.ReadRecoveryRate();
                float focusRate = Focus?.ReadRecoveryRate() ?? 0f;
                StatusEffects.Tick(step, offset);
                Health.TickRally(step);
                Health.TickRecovery((float)step, healthRate);
                if (IsAlive)
                {
                    Focus?.Tick((float)step, focusRate);
                }

                return;
            }

            StatusEffects.Tick(step, offset);
            Health.TickRally(step);
            Health.TickRecovery((float)step);
            if (IsAlive)
            {
                Focus?.Tick((float)step);
            }
        }

        private void ApplyWeight()
        {
            if (_actionConfig == null || _appliedWeight == _weightClass)
            {
                return;
            }

            ActionConfig.WeightProfile profile = _actionConfig.GetWeightProfile(_weightClass);
            _movement?.ApplyWeightClass(profile.SpeedMultiplier, profile.NormalLoad);
            _stamina?.ApplyWeightClass(profile.RecoveryMultiplier);
            _actions.DiscardOldWeightRequest();
            _appliedWeight = _weightClass;
        }

        private bool ValidateRequiredComponents()
        {
            bool valid = true;
            if (_controller == null)
            {
                Debug.LogError($"{name} 缺少 {nameof(CharacterControllerBase)}。", this);
                valid = false;
            }

            if (_movement == null)
            {
                Debug.LogError($"{name} 缺少 {nameof(CharacterMovementComponent)}。", this);
                valid = false;
            }
            else if (_movement.Config == null)
            {
                Debug.LogError($"{name} 的 {nameof(CharacterMovementComponent)} 缺少 {nameof(MovementConfig)}。", this);
                valid = false;
            }

            if (_rotation == null)
            {
                Debug.LogError($"{name} 缺少 {nameof(CharacterRotationComponent)}。", this);
                valid = false;
            }

            if (_motor == null)
            {
                Debug.LogError($"{name} 缺少 {nameof(CharacterMotorComponent)}。", this);
                valid = false;
            }

            if (_actions != null && (_actionConfig == null || _actions.DodgeConfig == null || _actions.JumpConfig == null))
            {
                Debug.LogError($"{name} 的动作组件需要 ActionConfig、DodgeConfig 和 JumpConfig。", this);
                valid = false;
            }

            else if (_actions != null && (!_actions.DodgeConfig.IsValid() || !_actions.JumpConfig.IsValid()))
            {
                Debug.LogError($"{name} 的闪避或跳跃配置含无效曲线、时窗或归一化参数。", this);
                valid = false;
            }

            if (_targeting != null && (_targeting.Config == null || !_targeting.Config.IsValid()))
            {
                Debug.LogError($"{name} 的目标组件需要有效的 TargetingConfig。", this);
                valid = false;
            }

            if (_stamina != null && _stamina.Config == null)
            {
                Debug.LogError($"{name} 的耐力组件缺少 StaminaConfig。", this);
                valid = false;
            }

            if (Health != null && !Health.HasValidConfig)
            {
                Debug.LogError($"{name} 的生命组件缺少有效模板或实例覆盖。", this);
                valid = false;
            }

            if (Combat != null && (Health == null || _stamina == null || _actions == null || !Combat.HasValidLoadout))
            {
                Debug.LogError($"{name} 的战斗组件需要生命、耐力、动作和已绑定的战斗配置与收击体。", this);
                valid = false;
            }

            return valid;
        }
    }
}
