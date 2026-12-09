using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using Game.Items;

namespace Game.Editor
{
    internal static class Stage4MeleeData
    {
        internal const string RootCurvePath = "Library/Stage4Import/rm-curves.json";

        internal static readonly MoveSpec[] Greatsword =
        {
            new MoveSpec("greatswordComboA3Windup", AttackDefinition.Move.GreatswordA3Windup, 108134, 65536, 0, 0,
                new[] { 12, -1, 49152, 65536, 11, -1, 5461, 65536, 10, -1, 0, 65536 },
                Array.Empty<int>(), 61,
                new[] { 0, 0, 0, 0, 0, 32760, 0, 0, -1368, 0, 65520, 0, 0, -1570, 0 }),
            new MoveSpec("greatswordComboB3Windup", AttackDefinition.Move.GreatswordB3Windup, 66628, 66628, 0, 0,
                new[] { 12, -1, 43690, 65536, 11, -1, 17476, 65536, 10, -1, 0, 65536 },
                Array.Empty<int>(), 61,
                new[] { 0, 0, 0, 0, 0, 32760, 0, 0, -17082, 0, 65520, 0, 0, -19609, 0 }),
            new MoveSpec("greatswordComboC3Windup", AttackDefinition.Move.GreatswordC3Windup, 66628, 66628, 0, 0,
                new[] { 12, -1, 43690, 65536, 11, -1, 15291, 65536, 10, -1, 0, 65536 },
                Array.Empty<int>(), 61,
                new[] { 0, 0, 0, 0, 0, 32760, 0, 0, -3816, 0, 65520, 0, 0, -4381, 0 }),
            new MoveSpec("greatswordComboD3Windup", AttackDefinition.Move.GreatswordD3Windup, 66628, 66628, 0, 0,
                new[] { 12, -1, 60074, 65536, 11, -1, 9830, 65536, 10, -1, 0, 65536 },
                Array.Empty<int>(), 61,
                new[] { 0, 0, 0, 0, 0, 32760, 0, 0, 0, 0, 65520, 0, 0, 0, 0 }),
            new MoveSpec("greatswordComboE3Windup", AttackDefinition.Move.GreatswordE3Windup, 66628, 66628, 0, 0,
                new[] { 12, -1, 54613, 65536, 11, -1, 7645, 65536, 10, -1, 0, 65536 },
                Array.Empty<int>(), 61,
                new[] { 0, 0, 0, 0, 0, 32760, 0, 0, 0, 0, 65520, 0, 0, 0, 0 }),
            new MoveSpec("greatswordRunAttackD", AttackDefinition.Move.GreatswordRunD, 137625, 0, 50244, 66628,
                new[] { 2, -1, 100488, 137625, 6, -1, 84104, 89565, 4, -1, 99396, 137625, 4, 8, 83012, 137625, 10, -1, 66628, 137625 },
                new[] { 0, 50244, 83012 }, 127,
                new[] { 0, 0, 0, 0, 0, 68796, -14637, 0, 334283, 0, 137592, -30283, 0, 337945, 0 }),
            new MoveSpec("greatswordRunAttackF", AttackDefinition.Move.GreatswordRunF, 113595, 0, 34952, 40413,
                new[] { 2, -1, 105949, 113595, 6, -1, 51336, 64443, 4, -1, 104857, 113595, 4, 8, 105949, 113595, 10, -1, 40413, 113595 },
                new[] { 0, 34952, 72089 }, 104,
                new[] { 0, 0, 0, 0, 0, 56784, -48718, 0, 158088, 0, 112476, -15646, 0, 142284, 0 }),
            new MoveSpec("greatswordRunAttackH", AttackDefinition.Move.GreatswordRunH, 154009, 0, 29491, 78643,
                new[] { 2, -1, 141994, 152917, 4, -1, 140902, 152917, 4, 8, 140902, 152917, 10, -1, 89565, 152917 },
                new[] { 0, 28398, 49152, 1, 64443, 129979 }, 141,
                new[] { 0, 0, 0, 0, 0, 76440, -55044, 0, 275861, 0, 152880, -48879, 0, 256140, 0 }),
            new MoveSpec("greatswordComboB2Windup", AttackDefinition.Move.GreatswordB2Windup, 109226, 109226, 0, 0,
                new[] { 12, -1, 61166, 109226, 11, -1, 28398, 109226, 10, -1, 0, 109226 },
                Array.Empty<int>(), 101,
                new[] { 0, 0, 0, 0, 0, 54600, 0, 0, 2349, 0, 109200, 0, 0, 2507, 0 }),
            new MoveSpec("greatswordComboB1Windup", AttackDefinition.Move.GreatswordB1Windup, 109226, 109226, 0, 0,
                new[] { 12, -1, 57890, 109226, 11, -1, 25122, 109226, 10, -1, 0, 109226 },
                Array.Empty<int>(), 101,
                new[] { 0, 0, 0, 0, 0, 54600, 0, 0, 85310, 0, 109200, 0, 0, 100106, 0 }),
            new MoveSpec("greatswordComboC1Windup", AttackDefinition.Move.GreatswordC1Windup, 109226, 109226, 0, 0,
                new[] { 12, -1, 65536, 109226, 11, -1, 32768, 109226, 10, -1, 0, 109226 },
                Array.Empty<int>(), 101,
                new[] { 0, 0, 0, 0, 0, 54600, 0, 0, 82194, 0, 109200, 0, 0, 119619, 0 }),
            new MoveSpec("greatswordComboA3", AttackDefinition.Move.GreatswordA3, 104857, 0, 33860, 43690,
                new[] { 2, -1, 77550, 103765, 6, -1, 65536, 77550, 4, 96, 78643, 103765, 4, -1, 76458, 103765, 4, 8, 37137, 103765, 10, -1, 30583, 103765 },
                new[] { 0, 33860, 68812 }, 96,
                new[] { 0, 0, 0, 0, 0, 52416, 10213, 0, 151371, 0, 103740, 4477, 0, 201656, 0 }),
            new MoveSpec("greatswordComboA3Charge", AttackDefinition.Move.GreatswordA3Charge, 157286, 0, 31675, 46967,
                new[] { 2, -1, 121241, 157286, 4, 250, 120149, 157286, 6, -1, 120149, 157286, 10, -1, 50244, 103765 },
                new[] { 0, 31675, 57890 }, 96,
                new[] { 0, 0, 0, 0, 0, 52416, 9775, 0, 153872, 0, 103740, 4481, 0, 200980, 0 }),
            new MoveSpec("greatswordComboB3", AttackDefinition.Move.GreatswordB3, 126702, 0, 32768, 39321,
                new[] { 2, -1, 112503, 126702, 6, -1, 55705, 72089, 4, 112, 111411, 126702, 4, -1, 111411, 126702, 4, 8, 55705, 126702, 10, -1, 39321, 126702 },
                new[] { 0, 32768, 68812 }, 117,
                new[] { 0, 0, 0, 0, 0, 63336, -21030, 0, 83718, 0, 126672, -31352, 0, 79131, 0 }),
            new MoveSpec("greatswordComboB3Charge", AttackDefinition.Move.GreatswordB3Charge, 157286, 0, 56797, 61166,
                new[] { 2, -1, 113595, 157286, 4, 250, 112503, 157286, 6, -1, 112503, 157286, 10, -1, 51336, 126702 },
                new[] { 0, 33860, 51336 }, 117,
                new[] { 0, 0, 0, 0, 0, 63336, -21030, 0, 94398, 0, 126672, -31352, 0, 89848, 0 }),
            new MoveSpec("greatswordComboC3", AttackDefinition.Move.GreatswordC3, 104857, 0, 22937, 29491,
                new[] { 2, -1, 56797, 104857, 4, 96, 55705, 104857, 4, 8, 40413, 104857, 6, -1, 40413, 46967, 10, -1, 29491, 104857 },
                new[] { 0, 22937, 48059 }, 97,
                new[] { 0, 0, 0, 0, 0, 52416, 14715, 0, 147862, 0, 104832, -1980, 0, 146910, 0 }),
            new MoveSpec("greatswordComboC3Charge", AttackDefinition.Move.GreatswordC3Charge, 157286, 0, 55705, 62259,
                new[] { 2, -1, 116872, 157286, 4, 250, 115780, 157286, 10, -1, 50244, 104857 },
                new[] { 0, 22937, 37137 }, 97,
                new[] { 0, 0, 0, 0, 0, 52416, 14715, 0, 147862, 0, 104832, -1980, 0, 146910, 0 }),
            new MoveSpec("greatswordComboD3", AttackDefinition.Move.GreatswordD3, 185685, 0, 39321, 90658,
                new[] { 2, -1, 164932, 185685, 4, 96, 163840, 185685, 4, -1, 163840, 185685, 4, 8, 103765, 185685, 6, -1, 99396, 109226, 10, -1, 90658, 185685 },
                new[] { 0, 39321, 55705, 1, 77550, 136533 }, 171,
                new[] { 0, 0, 0, 0, 0, 92820, -18308, 0, 66398, 0, 185640, -16695, 0, 154122, 0 }),
            new MoveSpec("greatswordComboD3Charge", AttackDefinition.Move.GreatswordD3Charge, 185685, 0, 55705, 62259,
                new[] { 2, -1, 116872, 157286, 4, 250, 115780, 157286, 10, -1, 50244, 185685 },
                new[] { 0, 33860, 62259, 1, 71853, 100488 }, 171,
                new[] { 0, 0, 0, 0, 0, 92820, -18308, 0, 66398, 0, 185640, -16695, 0, 154122, 0 }),
            new MoveSpec("greatswordComboE3", AttackDefinition.Move.GreatswordE3, 141994, 0, 12014, 66628,
                new[] { 2, -1, 120149, 141994, 4, 96, 114688, 141994, 4, -1, 114688, 141994, 4, 8, 110318, 141994, 10, -1, 93934, 141994 },
                new[] { 0, 12014, 17539, 1, 63351, 98304 }, 131,
                new[] { 0, 0, 0, 0, 0, 70980, 31524, 0, 135111, 0, 141960, 1553, 0, 149635, 0 }),
            new MoveSpec("greatswordComboE3Charge", AttackDefinition.Move.GreatswordE3Charge, 157286, 0, 55705, 62259,
                new[] { 2, -1, 116872, 157286, 4, 250, 115780, 157286, 10, -1, 50244, 141994 },
                new[] { 0, 55705, 73181 }, 131,
                new[] { 0, 0, 0, 0, 0, 70980, 31524, 0, 135111, 0, 141960, 1553, 0, 149635, 0 }),
            new MoveSpec("greatswordComboB2", AttackDefinition.Move.GreatswordB2, 180224, 0, 12014, 17476,
                new[] { 2, -1, 65536, 176947, 6, -1, 36044, 48059, 4, 112, 64443, 176947, 4, -1, 64443, 176947, 4, 8, 17476, 176947, 10, -1, 10922, 176947 },
                new[] { 0, 6553, 32768 }, 163,
                new[] { 0, 0, 0, 0, 0, 88452, 0, 0, 53726, 0, 176904, 0, 0, 44808, 0 }),
            new MoveSpec("greatswordComboB2Charge", AttackDefinition.Move.GreatswordB2Charge, 157286, 0, 56797, 61166,
                new[] { 2, -1, 113595, 157286, 4, 250, 112503, 157286, 6, -1, 112503, 157286, 10, -1, 51336, 157286 },
                new[] { 0, 56797, 73181 }, 145,
                new[] { 0, 0, 0, 0, 0, 78624, 0, 0, 195620, 0, 157248, 0, 0, 195596, 0 }),
            new MoveSpec("greatswordComboB1", AttackDefinition.Move.GreatswordB1, 176947, 0, 13107, 20753,
                new[] { 2, -1, 65536, 176947, 6, -1, 43690, 49152, 4, 96, 64443, 176947, 4, -1, 64443, 176947, 4, 48, 64443, 176947, 4, 8, 20753, 176947, 10, -1, 12014, 176947 },
                new[] { 0, 13107, 20753 }, 163,
                new[] { 0, 0, 0, 0, 0, 88452, 0, 0, 62911, 0, 176904, 0, 0, 30672, 0 }),
            new MoveSpec("greatswordComboB1Charge", AttackDefinition.Move.GreatswordB1Charge, 152917, 0, 36044, 51336,
                new[] { 2, -1, 98304, 152917, 4, -1, 83012, 152917, 4, 48, 70997, 152917, 4, 8, 51336, 152917, 6, -1, 60074, 70997, 10, -1, 31675, 152917 },
                new[] { 0, 36044, 51336 }, 141,
                new[] { 0, 0, 0, 0, 0, 76440, 0, 0, 172205, 0, 152880, 0, -126, 172271, 0 }),
            new MoveSpec("greatswordComboC1", AttackDefinition.Move.GreatswordC1, 160563, 0, 20753, 28398,
                new[] { 2, -1, 73181, 159470, 4, 64, 72089, 159470, 4, -1, 72089, 159470, 4, 48, 72089, 159470, 4, 8, 28398, 159470, 10, -1, 18568, 159470 },
                new[] { 0, 20753, 39321 }, 147,
                new[] { 0, 0, 0, 0, 0, 79716, 0, 0, 5634, 0, 159432, 0, 0, 11919, 0 }),
            new MoveSpec("greatswordComboC1Charge", AttackDefinition.Move.GreatswordC1Charge, 149640, 0, 42598, 50244,
                new[] { 2, -1, 98304, 149640, 4, 250, 97211, 149640, 4, 48, 74274, 149640, 4, 8, 50244, 149640, 10, -1, 36044, 149640 },
                new[] { 0, 42598, 50244 }, 138,
                new[] { 0, 0, 0, 0, 0, 75348, 0, 0, 179765, 0, 149604, 0, 0, 190337, 0 }),
        };

