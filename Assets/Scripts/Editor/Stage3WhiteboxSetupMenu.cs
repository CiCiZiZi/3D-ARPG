using System;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Items;
using Game.UI;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    public static class Stage3WhiteboxSetupMenu
    {
        public const string ScenePath = "Assets/Scenes/Stage3_WhiteboxTest.unity";

        [MenuItem("Tools/3DARPG/Stage 3/Setup Whitebox Environment")]
        public static void Setup()
        {
            var heroAsset = Stage1HeroSetupMenu.LoadRequired<GameObject>(Stage3CombatSetupMenu.HeroPrefab);
            var dummyAsset = Stage1HeroSetupMenu.LoadRequired<GameObject>(Stage3CombatSetupMenu.DummyPrefab);
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool open = scene.IsValid() && scene.isLoaded;
            if (!open)
            {
                bool untitled = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(previous.path);
                if (untitled && previous.isDirty && !Application.isBatchMode
                    && !EditorSceneManager.EnsureUntitledSceneHasBeenSaved("请先保存当前白模编辑现场。"))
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
                GameObject root = Array.Find(scene.GetRootGameObjects(), go => go.name == "Stage 3 Whitebox");
                if (root == null)
                {
                    root = new GameObject("Stage 3 Whitebox");
                }

                Geometry(Child(root.transform, "Geometry").transform);
                Character hero = Actor(root.transform, heroAsset, new Vector3(0f, 0.08f, 0f), 0f);
                Character dummy = Actor(root.transform, dummyAsset, new Vector3(0f, 0.08f, 1.6f), 180f);
                Camera camera = CameraRig(root.transform, hero);
                Manager(root.transform, hero, dummy);
                Canvas canvas = Component<Canvas>(Child(root.transform, "Canvas"));
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                Component<GraphicRaycaster>(canvas.gameObject);
                HUD(canvas.transform, hero, dummy, camera);
                var events = Child(root.transform, "EventSystem");
                Component<EventSystem>(events);
                Component<InputSystemUIInputModule>(events);
                var sun = Component<Light>(Child(root.transform, "Sun"));
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new IOException("无法保存战斗白模场景。");
                }
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                {
                    SceneManager.SetActiveScene(previous);
                    if (!open && previous != scene)
                    {
                        EditorSceneManager.CloseScene(scene, true);
                    }
                }
            }
        }

        private static void Geometry(Transform root)
        {
            Block(root, "Ground", new Vector3(0f, -0.6f, 3f), new Vector3(46f, 1f, 44f));
            Block(root, "20 m runway", new Vector3(0f, -0.05f, 3f), new Vector3(5f, 0.1f, 20f));
            Block(root, "Solid wall", new Vector3(5f, 1.5f, 3f), new Vector3(0.3f, 3f, 5f));
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            var ramp = Block(root, "30 deg slope", new Vector3(-8f, 0f, 2f) + tilt * new Vector3(0f, -0.125f, 4f),
                new Vector3(3f, 0.25f, 8f));
            ramp.transform.localRotation = tilt;
            Block(root, "4 m platform", new Vector3(-8f, 3.85f, 11f), new Vector3(5f, 0.3f, 5f));
            Block(root, "Landing pad", new Vector3(-8f, -0.05f, 16f), new Vector3(5f, 0.1f, 4f));
            string[] names = { "Thin target midpoint", "Mutual kill", "Wooden shield", "Greatshield", "Unarmed shield slot",
                "High poise", "HUD binding" };
            for (int i = 0; i < names.Length; i++)
            {
                Block(root, names[i], new Vector3(8f, -0.05f, -10f + 3f * i), new Vector3(i == 0 ? 0.10f : 2f, 0.1f, 2f));
            }
        }

        private static Character Actor(Transform parent, GameObject prefab, Vector3 position, float angle)
        {
            Transform old = parent.Find(prefab.name);
            var instance = old != null ? old.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, angle, 0f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            return instance.GetComponent<Character>();
        }

        private static Camera CameraRig(Transform parent, Character hero)
        {
            var camera = Component<Camera>(Child(parent, "Main Camera"));
            camera.tag = "MainCamera";
            var follow = hero.transform.Find("Points/CameraFollowPoint");
            camera.transform.SetPositionAndRotation(follow.position + new Vector3(0f, 8f, -8f), Quaternion.Euler(45f, 0f, 0f));
            camera.fieldOfView = 42f;
            var rig = Component<CameraController>(camera.gameObject);
            SetReference(rig, "_target", follow);
            SetReference(hero.GetComponent<PlayerController>(), "_camera", rig);
            SetReference(hero.GetComponent<CharacterTargetingComponent>(), "_camera", camera);
            Component<AudioListener>(camera.gameObject);
            return camera;
        }

        private static void Manager(Transform parent, Character hero, Character dummy)
        {
            var manager = Component<CharacterSimulationManager>(Child(parent, "Simulation"));
            SetReference(manager, "_config", Stage3CombatSetupMenu.Config<CombatConfig>("CombatConfig"));
            using (var fields = new SerializedObject(manager))
            {
                var initial = fields.FindProperty("_initialCharacters");
                initial.arraySize = 2;
                initial.GetArrayElementAtIndex(0).objectReferenceValue = hero;
                initial.GetArrayElementAtIndex(1).objectReferenceValue = dummy;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void HUD(Transform canvas, Character hero, Character dummy, Camera camera)
        {
            RectTransform player = Rect(canvas, "Player HUD", new Vector2(134f, -62f), new Vector2(240f, 100f));
            var hud = Component<PlayerHUDView>(player.gameObject);
            SetReference(hud, "_initialCharacter", hero);
            SetReference(hud, "_health", Bar(player, "HP", -8f, new Color(0.82f, 0.22f, 0.19f)));
            SetReference(hud, "_stamina", Bar(player, "SP", -24f, new Color(0.28f, 0.72f, 0.38f)));
            SetReference(hud, "_weaponLabel", Label(player, "Weapon", new Vector2(67f, -50f), new Vector2(134f, 24f)));
            SetReference(hud, "_shieldLabel", Label(player, "Shield", new Vector2(186f, -50f), new Vector2(108f, 24f)));
            RectTransform target = Rect(canvas, "Target HUD", Vector2.zero, new Vector2(110f, 30f));
            var head = Component<CharacterHUDView>(target.gameObject);
            SetReference(head, "_initialCharacter", dummy);
            SetReference(head, "_camera", camera);
            SetReference(head, "_health", Bar(target, "HP", -5f, new Color(0.82f, 0.22f, 0.19f)));
            SetReference(head, "_interruption", Bar(target, "Interruption", -15f, new Color(0.95f, 0.72f, 0.20f)));
            SetReference(head, "_stagger", Bar(target, "Stagger", -25f, new Color(0.52f, 0.40f, 0.85f)));
            var station = Component<Stage3WhiteboxStation>(canvas.gameObject);
            SetReference(station, "_hero", hero);
            SetReference(station, "_dummy", dummy);
            SetReference(station, "_playerHUD", hud);
            SetReference(station, "_targetHUD", head);
            SetReference(station, "_wood", Stage3CombatSetupMenu.Config<ShieldDefinition>("Shields/WoodenShield"));
            SetReference(station, "_great", Stage3CombatSetupMenu.Config<ShieldDefinition>("Shields/GlacialGreatshield"));
            SetReference(station, "_thinStation", canvas.parent.Find("Geometry/Thin target midpoint"));
            SetReference(station, "_duelStation", canvas.parent.Find("Geometry/Mutual kill"));
            Controls(canvas, station);
        }

        private static Image Bar(RectTransform parent, string name, float y, Color color)
        {
            float width = parent.sizeDelta.x;
            Vector2 size = new Vector2(width, 8f);
            RectTransform background = Rect(parent, name, new Vector2(width * 0.5f, y), size);
            var track = Component<Image>(background.gameObject);
            track.color = new Color(0.08f, 0.09f, 0.10f, 0.9f);
            track.raycastTarget = false;
            RectTransform rect = Rect(background, "Fill", new Vector2(width * 0.5f, -4f), size);
            var fill = Component<Image>(rect.gameObject);
            fill.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.color = color;
            fill.raycastTarget = false;
            return fill;
        }

        private static void Controls(Transform canvas, Stage3WhiteboxStation station)
        {
            string[] profiles = { "木盾", "大盾", "无盾", "高韧" };
            string[] commands = { "轻击", "蓄力", "破盾", "不可弹反", "三连", "击倒", "举盾", "收盾", "弹反" };
            for (int i = 0; i < profiles.Length; i++)
            {
                ButtonAt(canvas, profiles[i], i, station.SelectProfile, i);
            }

            for (int i = 0; i < commands.Length; i++)
            {
                ButtonAt(canvas, commands[i], 4 + i, station.Issue, i);
            }

            ButtonAt(canvas, "主角 HUD", 13, station.BindHUD, 0);
            ButtonAt(canvas, "互换 HUD", 14, station.BindHUD, 1);
            ButtonAt(canvas, "半步薄靶", 16, station.PrepareDrill, 0);
            ButtonAt(canvas, "同帧对击", 17, station.PrepareDrill, 1);
            ButtonAt(canvas, "主角木盾", 20, station.SelectHeroShield, 0);
            ButtonAt(canvas, "主角大盾", 21, station.SelectHeroShield, 1);
            ButtonAt(canvas, "主角无盾", 22, station.SelectHeroShield, 2);
            Button reset = Control(canvas, "复位", 15);
            UnityEventTools.AddPersistentListener(reset.onClick, station.ResetPair);
        }

        private static void ButtonAt(Transform parent, string name, int index, UnityAction<int> action, int argument)
        {
            var button = Control(parent, name, index);
            UnityEventTools.AddIntPersistentListener(button.onClick, action, argument);
        }

        private static Button Control(Transform parent, string name, int index)
        {
            var rect = Rect(parent, name, new Vector2(56f + 96f * (index % 4), 22f + 31f * (index / 4)), new Vector2(92f, 27f));
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.anchoredPosition = new Vector2(56f + 96f * (index % 4), 22f + 31f * (index / 4));
            var button = Component<Button>(rect.gameObject);
            var background = Component<Image>(rect.gameObject);
            background.color = new Color(0.14f, 0.17f, 0.19f, 0.94f);
            button.targetGraphic = background;
            while (button.onClick.GetPersistentEventCount() > 0)
            {
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            }

            Label(rect, "Label", new Vector2(46f, -13.5f), rect.sizeDelta).text = name;
            return button;
        }

        private static Text Label(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var text = Component<Text>(Rect(parent, name, position, size).gameObject);
            text.font = Stage1HeroSetupMenu.LoadRequired<Font>("Assets/GameData/Whitebox/Fonts/NotoSansSC-Regular.otf");
            text.fontSize = 13;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = parent.Find(name) as RectTransform;
            if (rect == null)
            {
                rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                rect.SetParent(parent, false);
            }

            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
    }
}
