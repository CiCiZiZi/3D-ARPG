using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.Animations;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.Items;
using Object = UnityEngine.Object;
using static Game.Editor.Stage1HeroSetupMenu;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    public static class Stage4AssetSetupMenu
    {
        public const string ConfigFolder = "Assets/GameData/Configs/Stage4/";

        public const string InputPath = ConfigFolder + "Stage4InputActions.inputactions";

        public const string ControllerPath = "Assets/GameData/Animations/HeroRpg_Stage4.controller";

        public const string HeroPrefab = "Assets/Prefabs/Characters/Hero_Stage4.prefab";

        public const string DummyPrefab = "Assets/Prefabs/Characters/EnemyDummy_Stage4.prefab";

        internal const string StatusConfigPath = ConfigFolder + "StatusEffectConfig.asset";

        internal const string ClimbConfigPath = ConfigFolder + "ClimbConfig.asset";

        internal const string StampPath = Stage4StaticAssetImporter.ImportFolder + "assembly-stamp.txt";

        private static readonly string[] SourcePaths =
        {
            Stage4StaticAssetImporter.ManifestPath,
            Stage3CombatSetupMenu.HeroPrefab,
            Stage3CombatSetupMenu.DummyPrefab,
            Stage3CombatSetupMenu.InputPath,
            Stage3CombatSetupMenu.ControllerPath,
            "Assets/Scripts/Editor/Stage4AssetSetupMenu.cs",
            "Assets/Scripts/Editor/Stage4ItemAssets.cs",
            "Assets/Scripts/Editor/Stage4StaticAssetImporter.cs",
            "Assets/Scripts/Editor/Stage4AnimationClips.cs",
            "Assets/Scripts/Editor/Stage4Animator.cs",
            "Assets/Scripts/Editor/Stage4OriginalMotion.cs",
            "Assets/Scripts/Editor/Stage4MeleeAssets.cs",
            "Assets/Scripts/Editor/Stage4MeleeData.cs",
            "Assets/Scripts/Editor/Stage4RuneAssets.cs",
            "Assets/Scripts/Characters/Movement/ClimbConfig.cs",
            "Assets/Scripts/Editor/Stage3AttackBaker.cs",
            Stage4MeleeData.RootCurvePath
        };

        private static readonly (string Name, string Keyboard, string Pad)[] NewBindings =
        {
            ("Aim", "<Keyboard>/r", "<Gamepad>/rightTrigger"),
            ("OffhandAttack", "<Keyboard>/v", "<Gamepad>/rightShoulder"),
            ("UseFood", "<Keyboard>/h", "<Gamepad>/dpad/down"),
            ("UseQuick", "<Keyboard>/g", "<Gamepad>/dpad/up"),
            ("Rune0", "<Keyboard>/3", null),
            ("Rune1", "<Keyboard>/4", null),
            ("Rune2", "<Keyboard>/5", null),
            ("Rune3", "<Keyboard>/6", null),
            ("RuneModifier", null, "<Gamepad>/select"),
            ("Inventory", "<Keyboard>/i", "<Gamepad>/start"),
            ("DebugFocus", "<Keyboard>/f8", null)
        };

        private static readonly (EquipmentSlot Slot, ItemId Item)[] InitialEquipment =
        {
            (EquipmentSlot.RightHand0, ItemId.Sword),
            (EquipmentSlot.RightHand1, ItemId.Greatsword),
            (EquipmentSlot.RightHand2, ItemId.ShortBow),
            (EquipmentSlot.LeftHand0, ItemId.WoodenShield),
            (EquipmentSlot.LeftHand1, ItemId.GlacialGreatshield),
            (EquipmentSlot.LeftHand2, ItemId.Torch),
            (EquipmentSlot.ToolAxe, ItemId.CopperAxe),
            (EquipmentSlot.ToolPickaxe, ItemId.CopperPickaxe),
            (EquipmentSlot.ToolShovel, ItemId.CopperShovel)
        };

        private static readonly ItemStack[] InitialItems =
        {
            new ItemStack(ItemId.Helmet, 1),
            new ItemStack(ItemId.Armor, 1),
            new ItemStack(ItemId.Pants, 1),
            new ItemStack(ItemId.Gloves, 1),
            new ItemStack(ItemId.AgilityRing, 1),
            new ItemStack(ItemId.ScarletRing, 1),
            new ItemStack(ItemId.SolaceRing, 1),
            new ItemStack(ItemId.MushroomSoup, 4),
            new ItemStack(ItemId.Jerky, 2),
            new ItemStack(ItemId.FocusVial, 2),
            new ItemStack(ItemId.FlamescaleOil, 2),
            new ItemStack(ItemId.ConcussiveBomb, 3),
            new ItemStack(ItemId.StandardArrow, 24)
        };

        [MenuItem("Tools/3DARPG/Stage 4/Assemble RPG Assets")]
        public static void Setup() => Setup(Array.IndexOf(Environment.GetCommandLineArgs(), "-stage4ForceRebuild") >= 0);

        internal static void Setup(bool forceRebuild)
        {
            var importer = new Stage4StaticAssetImporter();
            string source = FileSignature(SourcePaths) + Stage4AnimationClips.InputSignature();
            EnsureLayers();
            if (!forceRebuild && File.Exists(StampPath) && File.Exists(HeroPrefab) && File.Exists(DummyPrefab)
                && File.ReadAllText(StampPath) == source + OutputSignature())
            {
                Debug.Log("Stage 4 RPG 资源已是最新，装配无写入。");
                return;
            }

            EnsureFolder(ConfigFolder.TrimEnd('/'));
            importer.Import();
            ItemDefinition[] items = Stage4ItemAssets.Build();
            StatusEffectConfig status = BuildStatusConfig();
            var controller = LoadOrCopy<AnimatorController>(Stage3CombatSetupMenu.ControllerPath, ControllerPath);
            InputActionAsset input = BuildInput();
            AssembleWithMotions(controller, input, items, importer, status);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            File.WriteAllText(StampPath, source + OutputSignature(), new UTF8Encoding(false));
            Debug.Log("Stage 4 RPG 资源装配完成。");
        }

        internal static T CopyDefinition<T>(string source, string target) where T : Object
        {
            return LoadOrCopy<T>(source, ConfigFolder + target);
        }

        internal static GameObject Child(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                return existing.gameObject;
            }

            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }

        internal static void SavePrefab(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            if (!saved)
            {
                throw new IOException("无法保存 Stage 4 预制体：" + path);
            }
        }

        internal static string OutputSignature()
        {
            var files = new List<string>();
            files.AddRange(Directory.GetFiles(Stage4StaticAssetImporter.ArtFolder, "*", SearchOption.AllDirectories));
            files.AddRange(Directory.GetFiles(ConfigFolder, "*", SearchOption.AllDirectories));
            if (Directory.Exists(Stage4AnimationClips.Folder))
            {
                files.AddRange(Directory.GetFiles(Stage4AnimationClips.Folder, "*", SearchOption.AllDirectories));
            }

            foreach (string path in new[] { ControllerPath, HeroPrefab, DummyPrefab,
                Stage4AnimationClips.Folder.TrimEnd('/'), Stage4StaticAssetImporter.ArtFolder.TrimEnd('/'), ConfigFolder.TrimEnd('/') })
            {
                if (File.Exists(path))
                {
                    files.Add(path);
                }

                files.Add(path + ".meta");
            }

            files.Sort(StringComparer.Ordinal);
            return FileSignature(files);
        }

        private static string FileSignature(IEnumerable<string> paths)
        {
            var result = new StringBuilder();
            foreach (string path in paths)
            {
                result.Append(path.Replace('\\', '/')).Append(' ');
                result.AppendLine(File.Exists(path) ? Stage4StaticAssetImporter.HashFile(path) : "Missing");
            }

            return result.ToString();
        }

        private static void EnsureLayers()
        {
            Object manager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0];
            using var tags = new SerializedObject(manager);
            SerializedProperty layers = tags.FindProperty("layers");
            foreach (string name in new[] { "Stage4Interactable", "Stage4Platform" })
            {
                int vacant = -1;
                bool exists = false;
                for (int index = 8; index < layers.arraySize; index++)
                {
                    string layer = layers.GetArrayElementAtIndex(index).stringValue;
                    if (layer == name)
                    {
                        exists = true;
                        break;
                    }

                    if (vacant < 0 && string.IsNullOrEmpty(layer))
                    {
                        vacant = index;
                    }
                }

                if (!exists)
                {
                    if (vacant < 0)
                    {
                        throw new InvalidOperationException("没有可用于 " + name + " 的 Layer。");
                    }

                    layers.GetArrayElementAtIndex(vacant).stringValue = name;
                }
            }

            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T LoadOrCopy<T>(string source, string path) where T : Object
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) == null)
            {
                EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                if (!AssetDatabase.CopyAsset(source, path))
                {
                    throw new IOException($"无法复制封版资产 {source} 到 {path}。");
                }
            }

            return LoadRequired<T>(path);
        }

        private static InputActionAsset BuildInput()
        {
            string source = File.ReadAllText(Stage3CombatSetupMenu.InputPath);
            var pattern = new Regex(@"(""name""\s*:\s*""Interact""[^}]*?""interactions""\s*:\s*)""[^""]*""");
            if (pattern.Matches(source).Count != 1)
            {
                throw new InvalidDataException("封版输入资产的 Player/Interact 动作格式变动。");
            }

            InputActionAsset copy = InputActionAsset.FromJson(pattern.Replace(source, "$1\"\""));
            try
            {
                InputActionMap player = copy.FindActionMap("Player", true);
                var ids = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach ((string name, string keyboard, string pad) in NewBindings)
                {
                    InputAction action = player.AddAction(name, InputActionType.Button);
                    ids.Add(action.id.ToString(), StableInputId("Player/" + name));
                    AddBinding(action, keyboard, "Keyboard&Mouse", ids);
                    AddBinding(action, pad, "Gamepad", ids);
                }

                string json = copy.ToJson();
                foreach (var pair in ids)
                {
                    json = json.Replace(pair.Key, pair.Value);
                }

                if (!File.Exists(InputPath) || File.ReadAllText(InputPath) != json)
                {
                    File.WriteAllText(InputPath, json, new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(InputPath, ImportAssetOptions.ForceSynchronousImport);
                }
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }

            return LoadRequired<InputActionAsset>(InputPath);
        }

        private static void AddBinding(InputAction action, string path, string group, Dictionary<string, string> ids)
        {
            if (path != null)
            {
                action.AddBinding(path, groups: group);
                ids.Add(action.bindings[action.bindings.Count - 1].id.ToString(), StableInputId("Player/" + action.name + "/" + path));
            }
        }

        private static string StableInputId(string name)
        {
            using var hash = SHA256.Create();
            byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes("3DARPG/Stage4/" + name));
            return new Guid(bytes.AsSpan(0, 16)).ToString();
        }

        private static void AssembleWithMotions(AnimatorController controller, InputActionAsset input,
            ItemDefinition[] items, Stage4StaticAssetImporter importer, StatusEffectConfig status)
        {
            GameObject source = PrefabUtility.LoadPrefabContents(Stage3CombatSetupMenu.HeroPrefab);
            try
            {
                Transform model = source.transform.Find("Presentation/Model");
                Transform right = Socket(model, "armR1_hand_weapon_socket", "RightHandWeaponSocket");
                Transform left = Socket(model, "armL1_forearm_shield_socket", "LeftHandShieldSocket");
                using var clips = new Stage4AnimationClips(model);
                clips.CleanCopies();
                Dictionary<string, AttackDefinition.RootKey[]> curves = Stage4MeleeData.ReadCurves(out Stage4MeleeData.LadderCurves ladder);
                Stage4MeleeAssets.Build(model, right, left, clips, items, curves);
                RuneDefinition[] runes = Stage4RuneAssets.Build(model, right, clips, items, curves);
                Stage4Animator.Build(controller, model, clips);
                ClimbConfig climb = BuildClimbConfig(clips, ladder);
                Assemble(true, controller, input, items, importer, clips, runes, status, climb);
                Assemble(false, controller, input, items, importer, clips, runes, status, null);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(source);
            }
        }

        private static void Assemble(bool isHero, AnimatorController controller, InputActionAsset input,
            ItemDefinition[] items, Stage4StaticAssetImporter importer, Stage4AnimationClips clips, RuneDefinition[] runes,
            StatusEffectConfig status, ClimbConfig climb)
        {
            string path = isHero ? HeroPrefab : DummyPrefab;
            LoadOrCopy<GameObject>(isHero ? Stage3CombatSetupMenu.HeroPrefab : Stage3CombatSetupMenu.DummyPrefab, path);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = Path.GetFileNameWithoutExtension(path);
                ConfigureStats(root, isHero);
                SetReference(Component<CharacterStatusEffectComponent>(root), "_config", status);
                CopyCharacterConfigs(root, isHero);
                Transform model = root.transform.Find("Presentation/Model");
                Animator animator = model.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                if (isHero)
                {
                    SetReference(root.GetComponent<CharacterActionComponent>(), "_climbConfig", climb);
                    SetReference(root.GetComponent<PlayerInputComponent>(), "_actions", input);
                    ConfigureEquipment(root, items);
                    ConfigureInventory(root);
                    ConfigureRunes(root, runes);
                    MountHeroViews(root, model, items, importer);
                    BindMotions(model.GetComponent<CharacterAnimationComponent>(), clips);
                }

                SavePrefab(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static ClimbConfig BuildClimbConfig(Stage4AnimationClips clips, Stage4MeleeData.LadderCurves ladder)
        {
            ClimbConfig config = Stage4ItemAssets.GetOrCreate<ClimbConfig>("ClimbConfig");
            ClimbConfig authored = ScriptableObject.CreateInstance<ClimbConfig>();
            try
            {
                authored.name = config.name;
                ladder?.ApplyTo(authored);
                authored.ValidateLadderCurves();
                using var fields = new SerializedObject(authored);
                SerializedProperty slots = fields.FindProperty("_edgeClips");
                slots.GetArrayElementAtIndex(0).objectReferenceValue = clips.Get("Edge0_5m");
                slots.GetArrayElementAtIndex(1).objectReferenceValue = clips.Get("Edge1m");
                slots.GetArrayElementAtIndex(2).objectReferenceValue = clips.Get("Edge2m");
                slots.GetArrayElementAtIndex(3).objectReferenceValue = clips.Get("EdgeGreatsword1m");
                fields.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.CopySerialized(authored, config);
                EditorUtility.SetDirty(config);
                return config;
            }
            finally
            {
                Object.DestroyImmediate(authored);
            }
        }

        private static void ConfigureRunes(GameObject root, RuneDefinition[] runes)
        {
            Component<CharacterFocusComponent>(root);
            Component<CharacterInteractionComponent>(root);
            using var fields = new SerializedObject(Component<CharacterRuneComponent>(root));
            fields.FindProperty("_chargeStrike").objectReferenceValue = runes[0];
            fields.FindProperty("_fireDash").objectReferenceValue = runes[1];
            fields.FindProperty("_breakerThrust").objectReferenceValue = runes[2];
            fields.FindProperty("_fireSlam").objectReferenceValue = runes[3];
            fields.FindProperty("_return").objectReferenceValue = runes[4];
            fields.FindProperty("_heal").objectReferenceValue = runes[5];
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static StatusEffectConfig BuildStatusConfig()
        {
            var config = Stage4ItemAssets.GetOrCreate<StatusEffectConfig>("StatusEffectConfig");
            ModifierDefinition grace = Stage4ItemAssets.ConfigureModifier("FrostGrace", 1001, 30f, ModifierExclusiveGroup.None,
                false, new StatModification(StatType.FrostBuildupResistance, 1f, 0f, 0f));
            ModifierDefinition flammable = Stage4ItemAssets.ConfigureModifier("InfectionFlammable", 1002, 15f,
                ModifierExclusiveGroup.None, true, new StatModification(StatType.FireDamageTaken, 0f, 0.25f, 0f));
            SetReference(config, "_frostGrace", grace);
            SetReference(config, "_infectionFlammable", flammable);
            return config;
        }

        private static void BindMotions(CharacterAnimationComponent animation, Stage4AnimationClips clips)
        {
            using var data = new SerializedObject(animation);
            SerializedProperty slots = data.FindProperty("_stage4Clips");
            slots.arraySize = Stage4AnimationClips.Slots.Length;
            for (int index = 0; index < slots.arraySize; index++)
            {
                slots.GetArrayElementAtIndex(index).objectReferenceValue = clips.Get(Stage4AnimationClips.Slots[index].Key);
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureStats(GameObject root, bool isHero)
        {
            var config = Stage4ItemAssets.GetOrCreate<Stage4StatsConfig>(isHero ? "HeroStats" : "DummyStats");
            using var fields = new SerializedObject(config);
            Stage4ItemAssets.SetStats(fields.FindProperty("_baseStats"), new[]
            {
                new StatModification(StatType.MaxStamina, isHero ? 60f : 50f, 0f, 0f),
                new StatModification(StatType.StaminaRegen, 35f, 0f, 0f),
                new StatModification(StatType.RunStaminaCost, 10f, 0f, 0f),
                new StatModification(StatType.MaxFocus, 100f, 0f, 0f),
                new StatModification(StatType.EquipmentLoad, 170f, 0f, 0f),
                new StatModification(StatType.BuildupResistance, isHero ? 0.25f : 0f, 0f, 0f)
            });
            fields.ApplyModifiedPropertiesWithoutUndo();
            if (!config.IsValid())
            {
                throw new InvalidDataException("Stage 4 角色属性底表无效：" + config.name);
            }

            SetReference(Component<CharacterStatsComponent>(root), "_config", config);
        }

        private static void CopyCharacterConfigs(GameObject root, bool isHero)
        {
            var actions = root.GetComponent<CharacterActionComponent>();
            CopyReference<ActionConfig>(actions, "_config", "ActionConfig");
            CopyReference<DodgeConfig>(actions, "_dodgeConfig", "DodgeConfig");
            CopyReference<JumpConfig>(actions, "_jumpConfig", "JumpConfig");
            MovementConfig movement = CopyReference<MovementConfig>(root.GetComponent<CharacterMovementComponent>(), "_config", "MovementConfig");
            CopyReference<StaminaConfig>(root.GetComponent<CharacterStaminaComponent>(), "_config", "StaminaConfig");
            string role = isHero ? "Hero" : "Dummy";
            CopyReference<HealthConfig>(root.GetComponent<CharacterHealthComponent>(), "_config", role + "Health");
            var combat = root.GetComponent<CharacterCombatComponent>();
            CombatConfig combatConfig = CopyReference<CombatConfig>(combat, "_config", "CombatConfig");
            int platformBit = 1 << LayerMask.NameToLayer("Stage4Platform");
            IncludePlatformLayer(movement, "_groundMask", platformBit);
            IncludePlatformLayer(movement, "_solidMask", platformBit);
            ConfigureCombatBudget(combatConfig, platformBit);
            CopyReference<PoiseConfig>(combat, "_poise", role + "Poise");
            CopyReference<DeathConfig>(combat, "_death", "DeathConfig");
            if (isHero)
            {
                CopyReference<TargetingConfig>(root.GetComponent<CharacterTargetingComponent>(), "_config", "TargetingConfig");
            }
        }

        private static void ConfigureCombatBudget(CombatConfig config, int platformBit)
        {
            using var fields = new SerializedObject(config);
            fields.FindProperty("_maxCharacters").intValue = 8;
            fields.FindProperty("_maxHurtboxesPerCharacter").intValue = 8;
            fields.FindProperty("_maxTracks").intValue = 2;
            fields.FindProperty("_queryCapacity").intValue = 128;
            fields.FindProperty("_hitKeyCapacity").intValue = 128;
            fields.FindProperty("_queueCapacity").intValue = 512;
            fields.FindProperty("_flushLimit").intValue = 2048;
            fields.FindProperty("_staticMask").intValue |= platformBit;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T CopyReference<T>(Object owner, string property, string key) where T : Object
        {
            using var fields = new SerializedObject(owner);
            SerializedProperty reference = fields.FindProperty(property);
            string source = AssetDatabase.GetAssetPath(reference.objectReferenceValue);
            T copy = CopyDefinition<T>(source, key + ".asset");
            reference.objectReferenceValue = copy;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return copy;
        }

        private static void IncludePlatformLayer(Object config, string field, int bit)
        {
            using var fields = new SerializedObject(config);
            SerializedProperty mask = fields.FindProperty(field);
            mask.intValue |= bit;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureEquipment(GameObject root, ItemDefinition[] items)
        {
            var equipment = Component<CharacterEquipmentComponent>(root);
            using var fields = new SerializedObject(equipment);
            SerializedProperty catalog = fields.FindProperty("_items");
            catalog.arraySize = items.Length;
            for (int index = 0; index < items.Length; index++)
            {
                catalog.GetArrayElementAtIndex(index).objectReferenceValue = items[index];
            }

            SerializedProperty equipped = fields.FindProperty("_initialEquipment");
            equipped.arraySize = (int)EquipmentSlot.ToolShovel + 1;
            for (int index = 0; index < equipped.arraySize; index++)
            {
                equipped.GetArrayElementAtIndex(index).objectReferenceValue = null;
            }

            foreach ((EquipmentSlot slot, ItemId id) in InitialEquipment)
            {
                equipped.GetArrayElementAtIndex((int)slot).objectReferenceValue = items[(int)id - 1];
            }

            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureInventory(GameObject root)
        {
            var inventory = Component<CharacterInventoryComponent>(root);
            using var fields = new SerializedObject(inventory);
            SerializedProperty stacks = fields.FindProperty("_initialItems");
            stacks.arraySize = InitialItems.Length;
            for (int index = 0; index < InitialItems.Length; index++)
            {
                SerializedProperty stack = stacks.GetArrayElementAtIndex(index);
                stack.FindPropertyRelative("_item").intValue = (int)InitialItems[index].Item;
                stack.FindPropertyRelative("_count").intValue = InitialItems[index].Count;
            }

            fields.FindProperty("_initialFood").intValue = (int)ItemId.MushroomSoup;
            SerializedProperty quick = fields.FindProperty("_initialQuick");
            quick.arraySize = 3;
            quick.GetArrayElementAtIndex(0).intValue = (int)ItemId.FocusVial;
            quick.GetArrayElementAtIndex(1).intValue = (int)ItemId.FlamescaleOil;
            quick.GetArrayElementAtIndex(2).intValue = (int)ItemId.ConcussiveBomb;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MountHeroViews(GameObject root, Transform model, ItemDefinition[] items, Stage4StaticAssetImporter importer)
        {
            Transform right = Socket(model, "armR1_hand_weapon_socket", "RightHandWeaponSocket");
            Transform left = Socket(model, "armL1_forearm_shield_socket", "LeftHandShieldSocket");
            Transform tool = Socket(model, "armR1_hand_weapon_socket", "ToolSocket");
            tool.localRotation = right.localRotation;
            Transform back = Socket(model, "spineC1_backR_weapon_socket", "BackSocket");
            var component = Component<CharacterModelComponent>(model.gameObject);
            using var fields = new SerializedObject(component);
            fields.FindProperty("_rightHandWeaponSocket").objectReferenceValue = right;
            fields.FindProperty("_leftHandShieldSocket").objectReferenceValue = left;
            fields.FindProperty("_toolSocket").objectReferenceValue = tool;
            fields.FindProperty("_backSocket").objectReferenceValue = back;
            SerializedProperty mounted = fields.FindProperty("_mounted");
            mounted.arraySize = InitialEquipment.Length;
            for (int index = 0; index < InitialEquipment.Length; index++)
            {
                ItemId id = InitialEquipment[index].Item;
                ItemDefinition item = items[(int)id - 1];
                Stage4StaticAssetImporter.ModelEntry pose = importer.Model(Stage4ItemAssets.Key(id));
                Transform socket = pose.Socket switch
                {
                    "RightHandWeaponSocket" => right,
                    "LeftHandShieldSocket" => left,
                    "ToolSocket" => tool,
                    _ => throw new InvalidDataException("无效挂点：" + pose.Socket)
                };
                GameObject view = Mount(socket, item, pose);
                SerializedProperty entry = mounted.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("_item").intValue = (int)id;
                entry.FindPropertyRelative("_instance").objectReferenceValue = view;
                if (id == ItemId.Sword)
                {
                    BindSword(root, model.GetComponent<CharacterAnimationComponent>(), view, item.Weapon);
                }
            }

            MountStowedViews(back, items, fields.FindProperty("_stowed"));
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MountStowedViews(Transform back, ItemDefinition[] items, SerializedProperty stowed)
        {
            stowed.arraySize = (int)ItemId.ShortBow - (int)ItemId.Sword + 1;
            for (int index = 0; index < stowed.arraySize; index++)
            {
                ItemDefinition item = items[(int)ItemId.Sword - 1 + index];
                GameObject view = Mount(back, item, Vector3.zero, Vector3.zero);
                view.SetActive(false);
                SerializedProperty entry = stowed.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("_item").intValue = (int)item.Id;
                entry.FindPropertyRelative("_instance").objectReferenceValue = view;
            }
        }

        private static Transform Socket(Transform model, string boneName, string socket)
        {
            Transform bone = Array.Find(model.GetComponentsInChildren<Transform>(true), child => child.name == boneName);
            if (bone == null)
            {
                throw new InvalidDataException("封版骨架缺少挂点骨：" + boneName);
            }

            return Child(bone, socket).transform;
        }

        private static GameObject Mount(Transform socket, ItemDefinition item, Stage4StaticAssetImporter.ModelEntry model)
        {
            GameObject view = Mount(socket, item, model.Position, model.Euler);
            view.SetActive(item.Id is ItemId.Sword or ItemId.WoodenShield);
            return view;
        }

        private static GameObject Mount(Transform socket, ItemDefinition item, Vector3 position, Vector3 euler)
        {
            string name = "Stage4_" + item.Id;
            Transform existing = socket.Find(name);
            GameObject view = existing != null ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(item.View, socket);
            view.name = name;
            view.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(euler));
            view.transform.localScale = Vector3.one;
            return view;
        }

        private static void BindSword(GameObject root, CharacterAnimationComponent animation, GameObject view, WeaponDefinition sword)
        {
            var combat = root.GetComponent<CharacterCombatComponent>();
            using var combatFields = new SerializedObject(combat);
            var oldWeapon = (WeaponComponent)combatFields.FindProperty("_weapon").objectReferenceValue;
            using var animationFields = new SerializedObject(animation);
            GameObject oldWood = animationFields.FindProperty("_woodenShieldView").objectReferenceValue as GameObject;
            GameObject oldGreat = animationFields.FindProperty("_greatshieldView").objectReferenceValue as GameObject;
            var weapon = Component<WeaponComponent>(view);
            Component<HitboxComponent>(view);
            SetReference(weapon, "_definition", sword);
            Transform start = Child(view.transform, "TrailStartPoint").transform;
            Transform tip = Child(view.transform, "TrailEndPoint").transform;
            start.localPosition = Vector3.up * ((12189f - 41156f) / 65536f);
            tip.localPosition = Vector3.up * ((12189f + 41156f) / 65536f);
            var trail = Component<TrailRenderer>(tip.gameObject);
            trail.emitting = false;
            trail.time = 0.09f;
            trail.widthMultiplier = 0.08f;
            trail.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            SetReference(weapon, "_trailStartPoint", start);
            SetReference(weapon, "_trailEndPoint", tip);
            combatFields.FindProperty("_weapon").objectReferenceValue = weapon;
            combatFields.FindProperty("_shield").objectReferenceValue = null;
            combatFields.ApplyModifiedPropertiesWithoutUndo();
            animationFields.FindProperty("_bladeTrail").objectReferenceValue = trail;
            animationFields.FindProperty("_woodenShieldView").objectReferenceValue = null;
            animationFields.FindProperty("_greatshieldView").objectReferenceValue = null;
            animationFields.ApplyModifiedPropertiesWithoutUndo();
            if (oldWeapon != null && oldWeapon != weapon)
            {
                RemoveEmbeddedView(oldWeapon.gameObject);
            }

            RemoveEmbeddedView(oldWood);
            RemoveEmbeddedView(oldGreat);
        }

        private static void RemoveEmbeddedView(GameObject view)
        {
            if (view != null)
            {
                if (PrefabUtility.IsAnyPrefabInstanceRoot(view))
                {
                    PrefabUtility.UnpackPrefabInstance(view, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                }

                Object.DestroyImmediate(view);
            }
        }

        private static T Component<T>(GameObject node) where T : Component
        {
            return node.TryGetComponent(out T component) ? component : node.AddComponent<T>();
        }
    }
}
