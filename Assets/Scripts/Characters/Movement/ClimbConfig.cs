using System;
using UnityEngine;
using Game.World;

namespace Game.Characters.Movement
{
    [CreateAssetMenu(menuName = "Game/Characters/Climb Config")]
    public sealed class ClimbConfig : ScriptableObject
    {
        internal const float MinHeight = 0.30f;

        internal const float MaxHeight = 2.50f;

        internal const float MaxDistance = 1f;

        internal const float ForwardAngleThreshold = 50f;

        internal const float MinimalClearance = 1f;

        internal const float AutoHeight = 0.81f;

        internal const float DirectionThreshold = 0.50f;

        internal const float PoseTolerance = 0.02f;

        internal const double LadderCycleTravel = 0.56d;

        private static readonly float ForwardCos = Mathf.Cos(ForwardAngleThreshold * Mathf.Deg2Rad);

        private static readonly EdgeProfile[] EdgeProfiles =
        {
            new EdgeProfile(0.5f, 29928, 22937, 13107),
            new EdgeProfile(1f, 98304, 45875, 24029),
            new EdgeProfile(2f, 115780, 77550, 45875),
            new EdgeProfile(1f, 96119, 27306, 25122)
        };

        [Header("爬边剪辑")]
        [SerializeField] private AnimationClip[] _edgeClips = new AnimationClip[4];

        [Header("梯子累计位移（归一时间，米）")]
        [SerializeField] private LadderCurve _climbRootMotionCurve = new LadderCurve(40f / 60f,
            new Vector2(0f, 0f), new Vector2(0.18f, 0.035f), new Vector2(0.50f, 0.28f),
            new Vector2(0.68f, 0.315f), new Vector2(1f, 0.56f));

        [SerializeField] private LadderCurve _climbFastRootMotionCurve = new LadderCurve(40f / 60f,
            new Vector2(0f, 0f), new Vector2(0.12f, 0.10f), new Vector2(0.50f, 0.28f),
            new Vector2(0.62f, 0.38f), new Vector2(1f, 0.56f));

        [SerializeField] private LadderCurve _climbDownSlowRootMotionCurve = new LadderCurve(50f / 60f,
            new Vector2(0f, 0f), new Vector2(0.30f, 0.21f), new Vector2(0.50f, 0.28f),
            new Vector2(0.80f, 0.49f), new Vector2(1f, 0.56f));

