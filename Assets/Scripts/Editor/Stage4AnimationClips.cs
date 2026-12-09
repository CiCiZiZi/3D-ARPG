using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    internal sealed class Stage4AnimationClips : IDisposable
    {
        internal const string Folder = "Assets/Art/Characters/Hero/Animations/Stage4/";

        internal const string OwnedSourceVariable = "STAGE4_OWNED_ANIMATION_DIR";

        internal const string OwnedManifestName = "animation-manifest.json";

        private const int BowSlotCount = 70;

        private const int RuneSlotCount = 80;

        private const int ItemSlotCount = 97;

        internal static readonly ClipSpec[] Slots =
        {
            new ClipSpec("greatswordComboA3Windup", 1.000000f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB3Windup", 1.000000f, false, RootRule.XZ),
            new ClipSpec("greatswordComboC3Windup", 1.000001f, false, RootRule.XZ),
            new ClipSpec("greatswordComboD3Windup", 1.000000f, false, RootRule.XZ),
            new ClipSpec("greatswordComboE3Windup", 1.000002f, false, RootRule.XZ),
            new ClipSpec("greatswordRunAttackD", 2.100000f, false, RootRule.XZ),
            new ClipSpec("greatswordRunAttackF", 1.716667f, false, RootRule.XZ),
            new ClipSpec("greatswordRunAttackH", 2.333334f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB2Windup", 1.666667f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB1Windup", 1.666667f, false, RootRule.XZ),
            new ClipSpec("greatswordComboC1Windup", 1.666667f, false, RootRule.XZ),
            new ClipSpec("greatswordComboA3", 1.916667f, false, RootRule.XZ),
            new ClipSpec("greatswordComboA3Charge", 1.583333f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB3", 1.933334f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB3Charge", 1.933333f, false, RootRule.XZ),
            new ClipSpec("greatswordComboC3", 1.600001f, false, RootRule.XZ),
            new ClipSpec("greatswordComboC3Charge", 1.600001f, false, RootRule.XZ),
            new ClipSpec("greatswordComboD3", 2.833334f, false, RootRule.XZ),
            new ClipSpec("greatswordComboD3Charge", 2.833334f, false, RootRule.XZ),
            new ClipSpec("greatswordComboE3", 2.166668f, false, RootRule.XZ),
            new ClipSpec("greatswordComboE3Charge", 2.166668f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB2", 2.700000f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB2Charge", 2.400001f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB1", 2.700000f, false, RootRule.XZ),
            new ClipSpec("greatswordComboB1Charge", 2.333334f, false, RootRule.XYZ),
            new ClipSpec("greatswordComboC1", 2.433333f, false, RootRule.XZ),
            new ClipSpec("greatswordComboC1Charge", 2.283333f, false, RootRule.XZ),
            new ClipSpec("run", 0.600000f, true, RootRule.Keep),
            new ClipSpec("idle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowL45", 1.166667f, true, RootRule.Keep),
            new ClipSpec("combatIdle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("combatWalkFast180", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowL90", 1.166667f, true, RootRule.Keep),
            new ClipSpec("runLeanL45", 0.600000f, true, RootRule.XZ),
            new ClipSpec("combatWalkFast", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowR45", 1.166667f, true, RootRule.Keep),
            new ClipSpec("walk", 1.166667f, true, RootRule.Keep),
            new ClipSpec("jogLeanR45", 0.833333f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowR90", 1.166667f, true, RootRule.Keep),
            new ClipSpec("sneakWalk", 1.166667f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastL90", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastR45", 0.933333f, true, RootRule.Keep),
            new ClipSpec("jogLeanL45", 0.833333f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastR90", 0.933333f, true, RootRule.Keep),
            new ClipSpec("jog", 0.833333f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastL135", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastR135", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowL135", 1.166667f, true, RootRule.Keep),
            new ClipSpec("combatWalkFastL45", 0.933333f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlowR135", 1.166667f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlow180", 1.166667f, true, RootRule.Keep),
            new ClipSpec("sneakIdle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("combatWalkSlow", 1.166667f, true, RootRule.Keep),
            new ClipSpec("runLeanR45", 0.600000f, true, RootRule.XZ),
            new ClipSpec("TorchIdle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("TorchWarmup", 0.766667f, false, RootRule.XZ),
            new ClipSpec("TorchHeld", 1.500000f, true, RootRule.XZ),
            new ClipSpec("TorchAttackA", 1.150000f, false, RootRule.XZ),
            new ClipSpec("TorchAttackB", 2.116667f, false, RootRule.XZ),
            new ClipSpec("TorchRunLeft180", 0.716667f, false, RootRule.XZ),
            new ClipSpec("TorchRunRight180", 0.716667f, false, RootRule.XZ),
            new ClipSpec("BowIdle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("BowAimIdle", 1.483334f, true, RootRule.Keep),
            new ClipSpec("BowAimEnter", 0.166667f, false, RootRule.Keep),
            new ClipSpec("Quickshot", 1.333333f, false, RootRule.Keep),
            new ClipSpec("BowFollowUp", 0.850000f, false, RootRule.Keep),
            new ClipSpec("ArrowWindup", 2.166667f, false, RootRule.Keep),
            new ClipSpec("ArrowResolve", 1.333333f, false, RootRule.Keep),
            new ClipSpec("ArrowFullHold", 1.000000f, true, RootRule.Keep),
            new ClipSpec("ArrowChargedResolve", 1.233334f, false, RootRule.XZ),
            new ClipSpec("chargeStrike", 2.100000f, false, RootRule.XZ),
            new ClipSpec("fireDash", 1.666667f, false, RootRule.XZ),
            new ClipSpec("breakerThrust", 2.533333f, false, RootRule.XZ),
            new ClipSpec("fireSlam", 3.833334f, false, RootRule.XZ),
            new ClipSpec("ReturnStart", 1.500000f, false, RootRule.XZ),
            new ClipSpec("ReturnLoop", 0.500000f, true, RootRule.Keep),
            new ClipSpec("ReturnSuccess", 2.333334f, false, RootRule.Keep),
            new ClipSpec("ReturnFail", 0.500000f, false, RootRule.Keep),
            new ClipSpec("Heal", 2.083334f, false, RootRule.Keep),
            new ClipSpec("WhisperInteract", 1.983334f, false, RootRule.Keep),
            new ClipSpec("FoodEat", 2.483334f, false, RootRule.Keep),
            new ClipSpec("DrinkPotionOneHand", 2.833334f, false, RootRule.Keep),
            new ClipSpec("DrinkPotionOneHandTorch", 2.833334f, false, RootRule.Keep),
            new ClipSpec("DrinkPotionGreatsword", 2.833334f, false, RootRule.Keep),
            new ClipSpec("DrinkPotion", 2.833334f, false, RootRule.Keep),
            new ClipSpec("BladeOil", 1.666667f, false, RootRule.Keep),
            new ClipSpec("BombStart", 0.316667f, false, RootRule.Keep),
            new ClipSpec("BombAim", 0.800000f, true, RootRule.Keep),
            new ClipSpec("BombThrow", 1.366667f, false, RootRule.Keep),
            new ClipSpec("ChopTree", 2.483334f, false, RootRule.Keep),
            new ClipSpec("MineOre", 2.500000f, false, RootRule.Keep),
            new ClipSpec("DigSpot", 2.683333f, false, RootRule.Keep),
            new ClipSpec("Pickup", 1.000000f, false, RootRule.Keep),
            new ClipSpec("ChestOpen", 1.850000f, false, RootRule.Keep),
            new ClipSpec("ChestGrab", 0.883333f, false, RootRule.Keep),
            new ClipSpec("ChestLoop", 4.700000f, true, RootRule.Keep),
            new ClipSpec("ChestExit", 0.883333f, false, RootRule.Keep),
            new ClipSpec("Edge0_5m", 0.456667f, false, RootRule.XYZ),
            new ClipSpec("Edge1m", 1.483334f, false, RootRule.XYZ),
            new ClipSpec("Edge2m", 1.766667f, false, RootRule.XYZ),
            new ClipSpec("EdgeGreatsword1m", 1.466667f, false, RootRule.XYZ),
            new ClipSpec("LadderIdleL", 1.650000f, true, RootRule.XYZ),
            new ClipSpec("LadderIdleR", 1.650000f, true, RootRule.XYZ),
            new ClipSpec("LadderSlide", 1.233334f, true, RootRule.XYZ),
            new ClipSpec("LadderUp", 0.666667f, true, RootRule.XYZ),
            new ClipSpec("LadderOffTop", 1.200000f, false, RootRule.XYZ),
            new ClipSpec("LadderOffBottom", 0.366667f, false, RootRule.XYZ),
            new ClipSpec("LadderOnBottom", 0.466667f, false, RootRule.XYZ),
            new ClipSpec("LadderOnTopRight", 1.316667f, false, RootRule.XYZ),
            new ClipSpec("LadderOnTopLeft", 1.316667f, false, RootRule.XYZ),
            new ClipSpec("LadderKick", 1.233334f, false, RootRule.XYZ),
            new ClipSpec("LadderSlideToIdleR", 0.666667f, false, RootRule.XYZ),
            new ClipSpec("LadderSlideEnter", 0.166667f, false, RootRule.XYZ),
            new ClipSpec("LadderSlideToIdleL", 0.666667f, false, RootRule.XYZ),
            new ClipSpec("LadderSlowDown", 0.833333f, true, RootRule.XYZ)
        };

        private static readonly Regex JsonStrings = new Regex(@"""(?<name>(?:[^""\\]|\\.)*)""(?<separator>\s*:)?");

        private readonly Dictionary<string, AnimationClip> _raw = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);

        private readonly Dictionary<string, AnimationClip> _clean = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);

        private readonly Dictionary<string, string> _sources;

        private readonly Transform _model;

        internal Stage4AnimationClips(Transform model)
        {
            _model = model;
            _sources = ReadOwnedSources();
        }

        internal AnimationClip Get(string key) => _clean[key];

        internal AnimationClip GetRaw(string key) => _raw[key];

        internal static string InputSignature()
        {
            Dictionary<string, string> sources = ReadOwnedSources();
            if (sources == null)
            {
                return "Stage4Animation=Original\n";
            }

            var fingerprint = new StringBuilder("Stage4Animation=Owned\n");
            foreach (ClipSpec slot in Slots)
            {
                fingerprint.Append(slot.Key).Append(' ').AppendLine(sources.TryGetValue(slot.Key, out string path)
                    ? Stage4StaticAssetImporter.HashFile(path) : "Original");
            }

            return fingerprint.ToString();
        }

        internal void CleanCopies(string outputFolder = Folder)
        {
            Stage1WhiteboxSetupMenu.EnsureFolder(outputFolder.TrimEnd('/'));
            string staging = _sources == null ? null : CreateStaging();
            try
            {
                var author = _sources?.Count == Slots.Length ? null : new Stage4OriginalMotion(_model);
                foreach (ClipSpec slot in Slots)
                {
                    AnimationClip raw = _sources != null && _sources.TryGetValue(slot.Key, out string path)
                        ? ImportOwned(staging, slot.Key, path) : author.Create(slot);
                    _raw.Add(slot.Key, raw);
                    if (Mathf.Abs(raw.length - slot.Duration) > 1e-5f)
                    {
                        throw new InvalidDataException($"Stage 4 剪辑 {slot.Key} 时长 {raw.length:F6}，规格 {slot.Duration:F6}。");
                    }

                    _clean.Add(slot.Key, SaveCleanCopy(raw, slot, outputFolder));
                }
            }
            finally
            {
                if (staging != null)
                {
                    AssetDatabase.DeleteAsset(staging);
                }
            }
        }

        public void Dispose()
        {
            foreach (AnimationClip value in _raw.Values)
            {
                Object.DestroyImmediate(value);
            }

            _raw.Clear();
        }

        internal static float RootXZPeak(AnimationClip clip)
        {
            return PositionPeak(clip, RootCurve(clip, "m_LocalPosition.x"), RootCurve(clip, "m_LocalPosition.z"));
        }

        internal static float RootYPeak(AnimationClip clip)
        {
            return PositionPeak(clip, RootCurve(clip, "m_LocalPosition.y"), null);
        }

        internal static float RootYTwistPeak(AnimationClip clip)
        {
            AnimationCurve y = RootCurve(clip, "m_LocalRotation.y");
            if (y == null)
            {
                return 0f;
            }

            AnimationCurve w = RootCurve(clip, "m_LocalRotation.w");
            float peak = 0f;
            for (int index = 0, last = Mathf.CeilToInt(clip.length * 240f); index <= last; index++)
            {
                peak = Mathf.Max(peak, TwistAt(y, w, Mathf.Min(clip.length, index / 240f)));
            }

            // 清根后四元数分量使用相同的线性键，逐键补查非整帧的边界。
            foreach (Keyframe key in y.keys)
            {
                peak = Mathf.Max(peak, TwistAt(y, w, key.time));
            }

            return peak;
        }

        internal static AnimationClip SaveCleanCopy(AnimationClip raw, ClipSpec slot, string folder = Folder)
        {
            if (slot.Root == RootRule.Keep && RootXZPeak(raw) > 0.05f)
            {
                throw new InvalidDataException("Stage 4 Keep 原片根骨水平偏移超过 0.05 m：" + slot.Key);
            }

            AnimationClip cleaned = Object.Instantiate(raw);
            try
            {
                cleaned.name = slot.Key;
                AnimationUtility.SetAnimationEvents(cleaned, Array.Empty<AnimationEvent>());
                Stage2AnimationClips.CleanRoot(cleaned, Stage2AnimationClips.RotationRule.RemoveTwist,
                    slot.Root != RootRule.Keep, slot.Root == RootRule.XYZ, true);
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(cleaned);
                settings.loopTime = slot.Loop;
                AnimationUtility.SetAnimationClipSettings(cleaned, settings);
                ValidateCleanRoot(cleaned, slot);

                string path = folder + slot.Key + ".anim";
                var current = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (current == null)
                {
                    AssetDatabase.CreateAsset(cleaned, path);
                    return cleaned;
                }

                EditorUtility.CopySerializedIfDifferent(cleaned, current);
                return current;
            }
            finally
            {
                if (!EditorUtility.IsPersistent(cleaned))
                {
                    Object.DestroyImmediate(cleaned);
                }
            }
        }

        private static float PositionPeak(AnimationClip clip, AnimationCurve first, AnimationCurve second)
        {
            float peak = 0f;
            for (int index = 0, last = Mathf.CeilToInt(clip.length * 240f); index <= last; index++)
            {
                float time = Mathf.Min(clip.length, index / 240f);
                float a = first?.Evaluate(time) ?? 0f;
                float b = second?.Evaluate(time) ?? 0f;
                peak = Mathf.Max(peak, Mathf.Sqrt(a * a + b * b));
            }

            return Mathf.Max(peak, AtKeys(first, second), AtKeys(second, first));
        }

        private static AnimationCurve RootCurve(AnimationClip clip, string property)
        {
            return AnimationUtility.GetEditorCurve(clip,
                EditorCurveBinding.FloatCurve(Stage1HeroSetupMenu.RootBonePath, typeof(Transform), property));
        }

        private static float TwistAt(AnimationCurve y, AnimationCurve w, float time)
        {
            float twistY = y.Evaluate(time);
            float twistW = w?.Evaluate(time) ?? 1f;
            // 与清根算法使用同一奇异点阈值，180° 纯 swing 的 twist 无定义。
            return twistY * twistY + twistW * twistW > 1e-12f
                ? 2f * Mathf.Atan2(Mathf.Abs(twistY), Mathf.Abs(twistW)) * Mathf.Rad2Deg : 0f;
        }

        private static void ValidateCleanRoot(AnimationClip clip, ClipSpec slot)
        {
            if (RootXZPeak(clip) > 0.05f)
            {
                throw new InvalidDataException("Stage 4 剪辑根骨水平偏移超过 0.05 m：" + slot.Key);
            }

            if (RootYTwistPeak(clip) > 0.1f)
            {
                throw new InvalidDataException("Stage 4 剪辑根骨 Y-Twist 超过 0.1°：" + slot.Key);
            }

            if (slot.Root == RootRule.XYZ && RootYPeak(clip) > 0.001f)
            {
                throw new InvalidDataException("Stage 4 XYZ 剪辑根骨 Y 位移超过 0.001 m：" + slot.Key);
            }
        }

        private static Dictionary<string, string> ReadOwnedSources()
        {
            string folder = System.Environment.GetEnvironmentVariable(OwnedSourceVariable);
            if (string.IsNullOrWhiteSpace(folder))
            {
                return null;
            }

            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string json = File.ReadAllText(Path.Combine(root, OwnedManifestName));
            json = JsonStrings.Replace(json, match =>
            {
                string separator = match.Groups["separator"].Value;
                string name = match.Groups["name"].Value;
                return separator.Length > 0 && (name is "Schema" or "Clips" or "Key" or "File" or "SHA256")
                    ? "\"_" + name.ToLowerInvariant() + "\"" + separator : match.Value;
            });

            var manifest = JsonUtility.FromJson<OwnedManifest>(json);
            if (manifest == null || manifest.Schema != 1 || manifest.Clips == null
                || (manifest.Clips.Length != BowSlotCount && manifest.Clips.Length != RuneSlotCount
                    && manifest.Clips.Length != ItemSlotCount && manifest.Clips.Length != Slots.Length))
            {
                throw new InvalidDataException("自有动画清单需要 Schema=1 和完整的 70、80、97 或 115 槽位。");
            }

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (OwnedClip entry in manifest.Clips)
            {
                if (Array.FindIndex(Slots, slot => slot.Key == entry.Key) < 0 || result.ContainsKey(entry.Key)
                    || string.IsNullOrWhiteSpace(entry.File) || Path.IsPathRooted(entry.File))
                {
                    throw new InvalidDataException("无效或重复的自有动画键：" + entry.Key);
                }

                string path = Path.GetFullPath(Path.Combine(root, entry.File));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(path) || !string.Equals(Stage4StaticAssetImporter.HashFile(path), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("自有动画路径或 SHA-256 无效：" + entry.Key);
                }

                result.Add(entry.Key, path);
            }

            for (int index = 0; index < manifest.Clips.Length; index++)
            {
                if (!result.ContainsKey(Slots[index].Key))
                {
                    throw new InvalidDataException("自有动画清单缺少对应版本的槽位：" + Slots[index].Key);
                }
            }

            return result;
        }

        private static string CreateStaging()
        {
            string unique = AssetDatabase.GenerateUniqueAssetPath("Assets/Stage4OwnedClipImport");
            string guid = AssetDatabase.CreateFolder("Assets", Path.GetFileName(unique));
            return AssetDatabase.GUIDToAssetPath(guid);
        }

        private static AnimationClip ImportOwned(string staging, string key, string source)
        {
            string path = staging + "/" + key + ".anim";
            FileUtil.CopyFileOrDirectory(source, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            AnimationClip asset = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (asset == null)
            {
                throw new InvalidDataException("无法读取自有动画：" + source);
            }

            return Object.Instantiate(asset);
        }

        private static float AtKeys(AnimationCurve axis, AnimationCurve other)
        {
            float peak = 0f;
            if (axis != null)
            {
                foreach (Keyframe key in axis.keys)
                {
                    float cross = other?.Evaluate(key.time) ?? 0f;
                    peak = Mathf.Max(peak, Mathf.Sqrt(key.value * key.value + cross * cross));
                }
            }

            return peak;
        }

        internal enum RootRule
        {
            Keep,
            XZ,
            XYZ
        }

        internal readonly struct ClipSpec
        {
            internal ClipSpec(string key, float duration, bool loop, RootRule root)
            {
                Key = key;
                Duration = duration;
                Loop = loop;
                Root = root;
            }

            internal string Key { get; }

            internal float Duration { get; }

            internal bool Loop { get; }

            internal RootRule Root { get; }
        }

        [Serializable]
        private sealed class OwnedManifest
        {
            [SerializeField] private int _schema;

            [SerializeField] private OwnedClip[] _clips;

            internal int Schema => _schema;

            internal OwnedClip[] Clips => _clips;
        }

        [Serializable]
        private sealed class OwnedClip
        {
            [SerializeField] private string _key;

            [SerializeField] private string _file;

            [SerializeField] private string _sha256;

            internal string Key => _key;

            internal string File => _file;

            internal string Sha256 => _sha256;
        }
    }
}
