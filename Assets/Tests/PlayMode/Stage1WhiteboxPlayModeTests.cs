using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using NUnit.Framework;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Object = UnityEngine.Object;

namespace Game.Tests.PlayMode
{
    public sealed class Stage1WhiteboxPlayModeTests
    {
        private const float Dt = 1f / 60f;

        private Scene _scene;

        private GameObject _world;

        private Vector3 _origin;

        private Character _hero;

        private CharacterController _capsule;

        private CharacterMotorComponent _motor;

        private CharacterAnimationComponent _animation;

        private PlayerInputComponent _input;

        private CameraController _camera;

        private Animator _animator;

        private MovementConfig _config;

        private InputActionAsset _actions;

        private PlayableGraph _graph;

        private AnimationClip _clip;

        private Mesh _stepMesh;

        private float _restY;

        private int _left;

        private int _landed;

        private float _landingY;

        private LandingSample _sample;

        private int _previousVSync;

        [SetUp]
        public void SetUp()
        {
            _previousVSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            _scene = SceneManager.CreateScene("Stage1 physics " + Guid.NewGuid().ToString("N"));
            _world = new GameObject("Stage 1 fixture");
            SceneManager.MoveGameObjectToScene(_world, _scene);
            Physics.SyncTransforms();
            _origin = FreeRegion();
            _world.transform.position = _origin;
            _config = ScriptableObject.CreateInstance<MovementConfig>();
            BuildRig();
            _restY = _motor.EffectiveContactRadius - _capsule.radius;
            Assert.That(_motor.EffectiveContactRadius, Is.EqualTo(_config.EffectiveContactRadius));
            _left = 0;
            _landed = 0;
            _landingY = float.NaN;
            _sample = default;
            _motor.LeftGround += OnLeftGround;
            _motor.Landed += OnLanded;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_motor != null)
            {
                _motor.LeftGround -= OnLeftGround;
                _motor.Landed -= OnLanded;
            }

            if (_graph.IsValid())
            {
                _graph.Destroy();
            }

            QualitySettings.vSyncCount = _previousVSync;
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }

