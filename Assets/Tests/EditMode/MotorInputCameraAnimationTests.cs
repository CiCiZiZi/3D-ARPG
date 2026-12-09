using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using NUnit.Framework;
using Game.Characters.Controllers;
using Game.Characters.Movement;
using Game.Characters.Presentation;

namespace Game.Tests.EditMode
{
    public sealed class MotorInputCameraAnimationTests
    {
        private const float Dt = 1f / 60f;

        private GameObject _root;

        private MovementConfig _config;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Stage 1 samples");
            _config = ScriptableObject.CreateInstance<MovementConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void CameraBasisRotatesByNinetyDegreesAndSurvivesVerticalView()
        {
            CameraController camera = _root.AddComponent<CameraController>();
            _root.transform.rotation = Quaternion.Euler(45f, 90f, 0f);
            camera.BindTarget(null);
            AssertVector(camera.PlanarForward, Vector3.right);
            AssertVector(camera.PlanarRight, Vector3.back);

            _root.transform.rotation = Quaternion.Euler(90f, 90f, 0f);
            camera.BindTarget(null);
            AssertVector(camera.PlanarForward, Vector3.right);
            AssertVector(camera.PlanarRight, Vector3.back);
            AssertVector(CameraController.ResolvePlanarForward(Vector3.down, Vector3.up, Vector3.left), Vector3.left);
            AssertVector(CameraController.ResolvePlanarForward(Vector3.down, Vector3.up, Vector3.zero), Vector3.forward);
        }

        [Test]
        public void PauseDiscardsQueuedAndPausedCrouchEdges()
        {
            PlayerInputComponent input = _root.AddComponent<PlayerInputComponent>();
            input.InjectSnapshot(Vector2.zero, false, true);
            input.ClearPendingEdges();
            input.InjectSnapshot(Vector2.zero, false, false);
            input.InjectSnapshot(Vector2.zero, false, true);
            Assert.That(input.Sample(0f).StealthRequested, Is.False);
            Assert.That(input.Sample(Dt).StealthRequested, Is.False);
            Assert.That(input.Sample(Dt).StealthRequested, Is.False);

            input.InjectSnapshot(Vector2.zero, false, false);
            input.InjectSnapshot(Vector2.zero, false, true);
            input.InjectSnapshot(Vector2.zero, false, false);
            Assert.That(input.Sample(Dt).StealthRequested, Is.True);
        }

        [Test]
        public void ResetRequiresReleaseAndSprintOnlyClearsStealthAboveT1()
        {
            PlayerInputComponent input = _root.AddComponent<PlayerInputComponent>();
            Vector2 slow = Vector2.right * 0.11f;
            input.InjectSnapshot(slow, false, true);
            Assert.That(input.Sample(Dt).StealthRequested, Is.True);
            input.ResetInputState();
            Assert.That(input.Current.MoveAxis, Is.EqualTo(Vector2.zero));
            Assert.That(input.Sample(Dt).StealthRequested, Is.False);
            input.InjectSnapshot(slow, false, false);
            input.InjectSnapshot(slow, true, true);
            CharacterControlInput snapshot = input.Sample(Dt);
            Assert.That(snapshot.StealthRequested, Is.True);
            Assert.That(snapshot.MoveAxis.x, Is.EqualTo(0.11f));
            input.InjectSnapshot(Vector2.right * _config.WalkRunInputThreshold, true, true);
            Assert.That(input.Sample(Dt).StealthRequested, Is.True);
            input.InjectSnapshot(Vector2.one, true, true);
            snapshot = input.Sample(Dt);
            Assert.That(snapshot.StealthRequested, Is.False);
            Assert.That(snapshot.MoveAxis.magnitude, Is.EqualTo(1f).Within(1e-6f));
            input.InjectSnapshot(Vector2.right, false, true);
            Assert.That(input.Sample(Dt).StealthRequested, Is.False);
        }

        [Test]
        public void BoundGamepadPreservesAnalogInputInsideTheDefaultDeadzone()
        {
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                using (var map = new InputActionMap("Stage1"))
                {
                    map.devices = new InputDevice[] { pad };
                    InputAction move = map.AddAction("Move", InputActionType.Value, "<Gamepad>/leftStick");
                    map.Enable();
                    InputState.Change(pad.leftStick, new Vector2(0.11f, 0f));
                    Assert.That(PlayerInputComponent.ReadMove(move).x, Is.EqualTo(0.11f).Within(1e-5f));
                }
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
            }
        }

        [Test]
        public void FreeFallIntegratesToTerminalSpeedWithinTheStep()
        {
            float speed = 0f;
            float drop = CharacterMotorComponent.IntegrateFall(ref speed, _config.Gravity, _config.MaxFallingSpeed, 0.5f);
            Assert.That(drop, Is.EqualTo(-4.25f).Within(1e-5f));
            Assert.That(speed, Is.EqualTo(-17f).Within(1e-5f));
            drop += CharacterMotorComponent.IntegrateFall(ref speed, _config.Gravity, _config.MaxFallingSpeed, 0.5f);
            Assert.That(speed, Is.EqualTo(-25f));
            Assert.That(drop, Is.EqualTo(-25f + 625f / 68f).Within(1e-5f));
        }

