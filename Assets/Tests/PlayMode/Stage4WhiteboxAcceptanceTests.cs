using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor.SceneManagement;
#endif
using NUnit.Framework;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Items;
using Game.World;
using Stage4Buttons = Game.Characters.Controllers.Stage4InputFrame.Buttons;

namespace Game.Tests.PlayMode
{
    public sealed class Stage4WhiteboxAcceptanceTests
    {
        private const string ScenePath = "Assets/Scenes/Stage4_WhiteboxTest.unity";

        private const float Dt = 1f / 60f;

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator T42LoadsWhiteboxAndUsesStationsThroughTheirSceneBindings()
        {
            Scene scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            AsyncOperation unload;
            try
            {
                yield return null;
                VerifyScene(scene);
                TestContext.WriteLine("T42 Editor loaded=Stage4_WhiteboxTest movement=pass interaction=pass stationSwitch=pass reset=pass");
            }
            finally
            {
                unload = SceneManager.UnloadSceneAsync(scene);
            }

            yield return unload;
        }

        [UnityTest]
        public IEnumerator ShowcaseSequenceRunsAllTenDemosAndReleasesInput()
        {
            Scene scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            AsyncOperation unload;
            try
            {
                yield return null;
                Stage4VisualShowcase showcase = GetShowcase(scene, out CharacterSimulationManager simulation, out PlayerInputComponent input);
                OpenShowcase(showcase);
                ClickShowcase(showcase, "Demo Buttons/顺序全演示");
                AdvanceShowcase(showcase, simulation, 16000);
                Assert.That(showcase.CompletedCount, Is.EqualTo(Stage4VisualShowcase.DemoCount), showcase.FailureDetails);
                Assert.That(showcase.FailedSteps, Is.Zero, showcase.FailureDetails);
                Assert.That(input.HasInjectedSnapshot, Is.False);
                Assert.That(showcase.transform.Find("Subtitles").gameObject.activeSelf, Is.False);
                LogAssert.NoUnexpectedReceived();
                TestContext.WriteLine("Stage 4 Showcase sequence=10/10 failedSteps=0 inputReleased=True");
            }
            finally
            {
                unload = SceneManager.UnloadSceneAsync(scene);
            }

            yield return unload;
        }

        [UnityTest]
        public IEnumerator ShowcaseStopSwitchAndStationClickReleaseInjectedInput()
        {
            Scene scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            AsyncOperation unload;
            try
            {
                yield return null;
                Stage4VisualShowcase showcase = GetShowcase(scene, out CharacterSimulationManager simulation, out PlayerInputComponent input);
                StartShowcaseFromUi(showcase, simulation, 1);
                Assert.That(input.HasInjectedSnapshot, Is.True);
                Assert.That(showcase.transform.Find("Subtitles").gameObject.activeInHierarchy, Is.True);
                ClickShowcase(showcase, "Controls/停止演示");
                AssertStopped(showcase, input);

                StartShowcaseFromUi(showcase, simulation, 3);
                Assert.That(input.HasInjectedSnapshot, Is.True);
                OpenShowcase(showcase);
                ClickShowcase(showcase, "Demo Buttons/" + DemoLabel(6));
                Assert.That(input.HasInjectedSnapshot, Is.False);
                Advance(simulation, 10);
                Assert.That(input.HasInjectedSnapshot, Is.True);
                Transform root = showcase.transform.parent.parent;
                Visit(root, simulation, simulation.ActiveCharacters[0], "工具与资源", "Tools and Resources/Safe Spawn");
                AssertStopped(showcase, input);
                StartShowcaseFromUi(showcase, simulation, 9);
                CancelShowcaseWithEscape(simulation);
                AssertStopped(showcase, input);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                unload = SceneManager.UnloadSceneAsync(scene);
            }

            yield return unload;
        }
#else
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartPlayerSmoke()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-stage4-whitebox-smoke") >= 0)
            {
                Stage4WhiteboxStation station = UnityEngine.Object.FindFirstObjectByType<Stage4WhiteboxStation>();
                if (station == null)
                {
                    Debug.LogError("T42 Player: Stage4WhiteboxStation missing.");
                    Application.Quit(1);
                    return;
                }

                station.StartCoroutine(RunPlayerSmoke(station.gameObject.scene));
            }
        }

