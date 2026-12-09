using System;
using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public sealed class CombatConfig : ScriptableObject
    {
        internal const float DefaultOffhandHoldThreshold = 0.20f;

        [Header("伤害与护甲")]
        [SerializeField] private float _baseBlockCost = 5f;

        [SerializeField] private float _baseShieldResistance = 0.20f;

        [SerializeField] private Vector2[] _armorResistanceCurve =
        {
            new Vector2(0f, 0f),
            new Vector2(50f, 0.2f),
            new Vector2(200f, 0.5f),
            new Vector2(400f, 0.7f)
        };

        [SerializeField] private float _attackRecoveryFreeze = 0.50f;

        [Header("弹反与副手输入")]
        [SerializeField] private ParryTimingMode _parryMode = ParryTimingMode.Procedural;

        [SerializeField] private Vector2 _proceduralParryWindow = new Vector2(0.100f, 0.300f);

        [SerializeField] private Vector2 _id13ParryWindow = new Vector2(0.083f, 0.250f);

        [SerializeField] private float _parryFullAngle = 120f;

        [SerializeField] private float _offhandHoldThreshold = DefaultOffhandHoldThreshold;

        [SerializeField] private float _parryStartupCost = 15f;

        [SerializeField] private float _parryCooldown = 0.10f;

        [SerializeField] private float _baseFocusReward = 50f;

        [SerializeField] private float _parryBonusStagger = 25f;

        [SerializeField] private float _failedParryDuration = 41945f / 65536f;

        [Header("攻击朝向")]
        [SerializeField] private float _maxRTTM = 20f;

        [SerializeField] private float _rTTMScale = 1f;

        [SerializeField] private float _runMaxRTTM = 2f;

        [SerializeField] private float _runRTTMScale = 0.30f;

        [SerializeField] private float _baseTurnSpeed = 360f;

        [SerializeField] private float _turnWindowLength = 0.50f;

        [SerializeField] private float _turnEndLead = 0.02f;

        [SerializeField] private float _windupTurnLimit = 0.20f;

        [Header("双侧局部顿帧（秒）")]
        [SerializeField] private float _lightHitstop = 0.04f;

        [SerializeField] private float _heavyHitstop = 0.08f;

        [SerializeField] private float _blockHitstop = 0.06f;

        [SerializeField] private float _parryHitstop = 0.10f;

        [Header("击退与软推挤")]
        [SerializeField] private float _baseKickDistance = 0.60f;

        [SerializeField] private float _kickDuration = 0.20f;

        [SerializeField] private float _blockingEntityKickbackScale = 0.85f;

        [SerializeField] private float _recoilDistance = 0.30f;

        [SerializeField] private float _parriedDistance = 0.60f;

        [SerializeField] private float _separationRadius = 0.40f;

        [SerializeField] private float _maxSeparationSpeed = 1.20f;

        [SerializeField] private bool _passInvincibleDodges = true;

        [SerializeField] private bool _passCorpses = true;

        [Header("查询与场景预算")]
        [SerializeField] private LayerMask _staticMask = (1 << 8) | (1 << 9);

        [SerializeField] private int _maxCharacters = 16;

        [SerializeField] private int _maxHurtboxesPerCharacter = 2;

        [SerializeField] private int _maxTracks = 2;

        [SerializeField] private int _queryCapacity = 64;

        [SerializeField] private int _hitKeyCapacity = 32;

        [SerializeField] private int _queueCapacity = 512;

        [SerializeField] private int _flushLimit = 1024;

        [SerializeField] private float _hudVisibleDistance = 15f;

        public float BaseBlockCost => _baseBlockCost;

        public float BaseShieldResistance => _baseShieldResistance;

        public ReadOnlySpan<Vector2> ArmorResistanceCurve => _armorResistanceCurve;

        public float AttackRecoveryFreeze => _attackRecoveryFreeze;

        public ParryTimingMode ParryMode => _parryMode;

        public Vector2 ProceduralParryWindow => _proceduralParryWindow;

        public Vector2 Id13ParryWindow => _id13ParryWindow;

        public float ParryFullAngle => _parryFullAngle;

        public float OffhandHoldThreshold => _offhandHoldThreshold;

        public float ParryStartupCost => _parryStartupCost;

        public float ParryCooldown => _parryCooldown;

        public float BaseFocusReward => _baseFocusReward;

        public float ParryBonusStagger => _parryBonusStagger;

        public float FailedParryDuration => _failedParryDuration;

        public float MaxRTTM => _maxRTTM;

        public float RTTMScale => _rTTMScale;

        public float RunMaxRTTM => _runMaxRTTM;

        public float RunRTTMScale => _runRTTMScale;

        public float BaseTurnSpeed => _baseTurnSpeed;

        public float TurnWindowLength => _turnWindowLength;

        public float TurnEndLead => _turnEndLead;

        public float WindupTurnLimit => _windupTurnLimit;

        public float LightHitstop => _lightHitstop;

        public float HeavyHitstop => _heavyHitstop;

        public float BlockHitstop => _blockHitstop;

        public float ParryHitstop => _parryHitstop;

        public float BaseKickDistance => _baseKickDistance;

        public float KickDuration => _kickDuration;

        public float BlockingEntityKickbackScale => _blockingEntityKickbackScale;

        public float RecoilDistance => _recoilDistance;

        public float ParriedDistance => _parriedDistance;

        public float SeparationRadius => _separationRadius;

        public float MaxSeparationSpeed => _maxSeparationSpeed;

        public bool PassInvincibleDodges => _passInvincibleDodges;

        public bool PassCorpses => _passCorpses;

        public LayerMask StaticMask => _staticMask;

        public int MaxCharacters => _maxCharacters;

        public int MaxHurtboxesPerCharacter => _maxHurtboxesPerCharacter;

        public int MaxTracks => _maxTracks;

        public int QueryCapacity => _queryCapacity;

        public int HitKeyCapacity => _hitKeyCapacity;

        public int QueueCapacity => _queueCapacity;

        public int FlushLimit => _flushLimit;

        public float HudVisibleDistance => _hudVisibleDistance;

        public int HurtboxMask
        {
            get
            {
                int layer = LayerMask.NameToLayer("Hurtbox");
                return layer >= 0 ? 1 << layer : 0;
            }
        }

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("战斗配置的数值、曲线、弹反窗或查询预算无效。", this);
            }
        }

        public bool IsValid()
        {
            return ActionConfig.IsNonNegative(BaseBlockCost) && ActionConfig.IsUnit(BaseShieldResistance)
                && ValidCurve(ArmorResistanceCurve, true) && ActionConfig.IsNonNegative(AttackRecoveryFreeze)
                && (ParryMode == ParryTimingMode.Procedural || ParryMode == ParryTimingMode.Id13)
                && ValidWindow(ProceduralParryWindow) && ValidWindow(Id13ParryWindow)
                && ParryFullAngle > 0f && ParryFullAngle <= 360f && Positive(OffhandHoldThreshold)
                && ActionConfig.IsNonNegative(ParryStartupCost) && ActionConfig.IsNonNegative(ParryCooldown)
                && ActionConfig.IsNonNegative(BaseFocusReward) && ActionConfig.IsNonNegative(ParryBonusStagger)
                && Positive(FailedParryDuration) && ActionConfig.IsNonNegative(MaxRTTM) && ActionConfig.IsNonNegative(RTTMScale)
                && ActionConfig.IsNonNegative(RunMaxRTTM) && ActionConfig.IsNonNegative(RunRTTMScale)
                && Positive(BaseTurnSpeed) && Positive(TurnWindowLength) && ActionConfig.IsNonNegative(TurnEndLead)
                && ActionConfig.IsNonNegative(WindupTurnLimit) && ActionConfig.IsNonNegative(LightHitstop)
                && ActionConfig.IsNonNegative(HeavyHitstop) && ActionConfig.IsNonNegative(BlockHitstop)
                && ActionConfig.IsNonNegative(ParryHitstop) && ActionConfig.IsNonNegative(BaseKickDistance)
                && Positive(KickDuration) && ActionConfig.IsNonNegative(BlockingEntityKickbackScale)
                && ActionConfig.IsNonNegative(RecoilDistance) && ActionConfig.IsNonNegative(ParriedDistance)
                && Positive(SeparationRadius) && ActionConfig.IsNonNegative(MaxSeparationSpeed)
                && StaticMask.value != 0 && (StaticMask.value & (HurtboxMask | (1 << 10))) == 0
                && Positive(HudVisibleDistance) && HasValidBudget();
        }

        public float EvaluateArmorResistance(float effectiveArmor)
        {
            return Mathf.Clamp01(EvaluateCurve(ArmorResistanceCurve, effectiveArmor));
        }

        public void GetArmorPenetration(int attackerLevel, out float flat, out float percent)
        {
            // 首发穿透表仅有一级的零值，端外沿用该端点。
            flat = 0f;
            percent = 0f;
        }

        public float EvaluateDamage(float weaponBaseDamage, float moveCompoundingMod, float bodyArmor,
            bool blocked, float shieldArmor, int attackerLevel = 1)
        {
            GetArmorPenetration(attackerLevel, out float flat, out float percent);
            float body = EvaluateArmorResistance(EffectiveArmor(bodyArmor, flat, percent));
            float shield = blocked ? Mathf.Clamp01(EvaluateArmorResistance(EffectiveArmor(shieldArmor, flat, percent))
                + BaseShieldResistance) : 0f;
            float damage = weaponBaseDamage * (1f + moveCompoundingMod) * (1f - body) * (1f - shield);
            return damage > 0f ? Mathf.Max(1f, damage) : 0f;
        }

        public static float EffectiveArmor(float armor, float flat, float percent)
        {
            return Mathf.Max(0f, (armor - flat) * (1f - Mathf.Clamp01(percent)));
        }

        public float GetBlockImpactCost(float poiseDamage, float shieldMultiplier)
        {
            return BaseBlockCost * Mathf.Max(0f, poiseDamage) * shieldMultiplier;
        }

        public bool IsParryWindowOpen(float time)
        {
            Vector2 window = ParryMode == ParryTimingMode.Id13 ? Id13ParryWindow : ProceduralParryWindow;
            return time >= window.x && time < window.y;
        }

        public float GetAttackAngleBudget(float firstActiveTime, float from, float to, AttackRoute route, bool windup)
        {
            float end = firstActiveTime - TurnEndLead;
            float start = Mathf.Max(0f, end - TurnWindowLength);
            float activeEnd = windup ? Mathf.Min(end, WindupTurnLimit) : end;
            float seconds = Mathf.Min(to, activeEnd) - Mathf.Max(from, start);
            if (seconds <= 0f || end <= start)
            {
                return 0f;
            }

            bool run = route == AttackRoute.Run || route == AttackRoute.Quickstep;
            float scale = run ? RunRTTMScale : RTTMScale;
            return BaseTurnSpeed * Mathf.Min(run ? RunMaxRTTM : MaxRTTM, scale / (end - start)) * seconds;
        }

        public float GetKickDisplacement(float distance, float time)
        {
            float u = Mathf.Clamp01(time / KickDuration);
            return distance * u * (2f - u);
        }

        internal static bool Positive(float value)
        {
            return value > 0f && !float.IsInfinity(value);
        }

        internal static bool ValidWindow(Vector2 window)
        {
            return ActionConfig.IsNonNegative(window.x) && Positive(window.y) && window.y > window.x;
        }

        internal static bool ValidCurve(ReadOnlySpan<Vector2> keys, bool normalized)
        {
            if (keys.Length < 2 || keys[0].x != 0f)
            {
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                Vector2 key = keys[i];
                if (!ActionConfig.IsNonNegative(key.x) || !ActionConfig.IsNonNegative(key.y)
                    || (normalized && key.y > 1f) || (i > 0 && key.x <= keys[i - 1].x))
                {
                    return false;
                }
            }

            return true;
        }

        internal static float EvaluateCurve(ReadOnlySpan<Vector2> keys, float x)
        {
            if (float.IsNaN(x))
            {
                return keys[0].y;
            }

            for (int i = 1; i < keys.Length; i++)
            {
                if (x < keys[i].x)
                {
                    Vector2 a = keys[i - 1];
                    Vector2 b = keys[i];
                    return Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x));
                }
            }

            return keys[keys.Length - 1].y;
        }

        private bool HasValidBudget()
        {
            if (MaxCharacters <= 0 || MaxHurtboxesPerCharacter <= 0 || MaxTracks <= 0 || HitKeyCapacity <= 0)
            {
                return false;
            }

            long keys = (long)(MaxCharacters - 1) * MaxTracks;
            return (long)MaxCharacters * MaxHurtboxesPerCharacter < QueryCapacity && keys <= HitKeyCapacity
                && MaxCharacters <= QueueCapacity / Math.Max(1L, keys)
                && MaxCharacters <= FlushLimit / Math.Max(1L, keys * 2);
        }

        public enum ParryTimingMode
        {
            Procedural,
            Id13
        }
    }
}
