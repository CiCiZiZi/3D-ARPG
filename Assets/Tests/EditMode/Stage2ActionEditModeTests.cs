using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Object = UnityEngine.Object;

namespace Game.Tests.EditMode
{
    public sealed class Stage2ActionEditModeTests
    {
        private const float Dt = 1f / 60f;

        private GameObject _root;

        private GameObject _floor;

        private GameObject _view;

        private GameObject _props;

        private Camera _camera;

        private TargetingConfig _targetConfig;

        private MovementConfig _movementConfig;

        private ActionConfig _config;

        private DodgeConfig _dodge;

        private JumpConfig _jump;

        private StaminaConfig _resource;

        private Character _hero;

        private PlayerInputComponent _input;

        private StubTestAction _stub;

        private CharacterActionComponent Actions => _hero.Actions;

        private CharacterStaminaComponent Stamina => _hero.Stamina;

        [SetUp]
        public void SetUp()
        {
            _movementConfig = ScriptableObject.CreateInstance<MovementConfig>();
            _config = ScriptableObject.CreateInstance<ActionConfig>();
            _dodge = ScriptableObject.CreateInstance<DodgeConfig>();
            _jump = ScriptableObject.CreateInstance<JumpConfig>();
            _resource = ScriptableObject.CreateInstance<StaminaConfig>();
            _floor = new GameObject("Step 2.1 floor");
            BoxCollider floor = _floor.AddComponent<BoxCollider>();
            floor.size = new Vector3(400f, 1f, 400f);
            floor.center = Vector3.down * (0.5f + _movementConfig.SkinWidth);
            Physics.SyncTransforms();
            _props = new GameObject("Stage 2 test geometry");
            _targetConfig = ScriptableObject.CreateInstance<TargetingConfig>();
            _view = new GameObject("Stage 2 camera");
            _view.transform.SetPositionAndRotation(Vector3.up * 30f, Quaternion.Euler(90f, 0f, 0f));
            _camera = _view.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 30f;
            _camera.aspect = 1f;
            CameraController camera = _view.AddComponent<CameraController>();
            _root = new GameObject("Step 2.1 hero");
            _root.SetActive(false);
            CharacterMovementComponent movement = _root.AddComponent<CharacterMovementComponent>();
            Assign(movement, "_config", _movementConfig);
            _root.AddComponent<CharacterRotationComponent>();
            _root.AddComponent<CharacterMotorComponent>();
            Assign(_root.AddComponent<PlayerController>(), "_camera", camera);
            _input = _root.GetComponent<PlayerInputComponent>();
            CharacterActionComponent actions = _root.AddComponent<CharacterActionComponent>();
            Assign(actions, "_config", _config);
            Assign(actions, "_dodgeConfig", _dodge);
            Assign(actions, "_jumpConfig", _jump);
            Assign(_root.AddComponent<CharacterStaminaComponent>(), "_config", _resource);
            CharacterTargetingComponent targeting = _root.AddComponent<CharacterTargetingComponent>();
            Assign(targeting, "_config", _targetConfig);
            Assign(targeting, "_camera", _camera);
            _hero = _root.AddComponent<Character>();
            _hero.UseInternalUpdate = false;
            _root.SetActive(true);
            if (!movement.IsInitialized)
            {
                _hero.InitializeComponents();
            }

        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_props);
            Object.DestroyImmediate(_targetConfig);
            Object.DestroyImmediate(_view);
            Object.DestroyImmediate(_floor);
            Object.DestroyImmediate(_resource);
            Object.DestroyImmediate(_jump);
            Object.DestroyImmediate(_dodge);
            Object.DestroyImmediate(_config);
            Object.DestroyImmediate(_movementConfig);
        }

        [TestCase(0.249f, true)]
        [TestCase(0.250f, true)]
        [TestCase(0.251f, false)]
        public void SharedReleaseUsesInclusiveRawTimeBoundary(float duration, bool tap)
        {
            Inject(sprint: true);
            Assert.That(_input.Sample(Dt).RunHeld, Is.False);
            Inject();
            CharacterControlInput release = _input.Sample(duration);
            Assert.That(release.TapReleased, Is.EqualTo(tap));
            Assert.That(release.RunHeld, Is.False);
            Assert.That(_input.Sample(0f).TapReleased, Is.False);
            Assert.That(_input.Sample(Dt).TapReleased, Is.False);
        }

        [Test]
        public void DedicatedAndSharedEdgesReplayInOrderAndSubmitOnlyOnce()
        {
            RegisterStubActions();
            Inject(sprint: true);
            _input.Sample(Dt);
            CharacterControlInput shortHold = _input.Sample(0.125f);
            Assert.That(shortHold.IsBlockingRun(true), Is.True);
            Assert.That(shortHold.IsBlockingRun(false), Is.False);
            Assert.That(_input.Sample(0.125f).HeldOverThreshold, Is.False);
            Assert.That(_input.Sample(0.001f).HeldOverThreshold, Is.True);
            Inject();
            Inject(sprint: true);
            Inject(dodge: true);
            Frame(Dt);
            CharacterControlInput sample = _hero.Controller.CurrentInput;
            Assert.That(sample.TapReleased && sample.DedicatedDodgePressed, Is.True);
            Assert.That(sample.RunHeld, Is.False);
            Assert.That(_stub.Starts, Is.EqualTo(1));
            Frame(Dt);
            Assert.That(_hero.Controller.CurrentInput.DedicatedDodgePressed, Is.False);
            Assert.That(Actions.PendingRequest, Is.Null);
            _input.InjectSnapshot(Vector2.right, true, false);
            Frame(Dt);
            Assert.That(_hero.Movement.Gait, Is.EqualTo(Gait.Run));
            Assert.That(_hero.Controller.CurrentInput.TapReleased, Is.False);
        }

        [Test]
        public void HardwareControlSharedByTwoBindingsBelongsToSprint()
        {
            var devices = new InputTestFixture();
            devices.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            var deviceRoot = new GameObject("Shared hardware input");
            deviceRoot.SetActive(false);
            try
            {
                InputActionMap map = asset.AddActionMap("Player");
                map.AddAction("Move", InputActionType.Value);
                map.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
                map.AddAction("Crouch", InputActionType.Button);
                map.AddAction("Jump", InputActionType.Button);
                map.AddAction("Previous", InputActionType.Button);
                map.AddAction("Next", InputActionType.Button);
                InputAction dodge = map.AddAction("Dodge", InputActionType.Button, "<Keyboard>/leftShift");
                dodge.AddBinding("<Keyboard>/leftCtrl");
                PlayerInputComponent input = deviceRoot.AddComponent<PlayerInputComponent>();
                Assign(input, "_actions", asset);
                deviceRoot.SetActive(true);
                input.ConfigureStage2Input(_dodge);
                devices.Press(keyboard.leftShiftKey);
                Assert.That(input.Sample(Dt).DedicatedDodgePressed, Is.False);
                devices.Release(keyboard.leftShiftKey);
                Assert.That(input.Sample(0.125f).TapReleased, Is.True);
                devices.Press(keyboard.leftCtrlKey);
                devices.Release(keyboard.leftCtrlKey);
                Assert.That(input.Sample(Dt).DedicatedDodgePressed, Is.True);
                Assert.That(input.Sample(Dt).DedicatedDodgePressed, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(deviceRoot);
                Object.DestroyImmediate(asset);
                devices.TearDown();
            }
        }

        [Test]
        public void OverflowResynchronizesAllHeldButtonsUntilReleased()
        {
            for (int index = 0; index < 33; index++)
            {
                Inject(sprint: index % 2 == 0);
            }

            Assert.That(_input.Sample(Dt).TapReleased, Is.False);
            Assert.That(_input.EdgeOverflowCount, Is.EqualTo(1));
            Assert.That(_input.Sample(0.30f).HeldOverThreshold, Is.False);
            Inject();
            Assert.That(_input.Sample(Dt).TapReleased, Is.False);
            Inject(sprint: true);
            Inject();
            Assert.That(_input.Sample(Dt).TapReleased, Is.True);
        }

        [Test]
        public void HitstopAcceptsInputAndPauseRequiresReleaseAcrossResume()
        {
            RegisterStubActions();
            _hero.TriggerHitstop(0.40f);
            Inject(sprint: true);
            ClockFrame(0.10f);
            Inject();
            ClockFrame(0.10f);
            Assert.That(Actions.PendingRequest.Value.Kind, Is.EqualTo(ActionRequestKind.Dodge));
            ClockFrame(0.19f);
            Assert.That(_stub.Starts, Is.Zero);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(50f));
            Assert.That(_hero.Motor.SubmissionCount, Is.Zero);
            ClockFrame(0.02f);
            Assert.That(_stub.Starts, Is.EqualTo(1));
            Assert.That(_hero.Motor.SubmissionCount, Is.EqualTo(1));
            Frame(0.22f);
            Inject(sprint: true, dodge: true, jump: true, locked: true, crouch: true, switches: 3);
            Frame(Dt, 0f);
            Assert.That(Actions.PendingRequest.HasValue, Is.True);
            _hero.SetGameplayPaused(true);
            Assert.That(Actions.PendingRequest, Is.Null);
            float elapsed = _stub.Elapsed;
            Frame(0.6f);
            _hero.SetGameplayPaused(false);
            Frame(Dt);
            CharacterControlInput sample = _hero.Controller.CurrentInput;
            Assert.That(_stub.Elapsed, Is.EqualTo(elapsed + Dt).Within(1e-6f));
            Assert.That(sample.TapReleased || sample.DedicatedDodgePressed || sample.ManualJumpPressed || sample.LockPressed, Is.False);
            Assert.That(sample.TargetSwitchButtons, Is.Zero);
            Assert.That(sample.HeldOverThreshold, Is.False);
            Assert.That(Actions.PendingRequest, Is.Null);
            Inject();
            Frame(0.30f);
            Assert.That(_hero.Controller.CurrentInput.TapReleased, Is.False);
            Assert.That(_stub.Starts, Is.EqualTo(1));
            Inject(dodge: true);
            Frame(Dt, 0f);
            Assert.That(Actions.PendingRequest.HasValue, Is.True);
        }

