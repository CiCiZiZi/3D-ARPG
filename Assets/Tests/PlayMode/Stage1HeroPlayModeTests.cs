#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEditor;
using UnityEditor.Animations;
using NUnit.Framework;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Object = UnityEngine.Object;

namespace Game.Tests.PlayMode
{
    public sealed class Stage1HeroPlayModeTests
    {
        private const string HeroPath = "Assets/Prefabs/Characters/Hero.prefab";

        private const string ControllerPath = "Assets/GameData/Animations/HeroLocomotion.controller";

        private const string ArtPath = "Assets/Art/Characters/Hero";

        private const string RootBonePath = "Skeleton_GRP/root_JNT";

        private const float Dt = 1f / 60f;

        private const float BoneTolerance = 0.05f;

        private Scene _scene;

        private Transform _world;

        private Character _hero;

        private PlayerInputComponent _input;

        private Animator _animator;

        private Transform _rootBone;

        private float _restY;

        [SetUp]
        public void SetUp()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);
            Assert.That(prefab, Is.Not.Null, "请先执行 Tools/3DARPG/Stage 1/Assemble Hero。");
            _scene = SceneManager.CreateScene("Stage 1 Hero presentation");
            _world = new GameObject("Hero acceptance").transform;
            _world.gameObject.SetActive(false);
            SceneManager.MoveGameObjectToScene(_world.gameObject, _scene);
            _world.position = Stage1WhiteboxPlayModeTests.FreeRegion();
            Box("Flat ground", new Vector3(0f, -0.5f, 0f), new Vector3(86f, 1f, 86f));

            var view = new GameObject("Camera");
            view.transform.SetParent(_world, false);
            view.AddComponent<Camera>();
            CameraController camera = view.AddComponent<CameraController>();
            GameObject actor = Object.Instantiate(prefab, _world, false);
            _hero = actor.GetComponent<Character>();
            _hero.UseInternalUpdate = false;
            _input = actor.GetComponent<PlayerInputComponent>();
            using (var player = new SerializedObject(actor.GetComponent<PlayerController>()))
            {
                player.FindProperty("_camera").objectReferenceValue = camera;
                player.ApplyModifiedPropertiesWithoutUndo();
            }