        private static IEnumerator RunPlayerSmoke(Scene scene)
        {
            yield return null;
            try
            {
                VerifyScene(scene);
                Stage4VisualShowcase showcase = GetShowcase(scene, out CharacterSimulationManager simulation, out PlayerInputComponent input);
                StartShowcaseFromUi(showcase, simulation, 0);
                Assert.That(input.HasInjectedSnapshot, Is.True);
                ClickShowcase(showcase, "Controls/停止演示");
                AssertStopped(showcase, input);
                Debug.Log("Stage 4 Showcase Player toggle=pass start=pass stop=pass inputReleased=True");
                Debug.Log("T42 Player loaded=Stage4_WhiteboxTest movement=pass interaction=pass stationSwitch=pass reset=pass");
                Application.Quit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }
#endif

#if UNITY_EDITOR
        private static void CancelShowcaseWithEscape(CharacterSimulationManager simulation)
        {
            InputSettings previous = InputSystem.settings;
            InputSettings settings = UnityEngine.Object.Instantiate(previous);
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings = settings;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                Advance(simulation, 1);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings = previous;
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }
#endif

        private static Stage4VisualShowcase GetShowcase(Scene scene, out CharacterSimulationManager simulation, out PlayerInputComponent input)
        {
            GameObject root = Array.Find(scene.GetRootGameObjects(), node => node.name == "Stage 4 Exploration");
            Assert.That(root, Is.Not.Null);
            Stage4World world = root.GetComponentInChildren<Stage4World>();
            Stage4VisualShowcase showcase = root.transform.Find("Canvas/Visual Showcase").GetComponent<Stage4VisualShowcase>();
            Assert.That(world.Showcase, Is.SameAs(showcase));
            simulation = world.Simulation;
            simulation.ManualDrive = true;
            Advance(simulation, 4);
            input = simulation.ActiveCharacters[0].GetComponent<PlayerInputComponent>();
            return showcase;
        }

        private static void OpenShowcase(Stage4VisualShowcase showcase)
        {
            ClickShowcase(showcase, "Controls/可视化演示面板");
            Assert.That(showcase.transform.Find("Demo Buttons").gameObject.activeInHierarchy, Is.True);
        }

        private static void StartShowcaseFromUi(Stage4VisualShowcase showcase, CharacterSimulationManager simulation, int index)
        {
            OpenShowcase(showcase);
            ClickShowcase(showcase, "Demo Buttons/" + DemoLabel(index));
            Assert.That(showcase.IsRunning, Is.True);
            Advance(simulation, 10);
        }

        private static string DemoLabel(int index) => $"演示 {index + 1}：{Stage4VisualShowcase.GetTitle(index)}";

        private static void ClickShowcase(Stage4VisualShowcase showcase, string path)
        {
            Transform control = showcase.transform.Find(path);
            Assert.That(control, Is.Not.Null, path);
            Assert.That(control.gameObject.activeInHierarchy, Is.True, path);
            var button = control.GetComponent<Button>();
            Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1), path);
            button.onClick.Invoke();
        }

        private static void AdvanceShowcase(Stage4VisualShowcase showcase, CharacterSimulationManager simulation, int frameLimit)
        {
            for (int i = 0; i < frameLimit && showcase.IsRunning; i++)
            {
                simulation.SimulateFrame(Dt);
            }

            Assert.That(showcase.IsRunning, Is.False, "演示未在模拟时间上限内完成。");
        }

        private static void AssertStopped(Stage4VisualShowcase showcase, PlayerInputComponent input)
        {
            Assert.That(showcase.IsRunning, Is.False);
            Assert.That(input.HasInjectedSnapshot, Is.False);
            Assert.That(showcase.transform.Find("Subtitles").gameObject.activeSelf, Is.False);
        }

        private static void VerifyScene(Scene scene)
        {
            Assert.That(scene.path, Is.EqualTo(ScenePath));
            GameObject root = Array.Find(scene.GetRootGameObjects(), node => node.name == "Stage 4 Exploration");
            Assert.That(root, Is.Not.Null);
            Stage4World world = root.GetComponentInChildren<Stage4World>();
            CharacterSimulationManager simulation = world.Simulation;
            simulation.ManualDrive = true;
            simulation.SimulateFrame(Dt);
            Assert.That(simulation.ActiveCharacters.Length, Is.EqualTo(8));
            Character hero = simulation.ActiveCharacters[0];
            var input = hero.GetComponent<PlayerInputComponent>();
            Assert.That(hero.Equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
            Assert.That(hero.Equipment.Current.EffectiveLeft.Id, Is.EqualTo(ItemId.WoodenShield));
            Assert.That(hero.Interaction.Current.Kind, Is.EqualTo(InteractionKind.Whisper));
            Vector3 origin = hero.Motor.FootPosition;
            Feed(input, -Vector2.up);
            Advance(simulation, 25);
            Feed(input, Vector2.zero);
            Assert.That(Vector3.Distance(hero.Motor.FootPosition, origin), Is.GreaterThan(0.40f));
            Transform map = root.transform;
            Visit(map, simulation, hero, "食药与宝箱", "Food and Chest/Safe Spawn");
            Assert.That(hero.Interaction.Current.Kind, Is.EqualTo(InteractionKind.Chest));
            int food = hero.Inventory.Count(ItemId.MushroomSoup);
            Feed(input, Vector2.zero, Stage4Buttons.Interact);
            Advance(simulation, 1);
            Feed(input, Vector2.zero);
            Advance(simulation, 300);
            Assert.That(hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(food + 2));
            VerifyEquipment(map, simulation, hero);
            VerifyRemainingStations(map, world, hero);
        }

        private static void VerifyEquipment(Transform map, CharacterSimulationManager simulation, Character hero)
        {
            Visit(map, simulation, hero, "装备台", "Equipment Table/Safe Spawn");
            int[] loads = { 10, 75, 110, 185 };
            foreach (int load in loads)
            {
                Click(map, load + " 负重");
                Advance(simulation, 1);
                Assert.That(hero.Equipment.Current.EquippedWeight, Is.EqualTo(load));
            }

            Click(map, "ScarletRing H-F");
            Assert.That(hero.Health.MaxHP, Is.EqualTo(60f).Within(0.001f));
            Assert.That(hero.Focus.MaxFocus, Is.EqualTo(80f).Within(0.001f));
            Assert.That(hero.Equipment.GetEquipped(EquipmentSlot.Ring0).Id, Is.EqualTo(ItemId.ScarletRing));
            Click(map, "ScarletRing H-F");
            Assert.That(hero.Health.MaxHP, Is.EqualTo(80f).Within(0.001f));
            Assert.That(hero.Focus.MaxFocus, Is.EqualTo(60f).Within(0.001f));
        }

        private static void VerifyRemainingStations(Transform map, Stage4World world, Character hero)
        {
            CharacterSimulationManager simulation = world.Simulation;
            Visit(map, simulation, hero, "近战与符文", "Melee and Runes/Safe Spawn");
            var first = map.Find("Rune Target A").GetComponent<Character>();
            var second = map.Find("Rune Target B").GetComponent<Character>();
            int firstId = first.StableId;
            int secondId = second.StableId;
            Click(map, "互换双靶编号");
            Assert.That(first.StableId, Is.EqualTo(secondId));
            Assert.That(second.StableId, Is.EqualTo(firstId));
            Visit(map, simulation, hero, "短弓与炸弹", "Bow and Bombs/Safe Spawn");
            Visit(map, simulation, hero, "工具与资源", "Tools and Resources/Safe Spawn");
            Visit(map, simulation, hero, "爬边与梯子", "Edges and Ladders/Safe Spawn");
            Visit(map, simulation, hero, "移动平台", "Moving Platforms/Safe Spawn");
            MovingPlatformComponent[] platforms = map.Find("Moving Platforms").GetComponentsInChildren<MovingPlatformComponent>();
            Advance(simulation, 30);
            Click(map, "暂停或恢复平台");
            Assert.That(world.PlatformsPaused, Is.True);
            Visit(map, simulation, hero, "第二低语", "Whisper — Return/Visitor Spawn");
            InteractableComponent whisper = map.Find("Whisper — Return").GetComponent<InteractableComponent>();
            Assert.That(whisper.TryGetSafeSpawnPose(hero, out _), Is.True);
            Click(map, "切换回返障碍");
            Advance(simulation, 1);
            Assert.That(whisper.TryGetSafeSpawnPose(hero, out _), Is.False);
            Click(map, "复位探索站");
            Assert.That(world.PlatformsPaused, Is.False);
            foreach (MovingPlatformComponent platform in platforms)
            {
                Assert.That(platform.Sample(platform.transform.position).FootDelta, Is.EqualTo(Vector3.zero));
            }

            Advance(simulation, 1);
            Assert.That(whisper.TryGetSafeSpawnPose(hero, out _), Is.True);
            Assert.That(first.StableId, Is.EqualTo(firstId));
            Assert.That(second.StableId, Is.EqualTo(secondId));
            Visit(map, simulation, hero, "出生与低语", "Initial Spawn");
            Click(map, "Reset Training");
            Advance(simulation, 3);
            Assert.That(hero.Health.CurrentHP, Is.EqualTo(hero.Health.MaxHP));
            Assert.That(hero.Interaction.Current.Kind, Is.EqualTo(InteractionKind.Whisper));
        }

        private static void Visit(Transform map, CharacterSimulationManager simulation, Character hero, string label, string path)
        {
            Click(map, label);
            Advance(simulation, 4);
            Vector3 expected = map.Find(path).position;
            Vector3 actual = hero.Motor.FootPosition;
            Assert.That(Vector3.ProjectOnPlane(actual - expected, Vector3.up).magnitude, Is.LessThanOrEqualTo(0.02f), label);
            Assert.That(hero.Motor.Supported, Is.True, label);
        }

        private static void Click(Transform map, string label)
        {
            Transform control = map.Find("Canvas/" + label);
            Assert.That(control, Is.Not.Null, label);
            var button = control.GetComponent<Button>();
            Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1), label);
            button.onClick.Invoke();
        }

        private static void Feed(PlayerInputComponent input, Vector2 axis, Stage4Buttons buttons = 0)
        {
            var move = new Stage2InputSnapshot(axis, false, false, false, false, false, default, 0);
            var combat = new Stage3InputSnapshot(move, false, false, false);
            input.InjectSnapshot(new Stage4InputSnapshot(combat, buttons, Vector3.forward));
        }

        private static void Advance(CharacterSimulationManager simulation, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                simulation.SimulateFrame(Dt);
            }
        }
    }
}
