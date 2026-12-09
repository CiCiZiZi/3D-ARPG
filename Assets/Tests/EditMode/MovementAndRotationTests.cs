using System;
using UnityEngine;
using UnityEditor;
using NUnit.Framework;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;

namespace Game.Tests.EditMode
{
    public sealed class MovementAndRotationTests
    {
        private const float Dt = 1f / 60f;

        private GameObject _root;

        private Character _character;

        private CharacterMovementComponent _movement;

        private CharacterRotationComponent _rotation;

        private MovementConfig _config;

        private StepRecorder _recorder;

        private CharacterMotorComponent _motor;

        private GameObject _floor;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<MovementConfig>();
            _floor = new GameObject("Movement test support");
            BoxCollider floor = _floor.AddComponent<BoxCollider>();
            floor.size = new Vector3(400f, 1f, 400f);
            floor.center = Vector3.down * (0.5f + _config.SkinWidth);
            Physics.SyncTransforms();
            _root = new GameObject("Movement math");
            _root.SetActive(false);
            _movement = _root.AddComponent<CharacterMovementComponent>();
            _rotation = _root.AddComponent<CharacterRotationComponent>();
            _motor = _root.AddComponent<CharacterMotorComponent>();
            _recorder = _root.AddComponent<StepRecorder>();
            _character = _root.AddComponent<Character>();
            _character.UseInternalUpdate = false;
            using (var serialized = new SerializedObject(_movement))
            {
                serialized.FindProperty("_config").objectReferenceValue = _config;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            _root.SetActive(true);
            if (!_movement.IsInitialized)
            {
                _character.InitializeComponents();
            }
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_floor);
            UnityEngine.Object.DestroyImmediate(_root);
            UnityEngine.Object.DestroyImmediate(_config);
        }

        [TestCase(0, Gait.Idle, 0f)]
        [TestCase(6553, Gait.Idle, 0f)]
        [TestCase(6554, Gait.SlowWalk, 2f)]
        [TestCase(42596, Gait.SlowWalk, 2f)]
        [TestCase(42597, Gait.Walk, 2.5f)]
        public void GaitThresholdsUseStrictComparisons(int radiusUnits, Gait gait, float expectedSpeed)
        {
            float magnitude = radiusUnits / 65536f;
            for (int frame = 0; frame < 120; frame++)
            {
                Step(Vector3.forward, magnitude);
            }

            Assert.That(_movement.Gait, Is.EqualTo(gait));
            AssertVector(_motor.LastSubmittedStep.PlanarVelocity, Vector3.forward * expectedSpeed);
        }

        [Test]
        public void SprintClearsStealthOnItsFirstPermittedFrame()
        {
            Step(Vector3.forward, 1f, dt: 1f);
            Assert.That(_movement.PlanarVelocity.z, Is.EqualTo(2.5f));
            Step(Vector3.forward, 1f, stealth: true, dt: 1f);
            Assert.That(_movement.PlanarVelocity.z, Is.EqualTo(2.5f * (45875f / 65536f)));
            Assert.That(_movement.IsStealth, Is.True);

            Step(Vector3.forward, 1f, sprint: true, stealth: true);
            Assert.That(_movement.IsStealth, Is.False);
            Assert.That(_movement.Gait, Is.EqualTo(Gait.Run));
            Step(Vector3.forward, 1f, sprint: true, dt: 1f);
            Assert.That(_movement.PlanarVelocity.z, Is.EqualTo(6f));

            Step(Vector3.forward, 0.5f, sprint: true, stealth: true, dt: 1f);
            Assert.That(_movement.Gait, Is.EqualTo(Gait.SlowWalk));
            Assert.That(_movement.PlanarVelocity.z, Is.EqualTo(2f * (45875f / 65536f)));
        }

        [Test]
        public void EightSamplesRampFromRestAndReleaseStopsOnTheNinthFrame()
        {
            for (int frame = 1; frame <= 8; frame++)
            {
                Step(Vector3.forward, 1f, sprint: true);
                Assert.That(_movement.MeanDesiredVelocity.z, Is.EqualTo(frame * 0.75f).Within(0.00001f));
                Assert.That(_movement.PlanarVelocity.z, Is.EqualTo(frame * 0.75f).Within(0.00001f));
            }

            float distance = 0f;
            for (int frame = 1; frame <= 9; frame++)
            {
                MotionStep step = Step(Vector3.zero, 0f);
                float mean = Mathf.Max(0f, 6f - frame * 0.75f);
                float expected = frame == 8 ? 1f / 12f : mean;
                Assert.That(_movement.MeanDesiredVelocity.z, Is.EqualTo(mean).Within(0.00001f));
                Assert.That(step.PlanarVelocity.z, Is.EqualTo(expected).Within(0.00001f));
                Assert.That(step.PlanarVelocity.z, Is.GreaterThanOrEqualTo(0f));
                distance += step.PlanarDisplacement.z;
            }

            Assert.That(distance, Is.EqualTo(0.40139f).Within(0.00001f));
            float drift = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                drift += Step(Vector3.zero, 0f).PlanarDisplacement.magnitude;
            }