        internal static readonly MoveSpec TorchA = new MoveSpec("TorchAttackA", AttackDefinition.Move.TorchA,
            69f / 60f, 0.35f, 0.50f);

        internal static readonly MoveSpec TorchB = new MoveSpec("TorchAttackB", AttackDefinition.Move.TorchB,
            127f / 60f, 0.60f, 0.78f);

        internal static Dictionary<string, AttackDefinition.RootKey[]> ReadCurves() => ReadCurves(out _);

        internal static Dictionary<string, AttackDefinition.RootKey[]> ReadCurves(out LadderCurves ladder)
        {
            var curves = new Dictionary<string, AttackDefinition.RootKey[]>(StringComparer.Ordinal);
            ladder = File.Exists(RootCurvePath) ? ReadOverrides(curves) : null;

            foreach (MoveSpec move in Greatsword)
            {
                if (!curves.ContainsKey(move.Key))
                {
                    curves.Add(move.Key, DefaultCurve(move));
                }
            }

            foreach (Stage4RuneAssets.RuneSpec rune in Stage4RuneAssets.WeaponRunes)
            {
                MoveSpec move = rune.Motion;
                if (!curves.ContainsKey(move.Key))
                {
                    curves.Add(move.Key, DefaultCurve(move));
                }
            }

            return curves;
        }

