using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;

namespace Game.Editor
{
    internal static class Stage2AnimationClips
    {
        internal const string Folder = "Assets/Art/Characters/Hero/Animations/Stage2/";

        private const string Source = "F:/dsh_workspaces/NoRestfortheWickeds/动画资源提取/WickedAnimationValidation/Assets/Extracted/Animations/";

        private const string Bone = Stage1HeroSetupMenu.RootBonePath;

        private static readonly SourceClip[] Manifest =
        {
            new SourceClip("shared/quickStepBack_258436e7.anim", "Dodge/QuickStep/quickStepBack.anim"),
            new SourceClip("shared/quickStepL135_d1145c1d.anim", "Dodge/QuickStep/quickStepL135.anim"),
            new SourceClip("shared/quickStepL_ab0720f7.anim", "Dodge/QuickStep/quickStepL.anim"),
            new SourceClip("shared/quickStepL45_ca99f777.anim", "Dodge/QuickStep/quickStepL45.anim"),
            new SourceClip("shared/quickStepFront_196c99f4.anim", "Dodge/QuickStep/quickStepFront.anim"),
            new SourceClip("shared/quickStepR45_21e4c4ad.anim", "Dodge/QuickStep/quickStepR45.anim"),
            new SourceClip("shared/quickStepR_fc991f05.anim", "Dodge/QuickStep/quickStepR.anim"),
            new SourceClip("shared/quickStepR135_4be1b864.anim", "Dodge/QuickStep/quickStepR135.anim"),
            new SourceClip("shared/combatRollBack_da0fa268.anim", "Dodge/Roll/combatRollBack.anim"),
            new SourceClip("shared/combatRollL135_dff77a40.anim", "Dodge/Roll/combatRollL135.anim", RotationRule.Remove),
            new SourceClip("shared/combatRollL90_3fb690d1.anim", "Dodge/Roll/combatRollL90.anim"),
            new SourceClip("shared/roll_ade710c6.anim", "Dodge/Roll/roll.anim"),
            new SourceClip("shared/combatRoll_8dc24383.anim", "Dodge/Roll/combatRoll.anim"),
            new SourceClip("shared/combatRollR90_5b5bcf78.anim", "Dodge/Roll/combatRollR90.anim"),
            new SourceClip("shared/combatRollR135_b54ab615.anim", "Dodge/Roll/combatRollR135.anim", RotationRule.Remove),
            new SourceClip("shared/combatRollBackToCombatIdle_e90a7080.anim", "Dodge/Roll/combatRollBackToCombatIdle.anim"),
            new SourceClip("shared/combatRollL135ToCombatIdle_57d550ee.anim", "Dodge/Roll/combatRollL135ToCombatIdle.anim"),
            new SourceClip("shared/combatRollL90ToCombatIdle_cbdae520.anim", "Dodge/Roll/combatRollL90ToCombatIdle.anim"),
            new SourceClip("shared/rollToIdle_fde6046d.anim", "Dodge/Roll/rollToIdle.anim"),
            new SourceClip("shared/combatRollToCombatIdle_2f4f85ac.anim", "Dodge/Roll/combatRollToCombatIdle.anim"),
            new SourceClip("shared/combatRollR90ToCombatIdle_8c121190.anim", "Dodge/Roll/combatRollR90ToCombatIdle.anim"),
            new SourceClip("shared/combatRollR135ToCombatIdle_5942e59a.anim", "Dodge/Roll/combatRollR135ToCombatIdle.anim"),
            new SourceClip("shared/combatFatRoll180_2b6e7b27.anim", "Dodge/FatRoll/combatFatRoll180.anim"),
            new SourceClip("shared/combatFatRollL135_6df7bc60.anim", "Dodge/FatRoll/combatFatRollL135.anim", RotationRule.Remove),
            new SourceClip("shared/combatFatRollL90_a4905391.anim", "Dodge/FatRoll/combatFatRollL90.anim"),
            new SourceClip("shared/combatFatRoll_47a5e3bc.anim", "Dodge/FatRoll/combatFatRoll.anim"),
            new SourceClip("shared/combatFatRollR90_c811dbc5.anim", "Dodge/FatRoll/combatFatRollR90.anim"),
            new SourceClip("shared/combatFatRollR135_f7383bba.anim", "Dodge/FatRoll/combatFatRollR135.anim", RotationRule.Remove),
            new SourceClip("shared/combatFatRoll180ToIdle_669ad6a5.anim", "Dodge/FatRoll/combatFatRoll180ToIdle.anim"),
            new SourceClip("shared/combatFatRollL135ToIdle_267ea4bc.anim", "Dodge/FatRoll/combatFatRollL135ToIdle.anim"),
            new SourceClip("shared/combatFatRollL90ToIdle_89dfc79c.anim", "Dodge/FatRoll/combatFatRollL90ToIdle.anim"),
            new SourceClip("shared/combatFatRollToIdle_8e912469.anim", "Dodge/FatRoll/combatFatRollToIdle.anim"),
            new SourceClip("shared/combatFatRollR90ToIdle_e0de0a8d.anim", "Dodge/FatRoll/combatFatRollR90ToIdle.anim"),
            new SourceClip("shared/combatFatRollR135ToIdle_92cdbe90.anim", "Dodge/FatRoll/combatFatRollR135ToIdle.anim"),
            new SourceClip("shared/autoJump_fb91b39c.anim", "Jump/autoJump.anim"),
            new SourceClip("shared/Take_001_92553a39.anim", "Jump/Take_001.anim"),
            new SourceClip("shared/Take_001__1__ab959b8f.anim", "Jump/Take_001__1_.anim"),
            new SourceClip("shared/landToRun_f8d7b032.anim", "Jump/landToRun.anim"),
            new SourceClip("shared/runToR180_918986a0.anim", "Turn/runToR180.anim", RotationRule.RemoveTwist),
            new SourceClip("shared/runToL180_651749ac.anim", "Turn/runToL180.anim", RotationRule.RemoveTwist),
            new SourceClip("combat/unarmed/idle/combatIdle_e178294a.anim", "Combat/combatIdle.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlow_ce7ee6d6.anim", "Combat/combatWalkSlow.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlow180_1cbc7ccc.anim", "Combat/combatWalkSlow180.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowR135_79bd4f72.anim", "Combat/combatWalkSlowR135.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowR90_a2c26de0.anim", "Combat/combatWalkSlowR90.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowR45_0e9fce24.anim", "Combat/combatWalkSlowR45.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowL45_8b627e5d.anim", "Combat/combatWalkSlowL45.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowL90_7514567b.anim", "Combat/combatWalkSlowL90.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkSlowL135_6d5152f9.anim", "Combat/combatWalkSlowL135.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFast_d75fa04f.anim", "Combat/combatWalkFast.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFast180_2671f660.anim", "Combat/combatWalkFast180.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastR135_33de7537.anim", "Combat/combatWalkFastR135.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastR90_8c4132b1.anim", "Combat/combatWalkFastR90.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastR45_1ec106dd.anim", "Combat/combatWalkFastR45.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastL45_cc115a16.anim", "Combat/combatWalkFastL45.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastL90_1cf76bdd.anim", "Combat/combatWalkFastL90.anim"),
            new SourceClip("combat/unarmed/walk/combatWalkFastL135_f6750a42.anim", "Combat/combatWalkFastL135.anim")
        };