        [Test]
        public void SteepSlideIntegratesAccelerationAndTerminalRemainder()
        {
            float speed = 0f;
            float acceleration = 34f * Mathf.Sqrt(0.75f);
            float first = CharacterMotorComponent.IntegrateSlide(ref speed, 34f, 0.5f, 25f, 0.5f);
            Assert.That(speed, Is.EqualTo(acceleration * 0.5f).Within(1e-5f));
            Assert.That(first, Is.EqualTo(acceleration / 8f).Within(1e-5f));
            float second = CharacterMotorComponent.IntegrateSlide(ref speed, 34f, 0.5f, 25f, 0.5f);
            Assert.That(speed, Is.EqualTo(25f));
            Assert.That(first + second, Is.EqualTo(25f - 625f / (2f * acceleration)).Within(1e-5f));
            float coast = CharacterMotorComponent.IntegrateSlide(ref speed, 0f, 0.5f, 25f, Dt);
            Assert.That(coast, Is.EqualTo(25f * Dt));
        }

        [TestCase(7.5f, FallBand.Safe, 0f)]
        [TestCase(8.75f, FallBand.DamageRange, 0.25f)]
        [TestCase(10f, FallBand.Lethal, 1f)]
        public void LandingBandsUseConfirmedDrop(float drop, FallBand band, float severity)
        {
            LandingSample sample = CharacterMotorComponent.MakeLanding(drop, drop + 0.5f, _config);
            Assert.That(sample.SourceDrop, Is.EqualTo(drop));
            Assert.That(sample.GeometricDrop, Is.EqualTo(drop + 0.5f));
            Assert.That(sample.Band, Is.EqualTo(band));
            Assert.That(sample.RelativeSeverity, Is.EqualTo(severity));
        }

        [Test]
        public void SlopeAndWallThresholdsIncludeTheirBoundary()
        {
            float slope = _config.MovementSlopeCos;
            float wall = _config.MovementWallCos;
            Assert.That(CharacterMotorComponent.Classify(slope, slope, wall), Is.EqualTo(CharacterMotorComponent.SurfaceKind.Support));
            Assert.That(CharacterMotorComponent.Classify(slope - 1f / 65536f, slope, wall), Is.EqualTo(CharacterMotorComponent.SurfaceKind.Steep));
            Assert.That(CharacterMotorComponent.Classify(wall + 1f / 65536f, slope, wall), Is.EqualTo(CharacterMotorComponent.SurfaceKind.Steep));
            Assert.That(CharacterMotorComponent.Classify(wall, slope, wall), Is.EqualTo(CharacterMotorComponent.SurfaceKind.Wall));
        }

        [Test]
        public void LinearSpeedWeightsTwentyIntervalsAndEvictsMovingSamplesAtRest()
        {
            CharacterAnimationComponent animation = _root.AddComponent<CharacterAnimationComponent>();
            animation.ResetHistory(Vector3.zero);
            for (int index = 1; index <= 20; index++)
            {
                animation.SampleLinearSpeed(Vector3.up * (index * 0.1f), index <= 10 ? 0.1f : 0.05f);
            }

            Assert.That(animation.CurrentLinearSpeed, Is.EqualTo(1.3f));
            animation.SampleLinearSpeed(Vector3.up * float.NaN, Dt);
            animation.SampleLinearSpeed(Vector3.up * 9f, 0f);
            Assert.That(animation.CurrentLinearSpeed, Is.EqualTo(1.3f));
            for (int index = 0; index < 20; index++)
            {
                animation.SampleLinearSpeed(Vector3.up * 2f, Dt);
            }

            Assert.That(animation.CurrentLinearSpeed, Is.Zero);
            animation.ResetHistory(Vector3.zero);
            animation.SampleLinearSpeed(Vector3.right * 1.25f, 1f);
            Assert.That(animation.CurrentLinearSpeed, Is.EqualTo(1.2f));
        }

        [Test]
        public void AnimationSpeedUsesAutonomousAndAchievedVelocity()
        {
            CharacterAnimationComponent animation = _root.AddComponent<CharacterAnimationComponent>();
            Vector3 run = Vector3.right * 6f;
            animation.SampleTargets(run, Vector3.zero, false, 1f, 1f, 180f, Dt);
            Assert.That(animation.SpeedTarget, Is.Zero);
            animation.SampleTargets(run, run, false, 0f, 1f, 180f, Dt);
            Assert.That(animation.SpeedTarget, Is.Zero);
            animation.SampleTargets(run, new Vector3(2f, -15f, 0f), true, 1f, 1f, 180f, Dt);
            Assert.That(animation.SpeedTarget, Is.EqualTo(2f));
            animation.SampleTargets(Vector3.zero, Vector3.down * 15f, true, 1f, 1f, 180f, Dt);
            Assert.That(animation.SpeedTarget, Is.Zero);
        }

        [Test]
        public void LeanUsesSignedPlanarAnglesAndDirectionStaysNeutral()
        {
            CharacterAnimationComponent animation = _root.AddComponent<CharacterAnimationComponent>();
            animation.SampleTargets(Vector3.forward, Vector3.forward, false, 1f, 1f, 180f, Dt);
            animation.SampleTargets(Vector3.right, Vector3.right, false, 1f, 1f, 180f, Dt);
            Assert.That(animation.LeanTarget, Is.EqualTo(-1f));
            Assert.That(animation.DirectionTarget, Is.Zero);
            animation.SampleTargets(Vector3.forward, Vector3.forward, false, 1f, 1f, 180f, Dt);
            Assert.That(animation.LeanTarget, Is.EqualTo(1f));
            animation.SampleTargets(Vector3.right, Vector3.right, false, 1f, 1f, 180f, 1e-5f);
            Assert.That(animation.LeanTarget, Is.Zero);
            animation.SampleTargets(Vector3.right, Vector3.right, false, 1f, 1f, 180f, Dt);
            Assert.That(animation.LeanTarget, Is.Zero);
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-5f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-5f));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(1e-5f));
        }
    }
}
