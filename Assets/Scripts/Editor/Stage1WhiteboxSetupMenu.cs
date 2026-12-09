using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    public static class Stage1WhiteboxSetupMenu
    {
        private const string ConfigPath = "Assets/GameData/Configs/MovementConfig.asset";

        internal const string ControllerPath = "Assets/GameData/Animations/HeroLocomotion.controller";

        internal const string HeroPath = "Assets/Prefabs/Characters/Hero.prefab";

        private const string ScenePath = "Assets/Scenes/Stage1_WhiteboxTest.unity";

        private const string ActionsPath = "Assets/InputSystem_Actions.inputactions";

        [MenuItem("Tools/3DARPG/Stage 1/Setup Whitebox Environment")]
        public static void Setup()
        {
            RegisterLayers();
            EnsureFolder("Assets/GameData/Configs");
            EnsureFolder("Assets/GameData/Animations");
            EnsureFolder("Assets/Prefabs/Characters");
            EnsureFolder("Assets/Scenes");
            MovementConfig config = BuildConfig();
            AnimatorController controller = BuildController();
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            if (actions == null)
            {
                throw new InvalidOperationException($"缺少输入资产 {ActionsPath}");
            }

            GameObject prefab = BuildHero(config, controller, actions);
            bool saved = BuildScene(prefab, config);
            AssetDatabase.SaveAssets();
            if (saved)
            {
                Debug.Log($"阶段 1 白模已保存至 {ScenePath}");
            }
        }

        internal static void ConfigureParameters(AnimatorController controller)
        {
            controller.parameters = new[]
            {
                Parameter("Speed", AnimatorControllerParameterType.Float),
                Parameter("Lean", AnimatorControllerParameterType.Float),
                Parameter("Direction", AnimatorControllerParameterType.Float),
                Parameter("Grounded", AnimatorControllerParameterType.Bool),
                Parameter("Stealth", AnimatorControllerParameterType.Bool)
            };
        }

        internal static AnimatorState State(AnimatorStateMachine machine, string name, Vector3 position)
        {
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state.name == name)
                {
                    return child.state;
                }
            }

            return machine.AddState(name, position);
        }

        private static void RegisterLayers()
        {
            Object manager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0];
            using (var settings = new SerializedObject(manager))
            {
                SerializedProperty layers = settings.FindProperty("layers");
                foreach (string name in new[] { "WorldStatic", "Terrain", "Character" })
                {
                    int free = -1;
                    bool found = false;
                    for (int index = 0; index < layers.arraySize; index++)
                    {
                        string value = layers.GetArrayElementAtIndex(index).stringValue;
                        if (value == name)
                        {
                            found = true;
                            break;
                        }

                        if (index >= 8 && free < 0 && string.IsNullOrEmpty(value))
                        {
                            free = index;
                        }
                    }

                    if (!found)
                    {
                        if (free < 0)
                        {
                            throw new InvalidOperationException($"没有空余的 User Layer 可注册 {name}");
                        }

                        layers.GetArrayElementAtIndex(free).stringValue = name;
                    }
                }

                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.SaveAssets();
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        private static MovementConfig BuildConfig()
        {
            MovementConfig config = AssetDatabase.LoadAssetAtPath<MovementConfig>(ConfigPath);
            MovementConfig defaults = ScriptableObject.CreateInstance<MovementConfig>();
            if (config == null)
            {
                config = defaults;
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            else
            {
                EditorUtility.CopySerialized(defaults, config);
                Object.DestroyImmediate(defaults);
            }

            config.name = "MovementConfig";
            using (var serialized = new SerializedObject(config))
            {
                int mask = LayerMask.GetMask("WorldStatic", "Terrain");
                serialized.FindProperty("_groundMask").intValue = mask;
                serialized.FindProperty("_solidMask").intValue = mask;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(config);
            return config;
        }

        private static AnimatorController BuildController()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null && controller.layers.Length > 0
                && controller.layers[0].stateMachine.defaultState?.motion is BlendTree)
            {
                return controller;
            }

            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            ConfigureParameters(controller);
            if (controller.layers.Length == 0)
            {
                controller.AddLayer("Base Layer");
            }

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState ground = State(machine, "Ground", new Vector3(220f, 40f));
            AnimatorState stealth = State(machine, "Stealth", new Vector3(500f, 40f));
            AnimatorState air = State(machine, "Airborne", new Vector3(350f, 180f));
            machine.defaultState = ground;
            Transition(ground, air, false, null);
            Transition(stealth, air, false, null);
            Transition(ground, stealth, true, true);
            Transition(stealth, ground, true, false);
            Transition(air, ground, true, false);
            Transition(air, stealth, true, true);
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorControllerParameter Parameter(string name, AnimatorControllerParameterType type)
        {
            return new AnimatorControllerParameter
            {
                name = name,
                type = type,
                defaultBool = name == "Grounded"
            };
        }

        private static void Transition(AnimatorState from, AnimatorState to, bool grounded, bool? stealth)
        {
            AnimatorStateTransition link = Array.Find(from.transitions, transition => transition.destinationState == to);
            if (link == null)
            {
                link = from.AddTransition(to);
            }

            link.hasExitTime = false;
            link.duration = 0f;
            link.conditions = Array.Empty<AnimatorCondition>();
            link.AddCondition(grounded ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Grounded");
            if (stealth.HasValue)
            {
                link.AddCondition(stealth.Value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Stealth");
            }

            EditorUtility.SetDirty(link);
        }

        private static GameObject BuildHero(MovementConfig config, AnimatorController controller, InputActionAsset actions)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);
            if (prefab != null && prefab.transform.Find("Presentation/Model/" + Stage1HeroSetupMenu.RootBonePath) != null)
            {
                return prefab;
            }

            bool existing = prefab != null;
            Scene preview = existing ? default : EditorSceneManager.NewPreviewScene();
            GameObject hero = existing ? PrefabUtility.LoadPrefabContents(HeroPath) : new GameObject("Hero");
            try
            {
                if (!existing)
                {
                    SceneManager.MoveGameObjectToScene(hero, preview);
                }

                hero.transform.localScale = Vector3.one;
                CharacterController capsule = Component<CharacterController>(hero);
                capsule.height = config.Height;
                capsule.radius = config.Radius;
                capsule.center = Vector3.up * (config.Height * 0.5f);
                capsule.skinWidth = config.SkinWidth;
                capsule.stepOffset = config.StepOffset;
                capsule.minMoveDistance = config.MinMoveDistance;
                capsule.slopeLimit = Mathf.Acos(config.MovementSlopeCos) * Mathf.Rad2Deg;
                Component<Character>(hero);
                SetReference(Component<PlayerInputComponent>(hero), "_actions", actions);
                Component<PlayerController>(hero);
                SetReference(Component<CharacterMovementComponent>(hero), "_config", config);
                Component<CharacterRotationComponent>(hero);
                Component<CharacterMotorComponent>(hero);
                BuildModel(hero.transform, config, controller);
                Transform points = Child(hero.transform, "Points").transform;
                Child(points, "CameraFollowPoint").transform.localPosition = Vector3.up;
                foreach (Transform part in hero.GetComponentsInChildren<Transform>(true))
                {
                    part.gameObject.layer = LayerMask.NameToLayer("Character");
                }

                return PrefabUtility.SaveAsPrefabAsset(hero, HeroPath);
            }
            finally
            {
                if (existing)
                {
                    PrefabUtility.UnloadPrefabContents(hero);
                }
                else
                {
                    EditorSceneManager.ClosePreviewScene(preview);
                }
            }
        }

        private static void BuildModel(Transform hero, MovementConfig config, AnimatorController controller)
        {
            Transform presentation = Child(hero, "Presentation").transform;
            GameObject model = Child(presentation, "Model", PrimitiveType.Capsule);
            RemoveCollider(model);
            model.transform.localPosition = Vector3.up * (config.Height * 0.5f);
            model.transform.localScale = new Vector3(2f * config.Radius, config.Height * 0.5f, 2f * config.Radius);
            GameObject facing = Child(model.transform, "Facing", PrimitiveType.Cube);
            facing.transform.localPosition = new Vector3(0f, 0.24f, 0.55f);
            facing.transform.localScale = new Vector3(0.36f, 0.20f, 0.45f);
            RemoveCollider(facing);
            Animator animator = Component<Animator>(model);
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = controller;
            Component<CharacterAnimationComponent>(model);
        }

        internal static T Component<T>(GameObject obj) where T : Component
        {
            return obj.TryGetComponent(out T value) ? value : obj.AddComponent<T>();
        }

        internal static void SetReference(Object owner, string field, Object value)
        {
            using (var serialized = new SerializedObject(owner))
            {
                serialized.FindProperty(field).objectReferenceValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        internal static GameObject Child(Transform parent, string name, PrimitiveType? primitive = null)
        {
            Transform found = parent.Find(name);
            if (found != null)
            {
                return found.gameObject;
            }

            GameObject child = primitive.HasValue ? GameObject.CreatePrimitive(primitive.Value) : new GameObject(name);
            child.name = name;
            if (child.scene != parent.gameObject.scene)
            {
                SceneManager.MoveGameObjectToScene(child, parent.gameObject.scene);
            }

            child.transform.SetParent(parent, false);
            return child;
        }

        internal static void RemoveCollider(GameObject obj)
        {
            if (obj.TryGetComponent(out Collider collider))
            {
                Object.DestroyImmediate(collider);
            }
        }

        private static bool BuildScene(GameObject prefab, MovementConfig config)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool alreadyOpen = scene.IsValid() && scene.isLoaded;
            if (!alreadyOpen)
            {
                bool batchStartup = Application.isBatchMode && SceneManager.sceneCount == 1 && string.IsNullOrEmpty(previous.path);
                if (!batchStartup && !EditorSceneManager.EnsureUntitledSceneHasBeenSaved("请先保存未命名场景，以便 Unity 叠加创建白模场景。"))
                {
                    return false;
                }

                scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null
                    ? EditorSceneManager.OpenScene(ScenePath, batchStartup ? OpenSceneMode.Single : OpenSceneMode.Additive)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, batchStartup ? NewSceneMode.Single : NewSceneMode.Additive);
            }

            try
            {
                SceneManager.SetActiveScene(scene);
                GameObject root = Array.Find(scene.GetRootGameObjects(), obj => obj.name == "Stage 1 Whitebox");
                if (root == null)
                {
                    root = new GameObject("Stage 1 Whitebox");
                }

                Transform geometry = Child(root.transform, "Geometry").transform;
                BuildCourse(geometry);
                BuildSceneActors(root.transform, prefab, config);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new InvalidOperationException($"无法保存 {ScenePath}");
                }

                return true;
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                {
                    SceneManager.SetActiveScene(previous);
                    if (!alreadyOpen)
                    {
                        EditorSceneManager.CloseScene(scene, true);
                    }
                }
            }
        }

        private static void BuildCourse(Transform root)
        {
            Block(root, "Landing field", new Vector3(0f, -0.5f, 25f), new Vector3(110f, 1f, 130f));
            Transform runway = Child(root, "40 m runway").transform;
            Block(runway, "Track", new Vector3(-45f, 0.05f, -10f), new Vector3(5f, 0.1f, 40f));
            for (int meter = 0; meter <= 40; meter++)
            {
                bool major = meter % 5 == 0;
                GameObject mark = Block(runway, $"Meter {meter:00}", new Vector3(-42.3f, 0.17f, -30f + meter),
                    new Vector3(major ? 0.9f : 0.4f, major ? 0.34f : 0.18f, 0.08f));
                RemoveCollider(mark);
            }

            Block(root, "0 degree calibration", new Vector3(-36f, 0.05f, -26f), new Vector3(8f, 0.1f, 8f));
            int[] angles = { 30, 52, 54, 55, 59, 60, 61, 70 };
            for (int index = 0; index < angles.Length; index++)
            {
                Ramp(root, $"Grade {angles[index]}", new Vector3(-34f + 9f * index, 0f, 3f), angles[index], 18f, 6f);
            }

            Block(root, "Vertical wall", new Vector3(-21f, 2f, -18f), new Vector3(9f, 4f, 0.6f));
            Block(root, "Corner back", new Vector3(-6f, 2f, -18f), new Vector3(8f, 4f, 0.6f));
            Block(root, "Corner side", new Vector3(-2.3f, 2f, -22f), new Vector3(0.6f, 4f, 8f));
            Block(root, "Step 0.15 m", new Vector3(7f, 0.075f, -19f), new Vector3(4f, 0.15f, 4f));
            Block(root, "Step 0.25 m", new Vector3(14f, 0.125f, -19f), new Vector3(4f, 0.25f, 4f));
            Block(root, "Seam A", new Vector3(22f, 0.06f, -22f), new Vector3(5f, 0.12f, 6f));
            Block(root, "Seam B", new Vector3(22f, 0.06f, -16f), new Vector3(5f, 0.12f, 6f));
            Block(root, "Trench near", new Vector3(34f, 0.5f, -22.6f), new Vector3(6f, 1f, 6f));
            Block(root, "Trench far", new Vector3(34f, 0.5f, -15.4f), new Vector3(6f, 1f, 6f));
            Ramp(root, "Trench access", new Vector3(34f, 0f, -27.33205f), 30f, 2f, 6f);
            float[] heights = { 0.3f, 2f, 7.5f, 8.75f, 10f, 12f };
            for (int index = 0; index < heights.Length; index++)
            {
                float h = heights[index];
                float x = -32f + index * 12f;
                Block(root, $"Drop {h:0.##} m", new Vector3(x, h * 0.5f, 61f), new Vector3(6f, h, 6f));
                Ramp(root, $"Drop access {index + 1}", new Vector3(x, 0f, 58f - h / Mathf.Tan(30f * Mathf.Deg2Rad)),
                    30f, h / Mathf.Sin(30f * Mathf.Deg2Rad), 6f);
            }

            Transform signs = Child(root, "Station signs").transform;
            BuildRunwayAndSlopeSigns(signs, angles);
            BuildObstacleSigns(signs);
            BuildDropSigns(signs, heights);
        }

        private static void BuildRunwayAndSlopeSigns(Transform signs, int[] angles)
        {
            Sign(signs, "Runway", new Vector3(-47.3f, 0.1f, -27.5f), "[01-05/07]", "40M", "40 m 跑道",
                "半推、满推摇杆各 2 秒。满杆或 W 加左 Shift 冲刺，C 切换潜行。比较 W 与 W+D，满速时松杆，再试 180° 折返。",
                "慢走 / 走 / 跑为 2 / 2.5 / 6 m/s，半杆 / 满杆潜行为 1.40 / 1.75 m/s，误差 ±0.03。对角速比 1 ±0.005。"
                + "60 Hz 起步第 1、4、8 帧为 0.75、3、6 m/s；松杆第 9 帧停稳，停距 0.40139 ±0.015 m。冲刺折返 119° 不匹配、121° 匹配一次，身体转速 ≤720°/s。");
            Sign(signs, "Calibration", new Vector3(-38.9f, 0.1f, -26f), "[08]", "0 DEG", "0° 平地接触标定",
                "走到水平台中央松开输入，静置 1 秒，查看 Supported、NearGround 和 VerticalSpeed。精确接触残差由平地标定后的物理用例测量。",
                "持续支撑且近地，垂速为 0，站立无吸附位移。胶囊底球心到接触面的法向距离与有效接触半径之差 ≤0.01 m（绝对值）。");
            for (int index = 0; index < angles.Length; index++)
            {
                int angle = angles[index];
                string code = angle == 30 ? "[08]" : (angle == 52 ? "[08/09]" : "[09]");
                string title;
                string how;
                string expected;
                if (angle == 30)
                {
                    title = "30° 可行坡 · 上下坡";
                    how = "在坡上静置 1 秒，再沿坡向上、向下分别满速冲刺 2 秒，观察 ActualVelocity 和 Supported。";
                    expected = "静置不滑、垂速为 0。上下坡实际速率 6 ±0.06 m/s，水平分量 5.196 ±0.08 m/s；下坡支撑闪烁 0 次。";
                }
                else if (angle == 52)
                {
                    title = "52° 可行坡上限测试";
                    how = "从坡脚持续推杆走上坡面，松杆静置 1 秒。";
                    expected = "能上坡；静止时 Supported 持续为是、垂速为 0，法向接触残差绝对值 ≤0.01 m。";
                }
                else
                {
                    title = angle < 60 ? $"{angle}° 陡坡（不可爬）" : $"{angle}° 墙面阈值（不可爬）";
                    how = "从坡脚向坡顶持续推杆 1 秒；单独落在坡面上，观察支撑、SlideSpeed 和 VerticalSpeed。";
                    expected = (angle < 60 ? "坡墙中间带" : "达到墙面阈值") + "：初始接触修正后，1 秒净上升 ≤0.02 m；单独接触此坡不形成可行支撑，角色沿坡下滑。";
                    if (angle == 70)
                    {
                        expected += "滑落时 |VerticalSpeed + SlideSpeed × sin(70°)| ≤0.01 m/s。";
                    }
                }

                Sign(signs, $"Grade {angle}", new Vector3(-30.5f + 9f * index, 0f, 3f), code,
                    $"{angle} DEG", title, how, expected);
            }
        }

        private static void BuildObstacleSigns(Transform signs)
        {
            Sign(signs, "Wall", new Vector3(-25.9f, 0f, -19f), "[09/14]", "WALL", "竖墙 · 滑墙与贴墙动画",
                "先斜向冲刺撞墙，再正对墙面持续推杆。对照 PlanarVelocity、ActualVelocity 和 SpeedTarget。",
                "斜撞保留沿墙分量；正撞可保持 6 m/s 意图速度，首个完全无位移帧的 SpeedTarget ≤0.03 m/s。");
            Sign(signs, "Corner", new Vector3(-8.4f, 0f, -20f), "[09]", "CORNER", "直角墙角 · 双墙阻挡",
                "斜向压入两墙交点，保持输入，再反向拉出。",
                "夹角内停住，两侧均不穿墙。反向后 0.25 秒内恢复移动。");
            Sign(signs, "Low step", new Vector3(4.5f, 0f, -20f), "[10]", "0.15M", "0.15 m 台阶（可上）",
                "从平地正对台阶持续前进，走到顶面后松开输入。",
                "台阶高度小于 StepOffset（约 0.20 m），角色可直接走上并稳定支撑在顶面。");
            Sign(signs, "High step", new Vector3(11.5f, 0f, -20f), "[10]", "0.25M", "0.25 m 台阶（不可上）",
                "从平地正对台阶持续前进，观察脚底相对顶面的位置。",
                "台阶高于 StepOffset，正面受阻，角色不能登上顶面。");
            Sign(signs, "Seam", new Vector3(18.9f, 0f, -19f), "[08/10]", "SEAM", "两平面接缝",
                "记下事件计数，沿两块板的长轴来回走过接缝，再冲刺穿过。",
                "过缝不卡脚，Supported 持续为是，LeftGround 和 Landed 均不增加。");
            Sign(signs, "Trench", new Vector3(36.6f, 1f, -21f), "[10]", "GAP", "1 m 深窄沟 · 离地宽限",
                "从入口坡上台，以不同速度跨沟或落入沟底。观察 Mode、IsSourceFalling 及两项事件计数。",
                "沟深 1 m，超过 0.5 m 起跌门槛。连续无近地 4/60 秒后恢复，事件均为 0；达 0.10 秒切为空中，7/60 秒样本离地 1 次，实落地后着地 1 次。");
        }

        private static void BuildDropSigns(Transform signs, float[] heights)
        {
            string[] criteria =
            {
                "0.3 m 低于起跌净空门槛，Safe / 0。",
                "2 m 平台为 Safe / 0。",
                "SourceDrop ≤7.5 m（含等号）为 Safe / 0。",
                "SourceDrop = 8.75 m 时为 DamageRange / 0.25；实测严重度按 (SourceDrop − 7.5) / 2.5 × 0.5 计算。",
                "SourceDrop ≥10 m 时为 Lethal / 1；若确认起跌前已下降，实测不足 10 m 时仍按较低分档结算。",
                "12 m 台正常走出后，SourceDrop 应超过 10 m，分档 Lethal / 1。"
            };
            for (int index = 0; index < heights.Length; index++)
            {
                float h = heights[index];
                string meters = FormattableString.Invariant($"{h:0.##}");
                string expected = criteria[index] + $" GeometricDrop 对照平台标高 {meters} m（±0.10 m）；分档取确认起跌后的 SourceDrop。";
                if (h >= 7.5f)
                {
                    expected += "自由落体 0.5 秒时 VerticalSpeed = −17 ±0.05 m/s，下落 4.25 ±0.04 m。";
                }

                Sign(signs, $"Drop {index + 1}", new Vector3(-29.6f + index * 12f, h, 62.3f), "[11/12]",
                    meters + "M", meters + " m 跌落平台",
                    "沿入口坡登台，从对侧边缘走出并落到平地。对照左栏最近着地样本；每个公开离地段应只增加一对离地、着地事件。",
                    expected);
            }
        }

        private static void Sign(Transform signs, string name, Vector3 position, string code, string plate,
            string title, string how, string expected)
        {
            GameObject station = Child(signs, name);
            station.transform.localPosition = position;
            var marker = Component<Stage1TestStationMarker>(station);
            using (var serialized = new SerializedObject(marker))
            {
                serialized.FindProperty("_code").stringValue = code;
                serialized.FindProperty("_title").stringValue = title;
                serialized.FindProperty("_howToTest").stringValue = how;
                serialized.FindProperty("_expected").stringValue = expected;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject post = Block(station.transform, "Post", Vector3.up * 0.73f, new Vector3(0.13f, 1.46f, 0.13f));
            RemoveCollider(post);
            Transform face = Child(station.transform, "Sign face").transform;
            face.localPosition = Vector3.up * 1.55f;
            face.localRotation = Quaternion.Euler(38f, 0f, 0f);
            GameObject board = Block(face, "Board", Vector3.zero, new Vector3(2.6f, 0.86f, 0.09f));
            RemoveCollider(board);
            TextMesh number = Component<TextMesh>(Child(face, "Number"));
            number.transform.localPosition = Vector3.back * 0.055f;
            number.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            number.fontSize = 64;
            number.characterSize = 0.1f;
            number.anchor = TextAnchor.MiddleCenter;
            number.alignment = TextAlignment.Center;
            number.color = new Color(0.04f, 0.12f, 0.14f);
            number.text = code + "  " + plate;
            MeshRenderer ink = number.GetComponent<MeshRenderer>();
            ink.sharedMaterial = number.font.material;
            Vector3 size = ink.localBounds.size;
            if (size.x > 0f && size.y > 0f)
            {
                number.transform.localScale = Vector3.one * Mathf.Min(2.36f / size.x, 0.65f / size.y);
            }
        }

        internal static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject obj = Child(parent, name, PrimitiveType.Cube);
            obj.layer = LayerMask.NameToLayer("WorldStatic");
            obj.transform.localPosition = center;
            obj.transform.localRotation = Quaternion.identity;
            obj.transform.localScale = size;
            return obj;
        }

        private static void Ramp(Transform root, string name, Vector3 foot, float angle, float length, float width)
        {
            Quaternion tilt = Quaternion.Euler(-angle, 0f, 0f);
            Vector3 center = foot + tilt * new Vector3(0f, -0.25f, length * 0.5f);
            GameObject ramp = Block(root, name, center, new Vector3(width, 0.5f, length));
            ramp.transform.localRotation = tilt;
        }

        private static void BuildSceneActors(Transform root, GameObject prefab, MovementConfig config)
        {
            Transform hero = root.Find("Hero");
            if (hero == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                hero = instance.transform;
            }

            hero.localPosition = new Vector3(-45f, 0.1f + config.SkinWidth, -29f);
            hero.localRotation = Quaternion.identity;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero);
            Transform follow = hero.Find("Points/CameraFollowPoint");
            GameObject view = Child(root, "Main Camera");
            view.tag = "MainCamera";
            view.transform.SetPositionAndRotation(follow.position + new Vector3(0f, 9f, -6f), Quaternion.Euler(56.3f, 0f, 0f));
            Camera mainCamera = Component<Camera>(view);
            Component<AudioListener>(view);
            CameraController camera = Component<CameraController>(view);
            SetReference(camera, "_target", follow);
            PlayerController player = hero.GetComponent<PlayerController>();
            SetReference(player, "_camera", camera);
            PrefabUtility.RecordPrefabInstancePropertyModifications(player);
            Stage1WhiteboxOverlay overlay = Component<Stage1WhiteboxOverlay>(root.gameObject);
            SetReference(overlay, "_hero", hero.GetComponent<Character>());
            SetReference(overlay, "_camera", mainCamera);
            GameObject sun = Child(root, "Directional Light");
            sun.transform.localRotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = Component<Light>(sun);
            light.type = LightType.Directional;
            light.intensity = 1.2f;
        }
    }
}