        public EdgeProfile GetEdge(int index, bool greatsword)
        {
            if ((uint)index > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            int slot = index == 1 && greatsword ? 3 : index;
            EdgeProfile edge = EdgeProfiles[slot];
            return new EdgeProfile(edge, _edgeClips[slot]);
        }

        internal double EvaluateLadderCurve(LadderState state, bool fast, double phase)
        {
            return SelectCurve(state, fast).EvaluateCycle(phase);
        }

        internal bool ClipLadderPhase(LadderState state, bool fast, double phase, ref double endPhase,
            double distance, double height, double direction, out double travel)
        {
            LadderCurve curve = SelectCurve(state, fast);
            double start = curve.EvaluateCycle(phase);
            travel = 0d;
            while (phase < endPhase)
            {
                double next = Math.Min(endPhase, curve.NextKeyPhase(phase));
                double nextTravel = direction * LadderCycleTravel * (curve.EvaluateCycle(next) - start);
                double position = distance + nextTravel;
                if ((nextTravel < travel && position <= 0d) || (nextTravel > travel && position >= height))
                {
                    double boundary = position <= 0d ? -distance : height - distance;
                    endPhase = phase + (next - phase) * ((boundary - travel) / (nextTravel - travel));
                    travel = boundary;
                    return true;
                }

                travel = nextTravel;
                phase = next;
            }

            return false;
        }

        internal double LadderSpeed(bool down, bool fast)
        {
            const float speedMultiplier = 58982f / 65536f;
            return down ? _climbDownSlowRootMotionCurve.MeanSpeed * speedMultiplier
                : _climbRootMotionCurve.MeanSpeed * speedMultiplier * (fast ? 1.35 : 1.0);
        }

        internal void SetLadderCurves(in LadderCurve normal, in LadderCurve fast, in LadderCurve down)
        {
            normal.Validate();
            fast.Validate();
            down.Validate();
            _climbRootMotionCurve = normal;
            _climbFastRootMotionCurve = fast;
            _climbDownSlowRootMotionCurve = down;
        }

        internal void ValidateLadderCurves()
        {
            _climbRootMotionCurve.Validate();
            _climbFastRootMotionCurve.Validate();
            _climbDownSlowRootMotionCurve.Validate();
        }

        internal static bool IsEdgeGeometry(float height, float distance, float facingDot, float clearance)
        {
            return height >= MinHeight && height <= MaxHeight && distance <= MaxDistance
                && facingDot >= ForwardCos && clearance >= MinimalClearance;
        }

        internal static int SelectEdge(float height)
        {
            int best = 0;
            float distance = Mathf.Abs(height - EdgeProfiles[0].IdealHeight);
            for (int i = 1; i <= 2; i++)
            {
                float candidate = Mathf.Abs(height - EdgeProfiles[i].IdealHeight);
                if (candidate < distance)
                {
                    distance = candidate;
                    best = i;
                }
            }

            return best;
        }

        internal static float Smooth01(float time)
        {
            float u = Mathf.Clamp01(time);
            return u * u * (3f - 2f * u);
        }

        private LadderCurve SelectCurve(LadderState state, bool fast)
        {
            return state == LadderState.GetOffBottom ? _climbDownSlowRootMotionCurve
                : fast ? _climbFastRootMotionCurve : _climbRootMotionCurve;
        }

        public readonly struct EdgeProfile
        {
            public float IdealHeight { get; }

            public float Duration { get; }

            public float InterruptibleTime { get; }

            public float ScalableYEnd { get; }

            public float RotationSpeed => 720f;

            public AnimationClip Clip { get; }

            internal EdgeProfile(float height, int duration, int interruptible, int scalableYEnd)
            {
                IdealHeight = height;
                Duration = duration / 65536f;
                InterruptibleTime = interruptible / 65536f;
                ScalableYEnd = scalableYEnd / 65536f;
                Clip = null;
            }

            internal EdgeProfile(in EdgeProfile edge, AnimationClip clip)
            {
                IdealHeight = edge.IdealHeight;
                Duration = edge.Duration;
                InterruptibleTime = edge.InterruptibleTime;
                ScalableYEnd = edge.ScalableYEnd;
                Clip = clip;
            }
        }

        [Serializable]
        internal struct LadderCurve
        {
            [SerializeField] private float _period;

            [SerializeField] private Vector2[] _keys;

            internal double MeanSpeed => ((double)_keys[_keys.Length - 1].y - _keys[0].y) / _period;

            internal LadderCurve(float period, params Vector2[] keys)
            {
                _period = period;
                _keys = keys;
            }

            internal void Validate()
            {
                if (!float.IsFinite(_period) || _period <= 0f || _keys == null || _keys.Length < 2
                    || _keys[0].x != 0f || _keys[_keys.Length - 1].x != 1f
                    || !float.IsFinite(_keys[0].y) || !(_keys[_keys.Length - 1].y > _keys[0].y))
                {
                    throw new ArgumentException("梯子曲线须覆盖 [0,1]，周期和净程须为有限正值。");
                }

                for (int i = 1; i < _keys.Length; i++)
                {
                    if (!float.IsFinite(_keys[i].y) || !(_keys[i].x > _keys[i - 1].x))
                    {
                        throw new ArgumentException("梯子曲线须按时间递增排列，每个累计位移必须为有限值。");
                    }
                }
            }

            internal double EvaluateCycle(double phase)
            {
                double cycle = Math.Floor(phase);
                return cycle + EvaluateNormalized(phase - cycle);
            }

            internal double NextKeyPhase(double phase)
            {
                double cycle = Math.Floor(phase);
                int i = 1;
                while (i < _keys.Length - 1 && cycle + _keys[i].x <= phase)
                {
                    i++;
                }

                return cycle + _keys[i].x;
            }

            private double EvaluateNormalized(double phase)
            {
                int i = 1;
                while (i < _keys.Length - 1 && phase >= _keys[i].x)
                {
                    i++;
                }

                Vector2 a = _keys[i - 1];
                Vector2 b = _keys[i];
                double y = a.y + ((double)b.y - a.y) * ((phase - a.x) / ((double)b.x - a.x));
                return (y - _keys[0].y) / ((double)_keys[_keys.Length - 1].y - _keys[0].y);
            }
        }
    }
}