            _animator = actor.transform.Find("Presentation/Model").GetComponent<Animator>();
            _rootBone = _animator.transform.Find(RootBonePath);
            Assert.That(_rootBone, Is.Not.Null, "请先执行 Tools/3DARPG/Stage 1/Assemble Hero。");
            _world.gameObject.SetActive(true);
            _restY = _hero.Motor.EffectiveContactRadius - actor.GetComponent<CharacterController>().radius;
            Place();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
        }

        [Test]
        public void HeroUsesGenericAvatarAndSixUrpMaterials()
        {
            Assert.That(_animator.isInitialized, Is.True);
            Assert.That(_animator.avatar, Is.EqualTo(AssetDatabase.LoadAssetAtPath<Avatar>($"{ArtPath}/Model/PlayerGenericAvatar.asset")));
            Assert.That(_animator.avatar.isValid, Is.True);
            Assert.That(_animator.avatar.isHuman, Is.False);
            Assert.That(_animator.applyRootMotion, Is.False);
            Assert.That(_animator.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(_animator.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(_animator.transform.GetComponent<CharacterAnimationComponent>(), Is.SameAs(_hero.Animation));
            Assert.That(_animator.transform.Find("Facing"), Is.Null);
            Assert.That(_animator.transform.GetComponent<MeshRenderer>(), Is.Null);
            int layer = LayerMask.NameToLayer("Character");
            foreach (Transform part in _hero.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(part.gameObject.layer, Is.EqualTo(layer), part.name);
            }

            Transform geometry = _animator.transform.Find("model_GRP");
            Assert.That(geometry, Is.Not.Null);
            SkinnedMeshRenderer[] renderers = geometry.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(renderers, Has.Length.EqualTo(6));
            AssertMaterial(renderers, "body_MDL", "baseMaleBodyWhiteSkinDiff");
            AssertMaterial(renderers, "head_MDL", "headATypeADiff");
            AssertMaterial(renderers, "eyes_MDL", "eyesATypeADiff");
            AssertMaterial(renderers, "teeth_MDL", "teethADiff");
            AssertMaterial(renderers, "Skirt_MDL", "skirtDefaultDiff");
            AssertMaterial(renderers, "eyeShadows_MDL", "eyeShadowDiff", transparent: true);
            AssertFeetAtRoot(Array.Find(renderers, part => part.sharedMaterial.name == "body_MDL"));
        }

        [Test]
        public void ControllerUsesTheTwelveNormalizedClipsAndFixedTransitions()
        {
            var controller = (AnimatorController)_animator.runtimeAnimatorController;
            Assert.That(AssetDatabase.GetAssetPath(controller), Is.EqualTo(ControllerPath));
            Assert.That(Array.ConvertAll(controller.parameters, parameter => parameter.name),
                Is.EqualTo(new[] { "Speed", "Lean", "Direction", "Grounded", "Stealth" }));
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            ChildAnimatorState[] states = machine.states;
            Assert.That(Array.ConvertAll(states, child => child.state.name),
                Is.EquivalentTo(new[] { "Ground", "Stealth", "AirborneStart", "AirborneLoop" }));
            Assert.That(machine.defaultState.name, Is.EqualTo("Ground"));
            ChildMotion[] ground = AssertBlend(machine.defaultState.motion, "Speed", new[] { 0f, 1.5f, 3f, 6f },
                "idle", "walk", "Jog Lean", "Run Lean");
            AssertBlend(ground[2].motion, "Lean", new[] { -1f, 0f, 1f }, "jogLeanR45", "jog", "jogLeanL45");
            AssertBlend(ground[3].motion, "Lean", new[] { -0.8f, 0f, 0.8f }, "runLeanR45", "run", "runLeanL45");
            AssertBlend(FindState(states, "Stealth").motion, "Speed", new[] { 0f, 1.75f }, "sneakIdle", "sneakWalk");
            Assert.That(FindState(states, "AirborneStart").motion.name, Is.EqualTo("loopIn"));
            Assert.That(FindState(states, "AirborneLoop").motion.name, Is.EqualTo("loop"));
            AssertTransitions(states);

            AnimationClip[] clips = controller.animationClips;
            Assert.That(clips, Has.Length.EqualTo(12));
            foreach (AnimationClip clip in clips)
            {
                Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo($"{ArtPath}/Animations/{clip.name}.anim"));
                Assert.That(clip.isLooping, Is.EqualTo(clip.name != "loopIn"), clip.name);
                if (clip.name == "jogLeanL45" || clip.name == "jogLeanR45" || clip.name == "runLeanL45" || clip.name == "runLeanR45"
                    || clip.name == "loopIn" || clip.name == "loop")
                {
                    AssertRootCurves(clip);
                }
            }
        }

        [TestCase(-1, "runLeanL45")]
        [TestCase(1, "runLeanR45")]
        public void SprintTurnKeepsRootBoneAtTheModelOrigin(int turn, string leanClip)
        {
            for (int frame = 0; frame < 90; frame++)
            {
                Step(Vector2.up);
                AssertRootBone("直线冲刺", frame);
            }

            Assert.That(_hero.Motor.ActualVelocity.magnitude, Is.EqualTo(6f).Within(0.03f));
            Assert.That(_hero.Animation.SpeedTarget, Is.EqualTo(6f).Within(0.03f));
            float peak = 0f;
            var activeClips = new List<AnimatorClipInfo>();
            bool sampledLean = false;
            for (int frame = 1; frame <= 42; frame++)
            {
                float angle = turn * frame * 3f * Mathf.Deg2Rad;
                Step(new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)));
                Assert.That(_hero.Motor.Supported, Is.True);
                peak = Mathf.Max(peak, -turn * _animator.GetFloat("Lean"));
                _animator.GetCurrentAnimatorClipInfo(0, activeClips);
                AssertRootBone(leanClip, frame);
                sampledLean |= activeClips.Exists(sample => sample.clip.name == leanClip && sample.weight >= 0.75f);
            }

            Assert.That(peak, Is.GreaterThanOrEqualTo(0.8f), leanClip);
            Assert.That(sampledLean, Is.True, $"冲刺转向应采样 {leanClip}。");
        }

        [TestCase(2f, true, false)]
        [TestCase(40f, false, true)]
        public void WalkingOffTheLedgeKeepsTheBoneStableAndLandingInterruptsAir(float height, bool stealth, bool expectLoop)
        {
            Box("Drop deck", new Vector3(0f, 0.5f * height, -2f), new Vector3(8f, height, 4f));
            Place(height, -1.2f);
            Step(Vector2.zero, sprint: false, crouch: stealth);
            for (int frame = 0; frame < 12; frame++)
            {
                Step(Vector2.zero, sprint: false);
            }

            string groundedState = stealth ? "Stealth" : "Ground";
            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_hero.Movement.IsStealth, Is.EqualTo(stealth), "位移层潜行状态");
            Assert.That(_animator.GetBool("Stealth"), Is.EqualTo(stealth), "Animator 潜行参数");
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).IsName(groundedState), Is.True, AnimatorStatus());
            bool sawStart = false;
            bool sawLoop = false;
            bool landed = false;
            int airFrames = 0;
            for (int frame = 0; frame < 300; frame++)
            {
                Step(Vector2.up, sprint: !stealth);
                AssertRootBone("台沿与下落", frame);
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                if (_hero.Motor.Mode == LocomotionMode.Airborne)
                {
                    airFrames++;
                    Assert.That(_animator.GetBool("Grounded"), Is.False);
                    sawStart |= state.IsName("AirborneStart");
                    sawLoop |= state.IsName("AirborneLoop");
                }
                else if (airFrames > 0)
                {
                    Assert.That(_hero.Motor.Supported, Is.True);
                    Assert.That(state.IsName(groundedState)
                        || (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).IsName(groundedState)), Is.True, AnimatorStatus());
                    landed = true;
                    break;
                }
            }

            Assert.That(airFrames, Is.GreaterThan(0), $"离台测试终点 {_hero.transform.position - _world.position}");
            Assert.That(sawStart, Is.True, $"空中 {airFrames} 帧");
            Assert.That(sawLoop, Is.EqualTo(expectLoop), $"空中 {airFrames} 帧");
            Assert.That(landed, Is.True);
        }

        [Test]
        public void RealAnimatorDoesNotChangeFiveSecondSprintRootDisplacement()
        {
            Vector3 withAnimator = CruiseWithAnimator(true);
            Vector3 withoutAnimator = CruiseWithAnimator(false);
            Assert.That(withAnimator.magnitude, Is.EqualTo(30f).Within(0.05f));
            Assert.That(withoutAnimator.magnitude, Is.EqualTo(30f).Within(0.05f));
            Assert.That(Vector3.Distance(withAnimator, withoutAnimator), Is.LessThanOrEqualTo(0.01f));
        }

        private static void AssertMaterial(SkinnedMeshRenderer[] renderers, string name, string texture, bool transparent = false)
        {
            Material expected = AssetDatabase.LoadAssetAtPath<Material>($"{ArtPath}/Materials/{name}.mat");
            Assert.That(expected, Is.Not.Null, name);
            SkinnedMeshRenderer renderer = Array.Find(renderers, part => part.sharedMaterial == expected);
            Assert.That(renderer, Is.Not.Null, name);
            Assert.That(renderer.sharedMesh, Is.Not.Null, name);
            Assert.That(renderer.sharedMaterials, Is.EqualTo(new[] { expected }), name);
            Assert.That(expected.shader, Is.Not.Null, name);
            Assert.That(expected.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"), name);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Assert.That(expected.shader.isSupported, Is.True, name);
            }

            Texture diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtPath}/Textures/{texture}.png");
            Assert.That(diffuse, Is.Not.Null, texture);
            Assert.That(expected.GetTexture("_BaseMap"), Is.EqualTo(diffuse), name);
            Assert.That(expected.GetTag("RenderType", false), Is.EqualTo(transparent ? "Transparent" : "Opaque"), name);
            Assert.That(expected.renderQueue, Is.EqualTo(transparent ? (int)RenderQueue.Transparent : (int)RenderQueue.Geometry), name);
        }

        private void AssertFeetAtRoot(SkinnedMeshRenderer body)
        {
            var mesh = new Mesh();
            try
            {
                body.BakeMesh(mesh);
                float lowest = float.PositiveInfinity;
                foreach (Vector3 vertex in mesh.vertices)
                {
                    Vector3 local = _animator.transform.InverseTransformPoint(body.transform.TransformPoint(vertex));
                    lowest = Mathf.Min(lowest, local.y);
                }

                Assert.That(lowest, Is.EqualTo(0f).Within(BoneTolerance));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private static ChildMotion[] AssertBlend(Motion motion, string parameter, float[] thresholds, params string[] childNames)
        {
            Assert.That(motion, Is.TypeOf<BlendTree>());
            var tree = (BlendTree)motion;
            Assert.That(tree.blendType, Is.EqualTo(BlendTreeType.Simple1D), tree.name);
            Assert.That(tree.blendParameter, Is.EqualTo(parameter), tree.name);
            Assert.That(tree.useAutomaticThresholds, Is.False, tree.name);
            ChildMotion[] children = tree.children;
            Assert.That(Array.ConvertAll(children, child => child.threshold), Is.EqualTo(thresholds), tree.name);
            Assert.That(Array.ConvertAll(children, child => child.motion.name), Is.EqualTo(childNames), tree.name);
            return children;
        }

        private static AnimatorState FindState(ChildAnimatorState[] states, string name)
        {
            return Array.Find(states, child => child.state.name == name).state;
        }

        private static void AssertTransitions(ChildAnimatorState[] states)
        {
            int count = 0;
            foreach (ChildAnimatorState child in states)
            {
                foreach (AnimatorStateTransition link in child.state.transitions)
                {
                    count++;
                    string edge = $"{child.state.name} → {link.destinationState.name}";
                    bool automatic = child.state.name == "AirborneStart" && link.destinationState.name == "AirborneLoop";
                    Assert.That(link.hasExitTime, Is.EqualTo(automatic), edge);
                    if (automatic)
                    {
                        Assert.That(link.exitTime, Is.EqualTo(1f), edge);
                    }

                    Assert.That(link.hasFixedDuration, Is.True, edge);
                    Assert.That(link.duration, Is.InRange(0.10f, 0.15f), edge);
                    Assert.That(link.interruptionSource, Is.EqualTo(TransitionInterruptionSource.Destination), edge);
                    bool toGround = link.destinationState.name == "Ground" || link.destinationState.name == "Stealth";
                    AnimatorCondition grounded = Array.Find(link.conditions, condition => condition.parameter == "Grounded");
                    Assert.That(grounded.mode, Is.EqualTo(toGround ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot), edge);
                    if (toGround)
                    {
                        AnimatorCondition stealth = Array.Find(link.conditions, condition => condition.parameter == "Stealth");
                        Assert.That(stealth.mode, Is.EqualTo(link.destinationState.name == "Stealth"
                            ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot), edge);
                    }
                }
            }

            Assert.That(count, Is.EqualTo(9));
        }

        private static void AssertRootCurves(AnimationClip clip)
        {
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
            Assert.That(Array.Exists(bindings, binding => binding.path == RootBonePath
                && binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal)), Is.False, clip.name);
            Assert.That(Array.Exists(bindings, binding => binding.path == RootBonePath
                && (binding.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal)
                    || binding.propertyName.StartsWith("localEulerAngles", StringComparison.Ordinal))), Is.True, clip.name);
        }

        private void AssertRootBone(string phase, int frame)
        {
            Vector3 position = _rootBone.localPosition;
            Assert.That(position.magnitude, Is.LessThanOrEqualTo(BoneTolerance), $"{phase}，第 {frame} 帧，根骨 {position}");
        }

        private string AnimatorStatus()
        {
            AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
            AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
            float transition = _animator.GetAnimatorTransitionInfo(0).normalizedTime;
            string[] states = { "Ground", "Stealth", "AirborneStart", "AirborneLoop" };
            return $"当前 {Array.Find(states, current.IsName)} {current.normalizedTime:0.000}，"
                + $"下一状态 {Array.Find(states, next.IsName)} {next.normalizedTime:0.000}，过渡 {transition:0.000}";
        }

        private Vector3 CruiseWithAnimator(bool enabled)
        {
            Place();
            _animator.enabled = enabled;
            for (int frame = 0; frame < 90; frame++)
            {
                Step(Vector2.up);
            }

            Vector3 start = _hero.transform.position;
            for (int frame = 0; frame < 5 * 60; frame++)
            {
                Step(Vector2.up);
            }

            return _hero.transform.position - start;
        }

        private void Box(string name, Vector3 center, Vector3 size)
        {
            var box = new GameObject(name);
            box.transform.SetParent(_world, false);
            box.transform.localPosition = center;
            box.layer = LayerMask.NameToLayer("WorldStatic");
            box.AddComponent<BoxCollider>().size = size;
        }

        private void Place(float height = 0f, float z = 0f)
        {
            Physics.SyncTransforms();
            _hero.Motor.Teleport(_world.position + new Vector3(0f, height + _restY, z));
            _hero.ResetCharacter();
            _animator.Rebind();
            _hero.Animation.ResetComponent();
            _animator.Update(0f);
        }

        private void Step(Vector2 axis, bool sprint = true, bool crouch = false)
        {
            _input.InjectSnapshot(axis, sprint, crouch);
            float simDt = _hero.AdvanceLocalTime(Dt);
            _hero.TickControlAndAction(Dt, simDt);
            _hero.TickLocomotionAndResources(simDt);
            _hero.TickPresentation(simDt, 1f);
            if (_animator.enabled)
            {
                _animator.Update(simDt);
            }
        }
    }
}
#endif
