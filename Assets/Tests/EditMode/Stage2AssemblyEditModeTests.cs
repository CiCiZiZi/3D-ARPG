using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Editor;
using Object = UnityEngine.Object;

namespace Game.Tests.EditMode
{
    public sealed class Stage2AssemblyEditModeTests
    {
        private static readonly string[] Baseline =
        {
            "Assets/Prefabs/Characters/Hero.prefab", "Assets/GameData/Animations/HeroLocomotion.controller",
            "Assets/GameData/Configs/MovementConfig.asset", "Assets/Scenes/Stage1_WhiteboxTest.unity", "Assets/InputSystem_Actions.inputactions"
        };

        [Test]
        public void BothMenusProduceStableCountsReferencesAndIsolatedAssets()
        {
            VerifyAssembly();
        }

        public static void VerifyAssembly()
        {
            string[] baselineBefore = Array.ConvertAll(Baseline, Hash);
            Stage2HeroSetupMenu.Setup();
            Stage2WhiteboxSetupMenu.Setup();
            int[] first = Counts();
            string[] firstIds = ClipIds();
            Stage2HeroSetupMenu.Setup();
            Stage2WhiteboxSetupMenu.Setup();
            int[] second = Counts();
            CollectionAssert.AreEqual(first, second);
            CollectionAssert.AreEqual(firstIds, ClipIds());
            CollectionAssert.AreEqual(baselineBefore, Array.ConvertAll(Baseline, Hash));
            VerifyPrefabAndInput();
            Debug.Log($"Stage2Assembly two passes: heroRoot={second[0]}, heroComponents={second[1]}, sceneComponents={second[2]}, "
                + $"states={second[3]}, transitions={second[4]}, trees={second[5]}, parameters={second[6]}, clips={second[7]}, configs={second[8]}.");
        }

