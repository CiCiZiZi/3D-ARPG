using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Items;
using Game.UI;
using Game.World;
using ShowcaseMark = Game.Stage4VisualShowcase.Mark;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    public static class Stage4WhiteboxSetupMenu
    {
        public const string ScenePath = "Assets/Scenes/Stage4_WhiteboxTest.unity";

        private const string RootName = "Stage 4 Exploration";

        [MenuItem("Tools/3DARPG/Stage 4/Assemble Exploration Whitebox")]
        public static void Setup()
        {
            Stage4AssetSetupMenu.Setup();
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool openedHere = !scene.IsValid() || !scene.isLoaded;
            if (openedHere)
            {
                bool untitled = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(previous.path);
                if (untitled && previous.isDirty && !Application.isBatchMode
                    && !EditorSceneManager.EnsureUntitledSceneHasBeenSaved("请先保存当前未命名场景。"))
                {
                    return;
                }

                bool single = untitled && string.IsNullOrEmpty(previous.path);
                scene = File.Exists(ScenePath) ? EditorSceneManager.OpenScene(ScenePath, single ? OpenSceneMode.Single : OpenSceneMode.Additive)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, single ? NewSceneMode.Single : NewSceneMode.Additive);
            }

            try
            {
                SceneManager.SetActiveScene(scene);
                GameObject root = Array.Find(scene.GetRootGameObjects(), item => item.name == RootName);
                Assemble((root != null ? root : new GameObject(RootName)).transform);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new IOException("无法保存 Stage 4 探索白模场景。");
                }
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded && previous != scene)
                {
                    SceneManager.SetActiveScene(previous);
                    if (openedHere)
                    {
                        EditorSceneManager.CloseScene(scene, true);
                    }
                }
            }
        }

        public static void BuildStandaloneSmoke()
        {
            string player = Path.GetFullPath("Builds/Stage4Standalone/Stage4Whitebox.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(player));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                locationPathName = player,
                options = BuildOptions.Development | BuildOptions.IncludeTestAssemblies | BuildOptions.StrictMode
            });
            if (report == null)
            {
                throw new InvalidOperationException("Unity 未返回 Stage 4 白模构建报告。");
            }

            BuildSummary result = report.summary;
            Debug.Log($"T42 StandaloneWindows64 result={result.result} errors={result.totalErrors} warnings={result.totalWarnings} bytes={result.totalSize}");
            if (result.result != BuildResult.Succeeded || result.totalErrors != 0 || !File.Exists(player))
            {
                throw new InvalidOperationException("Stage 4 白模 Standalone 构建失败。");
            }
        }

        private static void Assemble(Transform root)
        {
            Transform geometry = Child(root, "Geometry").transform;
            Block(geometry, "Floor", new Vector3(11f, -0.5f, 15f), new Vector3(56f, 1f, 54f));
            Marker(geometry, "Spawn lane marker", new Vector3(-2f, 0.01f, 0f), new Vector3(0.15f, 0.02f, 4f));
            Transform spawn = Child(root, "Initial Spawn").transform;
            spawn.localPosition = new Vector3(0f, 0.02f, 1f);
            Character hero = Actor(root, Stage4AssetSetupMenu.HeroPrefab, "Hero_Stage4", spawn.localPosition, 0f, 1);
            Transform equipment = MakeEquipmentStation(root);
            Transform melee = MakeMeleeLane(root);
            Character[] actors = MakeTrainingTargets(root, hero, out Transform[] targetSpawns);
            Stage4World world = MakeWorld(root, actors);
            MakeWhisper(root, world, "Whisper — Arrival", Vector3.zero, 1);
            Transform returnWhisper = MakeWhisper(root, world, "Whisper — Return", new Vector3(0f, 0f, 22f), 2);
            Transform returnVisit = Child(returnWhisper, "Visitor Spawn").transform;
            returnVisit.localPosition = new Vector3(0f, 0f, -0.90f);
            GameObject blocker = Block(returnWhisper, "Return Landing Blocker", new Vector3(0f, 0.90f, 0.90f),
                new Vector3(1.1f, 1.8f, 1.1f));
            blocker.SetActive(false);
            Transform food = MakeFoodStation(root, world);
            Transform tools = MakeToolsStation(root, world);
            Transform bombs = MakeBombRange(root);
            MovementConfig movement = AssetDatabase.LoadAssetAtPath<MovementConfig>(Stage4AssetSetupMenu.ConfigFolder + "MovementConfig.asset");
            Transform climb = MakeClimbStation(root, world, movement.SkinWidth, out Transform ladderTop);
            Transform platforms = MakePlatformStation(root, world);
            MakePickupPool(root, world);
            MakeCamera(root, hero);
            var station = Component<Stage4WhiteboxStation>(Child(root, "Focus Station (F8)"));
            ConfigureStation(station, world, hero, blocker, new[]
            {
                ("_initialSpawn", spawn), ("_returnSpawn", returnVisit), ("_equipmentSpawn", equipment),
                ("_meleeSpawn", melee), ("_foodSpawn", food), ("_toolSpawn", tools), ("_bombSpawn", bombs),
                ("_climbSpawn", climb), ("_ladderTopSpawn", ladderTop), ("_platformSpawn", platforms)
            });
            ConfigureTargetResets(station, actors, targetSpawns);
            MakeStationUi(root, station, hero, world);
            MakeShowcase(root, station, world, actors, new[] { equipment, melee, bombs, food, tools, climb, platforms });

            Light light = Component<Light>(Child(root, "Sun"));
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
        }

        private static Transform MakeEquipmentStation(Transform root)
        {
            Transform station = Child(root, "Equipment Table").transform;
            station.localPosition = new Vector3(-8f, 0f, 0f);
            Block(station, "Equipment Bench", new Vector3(0f, 0.48f, 1.35f), new Vector3(3.2f, 0.96f, 0.75f));
            float[] weights = { 10f, 75f, 110f, 185f };
            for (int i = 0; i < weights.Length; i++)
            {
                Marker(station, "Weight " + weights[i].ToString(CultureInfo.InvariantCulture),
                    new Vector3(-1.2f + i * 0.65f, 0.98f, 1.35f), new Vector3(0.30f, 0.04f, 0.20f + 0.10f * i));
            }

            RenameGeneratedChild(station, "Scarlet H/F", "Scarlet Health Focus");
            Marker(station, "Scarlet Health Focus", new Vector3(1.35f, 0.98f, 1.35f), new Vector3(0.22f, 0.04f, 0.40f));
            return FixtureSpawn(station, new Vector3(0f, 0.02f, -0.55f));
        }

        private static Transform MakeMeleeLane(Transform root)
        {
            Transform station = Child(root, "Melee and Runes").transform;
            station.localPosition = new Vector3(8f, 0f, 0f);
            AddDistanceScale(station, 20, new Vector3(0f, 0f, -2.50f));
            Block(station, "Near Obstacle", new Vector3(2f, 0.95f, 1.35f), new Vector3(0.85f, 1.90f, 0.20f));
            Marker(station, "0.75 m Approach", new Vector3(2f, 0.01f, 0.50f), new Vector3(0.70f, 0.02f, 0.08f));
            return FixtureSpawn(station, new Vector3(0f, 0.02f, -0.65f));
        }

        private static Character[] MakeTrainingTargets(Transform root, Character hero, out Transform[] spawns)
        {
            var layouts = new (string Name, float X, float Z, float Yaw, int Id)[]
            {
                ("Rune Target A", 7.55f, 2.20f, 180f, 2), ("Rune Target B", 8.45f, 2.20f, 180f, 3),
                ("Double Hurtbox Target", 12f, 0f, 180f, 5), ("Light Shield Target", 16f, 0f, 180f, 6),
                ("Great Shield Target", 20f, 0f, 180f, 7), ("Boss Flag Target", 24f, 0f, 180f, 8),
                ("Bomb Range Target", 13f, 16f, 270f, 4)
            };
            var actors = new Character[layouts.Length + 1];
            spawns = new Transform[layouts.Length];
            actors[0] = hero;
            Transform markers = Child(root, "Training Spawns").transform;
            for (int i = 0; i < layouts.Length; i++)
            {
                var layout = layouts[i];
                Vector3 position = new Vector3(layout.X, 0.02f, layout.Z);
                actors[i + 1] = Actor(root, Stage4AssetSetupMenu.DummyPrefab, layout.Name, position, layout.Yaw, layout.Id);
                spawns[i] = Child(markers, layout.Name).transform;
                spawns[i].SetLocalPositionAndRotation(position, Quaternion.Euler(0f, layout.Yaw, 0f));
            }

            ConfigureTrainingBody(actors[3]);
            SetReference(actors[4].GetComponent<CharacterCombatComponent>(), "_shield", WhiteboxShield("WoodenShield"));
            SetReference(actors[5].GetComponent<CharacterCombatComponent>(), "_shield", WhiteboxShield("GlacialGreatshield"));
            ConfigureTrainingStats(actors[2], false);
            ConfigureTrainingStats(actors[6], true);
            ConfigureRangeBody(actors[7]);
            return actors;
        }

        private static ShieldDefinition WhiteboxShield(string name)
        {
            return Stage1HeroSetupMenu.LoadRequired<ShieldDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Shields/" + name + ".asset");
        }

        private static void ConfigureTrainingStats(Character actor, bool boss)
        {
            var stats = Stage4ItemAssets.GetOrCreate<Stage4StatsConfig>(boss ? "DummyBossStats" : "DummyFlammableStats");
            var baseline = Stage1HeroSetupMenu.LoadRequired<Stage4StatsConfig>(Stage4AssetSetupMenu.ConfigFolder + "DummyStats.asset");
            var modifiers = new StatModification[baseline.BaseStats.Length + (boss ? 0 : 1)];
            baseline.BaseStats.CopyTo(modifiers);
            using var fields = new SerializedObject(stats);
            fields.FindProperty("_isBoss").boolValue = boss;
            if (!boss)
            {
                modifiers[modifiers.Length - 1] = new StatModification(StatType.FireDamageTaken, 0f, 0.25f, 0f);
            }

            Stage4ItemAssets.SetStats(fields.FindProperty("_baseStats"), modifiers);
            fields.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(stats);
            SetReference(actor.GetComponent<CharacterStatsComponent>(), "_config", stats);
        }

        private static void ConfigureTrainingBody(Character actor)
        {
            var first = actor.GetComponentInChildren<CharacterHurtboxComponent>(true);
            GameObject node = Child(first.transform.parent, "Second Hurtbox");
            node.layer = first.gameObject.layer;
            node.transform.localPosition = first.transform.localPosition + new Vector3(0.28f, 0.90f, 0f);
            var part = Component<CharacterHurtboxComponent>(node);
            using var fields = new SerializedObject(part);
            fields.FindProperty("_partId").intValue = 1;
            fields.FindProperty("_radius").floatValue = 0.26f;
            fields.FindProperty("_height").floatValue = 0.80f;
            fields.ApplyModifiedPropertiesWithoutUndo();
            var collider = node.GetComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(0.52f, 0.80f, 0.52f);
            collider.center = Vector3.up * 0.40f;
        }

        private static void ConfigureRangeBody(Character actor)
        {
            var body = actor.GetComponentInChildren<CharacterHurtboxComponent>(true);
            using var fields = new SerializedObject(body);
            fields.FindProperty("_radius").floatValue = 0.18f;
            fields.ApplyModifiedPropertiesWithoutUndo();
            BoxCollider collider = body.GetComponent<BoxCollider>();
            collider.size = new Vector3(0.36f, collider.size.y, 0.36f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        }

        private static Stage4World MakeWorld(Transform root, params Character[] characters)
        {
            GameObject sceneDriver = Child(root, "Simulation");
            var manager = Component<CharacterSimulationManager>(sceneDriver);
            SetReference(manager, "_config", characters[0].GetComponent<CharacterCombatComponent>().Config);
            using (var fields = new SerializedObject(manager))
            {
                SerializedProperty initial = fields.FindProperty("_initialCharacters");
                initial.arraySize = characters.Length;
                for (int i = 0; i < characters.Length; i++)
                {
                    initial.GetArrayElementAtIndex(i).objectReferenceValue = characters[i];
                }

                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            var world = Component<Stage4World>(sceneDriver);
            SetReference(world, "_simulation", manager);
            return world;
        }

        private static Character Actor(Transform root, string path, string name, Vector3 position, float yaw, int stableId)
        {
            GameObject node = PrefabChild(root, path, name);
            node.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(node.transform);
            Character character = node.GetComponent<Character>();
            SetStableId(character, stableId);
            return character;
        }

        private static Transform MakeWhisper(Transform root, Stage4World world, string name, Vector3 position, int stableId)
        {
            GameObject node = Child(root, name);
            node.transform.localPosition = position + Vector3.up * 0.02f;
            node.layer = LayerMask.NameToLayer("Stage4Interactable");
            var whisper = Component<InteractableComponent>(node);
            SphereCollider sphere = node.GetComponent<SphereCollider>();
            sphere.radius = InteractableComponent.WhisperRadius;
            sphere.isTrigger = true;
            Transform spawn = Child(node.transform, "Safe Spawn").transform;
            spawn.localPosition = new Vector3(0f, 0f, 0.9f);
            PrefabChild(node.transform, Stage4StaticAssetImporter.ViewPath("cerimWhisper"), "Whisper View");
            SetReference(whisper, "_world", world);
            SetReference(whisper, "_spawn", spawn);
            SetInteractable(whisper, InteractionKind.Whisper, FarmToolType.NoTool);
            SetStableId(whisper, stableId);
            return node.transform;
        }

        private static Transform MakeFoodStation(Transform root, Stage4World world)
        {
            Transform station = Child(root, "Food and Chest").transform;
            station.localPosition = new Vector3(-8f, 0f, 12f);
            MakeInteractable(station, world, "SmallChest", "smallChest", new Vector3(0f, 0.02f, 0.85f),
                3, InteractionKind.Chest, FarmToolType.NoTool);
            MakeInteractable(station, world, "Equal Priority Sphere", "digSpot", new Vector3(1.60f, 0.02f, 0.95f),
                7, InteractionKind.ResourceNode, FarmToolType.Shovel);
            Marker(station, "Food station marker", new Vector3(-1.2f, 0.01f, 0f), new Vector3(0.22f, 0.02f, 2.8f));
            return FixtureSpawn(station, new Vector3(0f, 0.02f, -0.55f));
        }

        private static Transform MakeToolsStation(Transform root, Stage4World world)
        {
            Transform station = Child(root, "Tools and Resources").transform;
            station.localPosition = new Vector3(-8f, 0f, 24f);
            MakeInteractable(station, world, "CuttableTree", "cuttableTree", new Vector3(-2.4f, 0.02f, 0.8f),
                4, InteractionKind.ResourceNode, FarmToolType.Axe);
            MakeInteractable(station, world, "CopperOre", "copperOre", new Vector3(0f, 0.02f, 0.8f),
                5, InteractionKind.ResourceNode, FarmToolType.Pickaxe);
            MakeInteractable(station, world, "DigSpot", "digSpot", new Vector3(2.4f, 0.02f, 0.8f),
                6, InteractionKind.ResourceNode, FarmToolType.Shovel);
            return FixtureSpawn(station, new Vector3(0f, 0.02f, -0.65f));
        }

        private static Transform MakeBombRange(Transform root)
        {
            Transform station = Child(root, "Bow and Bombs").transform;
            station.localPosition = new Vector3(8f, 0f, 16f);
            Transform oldRange = station.Find("30 m range marker");
            if (oldRange != null)
            {
                UnityEngine.Object.DestroyImmediate(oldRange.gameObject);
            }

            AddDistanceScale(station, 30, new Vector3(0f, 0f, -1.50f));
            Block(station, "Static sight wall", new Vector3(6.2f, 1f, 1.15f), new Vector3(0.18f, 2f, 1.4f));
            Marker(station, "Inside 2 m", new Vector3(5f, 0.025f, 1.75f), new Vector3(0.12f, 0.05f, 0.16f));
            Marker(station, "2 m boundary", new Vector3(5f, 0.025f, 2f), new Vector3(0.12f, 0.05f, 0.16f));
            Marker(station, "Outside 2 m", new Vector3(5f, 0.025f, 2.30f), new Vector3(0.12f, 0.05f, 0.16f));
            return FixtureSpawn(station, new Vector3(-0.65f, 0.02f, 0f), 90f);
        }

        private static void AddDistanceScale(Transform station, int length, Vector3 origin)
        {
            Marker(station, length + " m lane", origin + new Vector3(length * 0.50f, 0.01f, 0f), new Vector3(length, 0.02f, 0.10f));
            for (int distance = 0; distance <= length; distance++)
            {
                float width = distance % 5 == 0 ? 0.64f : 0.34f;
                Marker(station, distance + " m", origin + new Vector3(distance, 0.01f, -width * 0.50f), new Vector3(0.10f, 0.02f, width));
            }
        }

        private static void Marker(Transform parent, string name, Vector3 position, Vector3 size)
        {
            GameObject marker = Block(parent, name, position, size);
            RemoveCollider(marker);
        }

        private static Transform FixtureSpawn(Transform station, Vector3 position, float yaw = 0f)
        {
            Transform spawn = Child(station, "Safe Spawn").transform;
            spawn.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return spawn;
        }

        private static Transform MakeClimbStation(Transform root, Stage4World world, float skin, out Transform ladderTop)
        {
            Transform station = Child(root, "Edges and Ladders").transform;
            station.localPosition = new Vector3(8f, 0f, 30f);
            float[] heights = { 0.30f, 0.50f, 0.81f, 1f, 1.50f, 2f, 2.50f };
            for (int i = 0; i < heights.Length; i++)
            {
                float height = heights[i];
                string label = height.ToString("0.00", CultureInfo.InvariantCulture);
                // 白模以实支撑后的胶囊脚点为台阶测高原点。
                float level = height + skin;
                Block(station, "Edge " + label + " m", new Vector3(-4.5f + 1.5f * i, level * 0.5f, 1f),
                    new Vector3(1.27f, level, 1.9f));
            }

            Block(station, "Low Clearance Edge", new Vector3(6.4f, 0.5f, 1f), new Vector3(1.6f, 1f, 1.9f));
            Block(station, "Low Clearance Ceiling", new Vector3(6.4f, 2f, 1f), new Vector3(1.6f, 0.25f, 1.9f));
            Block(station, "Edge Without Wall Contact", new Vector3(-4.5f, 0.5f, -2.2f), new Vector3(1.4f, 1f, 1.65f));
            MakeLadder(station, world, "Standard Ladder", new Vector3(-2f, 0f, 5.8f), 1, false, skin);
            Transform shortcut = MakeLadder(station, world, "Shortcut Ladder", new Vector3(2f, 0f, 5.8f), 2, true, skin);
            ladderTop = FixtureSpawn(shortcut, new Vector3(0.53f, 7f + skin, 0.40f));
            return FixtureSpawn(station, new Vector3(0f, 0.02f, -0.90f));
        }

        private static Transform MakeLadder(Transform station, Stage4World world, string name, Vector3 origin, int id, bool kick, float skin)
        {
            GameObject node = Child(station, name);
            node.transform.SetLocalPositionAndRotation(origin, Quaternion.Euler(0f, 180f, 0f));
            LadderComponent ladder = Component<LadderComponent>(node);
            GameObject body = Child(node.transform, "Ladder Body");
            var collider = Component<BoxCollider>(body);
            collider.size = new Vector3(0.80f, 7f, 0.18f);
            collider.center = Vector3.up * 3.5f;
            body.layer = LayerMask.NameToLayer("Stage4Platform");
            GameObject view = PrefabChild(body.transform, Stage4StaticAssetImporter.ViewPath("ladder"), "Ladder View");
            Bounds bounds = view.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 scale = new Vector3(collider.size.x / bounds.size.x, collider.size.y / bounds.size.y, collider.size.z / bounds.size.z);
            view.transform.localScale = scale;
            view.transform.localPosition = collider.center - Vector3.Scale(bounds.center, scale);
            PrefabUtility.RecordPrefabInstancePropertyModifications(view.transform);

            Block(node.transform, "Top Deck Left", new Vector3(-1.28f, 3.5f, 0.5f), new Vector3(1.60f, 7f, 1.7f));
            Block(node.transform, "Top Deck Right", new Vector3(1.28f, 3.5f, 0.5f), new Vector3(1.60f, 7f, 1.7f));
            using var data = new SerializedObject(ladder);
            data.FindProperty("_world").objectReferenceValue = world;
            data.FindProperty("_stableId").intValue = id;
            data.FindProperty("_canKickDown").boolValue = kick;
            data.FindProperty("_deployment").objectReferenceValue = kick ? body : null;
            data.FindProperty("_bottom").vector3Value = Vector3.up * skin;
            data.FindProperty("_top").vector3Value = Vector3.up * (7f + skin);
            data.FindProperty("_exitBottom").vector3Value = new Vector3(0f, skin, 1f);
            data.FindProperty("_exitTop").vector3Value = new Vector3(1f, 7f + skin, 0.45f);
            data.ApplyModifiedPropertiesWithoutUndo();
            body.SetActive(!kick);
            return node.transform;
        }

        private static Transform MakePlatformStation(Transform root, Stage4World world)
        {
            Transform station = Child(root, "Moving Platforms").transform;
            station.localPosition = new Vector3(22f, 0f, 30f);
            Platform(station, world, "Four Metre Ping Pong", new Vector3(-1f, 0.10f, -3f), new Vector3(2.4f, 0.20f, 2.4f),
                1, MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, Vector3.right * 4f });
            Platform(station, world, "Four by Three Loop", new Vector3(-4f, 0.12f, 0f), new Vector3(2f, 0.24f, 2f),
                2, MovingPlatformComponent.TrackMode.AutomaticLooping,
                new[] { Vector3.zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f), new Vector3(0f, 0f, 3f), Vector3.zero });
            Platform(station, world, "Rotation", new Vector3(3.6f, 0.16f, 2.2f), new Vector3(2.6f, 0.32f, 2.6f),
                3, MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            MovingPlatformComponent parent = Platform(station, world, "Rotation Parent", new Vector3(5f, 0.14f, 7f),
                new Vector3(3.4f, 0.28f, 3.4f), 4, MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            Platform(parent.transform, world, "Translation Child", new Vector3(-1.4f, 0.22f, 0f), new Vector3(1.65f, 0.24f, 1.65f),
                5, MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, Vector3.right * 2.8f }, parent);

            Block(station, "Exit Landing", new Vector3(4.1f, 0.06f, -4.6f), new Vector3(2.6f, 0.12f, 1.2f));
            Block(station, "Low Platform Ceiling", new Vector3(3.2f, 1.94f, -3f), new Vector3(1.10f, 0.20f, 2.3f));
            Block(station, "Platform Side Wall", new Vector3(4.7f, 1.20f, -3f), new Vector3(0.20f, 2.40f, 2.4f));
            return FixtureSpawn(station, new Vector3(-1f, 0.02f, -5f));
        }

        private static MovingPlatformComponent Platform(Transform parent, Stage4World world, string name, Vector3 position,
            Vector3 size, int id, MovingPlatformComponent.TrackMode mode, Vector3[] points, MovingPlatformComponent driver = null)
        {
            GameObject node = Child(parent, name);
            node.transform.localPosition = position;
            node.layer = LayerMask.NameToLayer("Stage4Platform");
            Component<BoxCollider>(node).size = size;
            GameObject view = Block(node.transform, "Surface", Vector3.zero, size);
            if (view.TryGetComponent(out Collider visualCollider))
            {
                UnityEngine.Object.DestroyImmediate(visualCollider);
            }

            view.layer = node.layer;
            MovingPlatformComponent platform = Component<MovingPlatformComponent>(node);
            using var data = new SerializedObject(platform);
            data.FindProperty("_world").objectReferenceValue = world;
            data.FindProperty("_parent").objectReferenceValue = driver;
            data.FindProperty("_stableId").intValue = id;
            data.FindProperty("_mode").intValue = (int)mode;
            SerializedProperty track = data.FindProperty("_points");
            track.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                track.GetArrayElementAtIndex(i).vector3Value = points[i];
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            platform.ValidateTrack();
            return platform;
        }

        private static void MakeInteractable(Transform station, Stage4World world, string name, string key, Vector3 position,
            int stableId, InteractionKind kind, FarmToolType tool)
        {
            GameObject node = Child(station, name);
            node.transform.localPosition = position;
            node.layer = LayerMask.NameToLayer("Stage4Interactable");
            var interaction = Component<InteractableComponent>(node);
            SphereCollider sphere = node.GetComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.center = Vector3.up * 0.48f;
            sphere.radius = 0.55f;
            SetReference(interaction, "_view", PrefabChild(node.transform, Stage4StaticAssetImporter.ViewPath(key), "View"));
            SetReference(interaction, "_world", world);
            SetStableId(interaction, stableId);
            SetInteractable(interaction, kind, tool);
        }

        private static void MakePickupPool(Transform root, Stage4World world)
        {
            Transform pool = Child(root, "Resource Pickup Pool").transform;
            int layer = LayerMask.NameToLayer("Stage4Interactable");
            using var data = new SerializedObject(world);
            SerializedProperty slots = data.FindProperty("_pickups");
            slots.arraySize = Stage4World.PickupCapacity;
            for (int i = 0; i < slots.arraySize; i++)
            {
                GameObject node = Child(pool, "Pickup " + (i + 1));
                node.layer = layer;
                var pickup = Component<InteractableComponent>(node);
                SphereCollider sphere = node.GetComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.center = Vector3.up * 0.14f;
                sphere.radius = 0.20f;
                sphere.enabled = false;
                GameObject view = Block(node.transform, "Material", Vector3.up * 0.13f, new Vector3(0.24f, 0.22f, 0.24f));
                RemoveCollider(view);
                view.SetActive(false);
                SetReference(pickup, "_world", world);
                SetReference(pickup, "_view", view);
                SetStableId(pickup, 100 + i);
                SetInteractable(pickup, InteractionKind.Pickup, FarmToolType.NoTool);
                slots.GetArrayElementAtIndex(i).objectReferenceValue = pickup;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInteractable(InteractableComponent target, InteractionKind kind, FarmToolType tool)
        {
            using var fields = new SerializedObject(target);
            fields.FindProperty("_kind").intValue = (int)kind;
            fields.FindProperty("_resourceTool").intValue = (int)tool;
            fields.FindProperty("_requiresLineOfSight").boolValue = true;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MakeCamera(Transform root, Character hero)
        {
            var camera = Component<Camera>(Child(root, "Main Camera"));
            camera.tag = "MainCamera";
            camera.fieldOfView = 42f;
            Transform follow = hero.transform.Find("Points/CameraFollowPoint");
            camera.transform.SetPositionAndRotation(follow.position + new Vector3(0f, 8f, -8f), Quaternion.Euler(45f, 0f, 0f));
            var rig = Component<CameraController>(camera.gameObject);
            SetReference(rig, "_target", follow);
            SetReference(hero.GetComponent<PlayerController>(), "_camera", rig);
            SetReference(hero.GetComponent<CharacterTargetingComponent>(), "_camera", camera);
            Component<AudioListener>(camera.gameObject);
        }

        private static void ConfigureStation(Stage4WhiteboxStation station, Stage4World world, Character hero, GameObject blocker,
            (string Field, Transform Spawn)[] spawns)
        {
            station.transform.localPosition = new Vector3(1.8f, 0f, 0f);
            Block(station.transform, "Station marker", new Vector3(0f, 0.18f, 0f), new Vector3(0.36f, 0.36f, 0.36f));
            SetReference(station, "_hero", hero);
            foreach ((string field, Transform spawn) in spawns)
            {
                SetReference(station, field, spawn);
            }

            SetReference(station, "_returnBlocker", blocker);
            SetReference(world, "_focusStation", station);
        }

        private static void ConfigureTargetResets(Stage4WhiteboxStation station, Character[] actors, Transform[] spawns)
        {
            using var fields = new SerializedObject(station);
            SerializedProperty targets = fields.FindProperty("_trainingTargets");
            SerializedProperty locations = fields.FindProperty("_trainingSpawns");
            targets.arraySize = locations.arraySize = spawns.Length;
            for (int i = 0; i < spawns.Length; i++)
            {
                targets.GetArrayElementAtIndex(i).objectReferenceValue = actors[i + 1];
                locations.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
            }

            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MakeStationUi(Transform root, Stage4WhiteboxStation station, Character hero, Stage4World world)
        {
            Canvas canvas = Component<Canvas>(Child(root, "Canvas"));
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Component<GraphicRaycaster>(canvas.gameObject);
            PlayerHUDView hud = MakePlayerHUD(canvas.transform, hero, world);
            MakeInventoryPanel(canvas.transform, hud);
            AddButton(canvas.transform, "背包装备 (I)", new Vector2(104f, -74f), hud.ToggleInventory);
            AddButton(canvas.transform, "Respawn at Whisper", new Vector2(104f, -32f), station.RespawnAtWhisper);
            AddButton(canvas.transform, "Reset Training", new Vector2(286f, -32f), station.ResetTraining);
            AddButton(canvas.transform, "食药与宝箱", new Vector2(286f, -74f), station.VisitFood);
            AddButton(canvas.transform, "工具与资源", new Vector2(104f, -116f), station.VisitTools);
            AddButton(canvas.transform, "短弓与炸弹", new Vector2(286f, -116f), station.VisitBombs);
            AddButton(canvas.transform, "无限箭开关", new Vector2(104f, -158f), station.ToggleInfiniteArrows);
            AddButton(canvas.transform, "复位探索站", new Vector2(286f, -158f), station.ResetWorldFixture);
            AddButton(canvas.transform, "满包开关", new Vector2(104f, -200f), station.ToggleFullBag);
            AddButton(canvas.transform, "暂存或归还工具", new Vector2(286f, -200f), station.ToggleTools);
            AddButton(canvas.transform, "慢速开关", new Vector2(104f, -242f), station.ToggleSlow);
            AddButton(canvas.transform, "耗尽耐力", new Vector2(286f, -242f), station.DrainStamina);
            AddButton(canvas.transform, "爬边与梯子", new Vector2(104f, -284f), station.VisitClimb);
            AddButton(canvas.transform, "移动平台", new Vector2(286f, -284f), station.VisitPlatforms);
            AddButton(canvas.transform, "快捷梯顶", new Vector2(104f, -326f), station.VisitLadderTop);
            AddButton(canvas.transform, "暂停或恢复平台", new Vector2(286f, -326f), station.TogglePlatforms);
            AddStationControls(canvas.transform, station);
            GameObject events = Child(root, "EventSystem");
            Component<EventSystem>(events);
            Component<InputSystemUIInputModule>(events);
        }

        private static void MakeShowcase(Transform root, Stage4WhiteboxStation station, Stage4World world, Character[] actors, Transform[] entrances)
        {
            Transform fixtures = Child(root, "Showcase Fixtures").transform;
            Transform[] marks = MakeShowcaseMarks(root, fixtures);
            Transform canvas = root.Find("Canvas");
            RectTransform view = StretchChild(canvas, "Visual Showcase");
            view.offsetMin = new Vector2(377f, 0f);
            view.offsetMax = new Vector2(-286f, 0f);
            var showcase = Component<Stage4VisualShowcase>(view.gameObject);
            MakeShowcaseUi(view, showcase);
            BindShowcaseFixtures(showcase, station, world, actors, entrances, marks);
            BindProjectileViews(showcase, fixtures);
            SetReference(world, "_showcase", showcase);
        }

        private static Transform[] MakeShowcaseMarks(Transform root, Transform fixtures)
        {
            Transform ledges = root.Find("Edges and Ladders");
            Transform platforms = root.Find("Moving Platforms");
            Transform range = root.Find("Bow and Bombs");
            var marks = new Transform[(int)ShowcaseMark.NestedRider + 1];
            marks[(int)ShowcaseMark.WeightLane] = ShowcasePose(fixtures, "Weight runway", new Vector3(-8f, 0.02f, -0.55f), 180f);
            marks[(int)ShowcaseMark.TorchDuel] = ShowcasePose(fixtures, "Torch and rally", new Vector3(7.55f, 0.02f, 1.08f));
            marks[(int)ShowcaseMark.GreatswordClose] = ShowcasePose(fixtures, "Greatsword hit tracks", new Vector3(12f, 0.02f, -2.4f));
            marks[(int)ShowcaseMark.GreatswordRun] = ShowcasePose(fixtures, "Greatsword running approach", new Vector3(12f, 0.02f, -4.6f));
            marks[(int)ShowcaseMark.ComboTarget] = ShowcasePose(fixtures, "Greatsword combo target", new Vector3(12f, 0.02f, 0f), 180f);
            marks[(int)ShowcaseMark.ChargeTarget] = ShowcasePose(fixtures, "Greatsword charge target", new Vector3(12.08f, 0.02f, 3.70f), 180f);
            marks[(int)ShowcaseMark.RuneDuel] = ShowcasePose(fixtures, "Rune melee", new Vector3(7.55f, 0.02f, -0.30f));
            marks[(int)ShowcaseMark.RuneDash] = ShowcasePose(fixtures, "Rune dash", new Vector3(7.55f, 0.02f, -3.60f));
            marks[(int)ShowcaseMark.RangeLob] = ShowcasePose(range, "Showcase lob", new Vector3(-6.2f, 0.02f, 0f), 90f);
            marks[(int)ShowcaseMark.RangeMuzzle] = ShowcasePose(range, "Showcase muzzle obstruction", new Vector3(6.74f, 0.02f, 0.64f), 270f);
            marks[(int)ShowcaseMark.ReturnVisitor] = root.Find("Whisper — Return/Visitor Spawn");
            marks[(int)ShowcaseMark.AutoEdge] = ShowcasePose(ledges, "Showcase automatic edge", new Vector3(-1.5f, 0.02f, -0.66f));
            marks[(int)ShowcaseMark.ManualEdge] = ShowcasePose(ledges, "Showcase manual edge", new Vector3(0f, 0.02f, -0.64f));
            marks[(int)ShowcaseMark.LowEdge] = ShowcasePose(ledges, "Showcase low edge", new Vector3(6.4f, 0.02f, -0.64f));
            marks[(int)ShowcaseMark.LadderBottom] = ShowcasePose(ledges.Find("Standard Ladder"), "Showcase ladder entry", new Vector3(0f, 0.02f, 0.64f), 180f);
            marks[(int)ShowcaseMark.LadderTop] = ledges.Find("Shortcut Ladder/Safe Spawn");
            marks[(int)ShowcaseMark.PingPongRider] = ShowcasePose(platforms.Find("Four Metre Ping Pong"), "Showcase rider", new Vector3(-0.25f, 0.12f, -0.15f));
            marks[(int)ShowcaseMark.NestedRider] = ShowcasePose(platforms.Find("Rotation Parent/Translation Child"), "Showcase rider", new Vector3(0.12f, 0.14f, -0.27f));
            return marks;
        }

        private static Transform ShowcasePose(Transform parent, string name, Vector3 position, float yaw = 0f)
        {
            Transform mark = Child(parent, name).transform;
            mark.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            return mark;
        }

        private static void BindShowcaseFixtures(Stage4VisualShowcase showcase, Stage4WhiteboxStation station, Stage4World world,
            Character[] actors, Transform[] entrances, Transform[] marks)
        {
            Transform root = station.transform.parent;
            Character hero = actors[0];
            Transform camera = root.Find("Main Camera");
            var bindings = new (string Field, UnityEngine.Object Reference)[]
            {
                ("_world", world), ("_station", station), ("_hero", hero),
                ("_input", hero.GetComponent<PlayerInputComponent>()),
                ("_model", hero.GetComponentInChildren<CharacterModelComponent>(true)),
                ("_camera", camera.GetComponent<CameraController>()), ("_shotCamera", camera.GetComponent<Camera>()),
                ("_runeTarget", actors[1]), ("_flammableTarget", actors[2]), ("_doubleTarget", actors[3]),
                ("_rangeTarget", actors[7]),
                ("_returnWhisper", root.Find("Whisper — Return").GetComponent<InteractableComponent>()),
                ("_returnBlocker", root.Find("Whisper — Return/Return Landing Blocker").gameObject),
                ("_chest", entrances[3].parent.Find("SmallChest").GetComponent<InteractableComponent>()),
                ("_shortcutLadder", entrances[5].parent.Find("Shortcut Ladder").GetComponent<LadderComponent>())
            };
            foreach ((string field, UnityEngine.Object reference) in bindings)
            {
                SetReference(showcase, field, reference);
            }

            Transform[] starts =
            {
                entrances[0], marks[(int)ShowcaseMark.TorchDuel], marks[(int)ShowcaseMark.GreatswordClose],
                entrances[2], entrances[1], marks[(int)ShowcaseMark.TorchDuel],
                entrances[3], entrances[4], entrances[5], entrances[6]
            };
            Transform tools = entrances[4].parent;
            InteractableComponent[] resources =
            {
                tools.Find("CuttableTree").GetComponent<InteractableComponent>(),
                tools.Find("CopperOre").GetComponent<InteractableComponent>(),
                tools.Find("DigSpot").GetComponent<InteractableComponent>()
            };
            using var fields = new SerializedObject(showcase);
            SetShowcaseArray(fields.FindProperty("_entrances"), starts);
            SetShowcaseArray(fields.FindProperty("_marks"), marks);
            SetShowcaseArray(fields.FindProperty("_resources"), resources);
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetShowcaseArray(SerializedProperty target, UnityEngine.Object[] references)
        {
            target.arraySize = references.Length;
            for (int i = 0; i < references.Length; i++)
            {
                target.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
            }
        }

        private static void MakeShowcaseUi(RectTransform view, Stage4VisualShowcase showcase)
        {
            RectTransform header = ShowcaseRect(view, "Controls", 1f, -51f, -12f);
            RectTransform toggle = ShowcaseRect(header, "可视化演示面板", 0f, 0f, 39f, 0.26f, 0.74f);
            CreateShowcaseButton(toggle, "可视化演示面板", showcase.TogglePanel);
            RectTransform stop = ShowcaseRect(header, "停止演示", 0f, 0f, 39f, 0.75f);
            CreateShowcaseButton(stop, "停止演示", showcase.StopShowcase);
            stop.gameObject.SetActive(false);

            RectTransform captions = ShowcaseRect(view, "Subtitles", 1f, -233f, -58f);
            ShowcaseBacking(captions, 0.94f);
            Text title = ShowcaseText(ShowcaseRect(captions, "Title", 1f, -33f, -6f), string.Empty, 18, new Color(1f, 0.82f, 0.46f));
            Text description = ShowcaseText(ShowcaseRect(captions, "Description", 1f, -79f, -37f), string.Empty, 15, Color.white);
            Text status = ShowcaseText(ShowcaseRect(captions, "Status", 1f, -168f, -80f), string.Empty, 13, new Color(0.73f, 0.88f, 0.96f));
            captions.gameObject.SetActive(false);

            RectTransform panel = ShowcaseRect(view, "Demo Buttons", 0f, 14f, 291f);
            MakeShowcaseButtons(panel, showcase);
            Text result = ShowcaseText(ShowcaseRect(panel, "Result", 0f, 5f, 35f), string.Empty, 14, new Color(0.73f, 0.88f, 0.96f));
            panel.gameObject.SetActive(false);

            SetReference(showcase, "_panel", panel.gameObject);
            SetReference(showcase, "_stopButton", stop.gameObject);
            SetReference(showcase, "_captions", captions.gameObject);
            SetReference(showcase, "_title", title);
            SetReference(showcase, "_description", description);
            SetReference(showcase, "_status", status);
            SetReference(showcase, "_panelResult", result);
        }

        private static void MakeShowcaseButtons(RectTransform panel, Stage4VisualShowcase showcase)
        {
            ShowcaseBacking(panel, 0.88f);
            for (int index = 0; index < Stage4VisualShowcase.DemoCount; index++)
            {
                string label = $"演示 {index + 1}：{Stage4VisualShowcase.GetTitle(index)}";
                float top = -8f - index / 2 * 39f;
                float left = index % 2 == 0 ? 0f : 0.5f;
                RectTransform row = ShowcaseRect(panel, label, 1f, top - 35f, top, left, left + 0.5f);
                BindInt(CreateShowcaseButton(row, label, null), showcase.StartDemo, index);
            }

            RectTransform sequence = ShowcaseRect(panel, "顺序全演示", 0f, 38f, 75f);
            CreateShowcaseButton(sequence, "顺序全演示", showcase.StartSequence);
        }

        private static RectTransform ShowcaseRect(Transform parent, string name, float anchorY, float bottom, float top,
            float left = 0f, float right = 1f)
        {
            RectTransform rect = RectChild(parent, name);
            rect.anchorMin = new Vector2(left, anchorY);
            rect.anchorMax = new Vector2(right, anchorY);
            rect.offsetMin = new Vector2(4f, bottom);
            rect.offsetMax = new Vector2(-4f, top);
            return rect;
        }

        private static Button CreateShowcaseButton(RectTransform rect, string label, UnityAction action)
        {
            Button button = AddButtonGraphics(rect);
            if (action != null && button.onClick.GetPersistentEventCount() == 0)
            {
                UnityEventTools.AddPersistentListener(button.onClick, action);
            }

            ShowcaseText(StretchChild(rect, "Label"), label, 15, Color.white);
            return button;
        }

        private static Text ShowcaseText(RectTransform rect, string value, int size, Color color)
        {
            Text text = Component<Text>(rect.gameObject);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = size;
            text.text = value;
            return text;
        }

        private static void ShowcaseBacking(RectTransform rect, float opacity)
        {
            Image backing = Component<Image>(rect.gameObject);
            backing.color = new Color(0.06f, 0.10f, 0.15f, opacity);
            backing.raycastTarget = false;
        }

        private static void BindProjectileViews(Stage4VisualShowcase showcase, Transform fixtures)
        {
            GameObject arrow = Block(fixtures, "Showcase Arrow", Vector3.zero, new Vector3(0.08f, 0.08f, 0.95f));
            GameObject bomb = Child(fixtures, "Showcase Bomb", PrimitiveType.Sphere);
            bomb.transform.localScale = Vector3.one * 0.30f;
            RemoveCollider(arrow);
            RemoveCollider(bomb);
            var blast = Component<LineRenderer>(Child(fixtures, "Showcase Blast Radius"));
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4StaticAssetImporter.ViewPath("smallChest"));
            Material material = view.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            arrow.GetComponent<MeshRenderer>().sharedMaterial = material;
            bomb.GetComponent<MeshRenderer>().sharedMaterial = material;
            blast.sharedMaterial = material;
            blast.useWorldSpace = false;
            blast.loop = true;
            blast.widthMultiplier = 0.08f;
            blast.positionCount = 48;
            for (int i = 0; i < blast.positionCount; i++)
            {
                float angle = i * (2f * Mathf.PI / blast.positionCount);
                blast.SetPosition(i, 2f * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
            }

            arrow.SetActive(false);
            bomb.SetActive(false);
            blast.gameObject.SetActive(false);
            SetReference(showcase, "_arrowView", arrow.transform);
            SetReference(showcase, "_bombView", bomb.transform);
            SetReference(showcase, "_blastView", blast.transform);
        }

        private static void AddStationControls(Transform canvas, Stage4WhiteboxStation station)
        {
            AddButton(canvas, "装备台", new Vector2(104f, -368f), station.VisitEquipment);
            AddButton(canvas, "近战与符文", new Vector2(286f, -368f), station.VisitMelee);
            AddButton(canvas, "出生与低语", new Vector2(104f, -410f), station.VisitArrival);
            AddButton(canvas, "第二低语", new Vector2(286f, -410f), station.VisitReturnWhisper);
            AddButton(canvas, "复位当前站", new Vector2(104f, -452f), station.ResetHere);
            AddButton(canvas, "切换回返障碍", new Vector2(286f, -452f), station.ToggleReturnBlocker);
            AddButton(canvas, "训练靶出招", new Vector2(104f, -494f), station.IssueTrainingAttack);
            AddButton(canvas, "互换双靶编号", new Vector2(286f, -494f), station.SwapRuneTargetIds);
            AddButton(canvas, "轻盾与大盾举盾", new Vector2(104f, -536f), station.ToggleTrainingShields);
            RenameGeneratedChild(canvas, "ScarletRing H/F", "ScarletRing H-F");
            AddButton(canvas, "ScarletRing H-F", new Vector2(286f, -536f), station.ToggleScarletConversion);
            string[] labels = { "10 负重", "75 负重", "110 负重", "185 负重" };
            for (int i = 0; i < labels.Length; i++)
            {
                Button button = AddButton(canvas, labels[i], new Vector2(104f + 182f * (i % 2), -578f - 42f * (i / 2)), null);
                BindInt(button, station.SelectEquipmentKit, i);
            }
        }

        private static void RenameGeneratedChild(Transform parent, string previous, string name)
        {
            Transform existing = parent.Find(name);
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name != previous)
                {
                    continue;
                }

                if (existing == null)
                {
                    child.name = name;
                    existing = child;
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                }
            }
        }

        private static PlayerHUDView MakePlayerHUD(Transform canvas, Character hero, Stage4World world)
        {
            RectTransform panel = RectChild(canvas, "Player HUD");
            panel.anchorMin = panel.anchorMax = Vector2.one;
            panel.pivot = Vector2.one;
            panel.anchoredPosition = new Vector2(-18f, -18f);
            panel.sizeDelta = new Vector2(266f, 283f);
            Image backing = Component<Image>(panel.gameObject);
            backing.color = new Color(0.10f, 0.12f, 0.15f, 0.92f);
            backing.raycastTarget = false;

            var hud = Component<PlayerHUDView>(panel.gameObject);
            SetReference(hud, "_initialCharacter", hero);
            SetReference(hud, "_whiteboxWorld", world);
            Image health = AddHudBar(panel, "生命", 24f, new Color(0.75f, 0.18f, 0.22f));
            SetReference(hud, "_health", health);
            RectTransform rally = StretchChild(health.transform.parent, "Rally");
            Component<Image>(rally.gameObject).color = new Color(1f, 0.68f, 0.28f);
            Component<Image>(rally.gameObject).raycastTarget = false;
            rally.anchorMax = Vector2.up;
            SetReference(hud, "_rally", rally);
            SetReference(hud, "_stamina", AddHudBar(panel, "耐力", 42f, new Color(0.36f, 0.63f, 0.34f)));
            SetReference(hud, "_focus", AddHudBar(panel, "专注", 60f, new Color(0.33f, 0.58f, 0.85f)));
            SetReference(hud, "_foodCooldown", AddHudBar(panel, "食物冷却", 150f, new Color(0.82f, 0.58f, 0.24f)));
            SetReference(hud, "_weaponLabel", AddHudLabel(panel, "Main hand", 12f, 128f, 88f, string.Empty));
            SetReference(hud, "_shieldLabel", AddHudLabel(panel, "Off hand", 106f, 128f, 65f, string.Empty));
            Text hidden = AddHudLabel(panel, "Hidden off hand", 177f, 128f, 77f, "副手已隐藏");
            SetReference(hud, "_leftHidden", hidden.gameObject);
            SetReference(hud, "_feedbackLabel", AddHudLabel(panel, "Feedback", 12f, 194f, 242f, string.Empty));
            BindHudSlots(panel, hud);
            BindShortcuts(panel, hud);
            AddHudLabel(panel, "Arrow Pool", 12f, 268f, 42f, "飞箭");
            SetReference(hud, "_arrowCount", AddHudLabel(panel, "Arrows", 57f, 268f, 28f, "0"));
            AddHudLabel(panel, "Bomb Pool", 96f, 268f, 42f, "飞弹");
            SetReference(hud, "_bombCount", AddHudLabel(panel, "Bombs", 141f, 268f, 27f, "0"));
            SetReference(hud, "_infiniteArrows", AddHudLabel(panel, "Infinite", 170f, 268f, 80f, "无限箭").gameObject);
            return hud;
        }

        private static void BindShortcuts(Transform panel, PlayerHUDView hud)
        {
            using var data = new SerializedObject(hud);
            SerializedProperty icons = data.FindProperty("_shortcutIcons");
            SerializedProperty counts = data.FindProperty("_shortcutCounts");
            SerializedProperty highlights = data.FindProperty("_shortcutHighlights");
            icons.arraySize = counts.arraySize = 4;
            highlights.arraySize = 3;
            for (int i = 0; i < icons.arraySize; i++)
            {
                string label = i == 0 ? "食 H" : i == 1 ? "道具 G" : (i - 1).ToString();
                RectTransform rect = HudRect(panel, "Shortcut " + i, 12f + i * 62f, 231f, 56f, 44f);
                Button button = SlotButton(rect, icons, counts, i, label);
                if (i > 0)
                {
                    BindInt(button, hud.SelectQuickSlot, i - 1);
                    highlights.GetArrayElementAtIndex(i - 1).objectReferenceValue = button.targetGraphic;
                }
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindHudSlots(Transform panel, PlayerHUDView hud)
        {
            using var data = new SerializedObject(hud);
            SerializedProperty status = data.FindProperty("_statusBars");
            status.arraySize = 4;
            status.GetArrayElementAtIndex(0).objectReferenceValue = AddHudBar(panel, "灼烧", 78f, new Color(0.96f, 0.37f, 0.20f));
            status.GetArrayElementAtIndex(1).objectReferenceValue = AddHudBar(panel, "冻结", 90f, new Color(0.42f, 0.78f, 0.91f));
            status.GetArrayElementAtIndex(2).objectReferenceValue = AddHudBar(panel, "感电", 102f, new Color(0.92f, 0.78f, 0.32f));
            status.GetArrayElementAtIndex(3).objectReferenceValue = AddHudBar(panel, "感染", 114f, new Color(0.68f, 0.45f, 0.81f));

            SerializedProperty armor = data.FindProperty("_armorIcons");
            SerializedProperty runes = data.FindProperty("_runeLabels");
            armor.arraySize = runes.arraySize = 4;
            for (int index = 0; index < 4; index++)
            {
                RectTransform icon = HudRect(panel, "Armor " + index, 12f + 23f * index, 169f, 19f, 19f);
                Image image = Component<Image>(icon.gameObject);
                image.raycastTarget = false;
                image.preserveAspect = true;
                armor.GetArrayElementAtIndex(index).objectReferenceValue = image;
                Text rune = AddHudLabel(panel, "Rune " + index, 106f + 38f * index, 170f, 38f, string.Empty);
                runes.GetArrayElementAtIndex(index).objectReferenceValue = rune;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MakeInventoryPanel(Transform canvas, PlayerHUDView hud)
        {
            RectTransform panel = RectChild(canvas, "Inventory");
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
            panel.anchoredPosition = new Vector2(-297f, -18f);
            panel.sizeDelta = new Vector2(350f, 419f);
            Image background = Component<Image>(panel.gameObject);
            background.color = new Color(0.10f, 0.12f, 0.15f, 0.97f);
            AddHudLabel(panel, "Inventory heading", 14f, 20f, 100f, "背包");
            using var data = new SerializedObject(hud);
            data.FindProperty("_inventoryPanel").objectReferenceValue = panel.gameObject;
            data.FindProperty("_inventorySelection").objectReferenceValue =
                AddHudLabel(panel, "Selection", 82f, 20f, 255f, "选择背包物品");
            BindBagGrid(panel, hud, data);
            MakeBagCommands(panel, hud);
            data.ApplyModifiedPropertiesWithoutUndo();
            panel.gameObject.SetActive(false);
        }

        private static void BindBagGrid(Transform panel, PlayerHUDView hud, SerializedObject data)
        {
            SerializedProperty icons = data.FindProperty("_inventoryIcons");
            SerializedProperty counts = data.FindProperty("_inventoryCounts");
            SerializedProperty highlights = data.FindProperty("_inventoryHighlights");
            icons.arraySize = counts.arraySize = highlights.arraySize = CharacterInventoryComponent.SlotCount;
            for (int i = 0; i < icons.arraySize; i++)
            {
                RectTransform rect = HudRect(panel, "Bag " + i, 14f + 55f * (i % 6), 53f + 48f * (i / 6), 50f, 42f);
                Button button = SlotButton(rect, icons, counts, i, string.Empty);
                highlights.GetArrayElementAtIndex(i).objectReferenceValue = button.targetGraphic;
                BindInt(button, hud.SelectInventorySlot, i);
            }
        }

        private static void MakeBagCommands(Transform panel, PlayerHUDView hud)
        {
            Button food = PanelButton(panel, "设食物", 14f, 245f, 77f);
            if (food.onClick.GetPersistentEventCount() == 0)
            {
                UnityEventTools.AddPersistentListener(food.onClick, hud.AssignFoodSlot);
            }

            for (int i = 0; i < CharacterInventoryComponent.QuickSlotCount; i++)
            {
                BindInt(PanelButton(panel, "快捷 " + (i + 1), 96f + i * 79f, 245f, 73f), hud.AssignQuickSlot, i);
            }

            AddHudLabel(panel, "Equip heading", 14f, 274f, 320f, "选中物品后装备，取消选择后卸下");
            var slots = new (EquipmentSlot Slot, string Label)[]
            {
                (EquipmentSlot.RightHand0, "主手 1"), (EquipmentSlot.RightHand1, "主手 2"),
                (EquipmentSlot.RightHand2, "主手 3"), (EquipmentSlot.LeftHand0, "副手 1"),
                (EquipmentSlot.LeftHand1, "副手 2"), (EquipmentSlot.LeftHand2, "副手 3"),
                (EquipmentSlot.ToolAxe, "斧"), (EquipmentSlot.ToolPickaxe, "镐"), (EquipmentSlot.ToolShovel, "铲"),
                (EquipmentSlot.Head, "头"), (EquipmentSlot.Chest, "胸"), (EquipmentSlot.Legs, "腿"),
                (EquipmentSlot.Hands, "手"), (EquipmentSlot.Ring0, "戒 1"), (EquipmentSlot.Ring1, "戒 2"), (EquipmentSlot.Ring2, "戒 3")
            };
            for (int i = 0; i < slots.Length; i++)
            {
                Button button = PanelButton(panel, slots[i].Label, 14f + (i % 4) * 82f, 297f + (i / 4) * 32f, 77f);
                BindInt(button, hud.UseEquipmentSlot, (int)slots[i].Slot);
            }
        }

        private static Button SlotButton(RectTransform rect, SerializedProperty icons, SerializedProperty counts, int index, string label)
        {
            Button button = AddButtonGraphics(rect);
            Image icon = Component<Image>(HudRect(rect, "Icon", 3f, 21f, 36f, 36f).gameObject);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Text count = AddHudLabel(rect, "Count", 26f, 32f, 22f, string.Empty);
            count.alignment = TextAnchor.MiddleRight;
            if (!string.IsNullOrEmpty(label))
            {
                AddHudLabel(rect, "Key", 3f, 8f, 41f, label);
            }

            icons.GetArrayElementAtIndex(index).objectReferenceValue = icon;
            counts.GetArrayElementAtIndex(index).objectReferenceValue = count;
            return button;
        }

        private static Button PanelButton(Transform panel, string label, float x, float y, float width)
        {
            RectTransform rect = HudRect(panel, label, x, y, width, 25f);
            Button button = AddButtonGraphics(rect);
            AddHudLabel(rect, "Label", 6f, 12f, width - 12f, label);
            return button;
        }

        private static Button AddButtonGraphics(RectTransform rect)
        {
            Image fill = Component<Image>(rect.gameObject);
            fill.color = new Color(0.13f, 0.17f, 0.20f, 0.94f);
            Button button = Component<Button>(rect.gameObject);
            button.targetGraphic = fill;
            return button;
        }

        private static void BindInt(Button button, UnityAction<int> callback, int value)
        {
            if (button.onClick.GetPersistentEventCount() == 0)
            {
                UnityEventTools.AddIntPersistentListener(button.onClick, callback, value);
            }
        }

        private static Image AddHudBar(Transform panel, string label, float y, Color color)
        {
            AddHudLabel(panel, label, 12f, y, 53f, label);
            RectTransform track = HudRect(panel, label + " Track", 69f, y, 185f, 8f);
            Image backing = Component<Image>(track.gameObject);
            backing.color = new Color(0.20f, 0.23f, 0.27f);
            backing.raycastTarget = false;
            Image fill = Component<Image>(StretchChild(track, "Fill").gameObject);
            fill.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.color = color;
            fill.raycastTarget = false;
            return fill;
        }

        private static Text AddHudLabel(Transform parent, string name, float x, float y, float width, string value)
        {
            Text text = Component<Text>(HudRect(parent, name, x, y, width, 15f).gameObject);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 12;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private static RectTransform HudRect(Transform parent, string name, float x, float y, float width, float height)
        {
            RectTransform rect = RectChild(parent, name);
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static RectTransform StretchChild(Transform parent, string name)
        {
            RectTransform rect = RectChild(parent, name);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Button AddButton(Transform canvas, string name, Vector2 position, UnityAction action)
        {
            RectTransform rect = RectChild(canvas, name);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(170f, 36f);
            Image background = Component<Image>(rect.gameObject);
            background.color = new Color(0.13f, 0.17f, 0.20f, 0.94f);
            Button button = Component<Button>(rect.gameObject);
            button.targetGraphic = background;
            if (action != null && button.onClick.GetPersistentEventCount() == 0)
            {
                UnityEventTools.AddPersistentListener(button.onClick, action);
            }

            RectTransform caption = RectChild(rect, "Label");
            caption.anchorMin = Vector2.zero;
            caption.anchorMax = Vector2.one;
            caption.offsetMin = caption.offsetMax = Vector2.zero;
            Text text = Component<Text>(caption.gameObject);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 15;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = name;
            return button;
        }

        private static RectTransform RectChild(Transform parent, string name)
        {
            if (parent.Find(name) is RectTransform existing)
            {
                return existing;
            }

            var node = new GameObject(name, typeof(RectTransform));
            node.transform.SetParent(parent, false);
            return (RectTransform)node.transform;
        }

        private static GameObject PrefabChild(Transform parent, string path, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                return existing.gameObject;
            }

            GameObject source = Stage1HeroSetupMenu.LoadRequired<GameObject>(path);
            var node = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            node.name = name;
            PrefabUtility.RecordPrefabInstancePropertyModifications(node);
            return node;
        }

        private static void SetStableId(UnityEngine.Object target, int stableId)
        {
            using var fields = new SerializedObject(target);
            fields.FindProperty("_stableId").intValue = stableId;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