            Object.Destroy(_config);
            Object.Destroy(_actions);
            Object.Destroy(_clip);
            Object.Destroy(_stepMesh);
        }

        [Test]
        public void DiagonalAndStraightHaveEqualSpeedAndFollowCameraYaw()
        {
            Floor();
            Place(new Vector3(0f, _restY, 0f));
            Drive(Vector2.up, 20);
            float straight = _motor.ActualVelocity.magnitude;
            Assert.That(straight, Is.EqualTo(6f).Within(0.03f));
            Drive(Vector2.one, 20);
            Assert.That(_motor.ActualVelocity.magnitude / straight, Is.EqualTo(1f).Within(0.005f));
            Assert.That(Vector3.Angle(_motor.ActualVelocity, new Vector3(1f, 0f, 1f)), Is.LessThanOrEqualTo(1f));
            _camera.transform.rotation = Quaternion.Euler(55f, 90f, 0f);
            _camera.BindTarget(_hero.transform);
            Drive(Vector2.up, 20);
            Assert.That(Vector3.Angle(_motor.ActualVelocity, Vector3.right), Is.LessThanOrEqualTo(1f));
        }

        [TestCase(0f, false)]
        [TestCase(30f, false)]
        [TestCase(52f, false)]
        [TestCase(30f, true)]
        [TestCase(52f, true)]
        public void CapsuleRestsOnWalkableSlope(float degrees, bool calibrate)
        {
            if (calibrate)
            {
                Box("Calibration", new Vector3(-32f, -0.5f, 0f), new Vector3(6f, 1f, 6f));
                Place(new Vector3(-32f, _restY, 0f));
                Assert.That(_motor.CalibrateOnFlatGround(), Is.True);
            }

            Quaternion tilt = Quaternion.Euler(-degrees, 0f, 0f);
            Slope(Vector3.zero, tilt, 70f);
            Place(Vector3.up * (RestOnPlane(tilt) + 0.35f));
            Drive(Vector2.zero, 90);
            Vector3 start = _hero.transform.position;
            Vector3 normal = tilt * Vector3.up;
            for (int frame = 0; frame < 60; frame++)
            {
                Step(Vector2.zero);
                AssertGroundedOnPlane(normal, frame);
            }

            Assert.That(Vector3.Distance(_hero.transform.position, start), Is.LessThanOrEqualTo(0.001f));
        }

        [Test]
        public void FallingOntoThirtyDegreeSlopeClosesOneEpisode()
        {
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            Slope(Vector3.zero, tilt, 50f);
            BoxCollider deck = Box("Upper deck", Vector3.up * 2.5f, new Vector3(3f, 1f, 3f));
            Place(Vector3.up * (3f + _restY));
            Assert.That(_motor.Supported, Is.True);
            deck.enabled = false;
            Drive(Vector2.zero, 90);
            Assert.That(_motor.Supported, Is.True);
            Assert.That(Vector3.Angle(_motor.GroundNormal, tilt * Vector3.up), Is.LessThanOrEqualTo(1f));
            Assert.That(_left, Is.EqualTo(1));
            Assert.That(_landed, Is.EqualTo(1));
        }

        [TestCase(30f)]
        [TestCase(52f)]
        public void VerticalLandingAtThirtyHertzDoesNotPushOffWalkableSlope(float degrees)
        {
            const float dt = 1f / 30f;
            Quaternion tilt = Quaternion.Euler(-degrees, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Slope(Vector3.zero, tilt, 32f);
            Place(Vector3.up * (RestOnPlane(tilt) + 1.30f));
            Vector3 start = _hero.transform.position;
            for (int frame = 0; frame < 30 && !_motor.Supported; frame++)
            {
                Step(Vector2.zero, false, dt);
                Assert.That(HorizontalDistance(start, _hero.transform.position), Is.LessThanOrEqualTo(0.0005f),
                    $"落向 {degrees}° 坡的第 {frame} 帧出现水平推离");
            }

            for (int frame = 0; frame < 30; frame++)
            {
                AssertGroundedOnPlane(normal, frame);
                Step(Vector2.zero, false, dt);
            }
        }

        [TestCase(30f)]
        [TestCase(52f)]
        public void LandingClearsExistingLedgeSlideOnWalkableSlope(float degrees)
        {
            BoxCollider deck = Box("Ledge", new Vector3(0f, 1f, -3f), new Vector3(6f, 2f, 6f));
            const float overhang = 0.145f;
            Place(new Vector3(0f, 2f + LipRestY(overhang, Vector3.up), overhang));
            for (int frame = 0; frame < 60 && _motor.ActualVelocity.z < 1.5f; frame++)
            {
                StepWithinHorizontalLimit(Vector2.zero);
            }

            Assert.That(_motor.ActualVelocity.z, Is.GreaterThanOrEqualTo(1.5f));
            Assert.That(_motor.Supported, Is.False);

            Quaternion tilt = Quaternion.Euler(degrees, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Vector3 planePoint = CapsuleBottom() - normal * (_motor.EffectiveContactRadius + 0.011f);
            deck.enabled = false;
            Slope(planePoint - _origin, tilt, 20f);
            Physics.SyncTransforms();
            Vector3 start = _hero.transform.position;
            Step(Vector2.zero, false, 1f / 30f);

            Assert.That(HorizontalDistance(start, _hero.transform.position), Is.LessThanOrEqualTo(0.0005f));
            AssertGroundedOnPlane(normal, 0, planePoint);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void ThirtyDegreeSlopeKeepsSurfaceSpeedAndContinuousSupport(float sign)
        {
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            Slope(Vector3.zero, tilt, 80f);
            Place(Vector3.up * RestOnPlane(tilt));
            Vector2 input = Vector2.up * sign;
            Drive(input, 12);
            for (int frame = 0; frame < 120; frame++)
            {
                Step(input);
                Vector3 actual = _motor.ActualVelocity;
                Assert.That(_motor.Supported, Is.True);
                Assert.That(actual.magnitude, Is.EqualTo(6f).Within(0.06f));
                Assert.That(new Vector2(actual.x, actual.z).magnitude, Is.EqualTo(5.196f).Within(0.08f));
                Assert.That(Mathf.Sign(actual.y), Is.EqualTo(sign));
            }

            Assert.That(_left, Is.Zero);
        }

        [TestCase(52f)]
        [TestCase(54f)]
        [TestCase(55f)]
        [TestCase(59f)]
        [TestCase(60f)]
        [TestCase(61f)]
        [TestCase(70f)]
        public void ApproachFromLevelGroundHonorsSlopeLimit(float degrees)
        {
            Box("Approach", new Vector3(0f, -0.5f, -10f), new Vector3(10f, 1f, 20f));
            Quaternion tilt = Quaternion.Euler(-degrees, 0f, 0f);
            Slope(tilt * Vector3.forward * 16f, tilt, 32f);
            Place(new Vector3(0f, _restY, -2f));
            Drive(Vector2.up, 36);
            float start = _hero.transform.position.y;
            Drive(Vector2.up, 60);
            float rise = _hero.transform.position.y - start;
            if (degrees == 52f)
            {
                Assert.That(rise, Is.EqualTo(6f * Mathf.Sin(52f * Mathf.Deg2Rad)).Within(0.06f));
                Assert.That(_motor.Supported, Is.True);
            }
            else
            {
                Assert.That(rise, Is.LessThanOrEqualTo(0.02f));
                Assert.That(_hero.Movement.PlanarVelocity.magnitude, Is.EqualTo(6f).Within(0.03f));
                Assert.That(_hero.transform.position.z - _origin.z, Is.GreaterThan(-1f), "角色应已到达坡脚。");
            }
        }

        [Test]
        public void SeventyDegreeSlideUsesItsDownslopeVerticalComponent()
        {
            Quaternion tilt = Quaternion.Euler(-70f, 0f, 0f);
            Slope(Vector3.zero, tilt, 90f);
            Place(Vector3.up * RestOnPlane(tilt));
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, tilt * Vector3.up).normalized;
            for (int frame = 0; frame < 60; frame++)
            {
                Step(Vector2.zero);
                AssertSlidingOnSteepPlane(down);
            }

            Assert.That(_hero.transform.position.y - _origin.y, Is.LessThan(-1f));
        }

        [TestCase(54f)]
        [TestCase(60f)]
        [TestCase(70f)]
        public void VerticalLandingOnSteepSlopeHandsOffToAnalyticSlide(float degrees)
        {
            const float dt = 1f / 30f;
            Quaternion tilt = Quaternion.Euler(-degrees, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Slope(Vector3.zero, tilt, 32f);
            Place(Vector3.up * (RestOnPlane(tilt) + 1.30f));
            Vector3 start = _hero.transform.position;
            int frames = 0;
            while (frames < 30 && NormalGap(normal, _origin) > _config.ContactEpsilon)
            {
                frames++;
                Step(Vector2.zero, false, dt);
                Assert.That(HorizontalDistance(start, _hero.transform.position), Is.LessThanOrEqualTo(0.0005f),
                    $"首次接触 {degrees}° 陡坡前后的水平推离，第 {frames} 帧");
            }

            Assert.That(Mathf.Abs(NormalGap(normal, _origin)), Is.LessThanOrEqualTo(_config.ContactEpsilon));
            Assert.That(_motor.Supported, Is.False);
            Assert.That(_motor.SlideSpeed, Is.Zero);
            Assert.That(_motor.VerticalSpeed, Is.EqualTo(-_config.Gravity * dt * frames).Within(0.01f));

            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal).normalized;
            float incoming = Mathf.Max(0f, Vector3.Dot(_motor.ActualVelocity, downhill));
            float acceleration = _config.Gravity * Mathf.Sqrt(1f - normal.y * normal.y);
            Step(Vector2.zero, false, dt);
            Assert.That(_motor.SlideSpeed, Is.EqualTo(incoming + acceleration * dt).Within(0.01f));
            Assert.That(_motor.VerticalSpeed, Is.EqualTo(_motor.SlideSpeed * downhill.y).Within(0.01f));
        }

        [Test]
        public void ThreeCentimetreDropIntoSteepContactSkinStartsSustainedSlide()
        {
            Quaternion tilt = Quaternion.Euler(-70f, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Slope(Vector3.zero, tilt, 32f);
            // 以该陡坡原生竖直落点为基准，起点在其上方 3 cm。
            float nativeRestY = _capsule.radius / normal.y + _config.SkinWidth - _capsule.radius;
            Place(Vector3.up * (nativeRestY + 0.03f));
            float gap = NormalGap(normal, _origin);
            Assert.That(gap, Is.GreaterThanOrEqualTo(-_config.SkinWidth).And.LessThan(-_config.ContactEpsilon));

            Vector3 start = _hero.transform.position;
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal).normalized;
            for (int frame = 0; frame < 30; frame++)
            {
                Step(Vector2.zero);
                AssertSlidingOnSteepPlane(downhill);
                Assert.That(_hero.transform.position.y, Is.LessThan(start.y));
            }

            Assert.That(Vector3.Dot(_hero.transform.position - start, downhill), Is.GreaterThan(1f));
        }

        [Test]
        public void HorizontalMotionInsideSteepContactSkinHandsOffToSlideWithoutLift()
        {
            Quaternion tilt = Quaternion.Euler(-70f, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Slope(Vector3.zero, tilt, 32f);
            Place(Vector3.up * (RestOnPlane(tilt) - 0.015f / normal.y));
            Assert.That(NormalGap(normal, _origin), Is.EqualTo(-0.015f).Within(0.0001f));

            Vector3 start = _hero.transform.position;
            var step = new MotionStep(Vector3.right * 3f, Vector3.right * 0.05f, Vector3.zero);
            _motor.Submit(in step);
            _motor.Tick(Dt);

            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal).normalized;
            AssertSlidingOnSteepPlane(downhill);
            Assert.That(_hero.transform.position.x - start.x, Is.EqualTo(0.05f).Within(0.001f));
            Assert.That(_hero.transform.position.y, Is.LessThan(start.y));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SteepContactDisablesNativeStepDuringParallelOrOutwardMove(bool parallel)
        {
            Quaternion tilt = Quaternion.Euler(-70f, 0f, 0f);
            Slope(Vector3.zero, tilt, 32f);
            Place(Vector3.up * RestOnPlane(tilt));
            ControllerContactRecorder contacts = _hero.gameObject.AddComponent<ControllerContactRecorder>();
            Vector3 direction = parallel ? Vector3.right : Vector3.back;
            var step = new MotionStep(direction * 1.5f, direction * 0.025f, Vector3.down * 0.30f);
            _motor.Submit(in step);
            _motor.Tick(Dt);

            Assert.That(contacts.HitCount, Is.GreaterThan(0));
            Assert.That(contacts.MaxStepOffset, Is.Zero);
        }

        [Test]
        public void WallSlidePreservesTangentAndCornerReleasesWithinQuarterSecond()
        {
            Floor();
            Box("Wall Z", new Vector3(0f, 2f, 2.25f), new Vector3(28f, 4f, 0.5f));
            Box("Wall X", new Vector3(6.25f, 2f, -4f), new Vector3(0.5f, 4f, 13f));
            Place(Vector3.up * _restY);
            Drive(Vector2.one, 43);
            Assert.That(_motor.ActualVelocity.x, Is.EqualTo(6f / Mathf.Sqrt(2f)).Within(0.08f));
            Assert.That(Mathf.Abs(_motor.ActualVelocity.z), Is.LessThanOrEqualTo(0.03f));
            Drive(Vector2.one, 65);
            Vector3 corner = _hero.transform.position;
            Drive(Vector2.one, 15);
            Assert.That(Vector3.Distance(corner, _hero.transform.position), Is.LessThanOrEqualTo(0.01f));
            Drive(-Vector2.one, 15);
            Assert.That(Vector3.Dot(_motor.ActualVelocity, new Vector3(-1f, 0f, -1f).normalized), Is.EqualTo(6f).Within(0.06f));
        }

        [TestCase(0.15f, true)]
        [TestCase(0.25f, false)]
        public void NativeStepRequiresAReachableWalkableTop(float height, bool shouldClimb)
        {
            Floor();
            Box("Step", new Vector3(0f, height * 0.5f, 8f), new Vector3(8f, height, 16f));
            Place(new Vector3(0f, _restY, -2f));
            float startY = _hero.transform.position.y;
            Drive(Vector2.up, 90);
            float rise = _hero.transform.position.y - startY;
            if (shouldClimb)
            {
                Assert.That(rise, Is.EqualTo(height).Within(0.01f));
                Assert.That(_motor.Supported, Is.True);
            }
            else
            {
                Assert.That(rise, Is.LessThanOrEqualTo(0.02f));
                Assert.That(_hero.transform.position.z - _origin.z, Is.InRange(-1f, 0f));
            }
        }

        [TestCase(0.25f, 45f, false)]
        [TestCase(0.25f, 45f, true)]
        [TestCase(0.25f, 72f, false)]
        [TestCase(0.25f, 72f, true)]
        [TestCase(0.15f, 45f, false)]
        [TestCase(0.15f, 45f, true)]
        public void DiagonalAndGrazingApproachesRespectStepHeight(float height, float angle, bool sprint)
        {
            Floor();
            Box("Step corner", new Vector3(0f, height * 0.5f, 8f), new Vector3(20f, height, 16f));
            float radians = angle * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            float entryX = angle == 45f ? -5f : -10f;
            Place(new Vector3(entryX - axis.x, _restY, -axis.y));
            Vector3 start = _hero.transform.position;
            float maxRise = 0f;
            float nearest = float.PositiveInfinity;
            for (int frame = 0; frame < 150; frame++)
            {
                Step(axis, sprint);
                Vector3 local = _hero.transform.position - _origin;
                Vector2 toStep = new Vector2(local.x - Mathf.Clamp(local.x, -10f, 10f), local.z - Mathf.Clamp(local.z, 0f, 16f));
                nearest = Mathf.Min(nearest, toStep.magnitude);
                maxRise = Mathf.Max(maxRise, _hero.transform.position.y - start.y);
            }

            Assert.That(nearest, Is.LessThanOrEqualTo(_capsule.radius + _config.SkinWidth + _config.ContactEpsilon));
            if (height > _config.StepOffset)
            {
                Assert.That(maxRise, Is.LessThanOrEqualTo(0.02f));
                Assert.That(_hero.Movement.PlanarVelocity.magnitude, Is.GreaterThan(2f));
            }
            else
            {
                Assert.That(_hero.transform.position.y - start.y, Is.EqualTo(height).Within(0.01f));
                Assert.That(_motor.Supported, Is.True);
            }
        }

        [TestCase(false, 0.08f)]
        [TestCase(true, 0.08f)]
        [TestCase(false, 2.5f)]
        [TestCase(true, 2.5f)]
        public void FlatApproachTo52DegreeRampRemainsSupportedWhenStopping(bool sprint, float releaseZ)
        {
            Box("Approach", new Vector3(0f, -0.5f, -10f), new Vector3(10f, 1f, 20f));
            Quaternion tilt = Quaternion.Euler(-52f, 0f, 0f);
            Slope(tilt * Vector3.forward * 16f, tilt, 32f);
            Place(new Vector3(0f, _restY, -2f));
            Vector3 normal = tilt * Vector3.up;
            for (int frame = 0; frame < 240 && _hero.transform.position.z - _origin.z < releaseZ; frame++)
            {
                Step(Vector2.up, sprint);
                Assert.That(_motor.Mode, Is.EqualTo(LocomotionMode.Grounded), $"上坡第 {frame} 帧");
                Assert.That(_motor.Supported && _motor.NearGround, Is.True, $"上坡第 {frame} 帧");
                Assert.That(_motor.VerticalSpeed, Is.Zero);
            }

            Assert.That(_hero.transform.position.z - _origin.z, Is.GreaterThanOrEqualTo(releaseZ));
            float speed = sprint ? _config.RunSpeed : _config.WalkSpeed;
            Assert.That(_motor.ActualVelocity.magnitude, Is.EqualTo(speed).Within(0.06f));
            AssertGroundedOnPlane(normal, 0);
            Vector3 stopped = Vector3.zero;
            for (int frame = 0; frame < 75; frame++)
            {
                if (frame == 15)
                {
                    stopped = _hero.transform.position;
                }

                Step(Vector2.zero, sprint);
                AssertGroundedOnPlane(normal, frame);
            }

            Assert.That(Vector3.Distance(_hero.transform.position, stopped), Is.LessThanOrEqualTo(0.001f));
            Assert.That(Vector3.Angle(_motor.GroundNormal, normal), Is.LessThanOrEqualTo(1f));
            Assert.That(_left, Is.Zero);
        }

        [Test]
        public void ObstructedRecoveryOn52DegreeRampStaysNearGroundUntilTheCeilingClears()
        {
            Quaternion tilt = Quaternion.Euler(-52f, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            Slope(Vector3.zero, tilt, 12f);
            float startY = RestOnPlane(tilt) - 0.06f;
            float underside = startY + _capsule.height + _config.SkinWidth + 0.008f;
            BoxCollider ceiling = Box("Low ceiling", Vector3.up * (underside + 0.2f), new Vector3(3f, 0.4f, 3f));
            Place(Vector3.up * startY);
            for (int frame = 0; frame < 60; frame++)
            {
                Step(Vector2.zero);
                float gap = NormalGap(normal, _origin);
                Assert.That(gap, Is.GreaterThanOrEqualTo(-_config.SkinWidth));
                Assert.That(gap, Is.LessThan(-_config.ContactEpsilon), $"第 {frame} 帧的顶棚须实际挡住解穿");
                Assert.That(_motor.Supported, Is.False);
                Assert.That(_motor.NearGround && !_motor.IsSourceFalling, Is.True);
                Assert.That(_motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
                Assert.That(_motor.VerticalSpeed, Is.Zero);
            }

            ceiling.enabled = false;
            Physics.SyncTransforms();
            Step(Vector2.zero);
            AssertGroundedOnPlane(normal, 60);
            Assert.That(_left, Is.Zero);
            Assert.That(_landed, Is.Zero);
        }

        [TestCase(0f)]
        [TestCase(45f)]
        public void ConsecutiveFifteenCentimetreStepsAllowClimbing(float degrees)
        {
            Floor();
            Box("First tread", new Vector3(0f, 0.075f, 0.14f), new Vector3(12f, 0.15f, 0.28f));
            Box("Second tread", new Vector3(0f, 0.15f, 0.42f), new Vector3(12f, 0.30f, 0.28f));
            float angle = degrees * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            Place(new Vector3(-2f, _restY, -1.5f));
            bool reachedFirst = false;
            for (int frame = 0; frame < 105 && _hero.transform.position.z - _origin.z < 0.31f; frame++)
            {
                Step(axis, false);
                Vector3 position = _hero.transform.position - _origin;
                reachedFirst |= _motor.Supported && Mathf.Abs(position.y - _restY - 0.15f) <= _config.ContactEpsilon;
            }

            Assert.That(reachedFirst, Is.True);
            SettleFromEdge();
            Assert.That(_hero.transform.position.z - _origin.z, Is.InRange(0.28f, 0.56f));
            Assert.That(_hero.transform.position.y - _origin.y, Is.EqualTo(_restY + 0.30f).Within(_config.ContactEpsilon));
            Assert.That(_motor.Supported, Is.True);
        }

        [Test]
        public void DiagonalCornerContactSlidesAlongTheTallStep()
        {
            Floor();
            Box("Tall square step", new Vector3(3f, 0.125f, 3f), new Vector3(6f, 0.25f, 6f));
            Place(new Vector3(-0.9f, _restY, -1.05f));
            float maxRise = DriveAgainstTallStep(Vector2.one, 90);
            Vector3 position = _hero.transform.position - _origin;
            Assert.That(Mathf.Max(position.x, position.z), Is.GreaterThan(1f), $"擦过外角后的坐标 {position:F4}");
            Assert.That(maxRise, Is.LessThanOrEqualTo(0.02f));
        }

        [Test]
        public void AxisAlignedGrazesOfTallBoxCornerKeepTheNativeStepDisabled(
            [Values(0f, 45f)] float degrees, [Values] bool alongX, [Values] bool touching)
        {
            Floor();
            Quaternion yaw = Quaternion.Euler(0f, degrees, 0f);
            Vector3 corner = new Vector3(12f, 0f, -21f);
            Box("Whitebox tall step", corner + yaw * new Vector3(2f, 0.125f, 2f), new Vector3(4f, 0.25f, 4f))
                .transform.localRotation = yaw;
            float approach = touching ? 0.215f : 0.25f;
            Vector3 offset = alongX ? new Vector3(-approach, _restY, -0.37f) : new Vector3(-0.37f, _restY, -approach);
            Place(corner + yaw * offset);
            Vector3 direction = yaw * (alongX ? Vector3.right : Vector3.forward);
            var step = new MotionStep(direction * 6f, direction * 0.10f, Vector3.zero);
            _motor.Submit(in step);
            _motor.Tick(Dt);

            Assert.That(_capsule.stepOffset, Is.Zero, "首次逼近外角时应关闭原生抬阶");
            Vector2 input = new Vector2(direction.x, direction.z);
            for (int frame = 0; frame < 60; frame++)
            {
                Assert.That(_hero.transform.position.y - _origin.y - _restY, Is.LessThanOrEqualTo(_config.ContactEpsilon));
                Step(input, false);
            }

            Assert.That(Vector3.Dot(_hero.transform.position - _origin - corner, direction), Is.GreaterThan(1f));
        }

        [TestCase(0f)]
        [TestCase(45f)]
        public void NonConvexMeshStepCannotBeClimbed(float degrees)
        {
            Floor();
            MeshStep();
            float angle = degrees * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            Place(new Vector3(-3f, _restY, -1.3f));
            Assert.That(DriveAgainstTallStep(axis, 120), Is.LessThanOrEqualTo(0.02f));
            Vector3 position = _hero.transform.position - _origin;
            Assert.That(position.z, Is.InRange(-0.6f, 0f));
            if (degrees > 0f)
            {
                Assert.That(position.x, Is.GreaterThan(-0.5f));
            }
        }

        [TestCase(45f, false, false)]
        [TestCase(45f, true, false)]
        [TestCase(72f, false, false)]
        [TestCase(72f, true, false)]
        [TestCase(72f, false, true)]
        [TestCase(72f, true, true)]
        public void RotatedTallStepKeepsItsTangentFromInitialContact(float angle, bool sprint, bool convexMesh)
        {
            Floor();
            Quaternion yaw = Quaternion.Euler(0f, 45f, 0f);
            Collider step = convexMesh ? MeshStep()
                : Box("Rotated tall step", yaw * new Vector3(0f, 0.125f, 8f), new Vector3(20f, 0.25f, 16f));
            if (step is MeshCollider mesh)
            {
                mesh.convex = true;
            }

            step.transform.localRotation = yaw;
            Place(yaw * new Vector3(-5f, _restY, -0.42f));
            float radians = angle * Mathf.Deg2Rad;
            Vector3 direction = yaw * new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
            Vector2 input = new Vector2(direction.x, direction.z);
            for (int frame = 0; frame < 90; frame++)
            {
                Step(input, sprint);
                Assert.That(_capsule.stepOffset, Is.Zero, $"贴面推进时第 {frame} 帧禁用台阶抬升");
                Assert.That(_hero.transform.position.y - _origin.y - _restY, Is.LessThanOrEqualTo(0.02f));
            }

            Vector3 end = Quaternion.Inverse(yaw) * (_hero.transform.position - _origin);
            Assert.That(end.x, Is.GreaterThan(-3f));
            Assert.That(end.z, Is.InRange(-0.6f, 0f));
        }

        [TestCase(0.25f, false, false)]
        [TestCase(0.25f, true, false)]
        [TestCase(0.35f, false, false)]
        [TestCase(0.35f, true, false)]
        [TestCase(0.25f, false, true)]
        [TestCase(0.25f, true, true)]
        [TestCase(0.35f, false, true)]
        [TestCase(0.35f, true, true)]
        public void TallStepRejectsMotionAfterSpawnOrLandingAtFortyTwoCentimetres(float height, bool diagonal, bool airborne)
        {
            Floor();
            Box("Tall step", new Vector3(0f, height * 0.5f, 4f), new Vector3(14f, height, 8f));
            Place(new Vector3(-2f, _restY + (airborne ? 0.6f : 0f), -0.42f));
            if (airborne)
            {
                SettleFromEdge();
                Assert.That(_motor.Supported, Is.True);
            }

            Vector2 input = diagonal ? Vector2.one : Vector2.up;
            Step(input, false);
            if (!airborne)
            {
                Assert.That(_capsule.stepOffset, Is.Zero);
            }

            for (int frame = 0; frame < 90; frame++)
            {
                Step(input, false);
                Assert.That(_hero.transform.position.y - _origin.y - _restY, Is.LessThanOrEqualTo(0.02f));
            }

            Vector3 end = _hero.transform.position - _origin;
            Assert.That(end.z, Is.InRange(-0.6f, 0f));
            if (diagonal)
            {
                Assert.That(end.x, Is.GreaterThan(-0.5f));
            }
        }

        [Test]
        public void PerpendicularWallsInOneMeshPreserveBothContactConstraints()
        {
            Floor();
            _stepMesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-4f, 0f, 0f), new Vector3(-4f, 4f, 0f), new Vector3(0f, 4f, 0f),
                    Vector3.zero, new Vector3(0f, 4f, -4f), new Vector3(0f, 0f, -4f)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5 }
            };
            Node("Intersecting walls", _world.transform).AddComponent<MeshCollider>().sharedMesh = _stepMesh;
            Place(new Vector3(-0.52f, _restY, -0.52f));
            Drive(Vector2.one, 30);
            Vector3 corner = _hero.transform.position;
            Drive(Vector2.one, 60);
            Assert.That(Vector3.Distance(_hero.transform.position, corner), Is.LessThanOrEqualTo(_config.ContactEpsilon));
            Drive(-Vector2.one, 20);
            Assert.That(Vector3.Dot(_motor.ActualVelocity, new Vector3(-1f, 0f, -1f).normalized), Is.EqualTo(6f).Within(0.06f));
        }

        [TestCase(1f, -0.005f, 0.02f, false)]
        [TestCase(1f, -0.005f, 0.02f, true)]
        [TestCase(1f, 0.077f, 0.08f, false)]
        [TestCase(1f, 0.077f, 0.08f, true)]
        [TestCase(0.25f, 0.077f, 0.08f, false)]
        [TestCase(0.30f, 0.077f, 0.08f, false)]
        public void SafeEdgeCanBeHeldOrWalkedBackFrom(float height, float startZ, float overhang, bool reverse)
        {
            Floor();
            Box("Safe edge", new Vector3(0f, height * 0.5f, -3f), new Vector3(6f, height, 6f));
            Place(new Vector3(0f, height + _restY, startZ));
            for (int frame = 0; frame < 20 && _hero.transform.position.z - _origin.z < overhang; frame++)
            {
                StepWithinHorizontalLimit(Vector2.up * 0.5f);
            }

            float stopZ = _hero.transform.position.z;
            Assert.That(stopZ - _origin.z, Is.InRange(overhang - 0.001f, overhang + 0.04f));
            for (int frame = 0; frame < 60; frame++)
            {
                StepWithinHorizontalLimit(reverse ? Vector2.down : Vector2.zero);
                Assert.That(_motor.Supported, Is.True, $"台沿第 {frame} 帧失去支撑，位置 {_hero.transform.position - _origin:F4}。");
                Assert.That(_hero.transform.position.y - _origin.y, Is.EqualTo(height + _restY).Within(_config.ContactEpsilon));
                Assert.That(_motor.VerticalSpeed, Is.Zero);
            }

            Assert.That(_left, Is.Zero);
            if (reverse)
            {
                Assert.That(stopZ - _hero.transform.position.z, Is.GreaterThan(1f));
            }
        }

        [TestCase(0.10f)]
        [TestCase(0.12f)]
        [TestCase(0.145f)]
        public void IdleAtTheLipOfAOneMetreDeckReleasesToTheFloor(float overhang)
        {
            Floor();
            Box("One metre deck", new Vector3(0f, 0.5f, -3f), new Vector3(6f, 1f, 6f));
            Place(new Vector3(0f, 1f + LipRestY(overhang, Vector3.up), overhang));
            Assert.That(NormalGap(Vector3.up, _origin + Vector3.up), Is.LessThan(-_config.ContactEpsilon));
            SettleFromEdge();
            AssertLandedWithFourWayControl();
        }

        [TestCase(0.10f)]
        [TestCase(0.14f)]
        public void IdleAtTheSideLipOfAThirtyDegreeRampReleasesToTheFloor(float overhang)
        {
            Floor();
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            Vector3 normal = tilt * Vector3.up;
            // 给沟底的四向行走留出头部净空。
            Vector3 rampCenter = Vector3.up * 4f;
            Slope(rampCenter, tilt, 12f);
            Place(new Vector3(5f + overhang, rampCenter.y + LipRestY(overhang, normal), 0f));
            Assert.That(NormalGap(normal, _origin + rampCenter), Is.LessThan(-_config.ContactEpsilon));
            SettleFromEdge();
            AssertLandedWithFourWayControl();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NarrowGapEdgesDoNotTrapOrOscillate(bool perpendicular)
        {
            Floor();
            Box("Near edge", new Vector3(-2f, 0.5f, 0f), new Vector3(4f, 1f, 8f));
            if (perpendicular)
            {
                Box("Perpendicular edge", new Vector3(2f, 0.5f, -2f), new Vector3(4f, 1f, 4f));
            }
            else
            {
                Box("Opposite edge", new Vector3(2.47f, 0.5f, -2f), new Vector3(3.06f, 1f, 6f));
            }

            Place(new Vector3(-0.5f, 1f + _restY, perpendicular ? -0.5f : 0.1f));
            Vector2 exit = perpendicular ? Vector2.one.normalized : new Vector2(0.6f, 0.8f);
            Vector3 furthest = _hero.transform.position;
            for (int frame = 0; frame < 155; frame++)
            {
                Vector2 input = frame < 33 ? exit * 0.5f : Vector2.zero;
                StepWithinHorizontalLimit(input);
                Vector3 position = _hero.transform.position;
                Assert.That(position.x, Is.GreaterThanOrEqualTo(furthest.x - _config.ContactEpsilon));
                if (perpendicular)
                {
                    Assert.That(position.z, Is.GreaterThanOrEqualTo(furthest.z - _config.ContactEpsilon));
                }

                furthest = Vector3.Max(furthest, position);
            }

            Assert.That(_hero.transform.position.y - _origin.y, Is.EqualTo(_restY).Within(_config.ContactEpsilon));
            Assert.That(_motor.Supported && !_motor.IsSourceFalling, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpposingTrenchLipsReleaseWithoutSidewaysOscillation(bool verticalEntry)
        {
            Floor();
            float halfWidth = verticalEntry ? 0.38f : 0.47f;
            Box("Left lip", new Vector3(-2f, 0.5f, -1f), new Vector3(4f, 1f, 4f));
            Box("Right lip", new Vector3(2f + 2f * halfWidth, 0.5f, -1f), new Vector3(4f, 1f, 4f));
            float startY = verticalEntry ? 1f + _restY + 0.35f : 1f + LipRestY(halfWidth, Vector3.up) + 0.004f;
            if (verticalEntry)
            {
                _hero.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            }

            Place(new Vector3(halfWidth, startY, 0.8f));
            for (int frame = 0; frame < 120; frame++)
            {
                float previousY = _hero.transform.position.y;
                StepWithinHorizontalLimit(!verticalEntry && frame < 12 ? Vector2.up : Vector2.zero);
                Vector3 position = _hero.transform.position - _origin;
                Assert.That(position.x, Is.EqualTo(halfWidth).Within(_config.ContactEpsilon));
                if (!_motor.Supported && Mathf.Abs(_hero.transform.position.y - previousY) <= 0.0001f)
                {
                    Assert.That(_motor.VerticalSpeed, Is.GreaterThanOrEqualTo(-_config.Gravity * Dt));
                }
            }

            Vector3 end = _hero.transform.position - _origin;
            Assert.That(end.y, Is.EqualTo(_restY).Within(_config.ContactEpsilon));
            Assert.That(end.z, Is.GreaterThan(0.9f), $"双侧受阻时沿沟前进的终点 {end:F4}。");
            Assert.That(_motor.Supported && !_motor.IsSourceFalling, Is.True);
            Drive(Vector2.up, 20);
            SettleFromEdge();
            AssertLandedWithFourWayControl();
        }

        [Test]
        public void SymmetricConvexRidgeSupportsCrossingAndIdleAtItsCenter()
        {
            Quaternion uphill = Quaternion.Euler(-30f, 0f, 0f);
            Quaternion downhill = Quaternion.Euler(30f, 0f, 0f);
            Slope(uphill * Vector3.back * 4f, uphill, 8f);
            Slope(downhill * Vector3.forward * 4f, downhill, 8f);
            Place(new Vector3(0f, RestOnPlane(uphill) - Mathf.Tan(30f * Mathf.Deg2Rad), -1f));
            for (int frame = 0; frame < 75; frame++)
            {
                Step(Vector2.up, false);
                Assert.That(_motor.Supported, Is.True, $"通过坡脊时第 {frame} 帧失去支撑。");
            }

            Assert.That(_hero.transform.position.z - _origin.z, Is.GreaterThan(1f));
            AssertSupportedAtRidgeCenter();
        }

        [Test]
        public void SymmetricConvexRidgeSupportsIdleOnNarrowFaces()
        {
            Quaternion uphill = Quaternion.Euler(-30f, 0f, 0f);
            Quaternion downhill = Quaternion.Euler(30f, 0f, 0f);
            Slope(uphill * Vector3.back * 0.03f, uphill, 0.06f);
            Slope(downhill * Vector3.forward * 0.03f, downhill, 0.06f);
            AssertSupportedAtRidgeCenter();
        }

        [TestCase(0.5f)]
        [TestCase(1f)]
        public void TrenchLipReleasesToOneMetreFloorAndRestoresFourWayControl(float magnitude)
        {
            Floor();
            Box("Near bank", new Vector3(0f, 0.5f, -3f), new Vector3(6f, 1f, 6f));
            Box("Far bank", new Vector3(0f, 0.5f, 4.2f), new Vector3(6f, 1f, 6f));
            Place(new Vector3(0f, 1f + _restY, -1.2f));
            for (int frame = 0; frame < 120; frame++)
            {
                StepWithinHorizontalLimit(Vector2.up * magnitude);
                if (_hero.transform.position.z > _origin.z + _capsule.radius - _config.SkinWidth)
                {
                    break;
                }
            }

            Assert.That(_hero.transform.position.z - _origin.z, Is.GreaterThan(0.3f));
            SettleFromEdge();
            AssertLandedWithFourWayControl();
        }

        [Test]
        public void LeavingTheSideOfAThirtyDegreeRampRestoresGroundControl()
        {
            Floor();
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            Slope(tilt * Vector3.forward * 16f, tilt, 32f);
            Place(new Vector3(0f, _restY, -2f));
            Drive(Vector2.up, 100);
            Assert.That(_hero.transform.position.y - _origin.y, Is.GreaterThan(2f));
            for (int frame = 0; frame < 240; frame++)
            {
                StepWithinHorizontalLimit(Vector2.right * 0.5f);
                if (_hero.transform.position.x - _origin.x >= 5f + _capsule.radius - _config.SkinWidth)
                {
                    break;
                }
            }

            Assert.That(_hero.transform.position.x - _origin.x, Is.GreaterThan(5.3f));
            SettleFromEdge();
            AssertLandedWithFourWayControl();
        }

        [TestCase(30, false)]
        [TestCase(60, false)]
        [TestCase(144, false)]
        [TestCase(60, true)]
        public void HeldForwardTraversesWhiteboxTrenchEntranceWithoutJitter(int rate, bool restartAtCrest)
        {
            Floor();
            Box("Entry platform", new Vector3(0f, 0.5f, 3f), new Vector3(6f, 1f, 6f));
            Box("Opposite platform", new Vector3(0f, 0.5f, 10.2f), new Vector3(6f, 1f, 6f));
            Quaternion tilt = Quaternion.Euler(-30f, 0f, 0f);
            BoxCollider ramp = Box("Entry ramp", Vector3.up - tilt * new Vector3(0f, 0.25f, 1f), new Vector3(6f, 0.5f, 2f));
            ramp.transform.localRotation = tilt;
            Place(new Vector3(-0.9f, _restY, -3f));
            float dt = 1f / rate;
            float furthest = -3f;
            bool reachedDeck = false;
            bool restarted = false;
            for (int frame = 0; frame < 8 * rate; frame++)
            {
                Step(Vector2.up, false, dt);
                Vector3 local = _hero.transform.position - _origin;
                if (restartAtCrest && !restarted && local.z > -0.6f)
                {
                    for (int idle = 0; idle < rate / 2; idle++)
                    {
                        Step(Vector2.zero, false, dt);
                    }

                    restarted = true;
                }

                Assert.That(local.z, Is.GreaterThanOrEqualTo(furthest - _config.ContactEpsilon),
                    $"按住前进时被推回，帧 {frame}，位置 {local:F4}，最远 z={furthest:F4}");
                furthest = Mathf.Max(furthest, local.z);
                if (local.z > -1.4f && local.z < 5.5f)
                {
                    Assert.That(_motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
                    Assert.That(_motor.Supported, Is.True, $"在连续坡面丢失支撑，帧 {frame}，位置 {local:F4}");
                }

                if (local.z >= 1f && local.z < 5.5f)
                {
                    reachedDeck = true;
                    Assert.That(local.y, Is.EqualTo(1f + _restY).Within(_config.ContactEpsilon));
                }
            }

            Assert.That(reachedDeck, Is.True, $"卡在入口，最远 z={furthest:F4}，位置 {_hero.transform.position - _origin:F4}");
            Assert.That(furthest, Is.GreaterThan(6f));
            Assert.That(_motor.Supported && !_motor.IsSourceFalling, Is.True);
            Assert.That(_hero.transform.position.y - _origin.y, Is.EqualTo(_restY).Within(_config.ContactEpsilon));
        }

        [TestCase(4, 0)]
        [TestCase(7, 1)]
        public void UngroundedGracePublishesOnlyPairedEpisodes(int unsupportedFrames, int episodes)
        {
            BoxCollider deck = Box("Retractable deck", Vector3.down * 0.5f, new Vector3(10f, 1f, 10f));
            Place(Vector3.up * _restY);
            Assert.That(_motor.Supported, Is.True);
            deck.enabled = false;
            for (int frame = 1; frame <= unsupportedFrames; frame++)
            {
                Step(Vector2.zero);
                Assert.That(_motor.NearGround, Is.False);
                Assert.That(_motor.IsSourceFalling, Is.EqualTo(frame >= 2));
                Assert.That(_left, Is.EqualTo(frame >= 6 ? 1 : 0));
                Assert.That(_landed, Is.Zero);
            }

            // 在当帧脚底处恢复实支撑，不传送角色，也不写 Motor 的状态。
            deck.transform.localPosition = Vector3.up * (_hero.transform.position.y - _origin.y - _restY - 0.5f);
            deck.enabled = true;
            Physics.SyncTransforms();
            Drive(Vector2.zero, 15);
            Assert.That(_motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
            Assert.That(_motor.IsSourceFalling, Is.False);
            Assert.That(_left, Is.EqualTo(episodes));
            Assert.That(_landed, Is.EqualTo(episodes));
        }

        [Test]
        public void NativeFreeFallMatchesHalfAndOneSecondIntegrals()
        {
            Place(Vector3.up * 30f);
            float start = _hero.transform.position.y;
            Drive(Vector2.zero, 30);
            Assert.That(_motor.VerticalSpeed, Is.EqualTo(-17f).Within(0.05f));
            Assert.That(_hero.transform.position.y - start, Is.EqualTo(-4.25f).Within(0.04f));
            Drive(Vector2.zero, 30);
            Assert.That(_motor.VerticalSpeed, Is.EqualTo(-25f).Within(0.05f));
        }

        [TestCase(2f)]
        [TestCase(7.5f)]
        [TestCase(8.75f)]
        [TestCase(10f)]
        [TestCase(12f)]
        public void WalkingOffAPlatformPublishesMeasuredDropAndSeverity(float height)
        {
            Floor();
            Box("Platform", new Vector3(0f, height * 0.5f, -4f), new Vector3(8f, height, 8f));
            Place(new Vector3(0f, height + _restY, -2f));
            Assert.That(_motor.Supported, Is.True);
            float confirmedY = float.NaN;
            for (int frame = 0; frame < 180 && _landed == 0; frame++)
            {
                bool falling = _motor.IsSourceFalling;
                Step(Vector2.up);
                if (!falling && _motor.IsSourceFalling)
                {
                    confirmedY = _hero.transform.position.y;
                }
            }

            Drive(Vector2.zero, 20);
            Assert.That(_left, Is.EqualTo(1));
            Assert.That(_landed, Is.EqualTo(1));
            Assert.That(_sample.GeometricDrop, Is.EqualTo(height).Within(0.10f));
            float drop = confirmedY - _landingY;
            Assert.That(_sample.SourceDrop, Is.EqualTo(drop).Within(0.02f));
            FallBand band = drop <= 7.5f ? FallBand.Safe : (drop < 10f ? FallBand.DamageRange : FallBand.Lethal);
            float severity = band == FallBand.Safe ? 0f : (band == FallBand.Lethal ? 1f : (drop - 7.5f) / 2.5f * 0.5f);
            Assert.That(_sample.Band, Is.EqualTo(band));
            Assert.That(_sample.RelativeSeverity, Is.EqualTo(severity).Within(0.0001f));
        }

        [Test]
        public void WallStopsTheSpeedTargetOnFirstStationaryFrame()
        {
            Floor();
            Box("Wall", new Vector3(0f, 2f, 2.25f), new Vector3(12f, 4f, 0.5f));
            Place(Vector3.up * _restY);
            Drive(Vector2.up, 12);
            Assert.That(_animation.SpeedTarget, Is.EqualTo(6f).Within(0.03f));
            bool stopped = false;
            for (int frame = 0; frame < 90; frame++)
            {
                Step(Vector2.up);
                if (_motor.ActualVelocity.sqrMagnitude <= 1e-8f)
                {
                    Assert.That(_animation.SpeedTarget, Is.LessThanOrEqualTo(0.03f));
                    Assert.That(_hero.Movement.PlanarVelocity.z, Is.EqualTo(6f).Within(0.03f));
                    stopped = true;
                    break;
                }
            }

            Assert.That(stopped, Is.True);
        }

        [Test]
        public void AnimatorToggleDoesNotMoveTheRootOverFiveSeconds()
        {
            Floor();
            float enabledDistance = CruiseWithAnimator(true);
            float disabledDistance = CruiseWithAnimator(false);
            Assert.That(Mathf.Abs(enabledDistance - disabledDistance), Is.LessThanOrEqualTo(0.01f));
            Assert.That(enabledDistance, Is.EqualTo(30f).Within(0.05f));
        }

        internal static Vector3 FreeRegion()
        {
            // Motor 使用默认物理世界；为独立测试场景分配一块与已加载碰撞体无交集的空间。
            for (int slot = 0; slot < 64; slot++)
            {
                Vector3 center = new Vector3(256f + 160f * slot, 128f, 256f);
                if (!Physics.CheckBox(center, Vector3.one * 60f, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                {
                    return center;
                }
            }

            throw new InvalidOperationException("测试场景找不到空闲的物理空间。");
        }

        private void AssertSlidingOnSteepPlane(Vector3 downhill)
        {
            Assert.That(_motor.Supported, Is.False);
            Assert.That(_motor.GroundNormal, Is.EqualTo(Vector3.up));
            Assert.That(_motor.SlideSpeed, Is.GreaterThan(0f));
            Assert.That(_motor.VerticalSpeed, Is.EqualTo(_motor.SlideSpeed * downhill.y).Within(0.01f));
            Assert.That(_capsule.stepOffset, Is.Zero);
        }

        private void AssertGroundedOnPlane(Vector3 normal, int frame, Vector3? planePoint = null)
        {
            float gap = NormalGap(normal, planePoint ?? _origin);
            string state = $"帧 {frame}，余隙 {gap:F5} m，位置 {_hero.transform.position - _origin:F4}，垂速 {_motor.VerticalSpeed:F4}";
            Assert.That(_motor.Mode, Is.EqualTo(LocomotionMode.Grounded), state);
            Assert.That(_motor.Supported && _motor.NearGround, Is.True, state);
            Assert.That(_motor.VerticalSpeed, Is.Zero, state);
            Assert.That(Mathf.Abs(gap), Is.LessThanOrEqualTo(0.01f), state);
        }

        private float NormalGap(Vector3 normal, Vector3 planePoint)
        {
            return Vector3.Dot(CapsuleBottom() - planePoint, normal) - _motor.EffectiveContactRadius;
        }

        private Vector3 CapsuleBottom()
        {
            return _capsule.transform.TransformPoint(_capsule.center)
                - Vector3.up * (_capsule.height * 0.5f - _capsule.radius);
        }

        private static float HorizontalDistance(Vector3 start, Vector3 end)
        {
            Vector3 displacement = end - start;
            return new Vector2(displacement.x, displacement.z).magnitude;
        }

        private float LipRestY(float overhang, Vector3 normal)
        {
            float radius = _motor.EffectiveContactRadius;
            return Mathf.Sqrt(radius * radius - overhang * overhang) / normal.y - _capsule.radius;
        }

        private void AssertSupportedAtRidgeCenter()
        {
            Place(Vector3.up * _restY);
            for (int frame = 0; frame < 60; frame++)
            {
                Step(Vector2.zero, false);
                AssertGroundedOnPlane(Vector3.up, frame);
            }
        }

        private float DriveAgainstTallStep(Vector2 axis, int frames)
        {
            float startY = _hero.transform.position.y;
            float maxRise = 0f;
            for (int frame = 0; frame < frames; frame++)
            {
                Step(axis, false);
                maxRise = Mathf.Max(maxRise, _hero.transform.position.y - startY);
            }

            return maxRise;
        }

        private void StepWithinHorizontalLimit(Vector2 axis)
        {
            Vector3 previous = _hero.transform.position;
            Step(axis, false);
            Vector3 delta = _hero.transform.position - previous;
            Vector2 horizontal = new Vector2(delta.x, delta.z);
            Assert.That(horizontal.magnitude, Is.LessThanOrEqualTo(_config.RunSpeed * Dt + _config.ContactEpsilon),
                $"水平单帧步移 {horizontal.magnitude:F4} m，位置 {_hero.transform.position - _origin:F4}");
        }

        private void SettleFromEdge()
        {
            for (int frame = 0; frame < 120; frame++)
            {
                StepWithinHorizontalLimit(Vector2.zero);
            }
        }

        private void AssertLandedWithFourWayControl()
        {
            Vector3 position = _hero.transform.position - _origin;
            Assert.That(position.y, Is.EqualTo(_restY).Within(_config.ContactEpsilon), $"终点 {position:F4}，垂速 {_motor.VerticalSpeed:F4}");
            Assert.That(_motor.Supported && !_motor.IsSourceFalling, Is.True);
            AssertDirectionMoves(Vector2.up);
            AssertDirectionMoves(Vector2.down);
            AssertDirectionMoves(Vector2.left);
            AssertDirectionMoves(Vector2.right);
        }

        private void AssertDirectionMoves(Vector2 axis)
        {
            Drive(Vector2.zero, 16);
            Vector3 start = _hero.transform.position;
            Drive(axis, 12);
            Vector3 delta = _hero.transform.position - start;
            Assert.That(Vector2.Dot(axis, new Vector2(delta.x, delta.z)), Is.GreaterThan(0.04f), $"落地后方向 {axis} 无法移动。");
        }

        private float CruiseWithAnimator(bool animatorEnabled)
        {
            _animator.enabled = animatorEnabled;
            Place(Vector3.up * _restY);
            Assert.That(_animator.applyRootMotion, Is.False);
            Drive(Vector2.up, 12);
            Vector3 start = _hero.transform.position;
            Drive(Vector2.up, 300);
            return Vector3.Distance(start, _hero.transform.position);
        }

        private void BuildRig()
        {
            GameObject view = Node("Camera", _world.transform);
            view.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);
            view.AddComponent<Camera>();
            _camera = view.AddComponent<CameraController>();
            GameObject actor = Node("Hero", _world.transform);
            actor.SetActive(false);
            actor.transform.localPosition = new Vector3(-32f, 2f, 0f);
            _capsule = actor.AddComponent<CharacterController>();
            _hero = actor.AddComponent<Character>();
            _hero.UseInternalUpdate = false;
            _input = actor.AddComponent<PlayerInputComponent>();
            PlayerController player = actor.AddComponent<PlayerController>();
            CharacterMovementComponent movement = actor.AddComponent<CharacterMovementComponent>();
            actor.AddComponent<CharacterRotationComponent>();
            _motor = actor.AddComponent<CharacterMotorComponent>();
            GameObject model = Node("Model", actor.transform);
            _animator = model.AddComponent<Animator>();
            _animation = model.AddComponent<CharacterAnimationComponent>();
            _actions = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap map = _actions.AddActionMap("Player");
            map.AddAction("Move", InputActionType.Value, "<Gamepad>/leftStick");
            map.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            map.AddAction("Crouch", InputActionType.Button, "<Keyboard>/c");
            string bindings = JsonUtility.ToJson(new RigBindings(_config, _camera, _actions));
            JsonUtility.FromJsonOverwrite(bindings, movement);
            JsonUtility.FromJsonOverwrite(bindings, player);
            JsonUtility.FromJsonOverwrite(bindings, _input);
            actor.SetActive(true);
            _camera.BindTarget(actor.transform);
            _clip = new AnimationClip();
            _graph = PlayableGraph.Create("Hero animation sample");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            AnimationPlayableOutput output = AnimationPlayableOutput.Create(_graph, "Model", _animator);
            output.SetSourcePlayable(AnimationClipPlayable.Create(_graph, _clip));
            _graph.Play();
        }

        private GameObject Node(string name, Transform parent)
        {
            var obj = new GameObject(name);
            SceneManager.MoveGameObjectToScene(obj, _scene);
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private BoxCollider Box(string name, Vector3 center, Vector3 size)
        {
            GameObject obj = Node(name, _world.transform);
            obj.transform.localPosition = center;
            BoxCollider collider = obj.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }

        private void Floor()
        {
            Box("Level floor", new Vector3(0f, -0.5f, 0f), new Vector3(48f, 1f, 100f));
        }

        private MeshCollider MeshStep()
        {
            _stepMesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-7f, 0f, 0f), new Vector3(7f, 0f, 0f),
                    new Vector3(7f, 0f, 3f), new Vector3(4f, 0f, 3f),
                    new Vector3(4f, 0f, 8f), new Vector3(-7f, 0f, 8f),
                    new Vector3(-7f, 0.25f, 0f), new Vector3(7f, 0.25f, 0f),
                    new Vector3(7f, 0.25f, 3f), new Vector3(4f, 0.25f, 3f),
                    new Vector3(4f, 0.25f, 8f), new Vector3(-7f, 0.25f, 8f)
                },
                triangles = new[]
                {
                    0, 6, 7, 0, 7, 1, 1, 7, 8, 1, 8, 2, 2, 8, 9, 2, 9, 3,
                    3, 9, 10, 3, 10, 4, 4, 10, 11, 4, 11, 5, 5, 11, 6, 5, 6, 0,
                    6, 9, 8, 6, 8, 7, 6, 11, 10, 6, 10, 9,
                    0, 2, 3, 0, 1, 2, 0, 4, 5, 0, 3, 4
                }
            };
            MeshCollider collider = Node("Non-convex mesh step", _world.transform).AddComponent<MeshCollider>();
            collider.convex = false;
            collider.sharedMesh = _stepMesh;
            return collider;
        }

        private void Slope(Vector3 topCenter, Quaternion tilt, float length)
        {
            BoxCollider box = Box("Slope", topCenter - tilt * Vector3.up * 0.25f, new Vector3(10f, 0.5f, length));
            box.transform.localRotation = tilt;
        }

        private float RestOnPlane(Quaternion tilt)
        {
            return _motor.EffectiveContactRadius / (tilt * Vector3.up).y - _capsule.radius;
        }

        private void Place(Vector3 localPosition)
        {
            Physics.SyncTransforms();
            _motor.Teleport(_origin + localPosition);
            _hero.ResetCharacter();
        }

        private void Drive(Vector2 axis, int frames)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                Step(axis);
            }
        }

        private void Step(Vector2 axis, bool sprint = true, float dt = Dt)
        {
            _input.InjectSnapshot(axis, sprint, false);
            float simDt = _hero.AdvanceLocalTime(dt);
            _hero.TickControlAndAction(dt, simDt);
            _hero.TickLocomotionAndResources(simDt);
            _hero.TickPresentation(simDt, 1f);
            if (_animator.enabled)
            {
                _graph.Evaluate(simDt);
            }
        }

        private void OnLeftGround()
        {
            _left++;
        }

        private void OnLanded(LandingSample sample)
        {
            _landed++;
            _sample = sample;
            _landingY = _hero.transform.position.y;
        }

        private sealed class ControllerContactRecorder : MonoBehaviour
        {
            public int HitCount { get; private set; }

            public float MaxStepOffset { get; private set; }

            private void OnControllerColliderHit(ControllerColliderHit hit)
            {
                HitCount++;
                MaxStepOffset = Mathf.Max(MaxStepOffset, hit.controller.stepOffset);
            }
        }

        [Serializable]
        private sealed class RigBindings
        {
            [SerializeField] private MovementConfig _config;

            [SerializeField] private CameraController _camera;

            [SerializeField] private InputActionAsset _actions;

            internal RigBindings(MovementConfig config, CameraController camera, InputActionAsset actions)
            {
                _config = config;
                _camera = camera;
                _actions = actions;
            }
        }
    }
}
