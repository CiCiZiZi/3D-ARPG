using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.Animations;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Presentation;
using Game.Items;
using Id = Game.Editor.Stage3AnimationClips.Id;
using Move = Game.Items.AttackDefinition.Move;
using Object = UnityEngine.Object;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    public static class Stage3CombatSetupMenu
    {
        public const string ConfigFolder = "Assets/GameData/Configs/Stage3/";

        public const string HeroPrefab = "Assets/Prefabs/Characters/Hero_Stage3.prefab";

        public const string DummyPrefab = "Assets/Prefabs/Characters/EnemyDummy_Stage3.prefab";

        public const string ControllerPath = "Assets/GameData/Animations/HeroCombat_Stage3.controller";

        public const string MaskPath = "Assets/GameData/Animations/ShieldUpper.mask";

        public const string InputPath = ConfigFolder + "Stage3InputActions.inputactions";

        public const string ViewFolder = "Assets/Prefabs/Characters/Stage3/";

        [MenuItem("Tools/3DARPG/Stage 3/Assemble Combat Assets")]
        public static void Setup()
        {
            SetLayers();
            EnsureFolder(ViewFolder.TrimEnd('/'));
            EnsureFolder(ConfigFolder.TrimEnd('/'));
            GameObject rig = PrefabUtility.LoadPrefabContents(Stage2HeroSetupMenu.HeroPath);
            try
            {
                Transform model = rig.transform.Find("Presentation/Model");
                Transform right = Socket(model, true);
                Socket(model, false);
                using (var clips = new Stage3AnimationClips())
                {
                    var baker = new Stage3AttackBaker(model, right);
                    baker.Bake(clips);
                    clips.CleanCopies();
                    baker.BindCleanClips(clips);
                    AnimatorController controller = Stage3CombatAnimator.Build(clips, model);
                    WeaponDefinition weapon = Sword(baker);
                    ShieldDefinition wood = Shield(false, clips);
                    ShieldDefinition great = Shield(true, clips);
                    CombatConfig combat = Config<CombatConfig>("CombatConfig");
                    using (var data = new SerializedObject(combat))
                    {
                        data.FindProperty("_staticMask").intValue = LayerMask.GetMask("WorldStatic", "Terrain");
                        data.ApplyModifiedPropertiesWithoutUndo();
                    }

                    if (!weapon.IsValid() || !wood.IsValid() || !great.IsValid() || !combat.IsValid())
                    {
                        throw new InvalidDataException("血锈剑、双盾或场景战斗配置校验失败。");
                    }

                    InputActionAsset input = BuildInput();
                    Assemble(true, controller, clips, input, weapon, wood, great, combat);
                    Assemble(false, controller, clips, input, weapon, wood, great, combat);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(rig);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Stage 3 装配完成：75 个动画引用，73 条独立片，20 个招式，两套角色。");
        }

        internal static T Config<T>(string name) where T : ScriptableObject
        {
            string path = ConfigFolder + name + ".asset";
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void SetLayers()
        {
            using (var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]))
            {
                var layer = tags.FindProperty("layers").GetArrayElementAtIndex(11);
                if (!string.IsNullOrEmpty(layer.stringValue) && layer.stringValue != "Hurtbox")
                {
                    throw new InvalidOperationException("第 11 层已被占用：" + layer.stringValue);
                }

                layer.stringValue = "Hurtbox";
                tags.ApplyModifiedPropertiesWithoutUndo();
            }

            using (var physics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]))
            {
                if (physics.FindProperty("m_AutoSyncTransforms").boolValue || LayerMask.NameToLayer("Hurtbox") != 11)
                {
                    throw new InvalidOperationException("Hurtbox 或物理同步设置不符合 §5.1。");
                }
            }
        }

        private static Transform Socket(Transform model, bool right)
        {
            string boneName = right ? "armR1_hand_weapon_socket" : "armL1_forearm_shield_socket";
            Transform bone = Array.Find(model.GetComponentsInChildren<Transform>(true), t => t.name == boneName);
            if (bone == null)
            {
                throw new InvalidDataException("Generic 骨架缺少挂点骨：" + boneName);
            }

            Transform socket = Child(bone, right ? "RightHandWeaponSocket" : "LeftHandShieldSocket").transform;
            socket.localPosition = Vector3.zero;
            socket.rotation = model.parent.parent.rotation;
            return socket;
        }

        private static WeaponDefinition Sword(Stage3AttackBaker baker)
        {
            var weapon = Config<WeaponDefinition>("Weapons/BloodRustedSword");
            SetReference(weapon, "_weaponView", View("BloodRustedSword", 0));
            using (var data = new SerializedObject(weapon))
            {
                Slots(data.FindProperty("_normal"), baker[Move.A1Windup], baker[Move.B1Windup], baker[Move.C1Windup]);
                Slots(data.FindProperty("_run"), baker[Move.RunA1], baker[Move.RunB1], baker[Move.RunC1]);
                Slots(data.FindProperty("_quickstep"), baker[Move.RunA1], baker[Move.RunB1], baker[Move.RunC1]);
                Slots(data.FindProperty("_roll"), baker[Move.A2Windup], baker[Move.B2], baker[Move.C2]);
                data.ApplyModifiedPropertiesWithoutUndo();
            }

            return weapon;
        }

        private static void Slots(SerializedProperty slots, params AttackDefinition[] attacks)
        {
            for (int i = 0; i < attacks.Length; i++)
            {
                slots.GetArrayElementAtIndex(i).FindPropertyRelative("_attack").objectReferenceValue = attacks[i];
            }
        }

        private static ShieldDefinition Shield(bool large, Stage3AnimationClips clips)
        {
            string name = large ? "GlacialGreatshield" : "WoodenShield";
            var shield = Config<ShieldDefinition>("Shields/" + name);
            using (var data = new SerializedObject(shield))
            {
                data.FindProperty("_shieldType").intValue = large ? 34 : 31;
                data.FindProperty("_shieldView").objectReferenceValue = View(name, large ? 2 : 1);
                data.FindProperty("_blockHitClip").objectReferenceValue = clips[large ? Id.GreatBlockHit : Id.WoodBlockHit];
                data.FindProperty("_brokenBlockClip").objectReferenceValue = clips[Id.BrokenBlock];
                data.FindProperty("_attemptClip").objectReferenceValue = clips[large ? Id.GreatAttempt : Id.WoodAttempt];
                data.FindProperty("_successClip").objectReferenceValue = clips[large ? Id.GreatSuccess : Id.WoodSuccess];
                data.ApplyModifiedPropertiesWithoutUndo();
            }

            return shield;
        }

        private static GameObject View(string name, int kind)
        {
            string path = ViewFolder + name + ".prefab";
            bool existing = AssetDatabase.LoadMainAssetAtPath(path) != null;
            GameObject root = existing ? PrefabUtility.LoadPrefabContents(path) : new GameObject(name);
            try
            {
                if (kind == 0)
                {
                    Shape(root.transform, "Blade", Vector3.up * (12189f / 65536f),
                        new Vector3(7076f, 82312f, 2620f) / 65536f);
                    Shape(root.transform, "Guard", Vector3.down * 0.40f, new Vector3(0.22f, 0.045f, 0.065f));
                    Child(root.transform, "TrailStartPoint").transform.localPosition = Vector3.up * ((12189f - 41156f) / 65536f);
                    Transform tip = Child(root.transform, "TrailEndPoint").transform;
                    tip.localPosition = Vector3.up * ((12189f + 41156f) / 65536f);
                    var trail = Component<TrailRenderer>(tip.gameObject);
                    trail.emitting = false;
                    trail.time = 0.09f;
                    trail.widthMultiplier = 0.08f;
                    trail.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
                }
                else
                {
                    Shape(root.transform, "Shield", Vector3.zero, kind == 1 ? new Vector3(0.46f, 0.63f, 0.08f)
                        : new Vector3(0.70f, 1.10f, 0.12f));
                }

                SavePrefab(root, path);
            }
            finally
            {
                if (existing)
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                else
                {
                    Object.DestroyImmediate(root);
                }
            }

            return Stage1HeroSetupMenu.LoadRequired<GameObject>(path);
        }

        private static void Shape(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var shape = Child(parent, name, PrimitiveType.Cube);
            RemoveCollider(shape);
            shape.transform.localPosition = center;
            shape.transform.localScale = size;
        }

        private static InputActionAsset BuildInput()
        {
            Stage2HeroSetupMenu.EnsureCopy(Stage2HeroSetupMenu.InputPath, InputPath);
            var asset = Stage1HeroSetupMenu.LoadRequired<InputActionAsset>(InputPath);
            var copy = InputActionAsset.FromJson(asset.ToJson());
            try
            {
                var player = copy.FindActionMap("Player", true);
                BindButtons(player, "Attack", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
                BindButtons(player, "Offhand", "<Mouse>/rightButton", "<Gamepad>/leftShoulder");
                BindButtons(player, "Parry", "<Keyboard>/f", "<Gamepad>/leftTrigger");
                string json = copy.ToJson();
                if (json != asset.ToJson())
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

        private static void BindButtons(InputActionMap map, string name, string keyboard, string pad)
        {
            var action = map.FindAction(name) ?? map.AddAction(name, InputActionType.Button);
            EnsureBinding(action, keyboard, "Keyboard&Mouse");
            EnsureBinding(action, pad, "Gamepad");
        }

        private static void EnsureBinding(InputAction action, string path, string group)
        {
            foreach (InputBinding binding in action.bindings)
            {
                if (binding.path == path && Array.IndexOf(binding.groups.Split(';'), group) >= 0)
                {
                    return;
                }
            }

            action.AddBinding(path, groups: group);
        }

        private static void Assemble(bool player, AnimatorController controller, Stage3AnimationClips clips,
            InputActionAsset input, WeaponDefinition sword, ShieldDefinition wood, ShieldDefinition great, CombatConfig config)
        {
            string path = player ? HeroPrefab : DummyPrefab;
            Stage2HeroSetupMenu.EnsureCopy(Stage2HeroSetupMenu.HeroPath, path);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = Path.GetFileNameWithoutExtension(path);
                root.layer = 10;
                Character character = root.GetComponent<Character>();
                using (var identity = new SerializedObject(character))
                {
                    identity.FindProperty("_stableId").intValue = player ? 1 : 2;
                    identity.FindProperty("_faction").enumValueIndex = (int)(player ? Faction.Player : Faction.Enemy);
                    identity.ApplyModifiedPropertiesWithoutUndo();
                }

                Transform points = Child(root.transform, "Points").transform;
                Transform target = Child(points, "TargetPoint").transform;
                target.localPosition = Vector3.up * 1.1f;
                Child(points, "HUDPoint").transform.localPosition = Vector3.up * 2.05f;
                ConfigureController(root, player, input, target);
                string role = player ? "Hero" : "Dummy";
                var health = Component<CharacterHealthComponent>(root);
                SetReference(health, "_config", Config<HealthConfig>("Health/" + role + "Health"));
                var combat = Component<CharacterCombatComponent>(root);
                SetReference(combat, "_config", config);
                SetReference(combat, "_poise", Config<PoiseConfig>("Poise/" + role + "Poise"));
                SetReference(combat, "_death", Config<DeathConfig>("DeathConfig"));
                SetReference(combat, "_shield", player ? wood : null);
                Transform body = Child(Child(root.transform, "Hurtboxes").transform, "BodyHurtbox").transform;
                body.gameObject.layer = LayerMask.NameToLayer("Hurtbox");
                Component<CharacterHurtboxComponent>(body.gameObject).Bind(character);
                BindViews(root, player, controller, clips, sword, wood, great, combat);
                CheckPrefabReferences(root);
                SavePrefab(root, path);
                ValidateCharacter(root, character);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ConfigureController(GameObject root, bool player, InputActionAsset input, Transform target)
        {
            if (player)
            {
                SetReference(root.GetComponent<PlayerInputComponent>(), "_actions", input);
                return;
            }

            Remove<PlayerController>(root);
            Remove<PlayerInputComponent>(root);
            Remove<CharacterTargetingComponent>(root);
            var dummy = Component<TrainingDummyController>(root);
            SetReference(dummy, "_breakHeavy", Config<AttackDefinition>("Attacks/TrainingBreakHeavy"));
            SetReference(dummy, "_unparryable", Config<AttackDefinition>("Attacks/TrainingUnparryable"));
            SetReference(dummy, "_knockdown", Config<AttackDefinition>("Attacks/TrainingKnockdown"));
            var marker = Component<TargetableMarker>(root);
            SetReference(marker, "_aimPoint", target);
            using (var data = new SerializedObject(marker))
            {
                data.FindProperty("_stableId").intValue = 2;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void Remove<T>(GameObject root) where T : Component
        {
            if (root.TryGetComponent(out T component))
            {
                Object.DestroyImmediate(component);
            }
        }

        private static void BindViews(GameObject root, bool player, AnimatorController controller, Stage3AnimationClips clips,
            WeaponDefinition sword, ShieldDefinition wood, ShieldDefinition great, CharacterCombatComponent combat)
        {
            Transform model = root.transform.Find("Presentation/Model");
            var animator = model.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Transform right = Socket(model, true);
            GameObject blade = Mount(right, sword.WeaponView);
            var weapon = Component<WeaponComponent>(blade);
            Component<HitboxComponent>(blade);
            SetReference(weapon, "_definition", sword);
            SetReference(weapon, "_trailStartPoint", blade.transform.Find("TrailStartPoint"));
            SetReference(weapon, "_trailEndPoint", blade.transform.Find("TrailEndPoint"));
            SetReference(combat, "_weapon", weapon);
            Transform left = Socket(model, false);
            GameObject lightView = Mount(left, wood.ShieldView);
            GameObject greatView = Mount(left, great.ShieldView);
            lightView.SetActive(player);
            greatView.SetActive(false);
            var animation = model.GetComponent<CharacterAnimationComponent>();
            SetReference(animation, "_bladeTrail", blade.GetComponentInChildren<TrailRenderer>(true));
            SetReference(animation, "_woodenShieldView", lightView);
            SetReference(animation, "_greatshieldView", greatView);
            using (var fields = new SerializedObject(animation))
            {
                var array = fields.FindProperty("_combatClips");
                array.arraySize = Stage3CombatAnimator.Motions.Length;
                for (int i = 0; i < array.arraySize; i++)
                {
                    array.GetArrayElementAtIndex(i).objectReferenceValue = clips[Stage3CombatAnimator.Motions[i]];
                }

                fields.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static GameObject Mount(Transform socket, GameObject view)
        {
            Transform existing = socket.Find(view.name);
            return existing != null ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(view, socket);
        }

        private static void SavePrefab(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            if (!saved)
            {
                throw new IOException("无法保存角色或装备：" + path);
            }
        }

        private static void CheckPrefabReferences(GameObject root)
        {
            foreach (var item in root.GetComponentsInChildren<Component>(true))
            {
                if (item == null)
                {
                    throw new InvalidDataException(root.name + " 含丢失的组件。");
                }

                using (var data = new SerializedObject(item))
                {
                    var property = data.GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType == SerializedPropertyType.ObjectReference
                            && property.objectReferenceInstanceIDValue != 0 && property.objectReferenceValue == null)
                        {
                            throw new InvalidDataException(item.name + " 存在失效引用 " + property.propertyPath);
                        }
                    }
                }
            }
        }

        private static void ValidateCharacter(GameObject root, Character character)
        {
            var camera = Child(root.transform, "Validation Camera");
            camera.AddComponent<Camera>();
            var controller = camera.AddComponent<CameraController>();
            if (root.TryGetComponent(out PlayerController player))
            {
                SetReference(player, "_camera", controller);
                SetReference(root.GetComponent<CharacterTargetingComponent>(), "_camera", camera.GetComponent<Camera>());
            }

            character.InitializeComponents();
            if (!character.IsInitialized || !character.Combat.HasValidLoadout || !character.Health.HasValidConfig)
            {
                throw new InvalidDataException("角色初始化或战斗负载无效：" + root.name);
            }
        }
    }
}