        internal static Dictionary<string, AnimationClip> Import()
        {
            var clips = new Dictionary<string, AnimationClip>(Manifest.Length);
            foreach (SourceClip entry in Manifest)
            {
                if (!File.Exists(Source + entry.SourcePath))
                {
                    throw new FileNotFoundException("缺少冻结清单中的动画", Source + entry.SourcePath);
                }
            }

            foreach (SourceClip entry in Manifest)
            {
                string path = Folder + entry.Destination;
                Stage1WhiteboxSetupMenu.EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
                AnimationClip clip = ImportOne(entry, path);
                clips.Add(clip.name, clip);
            }

            return clips;
        }

        private static AnimationClip ImportOne(SourceClip entry, string path)
        {
            string source = Source + entry.SourcePath;
            string stamp = "Stage2Clip.v1/" + entry.Rotation + "/" + Digest(source) + "/";
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer != null && File.Exists(path) && importer.userData == stamp + Digest(path))
            {
                AnimationClip cached = Stage1HeroSetupMenu.LoadRequired<AnimationClip>(path);
                if (!EditorUtility.IsDirty(cached))
                {
                    ValidateClip(cached, entry);
                    return cached;
                }
            }

            if (File.Exists(path))
            {
                FileUtil.ReplaceFile(source, path);
            }
            else
            {
                FileUtil.CopyFileOrDirectory(source, path);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            AnimationClip clip = Stage1HeroSetupMenu.LoadRequired<AnimationClip>(path);
            clip.name = Path.GetFileNameWithoutExtension(path);
            CleanRoot(clip, entry.Rotation);
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = entry.Destination.StartsWith("Combat/", StringComparison.Ordinal);
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            ValidateClip(clip, entry);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
            importer = AssetImporter.GetAtPath(path);
            importer.userData = stamp + Digest(path);
            AssetDatabase.WriteImportSettingsIfDirty(path);
            return clip;
        }

