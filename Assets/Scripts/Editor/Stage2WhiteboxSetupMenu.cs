using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    public static class Stage2WhiteboxSetupMenu
    {
        public const string ScenePath = "Assets/Scenes/Stage2_WhiteboxTest.unity";

        private const string FontFolder = "Assets/GameData/Whitebox";

        private const string HudFontPath = FontFolder + "/Fonts/NotoSansSC-Regular.otf";

        private static readonly string[] TargetCaptions =
        {
            "01 左对称靶\n同分同距时优先",
            "02 右对称靶\n与 01 比较评分",
            "03 左侧切换靶\n按 1 向左切换",
            "04 右侧切换靶\n按 2 向右切换",
            "05 首领靶\n硬锁可保留至视野外",
            "06 友方靶\n不参与锁定",
            "07 中立靶\n不参与锁定",
            "08 死亡靶\n不参与锁定",
            "09 不可锁靶\n不参与锁定",
            "10 柱后靶\n遮挡时不能获取"
        };

        [MenuItem("Tools/3DARPG/Stage 2/Setup Whitebox Environment")]
        public static void Setup()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Stage2HeroSetupMenu.HeroPath) == null)
            {
                Stage2HeroSetupMenu.Setup();
            }

            Font plaqueFont = PlaqueFont();
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool alreadyOpen = scene.IsValid() && scene.isLoaded;
            if (!alreadyOpen)
            {
                bool batchStartup = Application.isBatchMode && SceneManager.sceneCount == 1 && string.IsNullOrEmpty(previous.path);
                if (!batchStartup && !EditorSceneManager.EnsureUntitledSceneHasBeenSaved("请先保存未命名场景，以便叠加装配阶段 2 白模。"))
                {
                    return;
                }

                scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null
                    ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, batchStartup ? NewSceneMode.Single : NewSceneMode.Additive)
                    : EditorSceneManager.OpenScene(ScenePath, batchStartup ? OpenSceneMode.Single : OpenSceneMode.Additive);
            }

            try
            {
                SceneManager.SetActiveScene(scene);
                GameObject root = Array.Find(scene.GetRootGameObjects(), obj => obj.name == "Stage 2 Whitebox");
                if (root == null)
                {
                    root = new GameObject("Stage 2 Whitebox");
                }

                BuildScene(root.transform, plaqueFont);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new InvalidOperationException("无法保存阶段 2 白模。");
                }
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

            Debug.Log("Stage2 Whitebox 已保存到 " + ScenePath);
        }

        private static void BuildScene(Transform root, Font font)
        {
            Transform course = Node(root, "Stations", Vector3.zero);
            Transform runway = Node(course, "Runway40", Vector3.zero);
            Solid(runway, "Runway", new Vector3(0f, -0.25f, 20f), new Vector3(6f, 0.5f, 40f));
            Solid(course, "Start apron", new Vector3(0f, -0.25f, -6f), new Vector3(82f, 0.5f, 12f));
            Solid(course, "Approach to high station", new Vector3(32f, -0.25f, -26f), new Vector3(5f, 0.5f, 28f));
            Solid(course, "High ramp entrance", new Vector3(36f, -0.25f, -40f), new Vector3(12f, 0.5f, 4f));
            Solid(course, "Target approach", new Vector3(0f, -0.25f, 46f), new Vector3(6f, 0.5f, 12f));
            BuildSlope(Node(course, "Downhill30", new Vector3(10f, 6f, 3f)));
            BuildObstacles(Node(course, "WallCeiling", new Vector3(-10f, 0f, 4f)));
            BuildGap(Node(course, "Gap", new Vector3(20f, 0f, 0f)));
            BuildDrop(Node(course, "Drop399", new Vector3(-23f, 3.99f, 0f)), 3.99f);
            BuildDrop(Node(course, "Drop400", new Vector3(-30f, 4f, 0f)), 4f);
            BuildDrop(Node(course, "Drop401", new Vector3(-37f, 4.01f, 0f)), 4.01f);
            BuildDrop(Node(course, "Drop20", new Vector3(36f, 20f, 0f)), 20f);
            TargetableMarker[] targets = BuildTargets(Node(course, "TargetRange", new Vector3(0f, 0f, 58f)));
            foreach (TargetableMarker target in targets)
            {
                Plaque(target.transform, Vector3.up * 2.55f, TargetCaptions[target.StableId - 1], font, false);
            }

            Stage1TestStationMarker[] signs = BuildSigns(course, font);
            BuildActors(root, targets, signs, course.Find("Gap").GetComponent<Stage2GapTestStation>());
        }

        private static void BuildSlope(Transform station)
        {
            Ramp(station, "Descent 30", Vector3.zero, 30f, 12f, 6f);
            Solid(station, "Crest", new Vector3(0f, -0.25f, -1f), new Vector3(6f, 0.5f, 2f));
            Ramp(station, "Access", new Vector3(0f, -6f, -2f - 6f * Mathf.Sqrt(3f)), -30f, 12f, 6f);
            Solid(station, "Runout", new Vector3(0f, -6.25f, 14.39f), new Vector3(6f, 0.5f, 8f));
        }

        private static void BuildObstacles(Transform station)
        {
            Solid(station, "Floor", new Vector3(0f, -0.25f, 3f), new Vector3(10f, 0.5f, 16f));
            Solid(station, "Wall", new Vector3(-2f, 1.5f, 4f), new Vector3(3f, 3f, 0.4f));
            Solid(station, "Low ceiling", new Vector3(2f, 2.33f, 4f), new Vector3(3f, 0.2f, 5f));
        }

        private static void BuildGap(Transform station)
        {
            Solid(station, "Launch", new Vector3(0f, -0.25f, 2f), new Vector3(5f, 0.5f, 12f));
            Solid(station, "Landing", new Vector3(0f, -0.25f, 15.7f), new Vector3(5f, 0.5f, 14f));
            Solid(station, "Trench floor", new Vector3(0f, -2.25f, 8.35f), new Vector3(6f, 0.5f, 1.1f));
            GameObject bridge = Solid(station, "Ground ahead", new Vector3(0f, -0.25f, 8.35f), new Vector3(5f, 0.5f, 0.70f));
            GameObject near = Solid(station, "First box obstruction", new Vector3(0.16f, 0.95f, 7f), new Vector3(0.08f, 0.8f, 0.1f));
            GameObject far = Solid(station, "Second box obstruction", new Vector3(0.16f, 0.95f, 8.55f), new Vector3(0.08f, 0.8f, 0.1f));
            Stage2GapTestStation controls = Stage1WhiteboxSetupMenu.Component<Stage2GapTestStation>(station.gameObject);
            Assign(controls, "_bridge", bridge);
            Assign(controls, "_nearObstacle", near);
            Assign(controls, "_farObstacle", far);
            controls.SetCondition(Stage2GapTestStation.Condition.Gap);
        }

        private static void BuildDrop(Transform station, float height)
        {
            Solid(station, "Launch", new Vector3(0f, -0.25f, 2f), new Vector3(5f, 0.5f, 12f));
            Solid(station, "Landing", new Vector3(0f, -height - 0.25f, 19f), new Vector3(6f, 0.5f, 22f));
            float run = height * Mathf.Sqrt(3f);
            Ramp(station, "Access", new Vector3(0f, -height, -4f - run), -30f, 2f * height, 5f);
        }

        private static TargetableMarker[] BuildTargets(Transform station)
        {
            Solid(station, "Floor", new Vector3(0f, -0.25f, 5f), new Vector3(28f, 0.5f, 22f));
            Solid(station, "LOS column", new Vector3(0f, 1.5f, 5f), new Vector3(1.6f, 3f, 1f));
            return new[]
            {
                Target(station, "Left equal", 1, -3f, 6f), Target(station, "Right equal", 2, 3f, 6f),
                Target(station, "Left switch", 3, -8f, 6f), Target(station, "Right switch", 4, 8f, 6f),
                Target(station, "Boss", 5, 8f, 12f, boss: true), Target(station, "Friendly", 6, -5f, 1f, Faction.Player),
                Target(station, "Neutral", 7, 5f, 1f, Faction.Neutral), Target(station, "Dead", 8, -7f, 10f, alive: false),
                Target(station, "Unavailable", 9, 7f, 10f, targetable: false), Target(station, "Occluded", 10, 0f, 9f)
            };
        }

        private static TargetableMarker Target(Transform station, string name, int id, float x, float z,
            Faction faction = Faction.Enemy, bool alive = true, bool targetable = true, bool boss = false)
        {
            Transform root = Node(station, name, new Vector3(x, 0f, z));
            Transform anchor = Node(root, "AimPoint", Vector3.up);
            GameObject shape = Stage1WhiteboxSetupMenu.Child(root, "Marker", PrimitiveType.Capsule);
            shape.transform.localPosition = Vector3.up;
            shape.transform.localScale = boss ? new Vector3(1.6f, 1f, 1.6f) : new Vector3(0.7f, 1f, 0.7f);
            shape.isStatic = true;
            shape.layer = LayerMask.NameToLayer("WorldStatic");
            Stage1WhiteboxSetupMenu.RemoveCollider(shape);
            TargetableMarker marker = Stage1WhiteboxSetupMenu.Component<TargetableMarker>(root.gameObject);
            using (var fields = new SerializedObject(marker))
            {
                fields.FindProperty("_stableId").intValue = id;
                fields.FindProperty("_faction").intValue = (int)faction;
                fields.FindProperty("_isAlive").boolValue = alive;
                fields.FindProperty("_isTargetable").boolValue = targetable;
                fields.FindProperty("_isBoss").boolValue = boss;
                fields.FindProperty("_aimPoint").objectReferenceValue = anchor;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            return marker;
        }

        private static void BuildActors(Transform root, TargetableMarker[] targets, Stage1TestStationMarker[] signs,
            Stage2GapTestStation gap)
        {
            Transform instance = root.Find("Hero_Stage2");
            GameObject hero = instance != null ? instance.gameObject
                : (GameObject)PrefabUtility.InstantiatePrefab(Stage1HeroSetupMenu.LoadRequired<GameObject>(Stage2HeroSetupMenu.HeroPath), root);
            hero.name = "Hero_Stage2";
            MovementConfig movement = Stage1HeroSetupMenu.LoadRequired<MovementConfig>(Stage2HeroSetupMenu.ConfigFolder + "/MovementConfig_Stage2.asset");
            hero.transform.localPosition = new Vector3(0f, movement.SkinWidth, 1f);
            hero.transform.localRotation = Quaternion.identity;
            Transform follow = hero.transform.Find("Points/CameraFollowPoint");
            Transform view = Stage1WhiteboxSetupMenu.Child(root, "Main Camera").transform;
            view.position = follow.position + new Vector3(0f, 9.5f, -10.5f);
            view.tag = "MainCamera";
            view.rotation = Quaternion.LookRotation(follow.position - view.position, Vector3.up);
            Camera camera = Stage1WhiteboxSetupMenu.Component<Camera>(view.gameObject);
            camera.orthographic = false;
            camera.fieldOfView = 40f;
            Stage1WhiteboxSetupMenu.Component<AudioListener>(view.gameObject);
            CameraController cameraController = Stage1WhiteboxSetupMenu.Component<CameraController>(view.gameObject);
            Assign(cameraController, "_target", follow);
            Assign(hero.GetComponent<PlayerController>(), "_camera", cameraController);
            CharacterTargetingComponent targeting = hero.GetComponent<CharacterTargetingComponent>();
            Assign(targeting, "_camera", camera);
            using (var fields = new SerializedObject(targeting))
            {
                SerializedProperty array = fields.FindProperty("_initialTargets");
                array.arraySize = targets.Length;
                for (int index = 0; index < targets.Length; index++)
                {
                    array.GetArrayElementAtIndex(index).objectReferenceValue = targets[index];
                }

                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(targeting);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hero.transform);
            BindOverlay(root, hero.GetComponent<Character>(), camera, gap, signs);
            Transform sun = Node(root, "Directional Light", Vector3.up * 12f);
            sun.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = Stage1WhiteboxSetupMenu.Component<Light>(sun.gameObject);
            light.type = LightType.Directional;
            light.intensity = 1.2f;
        }

        private static Transform Node(Transform parent, string name, Vector3 position)
        {
            GameObject node = Stage1WhiteboxSetupMenu.Child(parent, name);
            node.transform.localPosition = position;
            return node.transform;
        }

        private static GameObject Solid(Transform parent, string name, Vector3 position, Vector3 size)
        {
            GameObject obj = Stage1WhiteboxSetupMenu.Block(parent, name, position, size);
            obj.isStatic = true;
            return obj;
        }

        private static void Ramp(Transform parent, string name, Vector3 start, float degrees, float length, float width)
        {
            Quaternion tilt = Quaternion.Euler(degrees, 0f, 0f);
            GameObject ramp = Solid(parent, name, start + tilt * new Vector3(0f, -0.25f, length * 0.5f),
                new Vector3(width, 0.5f, length));
            ramp.transform.localRotation = tilt;
        }

        private static Font HudFont()
        {
            // Game View 的 IMGUI 通过 TextCore 打开字体文件，立牌的字形图集只供 TextMesh 使用。
            var importer = AssetImporter.GetAtPath(HudFontPath) as TrueTypeFontImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("缺少白模 HUD 的 OpenType 字体：" + HudFontPath);
            }

            if (!importer.includeFontData || importer.fontTextureCase != FontTextureCase.Dynamic)
            {
                importer.fontTextureCase = FontTextureCase.Dynamic;
                importer.includeFontData = true;
                importer.SaveAndReimport();
            }

            return Stage1HeroSetupMenu.LoadRequired<Font>(HudFontPath);
        }

        private static Font PlaqueFont()
        {
            const string Path = FontFolder + "/Stage2WhiteboxChinese.fontsettings";
            Font font = AssetDatabase.LoadAssetAtPath<Font>(Path);
            if (font != null)
            {
                using (var saved = new SerializedObject(font))
                {
                    Object texture = saved.FindProperty("m_Texture").objectReferenceValue;
                    if (texture != null && EditorUtility.IsPersistent(texture) && font.material.mainTexture == texture)
                    {
                        return font;
                    }
                }
            }

            Stage1WhiteboxSetupMenu.EnsureFolder(FontFolder);
            Font source = Font.CreateDynamicFontFromOSFont(new[]
            {
                "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "WenQuanYi Zen Hei", "Arial"
            }, 48);
            source.RequestCharactersInTexture("白模测试角色状态移动锁定耐力落地跳跃冲刺0123456789", 48);
            Texture2D glyphs = Object.Instantiate((Texture2D)source.material.mainTexture);
            glyphs.name = "Whitebox glyph atlas";
            glyphs.hideFlags = HideFlags.HideInHierarchy;
            if (font == null)
            {
                font = source;
                font.name = "Stage2WhiteboxChinese";
                AssetDatabase.CreateAsset(font, Path);
            }

            Material material = font.material;
            if (!EditorUtility.IsPersistent(material))
            {
                material.name = "Whitebox Chinese glyphs";
                material.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(material, font);
            }

            AssetDatabase.AddObjectToAsset(glyphs, font);
            using (var fields = new SerializedObject(font))
            {
                fields.FindProperty("m_Texture").objectReferenceValue = glyphs;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            material.mainTexture = glyphs;
            EditorUtility.SetDirty(material);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            if (source != font)
            {
                Object.DestroyImmediate(source);
            }

            return font;
        }

        private static Stage1TestStationMarker[] BuildSigns(Transform course, Font font)
        {
            Stage1TestStationMarker Sign(string station, string code, Vector3 position, string title, string how, string expected)
            {
                Transform sign = Plaque(course.Find(station), position, title, font, true);
                Stage1TestStationMarker marker = Stage1WhiteboxSetupMenu.Component<Stage1TestStationMarker>(sign.gameObject);
                using (var fields = new SerializedObject(marker))
                {
                    fields.FindProperty("_code").stringValue = code;
                    fields.FindProperty("_title").stringValue = title;
                    fields.FindProperty("_howToTest").stringValue = how;
                    fields.FindProperty("_expected").stringValue = expected;
                    fields.FindProperty("_anchorOffset").vector3Value = Vector3.up * 1.9f;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                }

                return marker;
            }

            Vector3 dropSign = new Vector3(-2.1f, 0f, 4f);
            return new[]
            {
                Sign("Runway40", "01", new Vector3(-2.6f, 0f, 1f), "40 m 平直跑道",
                    "沿跑道长按 Shift 前进，以 F2 换负重、F4 换战斗态。松开后短按 Shift 试闪避。",
                    "普通负重冲刺稳态为 6 m/s。强制进战时每秒消耗 10 SP，脱战跑免耗。"),
                Sign("Downhill30", "02", new Vector3(-2.6f, 0f, -1f), "30° 下行斜坡",
                    "从坡顶面向坡底，F2 选 Fast 或 Normal，边推方向边短按 Shift。",
                    "垫步和翻滚沿坡面移动，实支撑持续为“是”，动作完整结束。"),
                Sign("WallCeiling", "03", new Vector3(-4f, 0f, -1f), "竖墙与矮顶",
                    "朝墙短按 Shift，再沿墙移动。调试跳已启用时，可在矮顶下按 Space。",
                    "墙面截断闪避的实际位移，动作时钟继续。起跳碰顶后转入下落。"),
                Sign("Gap", "04", new Vector3(-2.2f, 0f, 4f), "0.70 m 缺口",
                    "沿平台中央长按 Shift 冲向台沿。用 F5 轮换前方有地、仅缺地、第一盒阻挡、第二盒阻挡。",
                    "仅缺地且净空足够时自动起跳；前方有地或任一探测盒被挡时不启动跳跃。"),
                Sign("Drop399", "05", dropSign, "3.99 m 落差台",
                    "沿坡登台，向对侧台沿冲刺，自动起跳后松开方向，在下方平地着地。",
                    "最近着地的几何跌高与来源跌高约 3.99 m，Band 为 Safe，落地反应为 Light。"),
                Sign("Drop400", "06", dropSign, "4.00 m 落差台",
                    "从上层中央冲出台沿，起跳后松开方向，对照左栏着地样本。",
                    "4.00 m 恰在轻落地上限，Band 为 Safe，落地反应仍为 Light。"),
                Sign("Drop401", "07", dropSign, "4.01 m 落差台",
                    "用与 4.00 m 站相同的方向冲出台沿，落地后比较左栏的跌落档与轻重。",
                    "4.01 m 超过轻落地上限，反应为 Heavy，跌落档仍为 Safe。"),
                Sign("Drop20", "08", dropSign, "20 m 高台",
                    "经长坡登台并冲出边缘。先看跳跃动作结束时的运动模式，再看实着地样本。",
                    "跳跃上限 1.25 s 到达后仍为 Airborne。着地时两项跌高约 20 m，分档 Lethal / Heavy。"),
                Sign("TargetRange", "09", new Vector3(-1.6f, 0f, 5f), "锁定与切靶区",
                    "面向普通靶按 Tab 硬锁，用 1 / 2 左右切换，再长按 Shift 冲刺。各靶编号与硬锁、软锁读数对应。",
                    "01 / 02 对称靶比较同分排序，03 / 04 验证左右切换。05 首领可保持硬锁；06 友方、07 中立、08 死亡、09 不可锁均不入选。10 柱后靶受遮挡时不能获取。")
            };
        }

        private static Transform Plaque(Transform parent, Vector3 position, string text, Font font, bool onPost)
        {
            Transform sign = Node(parent, "Sign", position);
            if (onPost)
            {
                GameObject post = Solid(sign, "Post", Vector3.up * 0.68f, new Vector3(0.12f, 1.36f, 0.12f));
                Stage1WhiteboxSetupMenu.RemoveCollider(post);
            }

            Transform face = Node(sign, "Face", onPost ? Vector3.up * 1.55f : Vector3.zero);
            face.localRotation = Quaternion.Euler(42f, 0f, 0f);
            float width = onPost ? 3.0f : 2.15f;
            float height = onPost ? 0.74f : 0.70f;
            GameObject board = Solid(face, "Board", Vector3.zero, new Vector3(width, height, 0.065f));
            Stage1WhiteboxSetupMenu.RemoveCollider(board);

            // 旧白模的平面英文标签移入同一块牌，保留其对象引用及唯一性。
            Transform previous = parent.Find("Label");
            if (previous != null)
            {
                previous.SetParent(face, false);
            }

            Transform ink = Node(face, "Label", Vector3.back * 0.038f);
            ink.localRotation = Quaternion.identity;
            TextMesh mesh = Stage1WhiteboxSetupMenu.Component<TextMesh>(ink.gameObject);
            mesh.font = font;
            mesh.text = text;
            mesh.fontSize = 48;
            mesh.characterSize = 0.1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = new Color(0.035f, 0.10f, 0.14f);
            MeshRenderer renderer = ink.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            Vector3 bounds = renderer.localBounds.size;
            if (bounds.x > 0f && bounds.y > 0f)
            {
                ink.localScale = Vector3.one * Mathf.Min((width - 0.20f) / bounds.x, (height - 0.10f) / bounds.y);
            }

            return sign;
        }

        private static void BindOverlay(Transform root, Character hero, Camera camera, Stage2GapTestStation gap,
            Stage1TestStationMarker[] signs)
        {
            Stage2WhiteboxOverlay overlay = Stage1WhiteboxSetupMenu.Component<Stage2WhiteboxOverlay>(root.gameObject);
            using (var fields = new SerializedObject(overlay))
            {
                fields.FindProperty("_hero").objectReferenceValue = hero;
                fields.FindProperty("_camera").objectReferenceValue = camera;
                fields.FindProperty("_gapStation").objectReferenceValue = gap;
                fields.FindProperty("_font").objectReferenceValue = HudFont();
                fields.FindProperty("_spawnLocalPosition").vector3Value = root.InverseTransformPoint(hero.transform.position);
                SerializedProperty entries = fields.FindProperty("_stations");
                entries.arraySize = signs.Length;
                for (int index = 0; index < signs.Length; index++)
                {
                    entries.GetArrayElementAtIndex(index).objectReferenceValue = signs[index];
                }

                fields.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void Assign(Object owner, string field, Object value)
        {
            Stage1WhiteboxSetupMenu.SetReference(owner, field, value);
            if (PrefabUtility.IsPartOfPrefabInstance(owner))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(owner);
            }
        }
    }
}
