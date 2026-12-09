using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Core;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.Items;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game
{
    public sealed class DamageSystem
    {
        private const int MaxCascadeTargets = 4;

        private const float CascadeSightHeight = 0.9f;

        private readonly CombatConfig _config;

        private readonly DamageRequest[] _queue;

        private readonly CharacterCombatComponent[] _recipients;

        private readonly CascadeCandidate[] _cascadeTargets = new CascadeCandidate[MaxCascadeTargets];

        private int _head;

        private int _count;

        private int _recipientCount;

        private bool _flushing;

        private bool _aborted;

        private ulong _frame;

        internal int PendingCount => _count;

        internal int ProcessedCount { get; private set; }

        internal int PrimaryCount { get; private set; }

        internal int AbortCount { get; private set; }

        internal DamageResult LastResult { get; private set; }

        internal DamageSystem(CombatConfig config)
        {
            _config = config;
            _queue = new DamageRequest[config.QueueCapacity];
            _recipients = new CharacterCombatComponent[config.MaxCharacters];
        }

        internal void BeginFrame(ulong frame)
        {
            _frame = frame;
            _aborted = false;
            ProcessedCount = 0;
            PrimaryCount = 0;
        }

        internal bool Enqueue(in DamageRequest request)
        {
            if (_aborted || request.Target == null || !float.IsFinite(request.SampleTime)
                || (request.Attacker == null && request.Delivery == DamageDelivery.Legacy))
            {
                return false;
            }

            if (_count == _queue.Length || (_flushing && request.Kind == DamageRequest.PayloadKind.Primary))
            {
                AbortBatch(request.ActionExecutionId, request.ParentSequence);
                return false;
            }

            _queue[(_head + _count) % _queue.Length] = request;
            _count++;
            return true;
        }

        internal bool EnqueueStatus(in DamageRequest request) => IsStatus(in request) && Enqueue(in request);

        internal bool EnqueuePeriodic(Character target, in DamageRequest origin, float sampleTime, float damage)
        {
            return EnqueueStatus(CreateStatusHit(target, in origin, DamageSchool.Heat, DamageDelivery.Periodic,
                DamageFlags.Continuous, DamageRequest.PayloadKind.Primary, sampleTime, damage, -1));
        }

        internal void EnqueueCascade(Character center, in DamageRequest origin, DamageSchool school, float radius, float fraction)
        {
            Character source = origin.Attacker;
            if (source == null || !IsValidSource(source, in origin) || !center.IsAlive || _aborted)
            {
                return;
            }

            int count = FindCascadeTargets(center, source, radius);
            int parent = _flushing ? ProcessedCount - 1 : -1;
            for (int i = 0; i < count; i++)
            {
                Character target = _cascadeTargets[i].Target;
                float expectedHealth = target.Stats?.ExpectedHealth ?? target.Health.BaseMaxHP;
                if (!EnqueueStatus(CreateStatusHit(target, in origin, school, DamageDelivery.Cascade,
                    DamageFlags.SpecialAttack, DamageRequest.PayloadKind.StatusCascade, origin.SampleTime, fraction * expectedHealth, parent)))
                {
                    break;
                }
            }

            Array.Clear(_cascadeTargets, 0, count);
        }

        internal void FlushQueue()
        {
            if (_flushing || _aborted)
            {
                return;
            }

            _flushing = true;
            try
            {
                SortPrimary();
                while (_count > 0)
                {
                    DamageRequest request = _queue[_head];
                    if (ProcessedCount >= _config.FlushLimit)
                    {
                        AbortBatch(request.ActionExecutionId, request.ParentSequence);
                        break;
                    }

                    _queue[_head] = default;
                    _head = (_head + 1) % _queue.Length;
                    _count--;
                    ProcessedCount++;
                    if (request.Kind == DamageRequest.PayloadKind.Primary)
                    {
                        PrimaryCount++;
                    }

                    Resolve(in request);
                }

                for (int i = 0; i < _recipientCount; i++)
                {
                    _recipients[i].CommitReaction();
                }
            }
            finally
            {
                Clear();
                _flushing = false;
            }
        }

        internal void AbortBatch(ulong executionId, int parent)
        {
            if (!_aborted)
            {
                AbortCount++;
                Debug.LogError($"战斗预算溢出，帧 {_frame}，执行号 {executionId}，父序 {parent}。");
            }

            _aborted = true;
            Clear();
        }

        internal void Clear()
        {
            while (_count > 0)
            {
                _queue[_head] = default;
                _head = (_head + 1) % _queue.Length;
                _count--;
            }

            _head = 0;
            for (int i = 0; i < _recipientCount; i++)
            {
                _recipients[i].DiscardReaction();
                _recipients[i] = null;
            }

            _recipientCount = 0;
        }

        internal static HitDirection GetHitDirection(Vector3 travelDir, Vector3 victimForward, Vector3 victimRight)
        {
            travelDir.y = victimForward.y = victimRight.y = 0f;
            if (travelDir.sqrMagnitude == 0f)
            {
                travelDir = -victimForward;
            }

            float f = Vector3.Dot(travelDir, victimForward.normalized);
            float r = Vector3.Dot(travelDir, victimRight.normalized);
            if (Mathf.Abs(r) > Mathf.Abs(f))
            {
                return r < 0f ? HitDirection.Right : HitDirection.Left;
            }

            return f >= 0f ? HitDirection.Back : HitDirection.Front;
        }

        internal static int ReactionPriority(Reaction reaction)
        {
            switch (reaction)
            {
                case Reaction.Death:
                    return 8;
                case Reaction.Parried:
                    return 7;
                case Reaction.FailedParry:
                    return 6;
                case Reaction.Stagger:
                    return 5;
                case Reaction.Knockdown:
                    return 4;
                case Reaction.BrokenBlock:
                    return 3;
                case Reaction.Block:
                    return 2;
                case Reaction.None:
                    return 0;
                default:
                    return 1;
            }
        }

        private void SortPrimary()
        {
            for (int i = 1; i < _count; i++)
            {
                DamageRequest value = _queue[i];
                int j = i;
                while (j > 0 && Compare(in value, in _queue[j - 1]) < 0)
                {
                    _queue[j] = _queue[j - 1];
                    j--;
                }

                _queue[j] = value;
            }
        }

        private static int Compare(in DamageRequest a, in DamageRequest b)
        {
            int order = a.SampleTime.CompareTo(b.SampleTime);
            if (order == 0)
            {
                order = (a.Attacker?.StableId ?? 0).CompareTo(b.Attacker?.StableId ?? 0);
            }

            if (order == 0)
            {
                order = a.ActionExecutionId.CompareTo(b.ActionExecutionId);
            }

            if (order == 0)
            {
                order = a.SubDamageId.CompareTo(b.SubDamageId);
            }

            if (order == 0 && (a.Kind == DamageRequest.PayloadKind.StatusCascade || b.Kind == DamageRequest.PayloadKind.StatusCascade))
            {
                return (int)a.Kind - (int)b.Kind;
            }

            return order != 0 ? order : a.Target.StableId.CompareTo(b.Target.StableId);
        }

        private void Resolve(in DamageRequest hit)
        {
            Character source = hit.Attacker;
            Character target = hit.Target;
            bool status = IsStatus(in hit);
            if (!target.IsAlive || target.Combat == null || target.LifeGeneration != hit.TargetGeneration
                || target.Simulation == null || target.Simulation.Damage != this
                || (source == null ? hit.Delivery == DamageDelivery.Legacy : !IsValidSource(source, in hit)))
            {
                return;
            }

            DefenseSnapshot defense = target.Simulation.Defense(target);
            if (status)
            {
                ResolveStatus(in hit, in defense);
                return;
            }

            Vector3 travel = hit.Delivery is DamageDelivery.Arrow or DamageDelivery.Explosion
                ? hit.TravelDirection : hit.TargetFoot - hit.AttackerFoot;
            travel.y = 0f;
            if (travel.sqrMagnitude == 0f)
            {
                travel = new Vector3(hit.TravelDirection.x, 0f, hit.TravelDirection.z);
            }

            travel = travel.sqrMagnitude > 0f ? travel.normalized : -defense.Forward;
            if (hit.Kind != DamageRequest.PayloadKind.Primary)
            {
                ResolveImpact(in hit, in defense, travel, false, false);
                return;
            }

            if (defense.IsInvincible)
            {
                RecordFeedback(in hit, DamageResult.Outcome.Invulnerable);
                return;
            }

            bool attempt = defense.ActiveKind == ActionRequestKind.Parry && defense.Phase == Phase.Attempt;
            bool window = attempt && _config.IsParryWindowOpen(defense.ActionTime);
            if (source != null && window && hit.Parryable && hit.Delivery is not (DamageDelivery.Arrow or DamageDelivery.Explosion)
                && InArc(defense.Forward, travel, _config.ParryFullAngle))
            {
                if (target.Actions.ActiveAction is ParryAction parry && parry.TryEnterSuccess(defense.ParryExecutionId))
                {
                    target.Combat.AwardParry(source, defense.ParryExecutionId);
                }

                RecordFeedback(in hit, DamageResult.Outcome.Parried);
                Derive(in hit, DamageRequest.PayloadKind.ParryStagger, travel, 0f, _config.ParryBonusStagger);
                Hitstop(in hit, _config.ParryHitstop);
                return;
            }

            bool blocked = hit.Delivery != DamageDelivery.Explosion && defense.IsBlocking && defense.Shield != null
                && InArc(defense.Forward, travel, defense.Shield.BlockFullAngle);
            ResolveImpact(in hit, in defense, travel, blocked, attempt && !window);
        }

        private static bool IsStatus(in DamageRequest hit) => hit.Delivery is DamageDelivery.Periodic or DamageDelivery.Cascade;

        private static bool IsValidSource(Character source, in DamageRequest hit)
        {
            return source.Combat != null && source.Combat.IsHostile(hit.Target)
                && source.LifeGeneration == hit.AttackerGeneration && source.Simulation == hit.Target.Simulation;
        }

        private void ResolveStatus(in DamageRequest hit, in DefenseSnapshot defense)
        {
            Character target = hit.Target;
            bool shatter = !target.IsBoss && target.StatusEffects?.IsActive(DamageBuildupType.Frost) == true;
            float hpSpent = target.Health.ApplyDamage(EvaluateDamage(in hit, in defense, RawDamage(in hit), false, false), shatter);
            if (!defense.IsInvincible)
            {
                ApplyImpactRally(in hit, hpSpent);
            }

            SettleAttacker(in hit, DamageResult.Outcome.Hit, hpSpent);
            LastResult = new DamageResult(ProcessedCount - 1, hit.Target, DamageResult.Outcome.Hit, hpSpent, 0f, 0f, 0f,
                false, false, false, !target.IsAlive, default, hit.School, hit.Flags, 0f, target.Health.FrozenShatter);
        }

        private void ResolveImpact(in DamageRequest hit, in DefenseSnapshot defense, Vector3 travel, bool blocked, bool failedParry)
        {
            Character target = hit.Target;
            bool primary = hit.Kind == DamageRequest.PayloadKind.Primary;
            CharacterStatusEffectComponent status = primary ? target.StatusEffects : null;
            var before = (Burn: status?.IsActive(DamageBuildupType.Burn) == true,
                Frost: status?.IsActive(DamageBuildupType.Frost) == true, Infection: status?.IsActive(DamageBuildupType.Infection) == true);
            float staggerTaken = Mathf.Max(0f, target.Stats?.GetStat(StatType.StaggerTaken) ?? 1f);
            float spSpent = SettleBlock(in hit, in defense, blocked, out bool broken);
            float raw = primary ? RawDamage(in hit) : 0f;
            float hpSpent = primary ? target.Health.ApplyDamage(EvaluateDamage(in hit, in defense, raw, blocked, true),
                before.Frost && !target.IsBoss) : 0f;
            float buildup = 0f;
            if (primary)
            {
                ApplyImpactRally(in hit, hpSpent);
                if (target.IsAlive && status != null && hpSpent > 0f)
                {
                    buildup = ApplyElementalEffects(in hit, status, before, blocked, raw);
                }

                SettleAttacker(in hit, blocked ? DamageResult.Outcome.Blocked : DamageResult.Outcome.Hit, hpSpent);
            }

            CharacterCombatComponent combat = target.Combat;
            EvaluatePoise(in hit, in defense, combat, staggerTaken, out float i, out float s);

            bool stagger = s > 0f && combat.Stagger + s >= combat.MaxStagger;
            bool interrupt = s > 0f && !stagger && hit.Kind != DamageRequest.PayloadKind.ParryStagger
                && combat.Interruption + i >= combat.MaxInterruption;
            int level = PoiseConfig.ClampPoiseLevelValue(hit.PoiseDamage);
            Reaction kind = SelectReaction(in hit, failedParry, stagger, interrupt, blocked, broken, level);
            HitReactionRequest reaction = MakeReaction(in hit, in defense, travel, kind, level, blocked);
            DamageResult.Outcome outcome = blocked ? DamageResult.Outcome.Blocked : DamageResult.Outcome.Hit;
            if (!primary)
            {
                outcome = hit.Kind == DamageRequest.PayloadKind.ParryStagger ? DamageResult.Outcome.Parried
                    : kind == Reaction.Recoiled ? DamageResult.Outcome.Recoiled : DamageResult.Outcome.Hit;
            }

            LastResult = new DamageResult(ProcessedCount - 1, target, outcome, hpSpent, spSpent, i, s, interrupt,
                stagger, broken, !target.IsAlive, reaction, hit.School, hit.Flags, buildup, target.Health.FrozenShatter);
            if (target.IsAlive)
            {
                Remember(combat);
                combat.ApplyResult(LastResult);
                if (blocked && !broken && hit.Delivery != DamageDelivery.Arrow)
                {
                    Derive(in hit, DamageRequest.PayloadKind.BlockRecoil, travel, defense.Shield.PoiseDamageOnBlock, 0f);
                }
            }

            float stop = hit.Kind == DamageRequest.PayloadKind.ParryStagger ? _config.ParryHitstop
                : stagger ? _config.HeavyHitstop : blocked || !primary ? _config.BlockHitstop
                : hit.IsCharged ? _config.HeavyHitstop : _config.LightHitstop;
            Hitstop(in hit, stop);
        }

        private float ApplyElementalEffects(in DamageRequest hit, CharacterStatusEffectComponent status,
            (bool Burn, bool Frost, bool Infection) before, bool blocked, float raw)
        {
            bool continuous = (hit.Flags & DamageFlags.Continuous) != 0;
            bool direct = !continuous && hit.Delivery is DamageDelivery.Melee or DamageDelivery.WeaponRune
                or DamageDelivery.Arrow or DamageDelivery.Explosion;
            if (before.Burn && hit.School == DamageSchool.Electric && !continuous)
            {
                status.ClearBuildup(DamageBuildupType.Burn);
                EnqueueCascade(hit.Target, in hit, DamageSchool.Heat, 2f, 0.06f);
            }
            else if (before.Frost && hit.School is DamageSchool.Physical or DamageSchool.Bleed)
            {
                status.ClearBuildup(DamageBuildupType.Frost);
                EnqueueCascade(hit.Target, in hit, DamageSchool.Cold, 4f, 0.05f);
            }
            else if (before.Infection && hit.School == DamageSchool.Heat && direct)
            {
                status.ApplyInfectionFlammable();
            }

            if (blocked || !direct)
            {
                return 0f;
            }

            int type = hit.School switch
            {
                DamageSchool.Heat => (int)DamageBuildupType.Burn,
                DamageSchool.Cold => (int)DamageBuildupType.Frost,
                DamageSchool.Electric => (int)DamageBuildupType.Shock,
                DamageSchool.Plague => (int)DamageBuildupType.Infection,
                _ => -1
            };
            if (type < 0)
            {
                return 0f;
            }

            float resistance = hit.Target.Stats.GetStat((StatType)((int)StatType.BurnBuildupResistance + type));
            float amount = Mathf.Max(0f, raw * hit.Strike.BuildupMultiplier * (1f - resistance));
            return status.ApplyBuildup((DamageBuildupType)type, amount, in hit);
        }

        private static void ApplyImpactRally(in DamageRequest hit, float hpSpent)
        {
            if (hit.Kind is DamageRequest.PayloadKind.Primary or DamageRequest.PayloadKind.StatusCascade
                && hit.Attacker != null && hit.Target.IsAlive)
            {
                hit.Target.Health.ApplyRallyFromImpact(hpSpent);
            }
        }

        private static void SettleAttacker(in DamageRequest hit, DamageResult.Outcome outcome, float hpSpent)
        {
            Character attacker = hit.Attacker;
            if (outcome != DamageResult.Outcome.Hit || hpSpent <= 0f || attacker == null || !attacker.IsAlive
                || attacker.LifeGeneration != hit.AttackerGeneration || !attacker.Combat.IsHostile(hit.Target))
            {
                return;
            }

            attacker.Health?.RecoverRally(hpSpent);
            GrantHitFocus(in hit);
        }

        private float EvaluateDamage(in DamageRequest hit, in DefenseSnapshot defense, float raw, bool blocked, bool floor)
        {
            if (hit.Delivery == DamageDelivery.Legacy)
            {
                return _config.EvaluateDamage(hit.WeaponBaseDamage, hit.MoveCompoundingMod, defense.BodyArmor,
                    blocked, defense.ShieldArmor);
            }

            _config.GetArmorPenetration(1, out float flat, out float percent);
            float schoolResistance = hit.School == DamageSchool.None ? 0f
                : _config.EvaluateArmorResistance(CombatConfig.EffectiveArmor(SchoolArmor(in hit, defense.BodyArmor), flat, percent));
            float shieldResistance = blocked
                ? Mathf.Clamp01(_config.EvaluateArmorResistance(CombatConfig.EffectiveArmor(defense.ShieldArmor, flat, percent)) + 0.20f)
                : 0f;
            float value = raw * (1f - schoolResistance) * (1f - shieldResistance) * TakenMultiplier(in hit);
            return floor && value > 0f ? Mathf.Max(1f, value) : value;
        }

        private static float RawDamage(in DamageRequest hit) =>
            RawDamage(hit.WeaponBaseDamage, hit.MoveCompoundingMod, hit.Strike);

        internal static float RawDamage(float baseDamage, float moveMultiplier, in RpgStrikeSnapshot strike)
        {
            return Mathf.Max(0f, (baseDamage + strike.DamageFlat) * strike.AdditiveMultiplier
                * strike.CompoundingMultiplier * (1f + moveMultiplier));
        }

        private static float SchoolArmor(in DamageRequest hit, float bodyArmor)
        {
            StatType type = hit.School switch
            {
                DamageSchool.Heat => StatType.FireArmor,
                DamageSchool.Cold => StatType.IceArmor,
                DamageSchool.Electric => StatType.LightningArmor,
                DamageSchool.Plague => StatType.PlagueArmor,
                _ => StatType.PhysicalArmor
            };
            return hit.Target.Stats?.GetStat(type) ?? bodyArmor;
        }

        private static float TakenMultiplier(in DamageRequest hit)
        {
            StatType type = hit.School switch
            {
                DamageSchool.Physical => StatType.PhysicalDamageTaken,
                DamageSchool.Bleed => StatType.BleedDamageTaken,
                DamageSchool.Heat => StatType.FireDamageTaken,
                DamageSchool.Cold => StatType.IceDamageTaken,
                DamageSchool.Electric => StatType.LightningDamageTaken,
                DamageSchool.Plague => StatType.PlagueDamageTaken,
                _ => StatType.DamageTaken
            };
            return Mathf.Max(0f, hit.Target.Stats?.GetStat(type) ?? 1f);
        }

        private static void GrantHitFocus(in DamageRequest hit)
        {
            Character attacker = hit.Attacker;
            if (hit.Delivery == DamageDelivery.Legacy || hit.Target.Faction != Faction.Enemy
                || attacker.Focus == null || attacker.Stats == null
                || ((hit.Flags & (DamageFlags.Continuous | DamageFlags.SpecialAttack)) != 0
                    && (hit.Flags & DamageFlags.EnforceFocusGain) == 0))
            {
                return;
            }

            CharacterStatsComponent stats = attacker.Stats;
            attacker.Focus.AddFocus(stats.GetStat(StatType.FocusGain, stats.GetStat(StatType.FocusGainOnHit, hit.Strike.FocusOnHitBase)));
        }

        private float SettleBlock(in DamageRequest hit, in DefenseSnapshot defense, bool blocked, out bool broken)
        {
            Character target = hit.Target;
            float cost = blocked ? _config.GetBlockImpactCost(hit.PoiseDamage, defense.Shield.ShieldBlockStaminaMultiplier) : 0f;
            float before = target.Stamina.CurrentStamina;
            float spent = blocked ? before - target.Stamina.SpendBlockImpact(cost) : 0f;
            broken = blocked && (hit.BreaksBlock || (cost > 0f && !target.Stamina.InfiniteStamina && target.Stamina.CurrentStamina <= 0f));
            if (broken)
            {
                target.Combat.EndShieldHold();
                target.Stamina.FreezeRecovery(defense.Shield.BrokenBlockDuration);
            }

            return spent;
        }

        private static void EvaluatePoise(in DamageRequest hit, in DefenseSnapshot defense, CharacterCombatComponent combat,
            float staggerTaken, out float i, out float s)
        {
            i = 0f;
            s = 0f;
            if (hit.Target.IsAlive)
            {
                float totalDefense = defense.PoiseDefense + defense.ActivePowerArmour;
                if (hit.Kind == DamageRequest.PayloadKind.ParryStagger)
                {
                    s = hit.ExtraStagger * (1f - CombatConfig.EvaluateCurve(combat.Poise.StaggerResistanceCurve, totalDefense));
                }
                else
                {
                    combat.Poise.EvaluatePoise(hit.PoiseDamage, totalDefense, hit.ExtraStagger, out i, out s);
                }

                i *= staggerTaken;
                s *= staggerTaken;
            }
        }

        private static Reaction SelectReaction(in DamageRequest hit, bool failed, bool stagger, bool interrupt,
            bool blocked, bool broken, int level)
        {
            if (!hit.Target.IsAlive)
            {
                return Reaction.Death;
            }

            if (hit.Kind == DamageRequest.PayloadKind.ParryStagger || failed)
            {
                return failed ? Reaction.FailedParry : Reaction.Parried;
            }

            if (stagger || hit.Knockdown)
            {
                return stagger ? Reaction.Stagger : Reaction.Knockdown;
            }

            if (blocked)
            {
                return broken ? Reaction.BrokenBlock : Reaction.Block;
            }

            if (!interrupt || level == 0)
            {
                return Reaction.None;
            }

            if (hit.Kind == DamageRequest.PayloadKind.BlockRecoil)
            {
                return Reaction.Recoiled;
            }

            return level >= 2 ? (Reaction)((int)Reaction.Light + level - 2) : Reaction.None;
        }

        private HitReactionRequest MakeReaction(in DamageRequest hit, in DefenseSnapshot defense, Vector3 travel,
            Reaction kind, int level, bool blocked)
        {
            CharacterCombatComponent c = hit.Target.Combat;
            float duration = 0f;
            float kick = _config.BaseKickDistance * hit.KickbackMulti * (blocked ? _config.BlockingEntityKickbackScale : 1f);
            switch (kind)
            {
                case Reaction.Parried:
                    duration = c.ReactionWeapon.ParriedDuration;
                    kick = _config.ParriedDistance;
                    break;
                case Reaction.Recoiled:
                    duration = c.ReactionWeapon.RecoiledDuration;
                    kick = _config.RecoilDistance;
                    break;
                case Reaction.FailedParry:
                    duration = _config.FailedParryDuration;
                    break;
                case Reaction.Stagger:
                    duration = c.Poise.StaggerDuration;
                    break;
                case Reaction.Knockdown:
                    duration = c.Poise.KnockdownDuration;
                    break;
                case Reaction.Block:
                    duration = defense.Shield.GetBlockReactionDuration(level);
                    break;
                case Reaction.BrokenBlock:
                    duration = defense.Shield.BrokenBlockDuration;
                    break;
                case Reaction.Death:
                    duration = c.Death.DeathDuration;
                    break;
                default:
                    duration = c.Poise.GetPoiseReactionDuration(level);
                    break;
            }

            HitDirection direction = GetHitDirection(travel, defense.Forward, Vector3.Cross(Vector3.up, defense.Forward));
            return new HitReactionRequest(kind, direction, travel, level, kick, hit.KnockUpSpeed, duration,
                hit.Attacker, hit.ActionExecutionId, hit.SubDamageId);
        }

        private void Derive(in DamageRequest parent, DamageRequest.PayloadKind kind, Vector3 direction, float p, float extra)
        {
            if (parent.Attacker == null)
            {
                return;
            }

            Enqueue(new DamageRequest(parent.Target, parent.Attacker, parent.TargetGeneration, parent.AttackerGeneration,
                parent.ActionExecutionId, parent.SubDamageId, parent.SampleTime, -direction, parent.TargetFoot, parent.AttackerFoot,
                0f, 0f, p, extra, 0f, false, false, false, 0f, false, kind, ProcessedCount - 1));
        }

        private static bool InArc(Vector3 forward, Vector3 travel, float fullAngle)
        {
            return Vector3.Dot(forward, -travel) >= Mathf.Cos(fullAngle * 0.5f * Mathf.Deg2Rad);
        }

        private void Remember(CharacterCombatComponent recipient)
        {
            for (int i = 0; i < _recipientCount; i++)
            {
                if (_recipients[i] == recipient)
                {
                    return;
                }
            }

            _recipients[_recipientCount++] = recipient;
        }

        private void RecordFeedback(in DamageRequest hit, DamageResult.Outcome outcome)
        {
            LastResult = new DamageResult(ProcessedCount - 1, hit.Target, outcome, 0f, 0f, 0f, 0f,
                false, false, false, false, default, hit.School, hit.Flags, 0f, false);
        }

        private static void Hitstop(in DamageRequest hit, float seconds)
        {
            if (hit.Attacker != null && hit.Attacker.IsAlive)
            {
                hit.Attacker.TriggerHitstop(seconds);
            }

            if (hit.Target.IsAlive)
            {
                hit.Target.TriggerHitstop(seconds);
            }
        }

        private int FindCascadeTargets(Character center, Character source, float radius)
        {
            int count = 0;
            Vector3 foot = center.Motor.FootPosition;
            Vector3 sightOrigin = foot + Vector3.up * CascadeSightHeight;
            float radiusSquared = radius * radius;
            foreach (Character target in center.Simulation.ActiveCharacters)
            {
                if (!target.IsAlive || target.Combat == null || !source.Combat.IsHostile(target))
                {
                    continue;
                }

                Vector3 targetFoot = target.Motor.FootPosition;
                float distanceSquared = (targetFoot - foot).sqrMagnitude;
                if (distanceSquared > radiusSquared || (distanceSquared > 0f && Physics.Linecast(sightOrigin,
                    targetFoot + Vector3.up * CascadeSightHeight, _config.StaticMask, QueryTriggerInteraction.Ignore)))
                {
                    continue;
                }

                int index = count;
                while (index > 0 && _cascadeTargets[index - 1].ComesAfter(distanceSquared, target.StableId))
                {
                    index--;
                }

                if (index < MaxCascadeTargets)
                {
                    count = Math.Min(count + 1, MaxCascadeTargets);
                    Array.Copy(_cascadeTargets, index, _cascadeTargets, index + 1, count - index - 1);
                    _cascadeTargets[index] = new CascadeCandidate(target, distanceSquared);
                }
            }

            return count;
        }

        private static DamageRequest CreateStatusHit(Character target, in DamageRequest origin, DamageSchool school,
            DamageDelivery delivery, DamageFlags flags, DamageRequest.PayloadKind kind, float sampleTime, float damage, int parent)
        {
            var strike = new RpgStrikeSnapshot(ItemId.None, school, delivery, flags, 0f, 1f, 1f, 1f, 0f, 1f);
            return new DamageRequest(origin.Attacker, target, origin.AttackerGeneration, target.LifeGeneration,
                origin.ActionExecutionId, origin.SubDamageId, sampleTime, origin.TravelDirection, origin.AttackerFoot,
                target.Motor.FootPosition, damage, 0f, 0f, 0f, 0f, false, false, false, 0f, false, kind, parent, in strike);
        }

        private readonly struct CascadeCandidate
        {
            private readonly float _distanceSquared;

            internal CascadeCandidate(Character target, float distanceSquared)
            {
                Target = target;
                _distanceSquared = distanceSquared;
            }

            internal Character Target { get; }

            internal bool ComesAfter(float distanceSquared, int stableId)
            {
                return _distanceSquared > distanceSquared || (_distanceSquared == distanceSquared && Target.StableId > stableId);
            }
        }
    }
}