        private static LadderCurves ReadOverrides(Dictionary<string, AttackDefinition.RootKey[]> curves)
        {
            string json = File.ReadAllText(RootCurvePath);
            // 外部键名统一映射到 Unity 的私有序列化字段，注释与值中的字符串保持原样。
            json = Regex.Replace(json, @"""(?<word>(?:[^""\\]|\\.)*)""(?<separator>\s*:)?", match =>
            {
                string word = match.Groups["word"].Value;
                string separator = match.Groups["separator"].Value;
                if (separator.Length == 0)
                {
                    return match.Value;
                }

                return word is "Schema" or "Curves" or "Key" or "Samples" or "Ladder" or "Period" or "Keys"
                    or "ClimbRootMotionCurve" or "ClimbFastRootMotionCurve" or "ClimbDownSlowRootMotionCurve"
                    ? "\"_" + char.ToLowerInvariant(word[0]) + word.Substring(1) + "\"" + separator : match.Value;
            });
            var manifest = JsonUtility.FromJson<CurveManifest>(json);
            if (manifest == null || manifest.Schema != 1 || manifest.Curves == null)
            {
                throw new InvalidDataException("RmCurve 覆盖清单需要 Schema=1 与 Curves。");
            }

            foreach (CurveRecord record in manifest.Curves)
            {
                int index = Array.FindIndex(Greatsword, move => move.Key == record.Key);
                MoveSpec? move = index >= 0 ? Greatsword[index] : Stage4RuneAssets.FindMotion(record.Key);
                if (!move.HasValue || curves.ContainsKey(record.Key))
                {
                    throw new InvalidDataException("RmCurve 的动作键无效或重复：" + record.Key);
                }

                curves.Add(record.Key, ReadSamples(move.Value, record.Samples));
            }

            return manifest.Ladder;
        }

        private static AttackDefinition.RootKey[] ReadSamples(MoveSpec move, int[] values)
        {
            if (values == null || values.Length != move.RootCount * 5)
            {
                throw new InvalidDataException("RmCurve 键数不符：" + move.Key);
            }

            int[] witness = move.RootWitness;
            int[] indices = { 0, move.RootCount / 2, move.RootCount - 1 };
            for (int index = 0; index < indices.Length; index++)
            {
                for (int part = 0; part < 5; part++)
                {
                    if (values[indices[index] * 5 + part] != witness[index * 5 + part])
                    {
                        throw new InvalidDataException("RmCurve 首、中或末键不符：" + move.Key);
                    }
                }
            }

            var result = new AttackDefinition.RootKey[move.RootCount];
            for (int index = 0; index < result.Length; index++)
            {
                int offset = index * 5;
                int time = values[offset];
                if (time != index * 1092 || time > move.DurationQ)
                {
                    throw new InvalidDataException("RmCurve 采样时刻不符：" + move.Key);
                }

                result[index] = new AttackDefinition.RootKey(time, values[offset + 1], values[offset + 2],
                    values[offset + 3], values[offset + 4]);
            }

            return result;
        }

        private static AttackDefinition.RootKey[] DefaultCurve(MoveSpec move)
        {
            var result = new AttackDefinition.RootKey[move.RootCount];
            int center = result.Length / 2;
            int[] witness = move.RootWitness;
            for (int index = 0; index < result.Length; index++)
            {
                int a = index <= center ? 0 : 5;
                int b = a + 5;
                int time = index * 1092;
                double ratio = (time - witness[a]) / (double)(witness[b] - witness[a]);
                result[index] = new AttackDefinition.RootKey(time,
                    Interpolate(witness[a + 1], witness[b + 1], ratio),
                    Interpolate(witness[a + 2], witness[b + 2], ratio),
                    Interpolate(witness[a + 3], witness[b + 3], ratio),
                    Interpolate(witness[a + 4], witness[b + 4], ratio));
            }

            return result;
        }

        private static int Interpolate(int a, int b, double ratio)
        {
            return (int)Math.Round(a + ((double)b - a) * ratio, MidpointRounding.AwayFromZero);
        }

        internal readonly struct MoveSpec
        {
            internal MoveSpec(string key, AttackDefinition.Move move, int duration, int windup, int active, int recovery,
                int[] windows, int[] tracks, int rootCount, int[] witness)
            {
                Key = key;
                Move = move;
                DurationQ = duration;
                WindupQ = windup;
                ActiveQ = active;
                RecoveryQ = recovery;
                Windows = windows;
                Tracks = tracks;
                RootCount = rootCount;
                RootWitness = witness;
                ExactTorchTiming = Vector3.zero;
            }

            internal MoveSpec(string key, AttackDefinition.Move move, float duration, float start, float end)
                : this(key, move, Mathf.RoundToInt(duration / AttackDefinition.Q), 0, Mathf.RoundToInt(start / AttackDefinition.Q),
                    Mathf.RoundToInt(end / AttackDefinition.Q), Array.Empty<int>(),
                    new[] { 0, Mathf.RoundToInt(start / AttackDefinition.Q), Mathf.RoundToInt(end / AttackDefinition.Q) }, 0,
                    Array.Empty<int>())
            {
                ExactTorchTiming = new Vector3(duration, start, end);
            }

            internal string Key { get; }

            internal AttackDefinition.Move Move { get; }

            internal int DurationQ { get; }

            internal int WindupQ { get; }

            internal int ActiveQ { get; }

            internal int RecoveryQ { get; }

            internal int[] Windows { get; }

            internal int[] Tracks { get; }

            internal int RootCount { get; }

            internal int[] RootWitness { get; }

            internal Vector3 ExactTorchTiming { get; }

            internal float Duration => ExactTorchTiming.x > 0f ? ExactTorchTiming.x : DurationQ * AttackDefinition.Q;

            internal float TrackStart(int index) => ExactTorchTiming.x > 0f ? ExactTorchTiming.y : Tracks[index * 3 + 1] * AttackDefinition.Q;

            internal float TrackEnd(int index) => ExactTorchTiming.x > 0f ? ExactTorchTiming.z : Tracks[index * 3 + 2] * AttackDefinition.Q;

            internal int WindowStart(int id)
            {
                for (int index = 0; index < Windows.Length; index += 4)
                {
                    if (Windows[index] == id)
                    {
                        return Windows[index + 2];
                    }
                }

                return -1;
            }
        }

        [Serializable]
        private sealed class CurveManifest
        {
            [SerializeField] private int _schema;

            [SerializeField] private CurveRecord[] _curves;

            [SerializeField] private LadderCurves _ladder;

            internal int Schema => _schema;

            internal CurveRecord[] Curves => _curves;

            internal LadderCurves Ladder => _ladder;
        }

        [Serializable]
        internal sealed class LadderCurves
        {
            [SerializeField] private Game.Characters.Movement.ClimbConfig.LadderCurve _climbRootMotionCurve;

            [SerializeField] private Game.Characters.Movement.ClimbConfig.LadderCurve _climbFastRootMotionCurve;

            [SerializeField] private Game.Characters.Movement.ClimbConfig.LadderCurve _climbDownSlowRootMotionCurve;

            internal void ApplyTo(Game.Characters.Movement.ClimbConfig config)
            {
                config.SetLadderCurves(in _climbRootMotionCurve, in _climbFastRootMotionCurve, in _climbDownSlowRootMotionCurve);
            }
        }

        [Serializable]
        private sealed class CurveRecord
        {
            [SerializeField] private string _key;

            [SerializeField] private int[] _samples;

            internal string Key => _key;

            internal int[] Samples => _samples;
        }
    }
}
