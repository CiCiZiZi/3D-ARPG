using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;

namespace Game.Items
{
    public sealed class AttackDefinition : ScriptableObject
    {
        public const int BakeRate = 120;

        internal const float Q = 1f / 65536f;

        private static readonly Timeline[] Timelines =
        {
            new Timeline(50243, 50244, 2184, 31675),
            new Timeline(43690, 43690, 2184, 28398),
            new Timeline(42816, 42598, 4369, 29491),
            new Timeline(55060, 54613, 2184, 40413),
            new Timeline(16384, 25122, 128887, 0, 0f, 0.25f, 65536, 1.6f, 1.52f),
            new Timeline(17476, 32600, 133256, 13107, 0f, 1.5f, 65536, 1.5f, 1.47f),
            new Timeline(19660, 28398, 182408, 21626, 0f, 1f, 65536, 0.7f, -0.06f, true),
            new Timeline(21845, 28398, 137625, 65536, 1f, 2f, 19661, 2.3f, 2.17f),
            new Timeline(15291, 25122, 137625, 65536, 1f, 2f, 19661, 2.8f, 2.71f),
            new Timeline(21845, 26214, 137626, 65536, 1f, 2f, 19661, 4.4f, 4.28f, true, 137625),
            new Timeline(49152, 58982, 146363, 0, 0f, 2f, 32768, 4.2f, 4.05f),
            new Timeline(34952, 44782, 133256, 6553, 0f, 1.5f, 32768, 3.4f, 3.28f),
            new Timeline(48059, 54613, 147456, 0, 0f, 3f, 13107, 5.4f, 5.29f, true),
            new Timeline(13107, 18568, 133256, -19660, 0f, 1f, 19661, 0.65f, -0.05f),
            new Timeline(15291, 20753, 166024, 65536, 1f, 2f, 65536, 1.3f, 1.18f),
            new Timeline(19660, 25122, 133256, 0, 0f, 1f, 65536, 1f, 0.9f),
            new Timeline(12014, 57890, 174762, 19660, 0f, 1.5f, 65536, 1.8f, 1.74f, true)
        };

        [Header("招式时轴与表现")]
        [SerializeField] private Move _move = Move.A1;

        [SerializeField] private bool _useCustomTimeline;

        [SerializeField] private Timeline _customTimeline = new Timeline(16384, 25122, 128887, 0, 0f, 0.25f, 65536, 1.6f, 1.52f);

        [SerializeField] private AnimationClip _clip;

        [SerializeField] private AttackDefinition _normal;

        [SerializeField] private AttackDefinition _charge;

        [SerializeField] private float _recoveryTimeOffset;

        [SerializeField] private float _powerArmour;

        [Header("阶段 4 逻辑采样")]
        [SerializeField] private int _logicalActiveStart;

        [SerializeField] private int _logicalRecoveryStart;

        [SerializeField] private bool _chargedDelivery;

        [SerializeField] private Vector3 _exactTimeline;

        [SerializeField] private ActionConfig.Window[] _authoredWindows = Array.Empty<ActionConfig.Window>();

        [SerializeField] private RootKey[] _logicRoot = Array.Empty<RootKey>();

        [Header("打击参数与烘焙轨")]
        [SerializeField] private bool _overrideStrike;

        [SerializeField] private StrikeSettings _strike = new StrikeSettings();

        [SerializeField] private BakedTrack[] _tracks = Array.Empty<BakedTrack>();

        public Move MoveId => _move;

        public AnimationClip Clip => _clip;

        public bool IsWindup => Timing.First < 0;

        public bool AllowOvercharge => IsWindup;

        public AttackDefinition Normal => _normal;

        public AttackDefinition Charge => _charge;

        public float Duration => _exactTimeline.x > 0f ? _exactTimeline.x : Timing.Duration * Q;

        public float StateEnd => Timing.StateEnd * Q;

        public float WindupEnd => Mathf.Min(Duration, StateEnd);

        public float Window11Start => IsWindup ? Timing.Window11 * Q : -1f;

        public float Window12Start => IsWindup ? Timing.Window12 * Q : -1f;

        public float FirstActiveTime => IsWindup ? -1f : _exactTimeline.x > 0f ? _exactTimeline.y : Timing.First * Q;

        public float LastActiveTime => IsWindup ? -1f : _exactTimeline.x > 0f ? _exactTimeline.z : Timing.Last * Q;