            Assert.That(drift, Is.LessThan(0.005f));
        }

        [TestCase(true, 1.05719f, 0.94281f)]
        [TestCase(false, 0f, 2f)]
        public void AccelerationBranchesResolvePerpendicularTargets(bool use2D, float x, float z)
        {
            SetFlag("_useInputAveraging", false);
            SetFlag("_use2DAcceleration", use2D);
            Step(Vector3.right, 0.5f, dt: 1f);
            MotionStep step = Step(Vector3.forward, 0.5f);
            AssertVector(step.PlanarVelocity, new Vector3(x, 0f, z), 0.002f);
            AssertVector(step.PlanarDisplacement, (Vector3.right * 2f + step.PlanarVelocity) * (Dt * 0.5f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MovingDownshiftUsesEightyAndZeroCapBrakesAtForty(bool use2D)
        {
            SetFlag("_useInputAveraging", false);
            SetFlag("_use2DAcceleration", use2D);
            Step(Vector3.forward, 1f, sprint: true, dt: 1f);
            Assert.That(Step(Vector3.forward, 1f).PlanarVelocity.z, Is.EqualTo(6f - 80f * Dt).Within(0.00001f));
            Begin(Vector3.forward, 1f, sprint: true);
            _movement.LimitSpeedThisFrame(0f);
            Assert.That(Finish().PlanarVelocity.z, Is.EqualTo(6f - 120f * Dt).Within(0.00001f));
        }

        [Test]
        public void DirectionDampingUsesTheRadianSpringAndAngularSpeedClamp()
        {
            SetFlag("_useInputAveraging", false);
            SetFlag("_useDirectionSmoothing", true);
            MotionStep step = Step(Vector3.right, 1f, sprint: true);
            AssertVector(step.PlanarVelocity, new Vector3(0.01666486f, 0f, 1.33322919f));

            _root.transform.rotation = Quaternion.identity;
            _character.ResetCharacter();
            using (var serialized = new SerializedObject(_config))
            {
                serialized.FindProperty("_directionSmoothMaxRadSpeed").floatValue = 0.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            step = Step(Vector3.right, 1f, sprint: true);
            Assert.That(Mathf.Atan2(step.PlanarVelocity.x, step.PlanarVelocity.z), Is.EqualTo(0.0009946365f).Within(0.000001f));
        }

        [TestCase(119f, true, TurnMatch.Side.None)]
        [TestCase(121f, true, TurnMatch.Side.Right)]
        [TestCase(-121f, true, TurnMatch.Side.Left)]
        [TestCase(180f, true, TurnMatch.Side.Left)]
        [TestCase(180f, false, TurnMatch.Side.None)]
        public void TurnThresholdUsesRawIntentAndStartsOnce(float angle, bool sprint, TurnMatch.Side expected)
        {
            Step(Vector3.forward, 1f, sprint, dt: 1f);
            Vector3 direction = angle == 180f ? Vector3.back : Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Step(direction, 1f, sprint);
            Assert.That(_movement.TurnMatch.StartedSide, Is.EqualTo(expected));
            for (int frame = 0; frame < 60; frame++)
            {
                float previousYaw = _rotation.YawDegrees;
                Step(direction, 1f, sprint);
                Assert.That(_movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.None));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(previousYaw, _rotation.YawDegrees)), Is.LessThanOrEqualTo(720f * Dt + 0.1f));
            }

            Assert.That(Mathf.Abs(Mathf.DeltaAngle(angle, _rotation.YawDegrees)), Is.LessThanOrEqualTo(1f));
            if (sprint && angle == 180f)
            {
                Step(Vector3.forward, 1f, sprint: true);
                Assert.That(_movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.Left));
            }
        }

        [Test]
        public void GenericTurnSelectsFirstEnabledRuleAtInclusiveSpeedAndAngleEdges()
        {
            using (var serialized = new SerializedObject(_config))
            {
                SerializedProperty rules = serialized.FindProperty("_genericTurns");
                rules.arraySize = 3;
                for (int index = 0; index < rules.arraySize; index++)
                {
                    SerializedProperty rule = rules.GetArrayElementAtIndex(index);
                    rule.FindPropertyRelative("_enabled").boolValue = index != 0;
                    rule.FindPropertyRelative("_angleFrom").floatValue = 0f;
                    rule.FindPropertyRelative("_angleTo").floatValue = -90f;
                    rule.FindPropertyRelative("_speedFrom").floatValue = 6f;
                    rule.FindPropertyRelative("_speedTo").floatValue = 6f;
                    rule.FindPropertyRelative("_id").stringValue = index.ToString();
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            Step(Vector3.forward, 1f, sprint: true, dt: 1f);
            Step(Vector3.right, 1f);
            Assert.That(_movement.TurnMatch.Speed, Is.EqualTo(TurnMatch.SpeedBand.Jog));
            Assert.That(_movement.TurnMatch.GenericRule.HasValue, Is.True);
            Assert.That(_movement.TurnMatch.GenericRule.Value.Id, Is.EqualTo("1"));
        }

        [TestCase(0.74f, 0f)]
        [TestCase(0.75f, 12f)]
        public void BodyTurnTestsUnnormalizedSpeedAndLimitsYaw(float speed, float yaw)
        {
            SetFlag("_useInputAveraging", false);
            Begin(Vector3.right, 1f);
            _movement.LimitSpeedThisFrame(speed);
            Finish();
            Assert.That(_rotation.YawDegrees, Is.EqualTo(yaw).Within(0.00001f));
        }

        [Test]
        public void ExplicitFacingRespectsTurnBlockAndMinimumAngularStep()
        {
            Begin(Vector3.zero, 0f);
            _movement.SetFacingThisFrame(Vector3.right);
            _rotation.BlockTurnThisFrame();
            Finish();
            Assert.That(_rotation.YawDegrees, Is.Zero);

            _rotation.BeginFrameIntent();
            float minimumDt = (65f / 65536f) / (720f * Mathf.Deg2Rad);
            _rotation.Tick(minimumDt * 0.999f);
            Assert.That(_rotation.YawDegrees, Is.Zero);
            _rotation.Tick(minimumDt * 1.001f);
            Assert.That(_rotation.YawDegrees, Is.EqualTo(minimumDt * 1.001f * 720f).Within(0.000001f));
        }

        [Test]
        public void SourceFallingPrioritizesDragFreezesYawAndKeepsSampling()
        {
            Step(Vector3.forward, 1f, sprint: true, dt: 1f);
            _motor.IsSourceFalling = true;
            Begin(Vector3.back, 1f, sprint: true);
            _movement.SetFacingThisFrame(Vector3.right);
            _movement.LimitSpeedThisFrame(0f);
            MotionStep step = Finish();
            AssertVector(step.PlanarVelocity, Vector3.forward * (6f - 40f * Dt));
            AssertVector(_movement.MeanDesiredVelocity, Vector3.forward * 4.5f);
            Assert.That(_rotation.YawDegrees, Is.Zero);
            Assert.That(_movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.None));
        }

        [Test]
        public void AirDecelerationIsLinearBetweenEveryPairOfKeys()
        {
            Vector2[] keys = _config.AirDecelerationKeys;
            Assert.That(CharacterMovementComponent.EvaluateAirDeceleration(keys, 36f), Is.EqualTo(1f));
            for (int index = 1; index < keys.Length; index++)
            {
                Vector2 left = keys[index - 1];
                Vector2 right = keys[index];
                float x = left.x + (right.x - left.x) * 0.25f;
                float expected = left.y + (right.y - left.y) * 0.25f;
                Assert.That(CharacterMovementComponent.EvaluateAirDeceleration(keys, x), Is.EqualTo(expected).Within(0.00001f));
                Assert.That(CharacterMovementComponent.EvaluateAirDeceleration(keys, right.x), Is.EqualTo(right.y).Within(0.00001f));
            }

            Assert.That(CharacterMovementComponent.EvaluateAirDeceleration(keys, 1200f), Is.EqualTo(2656907f / 65536f));
            Assert.That(CharacterMovementComponent.EvaluateAirDeceleration(Array.Empty<Vector2>(), 36f), Is.Zero);
        }

        [Test]
        public void FiveSecondCruiseAndStoppingDistancesAgreeAcrossFrameRates()
        {
            int[] rates =
            {
                30, 60, 144
            };
            float[] expected =
            {
                0.40556f, 0.40139f, 0.40017f
            };
            float shortest = float.PositiveInfinity;
            float longest = 0f;
            for (int index = 0; index < rates.Length; index++)
            {
                _motor.Teleport(Vector3.zero);
                _character.ResetCharacter();
                int rate = rates[index];
                float dt = 1f / rate;
                Step(Vector3.forward, 1f, sprint: true, dt: 1f);
                double cruise = 0d;
                for (int frame = 0; frame < 5 * rate; frame++)
                {
                    cruise += Step(Vector3.forward, 1f, sprint: true, dt: dt).PlanarDisplacement.z;
                }

                float stop = 0f;
                for (int frame = 0; frame < rate; frame++)
                {
                    stop += Step(Vector3.zero, 0f, dt: dt).PlanarDisplacement.z;
                }

                Assert.That(cruise, Is.EqualTo(30d).Within(0.05d));
                Assert.That(stop, Is.EqualTo(expected[index]).Within(0.00002f));
                shortest = Mathf.Min(shortest, stop);
                longest = Mathf.Max(longest, stop);
            }

            Assert.That(longest - shortest, Is.LessThanOrEqualTo(0.025f));
        }

        [Test]
        public void UnevenStepsKeepExactOverlapAfterEvictingSeveralSegments()
        {
            float window = _config.InputWindowSeconds;
            Step(Vector3.right, 1f, sprint: true, dt: window / 8f);
            Step(Vector3.left, 1f, sprint: true, dt: window / 8f);
            Step(Vector3.forward, 1f, sprint: true, dt: window / 2f);
            Step(Vector3.back, 1f, sprint: true, dt: window * 0.75f);
            AssertVector(_movement.MeanDesiredVelocity, Vector3.back * 3f);
        }

        [Test]
        public void MinCapAndExtraDisplacementsLastForOneFrame()
        {
            Begin(Vector3.forward, 1f, sprint: true);
            _movement.LimitSpeedThisFrame(2f);
            _movement.LimitSpeedThisFrame(1f);
            _movement.LimitSpeedThisFrame(-1f);
            _movement.LimitSpeedThisFrame(3f);
            _movement.AddDisplacementThisFrame(Vector3.right * 0.04f);
            _movement.AddDisplacementThisFrame(Vector3.right * 0.06f);
            MotionStep first = Finish(1f);
            AssertVector(first.PlanarVelocity, Vector3.forward);
            AssertVector(first.ExtraDisplacement, Vector3.right * 0.10f);
            MotionStep second = Step(Vector3.forward, 1f, sprint: true);
            Assert.That(second.PlanarVelocity.z, Is.EqualTo(1f + 80f * Dt).Within(0.00001f));
            AssertVector(second.ExtraDisplacement, Vector3.zero);
        }

        [Test]
        public void BlockedFrameSamplesZeroSuppressesTravelAndStillFacesInput()
        {
            Step(Vector3.forward, 1f, sprint: true, dt: 1f);
            Begin(Vector3.right, 1f, sprint: true);
            _movement.BlockMoveThisFrame();
            _movement.AddDisplacementThisFrame(Vector3.up);
            MotionStep step = Finish();
            AssertVector(_movement.MeanDesiredVelocity, Vector3.forward * 5.25f);
            AssertVector(step.PlanarVelocity, Vector3.forward * (6f - 40f * Dt));
            AssertVector(step.PlanarDisplacement, Vector3.zero);
            AssertVector(step.ExtraDisplacement, Vector3.up);
            Assert.That(_rotation.YawDegrees, Is.EqualTo(12f).Within(0.00001f));
            AssertVector(Finish().ExtraDisplacement, Vector3.zero);
        }

        [Test]
        public void PersistentMultipliersComposeOverwriteRemoveAndReset()
        {
            _movement.SetSpeedMultiplier(3, 0.5f);
            _movement.SetSpeedMultiplier(8, 0.25f);
            Assert.That(Step(Vector3.forward, 1f, true, dt: 1f).PlanarVelocity.z, Is.EqualTo(0.75f));
            _movement.SetSpeedMultiplier(3, 2f);
            Assert.That(Step(Vector3.forward, 1f, true, dt: 1f).PlanarVelocity.z, Is.EqualTo(3f));
            _movement.SetSpeedMultiplier(8, 0f);
            Assert.That(Step(Vector3.forward, 1f, true, dt: 1f).PlanarVelocity.z, Is.Zero);
            _movement.RemoveSpeedMultiplier(8);
            Assert.That(Step(Vector3.forward, 1f, true, dt: 1f).PlanarVelocity.z, Is.EqualTo(12f));
            _character.ResetCharacter();
            Assert.That(Step(Vector3.forward, 1f, true, dt: 1f).PlanarVelocity.z, Is.EqualTo(6f));
        }

        [Test]
        public void HitstopConsumesRawTimeWithoutSubmittingOrCarryingFrozenDisplacement()
        {
            Step(Vector3.forward, 1f, sprint: true);
            int count = _motor.SubmissionCount;
            Vector3 velocity = _movement.PlanarVelocity;
            Vector3 mean = _movement.MeanDesiredVelocity;
            _character.TriggerHitstop(2f * Dt);
            float frozen = _character.AdvanceLocalTime(Dt);
            _character.TickControlAndAction(Dt, frozen);
            _movement.SetMoveIntent(Vector3.right, 1f, true, false);
            _movement.SetFacingThisFrame(Vector3.right);
            _movement.AddDisplacementThisFrame(Vector3.up);
            Finish(frozen);

            Assert.That(frozen, Is.Zero);
            Assert.That(_recorder.LastRawDt, Is.EqualTo(Dt));
            Assert.That(_recorder.LastSimDt, Is.Zero);
            Assert.That(_motor.SubmissionCount, Is.EqualTo(count));
            AssertVector(_movement.MeanDesiredVelocity, mean);
            AssertVector(_movement.PlanarVelocity, velocity);
            Assert.That(_rotation.YawDegrees, Is.Zero);

            float resumed = _character.AdvanceLocalTime(Dt);
            Assert.That(resumed, Is.EqualTo(Dt));
            _movement.AddDisplacementThisFrame(Vector3.right * 0.1f);
            AssertVector(Finish(resumed).ExtraDisplacement, Vector3.right * 0.1f);
            Assert.That(_motor.SubmissionCount, Is.EqualTo(count + 1));
        }

        [Test]
        public void DeathClearsSameFrameIntentAndDeadFramesStillClearConstraints()
        {
            Begin(Vector3.right, 1f, sprint: true, stealth: true);
            _movement.SetFacingThisFrame(Vector3.right);
            _movement.BlockMoveThisFrame();
            _movement.LimitSpeedThisFrame(0f);
            _movement.AddDisplacementThisFrame(Vector3.up);
            _rotation.BlockTurnThisFrame();
            _character.HandleDied();
            Assert.That(_character.IsAlive, Is.False);
            Assert.That(_movement.HasFacingOverride, Is.False);
            AssertVector(Finish().ExtraDisplacement, Vector3.zero);
            AssertVector(_movement.MeanDesiredVelocity, Vector3.zero);
            Assert.That(_movement.IsStealth, Is.False);

            _movement.SetFacingThisFrame(Vector3.right);
            _rotation.Tick(Dt);
            Assert.That(_rotation.YawDegrees, Is.EqualTo(12f).Within(0.00001f));
            _rotation.BlockTurnThisFrame();
            _movement.SetMoveIntent(Vector3.right, 1f, true, false);
            _movement.AddDisplacementThisFrame(Vector3.left);
            _character.TickControlAndAction(Dt, Dt);
            AssertVector(Finish().ExtraDisplacement, Vector3.zero);
            AssertVector(_movement.PlanarVelocity, Vector3.zero);

            // 直接驱动两个子阶段，检验死亡回调与死亡帧均能解除旧约束。
            _movement.SetMoveIntent(Vector3.right, 1f, true, false);
            _movement.Tick(1f);
            _rotation.Tick(Dt);
            AssertVector(_motor.LastSubmittedStep.PlanarDisplacement, Vector3.right * 3f);
            Assert.That(_rotation.YawDegrees, Is.EqualTo(24f).Within(0.00001f));
        }

        private void SetFlag(string field, bool value)
        {
            using (var serialized = new SerializedObject(_config))
            {
                serialized.FindProperty(field).boolValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private MotionStep Step(Vector3 direction, float magnitude, bool sprint = false, bool stealth = false, float dt = Dt)
        {
            Begin(direction, magnitude, sprint, stealth, dt);
            return Finish(dt);
        }

        private void Begin(Vector3 direction, float magnitude, bool sprint = false, bool stealth = false, float dt = Dt)
        {
            _character.TickControlAndAction(dt, dt);
            _movement.SetMoveIntent(direction, magnitude, sprint, stealth);
        }

        private MotionStep Finish(float dt = Dt)
        {
            _character.TickLocomotionAndResources(dt);
            return _motor.LastSubmittedStep;
        }

        private static void AssertVector(Vector3 actual, Vector3 expected, float tolerance = 0.00001f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tolerance));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tolerance));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tolerance));
        }

        public sealed class StepRecorder : CharacterControllerBase
        {
            internal float LastRawDt { get; private set; }

            internal float LastSimDt { get; private set; }

            public override void Tick(float rawDt, float simDt)
            {
                LastRawDt = rawDt;
                LastSimDt = simDt;
            }
        }
    }
}