        private static int[] Counts()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Stage2HeroSetupMenu.HeroPath);
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Stage2HeroSetupMenu.ControllerPath);
            Assert.That(controller.layers, Has.Length.EqualTo(1));
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            Assert.That(machine.anyStateTransitions, Is.Empty);
            int transitions = 0;
            var reachable = new HashSet<BlendTree>();
            foreach (ChildAnimatorState state in machine.states)
            {
                Assert.That(state.state.writeDefaultValues, Is.True, state.state.name);
                Assert.That(state.state.motion, Is.Not.Null, state.state.name);
                transitions += state.state.transitions.Length;
                Visit(state.state.motion, reachable);
            }

            int trees = 0;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(Stage2HeroSetupMenu.ControllerPath))
            {
                if (asset is BlendTree tree)
                {
                    trees++;
                    Assert.That(reachable.Contains(tree), Is.True, tree.name);
                    Assert.That(tree.useAutomaticThresholds, Is.False, tree.name);
                }
            }

            string[] configIds = AssetDatabase.FindAssets("t:ScriptableObject", new[] { Stage2HeroSetupMenu.ConfigFolder });
            int configCount = Array.FindAll(configIds, guid => AssetDatabase.GUIDToAssetPath(guid).EndsWith(".asset", StringComparison.Ordinal)).Length;
            int[] result = { prefab.GetComponents<Component>().Length, prefab.GetComponentsInChildren<Component>(true).Length,
                SceneComponents(), machine.states.Length, transitions, trees, controller.parameters.Length, ClipIds().Length, configCount };
            Assert.That(result[3], Is.EqualTo(17));
            Assert.That(result[4], Is.EqualTo(15));
            Assert.That(result[5], Is.EqualTo(15));
            Assert.That(result[6], Is.EqualTo(10));
            Assert.That(result[7], Is.EqualTo(57));
            Assert.That(result[8], Is.EqualTo(6));
            foreach (AnimatorControllerParameter parameter in controller.parameters)
            {
                bool flag = parameter.name == "Grounded" || parameter.name == "Stealth" || parameter.name == "CombatLocomotion";
                Assert.That(parameter.type, Is.EqualTo(flag ? AnimatorControllerParameterType.Bool : AnimatorControllerParameterType.Float), parameter.name);
            }

            return result;
        }

        private static void Visit(Motion motion, HashSet<BlendTree> trees)
        {
            if (motion is BlendTree tree && trees.Add(tree))
            {
                foreach (ChildMotion child in tree.children)
                {
                    Visit(child.motion, trees);
                }
            }
        }

        private static int SceneComponents()
        {
            Scene preview = EditorSceneManager.OpenPreviewScene(Stage2WhiteboxSetupMenu.ScenePath);
            try
            {
                GameObject[] roots = preview.GetRootGameObjects();
                GameObject root = Array.Find(roots, obj => obj.name == "Stage 2 Whitebox");
                Assert.That(root, Is.Not.Null);
                GameObject hero = root.transform.Find("Hero_Stage2").gameObject;
                Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hero), Is.EqualTo(Stage2HeroSetupMenu.HeroPath));
                Camera camera = root.transform.Find("Main Camera").GetComponent<Camera>();
                Assert.That(Reference(hero.GetComponent<PlayerController>(), "_camera"), Is.SameAs(camera.GetComponent<CameraController>()));
                CharacterTargetingComponent targeting = hero.GetComponent<CharacterTargetingComponent>();
                Assert.That(Reference(targeting, "_camera"), Is.SameAs(camera));
                TargetableMarker[] targets = root.GetComponentsInChildren<TargetableMarker>(true);
                Assert.That(targets, Has.Length.EqualTo(10));
                VerifyWhiteboxUsability(root, hero, camera, targets);
                using (var fields = new SerializedObject(targeting))
                {
                    SerializedProperty list = fields.FindProperty("_initialTargets");
                    Assert.That(list.arraySize, Is.EqualTo(targets.Length));
                    var registered = new HashSet<Object>();
                    for (int index = 0; index < list.arraySize; index++)
                    {
                        Assert.That(registered.Add(list.GetArrayElementAtIndex(index).objectReferenceValue), Is.True);
                    }

                    foreach (TargetableMarker marker in targets)
                    {
                        Assert.That(registered.Contains(marker), Is.True);
                        Assert.That(marker.AimPoint.localPosition, Is.EqualTo(Vector3.up));
                    }
                }

                return root.GetComponentsInChildren<Component>(true).Length;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static void VerifyWhiteboxUsability(GameObject root, GameObject hero, Camera camera, TargetableMarker[] targets)
        {
            Transform follow = hero.transform.Find("Points/CameraFollowPoint");
            Assert.That(camera.orthographic, Is.False);
            Assert.That(camera.fieldOfView, Is.EqualTo(40f));
            Vector3 offset = camera.transform.position - follow.position;
            Assert.That(Vector3.Distance(offset, new Vector3(0f, 9.5f, -10.5f)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Angle(camera.transform.forward, -offset), Is.LessThan(0.02f));
            Assert.That(Reference(camera.GetComponent<CameraController>(), "_target"), Is.SameAs(follow));
            Assert.That(root.GetComponents<Stage2WhiteboxOverlay>(), Has.Length.EqualTo(1));
            Stage2WhiteboxOverlay overlay = root.GetComponent<Stage2WhiteboxOverlay>();
            Assert.That(Reference(overlay, "_hero"), Is.SameAs(hero.GetComponent<Character>()));
            Assert.That(Reference(overlay, "_camera"), Is.SameAs(camera));
            Assert.That(Reference(overlay, "_gapStation"), Is.SameAs(root.transform.Find("Stations/Gap").GetComponent<Stage2GapTestStation>()));
            Font hudFont = (Font)Reference(overlay, "_font");
            VerifyHudFont(hudFont);
            Font font = root.transform.Find("Stations/Runway40/Sign/Face/Label").GetComponent<TextMesh>().font;
            Assert.That(font, Is.Not.Null);
            Object[] fontAssets = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(font));
            Assert.That(Array.FindAll(fontAssets, asset => asset is Material), Has.Length.EqualTo(1));
            Assert.That(Array.FindAll(fontAssets, asset => asset is Texture2D), Has.Length.EqualTo(1));
            Assert.That(font.material.mainTexture, Is.Not.Null);
            Assert.That(EditorUtility.IsPersistent(font.material.mainTexture), Is.True);
            string[] stations = { "Runway40", "Downhill30", "WallCeiling", "Gap", "Drop399", "Drop400", "Drop401", "Drop20", "TargetRange" };
            Assert.That(root.GetComponentsInChildren<Stage1TestStationMarker>(true), Has.Length.EqualTo(stations.Length));
            using (var fields = new SerializedObject(overlay))
            {
                Assert.That(fields.FindProperty("_spawnLocalPosition").vector3Value, Is.EqualTo(root.transform.InverseTransformPoint(hero.transform.position)));
                SerializedProperty entries = fields.FindProperty("_stations");
                Assert.That(entries.arraySize, Is.EqualTo(stations.Length));
                for (int index = 0; index < stations.Length; index++)
                {
                    Transform station = root.transform.Find("Stations/" + stations[index]);
                    var marker = (Stage1TestStationMarker)entries.GetArrayElementAtIndex(index).objectReferenceValue;
                    Assert.That(marker.transform.parent, Is.SameAs(station));
                    Assert.That(marker.HowToTest, Is.Not.Empty);
                    Assert.That(marker.Expected, Is.Not.Empty);
                    Assert.That(VerifyPlaque(station, font), Is.EqualTo(marker.Title));
                }
            }

            foreach (TargetableMarker target in targets)
            {
                string caption = VerifyPlaque(target.transform, font);
                Assert.That(caption, Does.StartWith(target.StableId.ToString("00")));
                Assert.That(caption, Does.Contain("\n"));
            }
        }

        private static void VerifyHudFont(Font font)
        {
            Assert.That(font, Is.Not.Null);
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font)) as TrueTypeFontImporter;
            Assert.That(importer, Is.Not.Null, "IMGUI 字体需要可加载的源字形。");
            Assert.That(importer.includeFontData, Is.True);
            Assert.That(importer.fontTextureCase, Is.EqualTo(FontTextureCase.Dynamic));
            FontEngine.InitializeFontEngine();
            Assert.That(FontEngine.LoadFontFace(font, 16), Is.EqualTo(FontEngineError.Success));
            foreach (char character in "角色状态冻结秒硬锁软锁怎么测预期效果0123456789")
            {
                Assert.That(FontEngine.TryGetGlyphIndex(character, out uint glyph) && glyph != 0, Is.True, character.ToString());
            }
        }

        private static string VerifyPlaque(Transform owner, Font font)
        {
            Transform sign = owner.Find("Sign");
            Assert.That(sign.GetComponentsInChildren<Collider>(true), Is.Empty);
            TextMesh[] meshes = sign.GetComponentsInChildren<TextMesh>(true);
            Assert.That(meshes, Has.Length.EqualTo(1));
            Assert.That(meshes[0].font, Is.SameAs(font));
            Assert.That(meshes[0].GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(font.material));
            bool chinese = false;
            foreach (char glyph in meshes[0].text)
            {
                if (glyph >= '\u4e00' && glyph <= '\u9fff')
                {
                    chinese = true;
                    Assert.That(font.HasCharacter(glyph), Is.True, $"立牌缺字 {glyph}");
                }
            }

            Assert.That(chinese, Is.True, owner.name);
            return meshes[0].text;
        }

        private static void VerifyPrefabAndInput()
        {
            GameObject hero = AssetDatabase.LoadAssetAtPath<GameObject>(Stage2HeroSetupMenu.HeroPath);
            Assert.That(hero.GetComponents<CharacterActionComponent>(), Has.Length.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterStaminaComponent>(), Has.Length.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterTargetingComponent>(), Has.Length.EqualTo(1));
            CharacterActionComponent actions = hero.GetComponent<CharacterActionComponent>();
            AssertConfig<ActionConfig>(actions, "_config");
            AssertConfig<DodgeConfig>(actions, "_dodgeConfig");
            AssertConfig<JumpConfig>(actions, "_jumpConfig");
            AssertConfig<StaminaConfig>(hero.GetComponent<CharacterStaminaComponent>(), "_config");
            AssertConfig<TargetingConfig>(hero.GetComponent<CharacterTargetingComponent>(), "_config");
            GameObject baseline = AssetDatabase.LoadAssetAtPath<GameObject>(Baseline[0]);
            Animator original = baseline.transform.Find("Presentation/Model").GetComponent<Animator>();
            Animator animator = hero.transform.Find("Presentation/Model").GetComponent<Animator>();
            Assert.That(original.runtimeAnimatorController, Is.SameAs(AssetDatabase.LoadAssetAtPath<AnimatorController>(Baseline[1])));
            Assert.That(animator.runtimeAnimatorController, Is.SameAs(AssetDatabase.LoadAssetAtPath<AnimatorController>(Stage2HeroSetupMenu.ControllerPath)));
            Assert.That(animator.avatar, Is.SameAs(original.avatar));
            Assert.That(animator.avatar.isHuman || animator.applyRootMotion, Is.False);
            CollectionAssert.AreEquivalent(Materials(original), Materials(animator));
            Assert.That(hero.layer, Is.EqualTo(LayerMask.NameToLayer("Character")));
            CharacterController capsule = hero.GetComponent<CharacterController>();
            CharacterController baseCapsule = baseline.GetComponent<CharacterController>();
            Assert.That(capsule.height, Is.EqualTo(baseCapsule.height));
            Assert.That(capsule.radius, Is.EqualTo(baseCapsule.radius));
            Assert.That(capsule.center, Is.EqualTo(baseCapsule.center));
            MovementConfig movement = (MovementConfig)Reference(hero.GetComponent<CharacterMovementComponent>(), "_config");
            Assert.That(movement.EnableDirectionalParameters, Is.True);
            Assert.That(movement.GroundMask.value, Is.EqualTo(LayerMask.GetMask("WorldStatic", "Terrain")));
            Assert.That(movement.SolidMask.value, Is.EqualTo(movement.GroundMask.value));
            Assert.That(Reference(baseline.GetComponent<CharacterMovementComponent>(), "_config"),
                Is.SameAs(AssetDatabase.LoadAssetAtPath<MovementConfig>(Baseline[2])));
            InputActionAsset input = (InputActionAsset)Reference(hero.GetComponent<PlayerInputComponent>(), "_actions");
            Assert.That(AssetDatabase.GetAssetPath(input), Is.EqualTo(Stage2HeroSetupMenu.InputPath));
            InputActionMap player = input.FindActionMap("Player", true);
            foreach (string name in new[] { "Move", "Sprint", "Crouch", "Jump", "Previous", "Next" })
            {
                Assert.That(player.FindAction(name, true).bindings.Count, Is.GreaterThan(0));
            }

            Assert.That(player.FindAction("Dodge", true).type, Is.EqualTo(InputActionType.Button));
            InputAction toggle = player.FindAction("LockTarget", true);
            Assert.That(toggle.type, Is.EqualTo(InputActionType.Button));
            Assert.That(toggle.bindings[0].path, Is.EqualTo("<Keyboard>/tab"));
            Assert.That(toggle.bindings[1].path, Is.EqualTo("<Gamepad>/rightStickPress"));
            InputAction axis = player.FindAction("TargetSwitchAxis", true);
            Assert.That(axis.type, Is.EqualTo(InputActionType.Value));
            Assert.That(axis.bindings.Count, Is.EqualTo(1));
            Assert.That(axis.bindings[0].path, Is.EqualTo("<Gamepad>/rightStick"));
        }

        private static void AssertConfig<T>(Object owner, string field) where T : ScriptableObject
        {
            string path = Stage2HeroSetupMenu.ConfigFolder + "/" + typeof(T).Name + ".asset";
            T config = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(config, Is.Not.Null, path);
            Assert.That(Reference(owner, field), Is.SameAs(config));
        }

        private static Material[] Materials(Animator animator)
        {
            SkinnedMeshRenderer[] meshes = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(meshes, Has.Length.EqualTo(6));
            return Array.ConvertAll(meshes, mesh => mesh.sharedMaterial);
        }

        private static Object Reference(Object owner, string field)
        {
            using (var serialized = new SerializedObject(owner))
            {
                return serialized.FindProperty(field).objectReferenceValue;
            }
        }

        private static string[] ClipIds()
        {
            string[] guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Art/Characters/Hero/Animations/Stage2" });
            Array.Sort(guids, StringComparer.Ordinal);
            return guids;
        }

        private static string Hash(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                return Convert.ToBase64String(hash.ComputeHash(stream));
            }
        }
    }
}
