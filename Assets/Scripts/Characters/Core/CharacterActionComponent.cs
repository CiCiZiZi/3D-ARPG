using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Interaction;
using Game.Characters.Interaction.Actions;
using Game.Characters.Inventory.Actions;
using Game.Characters.Movement;
using Game.Characters.Movement.Actions;
using Game.Characters.Presentation;
using Game.Items;
using BowMode = Game.Characters.Core.Stage4ActionCommand.BowMode;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game.Characters.Core
{
    [DisallowMultipleComponent]
    public sealed class CharacterActionComponent : CharacterComponentBase
    {
        [Header("动作与运动配置")]
        [SerializeField] private ActionConfig _config;

        [SerializeField] private DodgeConfig _dodgeConfig;

        [SerializeField] private JumpConfig _jumpConfig;

        [SerializeField] private ClimbConfig _climbConfig;

        private readonly CharacterAction[] _definitions = new CharacterAction[(int)ActionRequestKind.Climb + 1];

        private CharacterAction _current;

        private ActionRequest? _pending;

        private uint _pendingLoadoutVersion;

        private double _queuedAt;

        private double _simClock;

        private ulong _lastExecutionId;

        private ulong _lastLandingId;

        private ulong _stepExecutionId;

        private float _stepStart;

        // 单槽至多保留一个自然结束的派生源，启动、清槽或强切即失效。
        private ulong _naturalSource;

        private HitReactionRequest _lastForced;

        private ActionPresentationSnapshot _terminalPresentation;

        private JumpLandingSnapshot _landing;

        private ActionRequest? _returnDodge;

        private ulong _returnFailureExecutionId;

        private double _returnFailureRemaining;

        public event Action<Stage4Feedback> Feedback;

        public Stage4Feedback LastFeedback { get; private set; }

        public ulong ActiveExecutionId => _current?.ExecutionId ?? 0;

        public bool IsInvincible => _current != null && _current.IsInvincibleAt(_current.Elapsed);

        internal ActionConfig Config => _config;

        internal DodgeConfig DodgeConfig => _dodgeConfig;

        internal JumpConfig JumpConfig => _jumpConfig;

        internal bool AllowsManualJump => _jumpConfig != null && (_jumpConfig.AllowManualJumpKey
            || Owner.Simulation?.World?.Showcase?.AllowsPlatformJump(Owner) == true);

        internal ClimbConfig ClimbConfig => _climbConfig;

        internal ActionRequest? PendingRequest => _pending;

        internal CharacterAction ActiveAction => _current;

        internal bool IsInterruptible => _current == null || _current.CanInterruptByAction(ActionTypeFlags.Melee, _current.Elapsed)
            || _current.CanInterruptByAction(ActionTypeFlags.Default, _current.Elapsed)
            || _current.InWindow(2, _current.Elapsed) || _current.InWindow(4, _current.Elapsed) || _current.InWindow(6, _current.Elapsed);

        protected override void OnInitialize()
        {
            if (Owner.Combat != null)
            {
                var attack = new AttackAction(Owner);
                RegisterAction(ActionRequestKind.Attack, attack);
                if (Owner.Equipment != null)
                {
                    RegisterAction(ActionRequestKind.OffhandAttack, attack);
                    RegisterAction(ActionRequestKind.BowAim, new BowAimAction(Owner));
                }

                RegisterAction(ActionRequestKind.Block, new BlockAction(Owner));
                RegisterAction(ActionRequestKind.Parry, new ParryAction(Owner));
                RegisterAction(ActionRequestKind.HitReaction, new HitReactionAction(Owner));
                RegisterAction(ActionRequestKind.Death, new DeathAction(Owner));
            }

            if (Owner.Runes != null)
            {
                RegisterAction(ActionRequestKind.CastRune, new CastRuneAction(Owner));
            }

            if (Owner.Inventory != null)
            {
                RegisterAction(ActionRequestKind.UseItem, new UseItemAction(Owner));
            }

            if (Owner.Interaction != null)
            {
                RegisterAction(ActionRequestKind.Interact, new InteractAction(Owner));
            }

            if (_dodgeConfig != null)
            {
                var dodge = new DodgeAction(Owner, _dodgeConfig);
                RegisterAction(ActionRequestKind.Dodge, dodge);
                RegisterAction(ActionRequestKind.FastRollFromQuickStep, dodge);
            }

            if (_jumpConfig != null)
            {
                var jump = new JumpAction(Owner, _jumpConfig);
                RegisterAction(ActionRequestKind.AutoJump, jump);
                RegisterAction(ActionRequestKind.ManualJump, jump);
            }

            if (_climbConfig != null)
            {
                RegisterAction(ActionRequestKind.Climb, new ClimbAction(Owner));
            }
        }

        protected override void OnBindEvents()
        {
            if (Owner.Motor != null)
            {
                Owner.Motor.Landed += OnLanded;
            }
        }

        protected override void OnUnbindEvents()
        {
            if (Owner.Motor != null)
            {
                Owner.Motor.Landed -= OnLanded;
            }
        }

        public override void ResetComponent()
        {
            CancelCurrent(ActionCancelReason.Reset);
            _simClock = 0d;
            _lastForced = default;
            LastFeedback = default;
        }

        internal void ReportStage4Feedback(Stage4Feedback.Reason reason, ItemId item,
            FarmToolType tool = FarmToolType.NoTool, float remaining = 0f)
        {
            LastFeedback = new Stage4Feedback(reason, item, tool, remaining);
            Feedback?.Invoke(LastFeedback);
        }

        internal void RegisterAction(ActionRequestKind kind, CharacterAction action)
        {
            if (kind <= ActionRequestKind.None || (int)kind >= _definitions.Length || action == null || action.Owner != Owner)
            {
                throw new ArgumentException("动作必须属于当前角色并对应有效请求种类。");
            }

            _definitions[(int)kind] = action;
        }

        internal void TryQueueAutomaticJump(float simDt)
        {
            if (_definitions[(int)ActionRequestKind.AutoJump] is JumpAction jump)
            {
                jump.TryQueueAutomatic(simDt);
            }
        }

        internal bool TrySubmit(in ActionRequest request)
        {
            if (Owner == null || !Owner.IsAlive || Owner.GameplayPaused || _config == null
                || request.Kind == ActionRequestKind.HitReaction || request.Kind == ActionRequestKind.Death
                || request.Kind <= ActionRequestKind.None || (int)request.Kind >= _definitions.Length
                || _definitions[(int)request.Kind] == null || !MatchesWeight(in request))
            {
                return false;
            }

            if (IsEquipmentRequest(request.Kind) && (!MatchesLoadout(in request) || !CanAdmitCombat(in request)))
            {
                return false;
            }

            if (TryCancelReturnWith(in request))
            {
                return true;
            }

            if ((request.Kind == ActionRequestKind.Climb || (_current is not ClimbAction
                && request.Kind is (ActionRequestKind.CastRune or ActionRequestKind.Interact or ActionRequestKind.UseItem)))
                && !_definitions[(int)request.Kind].CanStart(in request))
            {
                return false;
            }

            ExpirePending();
            if ((_pending.HasValue && request.Priority < _pending.Value.Priority)
                || (_current != null && !_current.AllowsActionQueueing(_current.Elapsed) && !CanReplace(in request)))
            {
                return false;
            }

            _pending = ResolveDirection(in request);
            _pendingLoadoutVersion = Owner.Equipment?.LoadoutVersion ?? 0;
            _queuedAt = _simClock;
            return true;
        }

        internal void ClearPendingRequest()
        {
            _pending = null;
        }

        internal void DiscardEquipmentRequests(uint loadoutVersion)
        {
            if (_pending is ActionRequest request && UsesLoadout(in request) && _pendingLoadoutVersion != loadoutVersion)
            {
                ClearPendingRequest();
            }
        }

        internal bool CanPreserveReturn(ulong executionId)
        {
            return executionId != 0 && _current is CastRuneAction rune && rune.ExecutionId == executionId && rune.CanCommitReturn;
        }

        internal void DiscardOldWeightRequest()
        {
            if (_pending.HasValue && !MatchesWeight(_pending.Value))
            {
                ClearPendingRequest();
            }
        }

        internal void SubmitAttack(bool sprint, uint pressId, double inputTime, Vector3 direction,
            Character target, AttackDefinition trainingOverride = null, bool breakHeavy = false)
        {
            if (trainingOverride == null && Owner.Equipment?.Current.Right?.Id == ItemId.ShortBow)
            {
                SubmitBowAttack(pressId, inputTime, direction);
                return;
            }

            ShieldDefinition shield = _current is BlockAction ? Owner.Combat.Shield : null;
            AttackRoute route = sprint && AllowsRunAttack() && (shield == null || shield.AllowRunning)
                && Owner.Motor.Supported && Owner.Motor.Mode == LocomotionMode.Grounded
                ? AttackRoute.Run : AttackRoute.Normal;
            int index = 0;
            ulong source = 0;
            if (_current is DodgeAction dodge)
            {
                route = dodge.Request.Variant == DodgeVariant.QuickStep ? AttackRoute.Quickstep : AttackRoute.Roll;
                source = dodge.ExecutionId;
            }
            else if (_current is AttackAction attack && attack.Request.Kind == ActionRequestKind.Attack)
            {
                source = attack.ExecutionId;
                if (!attack.Definition.IsComboEnd)
                {
                    route = attack.Command.Route;
                    index = attack.Command.ComboIndex + 1;
                }
            }

            if (route == AttackRoute.Run && !AllowsRunAttack())
            {
                route = AttackRoute.Normal;
                index = 0;
            }

            var command = new AttackCommand(trainingOverride != null ? AttackRoute.Training : route, index, pressId, trainingOverride, target);
            TrySubmit(new ActionRequest(ActionRequestKind.Attack, DodgeVariant.None, ActionTypeFlags.Melee,
                breakHeavy ? ActionConfig.TrainingBreakHeavyPriority : ActionConfig.AttackPriority, direction, inputTime, source, command));
        }

        internal void SubmitBowAim(uint pressId, double inputTime, Vector3 direction)
        {
            if (Owner.Equipment?.Current.Right?.Id == ItemId.ShortBow && !(_current is BowAimAction))
            {
                SubmitBow(BowMode.Aim, pressId, inputTime, direction, 0);
            }
        }

        internal void SubmitOffhandAttack(double inputTime, Vector3 direction, Character target)
        {
            if (Owner.Combat.OffhandWeapon == null)
            {
                return;
            }

            int index = 0;
            ulong source = 0;
            if (_current is AttackAction attack && attack.Request.Kind == ActionRequestKind.OffhandAttack)
            {
                index = attack.Definition.IsComboEnd ? 0 : 1;
                source = attack.ExecutionId;
            }

            var attackCommand = new AttackCommand(AttackRoute.Offhand, index, 0, null, target);
            var stage4 = new Stage4ActionCommand(ItemId.Torch, Owner.Equipment.LoadoutVersion, 0, default);
            TrySubmit(new ActionRequest(ActionRequestKind.OffhandAttack, DodgeVariant.None, ActionTypeFlags.Melee,
                ActionConfig.AttackPriority, direction, inputTime, source, attackCommand, stage4));
        }

        internal void CancelStage4ForWorldShutdown()
        {
            if (_pending is ActionRequest request
                && request.Kind is ActionRequestKind.BowAim or ActionRequestKind.CastRune or ActionRequestKind.Interact
                    or ActionRequestKind.UseItem or ActionRequestKind.Climb)
            {
                ClearPendingRequest();
            }

            if (_current is BowAimAction or CastRuneAction or InteractAction or UseItemAction or ClimbAction)
            {
                CancelCurrent(ActionCancelReason.Reset);
            }
        }

        internal void CancelTorchHoldOnImpact()
        {
            if (_current is BlockAction block && block.IsTorch)
            {
                CancelCurrent(ActionCancelReason.Replaced);
            }
        }

        internal void ReleasePendingBlock()
        {
            if (_pending.HasValue && _pending.Value.Kind == ActionRequestKind.Block)
            {
                ClearPendingRequest();
            }
        }

        internal void ForceEnterHitReaction(in HitReactionRequest reaction)
        {
            if (!Owner.IsAlive || reaction.Kind == Reaction.None || reaction.Kind == Reaction.Death)
            {
                return;
            }

            if (_current is HitReactionAction && reaction.Source != null && _lastForced.Source == reaction.Source
                && _lastForced.SourceExecutionId == reaction.SourceExecutionId && _lastForced.SubDamageId == reaction.SubDamageId
                && _lastForced.Kind == reaction.Kind)
            {
                return;
            }

            _lastForced = reaction;
            ForceEnter(ActionRequestKind.HitReaction, reaction.Kind == Reaction.Block && Owner.Combat.ContinuousBlock, in reaction);
        }

        internal void ForceEnterDeath()
        {
            if (!Owner.IsAlive && !(_current is DeathAction) && !_terminalPresentation.Combat.DeathFinished)
            {
                ForceEnter(ActionRequestKind.Death, false, default);
            }
        }

        internal void Tick(float simDt)
        {
            if (Owner == null || Owner.GameplayPaused || (!Owner.IsAlive && !(_current is DeathAction)))
            {
                return;
            }

            _current?.ObserveControl();
            ExpirePending();
            if (simDt <= 0f)
            {
                return;
            }

            if (_returnFailureExecutionId != 0)
            {
                _returnFailureRemaining -= simDt;
                if (_returnFailureRemaining <= 0d)
                {
                    ClearReturnFailure();
                }
            }

            _terminalPresentation = default;
            bool started = Owner.IsAlive && TryStartPending();
            if (!started && _current != null && _current.CanInterruptByMovement(_current.Elapsed)
                && Owner.Controller != null && Owner.Controller.isActiveAndEnabled
                && Owner.Controller.CurrentInput.MoveAxis.magnitude > Owner.Movement.Config.SlowWalkInputThreshold)
            {
                CancelCurrent(ActionCancelReason.Movement);
            }

            _stepExecutionId = ActiveExecutionId;
            if (_current != null)
            {
                _stepStart = _current.Elapsed;
                float rate = Owner.IsAlive ? Owner.StatusTimeScale : 1f;
                _current.Advance(simDt * rate, simDt, rate);
            }

            _simClock += simDt;
        }

        internal void FinishMotionStep(float simDt)
        {
            if (simDt <= 0f || _current == null)
            {
                return;
            }

            if (_stepExecutionId != ActiveExecutionId)
            {
                if (Owner.IsAlive && _current is HitReactionAction)
                {
                    float rate = Owner.StatusTimeScale;
                    PrepareRecovery(simDt, _current.Elapsed, _current.Elapsed + simDt * rate, rate);
                }

                return;
            }

            _stepExecutionId = 0;
            PrepareRecovery(simDt, _stepStart, _current.Elapsed, _current.StepRate);
            bool lostGround = Owner.Motor.Mode == LocomotionMode.Airborne || Owner.Motor.IsSourceFalling;
            if (lostGround && _current is ClimbAction)
            {
                ClearPendingRequest();
                CancelCurrent(ActionCancelReason.LostGround);
                return;
            }

            if (lostGround && _current is CastRuneAction rune && rune.CanCancelReturn)
            {
                rune.TryCancelReturn();
            }
            else if (lostGround && (_current is AttackAction or ParryAction or BlockAction or BowAimAction or InteractAction or UseItemAction
                || _current is CastRuneAction { IsReturnFail: false, IsReturnSuccess: false }))
            {
                CancelCurrent(ActionCancelReason.LostGround);
                return;
            }

            bool landed = _landing.SourceExecutionId == ActiveExecutionId;
            if (_current.CanFinishMotionStep(landed))
            {
                bool resume = _current is HitReactionAction hit && hit.Kind == Reaction.Block
                    && Owner.Combat.ContinuousBlock && !_pending.HasValue;
                ActionRequest? returnDodge = _current is CastRuneAction { IsReturnFail: true } ? _returnDodge : null;
                ulong source = ActiveExecutionId;
                if (_current is ClimbAction && _pending.HasValue)
                {
                    _queuedAt = _simClock;
                }

                EndCurrent(null, resume, Mathf.Max(0f, _current.Elapsed - _stepStart));
                if (returnDodge is ActionRequest dodge)
                {
                    _pending = dodge;
                    _queuedAt = _simClock;
                }
                else if (resume)
                {
                    TrySubmit(ActionRequest.ResumeBlock(Owner.Rotation.Forward, Owner.Controller.CurrentInput.InputTime, source));
                }
            }
            else if (_current.Request.Variant != DodgeVariant.None
                && lostGround)
            {
                CancelCurrent(ActionCancelReason.LostGround);
            }
        }

        internal void CancelCurrent(ActionCancelReason reason)
        {
            _naturalSource = 0;
            if (_pending.HasValue && _pending.Value.SourceExecutionId != 0)
            {
                ClearPendingRequest();
            }

            EndCurrent(reason);
            if (reason == ActionCancelReason.Died || reason == ActionCancelReason.Reset || reason == ActionCancelReason.Teleport)
            {
                ClearPendingRequest();
                ClearReturnFailure();
                _terminalPresentation = default;
                _landing = default;
            }
        }

        internal ActionPresentationSnapshot GetPresentationSnapshot()
        {
            ActionPresentationSnapshot snapshot = _current?.Snapshot() ?? _terminalPresentation;
            if (_returnFailureExecutionId == 0)
            {
                return snapshot;
            }

            RpgPresentationSnapshot view = snapshot.Rpg.WithReturnFailure(_returnFailureExecutionId, (float)_returnFailureRemaining);
            return new ActionPresentationSnapshot(snapshot.ExecutionId, snapshot.Kind, snapshot.Variant, snapshot.Direction,
                snapshot.Elapsed, snapshot.IsActive, snapshot.Combat, view);
        }

        internal JumpLandingSnapshot GetLandingSnapshot() => _landing;

        internal bool HasDerivedWaiver(in ActionRequest request)
        {
            return Owner.Stamina != null && IsDerivedFromCurrent(in request) && _current.PaidStartup && Owner.Stamina.CurrentStamina <= 0f;
        }

        private void PrepareRecovery(float simDt, float start, float end, float rate)
        {
            if (Owner.Stats == null)
            {
                Owner.Stamina?.PrepareActionRecovery(_current, start, end);
            }
            else
            {
                Owner.Stamina?.PrepareActionRecovery(_current, start, end, rate, simDt);
            }
        }

        private bool TryCancelReturnWith(in ActionRequest request)
        {
            if (_current is not CastRuneAction { CanCancelReturn: true } rune)
            {
                return false;
            }

            bool repeated = request.Kind == ActionRequestKind.CastRune && request.Stage4.Rune?.Kind == RuneDefinition.RuneKind.Return;
            bool dodge = request.Kind == ActionRequestKind.Dodge && _definitions[(int)request.Kind].CanStart(in request);
            if (!repeated && !dodge)
            {
                return false;
            }

            ClearPendingRequest();
            _returnDodge = dodge ? ResolveDirection(in request) : null;
            return rune.TryCancelReturn();
        }

        private ActionRequest ResolveDirection(in ActionRequest request)
        {
            if (request.Variant == DodgeVariant.QuickStep && _definitions[(int)request.Kind] is DodgeAction dodge)
            {
                // 八向及近靶避正前在接纳时定向，排队期间切镜头或换靶不会重算。
                return new ActionRequest(request.Kind, request.Variant, request.Type, request.Priority,
                    dodge.ResolveQuickStep(request.Direction), request.InputTime, request.SourceExecutionId);
            }

            return request;
        }

        private void ExpirePending()
        {
            if (_pending.HasValue && ((_current is not ClimbAction && _simClock - _queuedAt >= _config.QueueTtl)
                || (_pending.Value.Kind == ActionRequestKind.FastRollFromQuickStep && !IsDerivedFromCurrent(_pending.Value))))
            {
                ClearPendingRequest();
            }
        }

        private bool MatchesWeight(in ActionRequest request)
        {
            if (request.Kind == ActionRequestKind.FastRollFromQuickStep)
            {
                return request.Variant == DodgeVariant.FastRoll && IsDerivedFromCurrent(in request);
            }

            if (request.Kind == ActionRequestKind.Attack && request.Attack.Route == AttackRoute.Run)
            {
                return AllowsRunAttack();
            }

            if (request.Kind != ActionRequestKind.Dodge)
            {
                return true;
            }

            return (Owner.WeightClass == WeightClass.Fast && request.Variant == DodgeVariant.QuickStep)
                || (Owner.WeightClass == WeightClass.Normal && request.Variant == DodgeVariant.NormalRoll)
                || (Owner.WeightClass == WeightClass.Heavy && request.Variant == DodgeVariant.FatRoll);
        }

        private bool IsDerivedFromCurrent(in ActionRequest request)
        {
            return request.Kind == ActionRequestKind.FastRollFromQuickStep && _dodgeConfig != null && _dodgeConfig.EnableQuickStepDoubleTapToRoll
                && (!(_current is DodgeAction dodge) || dodge.CanDerive(request.Direction, request.InputTime))
                && _current != null && _current.Request.Variant == DodgeVariant.QuickStep && Owner.WeightClass == WeightClass.Fast
                && request.SourceExecutionId == ActiveExecutionId && Owner.Motor.Mode == LocomotionMode.Grounded;
        }

        private bool CanReplace(in ActionRequest request)
        {
            return _current == null || _current.CanInterruptByAction(request.Type, _current.Elapsed) || IsDerivedFromCurrent(in request);
        }

        private bool TryStartPending()
        {
            if (!_pending.HasValue || !CanReplace(_pending.Value))
            {
                return false;
            }

            ActionRequest request = _pending.Value;
            ClearPendingRequest();
            CharacterAction next = _definitions[(int)request.Kind];
            if ((UsesLoadout(in request) && (_pendingLoadoutVersion != (Owner.Equipment?.LoadoutVersion ?? 0)
                || !MatchesLoadout(in request)))
                || (IsEquipmentRequest(request.Kind) && request.SourceExecutionId != 0
                && request.SourceExecutionId != ActiveExecutionId && request.SourceExecutionId != _naturalSource)
                || !MatchesWeight(in request) || !next.CanStart(in request, out float cost)
                || ((request.Kind is ActionRequestKind.Block or ActionRequestKind.Parry) && Owner.Combat.OffhandMustRelease))
            {
                return false;
            }

            float freeze = next.GetRecoveryFreeze(in request);
            bool waive = Owner.Stamina != null && HasDerivedWaiver(in request);
            bool paid = cost > 0f && Owner.Stamina != null && !Owner.Stamina.InfiniteStamina && !waive;
            ulong id = checked(_lastExecutionId + 1);
            if (!next.TryReserveStartup(in request, id))
            {
                return false;
            }

            EndCurrent(ActionCancelReason.Replaced, request.SkipWarmup);
            _naturalSource = 0;
            if (Owner.Stamina != null && !Owner.Stamina.TrySpendStartup(cost, freeze, id, waive))
            {
                next.ReleaseStartup(id);
                return false;
            }

            next.CommitStartup(id);

            _lastExecutionId = id;
            _current = next;
            next.StartExecution(in request, id, paid);
            if (next.ClearQueuedActionOnEnter)
            {
                ClearPendingRequest();
            }

            return true;
        }

        private bool CanAdmitCombat(in ActionRequest request)
        {
            if (request.SourceExecutionId != 0 && request.SourceExecutionId != ActiveExecutionId
                && !(request.SkipWarmup && request.SourceExecutionId == _naturalSource))
            {
                return false;
            }

            if (request.Kind == ActionRequestKind.Parry)
            {
                return Owner.Combat.Shield != null && !Owner.Combat.OffhandMustRelease && Owner.Combat.ParryCooldown <= 0f
                    && Owner.Stamina.CanStartCost(Owner.Stamina.ResolveActionCost(Owner.Combat.Config.ParryStartupCost, false));
            }

            if (request.Kind == ActionRequestKind.Block)
            {
                return Owner.Combat.OffhandHoldProfile != null && !Owner.Combat.OffhandMustRelease
                    && Owner.Controller.CurrentInput.Combat.BlockHeld;
            }

            if (request.Kind == ActionRequestKind.BowAim)
            {
                return request.Stage4.Mode != BowMode.None && Owner.Equipment?.Current.Right?.Id == ItemId.ShortBow
                    && (request.Stage4.Mode != BowMode.FollowUp
                        || (_current is BowAimAction bow && bow.CanQueueFollowUp(request.Stage4.PressId)));
            }

            WeaponDefinition weapon = request.Kind == ActionRequestKind.OffhandAttack ? Owner.Combat.OffhandWeapon : Owner.Combat.Weapon;
            return weapon != null
                && (request.Attack.TrainingOverride != null || weapon.GetAttack(request.Attack.Route, request.Attack.ComboIndex) != null)
                && Owner.Stamina.CanStartCost(Owner.Stamina.ResolveActionCost(weapon.BaseAttackStaminaCost, true));
        }

        private void SubmitBowAttack(uint pressId, double inputTime, Vector3 direction)
        {
            if (_current is BowAimAction bow)
            {
                if (bow.CanQueueFollowUp(pressId))
                {
                    SubmitBow(BowMode.FollowUp, pressId, inputTime, direction, bow.ExecutionId);
                }

                return;
            }

            SubmitBow(BowMode.Quickshot, pressId, inputTime, direction, 0);
        }

        private void SubmitBow(BowMode mode, uint pressId, double inputTime, Vector3 direction, ulong source)
        {
            var command = new Stage4ActionCommand(ItemId.ShortBow, Owner.Equipment.LoadoutVersion, pressId, mode);
            TrySubmit(new ActionRequest(ActionRequestKind.BowAim, DodgeVariant.None, ActionTypeFlags.Ranged,
                ActionConfig.BowAimPriority, direction, inputTime, source, default, command));
        }

        private bool MatchesLoadout(in ActionRequest request)
        {
            return request.Stage4.LoadoutVersion == 0 || request.Stage4.LoadoutVersion == (Owner.Equipment?.LoadoutVersion ?? 0);
        }

        private bool AllowsRunAttack() => Owner.Equipment == null || Owner.WeightClass != WeightClass.Encumbered;

        private static bool IsEquipmentRequest(ActionRequestKind kind)
        {
            return kind is ActionRequestKind.Attack or ActionRequestKind.Block or ActionRequestKind.Parry
                or ActionRequestKind.OffhandAttack or ActionRequestKind.BowAim;
        }

        private static bool UsesLoadout(in ActionRequest request)
        {
            return IsEquipmentRequest(request.Kind) || (request.Kind == ActionRequestKind.CastRune && request.Stage4.LoadoutVersion != 0);
        }

        private void ForceEnter(ActionRequestKind kind, bool keepShield, in HitReactionRequest reaction)
        {
            if (kind == ActionRequestKind.Death)
            {
                ClearReturnFailure();
            }
            else if (_current is CastRuneAction { CanCancelReturn: true } rune)
            {
                _returnFailureExecutionId = rune.ExecutionId;
                _returnFailureRemaining = CastRuneAction.ReturnFailDuration;
            }

            _naturalSource = 0;
            ClearPendingRequest();
            EndCurrent(kind == ActionRequestKind.Death ? ActionCancelReason.Died : ActionCancelReason.Replaced,
                keepShield, Owner.Simulation != null ? Owner.Simulation.StepSeconds(Owner) : 0f);
            _landing = default;
            _terminalPresentation = default;
            Owner.Movement.BeginFrameIntent();
            Owner.Rotation.BeginFrameIntent();
            _current = _definitions[(int)kind];
            if (_current is HitReactionAction hit)
            {
                hit.Configure(in reaction);
            }

            var request = new ActionRequest(kind, DodgeVariant.None, ActionTypeFlags.None, 0, Owner.Rotation.Forward, _simClock, 0);
            _current.StartExecution(in request, checked(++_lastExecutionId), false);
        }

        private void EndCurrent(ActionCancelReason? reason, bool keepShield = false, float cooldownSkip = 0f)
        {
            CharacterAction ending = _current;
            _current = null;
            _returnDodge = null;
            _stepExecutionId = 0;
            if (ending != null)
            {
                _naturalSource = !reason.HasValue ? ending.ExecutionId : 0;
                if (!keepShield && (ending is BlockAction || ending is HitReactionAction))
                {
                    Owner.Combat.EndShieldHold();
                }

                if (ending is ParryAction)
                {
                    Owner.Combat.StartParryCooldown(cooldownSkip);
                }

                _terminalPresentation = ending.Snapshot(false);
                ending.Finish(reason);
            }
        }

        private void ClearReturnFailure()
        {
            _returnFailureExecutionId = 0;
            _returnFailureRemaining = 0d;
        }

        private void OnLanded(LandingSample sample)
        {
            ulong source = Owner.Motor.JumpEpisodeExecutionId;
            if (source != 0)
            {
                _landing = new JumpLandingSnapshot(++_lastLandingId, source, sample, Owner.Motor.PlanarActualVelocity.magnitude,
                    _jumpConfig.FastJumpFallReactionHeight);
            }
        }
    }
}
