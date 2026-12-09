using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Stats;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterStaminaComponent : CharacterComponentBase
    {
        [Header("耐力配置")]
        [SerializeField] private StaminaConfig _config;

        private float _recoveryMultiplier = 1f;

        private float _generalFreeze;

        private float _actionFreeze;

        private ulong _freezeExecutionId;

        private bool _runButtonHeld;

        private bool? _combatOverride;

        private ulong _stepExecutionId;

        private float _actionStepSeconds;

        private float _remainingActionFreeze;

        private float _weightedRecoverySeconds;

        private bool _releaseAtStepEnd;

        private float _lastNotifiedStamina;

        private float _lastNotifiedMax;

        private float _effectiveMaxStamina;

        public event Action<float, float> StaminaChanged;

        public float CurrentStamina { get; private set; }

        public float MaxStamina => Owner?.Stats != null ? _effectiveMaxStamina : _config.MaxStamina;

        public bool DisableRun { get; private set; }

        public bool IsInCombat => _combatOverride ?? (Owner?.Targeting != null && Owner.Targeting.HasHostileTarget);

        internal bool InfiniteStamina { get; private set; }

        internal StaminaConfig Config => _config;

        internal float RecoveryMultiplier => _recoveryMultiplier;

        internal float GeneralFreeze => _generalFreeze;

        internal float ActionFreeze => _actionFreeze;

        protected override void OnInitialize()
        {
            ResetComponent();
        }

        public override void ResetComponent()
        {
            if (_config == null)
            {
                return;
            }

            ReconcileStatLimits();
            RestoreFullStamina();
            if (Owner == null || (!Owner.ResettingResources && Owner.Stats == null))
            {
                PublishCurrent();
            }
        }

        public void SetInfiniteStamina(bool enabled)
        {
            InfiniteStamina = enabled;
            UpdateRunLatch();
        }

        public void SetCombatOverride(bool? inCombat)
        {
            _combatOverride = inCombat;
        }

        internal void PublishCurrent() => NotifyStaminaChanged(true);

        internal void PublishStatChanges() => NotifyStaminaChanged();

        internal void RestoreForRest()
        {
            RestoreFullStamina();
            PublishCurrent();
        }

        internal void ReconcileStatLimits()
        {
            if (Owner?.Stats is CharacterStatsComponent stats)
            {
                _effectiveMaxStamina = Mathf.Max(0f, stats.GetStat(StatType.MaxStamina) * stats.GetStat(StatType.StaminaCap));
                CurrentStamina = Mathf.Min(CurrentStamina, _effectiveMaxStamina);
                UpdateRunLatch();
            }
        }

        internal float ResolveActionCost(float cost, bool attack)
        {
            return Owner.Stats?.GetStat(attack ? StatType.AttackStaminaCost : StatType.ActionStaminaCost, cost) ?? cost;
        }

        internal void ApplyWeightClass(float recoveryMultiplier)
        {
            _recoveryMultiplier = recoveryMultiplier;
        }

        internal void SetRunButtonHeld(bool held)
        {
            _runButtonHeld = held;
            UpdateRunLatch();
        }

        internal bool CanStartCost(float cost)
        {
            return cost == 0f || (cost > 0f && (InfiniteStamina || CurrentStamina > 0f));
        }

        internal bool TrySpendStartup(float cost, float freezeSeconds, ulong executionId, bool permitDerivedWaiver)
        {
            if (executionId == 0 || !(cost >= 0f) || (!CanStartCost(cost) && !permitDerivedWaiver))
            {
                return false;
            }

            if (cost == 0f || InfiniteStamina)
            {
                return true;
            }

            float freeze = freezeSeconds < 0f ? _config.DefaultRecoveryFreeze : freezeSeconds;
            if (!permitDerivedWaiver || CurrentStamina > 0f)
            {
                freeze = Mathf.Max(freeze, Spend(cost));
            }

            if (_freezeExecutionId != executionId)
            {
                ReleaseActionFreeze(_freezeExecutionId);
            }

            _freezeExecutionId = executionId;
            _actionFreeze = Mathf.Max(_actionFreeze, freeze);
            NotifyStaminaChanged();
            return true;
        }

        internal float SpendBlockImpact(float cost)
        {
            if (cost > 0f && float.IsFinite(cost) && !InfiniteStamina)
            {
                FreezeRecovery(Spend(cost));
                NotifyStaminaChanged();
            }

            return CurrentStamina;
        }

        internal void FreezeRecovery(float seconds)
        {
            if (float.IsFinite(seconds))
            {
                _generalFreeze = Mathf.Max(_generalFreeze, seconds);
            }
        }

        internal void ReleaseActionFreeze(ulong executionId)
        {
            if (executionId == 0 || executionId != _freezeExecutionId)
            {
                return;
            }

            if (_stepExecutionId == executionId)
            {
                _releaseAtStepEnd = true;
                return;
            }

            TransferFreeze();
        }

        internal void PrepareActionRecovery(CharacterAction action, float start, float end)
        {
            BeginActionRecovery(action, end - start);
            float general = _generalFreeze;
            var modifier = action as IStaminaRecoveryModifyingAction;
            while (start < end)
            {
                float next = modifier == null ? end : action.NextRecoveryBoundary(start, end);
                AccumulateRecovery(next - start, modifier?.GetStaminaRecoveryMultiplier(start) ?? 1f, ref general);
                start = next;
            }
        }

        internal void PrepareActionRecovery(CharacterAction action, float start, float end, float actionRate, float simDt)
        {
            BeginActionRecovery(action, simDt);
            double actionDt = (double)simDt * actionRate;
            float general = _generalFreeze;
            float remaining = simDt;
            var modifier = action as IStaminaRecoveryModifyingAction;
            while (remaining > 0f)
            {
                float boundary = modifier == null ? end : action.NextRecoveryBoundary(start, end);
                bool split = boundary > start && boundary < end && actionDt > 0d;
                // 游标端点可能舍入为同一 float。最后一段接收完整的真实步长余量。
                float seconds = split ? Mathf.Clamp((float)(((double)boundary - start) / actionDt * simDt), 0f, remaining)
                    : remaining;
                AccumulateRecovery(seconds, modifier?.GetStaminaRecoveryMultiplier(start) ?? 1f, ref general);
                remaining -= seconds;
                start = boundary;
            }
        }

        internal void Tick(float simDt)
        {
            if (simDt <= 0f)
            {
                return;
            }

            CharacterMotorComponent motor = Owner.Motor;
            CharacterStatsComponent stats = Owner.Stats;
            float runCost = stats?.GetStat(StatType.RunStaminaCost) ?? _config.RunCostPerSecond;
            bool running = Owner.Movement.IsOrdinarySprintStep;
            bool charged = !InfiniteStamina && runCost > 0f
                && (!_config.FreeRunOutOfCombat || IsInCombat) && running
                && PassesRunDisplacementGate(Owner.Combat != null ? motor.LastOrdinaryDisplacement : motor.LastDisplacement,
                    motor.LastStepSeconds, _config.RunDisplacementGate);
            if (charged)
            {
                _generalFreeze = Mathf.Max(_generalFreeze, Spend(runCost * simDt));
            }

            float seconds = _weightedRecoverySeconds;
            if (_stepExecutionId != 0)
            {
                _generalFreeze = Mathf.Max(0f, _generalFreeze - _actionStepSeconds);
                _actionFreeze = _remainingActionFreeze;
                if (_releaseAtStepEnd)
                {
                    TransferFreeze();
                }
            }

            float remaining = Mathf.Max(0f, simDt - _actionStepSeconds);
            seconds += Mathf.Max(0f, remaining - Mathf.Max(_generalFreeze, _actionFreeze));
            _generalFreeze = Mathf.Max(0f, _generalFreeze - remaining);
            _actionFreeze = Mathf.Max(0f, _actionFreeze - remaining);
            if (!charged)
            {
                float recovery = stats?.GetStat(StatType.StaminaRegen) ?? _config.BaseRecoveryPerSecond;
                if (running && stats != null)
                {
                    recovery *= stats.GetStat(StatType.RunSPRecoveryMulti);
                }

                CurrentStamina = Mathf.Min(MaxStamina, CurrentStamina + recovery * _recoveryMultiplier * seconds);
            }

            ClearStep();
            UpdateRunLatch();
            NotifyStaminaChanged();
        }

        internal static bool PassesRunDisplacementGate(Vector3 displacement, float simDt, float gate)
        {
            return simDt > 1e-5f && displacement.sqrMagnitude / simDt > gate;
        }

        private float Spend(float cost)
        {
            CurrentStamina -= cost;
            if (!_config.AllowNegativeStamina)
            {
                CurrentStamina = Mathf.Max(0f, CurrentStamina);
            }

            UpdateRunLatch();
            return CurrentStamina <= 0f ? Mathf.Lerp(_config.MinimalNoSPPunishmentSeconds,
                _config.MaximalNoSPPunishmentSeconds, Mathf.Clamp01(-CurrentStamina / Mathf.Max(1e-5f, MaxStamina))) : 0f;
        }

        private void RestoreFullStamina()
        {
            CurrentStamina = MaxStamina;
            _generalFreeze = 0f;
            _actionFreeze = 0f;
            _freezeExecutionId = 0;
            _runButtonHeld = false;
            DisableRun = false;
            ClearStep();
        }

        private void NotifyStaminaChanged(bool reset = false)
        {
            float maximum = MaxStamina;
            if (reset || CurrentStamina != _lastNotifiedStamina || maximum != _lastNotifiedMax)
            {
                _lastNotifiedStamina = CurrentStamina;
                _lastNotifiedMax = maximum;
                StaminaChanged?.Invoke(CurrentStamina, maximum);
            }
        }

        private void UpdateRunLatch()
        {
            if (!_runButtonHeld || InfiniteStamina || CurrentStamina > _config.RunUnlockStamina)
            {
                DisableRun = false;
            }
            else if (CurrentStamina <= 0f)
            {
                DisableRun = true;
            }
        }

        private void BeginActionRecovery(CharacterAction action, float seconds)
        {
            _stepExecutionId = action.ExecutionId;
            _actionStepSeconds = seconds;
            _remainingActionFreeze = _actionFreeze;
            _weightedRecoverySeconds = 0f;
        }

        private void AccumulateRecovery(float seconds, float multiplier, ref float general)
        {
            if (multiplier > 0f)
            {
                _weightedRecoverySeconds += multiplier * Mathf.Max(0f, seconds - Mathf.Max(general, _remainingActionFreeze));
                _remainingActionFreeze = Mathf.Max(0f, _remainingActionFreeze - seconds);
            }

            general = Mathf.Max(0f, general - seconds);
        }

        private void TransferFreeze()
        {
            _generalFreeze = Mathf.Max(_generalFreeze, _actionFreeze);
            _freezeExecutionId = 0;
            _actionFreeze = 0f;
        }

        private void ClearStep()
        {
            _stepExecutionId = 0;
            _actionStepSeconds = 0f;
            _remainingActionFreeze = 0f;
            _weightedRecoverySeconds = 0f;
            _releaseAtStepEnd = false;
        }
    }
}
