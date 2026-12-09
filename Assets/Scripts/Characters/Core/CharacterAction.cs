using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Movement;
using Game.Characters.Presentation;

namespace Game.Characters.Core
{
    public abstract class CharacterAction
    {
        private const ActionTypeFlags AttackTypes = ActionTypeFlags.Melee | ActionTypeFlags.Ranged
            | ActionTypeFlags.Special | ActionTypeFlags.MeleeMiss;

        public bool IsActive { get; private set; }

        public float Elapsed { get; private set; }

        public ActionTypeFlags ActionType => Request.Type;

        protected internal Character Owner { get; }

        internal ulong ExecutionId { get; private set; }

        internal ActionRequest Request { get; private set; }

        internal bool PaidStartup { get; private set; }

        internal bool AtEnd => Elapsed >= Duration;

        internal float StepRate { get; private set; } = 1f;

        protected float RealStepSeconds { get; private set; }

        protected Vector3 Direction { get; set; }

        protected abstract float Duration { get; }

        protected virtual ReadOnlySpan<ActionConfig.Window> Windows => default;

        protected virtual bool UseProceduralInterrupts => false;

        protected virtual bool IsComboEnd => false;

        protected virtual float FirstActiveTime => -1f;

        protected virtual float LastActiveTime => -1f;

        protected virtual float RecoveryTimeOffset => 0f;

        protected float StepEndTime { get; set; }

        public virtual bool ClearQueuedActionOnEnter => false;

        private ActionConfig Config => Owner.Actions.Config;

        private bool HasProceduralRecovery => UseProceduralInterrupts && (ActionType & AttackTypes) != 0
            && FirstActiveTime >= 0f && LastActiveTime >= FirstActiveTime;

        private float RecoveryStart => LastActiveTime + RecoveryTimeOffset;

        private float RecoveryLength => Mathf.Max(0f, Duration - RecoveryStart);

        private float MovementRecovery => IsComboEnd ? Config.ComboEndInterruptByMovementRecoveryPercentage
            : Config.AttackInterruptByMovementRecoveryPercentage;

        protected CharacterAction(Character owner)
        {
            Owner = owner;
        }

        public virtual bool AllowsActionQueueing(float actionTime)
        {
            if (InWindow(10, actionTime))
            {
                return true;
            }

            if (!HasProceduralRecovery)
            {
                return false;
            }

            float adjustment = IsComboEnd ? RecoveryLength * (Config.ComboEndInterruptByActionRecoveryPercentage
                - Config.AttackInterruptByActionRecoveryPercentage) : 0f;
            float start = GetActionQueueingStartTime() - RecoveryLength * Config.InputQueueingOffsetRecoveryPercentage + adjustment;
            return actionTime >= Mathf.Clamp(start, 0f, Duration) && actionTime < Duration;
        }

        public virtual bool CanInterruptByAction(ActionTypeFlags incomingType, float actionTime)
        {
            if (InWindow(2, actionTime) || InWindow(4, actionTime, incomingType))
            {
                return true;
            }

            if (!HasProceduralRecovery)
            {
                return false;
            }

            bool attack = (incomingType & AttackTypes) != 0;
            float threshold = attack ? Config.AttackInterruptByAttackRecoveryPercentage : Config.AttackInterruptByActionRecoveryPercentage;
            if (IsComboEnd)
            {
                threshold = attack ? Config.ComboEndInterruptByAttackRecoveryPercentage : Config.ComboEndInterruptByActionRecoveryPercentage;
            }

            return RecoveryProgress(actionTime) >= threshold;
        }

        public bool CanInterruptByMovement(float actionTime)
        {
            return InWindow(2, actionTime) || (HasProceduralRecovery && RecoveryProgress(actionTime) >= MovementRecovery);
        }

        public bool IsInvincibleAt(float actionTime)
        {
            return InWindow(7, actionTime);
        }

        internal virtual bool InWindow(int id, float time, ActionTypeFlags incoming = ActionTypeFlags.All)
        {
            foreach (ActionConfig.Window window in Windows)
            {
                if (window.Id == id && window.Contains(time) && (id != 4 || (window.Mask & incoming) != 0))
                {
                    return true;
                }
            }

            return false;
        }

        internal bool CanStart(in ActionRequest request) => CanStart(in request, out _);

