using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;

namespace Game.Items
{
    public sealed class ShieldDefinition : ScriptableObject
    {
        private static readonly Profile Wooden = new Profile(false);

        private static readonly Profile Greatshield = new Profile(true);

        [Header("盾牌与装配")]
        [SerializeField] private int _shieldType = 31;

        [SerializeField] private GameObject _shieldView;

        [SerializeField] private string _socketName = "LeftHandShieldSocket";

        [SerializeField] private AnimationClip _blockHitClip;

        [SerializeField] private AnimationClip _brokenBlockClip;

        [SerializeField] private AnimationClip _attemptClip;

        [SerializeField] private AnimationClip _successClip;

        [Header("独立白模参数覆盖")]
        [SerializeField] private bool _useCustomProfile;

        [SerializeField] private Profile _customProfile = new Profile(false);

        public int ShieldType => _shieldType;

        public GameObject ShieldView => _shieldView;

        public string SocketName => _socketName;

        public AnimationClip BlockHitClip => _blockHitClip;

        public AnimationClip BrokenBlockClip => _brokenBlockClip;

        public AnimationClip AttemptClip => _attemptClip;

        public AnimationClip SuccessClip => _successClip;

        public int BlockingItemSize => Data.BlockingItemSize;

        public float BlockFullAngle => Data.BlockFullAngle;

        public float WarmupDuration => Data.WarmupDuration;

        public float ReleaseDuration => Data.ReleaseDuration;

        public bool AllowMoving => Data.AllowMoving;

        public bool AllowRunning => Data.AllowRunning;

        public float RotationSpeedMultiplier => Data.RotationSpeedMultiplier;

        public float StaminaRecoveryMultiplier => Data.StaminaRecoveryMultiplier;

        public float BaseShieldArmor => Data.BaseShieldArmor;

        public float PoiseDamageOnBlock => Data.PoiseDamageOnBlock;

        public float ShieldBlockStaminaMultiplier => Data.ShieldBlockStaminaMultiplier;

        public float NoKickbackReactionDuration => Data.NoKickbackReactionDuration;

        public float BrokenBlockDuration => Data.BrokenBlockDuration;

        public ReadOnlySpan<float> BlockReactionDurations => Data.Reactions;

        public ReadOnlySpan<ActionConfig.Window> AttemptWindows => Data.AttemptWindows;

        public ReadOnlySpan<ActionConfig.Window> SuccessWindows => Data.SuccessWindows;

        public float AttemptDuration => Data.AttemptDuration;

        public float SuccessDuration => Data.SuccessEnd - AttemptDuration;

