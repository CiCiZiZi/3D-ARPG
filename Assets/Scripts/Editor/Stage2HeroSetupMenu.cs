using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.Animations;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    public static class Stage2HeroSetupMenu
    {
        public const string HeroPath = "Assets/Prefabs/Characters/Hero_Stage2.prefab";

        public const string ControllerPath = "Assets/GameData/Animations/HeroLocomotion_Stage2.controller";

        public const string ConfigFolder = "Assets/GameData/Configs/Stage2";

        public const string InputPath = ConfigFolder + "/Stage2InputActions.inputactions";

        [MenuItem("Tools/3DARPG/Stage 2/Assemble Hero")]
        public static void Setup()
        {
            Dictionary<string, AnimationClip> clips = Stage2AnimationClips.Import();
            Stage1WhiteboxSetupMenu.EnsureFolder(ConfigFolder);
            AnimatorController controller = Stage2AnimatorController.Build(clips);
            InputActionAsset input = BuildInput();
            GameObject hero = OpenHeroCopy();
            try
            {
                Assemble(hero, input, controller);
                PrefabUtility.SaveAsPrefabAsset(hero, HeroPath, out bool saved);
                if (!saved)
                {
                    throw new InvalidOperationException("无法保存阶段 2 主角。");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(hero);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"Stage2 Hero 已装配，片段 {clips.Count}，状态 {controller.layers[0].stateMachine.states.Length}，参数 {controller.parameters.Length}。");
        }

        private static GameObject OpenHeroCopy()
        {
            EnsureCopy(Stage1WhiteboxSetupMenu.HeroPath, HeroPath);
            return PrefabUtility.LoadPrefabContents(HeroPath);
        }

        internal static void EnsureCopy(string source, string destination)
        {
            if (AssetDatabase.LoadMainAssetAtPath(destination) == null && !AssetDatabase.CopyAsset(source, destination))
            {
                throw new InvalidOperationException($"无法从 {source} 生成 {destination}");
            }
        }

        private static void Assemble(GameObject hero, InputActionAsset input, AnimatorController controller)
        {
            MovementConfig baseline = Stage1HeroSetupMenu.LoadRequired<MovementConfig>("Assets/GameData/Configs/MovementConfig.asset");
            MovementConfig movement = Config("MovementConfig_Stage2", Object.Instantiate(baseline));
            int mask = LayerMask.GetMask("WorldStatic", "Terrain");
            using (var fields = new SerializedObject(movement))
            {
                fields.FindProperty("_groundMask").intValue = mask;
                fields.FindProperty("_solidMask").intValue = mask;
                fields.FindProperty("_enableDirectionalParameters").boolValue = true;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            Stage1WhiteboxSetupMenu.SetReference(hero.GetComponent<CharacterMovementComponent>(), "_config", movement);
            Stage1WhiteboxSetupMenu.SetReference(hero.GetComponent<PlayerInputComponent>(), "_actions", input);
            CharacterActionComponent actions = Stage1WhiteboxSetupMenu.Component<CharacterActionComponent>(hero);
            Stage1WhiteboxSetupMenu.SetReference(actions, "_config", Defaults<ActionConfig>());
            Stage1WhiteboxSetupMenu.SetReference(actions, "_dodgeConfig", Defaults<DodgeConfig>());
            Stage1WhiteboxSetupMenu.SetReference(actions, "_jumpConfig", Defaults<JumpConfig>());
            Stage1WhiteboxSetupMenu.SetReference(Stage1WhiteboxSetupMenu.Component<CharacterStaminaComponent>(hero), "_config", Defaults<StaminaConfig>());
            Stage1WhiteboxSetupMenu.SetReference(Stage1WhiteboxSetupMenu.Component<CharacterTargetingComponent>(hero), "_config", Defaults<TargetingConfig>());
            Transform model = hero.transform.Find("Presentation/Model");
            Animator animator = model.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            model.Find(Stage1HeroSetupMenu.RootBonePath).localPosition = Vector3.zero;
        }

        private static T Defaults<T>() where T : ScriptableObject
        {
            return Config(typeof(T).Name, ScriptableObject.CreateInstance<T>());
        }

        private static T Config<T>(string name, T defaults) where T : ScriptableObject
        {
            string path = ConfigFolder + "/" + name + ".asset";
            defaults.name = name;
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(defaults, path);
                return defaults;
            }

            EditorUtility.CopySerializedIfDifferent(defaults, existing);
            Object.DestroyImmediate(defaults);
            return existing;
        }

        private static InputActionAsset BuildInput()
        {
            EnsureCopy("Assets/InputSystem_Actions.inputactions", InputPath);
            InputActionAsset current = Stage1HeroSetupMenu.LoadRequired<InputActionAsset>(InputPath);
            InputActionAsset copy = InputActionAsset.FromJson(current.ToJson());
            try
            {
                InputActionMap player = copy.FindActionMap("Player", true);
                EnsureAction(player, "Dodge", InputActionType.Button);
                InputAction toggle = EnsureAction(player, "LockTarget", InputActionType.Button);
                EnsureBinding(toggle, "<Keyboard>/tab", "Keyboard&Mouse");
                EnsureBinding(toggle, "<Gamepad>/rightStickPress", "Gamepad");
                InputAction axis = EnsureAction(player, "TargetSwitchAxis", InputActionType.Value);
                axis.expectedControlType = "Vector2";
                EnsureBinding(axis, "<Gamepad>/rightStick", "Gamepad");
                string json = copy.ToJson();
                if (json != current.ToJson())
                {
                    File.WriteAllText(InputPath, json, new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(InputPath, ImportAssetOptions.ForceSynchronousImport);
                }
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }

            return Stage1HeroSetupMenu.LoadRequired<InputActionAsset>(InputPath);
        }

        private static InputAction EnsureAction(InputActionMap map, string name, InputActionType type)
        {
            InputAction action = map.FindAction(name);
            if (action != null && action.type != type)
            {
                action.RemoveAction();
                action = null;
            }

            return action ?? map.AddAction(name, type);
        }

        private static void EnsureBinding(InputAction action, string path, string group)
        {
            foreach (InputBinding binding in action.bindings)
            {
                if (binding.path == path)
                {
                    return;
                }
            }

            action.AddBinding(path, groups: group);
        }
    }
}
