using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Editor;
using Game.Items;
using Game.UI;
using EdgeKind = Game.Characters.Controllers.CombatInputFrame.EdgeKind;
using Object = UnityEngine.Object;

namespace Game.Tests.EditMode
{
    public sealed class Stage3CombatEditModeTests
    {
        private const string Stage3Folder = Stage3CombatSetupMenu.ConfigFolder;

        private const float Dt = 1f / 60f;

        private const float ValueTolerance = 0.001f;

        private const float TimeTolerance = 0.00001f;

        private const float Q = 1f / 65536f;

        private static readonly Vector3 GroundOrigin = new Vector3(128f, 0f, 256f);

        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(_objects[i]);
            }

            _objects.Clear();
        }

        [Test]
        public void T22aControllerBindsActualClipsAndOnlyScalesTimedStates()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Stage3CombatSetupMenu.ControllerPath);
            var speed = Array.Find(controller.parameters, p => p.name == "ActionSpeed");
            Assert.That(speed.type, Is.EqualTo(AnimatorControllerParameterType.Float));
            Assert.That(speed.defaultFloat, Is.EqualTo(1f));
            AnimatorControllerLayer[] layers = controller.layers;
            foreach (CombatAnimationState id in Enum.GetValues(typeof(CombatAnimationState)))
            {
                bool add = id >= CombatAnimationState.FrontMidAdditive;
                string layer = add ? "HitDirection" : id >= CombatAnimationState.ShieldHeld ? "ShieldUpper" : "Base Layer";
                var state = Array.Find(Array.Find(layers, l => l.name == layer).stateMachine.states, v => v.state.name == id.ToString()).state;
                Assert.That(state, Is.Not.Null, id.ToString());
                Assert.That(state.motion, Is.InstanceOf<AnimationClip>());
                Assert.That(state.speed, Is.EqualTo(1f));
                bool scaled = id != CombatAnimationState.Death && id != CombatAnimationState.KnockdownHold
                    && (id < CombatAnimationState.ShieldHeld || id >= CombatAnimationState.BlockHit);
                Assert.That(state.speedParameterActive, Is.EqualTo(scaled), state.name);
                if (scaled)
                {
                    Assert.That(state.speedParameter, Is.EqualTo(add ? "DirectionSpeed" : "ActionSpeed"));
                }
            }

            foreach (string name in new[] { "GroundArmed", "GroundArmedCombat", "Stealth", "Airborne" })
            {
                var state = Array.Find(layers[0].stateMachine.states, v => v.state.name == name).state;
                Assert.That(state.speedParameterActive, Is.False);
                Assert.That(state.speed, Is.EqualTo(1f));
            }

            var upper = Array.Find(layers, l => l.name == "ShieldUpper");
            Assert.That(upper.blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
            var mask = upper.avatarMask;
            bool socket = false;
            for (int i = 0; i < mask.transformCount; i++)
            {
                string path = mask.GetTransformPath(i);
                if (path.EndsWith("/LeftHandShieldSocket", StringComparison.Ordinal))
                {
                    socket = mask.GetTransformActive(i);
                }

                if (path.EndsWith("root_JNT", StringComparison.Ordinal) || path.Contains("/leg") || path.Contains("/armR1_"))
                {
                    Assert.That(mask.GetTransformActive(i), Is.False, path);
                }
            }

            Assert.That(socket, Is.True);
        }

        [Test]
        public void T24TwoAssembliesPreserveGuidsSubassetsSceneAndLegacyBytes()
        {
            var legacy = LegacyHashes();
            Stage3CombatSetupMenu.Setup();
            Stage3WhiteboxSetupMenu.Setup();
            var first = AssemblyIdentity();
            string[] objects = SceneObjects();
            Stage3CombatSetupMenu.Setup();
            Stage3WhiteboxSetupMenu.Setup();
            var second = AssemblyIdentity();
            CollectionAssert.AreEquivalent(first, second);
            CollectionAssert.AreEqual(objects, SceneObjects());
            CollectionAssert.AreEquivalent(legacy, LegacyHashes());
            TestContext.Out.WriteLine($"Stage3 GUID/local ID entries={first.Count}, scene objects={objects.Length}, old asset hashes={legacy.Count}");
        }

        [Test]
        public void T24EveryNonAdditiveClipKeepsTheRootWithinFiveCentimetres()
        {
            const string bone = "Skeleton_GRP/root_JNT";
            var checkedPaths = new HashSet<string>();
            float largest = 0f;
            foreach (Stage3AnimationClips.Id id in Enum.GetValues(typeof(Stage3AnimationClips.Id)))
            {
                var entry = Stage3AnimationClips.Manifest[(int)id];
                bool additive = id >= Stage3AnimationClips.Id.FrontAdd && id <= Stage3AnimationClips.Id.RightAdd;
                Assert.That(entry.Additive, Is.EqualTo(additive), entry.Path);
                if (additive || !checkedPaths.Add(entry.Path))
                {
                    continue;
                }

                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Stage3AnimationClips.Folder + entry.Path);
                Assert.That(clip, Is.Not.Null, entry.Path);
                var times = new SortedSet<float> { 0f, clip.length };
                var curves = new AnimationCurve[2];
                for (int axis = 0; axis < curves.Length; axis++)
                {
                    var binding = EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalPosition." + "xz"[axis]);
                    curves[axis] = AnimationUtility.GetEditorCurve(clip, binding);
                    if (curves[axis] != null)
                    {
                        foreach (var key in curves[axis].keys)
                        {
                            times.Add(key.time);
                        }
                    }
                }

                for (int i = 1; i < clip.length * 120f; i++)
                {
                    times.Add(i / 120f);
                }

                foreach (float time in times)
                {
                    var offset = new Vector2(curves[0]?.Evaluate(time) ?? 0f, curves[1]?.Evaluate(time) ?? 0f);
                    Assert.That(offset.magnitude, Is.LessThanOrEqualTo(0.05f), entry.Path);
                    largest = Mathf.Max(largest, offset.magnitude);
                    if (id == Stage3AnimationClips.Id.WindupC1)
                    {
                        Assert.That(entry.Root, Is.EqualTo(Stage3AnimationClips.RootRule.XZ));
                        Assert.That(offset, Is.EqualTo(Vector2.zero));
                    }
                }
            }

            Assert.That(checkedPaths.Count, Is.EqualTo(69));
            TestContext.Out.WriteLine($"Stage 3 non-additive root XZ: clips={checkedPaths.Count}, maximum={largest:F8} m");
        }

        [Test]
        public void T24ManifestBindingsMatchOriginalClipsAndEveryTrackCoversItsExactWindow()
        {
            var paths = new HashSet<string>();
            var entries = Stage3AnimationClips.Manifest;
            Assert.That(entries.Length, Is.EqualTo(75));
            string spec = File.ReadAllText("Docs/Stage3_Combat_Spec.md");
            var sourceIds = new HashSet<(string cab, long pathId)>();
            foreach (var entry in entries)
            {
                Assert.That(sourceIds.Add((entry.Cab, entry.PathId)), Is.True, entry.Path);
                var cab = Regex.Match(spec, @"\| ([DQPWS]) \| `" + Regex.Escape(entry.Cab) + @"` \|");
                Assert.That(cab.Success, Is.True, entry.Cab);
                string rule = entry.Root == Stage3AnimationClips.RootRule.Keep ? "保持"
                    : entry.Root == Stage3AnimationClips.RootRule.XZ ? "XZ" : "XZ+Y位";
                string row = cab.Groups[1].Value + " / `" + entry.PathId + "` | ";
                string end = (entry.Loop ? "是" : "否") + " | `" + entry.Path + "` | " + rule + " |";
                Assert.That(Regex.IsMatch(spec, Regex.Escape(row) + @"[^\r\n]*" + Regex.Escape(end)), Is.True, entry.Path);
            }
            using (var sources = new Stage3AnimationClips())
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Stage3AnimationClips.Folder + entry.Path);
                    Assert.That(clip, Is.Not.Null, entry.Path);
                    Assert.That(clip.isLooping, Is.EqualTo(entry.Loop), entry.Path);
                    if (paths.Add(entry.Path))
                    {
                        CheckRootAndSkeleton(sources.Raw((Stage3AnimationClips.Id)i), clip, entry.Root);
                    }
                }
            }

            Assert.That(paths.Count, Is.EqualTo(73));
            string[] attacks = AssetDatabase.FindAssets("t:AttackDefinition", new[] { Stage3Folder + "Attacks" });
            Assert.That(attacks.Length, Is.EqualTo(20));
            int tracks = 0;
            foreach (string guid in attacks)
            {
                var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                Assert.That(attack.IsValid(), Is.True, attack.name);
                for (int i = 0; i < attack.TrackCount; i++)
                {
                    Assert.That(attack.TryGetTrack(i, out var track), Is.True);
                    var keys = track.PoseKeys;
                    Assert.That(keys[0].Time, Is.EqualTo(track.Start));
                    Assert.That(keys[keys.Length - 1].Time, Is.EqualTo(track.End));
                    for (int k = 1; k < keys.Length; k++)
                    {
                        Assert.That(keys[k].Time - keys[k - 1].Time, Is.InRange(float.Epsilon, 1f / 120f + 0.000001f));
                        Assert.That(Quaternion.Dot(keys[k].Rotation, keys[k].Rotation), Is.EqualTo(1f).Within(TimeTolerance));
                    }

                    Assert.That(Vector3.Distance(keys[0].Position, keys[keys.Length - 1].Position), Is.GreaterThan(0.0001f), attack.name);
                    tracks++;
                }
            }

            Assert.That(tracks, Is.EqualTo(17));
        }

        [Test]
        public void T24LoadoutsKeepTwelveSlotsSourceBindingsAndSeparateShieldViews()
        {
            var sword = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Stage3Folder + "Weapons/BloodRustedSword.asset");
            var wood = AssetDatabase.LoadAssetAtPath<ShieldDefinition>(Stage3Folder + "Shields/WoodenShield.asset");
            var great = AssetDatabase.LoadAssetAtPath<ShieldDefinition>(Stage3Folder + "Shields/GlacialGreatshield.asset");
            Assert.That(sword.IsValid() && wood.IsValid() && great.IsValid(), Is.True);
            Assert.That(wood.ShieldView, Is.Not.SameAs(great.ShieldView));
            Assert.That(wood.BlockHitClip, Is.SameAs(great.BlockHitClip));
            Assert.That(sword.BladeHalfExtents, Is.EqualTo(new Vector3(3538f, 41156f, 1310f) * Q));
            var slots = new[]
            {
                AttackDefinition.Move.A1Windup, AttackDefinition.Move.B1Windup, AttackDefinition.Move.C1Windup,
                AttackDefinition.Move.RunA1, AttackDefinition.Move.RunB1, AttackDefinition.Move.RunC1,
                AttackDefinition.Move.RunA1, AttackDefinition.Move.RunB1, AttackDefinition.Move.RunC1,
                AttackDefinition.Move.A2Windup, AttackDefinition.Move.B2, AttackDefinition.Move.C2
            };
            for (int i = 0; i < slots.Length; i++)
            {
                Assert.That(sword.GetAttack((AttackRoute)(i / 3), i % 3).MoveId, Is.EqualTo(slots[i]));
            }

            var old = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Stage2HeroSetupMenu.InputPath);
            var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Stage3CombatSetupMenu.InputPath);
            foreach (InputAction action in old)
            {
                var copy = input.FindAction(action.id);
                Assert.That(copy, Is.Not.Null);
                foreach (InputBinding binding in action.bindings)
                {
                    Assert.That(Array.Exists(copy.bindings.ToArray(), b => b.id == binding.id && b.path == binding.path
                        && b.groups == binding.groups && b.processors == binding.processors), Is.True, action.name);
                }
            }

            string[] names = { "Attack", "Offhand", "Parry" };
            string[] keyboard = { "<Mouse>/leftButton", "<Mouse>/rightButton", "<Keyboard>/f" };
            string[] pad = { "<Gamepad>/buttonWest", "<Gamepad>/leftShoulder", "<Gamepad>/leftTrigger" };
            for (int i = 0; i < names.Length; i++)
            {
                var action = input.FindAction("Player/" + names[i], true);
                Assert.That(action.type, Is.EqualTo(InputActionType.Button));
                Assert.That(Array.FindAll(action.bindings.ToArray(), b => b.path == keyboard[i] && b.groups.Contains("Keyboard&Mouse")).Length, Is.EqualTo(1));
                Assert.That(Array.FindAll(action.bindings.ToArray(), b => b.path == pad[i] && b.groups.Contains("Gamepad")).Length, Is.EqualTo(1));
            }
        }

        [Test]
        public void T24BakedSocketMatchesSimultaneousRawRootAtEveryKey()
        {
            var rig = PrefabUtility.LoadPrefabContents(Stage3CombatSetupMenu.HeroPrefab);
            try
            {
                Transform model = rig.transform.Find("Presentation/Model");
                Transform root = model.Find("Skeleton_GRP/root_JNT");
                Transform socket = rig.GetComponentInChildren<WeaponComponent>(true).transform.parent;
                Assert.That(socket.name, Is.EqualTo("RightHandWeaponSocket"));
                Assert.That(socket.parent.name, Is.EqualTo("armR1_hand_weapon_socket"));
                Assert.That(Quaternion.Angle(socket.rotation, rig.transform.rotation), Is.LessThanOrEqualTo(0.05f));
                Matrix4x4 bind = rig.transform.worldToLocalMatrix * root.localToWorldMatrix;
                Quaternion orientation = Quaternion.Inverse(rig.transform.rotation) * root.rotation;
                Transform[] bones = model.GetComponentsInChildren<Transform>(true);
                Pose[] rest = Array.ConvertAll(bones, t => new Pose(t.localPosition, t.localRotation));
                Vector3[] scales = Array.ConvertAll(bones, t => t.localScale);
                using (var raw = new Stage3AnimationClips())
                {
                    foreach (string guid in AssetDatabase.FindAssets("t:AttackDefinition", new[] { Stage3Folder + "Attacks" }))
                    {
                        var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                        var source = raw.Raw(Stage3CombatAnimator.Motions[(int)attack.MoveId]);
                        for (int b = 0; b < bones.Length; b++)
                        {
                            bones[b].SetLocalPositionAndRotation(rest[b].position, rest[b].rotation);
                            bones[b].localScale = scales[b];
                        }

                        for (int i = 0; i < attack.TrackCount; i++)
                        {
                            attack.TryGetTrack(i, out var track);
                            foreach (var key in track.PoseKeys)
                            {
                                source.SampleAnimation(model.gameObject, key.Time);
                                Vector3 expected = bind.MultiplyPoint3x4(root.InverseTransformPoint(socket.position));
                                Quaternion rotation = orientation * Quaternion.Inverse(root.rotation) * socket.rotation;
                                Assert.That(Vector3.Distance(expected, key.Position), Is.LessThanOrEqualTo(0.00001f), attack.name);
                                Assert.That(Quaternion.Angle(rotation.normalized, key.Rotation), Is.LessThanOrEqualTo(0.05f), attack.name);
                            }
                        }
                    }
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rig);
            }
        }

        private static void CheckRootAndSkeleton(AnimationClip raw, AnimationClip clip, Stage3AnimationClips.RootRule rule)
        {
            Assert.That(clip.length, Is.EqualTo(raw.length).Within(TimeTolerance), clip.name);
            var original = new HashSet<EditorCurveBinding>(AnimationUtility.GetCurveBindings(raw));
            var rotations = new AnimationCurve[4];
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.path != "Skeleton_GRP/root_JNT" || binding.type != typeof(Transform))
                {
                    Assert.That(original.Remove(binding), Is.True, clip.name + "/" + binding.path);
                    var before = AnimationUtility.GetEditorCurve(raw, binding);
                    var after = AnimationUtility.GetEditorCurve(clip, binding);
                    Assert.That(after.length, Is.EqualTo(before.length), clip.name + "/" + binding.path);
                    float t = raw.length * 0.5f;
                    Assert.That(after.Evaluate(t), Is.EqualTo(before.Evaluate(t)).Within(TimeTolerance), clip.name + "/" + binding.path);
                    continue;
                }

                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                string property = binding.propertyName;
                if (property.StartsWith("m_LocalPosition.", StringComparison.Ordinal) && rule != Stage3AnimationClips.RootRule.Keep
                    && (rule == Stage3AnimationClips.RootRule.XYZ || !property.EndsWith(".y", StringComparison.Ordinal)))
                {
                    foreach (Keyframe key in curve.keys)
                    {
                        Assert.That(key.value, Is.EqualTo(curve[0].value).Within(TimeTolerance), clip.name);
                    }
                }

                if (property.StartsWith("m_LocalRotation.", StringComparison.Ordinal))
                {
                    rotations["xyzw".IndexOf(property[property.Length - 1])] = curve;
                }
            }

            original.RemoveWhere(b => b.path == "Skeleton_GRP/root_JNT" && b.type == typeof(Transform));
            Assert.That(original, Is.Empty, clip.name);
            if (rotations[3] != null)
            {
                Quaternion last = Quaternion.identity;
                foreach (Keyframe key in rotations[3].keys)
                {
                    var q = new Quaternion(rotations[0].Evaluate(key.time), rotations[1].Evaluate(key.time),
                        rotations[2].Evaluate(key.time), key.value).normalized;
                    Assert.That(Mathf.Abs(q.y), Is.LessThanOrEqualTo(0.0001f), clip.name);
                    Assert.That(Quaternion.Dot(q, last), Is.GreaterThanOrEqualTo(0f), clip.name);
                    last = q;
                }
            }
        }

        private static List<string> AssemblyIdentity()
        {
            var identities = new List<string>();
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || AssetDatabase.IsValidFolder(path)
                    || (!path.Contains("Stage3") && path != Stage3CombatSetupMenu.MaskPath))
                {
                    continue;
                }

                if (path.Contains("/Scripts/") || path.Contains("/Tests/"))
                {
                    continue;
                }

                if (path.EndsWith(".unity", StringComparison.Ordinal))
                {
                    identities.Add(path + "|" + AssetDatabase.AssetPathToGUID(path));
                    continue;
                }

                Object[] members = AssetDatabase.LoadAllAssetsAtPath(path);
                var unique = new HashSet<string>();
                foreach (var item in members)
                {
                    Assert.That(item, Is.Not.Null, path);
                    Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out string guid, out long id), Is.True);
                    string key = path + "|" + item.name + "|" + guid + "|" + id;
                    Assert.That(unique.Add(key), Is.True);
                    identities.Add(key);
                }

                if (path.EndsWith(".prefab", StringComparison.Ordinal))
                {
                    CheckReferences(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                }
            }

            return identities;
        }

        private static string[] SceneObjects()
        {
            Scene scene = SceneManager.GetSceneByPath(Stage3WhiteboxSetupMenu.ScenePath);
            bool open = scene.isLoaded;
            if (!open)
            {
                scene = EditorSceneManager.OpenScene(Stage3WhiteboxSetupMenu.ScenePath, OpenSceneMode.Additive);
            }
            try
            {
                var names = new List<string>();
                var root = scene.GetRootGameObjects();
                Assert.That(root.Length, Is.EqualTo(1));
                CheckReferences(root[0]);
                Assert.That(root[0].GetComponentsInChildren<CharacterSimulationManager>(true).Length, Is.EqualTo(1));
                Assert.That(root[0].GetComponentsInChildren<PlayerHUDView>(true).Length, Is.EqualTo(1));
                Assert.That(root[0].GetComponentsInChildren<CharacterHUDView>(true).Length, Is.EqualTo(1));
                foreach (Transform transform in root[0].GetComponentsInChildren<Transform>(true))
                {
                    names.Add(AnimationUtility.CalculateTransformPath(transform, root[0].transform));
                }

                Assert.That(new HashSet<string>(names).Count, Is.EqualTo(names.Count));
                names.Sort(StringComparer.Ordinal);
                return names.ToArray();
            }
            finally
            {
                if (!open)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void CheckReferences(GameObject root)
        {
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                Assert.That(component, Is.Not.Null, root.name);
                using (var data = new SerializedObject(component))
                {
                    var p = data.GetIterator();
                    while (p.Next(true))
                    {
                        if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceInstanceIDValue != 0)
                        {
                            Assert.That(p.objectReferenceValue, Is.Not.Null, component.name + "." + p.propertyPath);
                        }
                    }
                }
            }
        }

        private static List<string> LegacyHashes()
        {
            var result = new List<string>();
            using (var sha = SHA256.Create())
            {
                foreach (string dir in new[] { "Assets/GameData", "Assets/Prefabs", "Assets/Scenes", "Assets/Art" })
                {
                    foreach (string path in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        if (!path.Contains("Stage3") && !path.Contains("ShieldUpper"))
                        {
                            using (var stream = File.OpenRead(path))
                            {
                                result.Add(path + "|" + Convert.ToBase64String(sha.ComputeHash(stream)));
                            }
                        }
                    }
                }
            }

            return result;
        }

        [TestCase(-5f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(50f, 0.20f)]
        [TestCase(125f, 0.35f)]
        [TestCase(200f, 0.50f)]
        [TestCase(400f, 0.70f)]
        [TestCase(900f, 0.70f)]
        public void ArmorInterpolatesAndClamps(float armor, float expected)
        {
            Assert.That(Config<CombatConfig>().EvaluateArmorResistance(armor), Is.EqualTo(expected).Within(ValueTolerance));
        }

        [TestCase(14f, 0f, false, 0f, 14f)]
        [TestCase(14f, 50f, false, 160f, 11.2f)]
        [TestCase(14f, 200f, false, 0f, 7f)]
        [TestCase(14f, 400f, false, 0f, 4.2f)]
        [TestCase(14f, 50f, true, 40f, 7.168f)]
        [TestCase(14f, 50f, true, 160f, 4.256f)]
        [TestCase(14f, 200f, true, 160f, 2.66f)]
        [TestCase(0.2f, 200f, true, 160f, 1f)]
        [TestCase(0f, 200f, true, 160f, 0f)]
        public void T10DamageUsesTwoIndependentResistances(float raw, float body, bool blocked, float shield, float expected)
        {
            CombatConfig combat = Config<CombatConfig>();
            combat.GetArmorPenetration(1, out float flat, out float percent);
            Assert.That(flat, Is.Zero);
            Assert.That(percent, Is.Zero);
            Assert.That(CombatConfig.EffectiveArmor(100f, 20f, 0.25f), Is.EqualTo(60f));
            Assert.That(combat.EvaluateDamage(raw, 0f, body, blocked, shield), Is.EqualTo(expected).Within(ValueTolerance));
        }

        [TestCase(0f, 0f, 0f, 0)]
        [TestCase(0.5f, 25f, 5f, 1)]
        [TestCase(1f, 100f, 10f, 1)]
        [TestCase(2f, 125f, 25f, 2)]
        [TestCase(3f, 150f, 50f, 3)]
        [TestCase(4f, 175f, 80f, 4)]
        [TestCase(5f, 200f, 120f, 5)]
        [TestCase(100f, 200f, 120f, 5)]
        [TestCase(-1f, 0f, 0f, 0)]
        public void T11PoiseUsesRawDamageAndCeilingLevel(float p, float interruption, float stagger, int level)
        {
            Config<PoiseConfig>().EvaluatePoise(p, 0f, out float i, out float s);
            Assert.That(i, Is.EqualTo(interruption).Within(ValueTolerance));
            Assert.That(s, Is.EqualTo(stagger).Within(ValueTolerance));
            Assert.That(PoiseConfig.ClampPoiseLevelValue(p), Is.EqualTo(level));
        }

        [TestCase(0f, 125f, 25f)]
        [TestCase(1f, 102.5f, 22.5f)]
        [TestCase(2f, 80f, 20f)]
        [TestCase(3f, 57.5f, 16.25f)]
        [TestCase(4f, 35f, 12.5f)]
        [TestCase(5f, 12.5f, 7.5f)]
        public void T11EachSlotUsesItsOwnResistance(float defense, float interruption, float stagger)
        {
            PoiseConfig poise = Config<PoiseConfig>();
            poise.EvaluatePoise(2f, defense, out float i, out float s);
            Assert.That(i, Is.EqualTo(interruption).Within(ValueTolerance));
            Assert.That(s, Is.EqualTo(stagger).Within(ValueTolerance));
            poise.EvaluatePoise(0f, defense, 25f, out i, out s);
            Assert.That(i, Is.Zero);
            Assert.That(s, Is.EqualTo(stagger).Within(ValueTolerance));
        }

        [Test]
        public void T11ZeroStaggerSuppressesPositiveInterruption()
        {
            PoiseConfig poise = Config<PoiseConfig>();
            var data = new SerializedObject(poise);
            SerializedProperty keys = data.FindProperty("_staggerDamageCurve");
            for (int i = 0; i < keys.arraySize; i++)
            {
                SerializedProperty key = keys.GetArrayElementAtIndex(i);
                key.vector2Value = new Vector2(key.vector2Value.x, 0f);
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(poise.IsValid(), Is.True);
            poise.EvaluatePoise(2f, 0f, out float interruption, out float stagger);
            Assert.That(stagger, Is.Zero);
            Assert.That(interruption, Is.Zero);
        }

        [TestCase(0.199f, true)]
        [TestCase(0.200f, true)]
        [TestCase(0.201f, false)]
        public void T01OffhandReleaseUsesRawInclusiveBoundary(float duration, bool parry)
        {
            PlayerInputComponent input = NewObject("副手输入").AddComponent<PlayerInputComponent>();
            Inject(input, offhand: true);
            CombatInputFrame start = input.Sample(Dt).Combat;
            Inject(input);
            CombatInputFrame release = input.Sample(duration).Combat;
            Assert.That(start.OffhandPressed && start.OffhandHeld, Is.True);
            Assert.That(release.OffhandReleased, Is.True);
            Assert.That(release.ParryPressed, Is.EqualTo(parry));
            Assert.That(release.BlockPressed, Is.EqualTo(!parry));
            Assert.That(release.BlockReleased, Is.EqualTo(!parry));
            Assert.That(release.BlockHeld || release.OffhandHeld, Is.False);
            Assert.That(release.GetEdge(release.EdgeCount - 1).RawTime - start.GetEdge(0).RawTime,
                Is.EqualTo(duration).Within(TimeTolerance));
            Assert.That(input.Sample(Dt).Combat.EdgeCount, Is.Zero);
        }

        [Test]
        public void T01ContinuousHoldRaisesOnceAndSameFrameRepressPreservesRelease()
        {
            PlayerInputComponent input = NewObject("持盾").AddComponent<PlayerInputComponent>();
            Inject(input, offhand: true);
            input.Sample(Dt);
            Assert.That(input.Sample(0.200f).Combat.BlockHeld, Is.False);
            CombatInputFrame raised = input.Sample(0.001f).Combat;
            Assert.That(raised.BlockPressed && raised.BlockHeld, Is.True);
            Assert.That(input.Sample(Dt).Combat.EdgeCount, Is.Zero);
            Inject(input);
            Inject(input, offhand: true);
            CombatInputFrame repressed = input.Sample(Dt).Combat;
            Assert.That(repressed.OffhandHeld && repressed.OffhandReleased && repressed.BlockReleased, Is.True);
            Assert.That(repressed.ParryPressed || repressed.BlockHeld, Is.False);
            Assert.That(repressed.GetEdge(0).Kind, Is.EqualTo(EdgeKind.OffhandReleased | EdgeKind.BlockReleased));
            Assert.That(repressed.GetEdge(1).Kind, Is.EqualTo(EdgeKind.OffhandPressed));
        }

        [Test]
        public void T02SameFrameTapEarlyReleaseAndNewPressRetainDistinctIds()
        {
            PlayerInputComponent input = NewObject("攻击序号").AddComponent<PlayerInputComponent>();
            Inject(input, attack: true);
            Inject(input);
            CombatInputFrame tap = input.Sample(Dt).Combat;
            Assert.That(tap.AttackPressed && tap.AttackReleased && !tap.AttackHeld, Is.True);
            Assert.That(tap.AttackPressId, Is.EqualTo(1u));
            Assert.That(tap.GetEdge(0).AttackPressId, Is.EqualTo(tap.GetEdge(1).AttackPressId));
            Inject(input, attack: true);
            CombatInputFrame held = input.Sample(Dt).Combat;
            uint requestId = held.AttackPressId;
            Assert.That(requestId, Is.EqualTo(2u));
            CombatInputFrame continuous = input.Sample(Dt).Combat;
            Assert.That(continuous.AttackHeld && continuous.AttackPressId == requestId, Is.True);
            Inject(input);
            CombatInputFrame early = input.Sample(Dt).Combat;
            Assert.That(early.AttackHeld && early.AttackPressId == requestId, Is.False);
            Assert.That(early.AttackPressId, Is.EqualTo(requestId));
            Inject(input, attack: true);
            Inject(input);
            Inject(input, attack: true);
            CharacterControlInput next = input.Sample(Dt);
            Assert.That(next.Combat.AttackHeld && next.Combat.AttackPressId == requestId, Is.False);
            Assert.That(next.Combat.GetEdge(0).AttackPressId, Is.EqualTo(3u));
            Assert.That(next.Combat.GetEdge(1).Kind, Is.EqualTo(EdgeKind.AttackReleased));
            Assert.That(next.Combat.GetEdge(2).AttackPressId, Is.EqualTo(4u));
            Assert.That(tap.GetEdge(1).AttackPressId, Is.EqualTo(1u));
            Assert.That(next.WithoutStealth().Combat.GetEdge(2).Order, Is.EqualTo(2));
            Assert.That(next.WithoutEdges().Combat.AttackPressId, Is.EqualTo(4u));
            Assert.That(next.WithoutEdges().Combat.AttackHeld, Is.True);
            Assert.That(next.WithoutEdges().Combat.EdgeCount, Is.Zero);
            input.RebuildBaseline();
            Assert.That(input.Current.Combat.AttackPressId, Is.EqualTo(4u));
            Assert.That(input.Sample(Dt).Combat.AttackHeld, Is.False);
            Inject(input);
            Assert.That(input.Sample(Dt).Combat.EdgeCount, Is.Zero);
            Inject(input, attack: true);
            Assert.That(input.Sample(Dt).Combat.AttackPressId, Is.EqualTo(5u));
        }

        [Test]
        public void T01HardwareRebindGivesSharedControlToOffhandAndRetainsIndependentEdges()
        {
            var devices = new InputTestFixture();
            devices.Setup();
            GameObject root = null;
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                var gamepad = InputSystem.AddDevice<Gamepad>();
                var asset = Config<InputActionAsset>();
                InputActionMap map = asset.AddActionMap("Player");
                map.AddAction("Move", InputActionType.Value);
                map.AddAction("Sprint", InputActionType.Button);
                map.AddAction("Crouch", InputActionType.Button);
                map.AddAction("Attack", InputActionType.Button, "<Keyboard>/a");
                map.AddAction("Offhand", InputActionType.Button, "<Keyboard>/q");
                InputAction parry = map.AddAction("Parry", InputActionType.Button, "<Keyboard>/q");
                parry.AddBinding("<Keyboard>/f");
                parry.AddBinding("<Gamepad>/leftTrigger");
                root = new GameObject("同控件重绑");
                root.SetActive(false);
                var input = root.AddComponent<PlayerInputComponent>();
                SetReference(input, "_actions", asset);
                root.SetActive(true);
                input.ConfigureStage3Input(Config<CombatConfig>());
                devices.Press(keyboard.qKey);
                devices.Press(keyboard.fKey);
                devices.Release(keyboard.fKey);
                devices.Release(keyboard.qKey);
                CombatInputFrame frame = input.Sample(0.1f).Combat;
                Assert.That(frame.EdgeCount, Is.EqualTo(4));
                Assert.That(frame.GetEdge(0).Kind, Is.EqualTo(EdgeKind.OffhandPressed));
                Assert.That(frame.GetEdge(1).Kind, Is.EqualTo(EdgeKind.DedicatedParryPressed | EdgeKind.ParryPressed));
                Assert.That(frame.GetEdge(2).Kind, Is.EqualTo(EdgeKind.DedicatedParryReleased));
                Assert.That(frame.GetEdge(3).Kind, Is.EqualTo(EdgeKind.OffhandReleased | EdgeKind.ParryPressed));
                Assert.That(input.Sample(Dt).Combat.EdgeCount, Is.Zero);

                double start = devices.currentTime;
                devices.Press(keyboard.qKey, time: start + 0.020, queueEventOnly: true);
                devices.Press(gamepad.leftTrigger, time: start + 0.090, queueEventOnly: true);
                devices.Release(gamepad.leftTrigger, time: start + 0.200, queueEventOnly: true);
                devices.Release(keyboard.qKey, time: start + 0.221, queueEventOnly: true);
                devices.currentTime = start + 0.300;
                InputSystem.Update();
                CombatInputFrame timed = input.Sample(0.300f).Combat;
                Assert.That(timed.EdgeCount, Is.EqualTo(5));
                Assert.That(timed.GetEdge(1).Kind, Is.EqualTo(EdgeKind.DedicatedParryPressed | EdgeKind.ParryPressed));
                Assert.That(timed.GetEdge(3).Kind, Is.EqualTo(EdgeKind.BlockPressed));
                Assert.That(timed.GetEdge(4).Kind, Is.EqualTo(EdgeKind.OffhandReleased | EdgeKind.BlockReleased));
                Assert.That(timed.GetEdge(4).RawTime - timed.GetEdge(0).RawTime, Is.EqualTo(0.201).Within(TimeTolerance));
            }
            finally
            {
                Object.DestroyImmediate(root);
                devices.TearDown();
            }
        }

        [Test]
        public void FullInputBufferRetainsAllEdgesAndOverflowRebuildsTheBaseline()
        {
            PlayerInputComponent input = NewObject("边沿容量").AddComponent<PlayerInputComponent>();
            for (int i = 0; i < 32; i++)
            {
                Inject(input, attack: (i & 1) == 0);
            }

            CombatInputFrame full = input.Sample(Dt).Combat;
            Assert.That(full.EdgeCount, Is.EqualTo(32));
            Assert.That(full.AttackPressId, Is.EqualTo(16u));
            for (int i = 0; i < full.EdgeCount; i++)
            {
                Assert.That(full.GetEdge(i).Order, Is.EqualTo(i));
                Assert.That(full.GetEdge(i).AttackPressId, Is.EqualTo((uint)(i / 2 + 1)));
            }

            for (int i = 0; i < 33; i++)
            {
                Inject(input, attack: (i & 1) == 0);
            }

            CombatInputFrame overflow = input.Sample(Dt).Combat;
            Assert.That(input.EdgeOverflowCount, Is.EqualTo(1));
            Assert.That(overflow.EdgeCount, Is.Zero);
            Assert.That(overflow.AttackHeld, Is.False);
            Assert.That(overflow.AttackPressId, Is.EqualTo(16u));
        }

        [TestCase(AttackRoute.Normal, 0.25f, false, 0f, 0.010f, 15.65217f)]
        [TestCase(AttackRoute.Run, 0.75f, false, 0.23f, 0.28f, 10.8f)]
        [TestCase(AttackRoute.Quickstep, 0.75f, false, 0.23f, 0.28f, 10.8f)]
        [TestCase(AttackRoute.Normal, 0.25f, true, 0f, 0.010f, 15.65217f)]
        [TestCase(AttackRoute.Normal, 0.25f, true, 0.195f, 0.205f, 7.82609f)]
        [TestCase(AttackRoute.Normal, 0.25f, true, 0.200f, 0.210f, 0f)]
        [TestCase(AttackRoute.Normal, 0.25f, false, 0.25f, 0.30f, 0f)]
        public void T08AttackPreviewAndCommitShareAngularBudget(AttackRoute route, float first, bool windup,
            float from, float to, float expected)
        {
            Character hero = Hero();
            CharacterRotationComponent rotation = hero.Rotation;
            float budget = Config<CombatConfig>().GetAttackAngleBudget(first, from, to, route, windup);
            rotation.RequestFacingThisFrame(FacingSource.LockOn, Vector3.left, 720f);
            rotation.RequestAttackFacingThisFrame(Vector3.right, budget);
            Assert.That(rotation.PreviewAttackYaw(Vector3.right, budget), Is.EqualTo(expected).Within(0.05f));
            Assert.That(hero.transform.eulerAngles.y, Is.EqualTo(0f).Within(0.00001f));
            rotation.Tick(to - from);
            Assert.That(rotation.YawDegrees, Is.EqualTo(expected).Within(0.05f));
            Assert.That(hero.transform.eulerAngles.y, Is.EqualTo(expected).Within(0.05f));
        }

        [Test]
        public void AttackTakesShortestYawAndObeysGlobalBlockWhileOrdinaryActionKeepsSpeedCap()
        {
            CharacterRotationComponent rotation = Hero().Rotation;
            rotation.RequestAttackFacingThisFrame(Vector3.left, 15f);
            rotation.Tick(0.001f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(345f).Within(0.05f));
            rotation.BeginFrameIntent();
            rotation.RequestFacingThisFrame(FacingSource.Action, Vector3.right, 5000f);
            rotation.Tick(0.01f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(352.2f).Within(0.05f));
            rotation.BeginFrameIntent();
            rotation.BlockTurnThisFrame();
            rotation.RequestAttackFacingThisFrame(Vector3.right, 180f);
            Assert.That(rotation.PreviewAttackYaw(Vector3.right, 180f), Is.EqualTo(352.2f).Within(0.05f));
            rotation.Tick(1f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(352.2f).Within(0.05f));
        }

        [Test]
        public void BlockImpactCanOverdrawFromZeroAndPublishesOnlyCommittedChanges()
        {
            CharacterStaminaComponent stamina = Hero().Stamina;
            var changes = new List<Vector2>();
            float notifiedFreeze = 0f;
            bool locked = false;
            stamina.StaminaChanged += (current, max) =>
            {
                changes.Add(new Vector2(current, max));
                notifiedFreeze = stamina.GeneralFreeze;
                locked = stamina.DisableRun;
            };
            stamina.SetRunButtonHeld(true);
            Assert.That(stamina.SpendBlockImpact(50f), Is.Zero);
            Assert.That(locked, Is.True);
            Assert.That(notifiedFreeze, Is.EqualTo(0.55f).Within(TimeTolerance));
            Assert.That(stamina.SpendBlockImpact(10f), Is.EqualTo(-10f));
            Assert.That(notifiedFreeze, Is.EqualTo(0.84f).Within(TimeTolerance));
            stamina.FreezeRecovery(1.1f);
            stamina.FreezeRecovery(0.3f);
            Assert.That(stamina.GeneralFreeze, Is.EqualTo(1.1f).Within(TimeTolerance));
            stamina.SetInfiniteStamina(true);
            Assert.That(stamina.SpendBlockImpact(20f), Is.EqualTo(-10f));
            Assert.That(stamina.SpendBlockImpact(0f), Is.EqualTo(-10f));
            stamina.Tick(1.1f);
            Assert.That(changes.Count, Is.EqualTo(2));
            stamina.Tick(0.2f);
            Assert.That(changes[2].x, Is.EqualTo(-3f).Within(ValueTolerance));
            stamina.ResetComponent();
            stamina.ResetComponent();
            Assert.That(changes.Count, Is.EqualTo(5));
            Assert.That(changes[4], Is.EqualTo(new Vector2(50f, 50f)));
            stamina.SetInfiniteStamina(false);
            Assert.That(stamina.TrySpendStartup(13.5f, 0.50f, 7, false), Is.True);
            Assert.That(changes[5], Is.EqualTo(new Vector2(36.5f, 50f)));
            SetFloat(stamina.Config, "_maxStamina", 60f);
            stamina.ResetComponent();
            Assert.That(changes[6], Is.EqualTo(new Vector2(60f, 60f)));
        }

        [Test]
        public void HealthClampsDamageOrdersDeathOnceAndKeepsInstanceOverridesLocal()
        {
            Character hero = Hero();
            CharacterHealthComponent health = hero.GetComponent<CharacterHealthComponent>();
            HealthConfig template = Config<HealthConfig>();
            SetReference(health, "_config", template);
            SetBool(health, "_overrideMaxHP", true);
            SetFloat(health, "_maxHP", 80f);
            SetBool(health, "_overrideBodyArmor", true);
            SetFloat(health, "_bodyArmor", 50f);
            var events = new List<float>();
            health.HealthChanged += (current, max) =>
            {
                Assert.That(health.CurrentHP, Is.EqualTo(current));
                Assert.That(max, Is.EqualTo(80f));
                events.Add(current);
            };
            health.Died += () => events.Add(-1f);
            health.ResetComponent();
            Assert.That(health.ApplyDamage(14f), Is.EqualTo(14f));
            Assert.That(health.ApplyDamage(100f), Is.EqualTo(66f));
            Assert.That(health.ApplyDamage(20f), Is.Zero);
            health.ResetComponent();
            Assert.That(health.ApplyDamage(0f), Is.Zero);
            Assert.That(health.ApplyDamage(80f), Is.EqualTo(80f));
            Assert.That(events, Is.EqualTo(new[] { 80f, 66f, 0f, -1f, 80f, 0f, -1f }));
            Assert.That(health.BodyArmor, Is.EqualTo(50f));
            Assert.That(template.MaxHP, Is.EqualTo(100f));
            Assert.That(template.BodyArmor, Is.Zero);
        }

        [Test]
        public void MarkerUsesBoundCharacterUntilUnbound()
        {
            Character hero = Hero();
            var marker = NewObject("旧木桩").AddComponent<TargetableMarker>();
            Assert.That(marker.Faction, Is.EqualTo(Faction.Enemy));
            Assert.That(marker.IsAlive, Is.True);
            marker.BindCharacter(hero);
            Assert.That(marker.Owner, Is.SameAs(hero));
            Assert.That(marker.Faction, Is.EqualTo(hero.Faction));
            hero.HandleDied();
            Assert.That(marker.IsAlive, Is.False);
            marker.BindCharacter(null);
            Assert.That(marker.IsAlive, Is.True);
            Assert.That(marker.Faction, Is.EqualTo(Faction.Enemy));
        }

        [Test]
        public void OnlyResumedBlockSkipsWarmupAndOldSnapshotsDefaultCombat()
        {
            var request = new ActionRequest(ActionRequestKind.Block, DodgeVariant.None, ActionTypeFlags.Block, 45,
                Vector3.left, 1d, 7);
            Assert.That(request.SkipWarmup, Is.False);
            Assert.That(request.Attack.PressId, Is.Zero);
            var command = new AttackCommand(AttackRoute.Quickstep, 2, 9, null, null);
            var attack = new ActionRequest(ActionRequestKind.Attack, DodgeVariant.None, ActionTypeFlags.Melee,
                ActionConfig.AttackPriority, Vector3.right, 2d, 4, command);
            Assert.That(attack.Attack.PressId, Is.EqualTo(9u));
            Assert.That(attack.SkipWarmup, Is.False);
            ActionRequest resume = ActionRequest.ResumeBlock(Vector3.left, 3.25d, 17);
            Assert.That(resume.Kind, Is.EqualTo(ActionRequestKind.Block));
            Assert.That(resume.Type, Is.EqualTo(ActionTypeFlags.Block));
            Assert.That(resume.Priority, Is.EqualTo(45));
            Assert.That(resume.SkipWarmup, Is.True);
            Assert.That(resume.Direction, Is.EqualTo(Vector3.left));
            Assert.That(resume.InputTime, Is.EqualTo(3.25d));
            Assert.That(resume.SourceExecutionId, Is.EqualTo(17ul));
            var legacy = new ActionPresentationSnapshot(3, ActionRequestKind.Dodge, DodgeVariant.NormalRoll, Vector3.back, 1f, true);
            Assert.That(legacy.Combat.Phase, Is.EqualTo(CombatPresentationSnapshot.PhaseKind.None));
            Assert.That(new[] { ActionConfig.AutoJumpPriority, ActionConfig.AttackPriority, ActionConfig.ManualJumpPriority,
                ActionConfig.ParryPriority, ActionConfig.DodgePriority, ActionConfig.DerivedRollPriority, ActionConfig.BlockPriority,
                ActionConfig.TrainingBreakHeavyPriority }, Is.EqualTo(new[] { 10, 15, 20, 25, 30, 40, 45, 50 }));
        }

        [TestCase(AttackDefinition.Move.A1Windup, 2184, 31675, 50243, 50244)]
        [TestCase(AttackDefinition.Move.B1Windup, 2184, 28398, 43690, 43690)]
        [TestCase(AttackDefinition.Move.C1Windup, 4369, 29491, 42816, 42598)]
        [TestCase(AttackDefinition.Move.A2Windup, 2184, 40413, 55060, 54613)]
        public void WindupRetainsDistinctQEndpoints(AttackDefinition.Move move, int q11, int q12, int duration, int stateEnd)
        {
            AttackDefinition attack = Config<AttackDefinition>();
            SetInt(attack, "_move", (int)move);
            Assert.That(attack.IsWindup, Is.True);
            Assert.That(attack.Window11Start, Is.EqualTo(q11 * Q));
            Assert.That(attack.Window12Start, Is.EqualTo(q12 * Q));
            Assert.That(attack.Duration, Is.EqualTo(duration * Q));
            Assert.That(attack.StateEnd, Is.EqualTo(stateEnd * Q));
            Assert.That(attack.WindupEnd, Is.EqualTo(Mathf.Min(duration, stateEnd) * Q));
            Assert.That(attack.FirstActiveTime, Is.EqualTo(-1f));
            Assert.That(attack.TryGetTrack(0, out _), Is.False);
        }

        [Test]
        public void C2TrackGapAndAlternateWinOverWeaponSlotAndShareNoWritableKeys()
        {
            AttackDefinition c2 = BakedAttack(AttackDefinition.Move.C2);
            Assert.That(c2.IsValid(), Is.True);
            Assert.That(c2.TryGetTrack(0, out AttackDefinition.HitTrack first), Is.True);
            Assert.That(c2.TryGetTrack(1, out AttackDefinition.HitTrack second), Is.True);
            Assert.That(c2.TryGetTrack(2, out _), Is.False);
            Assert.That(first.Contains(12014 * Q), Is.True);
            Assert.That(first.Contains(18568 * Q), Is.False);
            Assert.That(second.Contains(37137 * Q - Q), Is.False);
            Assert.That(second.Contains(37137 * Q), Is.True);
            Assert.That(second.Contains(57890 * Q), Is.False);
            Assert.That(second.SubDamageId, Is.EqualTo(1));
            var sword = Config<WeaponDefinition>();
            SetSlot(sword, "_roll", 2, c2);
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Roll, 2, false, 0, out var main), Is.True);
            Assert.That(main.MoveCompoundingMod, Is.EqualTo(-6553 * Q));
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Roll, 2, false, 1, out var alternate), Is.True);
            Assert.That(alternate.MoveCompoundingMod, Is.Zero);
            Assert.That(alternate.PoiseDamageOffset, Is.EqualTo(1f));
            Assert.That(alternate.KickbackMulti, Is.EqualTo(1f));
            float mid = 0.5f * (first.PoseKeys[0].Time + first.PoseKeys[1].Time);
            Pose pose = first.EvaluatePose(mid);
            Assert.That(pose.position.x, Is.EqualTo(0.5f).Within(ValueTolerance));
            Assert.That(Quaternion.Angle(pose.rotation, Quaternion.identity), Is.LessThanOrEqualTo(0.05f));
            var data = new SerializedObject(c2);
            data.FindProperty("_tracks").GetArrayElementAtIndex(1).FindPropertyRelative("_subDamageId").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(c2.IsValid(), Is.False);
        }

        [Test]
        public void RunAndQuickstepCShareTimelineButKeepDistinctStrikeOverrides()
        {
            AttackDefinition delivery = BakedAttack(AttackDefinition.Move.RunC1);
            var sword = Config<WeaponDefinition>();
            SetSlot(sword, "_run", 2, delivery);
            SetSlot(sword, "_quickstep", 2, delivery);
            Assert.That(sword.GetAttack(AttackRoute.Quickstep, 2), Is.SameAs(sword.GetAttack(AttackRoute.Run, 2)));
            Assert.That(sword.GetAttack(AttackRoute.Normal, -1), Is.Null);
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Run, 2, false, 0, out var run), Is.True);
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Quickstep, 2, false, 0, out var quick), Is.True);
            Assert.That(run.MoveCompoundingMod, Is.EqualTo(13107 * Q));
            Assert.That(run.PoiseDamageOffset, Is.EqualTo(1f));
            Assert.That(quick.MoveCompoundingMod, Is.EqualTo(39321 * Q));
            Assert.That(quick.PoiseDamageOffset, Is.Zero);
            Assert.That(run.KickbackMulti, Is.EqualTo(1.5f));
            Assert.That(quick.KickbackMulti, Is.EqualTo(1.5f));
        }

        [Test]
        public void WindupNormalAndChargeResolveOnceAndLungeUsesFiveCumulativeKeys()
        {
            AttackDefinition light = BakedAttack(AttackDefinition.Move.A1);
            AttackDefinition charge = BakedAttack(AttackDefinition.Move.A1Charge);
            AttackDefinition windup = Config<AttackDefinition>();
            SetInt(windup, "_move", (int)AttackDefinition.Move.A1Windup);
            SetReference(windup, "_clip", light.Clip);
            SetReference(windup, "_normal", light);
            SetReference(windup, "_charge", charge);
            Assert.That(windup.IsValid(), Is.True);
            var sword = Config<WeaponDefinition>();
            SetSlot(sword, "_normal", 0, windup);
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Normal, 0, false, 0, out var normalStrike), Is.True);
            Assert.That(normalStrike.KickbackMulti, Is.EqualTo(1f));
            Assert.That(sword.TryGetEffectiveStrikeData(AttackRoute.Normal, 0, true, 0, out var chargeStrike), Is.True);
            Assert.That(chargeStrike.MoveCompoundingMod, Is.EqualTo(1f));
            Assert.That(chargeStrike.KickbackMulti, Is.EqualTo(2f));
            Assert.That(light.EvaluateLunge(0f), Is.Zero);
            Assert.That(light.EvaluateLunge(light.FirstActiveTime), Is.EqualTo(0.72f).Within(ValueTolerance));
            Assert.That(light.EvaluateLunge(light.LastActiveTime), Is.EqualTo(1.60f).Within(ValueTolerance));
            float settle = light.LastActiveTime + 0.18f * (light.Duration - light.LastActiveTime);
            Assert.That(light.EvaluateLunge(settle), Is.EqualTo(1.52f).Within(ValueTolerance));
            Assert.That(light.EvaluateLunge(light.Duration), Is.EqualTo(1.52f).Within(ValueTolerance));
        }

        [TestCase(31, 100f, 0f, 0f, 0.90f, 0.533325f, 0.466660f, 5436, 16384, 70997, 93934)]
        [TestCase(34, 150f, 0.083f, 0.25f, 0.50f, 0.200012f, 0.388885f, 5462, 16424, 101580, 107041)]
        public void ShieldsRetainSourceWindowsAndLevelZeroFallback(int type, float angle, float warmup, float release,
            float recovery, float zero, float five, int id13Start, int id13End, int successCancel, int successEnd)
        {
            var shield = Config<ShieldDefinition>();
            SetInt(shield, "_shieldType", type);
            Assert.That(shield.BlockFullAngle, Is.EqualTo(angle));
            Assert.That(shield.WarmupDuration, Is.EqualTo(warmup));
            Assert.That(shield.ReleaseDuration, Is.EqualTo(release));
            Assert.That(shield.StaminaRecoveryMultiplier, Is.EqualTo(recovery));
            Assert.That(shield.GetBlockReactionDuration(0), Is.EqualTo(zero).Within(TimeTolerance));
            Assert.That(shield.GetBlockReactionDuration(5), Is.EqualTo(five).Within(TimeTolerance));
            Assert.That(shield.GetBlockReactionDuration(3), Is.EqualTo(0.333328f).Within(TimeTolerance));
            Assert.That(shield.AttemptDuration, Is.EqualTo(54613 * Q));
            Assert.That(shield.SuccessDuration, Is.EqualTo((successEnd - 54613) * Q));
            AssertWindow(shield.AttemptWindows, 13, id13Start, id13End);
            AssertWindow(shield.AttemptWindows, 10, type == 31 ? 21845 : 17476, 54613);
            AssertWindow(shield.AttemptWindows, 2, type == 31 ? 27306 : 45875, 54613);
            AssertWindow(shield.SuccessWindows, 10, 55705, successEnd);
            AssertWindow(shield.SuccessWindows, 2, successCancel, successEnd);
            AssertWindow(shield.SuccessWindows, 4, type == 31 ? 70997 : 83011, successEnd, ActionTypeFlags.Melee);
            Assert.That(Config<CombatConfig>().GetBlockImpactCost(2f, shield.ShieldBlockStaminaMultiplier),
                Is.EqualTo(type == 31 ? 10f : 5f));
        }

        [Test]
        public void ParryWindowsAreHalfOpenAndKickIsIntegratedDistance()
        {
            CombatConfig combat = Config<CombatConfig>();
            Assert.That(combat.IsValid(), Is.True);
            Assert.That(combat.IsParryWindowOpen(0.099f), Is.False);
            Assert.That(combat.IsParryWindowOpen(0.100f), Is.True);
            Assert.That(combat.IsParryWindowOpen(0.299f), Is.True);
            Assert.That(combat.IsParryWindowOpen(0.300f), Is.False);
            SetInt(combat, "_parryMode", (int)CombatConfig.ParryTimingMode.Id13);
            Assert.That(combat.IsParryWindowOpen(0.082f), Is.False);
            Assert.That(combat.IsParryWindowOpen(0.083f), Is.True);
            Assert.That(combat.IsParryWindowOpen(0.249f), Is.True);
            Assert.That(combat.IsParryWindowOpen(0.250f), Is.False);
            Assert.That(combat.GetKickDisplacement(0.6f, 0.10f), Is.EqualTo(0.45f).Within(ValueTolerance));
            Assert.That(combat.GetKickDisplacement(0.6f, 0.20f), Is.EqualTo(0.60f).Within(ValueTolerance));
            Assert.That(Config<DeathConfig>().DeathDuration, Is.EqualTo(1.50f));
        }

        [Test]
        public void HurtboxClipsBladeToBodyHeightBeforeTestingRadius()
        {
            Character hero = Hero();
            var body = NewObject("圆柱收击体").AddComponent<CharacterHurtboxComponent>();
            body.Bind(hero);
            Assert.That(body.Owner, Is.SameAs(hero));
            var box = (BoxCollider)body.Receiver;
            Assert.That(box.isTrigger && box.enabled, Is.True);
            Assert.That(box.size.y, Is.EqualTo(122552 * Q));
            Assert.That(box.center.y, Is.EqualTo(box.size.y * 0.5f));
            float radius = 26214 * Q;
            Assert.That(body.IntersectsCylinder(new Vector3(radius, 0f, 0f), new Vector3(radius, 1f, 0f), 0f, 0f), Is.True,
                $"圆柱足点 {body.transform.position:R}，半径 {body.Radius:R}，高度 {body.Height:R}");
            Assert.That(body.IntersectsCylinder(new Vector3(radius, 1f, radius), new Vector3(radius, 0f, radius), 0f, 0f), Is.False);
            Assert.That(body.IntersectsCylinder(new Vector3(0f, 3f, 0f), new Vector3(2f, 1f, 0f), 0f, 0f), Is.False);
            Assert.That(body.IntersectsCylinder(new Vector3(-2f, 1f, 0f), new Vector3(2f, 1f, 0f), 0f, 0f), Is.True);
            body.SetReceivable(false);
            Assert.That(box.enabled, Is.False);
            body.SetReceivable(true);
            Assert.That(box.enabled, Is.True);
        }

        [Test]
        public void MotorDistinguishesBlockedOrdinaryTravelFromFreeExternalTravel()
        {
            Character hero = Hero();
            BoxCollider wall = NewObject("墙").AddComponent<BoxCollider>();
            wall.size = new Vector3(1f, 4f, 8f);
            wall.center = GroundOrigin + new Vector3(1.3f, 1f, 0f);
            Physics.SyncTransforms();
            var combined = new MotionStep(Vector3.right, Vector3.right * 2f, Vector3.forward * 0.5f);
            hero.Motor.Submit(combined);
            hero.Motor.Tick(Dt);
            Assert.That(hero.Motor.LastOrdinaryDisplacement.x, Is.InRange(0f, 0.8f));
            Assert.That(hero.Motor.LastOrdinaryDisplacement.z, Is.EqualTo(0f).Within(0.02f));
            Assert.That(hero.Motor.LastDisplacement.z, Is.EqualTo(0.5f).Within(0.02f));
            hero.Motor.Submit(new MotionStep(default, default, Vector3.back * 0.1f));
            hero.Motor.Tick(Dt);
            Assert.That(hero.Motor.LastOrdinaryDisplacement, Is.EqualTo(Vector3.zero));
            Assert.That(hero.Motor.LastDisplacement.z, Is.EqualTo(-0.1f).Within(0.02f));
        }

        [Test]
        public void KnockupRechecksExecutionAtConsumptionAndSettlesWithoutJumpEvents()
        {
            Character hero = Hero(true);
            Assert.That(hero.Motor.CalibrateOnFlatGround(), Is.True);
            var action = new ProbeAction(hero);
            hero.Actions.RegisterAction(ActionRequestKind.ManualJump, action);
            var seed = new ActionRequest(ActionRequestKind.ManualJump, DodgeVariant.None, ActionTypeFlags.Default, 20,
                Vector3.forward, 0d, 0);
            Assert.That(hero.Actions.TrySubmit(seed), Is.True);
            hero.Actions.Tick(Dt);
            ulong id = hero.Actions.ActiveExecutionId;
            Assert.That(id, Is.GreaterThan(0ul), $"测试动作未入场，当前运动模式为 {hero.Motor.Mode}");
            int departures = 0;
            int landings = 0;
            hero.Motor.LeftGround += () => departures++;
            hero.Motor.Landed += sample => landings++;
            hero.Motor.RequestKnockupThisFrame(id, 3f);
            hero.Motor.Tick(Dt);
            Assert.That(hero.Motor.VerticalSpeed, Is.Zero);
            var reaction = new ActionRequest(ActionRequestKind.HitReaction, DodgeVariant.None, ActionTypeFlags.None, 0,
                Vector3.forward, 0d, 0);
            action.StartExecution(reaction, id + 1, false);
            hero.Motor.RequestKnockupThisFrame(id + 1, 3f);
            action.StartExecution(reaction, id + 2, false);
            hero.Motor.Tick(Dt);
            Assert.That(hero.Motor.Supported, Is.True);
            hero.Motor.RequestKnockupThisFrame(id + 2, 0f);
            hero.Motor.Tick(Dt);
            Assert.That(hero.Motor.VerticalSpeed, Is.Zero);
            hero.Motor.RequestKnockupThisFrame(id + 2, 3f);
            hero.Motor.Tick(0.01f);
            float speed = hero.Motor.VerticalSpeed;
            Assert.That(speed, Is.GreaterThan(0f));
            Assert.That(hero.Motor.Supported, Is.False);
            Assert.That(hero.Motor.JumpEpisodeExecutionId, Is.Zero);
            hero.Motor.RequestKnockupThisFrame(id + 2, 3f);
            hero.Motor.Tick(0.01f);
            Assert.That(hero.Motor.VerticalSpeed, Is.LessThan(speed));
            for (int i = 0; i < 100; i++)
            {
                hero.Motor.Tick(Dt);
            }

            Assert.That(hero.Motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
            Assert.That(hero.Motor.Supported, Is.True);
            Assert.That(hero.Motor.VerticalSpeed, Is.EqualTo(0f).Within(0.01f));
            Assert.That(departures, Is.Zero);
            Assert.That(landings, Is.Zero);
        }

        [Test]
        public void PrepareStepCanExtendDurationBeforeClampingAndRecoveryBoundaryIsVirtual()
        {
            var action = new ProbeAction(Hero());
            action.StartExecution(default, 7, false);
            action.Advance(0.06f);
            Assert.That(action.Elapsed, Is.EqualTo(0.06f).Within(TimeTolerance));
            Assert.That(action.CanFinishMotionStep(false), Is.False);
            Assert.That(action.CanFinishMotionStep(true), Is.True);
            Assert.That(action.NextRecoveryBoundary(0.06f, 0.12f), Is.EqualTo(0.083f));
            action.Advance(0.10f);
            Assert.That(action.Elapsed, Is.EqualTo(0.10f).Within(TimeTolerance));
            Assert.That(action.CanFinishMotionStep(false), Is.True);
        }

        [Test]
        public void RepeatedInputReplayAndCurveEvaluationAllocateNoManagedMemory()
        {
            var input = NewObject("采样分配").AddComponent<PlayerInputComponent>();
            var poise = Config<PoiseConfig>();
            var armor = Config<CombatConfig>();
            float checksum = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 128; i++)
                {
                    Inject(input, attack: true, offhand: true);
                    Inject(input);
                    CombatInputFrame frame = input.Sample(Dt).Combat;
                    poise.EvaluatePoise(2f, 5f, out float interruption, out float stagger);
                    checksum += interruption + stagger + frame.GetEdge(0).Order + armor.EvaluateArmorResistance(50f);
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass == 1)
                {
                    Assert.That(bytes, Is.Zero);
                }
            }

            Assert.That(checksum, Is.GreaterThan(0f));
        }

        [Test]
        public void InvalidImpactAndMissingHealthTemplateLeaveResourcesIntact()
        {
            Character c = Hero();
            var health = c.GetComponent<CharacterHealthComponent>();
            Assert.That(health.ApplyDamage(float.PositiveInfinity), Is.Zero);
            Assert.That(health.CurrentHP, Is.EqualTo(100f));
            Assert.That(c.Stamina.SpendBlockImpact(float.PositiveInfinity), Is.EqualTo(50f));
            Assert.That(c.Stamina.SpendBlockImpact(float.NaN), Is.EqualTo(50f));
            c.Stamina.FreezeRecovery(0.25f);
            c.Stamina.FreezeRecovery(float.PositiveInfinity);
            Assert.That(c.Stamina.GeneralFreeze, Is.EqualTo(0.25f));
            var config = Config<CombatConfig>();
            Assert.That(config.EvaluateArmorResistance(float.NaN), Is.EqualTo(config.ArmorResistanceCurve[0].y));
            var go = NewObject("未绑定部位");
            go.SetActive(false);
            var part = go.AddComponent<CharacterHurtboxComponent>();
            part.SetReceivable(false);
            Assert.That(go.GetComponent<BoxCollider>().enabled, Is.False);
            var missing = go.AddComponent<CharacterHealthComponent>();
            missing.Initialize(c);
            missing.ResetComponent();
            Assert.That(missing.HasValidConfig, Is.False);
        }

        [Test]
        public void T04aForcedHitDropsQueuedFollowupAndSkipsOldB3()
        {
            Character c = Hero(true, Config<CombatConfig>());
            StartAttack(c);
            c.Actions.Tick(0.5f);
            c.Actions.SubmitAttack(false, 2, 0d, Vector3.forward, null);
            Assert.That(c.Actions.PendingRequest.HasValue, Is.True);
            var hit = new HitReactionRequest(CombatPresentationSnapshot.ReactionKind.Heavy, HitDirection.Front,
                Vector3.back, 4, 0f, 0f, 1f, c, 11, 0);
            c.Actions.ForceEnterHitReaction(hit);
            c.Actions.FinishMotionStep(0.5f);
            c.Stamina.Tick(0.5f);
            Assert.That(c.Actions.PendingRequest, Is.Null);
            Assert.That(c.Actions.ActiveAction.Elapsed, Is.Zero);
            Assert.That(c.Actions.ActiveExecutionId, Is.EqualTo(2ul));
            c.Actions.ForceEnterHitReaction(hit);
            Assert.That(c.Actions.ActiveExecutionId, Is.EqualTo(2ul));
        }

        [TestCase(ActionCancelReason.Movement)]
        [TestCase(ActionCancelReason.Replaced)]
        [TestCase(ActionCancelReason.LostGround)]
        [TestCase(ActionCancelReason.Teleport)]
        [TestCase(ActionCancelReason.Reset)]
        [TestCase(ActionCancelReason.Died)]
        public void T04aCancelledSourceCannotStartOrChargeItsQueuedSuccessor(ActionCancelReason reason)
        {
            Character c = Hero(true, Config<CombatConfig>());
            StartAttack(c);
            ulong source = c.Actions.ActiveExecutionId;
            c.Actions.Tick(0.50f);
            var next = new AttackCommand(AttackRoute.Normal, 1, 2, null, null);
            var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee, 15, Vector3.forward, 0d, source, next);
            Assert.That(c.Actions.TrySubmit(request), Is.True);
            c.Actions.CancelCurrent(reason);
            Assert.That(c.Actions.TrySubmit(request), Is.False);
            c.Actions.Tick(0.01f);
            Assert.That(c.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(c.Stamina.CurrentStamina, Is.EqualTo(36.5f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T04aEligibleSuccessorConsumesSourceOnce(bool natural)
        {
            Character c = Hero(true, Config<CombatConfig>());
            StartAttack(c);
            ulong id = c.Actions.ActiveExecutionId;
            var action = (AttackAction)c.Actions.ActiveAction;
            c.Actions.Tick(natural ? action.Definition.Duration - 0.01f : 0.5f);
            c.Actions.SubmitAttack(false, 2, 0d, Vector3.forward, null);
            if (natural)
            {
                action.Advance(0.02f);
                c.Actions.FinishMotionStep(0.02f);
                Assert.That(c.Actions.ActiveExecutionId, Is.Zero);
            }

            c.Actions.Tick(0.01f);
            Assert.That(c.Actions.ActiveExecutionId, Is.EqualTo(id + 1));
            Assert.That(c.Actions.PendingRequest, Is.Null);
            Assert.That(c.Stamina.CurrentStamina, Is.EqualTo(23f));
        }

        [TestCase(0, 0.316666f, 0.462498f, 0.668330f)]
        [TestCase(2, 0f, 0f, 0f)]
        public void T05ProceduralQueueAndInterruptBoundaries(int index, float queue, float melee, float movement)
        {
            Character c = Hero(true, Config<CombatConfig>());
            StartAttack(c, index);
            var action = (AttackAction)c.Actions.ActiveAction;
            var a = action.Definition;
            if (index == 2)
            {
                float length = a.Duration - a.LastActiveTime;
                queue = (a.FirstActiveTime + a.LastActiveTime) * 0.5f + 0.32f * length;
                melee = movement = a.LastActiveTime + 0.50f * length;
            }

            Assert.That(action.AllowsActionQueueing(queue - 0.0001f), Is.False);
            Assert.That(action.AllowsActionQueueing(queue + 0.0001f), Is.True);
            Assert.That(action.CanInterruptByAction(ActionTypeFlags.Melee, melee - 0.0001f), Is.False);
            Assert.That(action.CanInterruptByAction(ActionTypeFlags.Melee, melee + 0.0001f), Is.True);
            Assert.That(action.CanInterruptByMovement(movement - 0.0001f), Is.False);
            Assert.That(action.CanInterruptByMovement(movement + 0.0001f), Is.True);
        }

        [Test]
        public void T12IndependentFreezeAndWholeThawStep()
        {
            CharacterCombatComponent c = Hero(true, Config<CombatConfig>()).Combat;
            var hit = new DamageResult(0, c.Owner, DamageResult.Outcome.Hit, 0f, 0f, 25f, 5f, false, false, false, false, default);
            c.ApplyResult(hit);
            c.TickResources(0f);
            Assert.That(c.InterruptionFreeze, Is.EqualTo(2f));
            Assert.That(c.StaggerFreeze, Is.EqualTo(6f));
            c.TickResources(1.99f);
            c.TickResources(0.02f);
            Assert.That(c.Interruption, Is.EqualTo(24.4f).Within(ValueTolerance));
            Assert.That(c.Stagger, Is.EqualTo(5f));
        }

        [Test]
        public void T13aGreatshieldRecoveryIntegratesAllThreePhases()
        {
            Character c = Hero(true, Config<CombatConfig>(), true);
            var input = c.GetComponent<PlayerInputComponent>();
            Inject(input, offhand: true);
            c.TickControlAndAction(0.01f, 0f);
            c.TickControlAndAction(0.201f, 0.10f);
            var block = (BlockAction)c.Actions.ActiveAction;
            Inject(input);
            c.TickControlAndAction(0.02f, 0.02f);
            Assert.That(block.NextRecoveryBoundary(0f, 0.12f), Is.EqualTo(0.083f));
            Assert.That(block.NextRecoveryBoundary(0.083f, 0.12f), Is.EqualTo(0.10f));
            Assert.That(block.NextRecoveryBoundary(0.10f, 0.12f), Is.EqualTo(0.12f));
            c.Stamina.SpendBlockImpact(20f);
            c.Stamina.PrepareActionRecovery(block, 0f, 0.12f);
            c.Stamina.Tick(0.12f);
            Assert.That(c.Stamina.CurrentStamina, Is.EqualTo(32.45f).Within(ValueTolerance));
        }

        [TestCase(false, 16384, 39321)]
        [TestCase(true, 46967, 52428)]
        public void T15aSuccessWindowsMoveToImpactAndB3SeesPreviousAttempt(bool large, int cancel, int duration)
        {
            Character c = Hero(true, Config<CombatConfig>(), large);
            c.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Parry, default, ActionTypeFlags.Parry, 25, Vector3.forward, 0d, 0));
            c.Actions.Tick(0.18f);
            c.Actions.Tick(0.02f);
            var parry = (ParryAction)c.Actions.ActiveAction;
            float impact = parry.Elapsed;
            Assert.That(parry.TryEnterSuccess(parry.ExecutionId), Is.True);
            Assert.That(parry.TryEnterSuccess(parry.ExecutionId), Is.False);
            Assert.That(parry.CombatPresentation.LocalTime, Is.Zero);
            c.Actions.FinishMotionStep(0.02f);
            c.Stamina.Tick(0.02f);
            Assert.That(c.Stamina.CurrentStamina, Is.EqualTo(35f).Within(ValueTolerance));
            Assert.That(parry.GetStaminaRecoveryMultiplier(impact - 0.01f), Is.Zero);
            float boundary = impact + cancel * Q;
            Assert.That(parry.GetStaminaRecoveryMultiplier(boundary - Q), Is.Zero);
            Assert.That(parry.GetStaminaRecoveryMultiplier(boundary), Is.EqualTo(1f));
            foreach (ActionConfig.Window window in c.Combat.Shield.SuccessWindows)
            {
                float start = impact + (window.Start - c.Combat.Shield.AttemptDuration);
                float end = impact + (window.End - c.Combat.Shield.AttemptDuration);
                Assert.That(parry.InWindow(window.Id, start, window.Mask), Is.True);
                Assert.That(parry.InWindow(window.Id, end, window.Mask), Is.False);
            }

            Assert.That(parry.AtEnd, Is.False);
            parry.Advance(duration * Q);
            Assert.That(parry.AtEnd, Is.True);
        }

        [TestCase(0f, 1f, HitDirection.Front)]
        [TestCase(0f, -1f, HitDirection.Back)]
        [TestCase(-1f, 0f, HitDirection.Left)]
        [TestCase(1f, 0f, HitDirection.Right)]
        [TestCase(-1f, 1f, HitDirection.Front)]
        [TestCase(1f, 1f, HitDirection.Front)]
        [TestCase(-1f, -1f, HitDirection.Back)]
        [TestCase(1f, -1f, HitDirection.Back)]
        public void T17DirectionTiesPreferFrontOrBack(float x, float z, HitDirection expected)
        {
            Assert.That(DamageSystem.GetHitDirection(new Vector3(-x, 0f, -z), Vector3.forward, Vector3.right), Is.EqualTo(expected));
            var order = new[] { CombatPresentationSnapshot.ReactionKind.Death, CombatPresentationSnapshot.ReactionKind.Parried,
                CombatPresentationSnapshot.ReactionKind.FailedParry, CombatPresentationSnapshot.ReactionKind.Stagger,
                CombatPresentationSnapshot.ReactionKind.Knockdown, CombatPresentationSnapshot.ReactionKind.BrokenBlock,
                CombatPresentationSnapshot.ReactionKind.Recoiled };
            for (int i = 1; i < order.Length; i++)
            {
                Assert.That(DamageSystem.ReactionPriority(order[i - 1]), Is.GreaterThan(DamageSystem.ReactionPriority(order[i])));
            }
        }

        [Test]
        public void T24aBothColliderKeysAreRemovedAndRebound()
        {
            WithHurtboxLayer(() =>
            {
                var cfg = Config<CombatConfig>();
                Character c = Hero(true, cfg);
                var scene = NewObject("场景").AddComponent<CharacterSimulationManager>();
                scene.Configure(cfg);
                Assert.That(scene.HurtboxMask, Is.EqualTo(1 << LayerMask.NameToLayer("Hurtbox")));
                Assert.That(scene.Register(c), Is.True);
                Assert.That(scene.ActiveCharacters.Length, Is.EqualTo(1));
                foreach (var body in c.Combat.Hurtboxes)
                {
                    Assert.That(scene.TryGetHurtbox(body.Receiver.GetInstanceID(), out var found), Is.True);
                    Assert.That(found, Is.SameAs(body));
                }

                scene.Unregister(c);
                foreach (var body in c.Combat.Hurtboxes)
                {
                    Assert.That(scene.TryGetHurtbox(body.Receiver.GetInstanceID(), out _), Is.False);
                }

                Assert.That(scene.Register(c), Is.True);
                Assert.That(scene.Register(c), Is.True);
                Assert.That(scene.ActiveCharacters.Length, Is.EqualTo(1));
                scene.Unregister(c);
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SameFlushSelectsBrokenBlockAfterAnIntactBlock(bool explicitBreak)
        {
            WithHurtboxLayer(() =>
            {
                CombatConfig config = Config<CombatConfig>();
                Character defender = Hero(true, config);
                Character attacker = Hero(true, config);
                SetInt(attacker, "_stableId", 2);
                SetInt(attacker, "_faction", (int)Faction.Enemy);
                attacker.Motor.Teleport(defender.Motor.FootPosition + Vector3.forward * 2f);
                var scene = NewObject("连续格挡结算").AddComponent<CharacterSimulationManager>();
                scene.ManualDrive = true;
                scene.Configure(config);
                Assert.That(scene.Register(defender) && scene.Register(attacker), Is.True);
                Assert.That(defender.Motor.CalibrateOnFlatGround(), Is.True);
                Inject(defender.GetComponent<PlayerInputComponent>(), offhand: true);
                scene.SimulateFrame(0.001f);
                scene.SimulateFrame(0.201f);
                Assert.That(defender.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(CombatPresentationSnapshot.PhaseKind.Held));

                float balance = explicitBreak ? 20f : 10f;
                defender.Stamina.SpendBlockImpact(defender.Stamina.MaxStamina - balance);
                var balances = new List<float>();
                defender.Stamina.StaminaChanged += (current, maximum) => balances.Add(current);
                for (int i = 0; i < 2; i++)
                {
                    var hit = new DamageRequest(attacker, defender, attacker.LifeGeneration, defender.LifeGeneration,
                        (ulong)(i + 1), 0, i * 0.01f, Vector3.back, attacker.Motor.FootPosition, defender.Motor.FootPosition,
                        0f, 0f, 1f, 0f, 1f, true, i == 1 && explicitBreak, false, 0f, false, DamageRequest.PayloadKind.Primary, -1);
                    Assert.That(scene.Damage.Enqueue(in hit), Is.True);
                }

                scene.SimulateFrame(Dt);
                var result = defender.Actions.GetPresentationSnapshot().Combat;
                Assert.That(balances, Is.EqualTo(new[] { balance - 5f, balance - 10f }));
                Assert.That(scene.Damage.PrimaryCount, Is.EqualTo(2));
                Assert.That(scene.Damage.ProcessedCount, Is.EqualTo(3));
                Assert.That(result.Reaction, Is.EqualTo(CombatPresentationSnapshot.ReactionKind.BrokenBlock));
                Assert.That(result.LogicalDuration, Is.EqualTo(0.933319f).Within(TimeTolerance));
                Assert.That(DamageSystem.ReactionPriority(result.Reaction),
                    Is.GreaterThan(DamageSystem.ReactionPriority(CombatPresentationSnapshot.ReactionKind.Block)));
                scene.Unregister(attacker);
                scene.Unregister(defender);
            });
        }

        [Test]
        public void EarlierGeneralActionThresholdReleasesPowerArmourBeforeMelee()
        {
            Character c = Hero(true, Config<CombatConfig>());
            SetFloat(c.Actions.Config, "_attackInterruptByActionRecoveryPercentage", 0.125f);
            SetFloat(c.Actions.Config, "_attackInterruptByAttackRecoveryPercentage", 0.50f);
            SetFloat(c.Combat.Weapon.GetAttack(AttackRoute.Normal, 0), "_powerArmour", 4f);
            StartAttack(c);
            var attack = (AttackAction)c.Actions.ActiveAction;
            float b = attack.Definition.LastActiveTime;
            float boundary = b + 0.125f * (attack.Definition.Duration - b);
            c.Actions.Tick(boundary - Q - attack.Elapsed);
            Assert.That(c.Actions.IsInterruptible, Is.False);
            Assert.That(c.Combat.CaptureDefense().ActivePowerArmour, Is.EqualTo(4f));

            c.Actions.Tick(boundary - attack.Elapsed);
            Assert.That(attack.CanInterruptByAction(ActionTypeFlags.Default, attack.Elapsed), Is.True);
            Assert.That(attack.CanInterruptByAction(ActionTypeFlags.Melee, attack.Elapsed), Is.False);
            Assert.That(c.Actions.IsInterruptible, Is.True);
            Assert.That(c.Combat.CaptureDefense().ActivePowerArmour, Is.Zero);
        }

        private static void WithHurtboxLayer(Action run)
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layer = tags.FindProperty("layers").GetArrayElementAtIndex(11);
            string previous = layer.stringValue;
            Assert.That(previous, Is.Empty.Or.EqualTo("Hurtbox"));
            try
            {
                layer.stringValue = "Hurtbox";
                tags.ApplyModifiedPropertiesWithoutUndo();
                run();
            }
            finally
            {
                layer.stringValue = previous;
                tags.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void StartAttack(Character c, int index = 0)
        {
            var command = new AttackCommand(AttackRoute.Normal, index, 1, null, null);
            Assert.That(c.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee,
                15, Vector3.forward, 0d, 0, command)), Is.True);
            c.Actions.Tick(0.00001f);
            Assert.That(c.Actions.ActiveAction, Is.TypeOf<AttackAction>());
        }

        internal Character Hero(bool withActions = false, CombatConfig combat = null, bool greatshield = false)
        {
            MovementConfig movementConfig = Config<MovementConfig>();
            BoxCollider floor = NewObject("地面").AddComponent<BoxCollider>();
            floor.gameObject.layer = combat == null ? 0 : 8;
            floor.size = new Vector3(20f, 1f, 20f);
            floor.center = GroundOrigin + Vector3.down * (0.5f + movementConfig.SkinWidth);
            Physics.SyncTransforms();
            GameObject view = NewObject("相机");
            view.AddComponent<Camera>();
            var camera = view.AddComponent<CameraController>();
            GameObject root = NewObject("角色");
            root.SetActive(false);
            root.transform.position = GroundOrigin;
            var movement = root.AddComponent<CharacterMovementComponent>();
            SetReference(movement, "_config", movementConfig);
            root.AddComponent<CharacterRotationComponent>();
            root.AddComponent<CharacterMotorComponent>();
            SetReference(root.AddComponent<PlayerController>(), "_camera", camera);
            SetReference(root.AddComponent<CharacterStaminaComponent>(), "_config", Config<StaminaConfig>());
            SetReference(root.AddComponent<CharacterHealthComponent>(), "_config", Config<HealthConfig>());
            if (withActions)
            {
                var actions = root.AddComponent<CharacterActionComponent>();
                SetReference(actions, "_config", Config<ActionConfig>());
                SetReference(actions, "_dodgeConfig", Config<DodgeConfig>());
                SetReference(actions, "_jumpConfig", Config<JumpConfig>());
            }

            if (combat != null)
            {
                AttachCombat(root, combat, greatshield);
            }

            var hero = root.AddComponent<Character>();
            hero.UseInternalUpdate = false;
            root.SetActive(true);
            if (!movement.IsInitialized)
            {
                hero.InitializeComponents();
            }

            return hero;
        }

        private void AttachCombat(GameObject root, CombatConfig config, bool large)
        {
            root.layer = 10;
            var sword = Config<WeaponDefinition>();
            SetReference(sword, "_weaponView", root);
            AttackDefinition first = BakedAttack(AttackDefinition.Move.A1);
            AttackDefinition last = BakedAttack(AttackDefinition.Move.C1);
            foreach (string route in new[] { "_normal", "_run", "_quickstep", "_roll" })
            {
                for (int i = 0; i < 3; i++)
                {
                    SetSlot(sword, route, i, i == 2 ? last : first);
                }
            }

            var weapon = root.AddComponent<WeaponComponent>();
            SetReference(weapon, "_definition", sword);
            root.AddComponent<HitboxComponent>();
            var shield = Config<ShieldDefinition>();
            SetInt(shield, "_shieldType", large ? 34 : 31);
            SetReference(shield, "_shieldView", root);
            foreach (string field in new[] { "_blockHitClip", "_brokenBlockClip", "_attemptClip", "_successClip" })
            {
                SetReference(shield, field, first.Clip);
            }

            for (int i = 0; i < 2; i++)
            {
                var child = new GameObject("收击部位");
                child.transform.SetParent(root.transform, false);
                int layer = LayerMask.NameToLayer("Hurtbox");
                child.layer = layer < 0 ? 0 : layer;
                SetInt(child.AddComponent<CharacterHurtboxComponent>(), "_partId", i);
            }

            var c = root.AddComponent<CharacterCombatComponent>();
            SetReference(c, "_config", config);
            SetReference(c, "_poise", Config<PoiseConfig>());
            SetReference(c, "_death", Config<DeathConfig>());
            SetReference(c, "_shield", shield);
        }

        private AttackDefinition BakedAttack(AttackDefinition.Move move)
        {
            var attack = Config<AttackDefinition>();
            var clip = new AnimationClip();
            _objects.Add(clip);
            SetInt(attack, "_move", (int)move);
            var data = new SerializedObject(attack);
            data.FindProperty("_clip").objectReferenceValue = clip;
            SerializedProperty tracks = data.FindProperty("_tracks");
            tracks.arraySize = move == AttackDefinition.Move.C2 ? 2 : 1;
            for (int i = 0; i < tracks.arraySize; i++)
            {
                SerializedProperty track = tracks.GetArrayElementAtIndex(i);
                track.FindPropertyRelative("_subDamageId").intValue = i;
                track.FindPropertyRelative("_usePresetWindow").boolValue = true;
                float start = i == 1 ? 37137 * Q : attack.FirstActiveTime;
                float end = move == AttackDefinition.Move.C2 && i == 0 ? 18568 * Q : attack.LastActiveTime;
                SerializedProperty keys = track.FindPropertyRelative("_poseKeys");
                int segments = Mathf.CeilToInt((end - start) * AttackDefinition.BakeRate);
                keys.arraySize = segments + 1;
                for (int j = 0; j <= segments; j++)
                {
                    SerializedProperty key = keys.GetArrayElementAtIndex(j);
                    key.FindPropertyRelative("_time").floatValue = j == segments ? end : Mathf.Lerp(start, end, (float)j / segments);
                    key.FindPropertyRelative("_position").vector3Value = Vector3.right * j;
                    key.FindPropertyRelative("_rotation").quaternionValue = Quaternion.Euler(0f, j == 0 ? 350f : 10f, 0f);
                }
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            return attack;
        }

        private static void AssertWindow(ReadOnlySpan<ActionConfig.Window> windows, int id, int start, int end,
            ActionTypeFlags mask = ActionTypeFlags.All)
        {
            foreach (ActionConfig.Window window in windows)
            {
                if (window.Id == id && window.Start == start * Q && window.Mask == mask)
                {
                    Assert.That(window.End, Is.EqualTo(end * Q));
                    Assert.That(window.Contains((start - 1) * Q), Is.False);
                    Assert.That(window.Contains(start * Q), Is.True);
                    Assert.That(window.Contains(end * Q), Is.False);
                    return;
                }
            }

            Assert.Fail($"缺少窗口 {id} / {start} / {mask}");
        }

        private GameObject NewObject(string name)
        {
            var obj = new GameObject(name);
            _objects.Add(obj);
            return obj;
        }

        private T Config<T>() where T : ScriptableObject
        {
            T config = ScriptableObject.CreateInstance<T>();
            _objects.Add(config);
            return config;
        }

        private static void Inject(PlayerInputComponent input, bool attack = false, bool offhand = false)
        {
            input.InjectSnapshot(new Stage3InputSnapshot(default, attack, offhand, false));
        }

        private static void SetReference(Object owner, string field, Object value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(Object owner, string field, bool value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).boolValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(Object owner, string field, int value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).intValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object owner, string field, float value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetSlot(WeaponDefinition sword, string field, int index, AttackDefinition attack)
        {
            var data = new SerializedObject(sword);
            data.FindProperty(field).GetArrayElementAtIndex(index).FindPropertyRelative("_attack").objectReferenceValue = attack;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private sealed class ProbeAction : CharacterAction
        {
            private float _duration;

            protected override float Duration => _duration;

            internal ProbeAction(Character owner) : base(owner)
            {
            }

            internal override float NextRecoveryBoundary(float time, float end)
            {
                return time < 0.083f && 0.083f < end ? 0.083f : base.NextRecoveryBoundary(time, end);
            }

            protected override void OnStart(in ActionRequest request)
            {
                _duration = 0.025f;
            }

            protected override void PrepareStep(float simDt)
            {
                _duration = 0.10f;
            }

            protected override void Tick(float simDt)
            {
                Assert.That(StepEndTime, Is.EqualTo(Mathf.Min(Elapsed + simDt, _duration)));
            }
        }
    }
}