        public float RecoveryTimeOffset => _recoveryTimeOffset;

        public float ActiveStart => _logicalActiveStart * Q;

        public float RecoveryStart => _logicalRecoveryStart * Q;

        internal bool IsChargedDelivery => _chargedDelivery || _move is Move.A1Charge or Move.B1Charge or Move.C1Charge or Move.A2Charge;

        internal bool HasLogicRoot => _logicRoot.Length > 0;

        internal ReadOnlySpan<RootKey> LogicRootKeys => _logicRoot;

        internal ReadOnlySpan<ActionConfig.Window> AuthoredWindows => _authoredWindows;

        public bool IsComboEnd => Timing.ComboEnd;

        public float PowerArmour => _powerArmour;

        public float OptimalDistance => Timing.OptimalDistance * Q;

        public float LungePeak => Timing.Peak;

        public float LungeEnd => Timing.EndDistance;

        public StrikeData BaseStrike => _overrideStrike ? _strike.Value : Timing.Strike;

        public int TrackCount => _tracks.Length;

        private Timeline Timing => _useCustomTimeline ? _customTimeline : Timelines[(int)_move];

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogWarning("攻击定义需要有效的动作片、交付引用或覆盖生效窗的烘焙轨。", this);
            }
        }

        public bool IsValid()
        {
            if ((uint)_move > (uint)Move.RuneFireSlam || (!_useCustomTimeline && (uint)_move >= Timelines.Length)
                || _clip == null || !ActionConfig.IsNonNegative(_powerArmour) || !ActionConfig.IsNonNegative(_recoveryTimeOffset)
                || _tracks == null || Timing == null || !Timing.IsValid() || !HasValidLogicRoot()
                || _logicalActiveStart < 0 || _logicalRecoveryStart < _logicalActiveStart || RecoveryStart > Duration
                || (_overrideStrike && (_strike == null || !_strike.Value.IsValid())))
            {
                return false;
            }

            if (IsWindup)
            {
                return _tracks.Length == 0 && ValidDelivery(_normal) && ValidDelivery(_charge) && _normal != _charge
                    && Window11Start >= 0f && Window11Start < Window12Start && Window12Start < WindupEnd;
            }

            if (_tracks.Length == 0 || _tracks.Length > 2 || _normal != null || _charge != null)
            {
                return false;
            }

            float last = 0f;
            float previousStart = 0f;
            for (int i = 0; i < _tracks.Length; i++)
            {
                BakedTrack track = _tracks[i];
                if (!TryGetTrack(i, out HitTrack view) || !track.IsValid(Duration, view.Start, view.End)
                    || view.Start < FirstActiveTime || view.End > LastActiveTime || (i == 0 && view.Start != FirstActiveTime)
                    || (i > 0 && (_tracks[i - 1].SubDamageId == track.SubDamageId || view.Start < previousStart)))
                {
                    return false;
                }

                previousStart = view.Start;
                last = Mathf.Max(last, view.End);
            }

            return last == LastActiveTime;
        }

        public bool TryGetTrack(int index, out HitTrack track)
        {
            if ((uint)index < _tracks.Length && _tracks[index] != null && _tracks[index].HasValidStrike)
            {
                BakedTrack source = _tracks[index];
                bool c2 = _move == Move.C2 && source.UsePresetWindow;
                bool second = c2 && source.SubDamageId == 1;
                float start = source.UsePresetWindow ? (second ? 37137 * Q : FirstActiveTime) : source.Start;
                float end = source.UsePresetWindow ? (c2 && !second ? 18568 * Q : LastActiveTime) : source.End;
                StrikeData alternate = source.UseAlternateStrikeData ? source.AlternateStrikeData
                    : (second ? new StrikeData(0f, 1f, 1f) : default);
                track = new HitTrack(source, start, end, second || source.UseAlternateStrikeData, alternate);
                return true;
            }

            track = default;
            return false;
        }

        public float EvaluateLunge(float time)
        {
            if (IsWindup || time < 0f)
            {
                return 0f;
            }

            float a = FirstActiveTime;
            float b = LastActiveTime;
            float settle = b + 0.18f * (Duration - b);
            if (time < a)
            {
                return 0.45f * LungePeak * (time / a);
            }

            if (time < b)
            {
                return Mathf.Lerp(0.45f * LungePeak, LungePeak, (time - a) / (b - a));
            }

            return time < settle ? Mathf.Lerp(LungePeak, LungeEnd, (time - b) / (settle - b)) : LungeEnd;
        }

        internal Vector3 EvaluateLogicRoot(float time)
        {
            if (!HasLogicRoot)
            {
                return Vector3.zero;
            }

            int index = FindLogicKey(time);
            ref readonly RootKey start = ref _logicRoot[index];
            if (time <= start.Time || index == _logicRoot.Length - 1)
            {
                return start.Position;
            }

            ref readonly RootKey end = ref _logicRoot[index + 1];
            float ratio = (time - start.Time) / (end.Time - start.Time);
            return start.Position + (end.Position - start.Position) * ratio;
        }

        internal Vector3 LogicRootVelocity(float time)
        {
            if (!HasLogicRoot)
            {
                return Vector3.zero;
            }

            int index = FindLogicKey(time);
            if (index == _logicRoot.Length - 1)
            {
                return Vector3.zero;
            }

            ref readonly RootKey start = ref _logicRoot[index];
            ref readonly RootKey end = ref _logicRoot[index + 1];
            return (end.Position - start.Position) / (end.Time - start.Time);
        }

        internal float NextLogicRootKey(float time, float end)
        {
            if (HasLogicRoot)
            {
                int next = FindLogicKey(time) + 1;
                if (next < _logicRoot.Length)
                {
                    return Mathf.Min(end, _logicRoot[next].Time);
                }
            }

            return end;
        }

        private int FindLogicKey(float time)
        {
            int low = 0;
            int high = _logicRoot.Length;
            while (high - low > 1)
            {
                int mid = low + (high - low) / 2;
                if (_logicRoot[mid].Time <= time)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return low;
        }

        private bool HasValidLogicRoot()
        {
            if (_logicRoot == null || (_logicRoot.Length > 0 && _logicRoot[0].Time != 0f))
            {
                return false;
            }

            for (int index = 1; index < _logicRoot.Length; index++)
            {
                if (_logicRoot[index].Time <= _logicRoot[index - 1].Time || _logicRoot[index].Time > Duration)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ValidDelivery(AttackDefinition attack)
        {
            return attack != null && (attack._useCustomTimeline || (uint)attack._move < Timelines.Length)
                && attack.Timing != null && !attack.IsWindup && attack.IsValid();
        }

        public enum Move
        {
            A1Windup,
            B1Windup,
            C1Windup,
            A2Windup,
            A1,
            B1,
            C1,
            A1Charge,
            B1Charge,
            C1Charge,
            RunA1,
            RunB1,
            RunC1,
            A2,
            A2Charge,
            B2,
            C2,
            GreatswordA3Windup,
            GreatswordB3Windup,
            GreatswordC3Windup,
            GreatswordD3Windup,
            GreatswordE3Windup,
            GreatswordRunD,
            GreatswordRunF,
            GreatswordRunH,
            GreatswordB2Windup,
            GreatswordB1Windup,
            GreatswordC1Windup,
            GreatswordA3,
            GreatswordA3Charge,
            GreatswordB3,
            GreatswordB3Charge,
            GreatswordC3,
            GreatswordC3Charge,
            GreatswordD3,
            GreatswordD3Charge,
            GreatswordE3,
            GreatswordE3Charge,
            GreatswordB2,
            GreatswordB2Charge,
            GreatswordB1,
            GreatswordB1Charge,
            GreatswordC1,
            GreatswordC1Charge,
            TorchA,
            TorchB,
            RuneChargeStrike,
            RuneFireDash,
            RuneBreakerThrust,
            RuneFireSlam
        }

        public enum ParryableMode
        {
            Inherit,
            Parryable,
            Unparryable
        }

        public readonly struct StrikeData
        {
            public float MoveCompoundingMod { get; }

            public float PoiseDamageOffset { get; }

            public float KickbackMulti { get; }

            public ParryableMode ParryableMode { get; }

            public bool BreaksBlock { get; }

            public bool KnockDown { get; }

            public float KnockUpSpeed { get; }

            public StrikeData(float moveCompoundingMod, float poiseDamageOffset, float kickbackMulti,
                ParryableMode parryable = ParryableMode.Inherit, bool breaksBlock = false, bool knockDown = false,
                float knockUpSpeed = 0f)
            {
                MoveCompoundingMod = moveCompoundingMod;
                PoiseDamageOffset = poiseDamageOffset;
                KickbackMulti = kickbackMulti;
                ParryableMode = parryable;
                BreaksBlock = breaksBlock;
                KnockDown = knockDown;
                KnockUpSpeed = knockUpSpeed;
            }

            public bool IsParryable(bool weaponDefault)
            {
                return ParryableMode == ParryableMode.Parryable || (ParryableMode == ParryableMode.Inherit && weaponDefault);
            }

            internal bool IsValid()
            {
                return float.IsFinite(MoveCompoundingMod) && float.IsFinite(PoiseDamageOffset)
                    && ActionConfig.IsNonNegative(KickbackMulti) && (uint)ParryableMode <= (uint)ParryableMode.Unparryable
                    && ActionConfig.IsNonNegative(KnockUpSpeed);
            }
        }

        [Serializable]
        internal sealed class StrikeSettings
        {
            [SerializeField] private float _moveCompoundingMod;

            [SerializeField] private float _poiseDamageOffset;

            [SerializeField] private float _kickbackMulti;

            [SerializeField] private ParryableMode _parryable;

            [SerializeField] private bool _breaksBlock;

            [SerializeField] private bool _knockDown;

            [SerializeField] private float _knockUpSpeed;

            internal StrikeData Value => new StrikeData(_moveCompoundingMod, _poiseDamageOffset, _kickbackMulti,
                _parryable, _breaksBlock, _knockDown, _knockUpSpeed);

            internal StrikeSettings(int modifierQ = 0, float poiseOffset = 0f, float kick = 1f)
            {
                _moveCompoundingMod = modifierQ * Q;
                _poiseDamageOffset = poiseOffset;
                _kickbackMulti = kick;
            }
        }

        public readonly struct HitTrack
        {
            private readonly BakedTrack _source;

            public int SubDamageId => _source.SubDamageId;

            public float Start { get; }

            public float End { get; }

            public bool UseAlternateStrikeData { get; }

            public StrikeData AlternateStrikeData { get; }

            public ReadOnlySpan<PoseKey> PoseKeys => _source.PoseKeys;

            internal HitTrack(BakedTrack source, float start, float end, bool useAlternate, in StrikeData alternate)
            {
                _source = source;
                Start = start;
                End = end;
                UseAlternateStrikeData = useAlternate;
                AlternateStrikeData = alternate;
            }

            public bool Contains(float time)
            {
                return time >= Start && time < End;
            }

            public Pose EvaluatePose(float time)
            {
                ReadOnlySpan<PoseKey> keys = PoseKeys;
                int last = keys.Length - 1;
                if (time <= keys[0].Time || last == 0)
                {
                    return keys[0].Pose;
                }

                if (time >= keys[last].Time)
                {
                    return keys[last].Pose;
                }

                int left = 0;
                while (last - left > 1)
                {
                    int mid = left + (last - left) / 2;
                    if (time < keys[mid].Time)
                    {
                        last = mid;
                    }
                    else
                    {
                        left = mid;
                    }
                }

                PoseKey a = keys[left];
                PoseKey b = keys[last];
                float t = (time - a.Time) / (b.Time - a.Time);
                return new Pose(Vector3.LerpUnclamped(a.Position, b.Position, t),
                    Quaternion.SlerpUnclamped(a.Rotation, b.Rotation, t).normalized);
            }
        }

        [Serializable]
        internal struct RootKey
        {
            [SerializeField] private int _time;

            [SerializeField] private int _x;

            [SerializeField] private int _y;

            [SerializeField] private int _z;

            [SerializeField] private int _yaw;

            internal RootKey(int time, int x, int y, int z, int yaw)
            {
                _time = time;
                _x = x;
                _y = y;
                _z = z;
                _yaw = yaw;
            }

            internal int TimeQ => _time;

            internal int XQ => _x;

            internal int YQ => _y;

            internal int ZQ => _z;

            internal int YawQ => _yaw;

            internal float Time => _time * Q;

            internal Vector3 Position => new Vector3(_x, _y, _z) * Q;
        }

        [Serializable]
        public sealed class PoseKey
        {
            [SerializeField] private float _time;

            [SerializeField] private Vector3 _position;

            [SerializeField] private Quaternion _rotation = Quaternion.identity;

            public float Time => _time;

            public Vector3 Position => _position;

            public Quaternion Rotation => _rotation;

            internal Pose Pose => new Pose(_position, _rotation.normalized);

            internal bool IsValid()
            {
                return ActionConfig.IsNonNegative(_time) && float.IsFinite(_position.sqrMagnitude)
                    && Mathf.Abs(Quaternion.Dot(_rotation, _rotation) - 1f) <= 0.00001f;
            }
        }

        [Serializable]
        internal sealed class BakedTrack
        {
            [SerializeField] private int _subDamageId;

            [SerializeField] private bool _usePresetWindow = true;

            [SerializeField] private float _start;

            [SerializeField] private float _end;

            [SerializeField] private bool _useAlternateStrikeData;

            [SerializeField] private StrikeSettings _alternateStrikeData = new StrikeSettings();

            [SerializeField] private PoseKey[] _poseKeys = Array.Empty<PoseKey>();

            internal int SubDamageId => _subDamageId;

            internal bool UsePresetWindow => _usePresetWindow;

            internal float Start => _start;

            internal float End => _end;

            internal bool UseAlternateStrikeData => _useAlternateStrikeData;

            internal bool HasValidStrike => !_useAlternateStrikeData || _alternateStrikeData != null;

            internal StrikeData AlternateStrikeData => _alternateStrikeData.Value;

            internal ReadOnlySpan<PoseKey> PoseKeys => _poseKeys;

            internal bool IsValid(float duration, float start, float end)
            {
                if (_subDamageId < 0 || !CombatConfig.ValidWindow(new Vector2(start, end)) || end > duration
                    || (_useAlternateStrikeData && (_alternateStrikeData == null || !AlternateStrikeData.IsValid()))
                    || _poseKeys == null || _poseKeys.Length < 2)
                {
                    return false;
                }

                for (int i = 0; i < _poseKeys.Length; i++)
                {
                    PoseKey key = _poseKeys[i];
                    if (key == null || !key.IsValid() || key.Time > duration || (i > 0
                        && (key.Time <= _poseKeys[i - 1].Time || key.Time - _poseKeys[i - 1].Time > 1f / BakeRate + 0.000001f)))
                    {
                        return false;
                    }
                }

                return _poseKeys[0].Time <= start && _poseKeys[_poseKeys.Length - 1].Time >= end;
            }
        }

        [Serializable]
        private sealed class Timeline
        {
            [SerializeField] private int _duration;

            [SerializeField] private int _stateEnd;

            [SerializeField] private int _window11;

            [SerializeField] private int _window12;

            [SerializeField] private int _first;

            [SerializeField] private int _last;

            [SerializeField] private int _optimalDistance;

            [SerializeField] private float _peak;

            [SerializeField] private float _endDistance;

            [SerializeField] private bool _comboEnd;

            [SerializeField] private StrikeSettings _strike = new StrikeSettings();

            internal int Duration => _duration;

            internal int StateEnd => _stateEnd;

            internal int Window11 => _window11;

            internal int Window12 => _window12;

            internal int First => _first;

            internal int Last => _last;

            internal int OptimalDistance => _optimalDistance;

            internal float Peak => _peak;

            internal float EndDistance => _endDistance;

            internal bool ComboEnd => _comboEnd;

            internal StrikeData Strike => _strike.Value;

            internal Timeline(int duration, int stateEnd, int window11, int window12)
            {
                _duration = duration;
                _stateEnd = stateEnd;
                _window11 = window11;
                _window12 = window12;
                _first = -1;
                _last = -1;
            }

            internal Timeline(int first, int last, int duration, int modifierQ, float poiseOffset, float kick,
                int optimalDistance, float peak, float endDistance, bool comboEnd = false, int stateEnd = 0)
            {
                _duration = duration;
                _stateEnd = stateEnd == 0 ? duration : stateEnd;
                _first = first;
                _last = last;
                _optimalDistance = optimalDistance;
                _peak = peak;
                _endDistance = endDistance;
                _comboEnd = comboEnd;
                _strike = new StrikeSettings(modifierQ, poiseOffset, kick);
            }

            internal bool IsValid()
            {
                if (_duration <= 0 || _stateEnd <= 0 || _optimalDistance < 0 || !ActionConfig.IsNonNegative(_peak)
                    || !float.IsFinite(_endDistance) || _strike == null || !Strike.IsValid())
                {
                    return false;
                }

                return _first == -1 ? _last == -1 && _window11 >= 0 && _window12 > _window11
                    && _window12 < Mathf.Min(_duration, _stateEnd) : _first >= 0 && _first < _last && _last <= _duration;
            }
        }
    }
}
