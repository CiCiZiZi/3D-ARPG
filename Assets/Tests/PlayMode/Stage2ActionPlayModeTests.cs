#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Object = UnityEngine.Object;

namespace Game.Tests.PlayMode
{
    public sealed class Stage2ActionPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/Stage2_WhiteboxTest.unity";

        private const string HeroPath = "Assets/Prefabs/Characters/Hero_Stage2.prefab";

        private const string ControllerPath = "Assets/GameData/Animations/HeroLocomotion_Stage2.controller";

        private const string Folder = "Assets/Art/Characters/Hero/Animations/Stage2/";

        private const string Bone = "Skeleton_GRP/root_JNT";

        private const float Dt = 1f / 60f;

        private static readonly string[] RequiredClips =
        {
            "Dodge/QuickStep/quickStepBack.anim",
            "Dodge/QuickStep/quickStepL135.anim",
            "Dodge/QuickStep/quickStepL.anim",
            "Dodge/QuickStep/quickStepL45.anim",
            "Dodge/QuickStep/quickStepFront.anim",
            "Dodge/QuickStep/quickStepR45.anim",
            "Dodge/QuickStep/quickStepR.anim",
            "Dodge/QuickStep/quickStepR135.anim",
            "Dodge/Roll/combatRollBack.anim",
            "Dodge/Roll/combatRollL135.anim",
            "Dodge/Roll/combatRollL90.anim",
            "Dodge/Roll/roll.anim",
            "Dodge/Roll/combatRoll.anim",
            "Dodge/Roll/combatRollR90.anim",
            "Dodge/Roll/combatRollR135.anim",
            "Dodge/Roll/combatRollBackToCombatIdle.anim",
            "Dodge/Roll/combatRollL135ToCombatIdle.anim",
            "Dodge/Roll/combatRollL90ToCombatIdle.anim",
            "Dodge/Roll/rollToIdle.anim",
            "Dodge/Roll/combatRollToCombatIdle.anim",
            "Dodge/Roll/combatRollR90ToCombatIdle.anim",
            "Dodge/Roll/combatRollR135ToCombatIdle.anim",
            "Dodge/FatRoll/combatFatRoll180.anim",
            "Dodge/FatRoll/combatFatRollL135.anim",
            "Dodge/FatRoll/combatFatRollL90.anim",
            "Dodge/FatRoll/combatFatRoll.anim",
            "Dodge/FatRoll/combatFatRollR90.anim",
            "Dodge/FatRoll/combatFatRollR135.anim",
            "Dodge/FatRoll/combatFatRoll180ToIdle.anim",
            "Dodge/FatRoll/combatFatRollL135ToIdle.anim",
            "Dodge/FatRoll/combatFatRollL90ToIdle.anim",
            "Dodge/FatRoll/combatFatRollToIdle.anim",
            "Dodge/FatRoll/combatFatRollR90ToIdle.anim",
            "Dodge/FatRoll/combatFatRollR135ToIdle.anim",
            "Jump/autoJump.anim",
            "Jump/Take_001.anim",
            "Jump/Take_001__1_.anim",
            "Jump/landToRun.anim",
            "Turn/runToR180.anim",
            "Turn/runToL180.anim",
            "Combat/combatIdle.anim",
            "Combat/combatWalkSlow.anim",
            "Combat/combatWalkSlow180.anim",
            "Combat/combatWalkSlowR135.anim",
            "Combat/combatWalkSlowR90.anim",
            "Combat/combatWalkSlowR45.anim",
            "Combat/combatWalkSlowL45.anim",
            "Combat/combatWalkSlowL90.anim",
            "Combat/combatWalkSlowL135.anim",
            "Combat/combatWalkFast.anim",
            "Combat/combatWalkFast180.anim",
            "Combat/combatWalkFastR135.anim",
            "Combat/combatWalkFastR90.anim",
            "Combat/combatWalkFastR45.anim",
            "Combat/combatWalkFastL45.anim",
            "Combat/combatWalkFastL90.anim",
            "Combat/combatWalkFastL135.anim"
        };

        private Scene _scene;

        private Transform _root;

        private Transform _stations;

        private Stage2WhiteboxOverlay _overlay;

        private Character _hero;

        private PlayerInputComponent _input;

        private Animator _animator;

        private Transform _bone;

        private Camera _camera;

        private Transform _follow;

        private Vector3 _cameraOffset;

        private TargetableMarker[] _markers;

        private float _rest;

        private int _vSync;

        private int _frameRate;