        private static void ValidateClip(AnimationClip clip, SourceClip entry)
        {
            if (clip.isLooping != entry.Destination.StartsWith("Combat/", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"循环设置错误：{entry.Destination}");
            }

            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform) || binding.path != Bone)
                {
                    continue;
                }

                string property = binding.propertyName;
                bool euler = property.StartsWith("localEulerAngles", StringComparison.Ordinal);
                if (property.StartsWith("m_LocalPosition.", StringComparison.Ordinal)
                    || (entry.Rotation == RotationRule.Remove && property.StartsWith("m_LocalRotation.", StringComparison.Ordinal))
                    || (entry.Rotation != RotationRule.Keep && euler))
                {
                    throw new InvalidDataException($"{entry.Destination} 残留根骨曲线 {property}");
                }
            }

            if (entry.Rotation == RotationRule.RemoveTwist)
            {
                ValidateTurn(clip);
            }
        }

        private static void ValidateTurn(AnimationClip clip)
        {
            var curves = new AnimationCurve[4];
            var times = new SortedSet<float> { 0f, clip.length };
            for (int axis = 0; axis < curves.Length; axis++)
            {
                var binding = EditorCurveBinding.FloatCurve(Bone, typeof(Transform), "m_LocalRotation." + "xyzw"[axis]);
                curves[axis] = AnimationUtility.GetEditorCurve(clip, binding);
                if (curves[axis] == null)
                {
                    throw new InvalidDataException($"{clip.name} 缺少根骨四元数分量 {binding.propertyName}");
                }

                foreach (Keyframe key in curves[axis].keys)
                {
                    times.Add(key.time);
                }
            }

            Quaternion previous = Quaternion.identity;
            bool first = true;
            foreach (float time in times)
            {
                Quaternion q = ReadRotation(curves, time, true);
                double yaw = Math.Atan2(Math.Abs(q.y), Math.Abs(q.w)) * (360d / Math.PI);
                if (yaw > 0.1d || (!first && Quaternion.Dot(previous, q) < 0f))
                {
                    throw new InvalidDataException($"{clip.name} 在 {time:F6}s 的根骨 yaw 或半球连续性不符，yaw={yaw:G9}°");
                }

                previous = q;
                first = false;
            }
        }

        private static string Digest(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                return Convert.ToBase64String(hash.ComputeHash(stream));
            }
        }

        internal static void CleanRoot(AnimationClip clip, RotationRule rule, bool horizontal = true, bool vertical = true, bool bindPosition = false)
        {
            var changes = new Dictionary<EditorCurveBinding, AnimationCurve>();
            var quaternion = new AnimationCurve[4];
            var euler = new AnimationCurve[3];
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.path != Bone || binding.type != typeof(Transform))
                {
                    continue;
                }

                string property = binding.propertyName;
                if (property.StartsWith("m_LocalPosition.", StringComparison.Ordinal))
                {
                    if (property.EndsWith(".y", StringComparison.Ordinal) ? vertical : horizontal)
                    {
                        changes[binding] = bindPosition ? AnimationCurve.Constant(0f, clip.length, 0f) : null;
                    }
                }
                else if (rule != RotationRule.Keep && (property.StartsWith("m_LocalRotation.", StringComparison.Ordinal)
                    || property.StartsWith("localEulerAngles", StringComparison.Ordinal)))
                {
                    int axis = "xyzw".IndexOf(property[property.Length - 1]);
                    if (axis >= 0)
                    {
                        AnimationCurve[] rotation = property.StartsWith("m_LocalRotation.", StringComparison.Ordinal) ? quaternion : euler;
                        rotation[axis] = AnimationUtility.GetEditorCurve(clip, binding);
                        changes[binding] = null;
                    }
                }
            }

            if (rule == RotationRule.RemoveTwist && (Array.Exists(quaternion, curve => curve != null) || Array.Exists(euler, curve => curve != null)))
            {
                if (bindPosition)
                {
                    // Unity 6 逐分量合并四元数。先移除原组，避免不同键数的分量被临时配对。
                    var oldBindings = new List<EditorCurveBinding>();
                    foreach (var binding in changes.Keys)
                    {
                        if (!binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal))
                        {
                            oldBindings.Add(binding);
                        }
                    }

                    AnimationUtility.SetEditorCurves(clip, oldBindings.ToArray(), new AnimationCurve[oldBindings.Count]);
                }

                StripTwist(clip, quaternion, euler, changes, bindPosition);
            }

            var bindings = new EditorCurveBinding[changes.Count];
            var curves = new AnimationCurve[changes.Count];
            int index = 0;
            foreach (KeyValuePair<EditorCurveBinding, AnimationCurve> change in changes)
            {
                bindings[index] = change.Key;
                curves[index++] = change.Value;
            }

            if (index > 0)
            {
                AnimationUtility.SetEditorCurves(clip, bindings, curves);
            }
        }

        private static void StripTwist(AnimationClip clip, AnimationCurve[] quaternion, AnimationCurve[] euler,
            Dictionary<EditorCurveBinding, AnimationCurve> changes, bool mergeCoincident)
        {
            bool useQuaternion = Array.Exists(quaternion, curve => curve != null);
            AnimationCurve[] source = useQuaternion ? quaternion : euler;
            var times = new SortedSet<float> { 0f, clip.length };
            foreach (AnimationCurve curve in source)
            {
                if (curve != null)
                {
                    foreach (Keyframe key in curve.keys)
                    {
                        times.Add(key.time);
                    }
                }
            }

            for (int frame = 1; frame < clip.length * clip.frameRate; frame++)
            {
                times.Add(frame / clip.frameRate);
            }

            if (mergeCoincident)
            {
                var distinct = new SortedSet<float> { 0f, clip.length };
                float previousTime = 0f;
                foreach (float time in times)
                {
                    if (time - previousTime > 0.00001f && clip.length - time > 0.00001f)
                    {
                        distinct.Add(time);
                        previousTime = time;
                    }
                }

                times = distinct;
            }

            var keys = new Keyframe[4][];
            for (int axis = 0; axis < 4; axis++)
            {
                keys[axis] = new Keyframe[times.Count];
            }

            Quaternion twist = Quaternion.identity;
            Quaternion previous = Quaternion.identity;
            int index = 0;
            foreach (float time in times)
            {
                Quaternion q = ReadRotation(source, time, useQuaternion);
                float norm = Mathf.Sqrt(q.y * q.y + q.w * q.w);
                if (norm > 1e-6f)
                {
                    twist = new Quaternion(0f, q.y / norm, 0f, q.w / norm);
                }

                Quaternion swing = (q * Quaternion.Inverse(twist)).normalized;
                if (index > 0 && Quaternion.Dot(previous, swing) < 0f)
                {
                    swing = new Quaternion(-swing.x, -swing.y, -swing.z, -swing.w);
                }

                for (int axis = 0; axis < 4; axis++)
                {
                    keys[axis][index] = new Keyframe(time, swing[axis]);
                }

                previous = swing;
                index++;
            }

            WriteRotation(keys, changes);
        }

        private static Quaternion ReadRotation(AnimationCurve[] source, float time, bool quaternion)
        {
            float x = source[0]?.Evaluate(time) ?? 0f;
            float y = source[1]?.Evaluate(time) ?? 0f;
            float z = source[2]?.Evaluate(time) ?? 0f;
            return quaternion ? new Quaternion(x, y, z, source[3]?.Evaluate(time) ?? 1f).normalized : Quaternion.Euler(x, y, z);
        }

        private static void WriteRotation(Keyframe[][] keys, Dictionary<EditorCurveBinding, AnimationCurve> changes)
        {
            for (int axis = 0; axis < 4; axis++)
            {
                var curve = new AnimationCurve(keys[axis]);
                for (int key = 0; key < curve.length; key++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, key, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, key, AnimationUtility.TangentMode.Linear);
                }

                string property = "m_LocalRotation." + "xyzw"[axis];
                changes[EditorCurveBinding.FloatCurve(Bone, typeof(Transform), property)] = curve;
            }
        }

        internal enum RotationRule
        {
            Keep,
            Remove,
            RemoveTwist
        }

        private readonly struct SourceClip
        {
            internal string SourcePath { get; }

            internal string Destination { get; }

            internal RotationRule Rotation { get; }

            internal SourceClip(string sourcePath, string destination, RotationRule rotation = RotationRule.Keep)
            {
                SourcePath = sourcePath;
                Destination = destination;
                Rotation = rotation;
            }
        }
    }
}