        private Profile Data => _useCustomProfile ? _customProfile : (ShieldType == 34 ? Greatshield : Wooden);

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogWarning("盾牌需要有效的视图、反应片、格挡参数和显式弹反窗口。", this);
            }
        }

        public bool IsValid()
        {
            if ((ShieldType != 31 && ShieldType != 34) || Data == null || ShieldView == null
                || string.IsNullOrWhiteSpace(SocketName) || BlockHitClip == null || BrokenBlockClip == null
                || AttemptClip == null || SuccessClip == null || BlockingItemSize <= 0
                || !(BlockFullAngle > 0f && BlockFullAngle <= 360f) || !ActionConfig.IsNonNegative(WarmupDuration)
                || !ActionConfig.IsNonNegative(ReleaseDuration) || !ActionConfig.IsNonNegative(RotationSpeedMultiplier)
                || !ActionConfig.IsNonNegative(StaminaRecoveryMultiplier) || !ActionConfig.IsNonNegative(BaseShieldArmor)
                || !ActionConfig.IsNonNegative(PoiseDamageOnBlock) || !ActionConfig.IsNonNegative(ShieldBlockStaminaMultiplier)
                || !ActionConfig.IsNonNegative(NoKickbackReactionDuration) || !CombatConfig.Positive(BrokenBlockDuration)
                || BlockReactionDurations.Length != 5 || !CombatConfig.Positive(AttemptDuration) || !CombatConfig.Positive(SuccessDuration))
            {
                return false;
            }

            foreach (float duration in BlockReactionDurations)
            {
                if (!CombatConfig.Positive(duration))
                {
                    return false;
                }
            }

            return ValidWindows(AttemptWindows, 0f, AttemptDuration, true)
                && ValidWindows(SuccessWindows, AttemptDuration, Data.SuccessEnd, false);
        }

        public float GetBlockReactionDuration(int level)
        {
            if (level <= 0 && NoKickbackReactionDuration > 0f)
            {
                return NoKickbackReactionDuration;
            }

            return BlockReactionDurations[Mathf.Clamp(level, 1, 5) - 1];
        }

        private static bool ValidWindows(ReadOnlySpan<ActionConfig.Window> windows, float start, float end, bool attempt)
        {
            int ids = 0;
            float previousStart = start;
            foreach (ActionConfig.Window window in windows)
            {
                int id = window.Id;
                if ((id != 2 && id != 4 && id != 10 && (id != 13 || !attempt))
                    || !(window.Start >= previousStart && window.Start < window.End && window.End <= end)
                    || (id != 13 && window.End != end) || (id != 4 && (ids & (1 << id)) != 0)
                    || (id == 4 && window.Mask == ActionTypeFlags.None))
                {
                    return false;
                }

                previousStart = window.Start;
                ids |= 1 << id;
            }

            return ids == ((1 << 2) | (1 << 4) | (1 << 10) | (attempt ? 1 << 13 : 0));
        }

        [Serializable]
        private sealed class Profile
        {
            [SerializeField] private int _blockingItemSize;

            [SerializeField] private float _blockFullAngle;

            [SerializeField] private float _warmupDuration;

            [SerializeField] private float _releaseDuration;

            [SerializeField] private bool _allowMoving;

            [SerializeField] private bool _allowRunning;

            [SerializeField] private float _rotationSpeedMultiplier;

            [SerializeField] private float _staminaRecoveryMultiplier;

            [SerializeField] private float _baseShieldArmor;

            [SerializeField] private float _poiseDamageOnBlock;

            [SerializeField] private float _shieldBlockStaminaMultiplier;

            [SerializeField] private float _noKickbackReactionDuration;

            [SerializeField] private float _brokenBlockDuration;

            [SerializeField] private float[] _reactions;

            [SerializeField] private ActionConfig.Window[] _attemptWindows;

            [SerializeField] private ActionConfig.Window[] _successWindows;

            [SerializeField] private float _attemptDuration;

            [SerializeField] private float _successEnd;

            internal int BlockingItemSize => _blockingItemSize;

            internal float BlockFullAngle => _blockFullAngle;

            internal float WarmupDuration => _warmupDuration;

            internal float ReleaseDuration => _releaseDuration;

            internal bool AllowMoving => _allowMoving;

            internal bool AllowRunning => _allowRunning;

            internal float RotationSpeedMultiplier => _rotationSpeedMultiplier;

            internal float StaminaRecoveryMultiplier => _staminaRecoveryMultiplier;

            internal float BaseShieldArmor => _baseShieldArmor;

            internal float PoiseDamageOnBlock => _poiseDamageOnBlock;

            internal float ShieldBlockStaminaMultiplier => _shieldBlockStaminaMultiplier;

            internal float NoKickbackReactionDuration => _noKickbackReactionDuration;

            internal float BrokenBlockDuration => _brokenBlockDuration;

            internal ReadOnlySpan<float> Reactions => _reactions;

            internal ReadOnlySpan<ActionConfig.Window> AttemptWindows => _attemptWindows;

            internal ReadOnlySpan<ActionConfig.Window> SuccessWindows => _successWindows;

            internal float AttemptDuration => _attemptDuration;

            internal float SuccessEnd => _successEnd;

            internal Profile(bool large)
            {
                _blockingItemSize = large ? 4 : 1;
                _blockFullAngle = large ? 150f : 100f;
                _warmupDuration = large ? 0.083f : 0f;
                _releaseDuration = large ? 0.25f : 0f;
                _allowMoving = !large;
                _allowRunning = !large;
                _rotationSpeedMultiplier = 1f;
                _staminaRecoveryMultiplier = large ? 0.50f : 0.90f;
                _baseShieldArmor = large ? 160f : 40f;
                _poiseDamageOnBlock = large ? 2f : 1f;
                _shieldBlockStaminaMultiplier = large ? 0.50f : 1f;
                _noKickbackReactionDuration = large ? 0f : 0.533325f;
                _brokenBlockDuration = 0.933319f;
                _attemptDuration = 54613 * AttackDefinition.Q;
                _successEnd = (large ? 107041 : 93934) * AttackDefinition.Q;
                _reactions = large ? new[] { 0.200012f, 0.233322f, 0.333328f, 0.388885f, 0.388885f }
                    : new[] { 0.186661f, 0.245605f, 0.333328f, 0.388885f, 0.466660f };
                _attemptWindows = large ? new[]
                {
                    Window(13, 5462, 16424), Window(10, 17476, 54613), Window(2, 45875, 54613), Window(4, 45875, 54613)
                } : new[]
                {
                    Window(13, 5436, 16384), Window(10, 21845, 54613), Window(4, 24029, 54613),
                    Window(2, 27306, 54613), Window(4, 27306, 54613, 48), Window(4, 27306, 54613)
                };
                _successWindows = large ? new[]
                {
                    Window(10, 55705, 107041), Window(4, 68812, 107041, 48), Window(4, 83011, 107041, 2),
                    Window(2, 101580, 107041), Window(4, 101580, 107041)
                } : new[]
                {
                    Window(10, 55705, 93934), Window(2, 70997, 93934), Window(4, 70997, 93934, 2),
                    Window(4, 81919, 93934, 48), Window(4, 81919, 93934)
                };
            }

            private static ActionConfig.Window Window(int id, int start, int end, int mask = -1)
            {
                return new ActionConfig.Window(id, (ActionTypeFlags)mask, start * AttackDefinition.Q, end * AttackDefinition.Q);
            }
        }
    }
}
