using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Stats;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterHealthComponent : CharacterComponentBase
    {
        private const int RallyFrequency = 60;

        private const int RallyFirstDecayStep = 241;

        private const int RallyEndStep = 360;

        [Header("生命模板")]
        [SerializeField] private HealthConfig _config;

        [Header("角色实例覆盖")]
        [SerializeField] private bool _overrideMaxHP;

        [SerializeField] private float _maxHP = 100f;

        [SerializeField] private bool _overrideBodyArmor;

        [SerializeField] private float _bodyArmor;

        private bool _trainingLimitPending;

        private float? _nextTrainingLimit;

        private float _effectiveMaxHP;

        private double _rallyAmount;

        private double _rallyTime;

        private int _rallySteps;

        public event Action<float, float> HealthChanged;

        public event Action Died;

        public event Action<float> RallyChanged;

        public float CurrentHP { get; private set; }

        public float MaxHP => Owner?.Stats != null ? _effectiveMaxHP : BaseMaxHP;

        public float BodyArmor => Owner?.Stats?.GetStat(StatType.PhysicalArmor) ?? BaseBodyArmor;

        public float RallyAmount => (float)_rallyAmount;

        public double RallyTime => _rallyTime;

        internal int RallySteps => _rallySteps;

        internal bool FrozenShatter { get; private set; }

        internal float BaseMaxHP => _overrideMaxHP ? _maxHP : _config.MaxHP;

        internal float BaseBodyArmor => _overrideBodyArmor ? _bodyArmor : _config.BodyArmor;

        internal bool HasValidConfig => (_config != null ? _config.IsValid() : _overrideMaxHP && _overrideBodyArmor)
            && CombatConfig.Positive(BaseMaxHP) && ActionConfig.IsNonNegative(BaseBodyArmor);

        protected override void OnInitialize()
        {
            ResetComponent();
        }

        public override void ResetComponent()
        {
            FrozenShatter = false;
            ClearRally();
            if (_trainingLimitPending)
            {
                _overrideMaxHP = _nextTrainingLimit.HasValue;
                _maxHP = _nextTrainingLimit.GetValueOrDefault();
                _trainingLimitPending = false;
                Owner?.Stats?.MarkDirty();
            }

            if (!HasValidConfig)
            {
                return;
            }

            ReconcileStatLimits();
            CurrentHP = MaxHP;
            if (Owner == null || (!Owner.ResettingResources && Owner.Stats == null))
            {
                PublishCurrent();
            }
        }

        internal void StageTrainingLimit(float? maxHP)
        {
            _nextTrainingLimit = maxHP;
            _trainingLimitPending = true;
        }

        internal void ReconcileStatLimits()
        {
            if (Owner?.Stats is CharacterStatsComponent stats)
            {
                _effectiveMaxHP = Mathf.Max(1f, stats.GetStat(StatType.MaxHealth) * stats.GetStat(StatType.HealthCap));
                CurrentHP = Mathf.Min(CurrentHP, _effectiveMaxHP);
            }
        }

        internal void PublishCurrent() => HealthChanged?.Invoke(CurrentHP, MaxHP);

        internal void PublishRally() => RallyChanged?.Invoke(RallyAmount);

        internal float Heal(float amount)
        {
            if (!(amount > 0f) || !float.IsFinite(amount) || !Owner.IsAlive || CurrentHP <= 0f)
            {
                return 0f;
            }

            Owner.Stats?.RebuildIfDirty();
            float before = CurrentHP;
            CurrentHP = Mathf.Min(MaxHP, before + amount);
            float healed = CurrentHP - before;
            if (healed > 0f)
            {
                PublishCurrent();
            }

            return healed;
        }

        internal void RestoreForRest()
        {
            CurrentHP = MaxHP;
            PublishCurrent();
        }

        internal float ApplyDamage(float amount) => ApplyDamage(amount, false);

        internal float ApplyDamage(float amount, bool shatterOnLethal)
        {
            if (!(amount > 0f) || float.IsInfinity(amount) || CurrentHP <= 0f)
            {
                return 0f;
            }

            float before = CurrentHP;
            CurrentHP = Mathf.Max(0f, before - amount);
            float spent = before - CurrentHP;
            if (spent > 0f)
            {
                bool died = CurrentHP == 0f;
                if (died)
                {
                    FrozenShatter = shatterOnLethal;
                }

                HealthChanged?.Invoke(CurrentHP, MaxHP);
                if (died)
                {
                    Died?.Invoke();
                }
            }

            return spent;
        }

        internal void ApplyRallyFromImpact(float amountTaken)
        {
            if (Owner.Stats != null)
            {
                SetRally((double)Owner.Stats.GetStat(StatType.HealthRally) * amountTaken);
            }
        }

        internal float RecoverRally(float amountTaken)
        {
            CharacterStatsComponent stats = Owner.Stats;
            if (!Owner.IsAlive || _rallyAmount <= 0d || !(amountTaken > 0f) || stats == null || stats.ExpectedDamage <= 0f)
            {
                return 0f;
            }

            double candidate = Math.Min(_rallyAmount, (double)amountTaken * stats.ExpectedHealth / stats.ExpectedDamage * 0.04d);
            float recovery = stats.GetStat(StatType.Healing, (float)candidate);
            float healed = Heal(recovery);
            SetRally(Math.Max(0d, _rallyAmount - recovery));
            return healed;
        }

        internal void TickRally(float simDt) => TickRally((double)simDt);

        internal void TickRally(double simDt)
        {
            if (!(simDt > 0d) || _rallyAmount <= 0d)
            {
                return;
            }

            _rallyTime += simDt;
            double steps = Math.Floor((_rallyTime + 1e-7d) * RallyFrequency);
            if (steps >= RallyEndStep)
            {
                ClearRally();
                return;
            }

            double oldAmount = _rallyAmount;
            int next = (int)steps;
            for (int k = Math.Max(_rallySteps + 1, RallyFirstDecayStep); k <= next; k++)
            {
                double time = (double)k / RallyFrequency;
                double fraction = time <= 5d ? 0.2d * (time - 4d) : 0.2d + 0.8d * (time - 5d);
                _rallyAmount *= 1d - fraction;
            }

            _rallySteps = next;
            PublishRallyChange(oldAmount);
        }

        internal void TickRecovery(float simDt)
        {
            if (simDt > 0f && Owner.Stats != null)
            {
                TickRecovery(simDt, ReadRecoveryRate());
            }
        }

        internal void TickRecovery(float simDt, float rate)
        {
            if (rate > 0f)
            {
                Heal(rate * simDt);
            }
            else if (rate < 0f)
            {
                ApplyDamage(-rate * simDt);
            }
        }

        internal float ReadRecoveryRate()
        {
            CharacterStatsComponent stats = Owner.Stats;
            float regen = stats.GetStat(StatType.HealthRegen);
            float healing = regen > 0f ? stats.GetStat(StatType.Healing, regen) : 0f;
            return healing - Mathf.Max(0f, stats.GetStat(StatType.HealthDrain));
        }

        internal void ClearRally() => SetRally(0d);

        private void SetRally(double amount)
        {
            double oldAmount = _rallyAmount;
            _rallyAmount = amount;
            _rallyTime = 0d;
            _rallySteps = 0;
            PublishRallyChange(oldAmount);
        }

        private void PublishRallyChange(double oldAmount)
        {
            if ((float)oldAmount != RallyAmount && Owner?.ResettingResources != true)
            {
                PublishRally();
            }
        }
    }
}