        internal bool CanStart(in ActionRequest request, out float cost)
        {
            cost = 0f;
            Vector3 direction = request.Direction;
            float planarSquared = direction.x * direction.x + direction.z * direction.z;
            if (!(planarSquared > 1e-8f) || float.IsInfinity(planarSquared) || !Owner.IsAlive
                || !AllowsMode(Owner.Motor.Mode) || !MeetsStartConditions(in request))
            {
                return false;
            }

            float baseCost = GetStartupCost(in request);
            var stamina = Owner.Stamina;
            bool usesAttackCost = request.Kind is ActionRequestKind.Attack or ActionRequestKind.OffhandAttack;
            cost = request.Kind is not (ActionRequestKind.BowAim or ActionRequestKind.CastRune or ActionRequestKind.Interact)
                && stamina != null ? stamina.ResolveActionCost(baseCost, usesAttackCost) : baseCost;
            return cost == 0f || (stamina != null
                && (stamina.CanStartCost(cost) || Owner.Actions.HasDerivedWaiver(in request)));
        }

        internal virtual bool TryReserveStartup(in ActionRequest request, ulong executionId) => executionId != 0;

        internal virtual void CommitStartup(ulong executionId)
        {
            // 仅有额外资源预留的动作消费启动令牌。
        }

        internal virtual void ReleaseStartup(ulong executionId)
        {
            // 未提交的预留由对应动作归还。
        }

        internal void StartExecution(in ActionRequest request, ulong executionId, bool paid)
        {
            Request = request;
            ExecutionId = executionId;
            PaidStartup = paid;
            Direction = new Vector3(request.Direction.x, 0f, request.Direction.z).normalized;
            Elapsed = 0f;
            StepEndTime = 0f;
            IsActive = true;
            OnStart(in request);
        }

        internal void Advance(float simDt) => Advance(simDt, simDt, 1f);

        internal void Advance(float actionDt, float realSimDt, float actionRate)
        {
            RealStepSeconds = realSimDt;
            StepRate = actionRate;
            PrepareStep(actionDt);
            StepEndTime = Mathf.Min(Elapsed + actionDt, Duration);
            Tick(actionDt);
            Elapsed = StepEndTime;
        }

        internal void Finish(ActionCancelReason? reason)
        {
            if (!IsActive)
            {
                return;
            }

            IsActive = false;
            if (reason.HasValue)
            {
                OnCancel(reason.Value);
            }
            else
            {
                OnEnd();
            }

            Owner.Motor?.StopJumpDrive(ExecutionId);
            Owner.Stamina?.ReleaseActionFreeze(ExecutionId);
            PaidStartup = false;
            Direction = Vector3.zero;
            Request = default;
            ExecutionId = 0;
        }

        internal virtual CombatPresentationSnapshot CombatPresentation => default;

        internal virtual RpgPresentationSnapshot RpgPresentation => default;

        internal virtual void ObserveControl()
        {
            // 普通动作只在正步读取控制，持盾与 Windup 还需锁存停帧中的释放。
        }

        internal ActionPresentationSnapshot Snapshot(bool active = true)
        {
            return new ActionPresentationSnapshot(ExecutionId, Request.Kind, Request.Variant, Direction, Elapsed, active && IsActive, CombatPresentation, RpgPresentation);
        }

        internal virtual bool CanFinishMotionStep(bool landed)
        {
            return AtEnd || landed;
        }

        internal virtual float NextRecoveryBoundary(float time, float end)
        {
            foreach (ActionConfig.Window window in Windows)
            {
                end = EarlierBoundary(time, end, window.Start);
                end = EarlierBoundary(time, end, window.End);
            }

            if (HasProceduralRecovery)
            {
                end = EarlierBoundary(time, end, RecoveryStart + RecoveryLength * MovementRecovery);
            }

            return end;
        }

        public virtual float GetStartupCost(in ActionRequest request) => 0f;

        public virtual float GetRecoveryFreeze(in ActionRequest request) => -1f;

        protected virtual bool AllowsMode(LocomotionMode mode) => mode == LocomotionMode.Grounded;

        protected virtual bool MeetsStartConditions(in ActionRequest request) => true;

        protected abstract void OnStart(in ActionRequest request);

        protected virtual void PrepareStep(float simDt)
        {
            // 固定时轴无需预处理，跨段动作可在时长封顶前提交本步的相变。
        }

        protected abstract void Tick(float simDt);

        protected virtual void OnEnd()
        {
        }

        protected virtual void OnCancel(ActionCancelReason reason)
        {
        }

        protected float GetActionQueueingStartTime()
        {
            return (FirstActiveTime + RecoveryStart) * 0.5f;
        }

        private float RecoveryProgress(float time)
        {
            if (time < RecoveryStart)
            {
                return -1f;
            }

            return RecoveryLength == 0f ? 0f : Mathf.Clamp01((time - RecoveryStart) / RecoveryLength);
        }

        private static float EarlierBoundary(float time, float end, float boundary)
        {
            return boundary > time && boundary < end ? boundary : end;
        }
    }
}