        private float _captureDt;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _vSync = QualitySettings.vSyncCount;
            _frameRate = Application.targetFrameRate;
            _captureDt = Time.captureDeltaTime;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            _scene = SceneManager.GetSceneByPath(ScenePath);
            _root = Array.Find(_scene.GetRootGameObjects(), obj => obj.name == "Stage 2 Whitebox").transform;
            _stations = _root.Find("Stations");
            _overlay = _root.GetComponent<Stage2WhiteboxOverlay>();
            _hero = _root.Find("Hero_Stage2").GetComponent<Character>();
            _hero.UseInternalUpdate = false;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);
            Assert.That(_hero.Movement.Config, Is.SameAs(prefab.GetComponent<CharacterMovementComponent>().Config));
            _input = _hero.GetComponent<PlayerInputComponent>();
            _animator = _hero.transform.Find("Presentation/Model").GetComponent<Animator>();
            Assert.That(AssetDatabase.GetAssetPath(_animator.runtimeAnimatorController), Is.EqualTo(ControllerPath));
            _bone = _animator.transform.Find(Bone);
            _camera = _root.Find("Main Camera").GetComponent<Camera>();
            _follow = _hero.transform.Find("Points/CameraFollowPoint");
            _cameraOffset = _camera.transform.position - _follow.position;
            _markers = _stations.GetComponentsInChildren<TargetableMarker>(true);
            _rest = _hero.Motor.EffectiveContactRadius - _hero.GetComponent<CharacterController>().radius;
            Place("Runway40", new Vector3(0f, _rest, 8f));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = _captureDt;
            Application.targetFrameRate = _frameRate;
            QualitySettings.vSyncCount = _vSync;
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
        }

        [Test]
        public void AllFiftySevenBoundClipsHaveSpecifiedRootCurvesLoopBitsAndTurnYaw()
        {
            var linked = new HashSet<AnimationClip>(_animator.runtimeAnimatorController.animationClips);
            var expected = new HashSet<AnimationClip>();
            int loops = 0;
            float left = 0f;
            float right = 0f;
            foreach (string relative in RequiredClips)
            {
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + relative);
                Assert.That(clip, Is.Not.Null, relative);
                Assert.That(expected.Add(clip) && linked.Contains(clip), Is.True, relative);
                bool loop = relative.StartsWith("Combat/", StringComparison.Ordinal);
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(loop), relative);
                Assert.That(clip.isLooping, Is.EqualTo(loop), relative);
                loops += loop ? 1 : 0;
                bool stripRotation = clip.name == "combatRollL135" || clip.name == "combatRollR135"
                    || clip.name == "combatFatRollL135" || clip.name == "combatFatRollR135";
                bool childMotion = false;
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type != typeof(Transform))
                    {
                        continue;
                    }

                    if (binding.path == Bone)
                    {
                        Assert.That(binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal), Is.False, relative);
                        if (stripRotation)
                        {
                            Assert.That(binding.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal)
                                || binding.propertyName.StartsWith("localEulerAngles", StringComparison.Ordinal), Is.False, relative);
                        }
                    }
                    else
                    {
                        childMotion |= binding.path.StartsWith(Bone + "/", StringComparison.Ordinal);
                    }
                }

                Assert.That(childMotion, Is.True, relative);
                if (clip.name == "runToL180")
                {
                    left = MeasureTurnYaw(clip);
                }
                else if (clip.name == "runToR180")
                {
                    right = MeasureTurnYaw(clip);
                }
            }

            Assert.That(expected.Count, Is.EqualTo(57));
            Assert.That(loops, Is.EqualTo(17));
            Assert.That(left, Is.LessThanOrEqualTo(0.1f));
            Assert.That(right, Is.LessThanOrEqualTo(0.1f));
            Debug.Log($"Stage2Clips verified=57 nonloop=40 loop=17 yawLeftDegrees={left:G9} yawRightDegrees={right:G9}");
        }

        [Test]
        public void RealBlendTreesResolveEveryStepRollStrafeAndLandingLeaf()
        {
            string[] quick = { "Back", "L135", "L", "L45", "Front", "R45", "R", "R135", "Back" };
            string[] walk = { "180", "R135", "R90", "R45", "", "L45", "L90", "L135", "180" };
            _animator.SetBool("Grounded", true);
            _animator.SetBool("CombatLocomotion", true);
            for (int index = 0; index < quick.Length; index++)
            {
                float angle = -180f + index * 45f;
                Weights("QuickStep", "QuickStepDirection", angle, "quickStep" + quick[index], 1f);
                _animator.SetFloat("Speed", 1.5f);
                Weights("GroundCombat", "Direction", angle, "combatWalkSlow" + walk[index], 1f);
                _animator.SetFloat("Speed", 3f);
                Weights("GroundCombat", "Direction", angle, "combatWalkFast" + walk[index], 1f);
            }

            foreach (string variant in new[] { "Fast", "Normal", "Fat" })
            {
                foreach (bool end in new[] { false, true })
                {
                    foreach (bool combat in new[] { false, true })
                    {
                        bool fat = variant == "Fat";
                        string prefix = fat ? "combatFatRoll" : "combatRoll";
                        string suffix = end ? (fat ? "ToIdle" : "ToCombatIdle") : "";
                        string front = fat || combat ? prefix + suffix : (end ? "rollToIdle" : "roll");
                        string state = variant + "Roll" + (end ? "End" : "Start");
                        _animator.SetFloat("Combat", combat ? 1f : 0f);
                        Weights(state, "RollDirection", -45f, front, 0.5f, prefix + "L90" + suffix, 0.5f);
                        Weights(state, "RollDirection", 45f, front, 0.5f, prefix + "R90" + suffix, 0.5f);
                    }
                }
            }

            Weights("JumpLandLight", "LandingSpeed", 0f, "Take_001__1_", 1f, "landToRun", 0f);
            Weights("JumpLandLight", "LandingSpeed", 2.5f, "Take_001__1_", 0.5f, "landToRun", 0.5f);
            Weights("JumpLandLight", "LandingSpeed", 5f, "Take_001__1_", 0f, "landToRun", 1f);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void LockedStrafeAndDodgeUseOppositeAngleConventionsAndSprintKeepsLock(int side)
        {
            TargetableMarker target = OnlyForwardTarget();
            Physical(Vector2.zero, locked: true);
            Step();
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
            for (int frame = 0; frame < 48; frame++)
            {
                target.transform.position = _hero.Motor.FootPosition + Vector3.forward * 5f;
                Physical(Vector2.right * side);
                Step();
            }

            Assert.That(_animator.GetBool("CombatLocomotion"), Is.True);
            Assert.That(_animator.GetFloat("Direction"), Is.EqualTo(-side * 90f).Within(1f));
            Assert.That(_animator.GetFloat("Combat"), Is.EqualTo(1f));
            foreach (WeightClass weight in new[] { WeightClass.Fast, WeightClass.Normal })
            {
                _hero.SetWeightClassOverride(weight);
                target.transform.position = _hero.Motor.FootPosition + Vector3.forward * 5f;
                Physical(Vector2.right * side, dodge: true);
                Step();
                string parameter = weight == WeightClass.Fast ? "QuickStepDirection" : "RollDirection";
                Assert.That(_animator.GetFloat(parameter), Is.EqualTo(side * 90f).Within(1f));
                Assert.That(_hero.Animation.DirectionTarget, Is.Zero);
                _hero.Actions.CancelCurrent(ActionCancelReason.Replaced);
                Physical(Vector2.zero);
                target.transform.position = _hero.Motor.FootPosition + Vector3.forward * 5f;
                Step();
            }

            _input.InjectSnapshot(Vector2.up, true, false);
            Step();
            Assert.That(_hero.Movement.Gait, Is.EqualTo(Gait.Run));
            Assert.That(_animator.GetBool("CombatLocomotion"), Is.False);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
        }

        [Test]
        public void FrozenAnimatorQueuesTapAndSameExecutionTypeReplaysFromItsSourceOffset()
        {
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Physical(Vector2.up, dodge: true);
            Step();
            ulong first = _hero.Actions.ActiveExecutionId;
            Physical(Vector2.zero);
            Steps(30);
            Assert.That(StateIs("QuickStep"), Is.True);
            float before = _animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            _hero.TriggerHitstop(0.20f);
            Physical(Vector2.zero, sprint: true);
            ClockStep(0.05f);
            Physical(Vector2.zero);
            ClockStep(0.05f);
            Assert.That(_animator.speed, Is.Zero);
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(before).Within(1e-6f));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(first));
            Assert.That(_hero.Actions.PendingRequest.HasValue, Is.True);
            float sim = _hero.AdvanceLocalTime(0.11f);
            Logic(0.11f, sim);
            _animator.Update(0f);
            Assert.That(_animator.speed, Is.EqualTo(1f));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(first + 1));
            float offset = 4364f / 65536f * 1.15f / AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + "Dodge/QuickStep/quickStepFront.anim").length;
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(offset).Within(0.002f));
        }

        [TestCase(DodgeVariant.FastRoll, "Fast", 0.561f)]
        [TestCase(DodgeVariant.NormalRoll, "Normal", 0.633f)]
        [TestCase(DodgeVariant.FatRoll, "Fat", 1.833f)]
        public void EachRollChangesVisualPhaseAtItsOwnClock(DodgeVariant variant, string label, float threshold)
        {
            StartDodge(variant, Vector3.forward);
            ulong id = _hero.Actions.ActiveExecutionId;
            Assert.That(StateIs(label + "RollStart"), Is.True);
            float elapsed = _hero.Actions.ActiveAction.Elapsed;
            Step(threshold - elapsed - 0.002f);
            Assert.That(StateIs(label + "RollStart"), Is.True);
            Step(0.003f);
            Assert.That(StateIs(label + "RollEnd"), Is.True);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id));
            Steps(5);
            float time = _animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Step();
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(time));
        }

        [TestCase(-1, false)]
        [TestCase(1, false)]
        [TestCase(-1, true)]
        [TestCase(1, true)]
        public void SingleTurnEdgeIsImmediatelyPreemptedByActionOrAir(int side, bool loseGround)
        {
            BeginTurn(side);
            string state = side < 0 ? "RunTurnLeft180" : "RunTurnRight180";
            Assert.That(StateIs(state), Is.True);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            _input.InjectSnapshot(Vector2.zero, false, false);
            for (int index = 0; index < 5; index++)
            {
                Step();
                Assert.That(_hero.Movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.None));
                Assert.That(_bone.localPosition.sqrMagnitude, Is.LessThan(1e-6f));
            }

            float began = _animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Step();
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(began));
            if (loseGround)
            {
                _stations.Find("Runway40/Runway").GetComponent<Collider>().enabled = false;
                Physics.SyncTransforms();
                for (int index = 0; index < 25 && _hero.Motor.Mode == LocomotionMode.Grounded; index++)
                {
                    Step();
                }

                Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Airborne));
                AssertImmediate("AirborneStart");
                Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            }
            else
            {
                StartDodge(DodgeVariant.NormalRoll, Vector3.forward);
                AssertImmediate("NormalRollStart");
                Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(1));
            }

            Assert.That(_bone.localPosition.sqrMagnitude, Is.LessThan(1e-6f));
        }

        [Test]
        public void UninterruptedTurnEndsAfterItsSingleVisualLifetime()
        {
            BeginTurn(-1);
            _input.InjectSnapshot(Vector2.zero, false, false);
            Step(0.80f);
            Assert.That(StateIs("RunTurnLeft180"), Is.True);
            Step(0.017f);
            Assert.That(StateIs("Ground"), Is.True);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
        }

        [TestCase("Drop399", 3.99f, false)]
        [TestCase("Drop400", 4.00f, false)]
        [TestCase("Drop401", 4.01f, true)]
        [TestCase("Drop20", 20f, true)]
        public void ActualStationLandingIsConsumedOnceAndCanReturnToGround(string station, float height, bool heavy)
        {
            Place(station, new Vector3(0f, _rest, 0f));
            _input.InjectSnapshot(Vector2.up, true, false);
            int left = 0;
            int landed = 0;
            _hero.Motor.LeftGround += () => left++;
            _hero.Motor.Landed += sample => landed++;
            bool handedOff = false;
            ulong id = 0;
            for (int frame = 0; frame < 260 && landed == 0; frame++)
            {
                Step();
                if (_hero.Actions.ActiveExecutionId != 0)
                {
                    id = _hero.Actions.ActiveExecutionId;
                    Assert.That(StateIs("Jump"), Is.True);
                    _input.InjectSnapshot(Vector2.zero, false, false);
                }
                else if (_hero.Motor.Mode == LocomotionMode.Airborne)
                {
                    if (!handedOff)
                    {
                        Assert.That(StateIs("AirborneStart"), Is.True);
                    }

                    handedOff = true;
                }
            }

            Assert.That(left, Is.EqualTo(1));
            Assert.That(landed, Is.EqualTo(1));
            Assert.That(id, Is.Not.Zero);
            Assert.That(handedOff, Is.EqualTo(height == 20f));
            JumpLandingSnapshot snapshot = _hero.Actions.GetLandingSnapshot();
            Assert.That(snapshot.SourceExecutionId, Is.EqualTo(id));
            Assert.That(snapshot.Sample.GeometricDrop, Is.EqualTo(height).Within(0.02f));
            Assert.That(_overlay.HasLanding, Is.True);
            Assert.That(_overlay.LastLanding.GeometricDrop, Is.EqualTo(snapshot.Sample.GeometricDrop));
            Assert.That(_overlay.LastLanding.SourceDrop, Is.EqualTo(snapshot.Sample.SourceDrop));
            Assert.That(_overlay.LastLanding.Band, Is.EqualTo(snapshot.Sample.Band));
            Assert.That(snapshot.IsHeavy, Is.EqualTo(heavy), $"drop={snapshot.Sample.GeometricDrop:R}");
            if (height == 20f)
            {
                Assert.That(snapshot.Sample.Band, Is.EqualTo(FallBand.Lethal));
            }

            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            string view = heavy ? "JumpLandHeavy" : "JumpLandLight";
            Assert.That(StateIs(view), Is.True);
            Assert.That(_animator.GetFloat("LandingSpeed"), Is.EqualTo(snapshot.PlanarSpeed).Within(1e-5f));
            Step(heavy ? 1.048f : 0.4815f);
            Assert.That(StateIs(view), Is.True);
            Step(0.003f);
            Assert.That(StateIs("Ground"), Is.True);
            Assert.That(_hero.Actions.GetLandingSnapshot().LandingId, Is.EqualTo(snapshot.LandingId));
        }

        [TestCase(DodgeVariant.QuickStep)]
        [TestCase(DodgeVariant.NormalRoll)]
        public void DownhillStationDodgePreservesSupportAndRootPose(DodgeVariant variant)
        {
            float rest = _hero.Motor.EffectiveContactRadius / Mathf.Cos(30f * Mathf.Deg2Rad) - _hero.GetComponent<CharacterController>().radius;
            Place("Downhill30", new Vector3(0f, rest - Mathf.Tan(30f * Mathf.Deg2Rad), 1f));
            int left = 0;
            _hero.Motor.LeftGround += () => left++;
            StartDodge(variant, Vector3.forward);
            for (int index = 0; index < 100 && _hero.Actions.ActiveExecutionId != 0; index++)
            {
                Logic(Dt, Dt);
                Vector3 physicalRoot = _hero.transform.position;
                _animator.Update(Dt);
                Assert.That(_hero.Motor.Supported, Is.True);
                Assert.That(_hero.transform.position, Is.EqualTo(physicalRoot));
                if (!_animator.IsInTransition(0) && _hero.Actions.ActiveExecutionId != 0)
                {
                    Assert.That(_bone.localPosition.sqrMagnitude, Is.LessThan(1e-6f),
                        $"独立动作姿态 {variant} t={_hero.Actions.ActiveAction.Elapsed:F5}, root={_bone.localPosition.ToString("F7")}");
                }
            }

            Assert.That(left, Is.Zero);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
        }

        [TestCase(Stage2GapTestStation.Condition.GroundAhead, false)]
        [TestCase(Stage2GapTestStation.Condition.NearBox, false)]
        [TestCase(Stage2GapTestStation.Condition.FarBox, false)]
        [TestCase(Stage2GapTestStation.Condition.Gap, true)]
        public void ConfiguredGapStationSelectsItsPhysicalProbeCase(Stage2GapTestStation.Condition condition, bool jumps)
        {
            Transform station = _stations.Find("Gap");
            Stage2GapTestStation controls = station.GetComponent<Stage2GapTestStation>();
            controls.SetCondition(Stage2GapTestStation.Condition.GroundAhead);
            Place("Gap", new Vector3(0f, _rest, 0f));
            _input.InjectSnapshot(Vector2.up, true, false);
            for (int frame = 0; frame < 100 && _hero.Motor.FootPosition.z < station.position.z + 7.20f; frame++)
            {
                Step();
            }

            Assert.That(_hero.Motor.PlanarActualVelocity.magnitude, Is.EqualTo(6f).Within(0.03f));
            controls.SetCondition(condition);
            Physics.SyncTransforms();
            Step();
            Assert.That(_hero.Actions.ActiveExecutionId != 0, Is.EqualTo(jumps), condition.ToString());
        }

        [Test]
        public void WhiteboxWallStopsRollAndLowCeilingProvidesRealHeadObstruction()
        {
            Transform station = _stations.Find("WallCeiling");
            Place("WallCeiling", new Vector3(-2f, _rest, 1f));
            Vector3 start = _hero.Motor.FootPosition;
            StartDodge(DodgeVariant.NormalRoll, Vector3.forward);
            Steps(75);
            Assert.That(_hero.Motor.FootPosition.z - start.z, Is.InRange(2.2f, 2.6f));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Physics.Raycast(station.TransformPoint(new Vector3(2f, 1f, 4f)), Vector3.up,
                out RaycastHit hit, 2f, _hero.Movement.Config.SolidMask, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider.transform, Is.SameAs(station.Find("Low ceiling")));
        }

        [Test]
        public void TakingOffOnTheTurnEdgeSuppressesItsVisualInTheSameFrame()
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Steps(60);
            // 地板下降一米，角色当步失去支撑，前探仍能看到地面并拒绝自动跳。
            _stations.Find("Runway40/Runway").position += Vector3.down;
            Physics.SyncTransforms();
            _input.InjectSnapshot(new Vector2(-0.2f, -1f).normalized, true, false);
            Step(_hero.Movement.Config.UngroundedGraceSeconds + Dt);
            Assert.That(_hero.Movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.Left));
            Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Airborne));
            Assert.That(StateIs("RunTurnLeft180"), Is.False);
        }

        [Test]
        public void PerCharacterMovementTargetStaminaActionAndPresentationAllocateZeroBytes()
        {
            TargetableMarker target = OnlyForwardTarget();
            Physical(Vector2.zero, locked: true);
            Step();
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
            _input.InjectSnapshot(Vector2.up, true, false);
            Steps(45);
            Recorder recorder = Recorder.Get("GC.Alloc");
            Assert.That(recorder.isValid, Is.True);
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            int samples = 0;
            int maximum = 0;
            int allocations = 0;
            try
            {
                recorder.enabled = true;
                byte[] control = new byte[128];
                GC.KeepAlive(control);
                recorder.enabled = false;
                Assert.That(recorder.sampleBlockCount, Is.GreaterThan(0));
                MeasureLogic(recorder, 60, ref maximum, ref allocations, ref samples);
                Assert.That(_hero.Stamina.CurrentStamina, Is.LessThan(50f));
                _input.InjectSnapshot(Vector2.zero, false, false);
                StartDodge(DodgeVariant.NormalRoll, Vector3.forward);
                Steps(3);
                MeasureLogic(recorder, 45, ref maximum, ref allocations, ref samples);
                Assert.That(_hero.Actions.ActiveExecutionId, Is.Not.Zero);
            }
            finally
            {
                recorder.enabled = false;
                recorder.CollectFromAllThreads();
            }

            Debug.Log($"Stage2GC characterFrames={samples} GC.Alloc.samples={allocations} maxAllocationEventsPerFrame={maximum}");
            Assert.That(allocations, Is.Zero);
            Assert.That(maximum, Is.Zero);
        }

        [UnityTest]
        public IEnumerator RenderedSceneReplayAtThirtySixtyAndOneFortyFourFramesPerSecond()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            QualitySettings.vSyncCount = 0;
            var texture = new RenderTexture(256, 144, 24);
            Assert.That(texture.Create(), Is.True);
            var render = new RenderPipeline.StandardRequest { destination = texture };
            Assert.That(RenderPipeline.SupportsRenderRequest(_camera, render), Is.True);
            var distances = new List<float>();
            var peaks = new List<float>();
            var balances = new List<float>();
            try
            {
                foreach (int rate in new[] { 30, 60, 144 })
                {
                    Application.targetFrameRate = rate;
                    Time.captureFramerate = rate;
                    yield return null;
                    Place("Runway40", new Vector3(0f, _rest, 1f));
                    _hero.SetWeightClassOverride(WeightClass.Normal);
                    Vector3 direction = Quaternion.AngleAxis(20f, Vector3.up) * Vector3.forward;
                    Vector3 start = _hero.Motor.FootPosition;
                    QueueDodge(DodgeVariant.NormalRoll, direction);
                    _hero.UseInternalUpdate = true;
                    for (int frame = 0; frame < rate * 2; frame++)
                    {
                        yield return null;
                        RenderPipeline.SubmitRenderRequest(_camera, render);
                        if (_hero.Actions.ActiveExecutionId == 0)
                        {
                            break;
                        }
                    }

                    Assert.That(Time.deltaTime, Is.EqualTo(1f / rate).Within(1e-5f));
                    float distance = Vector3.Dot(_hero.Motor.FootPosition - start, direction);
                    Assert.That(distance, Is.EqualTo(5.59944f).Within(0.05f));
                    distances.Add(distance);
                    _hero.UseInternalUpdate = false;
                    Place("Runway40", new Vector3(0f, _rest, 1f));
                    _hero.Stamina.SetCombatOverride(false);
                    _input.InjectSnapshot(Vector2.up, true, false);
                    _hero.UseInternalUpdate = true;
                    for (int frame = 0; frame < 2 * rate; frame++)
                    {
                        if (frame == rate)
                        {
                            _hero.Stamina.SetCombatOverride(true);
                        }

                        yield return null;
                        RenderPipeline.SubmitRenderRequest(_camera, render);
                    }

                    balances.Add(_hero.Stamina.CurrentStamina);
                    Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(40f).Within(0.05f));
                    _hero.UseInternalUpdate = false;
                    yield return RenderGap(rate, render, peaks);
                    Debug.Log($"Stage2Frames rate={rate} dodgeMetres={distance:F6} apexMetres={peaks[peaks.Count - 1]:F6} "
                        + $"stamina={balances[balances.Count - 1]:F4} left=1 landed=1 gpu={SystemInfo.graphicsDeviceType}");
                }

                AssertRenderedPixels(texture);
                Assert.That(Mathf.Max(distances.ToArray()) - Mathf.Min(distances.ToArray()), Is.LessThanOrEqualTo(0.05f));
                Assert.That(Mathf.Max(peaks.ToArray()) - Mathf.Min(peaks.ToArray()), Is.LessThanOrEqualTo(0.02f));
                Assert.That(Mathf.Max(balances.ToArray()) - Mathf.Min(balances.ToArray()), Is.LessThanOrEqualTo(0.10f));
            }
            finally
            {
                _hero.UseInternalUpdate = false;
                texture.Release();
                Object.Destroy(texture);
            }
        }

        private IEnumerator RenderGap(int rate, RenderPipeline.StandardRequest render, List<float> peaks)
        {
            Place("Gap", new Vector3(0f, _rest, 0f));
            _stations.Find("Gap").GetComponent<Stage2GapTestStation>().SetCondition(Stage2GapTestStation.Condition.Gap);
            _hero.Stamina.SetCombatOverride(false);
            _input.InjectSnapshot(Vector2.up, true, false);
            int left = 0;
            int landed = 0;
            float launchY = _hero.Motor.FootPosition.y;
            float peak = 0f;
            void OnLeft()
            {
                left++;
                launchY = _hero.Motor.FootPosition.y;
            }

            void OnLand(LandingSample sample)
            {
                landed++;
            }

            _hero.Motor.LeftGround += OnLeft;
            _hero.Motor.Landed += OnLand;
            try
            {
                _hero.UseInternalUpdate = true;
                for (int frame = 0; frame < 3 * rate; frame++)
                {
                    yield return null;
                    RenderPipeline.SubmitRenderRequest(_camera, render);
                    if (left > 0 && landed == 0)
                    {
                        peak = Mathf.Max(peak, _hero.Motor.FootPosition.y - launchY);
                        Assert.That(_hero.Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.AutoJump));
                    }
                }
            }
            finally
            {
                _hero.UseInternalUpdate = false;
                _hero.Motor.LeftGround -= OnLeft;
                _hero.Motor.Landed -= OnLand;
            }

            Assert.That(left, Is.EqualTo(1));
            Assert.That(landed, Is.EqualTo(1));
            Assert.That(peak, Is.EqualTo(0.368196f).Within(0.02f));
            peaks.Add(peak);
        }

        private static void AssertRenderedPixels(RenderTexture texture)
        {
            RenderTexture previous = RenderTexture.active;
            var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                pixels.Apply();
                Color32[] colors = pixels.GetPixels32();
                Assert.That(Array.Exists(colors, pixel => !pixel.Equals(colors[0])), Is.True, "场景相机回读应包含可见几何。");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(pixels);
            }
        }

        private void MeasureLogic(Recorder recorder, int count, ref int maximum, ref int allocations, ref int samples)
        {
            for (int frame = 0; frame < count; frame++)
            {
                recorder.enabled = true;
                Logic(Dt, Dt);
                recorder.enabled = false;
                int events = recorder.sampleBlockCount;
                allocations += events;
                maximum = Math.Max(maximum, events);
                samples++;
                _animator.Update(Dt);
            }
        }

        [TestCase(DodgeVariant.QuickStep, "QuickStep")]
        [TestCase(DodgeVariant.FatRoll, "FatRollStart")]
        public void WeightSpecificDodgeOverridesTurnWithoutAnExtraTransition(DodgeVariant variant, string expected)
        {
            BeginTurn(1);
            _input.InjectSnapshot(Vector2.zero, false, false);
            StartDodge(variant, Vector3.right);
            AssertImmediate(expected);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(1));
        }

        [Test]
        public void AutomaticJumpOverridesAnActiveTurnInTheSamePresentationStep()
        {
            Transform station = _stations.Find("Gap");
            Stage2GapTestStation controls = station.GetComponent<Stage2GapTestStation>();
            controls.SetCondition(Stage2GapTestStation.Condition.GroundAhead);
            Place("Gap", new Vector3(0f, _rest, 0f));
            _input.InjectSnapshot(Vector2.up, true, false);
            for (int step = 0; step < 100 && _hero.Motor.FootPosition.z < station.position.z + 7.15f; step++)
            {
                Step();
            }

            _input.InjectSnapshot(new Vector2(-0.2f, -1f).normalized, true, false);
            Step();
            Assert.That(StateIs("RunTurnLeft180"), Is.True);
            controls.SetCondition(Stage2GapTestStation.Condition.Gap);
            Physics.SyncTransforms();
            _input.InjectSnapshot(Vector2.up, true, false);
            Step();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.AutoJump));
            AssertImmediate("Jump");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EarlyLandingVisualYieldsToInputOrNextAction(bool dodge)
        {
            Place("Gap", new Vector3(0f, _rest, 0f));
            _input.InjectSnapshot(Vector2.up, true, false);
            for (int step = 0; step < 160 && _hero.Actions.GetLandingSnapshot().LandingId == 0; step++)
            {
                Step();
                if (_hero.Motor.JumpEpisodeExecutionId != 0)
                {
                    _input.InjectSnapshot(Vector2.zero, false, false);
                }
            }

            Assert.That(StateIs("JumpLandLight"), Is.True);
            ulong landing = _hero.Actions.GetLandingSnapshot().LandingId;
            Physical(Vector2.right, dodge: dodge);
            Step();
            Assert.That(StateIs(dodge ? "NormalRollStart" : "Ground"), Is.True);
            Assert.That(_hero.Actions.GetLandingSnapshot().LandingId, Is.EqualTo(landing));
        }

        [Test]
        public void EachStationCardPicksItsNearestSignAndIncludesExactlyTwelveMetres()
        {
            Stage1TestStationMarker[] signs = _stations.GetComponentsInChildren<Stage1TestStationMarker>();
            Assert.That(signs, Has.Length.EqualTo(9));
            foreach (Stage1TestStationMarker sign in signs)
            {
                Assert.That(_overlay.FindNearestStation(sign.transform.position), Is.SameAs(sign));
            }

            Stage1TestStationMarker high = _stations.Find("Drop20/Sign").GetComponent<Stage1TestStationMarker>();
            Vector3 p = high.transform.position;
            Assert.That(_overlay.FindNearestStation(p + Vector3.up * 12f), Is.SameAs(high));
            Assert.That(_overlay.FindNearestStation(p + Vector3.up * 12.01f), Is.Null);
            Debug.Log("WhiteboxUX nine station cards verified at 12.00 m and 12.01 m.");
        }

        [UnityTest]
        public IEnumerator OverlayKeyboardEdgesControlOnlyTheWhiteboxDebugOverrides()
        {
            InputSettings original = InputSystem.settings;
            InputSettings settings = Object.Instantiate(original);
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings = settings;
            Keyboard previous = Keyboard.current;
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            Stage2GapTestStation gap = _stations.Find("Gap").GetComponent<Stage2GapTestStation>();
            bool manualJump = _hero.Actions.JumpConfig.AllowManualJumpKey;
            try
            {
                Keys(keys, Key.F1, Key.F2, Key.F3, Key.F4, Key.F5);
                yield return null;
                yield return null;
                Assert.That(_overlay.Visible, Is.False,
                    $"current={Keyboard.current == keys}, held={keys.f1Key.isPressed}, weight={_hero.WeightClass}, input={InputState.currentUpdateType}");
                Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Heavy));
                Assert.That(_hero.Stamina.InfiniteStamina && _hero.Stamina.IsInCombat, Is.True);
                Assert.That(gap.Current, Is.EqualTo(Stage2GapTestStation.Condition.NearBox));

                Keys(keys);
                yield return null;
                OnlyForwardTarget();
                Physical(Vector2.zero, locked: true);
                Step();
                Assert.That(_hero.Targeting.HasHostileTarget, Is.True);
                Keys(keys, Key.F2, Key.F3, Key.F4, Key.F5);
                yield return null;
                Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Encumbered));
                Assert.That(_hero.Stamina.InfiniteStamina || _hero.Stamina.IsInCombat, Is.False);
                Assert.That(gap.Current, Is.EqualTo(Stage2GapTestStation.Condition.FarBox));

                Keys(keys);
                yield return null;
                Keys(keys, Key.F2, Key.F4, Key.F5);
                yield return null;
                Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Fast));
                Assert.That(_hero.Stamina.IsInCombat, Is.True);
                _hero.Targeting.ClearTargets();
                Assert.That(_hero.Stamina.IsInCombat, Is.False);
                Assert.That(gap.Current, Is.EqualTo(Stage2GapTestStation.Condition.GroundAhead));

                Keys(keys);
                yield return null;
                Keys(keys, Key.F1, Key.F2, Key.F5);
                yield return null;
                Assert.That(_overlay.Visible, Is.True);
                Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Normal));
                Assert.That(gap.Current, Is.EqualTo(Stage2GapTestStation.Condition.Gap));
                yield return VerifyOverlayRespawn(keys);
                Assert.That(_hero.Actions.JumpConfig.AllowManualJumpKey, Is.EqualTo(manualJump));
            }
            finally
            {
                InputSystem.RemoveDevice(keys);
                if (previous != null && previous.added)
                {
                    previous.MakeCurrent();
                }

                InputSystem.settings = original;
                Object.Destroy(settings);
            }
        }

        private IEnumerator VerifyOverlayRespawn(Keyboard keys)
        {
            Place("Drop399", new Vector3(0f, _rest, 7.4f));
            _input.InjectSnapshot(Vector2.up, false, false);
            for (int frame = 0; frame < 140 && !_overlay.HasLanding; frame++)
            {
                Step();
            }

            Assert.That(_overlay.HasLanding, Is.True);
            Assert.That(_overlay.LastLanding.GeometricDrop, Is.EqualTo(3.99f).Within(0.05f));
            Assert.That(_hero.Actions.GetLandingSnapshot().LandingId, Is.Zero);
            Keys(keys, Key.F7);
            yield return null;
            Assert.That(_hero.IsAlive, Is.False);
            Keys(keys, Key.F6);
            yield return null;
            Assert.That(_hero.IsAlive, Is.True);
            Vector3 spawn = _stations.Find("Runway40").TransformPoint(new Vector3(0f, _hero.Movement.Config.SkinWidth, 1f));
            Assert.That(Vector3.Distance(_hero.transform.position, spawn), Is.LessThan(1e-5f));
            Assert.That(_overlay.HasLanding, Is.False);
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(_hero.Stamina.MaxStamina));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
        }

        private static void Keys(Keyboard keyboard, params Key[] pressed)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(pressed));
        }

        [UnityTest]
        public IEnumerator GameViewHudDrawsDistinctTextInAllThreePanelsWithoutFontDiagnostics()
        {
            Place("Runway40", new Vector3(0f, _rest, 1f));
            Stage1TestStationMarker station = _overlay.FindNearestStation(_hero.Motor.FootPosition);
            Stage2GapTestStation gap = _stations.Find("Gap").GetComponent<Stage2GapTestStation>();
            string firstFontMessage = null;
            int fontMessages = 0;
            void Observe(string message, string trace, LogType type)
            {
                if (message.StartsWith("Unable to load font face", StringComparison.OrdinalIgnoreCase)
                    || message.StartsWith("Unable to find a font file", StringComparison.OrdinalIgnoreCase))
                {
                    fontMessages++;
                    firstFontMessage = firstFontMessage ?? message;
                }
            }

            string first = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N") + ".png");
            string second = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N") + ".png");
            Texture2D normal = null;
            Texture2D changed = null;
            Application.logMessageReceived += Observe;
            try
            {
                yield return CaptureGameView(first);
                Assert.That(fontMessages, Is.Zero, firstFontMessage);
                _hero.SetWeightClassOverride(WeightClass.Heavy);
                gap.SetCondition(Stage2GapTestStation.Condition.NearBox);
                station.enabled = false;
                Assert.That(_overlay.FindNearestStation(_hero.Motor.FootPosition), Is.Not.Null.And.Not.SameAs(station));
                yield return CaptureGameView(second);
                Assert.That(fontMessages, Is.Zero, firstFontMessage);
                normal = ReadCapture(first);
                changed = ReadCapture(second);
                string captureName = Application.isBatchMode ? "Stage2-HUD-BatchView.png" : "Stage2-HUD-GameView.png";
                string report = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs", captureName));
                VerifyHudInk(normal, changed);
                File.Copy(first, report, true);
            }
            finally
            {
                Application.logMessageReceived -= Observe;
                station.enabled = true;
                Object.Destroy(normal);
                Object.Destroy(changed);
                File.Delete(first);
                File.Delete(second);
            }
        }

        private static IEnumerator CaptureGameView(string file)
        {
            // ScreenCapture 包含相机之后的 OnGUI 绘制，单独提交 URP 相机只会得到场景和立牌。
            if (Application.isBatchMode)
            {
                yield return CaptureEditorGameTexture(file);
                yield break;
            }

            yield return null;
            ScreenCapture.CaptureScreenshot(file);
            double deadline = Time.realtimeSinceStartupAsDouble + 12d;
            while (!File.Exists(file) && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(File.Exists(file), Is.True, "没有收到 Game View 合成帧。");
            yield return null;
        }

        private static IEnumerator CaptureEditorGameTexture(string file)
        {
            // 批处理没有可供 ScreenCapture 读取的屏幕，读取 Game View 自己合成的纹理。
            Assert.That(EditorApplication.ExecuteMenuItem("Window/General/Game"), Is.True);
            EditorWindow view = Array.Find(Resources.FindObjectsOfTypeAll<EditorWindow>(), window => window.GetType().Name == "GameView");
            Assert.That(view, Is.Not.Null);
            view.Repaint();
            yield return null;
            view.SendEvent(new Event { type = EventType.Repaint });
            RenderTexture frame = Array.Find(Resources.FindObjectsOfTypeAll<RenderTexture>(),
                texture => texture.name == "GameView RT" && texture.IsCreated()
                    && texture.width == Screen.width && texture.height == Screen.height);
            Assert.That(frame, Is.Not.Null, "Game View 尚未产生合成纹理。");
            RenderTexture previous = RenderTexture.active;
            var pixels = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = frame;
                pixels.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    FlipGameTextureRows(pixels);
                }

                pixels.Apply();
                File.WriteAllBytes(file, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(pixels);
            }
        }

        private static void FlipGameTextureRows(Texture2D pixels)
        {
            // Direct3D 的 Game View RT 行序与最终屏幕截图相反。
            Color32[] colors = pixels.GetPixels32();
            int width = pixels.width;
            var row = new Color32[width];
            for (int y = 0; y < pixels.height / 2; y++)
            {
                int a = y * width;
                int b = (pixels.height - 1 - y) * width;
                Array.Copy(colors, a, row, 0, width);
                Array.Copy(colors, b, colors, a, width);
                Array.Copy(row, 0, colors, b, width);
            }

            pixels.SetPixels32(colors);
        }

        private static Texture2D ReadCapture(string file)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            Assert.That(ImageConversion.LoadImage(texture, File.ReadAllBytes(file)), Is.True);
            return texture;
        }

        private static void VerifyHudInk(Texture2D first, Texture2D second)
        {
            Assert.That(second.width, Is.EqualTo(first.width));
            Assert.That(second.height, Is.EqualTo(first.height));
            float scale = Mathf.Min(1.5f, Mathf.Min(first.width / 1060f, first.height / 630f));
            Color32[] a = first.GetPixels32();
            Color32[] b = second.GetPixels32();
            int DifferentInk(float x, float y, float w, float h)
            {
                int count = 0;
                for (int row = Mathf.FloorToInt(y * scale); row < (y + h) * scale; row++)
                {
                    for (int col = Mathf.FloorToInt(x * scale); col < (x + w) * scale; col++)
                    {
                        int i = (first.height - 1 - row) * first.width + col;
                        bool before = a[i].g > 150 && a[i].b > 130;
                        bool after = b[i].g > 150 && b[i].b > 130;
                        if (before != after)
                        {
                            count++;
                        }
                    }
                }

                return count;
            }

            int status = DifferentInk(130f, 51f, 165f, 21f);
            int controls = DifferentInk(143f, first.height / scale - 69f, 140f, 21f);
            int card = DifferentInk(first.width / scale - 274f, 22f, 238f, 24f);
            Assert.That(status, Is.GreaterThan(8), "角色面板的 Normal / Heavy 文字应有不同笔画。");
            Assert.That(controls, Is.GreaterThan(8), "调试面板两种缺口条件应有不同的中文笔画。");
            Assert.That(card, Is.GreaterThan(8),
                $"两个站点的标题应有不同的中文笔画。capture={first.width}x{first.height} screen={Screen.width}x{Screen.height} topUV={SystemInfo.graphicsUVStartsAtTop}");
            Debug.Log($"Stage2HUD GameView={first.width}x{first.height} statusInkDelta={status} controlsInkDelta={controls} cardInkDelta={card}");
        }

        [Test]
        public void PerspectiveCameraRendersChineseInkOnStationAndTargetBoards()
        {
            Assert.That(_camera.orthographic, Is.False);
            Assert.That(_camera.fieldOfView, Is.EqualTo(40f));
            RenderTexture previous = _camera.targetTexture;
            var surface = new RenderTexture(960, 540, 24);
            Assert.That(surface.Create(), Is.True);
            try
            {
                _camera.targetTexture = surface;
                Place("Runway40", new Vector3(0f, _rest, 1f));
                int stationInk = VisibleInk(_stations.Find("Runway40/Sign/Face"), surface);
                Place("TargetRange", new Vector3(-3f, _rest, 4f));
                int targetInk = VisibleInk(_stations.Find("TargetRange/Left equal/Sign/Face"), surface);
                Debug.Log($"WhiteboxUX perspective fieldOfView={_camera.fieldOfView:F0} stationInkPixels={stationInk} targetInkPixels={targetInk}");
            }
            finally
            {
                _camera.targetTexture = previous;
                surface.Release();
                Object.Destroy(surface);
            }
        }

        private int VisibleInk(Transform face, RenderTexture surface)
        {
            Transform board = face.Find("Board");
            Vector3 lo = _camera.WorldToViewportPoint(board.TransformPoint(new Vector3(-0.49f, -0.48f, -0.5f)));
            Vector3 hi = _camera.WorldToViewportPoint(board.TransformPoint(new Vector3(0.49f, 0.48f, -0.5f)));
            Assert.That(lo.z, Is.GreaterThan(0f));
            int x = Mathf.FloorToInt(lo.x * surface.width);
            int y = Mathf.FloorToInt(lo.y * surface.height);
            int w = Mathf.FloorToInt(hi.x * surface.width) - x;
            int h = Mathf.FloorToInt(hi.y * surface.height) - y;
            Assert.That(x, Is.InRange(0, surface.width - w));
            Assert.That(y, Is.InRange(0, surface.height - h));
            var area = new Rect(x, y, w, h);
            var request = new RenderPipeline.StandardRequest { destination = surface };
            MeshRenderer ink = face.Find("Label").GetComponent<MeshRenderer>();
            Color32[] labelled = ReadBoard(request, surface, area);
            Color32[] blank;
            try
            {
                ink.enabled = false;
                blank = ReadBoard(request, surface, area);
            }
            finally
            {
                ink.enabled = true;
            }

            int changed = 0;
            for (int index = 0; index < blank.Length; index++)
            {
                if (blank[index].r + blank[index].g + blank[index].b - labelled[index].r - labelled[index].g - labelled[index].b > 36)
                {
                    changed++;
                }
            }

            Assert.That(changed, Is.GreaterThan(32), face.parent.parent.name + " 的可见文字像素");
            return changed;
        }

        private Color32[] ReadBoard(RenderPipeline.StandardRequest request, RenderTexture surface, Rect area)
        {
            RenderPipeline.SubmitRenderRequest(_camera, request);
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D((int)area.width, (int)area.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = surface;
                image.ReadPixels(area, 0, 0);
                image.Apply();
                return image.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }

        private float MeasureTurnYaw(AnimationClip clip)
        {
            var times = new SortedSet<float> { 0f, clip.length };
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.path == Bone && binding.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal))
                {
                    foreach (Keyframe key in AnimationUtility.GetEditorCurve(clip, binding).keys)
                    {
                        times.Add(key.time);
                    }
                }
            }

            float max = 0f;
            for (int frame = 0; frame <= Mathf.CeilToInt(clip.length * clip.frameRate * 8f); frame++)
            {
                times.Add(Mathf.Min(clip.length, frame / (clip.frameRate * 8f)));
            }

            // SampleAnimation 保留未绑定通道。按与预制体相同的零平移静止姿态独立采样。
            _bone.localPosition = Vector3.zero;
            foreach (float t in times)
            {
                clip.SampleAnimation(_animator.gameObject, t);
                Quaternion q = _bone.localRotation.normalized;
                float twist = (float)(Math.Atan2(Math.Abs(q.y), Math.Abs(q.w)) * (360d / Math.PI));
                max = Mathf.Max(max, twist);
                Assert.That(_bone.localPosition.sqrMagnitude, Is.LessThan(1e-6f));
            }

            return max;
        }

        private void Weights(string state, string parameter, float value, string first, float firstWeight,
            string second = null, float secondWeight = 0f)
        {
            _animator.SetFloat(parameter, value);
            _animator.Play(Hash(state), 0, 0f);
            _animator.Update(0f);
            float a = 0f;
            float b = 0f;
            foreach (AnimatorClipInfo info in _animator.GetCurrentAnimatorClipInfo(0))
            {
                if (info.clip.name == first)
                {
                    a += info.weight;
                }
                else if (info.clip.name == second)
                {
                    b += info.weight;
                }
            }

            Assert.That(a, Is.EqualTo(firstWeight).Within(0.01f), $"{state} {parameter}={value} {first}");
            Assert.That(b, Is.EqualTo(secondWeight).Within(0.01f), $"{state} {parameter}={value} {second}");
        }

        private void StartDodge(DodgeVariant variant, Vector3 direction)
        {
            WeightClass weight = variant == DodgeVariant.NormalRoll ? WeightClass.Normal
                : (variant == DodgeVariant.FatRoll ? WeightClass.Heavy : WeightClass.Fast);
            _hero.SetWeightClassOverride(weight);
            if (variant == DodgeVariant.FastRoll)
            {
                QueueDodge(DodgeVariant.QuickStep, direction);
                Step(1e-6f);
            }

            QueueDodge(variant, direction);
            Step(Dt);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Variant, Is.EqualTo(variant));
        }

        private void QueueDodge(DodgeVariant variant, Vector3 direction)
        {
            bool derived = variant == DodgeVariant.FastRoll;
            var request = new ActionRequest(derived ? ActionRequestKind.FastRollFromQuickStep : ActionRequestKind.Dodge, variant,
                variant == DodgeVariant.QuickStep ? ActionTypeFlags.QuickDodge : ActionTypeFlags.Dodge,
                derived ? ActionConfig.DerivedRollPriority : ActionConfig.DodgePriority, direction, derived ? 0.1d : 0d,
                derived ? _hero.Actions.ActiveExecutionId : 0);
            Assert.That(_hero.Actions.TrySubmit(in request), Is.True);
        }

        private void BeginTurn(int side)
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Steps(60);
            _input.InjectSnapshot(new Vector2(side * 0.2f, -1f).normalized, true, false);
            Step();
            Assert.That(_hero.Movement.TurnMatch.StartedSide, Is.EqualTo(side < 0 ? TurnMatch.Side.Left : TurnMatch.Side.Right));
        }

        private TargetableMarker OnlyForwardTarget()
        {
            foreach (TargetableMarker marker in _markers)
            {
                _hero.Targeting.UnregisterTarget(marker);
            }

            TargetableMarker target = Array.Find(_markers, marker => marker.StableId == 1);
            target.transform.position = _hero.Motor.FootPosition + Vector3.forward * 5f;
            Assert.That(_hero.Targeting.RegisterTarget(target), Is.True);
            return target;
        }

        private void Place(string station, Vector3 local)
        {
            _input.InjectSnapshot(Vector2.zero, false, false);
            _hero.Motor.Teleport(_stations.Find(station).TransformPoint(local));
            _hero.ResetCharacter();
            _hero.Rotation.BeginFrameIntent();
            _hero.Rotation.RequestFacingThisFrame(FacingSource.Action, Vector3.forward, 720f);
            _hero.Rotation.Tick(1f);
            _camera.transform.position = _follow.position + _cameraOffset;
            _camera.GetComponent<CameraController>().BindTarget(_follow);
            _animator.Rebind();
            _hero.Animation.ResetComponent();
            _animator.Update(0f);
        }

        private void Physical(Vector2 axis, bool dodge = false, bool locked = false, bool sprint = false)
        {
            _input.InjectSnapshot(new Stage2InputSnapshot(axis, sprint, dodge, false, locked, false, Vector2.zero, 0));
        }

        private static int Hash(string state) => Animator.StringToHash("Base Layer." + state);

        private bool StateIs(string state)
        {
            return (_animator.IsInTransition(0) ? _animator.GetNextAnimatorStateInfo(0) : _animator.GetCurrentAnimatorStateInfo(0)).fullPathHash == Hash(state);
        }

        private void AssertImmediate(string state)
        {
            Assert.That(StateIs(state), Is.True, state);
            if (_animator.IsInTransition(0))
            {
                Assert.That(_animator.GetAnimatorTransitionInfo(0).duration, Is.Zero.Within(1e-6f));
            }
        }

        private void Steps(int count)
        {
            for (int index = 0; index < count; index++)
            {
                Step();
            }
        }

        private void ClockStep(float raw)
        {
            float sim = _hero.AdvanceLocalTime(raw);
            Logic(raw, sim);
            _animator.Update(raw);
        }

        private void Step(float dt = Dt)
        {
            Logic(dt, dt);
            _animator.Update(dt);
        }

        private void Logic(float raw, float sim)
        {
            _hero.TickControlAndAction(raw, sim);
            _hero.TickLocomotionAndResources(sim);
            _hero.TickPresentation(sim, sim > 0f ? 1f : 0f);
        }
    }
}
#endif
