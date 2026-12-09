using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Stats;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterFocusComponent : CharacterComponentBase
    {
        private const float ParryReward = 50f;

        private uint _parryGeneration;

        private ulong _lastParryExecutionId;

        public event Action<float, float> FocusChanged;

        public float CurrentFocus { get; private set; }

        public float MaxFocus { get; private set; }

        protected override void OnInitialize()
        {
            ReconcileStatLimits();
        }

        protected override void OnBindEvents()
        {
            Owner.Combat.ParrySucceeded += HandleParry;
        }

        protected override void OnUnbindEvents()
        {
            Owner.Combat.ParrySucceeded -= HandleParry;
        }

        public override void ResetComponent()
        {
            CurrentFocus = 0f;
            _parryGeneration = 0;
            _lastParryExecutionId = 0;
            ReconcileStatLimits();
        }

        public bool CanSpend(float amount)
        {
            if (!(amount >= 0f) || !float.IsFinite(amount))
            {
                return false;
            }

            Owner.Stats.RebuildIfDirty();
            return CurrentFocus >= amount;
        }

        internal bool TrySpend(float amount)
        {
            if (!CanSpend(amount))
            {
                return false;
            }

            ChangeFocus(-amount);
            return true;
        }

        internal float AddFocus(float amount)
        {
            if (!(amount > 0f) || !float.IsFinite(amount))
            {
                return 0f;
            }

            Owner.Stats.RebuildIfDirty();
            return ChangeFocus(amount);
        }

        internal void Tick(float simDt)
        {
            if (simDt > 0f)
            {
                Tick(simDt, ReadRecoveryRate());
            }
        }

        internal void Tick(float simDt, float rate) => ChangeFocus(rate * simDt);

        internal float ReadRecoveryRate() => Owner.Stats.GetStat(StatType.FocusRegen) - Owner.Stats.GetStat(StatType.FocusDrain);

        internal void ReconcileStatLimits()
        {
            float max = Owner.Stats.EffectiveMaxFocus;
            if (max != MaxFocus)
            {
                MaxFocus = max;
                CurrentFocus = Mathf.Min(CurrentFocus, max);
                PublishChange();
            }
        }

        internal void PublishCurrent() => FocusChanged?.Invoke(CurrentFocus, MaxFocus);

        private float ChangeFocus(float delta)
        {
            float before = CurrentFocus;
            CurrentFocus = Mathf.Clamp(before + delta, 0f, MaxFocus);
            float change = CurrentFocus - before;
            if (change != 0f)
            {
                PublishChange();
            }

            return change;
        }

        private void PublishChange()
        {
            if (Owner.IsInitialized && !Owner.ResettingResources)
            {
                PublishCurrent();
            }
        }

        private void HandleParry(ParrySucceededEvent parry)
        {
            if (parry.Defender != Owner || !Owner.IsAlive)
            {
                return;
            }

            uint generation = Owner.LifeGeneration;
            // 防御快照只发布当前执行号，同一生命内的执行号单调递增。
            if (_parryGeneration == generation && parry.ExecutionId <= _lastParryExecutionId)
            {
                return;
            }

            _parryGeneration = generation;
            _lastParryExecutionId = parry.ExecutionId;
            AddFocus(ParryReward);
        }
    }
}