        [Test]
        public void SingleSlotKeepsLastEqualPriorityAndRejectsLowerPriority()
        {
            RegisterStubActions();
            StartQuickStep(0.20f);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.AutoJump, 10)), Is.True);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.True);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.QuickStep)), Is.True);
            ActionRequest later = new ActionRequest(ActionRequestKind.Dodge, DodgeVariant.QuickStep, ActionTypeFlags.QuickDodge,
                30, Vector3.left, 0.04d, 0);
            Assert.That(Actions.TrySubmit(in later), Is.True);
            Assert.That(Actions.PendingRequest.Value.Direction, Is.EqualTo(Vector3.left));
            ActionRequest derived = new ActionRequest(ActionRequestKind.FastRollFromQuickStep, DodgeVariant.FastRoll,
                ActionTypeFlags.Dodge, 40, Vector3.forward, 0.20d, Actions.ActiveExecutionId);
            Assert.That(Actions.TrySubmit(in derived), Is.True);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.False);
            Assert.That(Actions.PendingRequest.Value.Priority, Is.EqualTo(40));
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(42f));
        }

        [TestCase(0.249f, true)]
        [TestCase(0.250f, false)]
        public void PendingTtlUsesStepStartAndLowerPriorityCannotRenewIt(float age, bool survives)
        {
            RegisterStubActions();
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.True);
            Frame(0.125f);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.NormalRoll)), Is.True);
            Frame(age);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.AutoJump, 10)), Is.EqualTo(!survives));
            Frame(Dt);
            Assert.That(Actions.PendingRequest.Value.Priority, Is.EqualTo(survives ? 30 : 10));
        }

        [TestCase(0.249f, true)]
        [TestCase(0.250f, false)]
        public void QueuedRequestExpiresAtExactlyOneQuarterSecond(float age, bool survives)
        {
            RegisterStubActions();
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(0.125f);
            Actions.TrySubmit(Request(ActionRequestKind.AutoJump, 10));
            Frame(age);
            Frame(Dt);
            Assert.That(Actions.PendingRequest.HasValue, Is.EqualTo(survives));
        }

        [Test]
        public void EnterDeathAndResetClearSlotsWithoutRewindingExecutionIds()
        {
            RegisterStubActions();
            _stub.QueueOnEnter = true;
            _stub.ClearOnEnter = true;
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(Dt);
            Assert.That(_stub.QueuedInsideStart, Is.True);
            Assert.That(Actions.PendingRequest, Is.Null);
            ulong first = Actions.ActiveExecutionId;
            Actions.TrySubmit(Request(ActionRequestKind.AutoJump, 10));
            _hero.HandleDied();
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Actions.PendingRequest, Is.Null);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.False);
            _hero.ResetCharacter();
            _stub.ClearOnEnter = false;
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(Dt);
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(first + 1));
            Assert.That(Actions.PendingRequest.HasValue, Is.True);
            _hero.ResetCharacter();
            Assert.That(Actions.PendingRequest, Is.Null);
            Assert.That(_stub.Cancels, Is.EqualTo(2));
        }

        [Test]
        public void FailedReplacementKeepsExecutionAndEveryPositiveStepSubmitsOneMotion()
        {
            RegisterStubActions();
            _stub.Interruptible = true;
            _stub.Lifetime = 0.125f;
            _stub.OverrideMotion = true;
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(0.03125f);
            ulong first = Actions.ActiveExecutionId;
            Assert.That(Actions.GetPresentationSnapshot().ActiveExecutionId, Is.EqualTo(first));
            _stub.Admitted = false;
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(0.03125f);
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(first));
            Assert.That(Actions.PendingRequest, Is.Null);
            Assert.That(_stub.Cancels, Is.Zero);
            _stub.Admitted = true;
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(0.0625f);
            Assert.That(Actions.GetPresentationSnapshot().ActiveExecutionId, Is.EqualTo(first + 1));
            Assert.That(_stub.Cancels, Is.EqualTo(1));
            Frame(0.0625f);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            ActionPresentationSnapshot terminal = Actions.GetPresentationSnapshot();
            Assert.That(terminal.ExecutionId, Is.EqualTo(first + 1));
            Assert.That(terminal.ActiveExecutionId, Is.Zero);
            Assert.That(terminal.Elapsed, Is.EqualTo(_stub.Lifetime));
            Actions.CancelCurrent(ActionCancelReason.Reset);
            Actions.CancelCurrent(ActionCancelReason.Reset);
            Frame(Dt, 0f);
            Assert.That(_stub.Ends, Is.EqualTo(1));
            Assert.That(_stub.Cancels, Is.EqualTo(1));
            Assert.That(_stub.Ticks, Is.EqualTo(4));
            Assert.That(_hero.Motor.SubmissionCount, Is.EqualTo(4));
        }

        [TestCase(0.35f, WeightClass.Fast, 6.60f, 21f)]
        [TestCase(0.3501f, WeightClass.Normal, 6f, 17.5f)]
        [TestCase(0.60f, WeightClass.Normal, 6f, 17.5f)]
        [TestCase(0.6001f, WeightClass.Heavy, 5.40f, 14f)]
        [TestCase(1.00f, WeightClass.Heavy, 5.40f, 14f)]
        [TestCase(1.0001f, WeightClass.Encumbered, 2.125f, 10.5f)]
        public void WeightBoundarySetsSteadySpeedAndHalfSecondRecovery(float ratio, WeightClass weight, float speed, float increment)
        {
            RegisterStubActions();
            Assert.That(ActionConfig.ClassifyWeight(ratio), Is.EqualTo(weight));
            _hero.SetWeightClassOverride(ActionConfig.ClassifyWeight(ratio));
            _input.InjectSnapshot(Vector2.up, true, false);
            Frames(120);
            Assert.That(_hero.Motor.PlanarActualVelocity.magnitude, Is.EqualTo(speed).Within(0.03f));
            if (weight == WeightClass.Encumbered)
            {
                _input.InjectSnapshot(Vector2.up, false, false);
                Frames(120);
                Assert.That(_hero.Motor.PlanarActualVelocity.magnitude, Is.EqualTo(1.70f).Within(0.03f));
                Assert.That(Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.FatRoll)), Is.False);
            }

            Assert.That(Stamina.TrySpendStartup(40f, 0f, 57, false), Is.True);
            Stamina.ReleaseActionFreeze(57);
            Frame(0.50f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(10f + increment).Within(0.05f));
            _hero.ResetCharacter();
            Assert.That(_hero.WeightClass, Is.EqualTo(weight));
            Assert.That(_hero.Movement.MovementWeightMultiplier, Is.EqualTo(_config.GetWeightProfile(weight).SpeedMultiplier));
        }

        [Test]
        public void WeightChangeDropsOnlyUnstartedDodgeAndPreservesActiveSnapshot()
        {
            RegisterStubActions();
            StartQuickStep(0.20f);
            Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.QuickStep));
            _hero.SetWeightClassOverride(WeightClass.Heavy);
            Frame(Dt, 0f);
            Assert.That(Actions.PendingRequest, Is.Null);
            Assert.That(Actions.GetPresentationSnapshot().Variant, Is.EqualTo(DodgeVariant.QuickStep));
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.True);
            _hero.SetWeightClassOverride(WeightClass.Normal);
            Frame(Dt, 0f);
            Assert.That(Actions.PendingRequest.Value.Kind, Is.EqualTo(ActionRequestKind.ManualJump));
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(42f));
        }

        [TestCase(false, 50f)]
        [TestCase(true, 40f)]
        public void OneSecondOfSteadySprintChargesOnlyInCombat(bool inCombat, float expected)
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Frames(60);
            Stamina.SetCombatOverride(inCombat);
            Frames(60);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(expected).Within(0.05f));
        }

        [Test]
        public void WallAndExactDisplacementGateDoNotChargeSprint()
        {
            var wall = new GameObject("Sprint wall");
            try
            {
                BoxCollider collider = wall.AddComponent<BoxCollider>();
                collider.center = Vector3.up + Vector3.forward;
                collider.size = new Vector3(4f, 3f, 0.5f);
                Physics.SyncTransforms();
                _input.InjectSnapshot(Vector2.up, true, false);
                Frames(60);
                Stamina.SetCombatOverride(true);
                Frames(60);
                Assert.That(_hero.Motor.LastDisplacement.sqrMagnitude, Is.LessThan(1e-8f));
                Assert.That(Stamina.CurrentStamina, Is.EqualTo(50f));
            }
            finally
            {
                Object.DestroyImmediate(wall);
            }

            float gate = 6554f / 65536f;
            Assert.That(CharacterStaminaComponent.PassesRunDisplacementGate(Vector3.up * gate, gate, gate), Is.False);
            Assert.That(CharacterStaminaComponent.PassesRunDisplacementGate(Vector3.up * (gate + 1e-6f), gate, gate), Is.True);
            Assert.That(CharacterStaminaComponent.PassesRunDisplacementGate(Vector3.one, 1e-5f, gate), Is.False);
        }

        [TestCase(4f, -4f, 0.666f, 0.625f, 1.283f)]
        [TestCase(50f, 42f, 0.400f, 0.359f, 1.017f)]
        public void StartupFreezeWaitsForRecoveryWindowThenTransfersAtEnd(float initial, float balance,
            float actionFreeze, float remainder, float firstRecovery)
        {
            RegisterStubActions();
            SeedBalance(initial);
            StartQuickStep(0.617f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(balance).Within(1e-5f));
            Assert.That(Stamina.GeneralFreeze, Is.Zero);
            Assert.That(Stamina.ActionFreeze, Is.EqualTo(actionFreeze).Within(0.001f));
            Frame(0.041f);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Stamina.ActionFreeze, Is.Zero);
            Assert.That(Stamina.GeneralFreeze, Is.EqualTo(remainder).Within(0.001f));
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(balance).Within(1e-5f));
            Frame(firstRecovery - 0.658f - 0.001f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(balance).Within(1e-5f));
            Frame(0.002f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(balance + 0.001f * 42f).Within(0.0001f));
        }

        [Test]
        public void OneLongStepSlicesBothRecoveryWindowAndNaturalEnd()
        {
            RegisterStubActions();
            SeedBalance(4f);
            StartQuickStep(1.383f);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(-4f + 0.1f * 42f).Within(0.001f));
        }

        [Test]
        public void RunLatchRequiresStrictUnlockAndClearsOnReleaseOrInfinite()
        {
            Stamina.SetRunButtonHeld(true);
            Stamina.TrySpendStartup(50f, 0f, 1, false);
            Assert.That(Stamina.DisableRun, Is.True);
            Assert.That(Stamina.ActionFreeze, Is.EqualTo(0.55f));
            Assert.That(Stamina.CanStartCost(8f), Is.False);
            Assert.That(Stamina.CanStartCost(0f), Is.True);
            Stamina.ReleaseActionFreeze(1);
            Stamina.Tick(0.55f);
            Stamina.Tick(10f / 35f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(10f));
            Assert.That(Stamina.DisableRun, Is.True);
            Stamina.Tick(0.01f / 35f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(10.01f).Within(1e-5f));
            Assert.That(Stamina.DisableRun, Is.False);
            Stamina.TrySpendStartup(12f, 0f, 2, false);
            Assert.That(Stamina.DisableRun, Is.True);
            Stamina.SetRunButtonHeld(false);
            Assert.That(Stamina.DisableRun, Is.False);
            Stamina.SetRunButtonHeld(true);
            Assert.That(Stamina.DisableRun, Is.True);
            Stamina.SetInfiniteStamina(true);
            Assert.That(Stamina.DisableRun, Is.False);
            float before = Stamina.CurrentStamina;
            Assert.That(Stamina.TrySpendStartup(8f, 0.4f, 3, false), Is.True);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(before));
        }

        [Test]
        public void ExhaustingSprintUsesGeneralClockAndDoesNotRecoverOnChargeStep()
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Frames(60);
            SeedBalance(0.125f);
            Stamina.SetCombatOverride(true);
            Frame(0.025f);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(-0.125f).Within(1e-5f));
            float penalty = Mathf.Lerp(0.55f, 2f, 0.125f / 50f);
            Assert.That(Stamina.GeneralFreeze, Is.EqualTo(penalty - 0.025f).Within(1e-5f));
            Assert.That(Stamina.ActionFreeze, Is.Zero);
            Assert.That(Stamina.DisableRun, Is.True);
        }

        [Test]
        public void OverrideCoexistsWithBlockAndHandoffUsesMeasuredVelocity()
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Stamina.SetCombatOverride(true);
            _hero.TickControlAndAction(Dt, Dt);
            _hero.Movement.BlockMoveThisFrame();
            _hero.Movement.LimitSpeedThisFrame(2f);
            _hero.Movement.SetOverrideVelocityThisFrame(Vector3.right * 6f, Vector3.forward * 40f);
            _hero.Movement.AddDisplacementThisFrame(Vector3.forward * 0.10f);
            int before = _hero.Motor.SubmissionCount;
            _hero.TickLocomotionAndResources(Dt);
            Assert.That(_hero.Motor.SubmissionCount, Is.EqualTo(before + 1));
            Assert.That(_hero.Motor.LastSubmittedStep.PlanarDisplacement.x, Is.EqualTo(6f * Dt).Within(1e-6f));
            Assert.That(_hero.Motor.LastSubmittedStep.ExtraDisplacement.z, Is.EqualTo(0.10f));
            Assert.That(_hero.Movement.PlanarVelocity.z, Is.EqualTo(40f));
            Assert.That(_hero.Movement.IsOrdinarySprintStep, Is.False);
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(50f));
            Assert.That(_hero.Movement.TurnMatch.StartedSide, Is.EqualTo(TurnMatch.Side.None));
            Vector3 measured = _hero.Motor.PlanarActualVelocity;
            _input.InjectSnapshot(Vector2.zero, false, false);
            Frame(Dt);
            Vector3 next = _hero.Movement.PlanarVelocity;
            Assert.That(Vector3.Distance(_hero.Motor.LastSubmittedStep.PlanarDisplacement, (measured + next) * (0.5f * Dt)),
                Is.LessThan(1e-5f));
            Assert.That(_hero.Motor.LastSubmittedStep.ExtraDisplacement, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void FacingUsesLastValidActionSlotThenLockThenMovement()
        {
            CharacterRotationComponent rotation = _hero.Rotation;
            _hero.Movement.SetFacingThisFrame(Vector3.back);
            rotation.RequestFacingThisFrame(FacingSource.Action, Vector3.left, 30f);
            rotation.RequestFacingThisFrame(FacingSource.LockOn, Vector3.left, 900f);
            rotation.RequestFacingThisFrame(FacingSource.Action, Vector3.right, 90f);
            rotation.RequestFacingThisFrame(FacingSource.Action, Vector3.zero, 720f);
            rotation.Tick(0.1f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(9f).Within(0.001f));
            rotation.BeginFrameIntent();
            rotation.RequestFacingThisFrame(FacingSource.LockOn, Vector3.right, 900f);
            rotation.Tick(0.1f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(81f).Within(0.001f));
            rotation.BlockTurnThisFrame();
            rotation.Tick(0.1f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(81f).Within(0.001f));
            rotation.BeginFrameIntent();
            rotation.Tick(0.1f);
            Assert.That(rotation.YawDegrees, Is.EqualTo(153f).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ControlledMotorPublishesPairedLandingAndRetainsSourceAfterDrive(bool highDrop)
        {
            RegisterStubActions();
            _stub.DrivesJump = true;
            _stub.Lifetime = _jump.InAirSeconds;
            CharacterMotorComponent motor = _hero.Motor;
            float launch = motor.FootPosition.y;
            if (highDrop)
            {
                _floor.transform.position = Vector3.down * 20f;
                Physics.SyncTransforms();
            }

            int departures = 0;
            int arrivals = 0;
            ulong callbackSource = 0;
            float landingFoot = 0f;
            motor.LeftGround += () => departures++;
            motor.Landed += sample =>
            {
                arrivals++;
                callbackSource = motor.JumpEpisodeExecutionId;
                landingFoot = motor.FootPosition.y;
                Assert.That(motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
                Assert.That(motor.LastStepSeconds, Is.GreaterThan(0f));
            };
            Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20));
            Frame(0.001f);
            ulong id = Actions.ActiveExecutionId;
            Assert.That(motor.JumpEpisodeExecutionId, Is.EqualTo(id).And.Not.Zero);
            Assert.That(motor.VerticalSpeed, Is.EqualTo(3.97f).Within(0.01f));
            float apex = motor.FootPosition.y;
            bool handedOff = false;
            for (int index = 0; index < 300 && arrivals == 0; index++)
            {
                Frame(0.01f);
                apex = Mathf.Max(apex, motor.FootPosition.y);
                if (Actions.ActiveExecutionId == 0 && motor.Mode == LocomotionMode.Airborne)
                {
                    handedOff = true;
                    Assert.That(motor.IsSourceFalling, Is.True);
                    Assert.That(motor.JumpEpisodeExecutionId, Is.EqualTo(id));
                }
            }

            Assert.That(apex - launch, Is.EqualTo(0.368196f).Within(0.02f));
            Assert.That(handedOff, Is.EqualTo(highDrop));
            Assert.That(departures, Is.EqualTo(1));
            Assert.That(arrivals, Is.EqualTo(1));
            Assert.That(callbackSource, Is.EqualTo(id));
            Assert.That(motor.JumpEpisodeExecutionId, Is.Zero);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            JumpLandingSnapshot landing = Actions.GetLandingSnapshot();
            Assert.That(landing.SourceExecutionId, Is.EqualTo(id));
            Assert.That(landing.Sample.SourceDrop, Is.EqualTo(Mathf.Max(0f, launch - landingFoot)).Within(1e-5f));
            Assert.That(landing.Sample.SourceDrop, Is.EqualTo(landing.Sample.GeometricDrop));
            Assert.That(landing.Sample.GeometricDrop, Is.EqualTo(highDrop ? 20f : 0f).Within(0.02f));
            Assert.That(landing.Sample.Band, Is.EqualTo(highDrop ? FallBand.Lethal : FallBand.Safe));
        }

        [Test]
        public void GravitySplitsAtTerminalSpeedInsideLinearWeightSegment()
        {
            float speed = -24f;
            float displacement = CharacterMotorComponent.IntegrateJumpGravity(ref speed, 10d, 25d, 0d, 2d, 1d);
            double tau = Math.Sqrt(0.1d);
            double expected = -24d * tau - 10d * tau * tau * tau / 3d - 25d * (1d - tau);
            Assert.That(displacement, Is.EqualTo(expected).Within(1e-5f));
            Assert.That(speed, Is.EqualTo(-25f));
        }

        [Test]
        public void AttackRecoveryUsesAnchorsAndSeparateComboThresholds()
        {
            RegisterStubActions();
            _stub.Procedural = true;
            _stub.Lifetime = 2f;
            var attack = new ActionRequest(ActionRequestKind.ManualJump, DodgeVariant.None, ActionTypeFlags.Melee,
                20, Vector3.forward, 0d, 0);
            Actions.TrySubmit(in attack);
            Frame(Dt);
            Assert.That(_stub.AllowsActionQueueing(0.749f), Is.False);
            Assert.That(_stub.AllowsActionQueueing(0.75f), Is.True);
            Assert.That(_stub.CanInterruptByAction(ActionTypeFlags.Melee, 1.051f), Is.True);
            Assert.That(_stub.CanInterruptByAction(ActionTypeFlags.Dodge, 1.051f), Is.False);
            Assert.That(_stub.CanInterruptByMovement(1.181f), Is.True);
            _stub.ComboEnd = true;
            Assert.That(_stub.AllowsActionQueueing(1.069f), Is.False);
            Assert.That(_stub.AllowsActionQueueing(1.071f), Is.True);
            Assert.That(_stub.CanInterruptByAction(ActionTypeFlags.Melee, 1.499f), Is.False);
            Assert.That(_stub.CanInterruptByMovement(1.500f), Is.True);
        }

        [Test]
        public void SwitchButtonsPublishLastPressAndReportHeldMaskSeparately()
        {
            Input(buttons: 1);
            CharacterControlInput first = _input.Sample(Dt);
            Assert.That(first.TargetSwitchButtons, Is.EqualTo(1));
            Assert.That(_input.Sample(Dt).TargetSwitchButtons, Is.Zero);
            Input(buttons: 3);
            CharacterControlInput right = _input.Sample(Dt);
            Assert.That(right.TargetSwitchButtons, Is.EqualTo(2));
            Assert.That(right.TargetSwitchHeldMask, Is.EqualTo(3));
            Assert.That(right.WithoutEdges().TargetSwitchButtons, Is.Zero);
            Assert.That(right.WithoutEdges().TargetSwitchHeldMask, Is.EqualTo(3));
            Input();
            Input(buttons: 1);
            Input(buttons: 3);
            Assert.That(_input.Sample(Dt).TargetSwitchButtons, Is.EqualTo(2));
            Input();
            Input(buttons: 2);
            Input(buttons: 3);
            Assert.That(_input.Sample(Dt).TargetSwitchButtons, Is.EqualTo(1));
        }

        [TestCase(DodgeVariant.QuickStep, 0.658f, 0.200f, 0.617f, 0.183f, 0f, 0.267f, 0f, 0.657f)]
        [TestCase(DodgeVariant.FastRoll, 0.994f, 0.100f, 0.467f, 0.417f, 0f, 0.367f, 0.017f, 0.317f)]
        [TestCase(DodgeVariant.NormalRoll, 1.067f, 0.233f, 0.600f, 0.567f, 0f, 0.350f, 0.067f, 0.333f)]
        [TestCase(DodgeVariant.FatRoll, 2.500f, 0.217f, 0.967f, 0.883f, 0.017f, 0.350f, 0.150f, 0.333f)]
        public void EffectiveWindowsAndNaturalEndMatchFrozenTimeline(DodgeVariant variant, float duration, float queue,
            float free, float interrupt, float invStart, float invEnd, float phaseStart, float phaseEnd)
        {
            DodgeAction action = BeginDodge(variant, Vector3.forward);
            bool quick = variant == DodgeVariant.QuickStep;
            float[] boundaries = { 0f, queue, free, interrupt, invStart, invEnd, phaseStart, phaseEnd, 0.467f, 0.483f, duration };
            foreach (float boundary in boundaries)
            {
                foreach (float t in new[] { boundary - 0.001f, boundary })
                {
                    bool live = t >= 0f && t < duration;
                    Assert.That(action.AllowsActionQueueing(t), Is.EqualTo(live && t >= queue), $"ID 10 {t}");
                    Assert.That(action.CanInterruptByMovement(t), Is.EqualTo(live && t >= free), $"ID 2 {t}");
                    Assert.That(action.IsInvincibleAt(t), Is.EqualTo(t >= invStart && t < invEnd), $"ID 7 {t}");
                    Assert.That(action.InWindow(quick ? 31 : 35, t), Is.EqualTo(t >= phaseStart && t < phaseEnd));
                    foreach (ActionTypeFlags incoming in Enum.GetValues(typeof(ActionTypeFlags)))
                    {
                        bool typed = quick ? ((t >= interrupt && (incoming & ActionTypeFlags.Melee) != 0)
                            || (t >= 0.467f && (incoming & (ActionTypeFlags)989) != 0)
                            || (t >= 0.483f && (incoming & ActionTypeFlags.QuickDodge) != 0))
                            : (t >= interrupt && (incoming & (ActionTypeFlags.Melee | ActionTypeFlags.Dodge)) != 0);
                        Assert.That(action.CanInterruptByAction(incoming, t), Is.EqualTo(live && (t >= free || typed)),
                            $"ID 2/4 {incoming} {t}");
                    }
                }
            }

            Frame(queue - action.Elapsed);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.ManualJump, 20)), Is.True);
            Actions.ClearPendingRequest();
            Frame(duration - action.Elapsed - 0.0005f);
            Assert.That(Actions.ActiveExecutionId, Is.Not.Zero);
            Frame(0.00051f);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Actions.GetPresentationSnapshot().Elapsed, Is.EqualTo(duration).Within(0.001f));
        }

        [Test]
        public void AirborneJumpCanQueueButOrdinaryActionAndMovementCannotInterrupt()
        {
            StartManual(Dt);
            CharacterAction jump = Actions.ActiveAction;
            foreach (float t in new[] { -0.001f, 0f, 1.249f, 1.250f })
            {
                Assert.That(jump.AllowsActionQueueing(t), Is.EqualTo(t >= 0f && t < 1.25f));
                Assert.That(jump.InWindow(36, t), Is.EqualTo(t >= 0f && t < 1.25f));
                Assert.That(jump.CanInterruptByAction(ActionTypeFlags.All, t) || jump.CanInterruptByMovement(t), Is.False);
            }

            ulong source = Actions.ActiveExecutionId;
            Input(Vector2.right, dodge: true);
            Frame(Dt);
            Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Airborne));
            Assert.That(Actions.PendingRequest.Value.Kind, Is.EqualTo(ActionRequestKind.Dodge));
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(source));
        }

        [TestCase(0.349f, 79f, true, true)]
        [TestCase(0.350f, 80f, true, true)]
        [TestCase(0.351f, 79f, true, false)]
        [TestCase(0.349f, 81f, true, false)]
        [TestCase(0.349f, 79f, false, false)]
        public void FastSecondPressChecksBothInclusiveBoundariesAndPaysOnce(float age, float angle, bool enabled, bool derived)
        {
            SetFlag(_dodge, "_enableQuickStepDoubleTapToRoll", enabled);
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Input(Vector2.up, dodge: true);
            Frame(Dt, 0.21f);
            ulong first = Actions.ActiveExecutionId;
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(42f));
            Vector3 direction = AtYaw(angle);
            Input();
            Input(new Vector2(direction.x, direction.z), dodge: true);
            Frame(age, 0.001f);
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(derived ? first + 1 : first),
                $"age={age:R} direction={direction.ToString("F9")} measured={DodgeAction.PlanarAngle(Vector3.forward, _hero.Controller.WorldMoveDirection):R}");
            Assert.That(Actions.GetPresentationSnapshot().Variant, Is.EqualTo(derived ? DodgeVariant.FastRoll : DodgeVariant.QuickStep));
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(derived ? 30f : 42f));
            if (!derived)
            {
                Assert.That(Actions.PendingRequest.Value.Kind, Is.EqualTo(ActionRequestKind.Dodge));
            }
        }

        [Test]
        public void OverdrawnQuickStepWaivesOnlyItsBoundRollAndTransfersExhaustion()
        {
            SeedBalance(4f);
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Input(Vector2.up, dodge: true);
            Frame(Dt);
            ulong first = Actions.ActiveExecutionId;
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(-4f));
            Input();
            Input(Vector2.up, dodge: true);
            Frame(0.10f, 0.001f);
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(first + 1));
            Assert.That(Stamina.CurrentStamina, Is.EqualTo(-4f));
            Assert.That(Stamina.GeneralFreeze, Is.EqualTo(0.665f).Within(0.001f));
            Assert.That(Stamina.ActionFreeze, Is.EqualTo(0.40f).Within(0.001f));
            var stale = new ActionRequest(ActionRequestKind.FastRollFromQuickStep, DodgeVariant.FastRoll,
                ActionTypeFlags.Dodge, 40, Vector3.forward, 0.12d, first);
            Assert.That(Actions.TrySubmit(in stale), Is.False);
        }

        [TestCase(22.5f, 45f)]
        [TestCase(-22.5f, -45f)]
        [TestCase(22.49f, 0f)]
        [TestCase(67.5f, 90f)]
        [TestCase(-112.5f, -135f)]
        [TestCase(180f, 180f)]
        public void QuickStepHalfSectorsRoundAwayFromForward(float input, float expected)
        {
            DodgeAction dodge = BeginDodge(DodgeVariant.QuickStep, AtYaw(input));
            AssertYaw(YawOf(dodge.InitialDirection), expected);
        }

        [TestCase(2.99f, 0f, 0f, 45f)]
        [TestCase(2.99f, -15f, 0f, -45f)]
        [TestCase(2.99f, 15f, -5f, -45f)]
        [TestCase(3.00f, 0f, 0f, 0f)]
        public void CloseTargetFrontStepUsesContinuousSideThenTargetSide(float distance, float targetYaw, float inputYaw, float expected)
        {
            Register(1, AtYaw(targetYaw) * distance + Vector3.up);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            DodgeAction dodge = BeginDodge(DodgeVariant.QuickStep, AtYaw(inputYaw));
            AssertYaw(YawOf(dodge.InitialDirection), expected);
        }

        [TestCase(DodgeVariant.FastRoll, 0.017f, 0.317f, 250f, 360f, false, 1)]
        [TestCase(DodgeVariant.FastRoll, 0.017f, 0.317f, 250f, 360f, true, -1)]
        [TestCase(DodgeVariant.NormalRoll, 0.067f, 0.333f, 250f, 360f, false, -1)]
        [TestCase(DodgeVariant.NormalRoll, 0.067f, 0.333f, 250f, 360f, true, 1)]
        [TestCase(DodgeVariant.FatRoll, 0.150f, 0.333f, 170f, 200f, false, 1)]
        [TestCase(DodgeVariant.FatRoll, 0.150f, 0.333f, 170f, 200f, true, -1)]
        public void RollComposesStartMidAndEndAngularBudgets(DodgeVariant variant, float midStart, float midEnd,
            float control, float endSpeed, bool locked, int side)
        {
            if (locked)
            {
                Register(1, new Vector3(-side * 7f, 1f, -4f));
                Input(locked: true);
                _hero.TickControlAndAction(Dt, Dt);
                Input();
            }

            float entryYaw = _hero.Rotation.YawDegrees;
            DodgeAction action = BeginDodge(variant, Vector3.right * side);
            AssertYaw(action.DirectionFacingAngleDelta, side * 90f);
            Input(Vector2.down);
            Frame(midStart - action.Elapsed - 0.005f);
            AssertYaw(_hero.Rotation.YawDegrees, entryYaw);
            Frame(0.015f);
            float rollYaw = side * (90f + control * 0.010f);
            AssertYaw(YawOf(Actions.GetPresentationSnapshot().Direction), rollYaw);
            AssertYaw(_hero.Rotation.YawDegrees, rollYaw - action.DirectionFacingAngleDelta);
            Frame(midEnd - action.Elapsed - 0.010f);
            float before = YawOf(Actions.GetPresentationSnapshot().Direction);
            float atMidEnd = Mathf.MoveTowardsAngle(before, 180f, control * 0.010f);
            float atEnd = Mathf.MoveTowardsAngle(atMidEnd, 180f, control * 0.015f);
            float midBody = atMidEnd - action.DirectionFacingAngleDelta;
            _hero.Targeting.TryGetTargetOffset(out Vector3 target);
            float endBody = Mathf.MoveTowardsAngle(midBody, locked ? YawOf(target) : atEnd, (locked ? endSpeed : control) * 0.015f);
            Frame(0.025f);
            AssertYaw(YawOf(Actions.GetPresentationSnapshot().Direction), atEnd);
            AssertYaw(_hero.Rotation.YawDegrees, endBody);
            _hero.TickControlAndAction(Dt, Dt);
            _hero.Rotation.BlockTurnThisFrame();
            _hero.TickLocomotionAndResources(Dt);
            AssertYaw(_hero.Rotation.YawDegrees, endBody);
        }

        [TestCase(DodgeVariant.QuickStep, 8.000000f, new float[] { 0, 0.1f, 0.25f, 0.42f, 0.56f, 0.658f },
            new float[] { 0, 0.678655f, 1.329790f, 1.764103f, 1.977115f, 2.057770f })]
        [TestCase(DodgeVariant.FastRoll, 15.319268f, new float[] { 0, 0.017f, 0.15f, 0.317f, 0.45f, 0.51f, 0.561f, 0.994f },
            new float[] { 0, 0.001726f, 0.578159f, 3.136477f, 5.070443f, 5.481602f, 5.560940f, 5.560940f })]
        [TestCase(DodgeVariant.NormalRoll, 13.578530f, new float[] { 0, 0.067f, 0.15f, 0.333f, 0.5f, 0.6f, 0.633f, 1.067f },
            new float[] { 0, 0.046246f, 0.452799f, 2.937670f, 5.082350f, 5.570450f, 5.599440f, 5.599440f })]
        [TestCase(DodgeVariant.FatRoll, 3.581722f, new float[] { 0, 0.15f, 0.333f, 0.6f, 1f, 1.55f, 1.72f, 1.833f, 2.5f },
            new float[] { 0, 0.102415f, 0.757870f, 1.577189f, 2.683269f, 4.035145f, 4.199009f, 4.241040f, 4.241040f })]
        [TestCase(DodgeVariant.None, 6f, new float[] { 0, 0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.25f },
            new float[] { 0, 0.6f, 1.5f, 2.95f, 4.3f, 5.55f, 6.65f })]
        public void AllFiveMotionCurvesMatchDistanceKeysAndOneSidedPeaks(DodgeVariant variant, float peak, float[] times, float[] distances)
        {
            bool quick = variant == DodgeVariant.QuickStep;
            DodgeAction.MotionCurve curve = variant == DodgeVariant.None ? default
                : new DodgeAction.MotionCurve(_dodge.GetDefinition(variant), quick, quick ? 8f : 0f);
            double maximum = 0d;
            for (int index = 0; index < times.Length; index++)
            {
                float time = times[index];
                double distance;
                double speed;
                double left;
                if (variant == DodgeVariant.None)
                {
                    JumpAction.Sample(_jump, time, out distance, out speed);
                    JumpAction.Sample(_jump, time - 1e-6f, out _, out left);
                }
                else
                {
                    distance = curve.Distance(time);
                    speed = curve.Speed(time);
                    left = curve.Speed(time - 1e-6f);
                }

                maximum = Math.Max(maximum, Math.Max(speed, left));
                Assert.That(distance, Is.EqualTo(distances[index]).Within(0.002f), $"t={time}");
            }

            Assert.That(maximum, Is.EqualTo(peak).Within(0.01f));
        }

        [TestCase(DodgeVariant.FastRoll, 0.561f, 5.560940f)]
        [TestCase(DodgeVariant.NormalRoll, 0.633f, 5.599440f)]
        [TestCase(DodgeVariant.FatRoll, 1.833f, 4.241040f)]
        public void RollRecoveryIsStationaryForEveryEntrySpeed(DodgeVariant variant, float recoveryStart, float total)
        {
            var asset = AssetDatabase.LoadAssetAtPath<DodgeConfig>("Assets/GameData/Configs/Stage2/DodgeConfig.asset");
            var profile = asset.GetDefinition(variant);
            CollectionAssert.AreEqual(_dodge.GetDefinition(variant).DistanceKeys.ToArray(), profile.DistanceKeys.ToArray());
            foreach (float entrySpeed in new[] { 0f, 4f, 8f })
            {
                var curve = new DodgeAction.MotionCurve(profile, false, entrySpeed);
                Assert.That(curve.Distance(recoveryStart), Is.EqualTo(total).Within(0.00001f));
                Assert.That(curve.Distance(profile.Duration) - curve.Distance(recoveryStart), Is.EqualTo(0d).Within(0.000001f));
                Assert.That(curve.Speed(recoveryStart), Is.Zero);
                Assert.That(curve.Speed(profile.Duration), Is.Zero);
            }
        }

        [TestCase(DodgeVariant.QuickStep, 2.057770f)]
        [TestCase(DodgeVariant.FastRoll, 5.560940f)]
        [TestCase(DodgeVariant.NormalRoll, 5.599440f)]
        [TestCase(DodgeVariant.FatRoll, 4.241040f)]
        [TestCase(DodgeVariant.None, 6.65f)]
        public void RealTravelCompletesOnTimeOnOpenGroundAndAgainstWall(DodgeVariant variant, float expected)
        {
            for (int trial = 0; trial < 2; trial++)
            {
                _floor.transform.position = Vector3.zero;
                Physics.SyncTransforms();
                _hero.Motor.Teleport(Vector3.zero);
                _hero.ResetCharacter();
                Input();
                BoxCollider wall = trial == 0 ? null : Box(new Vector3(0f, -12f, 1.4f), new Vector3(8f, 35f, 0.2f));
                float duration;
                if (variant == DodgeVariant.None)
                {
                    _floor.transform.position = Vector3.down * 35f;
                    Physics.SyncTransforms();
                    StartManual(1e-6f);
                    duration = 1.25f;
                }
                else
                {
                    BeginDodge(variant, Vector3.forward);
                    duration = _dodge.GetDefinition(variant).Duration;
                }

                for (int frame = 0; frame < 180 && Actions.ActiveExecutionId != 0; frame++)
                {
                    Frame(Dt);
                }

                Assert.That(Actions.ActiveExecutionId, Is.Zero);
                Assert.That(Actions.GetPresentationSnapshot().Elapsed, Is.EqualTo(duration).Within(0.001f));
                float travel = _hero.Motor.FootPosition.z;
                if (wall == null)
                {
                    Assert.That(travel, Is.EqualTo(expected).Within(0.05f));
                }
                else
                {
                    Assert.That(travel, Is.InRange(0.3f, 1.0f));
                    Object.DestroyImmediate(wall.gameObject);
                    Frame(Dt);
                    Assert.That(_hero.Motor.FootPosition.z, Is.EqualTo(travel).Within(0.01f));
                }
            }
        }

        [Test]
        public void JumpProbesUseStrictInputAndSpeedAndInclusiveDirectionDot()
        {
            const float threshold = 4.238236246880889f;
            Assert.That(JumpAction.MeetsSpeedAndInput(0.0625f, threshold + 0.01f, _jump), Is.False);
            Assert.That(JumpAction.MeetsSpeedAndInput(0.062501f, threshold, _jump), Is.False);
            Assert.That(JumpAction.MeetsSpeedAndInput(0.062501f, threshold - 0.01f, _jump), Is.False);
            Assert.That(JumpAction.MeetsSpeedAndInput(0.062501f, threshold + 0.01f, _jump), Is.True);
            Vector3 exact = new Vector3(0.25f, 0f, Mathf.Sqrt(1f - 0.25f * 0.25f));
            Vector3 lower = new Vector3(0.249f, 0f, Mathf.Sqrt(1f - 0.249f * 0.249f));
            Assert.That(JumpAction.ProbeDirection(Vector3.right, exact, 0.25f), Is.EqualTo(Vector3.right));
            Assert.That(JumpAction.ProbeDirection(Vector3.right, lower, 0.25f), Is.EqualTo(lower));
        }

        [TestCase("ground", false)]
        [TestCase("firstBox", false)]
        [TestCase("secondBox", false)]
        [TestCase("fullBox", false)]
        [TestCase("walk", false)]
        [TestCase("air", false)]
        [TestCase("teleport", false)]
        [TestCase("pause", false)]
        [TestCase("self", true)]
        [TestCase("gap", true)]
        public void AutomaticJumpChecksActualPreviousStepAndBothClearanceBoxes(string situation, bool starts)
        {
            PrimeSprint();
            Vector3 foot = _hero.Motor.FootPosition;
            if (situation != "ground")
            {
                EndFloorAt(foot.z + 0.50f);
            }

            if (situation == "walk")
            {
                _input.InjectSnapshot(Vector2.up, false, false);
                Frame(Dt);
                _input.InjectSnapshot(Vector2.up, true, false);
            }
            else if (situation == "teleport" || situation == "air")
            {
                _hero.Motor.Teleport(foot + (situation == "air" ? Vector3.up * 5f : Vector3.zero));
                Assert.That(_hero.Movement.PreviousStepGait, Is.EqualTo(Gait.Idle));
                Assert.That(_hero.Motor.LastStepSeconds, Is.Zero);
            }
            else if (situation == "pause")
            {
                _hero.SetGameplayPaused(true);
                _hero.SetGameplayPaused(false);
                Assert.That(_hero.Movement.PreviousStepGait, Is.EqualTo(Gait.Idle));
            }
            else if (situation == "firstBox" || situation == "secondBox" || situation == "fullBox")
            {
                int count = situation == "fullBox" ? 16 : 1;
                for (int i = 0; i < count; i++)
                {
                    Box(foot + new Vector3(0.16f, 0.9f, situation == "secondBox" ? 1.2f : -0.3f), Vector3.one * 0.04f);
                }
            }
            else if (situation == "self")
            {
                BoxCollider own = Box(foot + new Vector3(0f, 0.10f, 0.90f), Vector3.one * 0.08f);
                own.transform.SetParent(_root.transform, true);
                Physics.SyncTransforms();
            }

            Frame(Dt);
            Assert.That(Actions.ActiveExecutionId != 0, Is.EqualTo(starts));
            if (starts)
            {
                Assert.That(Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.AutoJump));
                Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Airborne));
                Assert.That(Stamina.CurrentStamina, Is.EqualTo(50f));
            }
        }

        [Test]
        public void ManualKeyCeilingAndNearGroundRespectPhysicalLandingAge()
        {
            Input(jump: true);
            Frame(Dt);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Input();
            Frame(Dt);
            float foot = _hero.Motor.FootPosition.y;
            float ceiling = foot + _root.GetComponent<CharacterController>().height + 0.28f;
            Box(new Vector3(0f, ceiling + 0.1f, 0f), new Vector3(12f, 0.2f, 12f));
            StartManual(0.001f);
            Assert.That(_hero.Motor.VerticalSpeed, Is.EqualTo(3.97f).Within(0.01f));
            bool hitCeiling = false;
            bool nearOnly = false;
            float apex = 0f;
            float firstDescending = float.PositiveInfinity;
            float time = 0.001f;
            for (int index = 0; index < 120 && Actions.ActiveExecutionId != 0; index++)
            {
                Frame(0.003f);
                time += 0.003f;
                apex = Mathf.Max(apex, _hero.Motor.FootPosition.y - foot);
                if (_hero.Motor.VerticalSpeed <= 0f)
                {
                    firstDescending = Mathf.Min(time, firstDescending);
                }

                if (time < 0.12f && _hero.Motor.VerticalSpeed <= 0f)
                {
                    hitCeiling = true;
                }

                if (_hero.Motor.NearGround && !_hero.Motor.Supported)
                {
                    nearOnly = true;
                    Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Airborne));
                }
            }

            Assert.That(hitCeiling, Is.True, $"触顶前峰高 {apex:F5}，首个非正垂速时刻 {firstDescending:F5}");
            Assert.That(nearOnly, Is.True, $"近地段采样，峰高 {apex:F5}，接地时刻 {time:F5}");
            Assert.That(time, Is.InRange(0.10f, 0.30f));
            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_root.GetComponent<CharacterController>().stepOffset, Is.EqualTo(_movementConfig.StepOffset).Within(1e-5f));
        }

        [TestCase(DodgeVariant.QuickStep)]
        [TestCase(DodgeVariant.NormalRoll)]
        public void DownhillDodgeRetainsSupportThroughoutDeceleration(DodgeVariant variant)
        {
            _floor.SetActive(false);
            Quaternion tilt = Quaternion.Euler(30f, 0f, 0f);
            BoxCollider slope = Box(-(tilt * Vector3.up) * 0.25f, new Vector3(12f, 0.5f, 80f));
            slope.transform.rotation = tilt;
            Physics.SyncTransforms();
            float rest = _hero.Motor.EffectiveContactRadius / (tilt * Vector3.up).y - _root.GetComponent<CharacterController>().radius;
            _hero.Motor.Teleport(Vector3.up * rest);
            int departures = 0;
            _hero.Motor.LeftGround += () => departures++;
            BeginDodge(variant, Vector3.forward);
            for (int index = 0; index < 90 && Actions.ActiveExecutionId != 0; index++)
            {
                Frame(1f / 30f);
                Assert.That(_hero.Motor.Supported, Is.True);
            }

            Assert.That(departures, Is.Zero);
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Actions.GetPresentationSnapshot().Elapsed, Is.EqualTo(_dodge.GetDefinition(variant).Duration));
            Assert.That(_hero.Motor.FootPosition.y, Is.LessThan(rest - 0.9f));
        }

        [TestCase(3.99f, false)]
        [TestCase(4.00f, false)]
        [TestCase(4.01f, true)]
        public void LandingSnapshotUsesGeometricDropIndependentlyOfDamageBand(float geometric, bool heavy)
        {
            var sample = new LandingSample(15f, geometric, 1f, FallBand.Lethal);
            var snapshot = new JumpLandingSnapshot(2, 1, sample, 2.5f, _jump.FastJumpFallReactionHeight);
            Assert.That(snapshot.IsHeavy, Is.EqualTo(heavy));
            Assert.That(snapshot.Sample.Band, Is.EqualTo(FallBand.Lethal));
        }

        [TestCase(0f)]
        [TestCase(20f)]
        public void RealJumpPublishesOneLandingIncludingAfterMotionHandoff(float drop)
        {
            float launch = _hero.Motor.FootPosition.y;
            int departures = 0;
            int arrivals = 0;
            ulong notifiedSource = 0;
            _hero.Motor.LeftGround += () => departures++;
            _hero.Motor.Landed += sample =>
            {
                arrivals++;
                notifiedSource = _hero.Motor.JumpEpisodeExecutionId;
            };
            _floor.transform.position = Vector3.down * drop;
            Physics.SyncTransforms();
            StartManual(0.001f);
            ulong id = Actions.ActiveExecutionId;
            float peak = launch;
            float time = 0.001f;
            bool handedOff = false;
            for (int index = 0; index < 300 && arrivals == 0; index++)
            {
                Frame(0.01f);
                time += 0.01f;
                peak = Mathf.Max(peak, _hero.Motor.FootPosition.y);
                if (_hero.Motor.Mode == LocomotionMode.Airborne && Actions.ActiveExecutionId == 0)
                {
                    handedOff = true;
                    Assert.That(time, Is.GreaterThanOrEqualTo(1.249f));
                    Assert.That(_hero.Motor.IsSourceFalling, Is.True);
                    Assert.That(_hero.Motor.JumpEpisodeExecutionId, Is.EqualTo(id));
                }
            }

            Assert.That(peak - launch, Is.EqualTo(0.368196f).Within(0.02f));
            Assert.That(departures, Is.EqualTo(1));
            Assert.That(arrivals, Is.EqualTo(1));
            Assert.That(handedOff, Is.EqualTo(drop > 0f));
            Assert.That(notifiedSource, Is.EqualTo(id));
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            JumpLandingSnapshot landing = Actions.GetLandingSnapshot();
            Assert.That(landing.LandingId, Is.EqualTo(1));
            Assert.That(landing.SourceExecutionId, Is.EqualTo(id));
            Assert.That(landing.Sample.GeometricDrop, Is.EqualTo(Mathf.Max(0f, launch - _hero.Motor.FootPosition.y)).Within(1e-5f));
            Assert.That(landing.Sample.SourceDrop, Is.EqualTo(landing.Sample.GeometricDrop));
            Assert.That(landing.Sample.SourceDrop, Is.EqualTo(drop).Within(0.02f));
            Assert.That(landing.Sample.Band, Is.EqualTo(drop > 0f ? FallBand.Lethal : FallBand.Safe));
            Assert.That(landing.IsHeavy, Is.EqualTo(drop > 4f));
            Frames(3);
            Assert.That(Actions.GetLandingSnapshot().LandingId, Is.EqualTo(landing.LandingId));
        }

        [TestCase("friendly")]
        [TestCase("neutral")]
        [TestCase("dead")]
        [TestCase("untargetable")]
        [TestCase("anchor")]
        [TestCase("los")]
        [TestCase("above")]
        [TestCase("below")]
        [TestCase("frustum")]
        public void HardAndSoftAcquisitionRejectInvalidAnchors(string invalid)
        {
            Vector3 position = new Vector3(0f, invalid == "above" ? 10.01f : invalid == "below" ? -10.01f : 1f, 4f);
            Faction faction = invalid == "friendly" ? Faction.Player : invalid == "neutral" ? Faction.Neutral : Faction.Enemy;
            TargetableMarker marker = Marker(1, position, 1f, faction);
            Assert.That(_hero.Targeting.RegisterTarget(marker), Is.True);
            if (invalid == "dead" || invalid == "untargetable")
            {
                SetFlag(marker, invalid == "dead" ? "_isAlive" : "_isTargetable", false);
            }
            else if (invalid == "anchor")
            {
                Object.DestroyImmediate(marker.AimPoint.gameObject);
            }
            else if (invalid == "los")
            {
                Box(new Vector3(0f, 1.1f, 2f), new Vector3(1f, 2f, 0.2f));
            }
            else if (invalid == "frustum")
            {
                _camera.orthographicSize = 3f;
            }

            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
            Input(locked: true);
            Frame(Dt);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            Assert.That(Stamina.IsInCombat, Is.False);
        }

        [Test]
        public void RegistryRejectsInvalidIdsAndBothLockModesUseDeterministicTies()
        {
            CharacterTargetingComponent targets = _hero.Targeting;
            Assert.That(targets.RegisterTarget(null), Is.False);
            Assert.That(targets.RegisterTarget(Marker(0, Vector3.zero)), Is.False);
            TargetableMarker right = Register(9, new Vector3(1f, 1f, 4f));
            TargetableMarker left = Register(2, new Vector3(-1f, 1f, 4f));
            Assert.That(targets.RegisterTarget(Marker(2, Vector3.forward)), Is.False);
            Frame(Dt);
            Assert.That(targets.SoftTarget, Is.SameAs(left));
            Input(Vector2.up, locked: true);
            Frame(Dt);
            Assert.That(targets.HardTarget, Is.SameAs(left));
            Assert.That(targets.SoftTarget, Is.Null);
            targets.UnregisterTarget(left);
            Assert.That(targets.CurrentTarget, Is.Null);
            Frame(Dt);
            Assert.That(targets.HardTarget, Is.SameAs(right));
            targets.UnregisterTarget(right);
            Assert.That(targets.CurrentTarget, Is.Null);
        }

        [Test]
        public void SoftScoringUsesAcquisitionVersusRetentionRadiusAndStickiness()
        {
            Assert.That(_targetConfig.Score(1f, 4f, 8f, 30f, 90f, false), Is.EqualTo(7f / 24f).Within(1e-5f));
            Assert.That(_targetConfig.Score(1f, 12f, 20f, 180f, 90f, true), Is.EqualTo(0.21875f).Within(1e-5f));
            TargetableMarker old = Register(1, new Vector3(0f, 1f, 12f));
            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
            old.transform.position = Vector3.forward * 4f;
            Input(Vector2.up);
            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(old));
            old.transform.position = Vector3.back * 12f;
            TargetableMarker challenger = Register(2, new Vector3(0f, 1f, 4f), 0.4f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(old));
            SetNumber(challenger, "_weight", 0.45f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(challenger));
            Box(new Vector3(0f, 1.1f, 2f), Vector3.one);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
        }

        [Test]
        public void ScoreTiePrefersNearerTargetBeforeSmallerId()
        {
            Register(1, new Vector3(0f, 1f, 4f), 1f);
            TargetableMarker near = Register(9, new Vector3(0f, 1f, 2f), (0.5f - 0.5e-6f) / 0.75f);
            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(near));
        }

        [Test]
        public void CoincidentAnchorAndSoftVerticalBoundariesAreInclusive()
        {
            TargetableMarker same = Register(3, new Vector3(0f, _targetConfig.LosStartHeight, 0f));
            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(same));
            _hero.Targeting.UnregisterTarget(same);
            _floor.SetActive(false);
            TargetableMarker edge = Register(4, new Vector3(0f, 4.001f, 4f));
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
            edge.transform.position = new Vector3(0f, 3f, 4f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(edge));
            edge.transform.position = new Vector3(0f, 19f, 4f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(edge));
            edge.transform.position += Vector3.up * 0.01f;
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
            edge.transform.position = new Vector3(0f, -4.01f, 4f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
            edge.transform.position = new Vector3(0f, -4f, 4f);
            _hero.Targeting.Tick(default, Vector3.forward, Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(edge));
        }

        [TestCase("range")]
        [TestCase("frustum")]
        [TestCase("death")]
        public void NonBossHardLockAtTwentyMetresRetainsThenReselectsOnInvalidation(string reason)
        {
            TargetableMarker old = Register(1, new Vector3(0f, 1f, 3f));
            Input(locked: true);
            Frame(Dt);
            TargetableMarker fallback = Register(2, new Vector3(0f, 1f, 1f));
            old.transform.position = Vector3.forward * 20f;
            Input();
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(old));
            if (reason == "range")
            {
                old.transform.position += Vector3.forward * 0.01f;
            }
            else if (reason == "frustum")
            {
                _camera.orthographicSize = 5f;
            }
            else
            {
                SetFlag(old, "_isAlive", false);
            }

            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(fallback));
            Assert.That(_hero.Targeting.SoftTarget, Is.Null);
        }

        [Test]
        public void BossIgnoresSpatialLossAndHardRetentionIgnoresOcclusion()
        {
            TargetableMarker boss = Register(1, new Vector3(0f, 1f, 3f), boss: true);
            Input(locked: true);
            Frame(Dt);
            Input();
            boss.transform.position = Vector3.forward * 40f;
            _camera.orthographicSize = 3f;
            Box(new Vector3(0f, 1f, 2f), Vector3.one);
            Frame(2f);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(boss));
            SetFlag(boss, "_isAlive", false);
            Frame(Dt);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            TargetableMarker normal = Register(2, new Vector3(2f, 1f, 0f));
            Input(locked: true);
            Frame(Dt);
            Box(new Vector3(1f, 1f, 0f), Vector3.one * 0.3f);
            Frame(2f);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(normal));
        }

        [Test]
        public void ManualUnlockForbiddenPauseDeathAndTeleportHonorLockOwnership()
        {
            TargetableMarker target = Register(1, new Vector3(0f, 1f, 3f));
            Input(locked: true);
            Frame(Dt);
            _hero.SetGameplayPaused(true);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
            _hero.SetGameplayPaused(false);
            Input();
            Frame(Dt);
            Input(locked: true);
            Frame(Dt);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            Input();
            Frame(Dt);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(target));
            SetFlag(_hero.Targeting, "_forbidLockon", true);
            Input(locked: true);
            Frame(Dt);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            SetFlag(_hero.Targeting, "_forbidLockon", false);
            Input();
            Frame(Dt);
            Assert.That(Stamina.IsInCombat, Is.True);
            Stamina.SetCombatOverride(false);
            Assert.That(Stamina.IsInCombat, Is.False);
            Stamina.SetCombatOverride(null);
            _hero.Motor.Teleport(_hero.Motor.FootPosition);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            Frame(Dt);
            _hero.HandleDied();
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            _hero.ResetCharacter();
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
        }

        [Test]
        public void SoftFrustumGraceFreezesCompetitionAndExpiresAtOnePointFiveSeconds()
        {
            TargetableMarker old = Register(1, new Vector3(0f, 1f, 4f));
            Frame(Dt);
            TargetableMarker next = Register(2, new Vector3(0f, 1f, 2f), 3f);
            _camera.orthographicSize = 3f;
            Frame(1.49f);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(old));
            Frame(0.75f, 0f);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(old));
            Frame(0.01f);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(next));
        }

        [Test]
        public void StickSwitchAttemptsOnceIncludingMissAndRearmsOnNeutralOrReversal()
        {
            TargetableMarker center = Register(1, new Vector3(0f, 1f, 4f), 3f);
            Input(locked: true);
            Frame(Dt);
            Input(stick: Vector2.right);
            Frame(Dt);
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.False);
            TargetableMarker right = Register(2, new Vector3(2f, 1f, 4f));
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(center));
            Input(stick: Vector2.right * 0.35f);
            Frame(Dt);
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.True);
            Input(stick: Vector2.right);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(right));
            Input(stick: Vector2.up);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(right));
            Input(stick: Vector2.left);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(center));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KeyboardSwitchUsesLastEventAndCameraRelativeHalfPlane(bool lastRight)
        {
            TargetableMarker center = Register(1, new Vector3(0f, 1f, 4f), 3f);
            TargetableMarker left = Register(2, new Vector3(-2f, 1f, 4f));
            TargetableMarker right = Register(3, new Vector3(2f, 1f, 4f));
            Input(locked: true);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(center));
            Input(buttons: lastRight ? 1 : 2);
            Input(buttons: 3);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(lastRight ? right : left));
            Frame(Dt);
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.False);
            Input();
            Frame(Dt);
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.True);
        }

        [Test]
        public void SprintFacesVelocityWhileHardLockRemainsAndIdleFacesAnchor()
        {
            TargetableMarker target = Register(1, new Vector3(6f, 1f, 0f));
            Input(locked: true);
            Frame(0.15f);
            AssertYaw(_hero.Rotation.YawDegrees, 90f);
            Input(Vector2.up, sprint: true);
            Frame(Dt);
            Frame(0.125f);
            Assert.That(_hero.Controller.CurrentInput.IsBlockingRun(true), Is.True);
            Assert.That(_hero.Movement.Gait, Is.EqualTo(Gait.Walk));
            Frames(30);
            Assert.That(_hero.Movement.Gait, Is.EqualTo(Gait.Run));
            AssertYaw(_hero.Rotation.YawDegrees, 0f);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
        }

        [Test]
        public void TimedReplayAtThirtySixtyAndOneFortyFourHertzAgrees()
        {
            float minDodge = float.PositiveInfinity;
            float maxDodge = 0f;
            float minApex = float.PositiveInfinity;
            float maxApex = 0f;
            float minSp = float.PositiveInfinity;
            float maxSp = 0f;
            Box(new Vector3(0f, -20.5f - _movementConfig.SkinWidth, 20f), new Vector3(80f, 1f, 80f));
            foreach (int rate in new[] { 30, 60, 144 })
            {
                float dt = 1f / rate;
                EndFloorAt(40f);
                _hero.Motor.Teleport(Vector3.zero);
                _hero.ResetCharacter();
                Input();
                Vector3 direction = AtYaw(45f);
                BeginDodge(DodgeVariant.NormalRoll, direction);
                for (int step = 0; step < rate * 2 && Actions.ActiveExecutionId != 0; step++)
                {
                    Frame(dt);
                }

                float displacement = Vector3.Dot(_hero.Motor.FootPosition, direction);
                Assert.That(displacement, Is.EqualTo(5.599440f).Within(0.05f));
                minDodge = Mathf.Min(minDodge, displacement);
                maxDodge = Mathf.Max(maxDodge, displacement);
                _hero.Motor.Teleport(Vector3.zero);
                _hero.ResetCharacter();
                _input.InjectSnapshot(Vector2.up, true, false);
                Stamina.SetCombatOverride(false);
                for (int step = 0; step < rate; step++)
                {
                    Frame(dt);
                }

                Stamina.SetCombatOverride(true);
                for (int step = 0; step < rate; step++)
                {
                    Frame(dt);
                }

                Assert.That(Stamina.CurrentStamina, Is.EqualTo(40f).Within(0.05f));
                minSp = Mathf.Min(minSp, Stamina.CurrentStamina);
                maxSp = Mathf.Max(maxSp, Stamina.CurrentStamina);
                float apex = ReplayGap(rate);
                Assert.That(apex, Is.EqualTo(0.368196f).Within(0.02f));
                minApex = Mathf.Min(minApex, apex);
                maxApex = Mathf.Max(maxApex, apex);
            }

            Assert.That(maxDodge - minDodge, Is.LessThanOrEqualTo(0.05f));
            Assert.That(maxApex - minApex, Is.LessThanOrEqualTo(0.02f));
            Assert.That(maxSp - minSp, Is.LessThanOrEqualTo(0.10f));
        }

        private float ReplayGap(int rate)
        {
            EndFloorAt(8f);
            _hero.Motor.Teleport(Vector3.zero);
            _hero.ResetCharacter();
            _input.InjectSnapshot(Vector2.up, true, false);
            int departures = 0;
            int arrivals = 0;
            float launch = 0f;
            float apex = 0f;
            void Depart()
            {
                departures++;
                launch = _hero.Motor.FootPosition.y;
                Assert.That(Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.AutoJump));
            }

            void Arrive(LandingSample sample)
            {
                arrivals++;
            }

            _hero.Motor.LeftGround += Depart;
            _hero.Motor.Landed += Arrive;
            for (int index = 0; index < 4 * rate; index++)
            {
                Frame(1f / rate);
                if (departures > 0)
                {
                    apex = Mathf.Max(apex, _hero.Motor.FootPosition.y - launch);
                }
            }

            _hero.Motor.LeftGround -= Depart;
            _hero.Motor.Landed -= Arrive;
            Assert.That(departures, Is.EqualTo(1));
            Assert.That(arrivals, Is.EqualTo(1));
            return apex;
        }

        [TestCase(0.199f, 90f)]
        [TestCase(0.200f, 180f)]
        public void DodgeUsesRecentWorldInputOnlyInsideTheOpenHistoryWindow(float age, float yaw)
        {
            Input(Vector2.right);
            Frame(Dt, 0f);
            Input(dodge: true);
            Frame(age, Dt);
            AssertYaw(YawOf(Actions.GetPresentationSnapshot().Direction), yaw);
        }

        [Test]
        public void AcceptedQuickStepKeepsItsWorldSlotAcrossTargetChanges()
        {
            BeginDodge(DodgeVariant.QuickStep, Vector3.forward, 0.46f);
            ulong first = Actions.ActiveExecutionId;
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.QuickStep)), Is.True);
            Vector3 accepted = Actions.PendingRequest.Value.Direction;
            Register(1, _hero.Motor.FootPosition + new Vector3(0f, 1f, 2f));
            Frame(0.025f);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Not.Null);
            Frame(Dt);
            Assert.That(Actions.ActiveExecutionId, Is.EqualTo(first + 1));
            AssertYaw(YawOf(((DodgeAction)Actions.ActiveAction).InitialDirection), YawOf(accepted));
        }

        [Test]
        public void TargetSwitchUsesDirectionFromOldAnchorAndExcludesTheDividingPlane()
        {
            TargetableMarker old = Register(1, new Vector3(0f, 1f, 4f));
            Input(locked: true);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(old));
            TargetableMarker aligned = Register(2, new Vector3(3f, 1f, 4f));
            Register(3, new Vector3(4f, 1f, 0f));
            Register(4, new Vector3(0f, 1f, 2f), 100f);
            Input(stick: Vector2.right);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(aligned));
        }

        [Test]
        public void RegisteringAtCapacityRequiresReleasingASlot()
        {
            TargetableMarker first = Register(1, Vector3.up);
            for (int id = 2; id <= 64; id++)
            {
                Register(id, new Vector3(0f, 1f, id));
            }

            TargetableMarker extra = Marker(65, Vector3.up);
            Assert.That(_hero.Targeting.RegisterTarget(extra), Is.False);
            _hero.Targeting.UnregisterTarget(first);
            Assert.That(_hero.Targeting.RegisterTarget(extra), Is.True);
        }

        [Test]
        public void RollLocksMeasuredEntryProjectionAndStillCoversTheFullDistance()
        {
            PrimeSprint();
            Vector3 origin = _hero.Motor.FootPosition;
            Vector3 direction = AtYaw(60f);
            float projected = Vector3.Dot(_hero.Motor.PlanarActualVelocity, direction);
            Assert.That(projected, Is.EqualTo(3f).Within(0.02f));
            _input.InjectSnapshot(Vector2.zero, false, false);
            var request = new ActionRequest(ActionRequestKind.Dodge, DodgeVariant.NormalRoll, ActionTypeFlags.Dodge,
                30, direction, 1d, 0);
            Assert.That(Actions.TrySubmit(in request), Is.True);
            Frame(1e-5f);
            float entry = Vector3.Dot(_hero.Motor.LastSubmittedStep.PlanarDisplacement, direction) / 1e-5f;
            Assert.That(entry, Is.EqualTo(projected).Within(0.0001f));
            for (int frame = 0; frame < 70 && Actions.ActiveExecutionId != 0; frame++)
            {
                Frame(Dt);
            }

            Assert.That(Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Vector3.Dot(_hero.Motor.FootPosition - origin, direction), Is.EqualTo(5.599440f).Within(0.05f));
        }

        [TestCase(true, ActionRequestKind.ManualJump)]
        [TestCase(false, ActionRequestKind.Dodge)]
        public void ManualInputTakesTheSlotAheadOfAutomaticGapDetection(bool manual, ActionRequestKind expected)
        {
            SetFlag(_jump, "_allowManualJumpKey", true);
            Input(Vector2.up, sprint: true);
            Frames(90);
            EndFloorAt(_hero.Motor.FootPosition.z + 0.50f);
            Input(Vector2.up, dodge: !manual, jump: manual, sprint: true);
            Frame(Dt);
            Assert.That(Actions.GetPresentationSnapshot().Kind, Is.EqualTo(expected));
            Assert.That(Actions.PendingRequest, Is.Null);
        }

        [Test]
        public void ManualUnlockClearsBothTargetsOnTheFrozenInputFrame()
        {
            TargetableMarker target = Register(1, new Vector3(0f, 1f, 4f));
            Input(locked: true);
            Frame(Dt);
            Input();
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(target));
            Input(locked: true);
            Frame(Dt, 0f);
            Assert.That(_hero.Targeting.CurrentTarget, Is.Null);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.Null);
            Assert.That(_hero.Targeting.SoftTarget, Is.SameAs(target));
        }

        [Test]
        public void AcquiringOrReselectingHardTargetSkipsDirectionalSwitchOnThatFrame()
        {
            TargetableMarker first = Register(1, new Vector3(0f, 1f, 3f), 4f);
            TargetableMarker replacement = Register(2, new Vector3(1f, 1f, 3f), 2f);
            Register(3, new Vector3(3f, 1f, 3f));
            Input(locked: true, stick: Vector2.right);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(first));
            SetFlag(first, "_isAlive", false);
            Input(stick: Vector2.right);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(replacement));
        }

        [Test]
        public void ConsecutiveSameSideKeyboardTapsCanSwitchOnAdjacentSamples()
        {
            Register(1, new Vector3(0f, 1f, 4f), 3f);
            TargetableMarker middle = Register(2, new Vector3(2f, 1f, 4f), 2f);
            TargetableMarker last = Register(3, new Vector3(4f, 1f, 4f));
            Input(locked: true);
            Frame(Dt);
            Input(buttons: 2);
            Input();
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(middle));
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.True);
            Input(buttons: 2);
            Frame(Dt);
            Assert.That(_hero.Targeting.HardTarget, Is.SameAs(last));
            Assert.That(_hero.Targeting.WasTargetChangeInputReleased, Is.False);
        }

        private void Input(Vector2 axis = default, bool dodge = false, bool jump = false, bool locked = false,
            Vector2 stick = default, int buttons = 0, bool sprint = false)
        {
            _input.InjectSnapshot(new Stage2InputSnapshot(axis, sprint, dodge, jump, locked, false, stick, buttons));
        }

        private DodgeAction BeginDodge(DodgeVariant variant, Vector3 direction, float step = 1e-6f)
        {
            WeightClass weight = variant == DodgeVariant.NormalRoll ? WeightClass.Normal
                : (variant == DodgeVariant.FatRoll ? WeightClass.Heavy : WeightClass.Fast);
            _hero.SetWeightClassOverride(weight);
            Frame(Dt, 0f);
            ActionRequestKind kind = ActionRequestKind.Dodge;
            ActionTypeFlags type = variant == DodgeVariant.QuickStep ? ActionTypeFlags.QuickDodge : ActionTypeFlags.Dodge;
            ulong source = 0;
            if (variant == DodgeVariant.FastRoll)
            {
                var quick = new ActionRequest(kind, DodgeVariant.QuickStep, ActionTypeFlags.QuickDodge,
                    ActionConfig.DodgePriority, direction, 0d, 0);
                Assert.That(Actions.TrySubmit(in quick), Is.True);
                Frame(1e-6f);
                source = Actions.ActiveExecutionId;
                kind = ActionRequestKind.FastRollFromQuickStep;
            }

            var request = new ActionRequest(kind, variant, type, source == 0 ? 30 : 40, direction, 0.01d, source);
            Assert.That(Actions.TrySubmit(in request), Is.True);
            Frame(step);
            Assert.That(Actions.GetPresentationSnapshot().Variant, Is.EqualTo(variant));
            return (DodgeAction)Actions.ActiveAction;
        }

        private void StartManual(float dt)
        {
            SetFlag(_jump, "_allowManualJumpKey", true);
            Input(jump: true);
            Frame(dt);
            Assert.That(Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.ManualJump));
        }

        private TargetableMarker Marker(int id, Vector3 anchor, float weight = 1f, Faction faction = Faction.Enemy, bool boss = false)
        {
            var go = new GameObject("Target " + id);
            go.transform.SetParent(_props.transform, false);
            go.transform.position = anchor - Vector3.up;
            TargetableMarker marker = go.AddComponent<TargetableMarker>();
            using (var fields = new SerializedObject(marker))
            {
                fields.FindProperty("_stableId").intValue = id;
                fields.FindProperty("_faction").enumValueIndex = (int)faction;
                fields.FindProperty("_weight").floatValue = weight;
                fields.FindProperty("_isBoss").boolValue = boss;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            return marker;
        }

        private TargetableMarker Register(int id, Vector3 anchor, float weight = 1f, bool boss = false)
        {
            TargetableMarker marker = Marker(id, anchor, weight, Faction.Enemy, boss);
            Assert.That(_hero.Targeting.RegisterTarget(marker), Is.True);
            return marker;
        }

        private BoxCollider Box(Vector3 center, Vector3 size)
        {
            var go = new GameObject("Stage 2 obstacle");
            go.transform.SetParent(_props.transform, false);
            go.transform.position = center;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            Physics.SyncTransforms();
            return box;
        }

        private static void SetFlag(Object target, string field, bool value)
        {
            using (var serialized = new SerializedObject(target))
            {
                serialized.FindProperty(field).boolValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetNumber(Object target, string field, float value)
        {
            using (var serialized = new SerializedObject(target))
            {
                serialized.FindProperty(field).floatValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private void PrimeSprint()
        {
            _input.InjectSnapshot(Vector2.up, true, false);
            Frames(60);
            Assert.That(_hero.Movement.PreviousStepGait, Is.EqualTo(Gait.Run));
            Assert.That(_hero.Motor.PlanarActualVelocity.magnitude, Is.EqualTo(6f).Within(0.03f));
            Assert.That(Actions.ActiveExecutionId, Is.Zero);
        }

        private void EndFloorAt(float z)
        {
            BoxCollider floor = _floor.GetComponent<BoxCollider>();
            floor.size = new Vector3(80f, 1f, 80f);
            floor.center = new Vector3(0f, -0.5f - _movementConfig.SkinWidth, z - 40f);
            Physics.SyncTransforms();
        }

        private static Vector3 AtYaw(float yaw)
        {
            return Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward;
        }

        private static float YawOf(Vector3 direction)
        {
            return Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }

        private static void AssertYaw(float actual, float expected)
        {
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(expected, actual)), Is.LessThanOrEqualTo(0.1f));
        }

        private static void Assign(Object target, string field, Object value)
        {
            using (var serialized = new SerializedObject(target))
            {
                serialized.FindProperty(field).objectReferenceValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private void RegisterStubActions()
        {
            CharacterActionComponent actions = Actions;
            _stub = new StubTestAction(_hero);
            actions.RegisterAction(ActionRequestKind.AutoJump, _stub);
            actions.RegisterAction(ActionRequestKind.ManualJump, _stub);
            actions.RegisterAction(ActionRequestKind.Dodge, _stub);
            actions.RegisterAction(ActionRequestKind.FastRollFromQuickStep, _stub);
        }

        private void StartQuickStep(float dt)
        {
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Frame(Dt, 0f);
            Assert.That(Actions.TrySubmit(Request(ActionRequestKind.Dodge, 30, DodgeVariant.QuickStep)), Is.True);
            Frame(dt);
        }

        private void SeedBalance(float initial)
        {
            Assert.That(Stamina.TrySpendStartup(50f - initial, 0f, 100, false), Is.True);
            Stamina.ReleaseActionFreeze(100);
        }

        private static ActionRequest Request(ActionRequestKind kind, int priority, DodgeVariant variant = DodgeVariant.None)
        {
            ActionTypeFlags type = variant == DodgeVariant.None ? ActionTypeFlags.Default
                : (variant == DodgeVariant.QuickStep ? ActionTypeFlags.QuickDodge : ActionTypeFlags.Dodge);
            return new ActionRequest(kind, variant, type, priority, Vector3.forward, 0d, 0);
        }

        private void Inject(bool sprint = false, bool dodge = false, bool jump = false, bool locked = false,
            bool crouch = false, int switches = 0)
        {
            _input.InjectSnapshot(new Stage2InputSnapshot(Vector2.zero, sprint, dodge, jump, locked, crouch, Vector2.zero, switches));
        }

        private void Frame(float rawDt, float? simDt = null)
        {
            _hero.TickControlAndAction(rawDt, simDt ?? rawDt);
            _hero.TickLocomotionAndResources(simDt ?? rawDt);
        }

        private void ClockFrame(float rawDt)
        {
            Frame(rawDt, _hero.AdvanceLocalTime(rawDt));
        }

        private void Frames(int count)
        {
            for (int index = 0; index < count; index++)
            {
                Frame(Dt);
            }
        }

        private sealed class StubTestAction : CharacterAction, IStaminaRecoveryModifyingAction
        {
            private static readonly ActionConfig.Window[] QueueWindow = { new ActionConfig.Window(10, ActionTypeFlags.None, 0f, 2f) };

            private static readonly ActionConfig.Window[] InterruptWindow =
            {
                new ActionConfig.Window(10, ActionTypeFlags.None, 0f, 2f),
                new ActionConfig.Window(4, ActionTypeFlags.All, 0f, 2f)
            };

            private DodgeConfig.Definition _profile;

            internal float Lifetime { get; set; } = 2f;

            internal bool DrivesJump { get; set; }

            internal bool Interruptible { get; set; }

            internal bool Admitted { get; set; } = true;

            internal bool QueueOnEnter { get; set; }

            internal bool ClearOnEnter { get; set; }

            internal bool OverrideMotion { get; set; }

            internal bool Procedural { get; set; }

            internal bool ComboEnd { get; set; }

            internal bool QueuedInsideStart { get; private set; }

            internal int Starts { get; private set; }

            internal int Ends { get; private set; }

            internal int Cancels { get; private set; }

            internal int Ticks { get; private set; }

            public override bool ClearQueuedActionOnEnter => ClearOnEnter;

            protected override float Duration => _profile?.Duration ?? Lifetime;

            protected override bool UseProceduralInterrupts => Procedural;

            protected override bool IsComboEnd => ComboEnd;

            protected override float FirstActiveTime => 0.5f;

            protected override float LastActiveTime => 0.875f;

            protected override float RecoveryTimeOffset => 0.125f;

            protected override ReadOnlySpan<ActionConfig.Window> Windows
            {
                get
                {
                    if (_profile != null)
                    {
                        return _profile.Windows;
                    }

                    if (Procedural)
                    {
                        return default;
                    }

                    return Interruptible ? InterruptWindow : QueueWindow;
                }
            }

            internal StubTestAction(Character owner) : base(owner)
            {
            }

            public override float GetStartupCost(in ActionRequest request)
            {
                return Owner.Actions.DodgeConfig.GetDefinition(request.Variant)?.StartupCost ?? 0f;
            }

            public override float GetRecoveryFreeze(in ActionRequest request)
            {
                return Owner.Actions.DodgeConfig.GetDefinition(request.Variant)?.RecoveryFreeze ?? 0f;
            }

            public float GetStaminaRecoveryMultiplier(float actionTime)
            {
                return _profile == null || CanInterruptByMovement(actionTime) ? 1f : 0f;
            }

            protected override bool MeetsStartConditions(in ActionRequest request) => Admitted;

            protected override void OnStart(in ActionRequest request)
            {
                Starts++;
                _profile = Owner.Actions.DodgeConfig.GetDefinition(request.Variant);
                if (DrivesJump)
                {
                    Owner.Motor.RequestJumpThisFrame(ExecutionId, Owner.Actions.JumpConfig);
                }

                if (QueueOnEnter)
                {
                    QueuedInsideStart = Owner.Actions.TrySubmit(Stage2ActionEditModeTests.Request(ActionRequestKind.AutoJump, 10));
                }
            }

            protected override void Tick(float simDt)
            {
                Ticks++;
                if (OverrideMotion)
                {
                    Owner.Movement.SetOverrideVelocityThisFrame(Vector3.right, Vector3.right);
                }
            }

            protected override void OnEnd()
            {
                Ends++;
                _profile = null;
            }

            protected override void OnCancel(ActionCancelReason reason)
            {
                Cancels++;
                _profile = null;
            }
        }
    }
}
