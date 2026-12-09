using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Items;
using Game.UI;
using Command = Game.Characters.Controllers.TrainingDummyController.TrainingCommand;
using Move = Game.Items.AttackDefinition.Move;
using Object = UnityEngine.Object;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game.Tests.PlayMode
{
    public sealed class Stage3CombatPlayModeTests
    {
        private const float Q = 1f / 65536f;

        private const float Dt = 1f / 60f;

        private static readonly Vector3 Origin = new Vector3(0f, 0f, 128f);

#if UNITY_EDITOR
        private static readonly int[] RollScenarios = { 0, 1, 2, 3, 4, 5 };
#endif

        private readonly List<Object> _assets = new List<Object>();

        private readonly AttackDefinition[] _moves = new AttackDefinition[17];

        private GameObject _world;

        private CharacterSimulationManager _scene;

        private CombatConfig _config;

        private MovementConfig _movement;

        private WeaponDefinition _sword;

        private ShieldDefinition _light;

        private ShieldDefinition _great;

        private AnimationClip _clip;

        private CameraController _camera;

        private Character _hero;

        private Character _foe;

        private PlayerInputComponent _input;

        private int _sequence;

#if UNITY_EDITOR
        private Scene _assembledScene;

        private Animator _heroAnimator;

        private Animator _dummyAnimator;

        private PlayerHUDView _playerHUD;

        private CharacterHUDView _targetHUD;

        private string _previousLayer;

        [OneTimeSetUp]
        public void BindFixtureLayer()
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layer = tags.FindProperty("layers").GetArrayElementAtIndex(11);
            _previousLayer = layer.stringValue;
            Assert.That(_previousLayer, Is.Empty.Or.EqualTo("Hurtbox"));
            layer.stringValue = "Hurtbox";
            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        [OneTimeTearDown]
        public void RestoreFixtureLayer()
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            tags.FindProperty("layers").GetArrayElementAtIndex(11).stringValue = _previousLayer;
            tags.ApplyModifiedPropertiesWithoutUndo();
        }
#endif

        [SetUp]
        public void SetUp()
        {
            Assert.That(LayerMask.NameToLayer("Hurtbox"), Is.EqualTo(11));
            Assert.That(Physics.autoSyncTransforms, Is.False);
            _world = new GameObject("阶段三逻辑夹具");
            _movement = Asset<MovementConfig>();
            _config = Asset<CombatConfig>();
            Hitstops(0f, 0f, 0f, 0f);
            Set(_config, "_maxSeparationSpeed", 0f);
            _clip = new AnimationClip();
            _assets.Add(_clip);
            BuildDefinitions();
            _light = Shield(31);
            _great = Shield(34);
            Box("地面", Origin + Vector3.down * (0.5f + _movement.SkinWidth), new Vector3(32f, 1f, 32f));
            var view = Child("相机", _world.transform);
            view.transform.SetPositionAndRotation(Origin + Vector3.up * 15f, Quaternion.Euler(90f, 0f, 0f));
            view.AddComponent<Camera>();
            _camera = view.AddComponent<CameraController>();
            var scene = Child("调度", _world.transform);
            scene.SetActive(false);
            _scene = scene.AddComponent<CharacterSimulationManager>();
            _scene.Configure(_config);
            _scene.ManualDrive = true;
            scene.SetActive(true);
            _hero = Actor(true, 10, Origin, _light);
            _foe = Actor(false, 20, Origin + Vector3.forward * 1.6f, null);
            _input = _hero.GetComponent<PlayerInputComponent>();
            _sequence = 0;
            Step(0.001f);
        }

        [TearDown]
        public void TearDown()
        {
            if (_scene != null)
            {
                _scene.enabled = false;
            }

            Object.DestroyImmediate(_world);
            foreach (Object asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _assets.Clear();
        }

        [TestCase(0.199f, true)]
        [TestCase(0.200f, true)]
        [TestCase(0.201f, false)]
        public void T01OffhandUsesRawTimeAndSingleRequest(float hold, bool shortPress)
        {
            Input(offhand: true);
            Step(0.001f);
            if (shortPress)
            {
                Input();
                Step(hold);
                Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<ParryAction>());
                Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(35f).Within(0.001f));
            }
            else
            {
                Step(hold);
                Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<BlockAction>());
                Input();
                Step(Dt);
                Assert.That(_hero.Actions.ActiveAction, Is.Null);
                Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(50f));
            }
        }

        [TestCase(0, 0)]
        [TestCase(0, 1)]
        [TestCase(0, 2)]
        [TestCase(0, 3)]
        [TestCase(0, 4)]
        [TestCase(1, 0)]
        [TestCase(1, 1)]
        [TestCase(1, 2)]
        [TestCase(1, 3)]
        [TestCase(1, 4)]
        [TestCase(2, 0)]
        [TestCase(2, 1)]
        [TestCase(2, 2)]
        [TestCase(2, 3)]
        [TestCase(2, 4)]
        [TestCase(3, 0)]
        [TestCase(3, 1)]
        [TestCase(3, 2)]
        [TestCase(3, 3)]
        [TestCase(3, 4)]
        public void T02WindupDeliveryKeepsOneExecutionAndFee(int variant, int sample)
        {
            var entry = _moves[variant];
            float time = sample == 0 ? entry.Window11Start * 0.5f : sample == 1 ? entry.Window11Start
                : sample == 2 ? entry.Window12Start - Q : sample == 3 ? entry.Window12Start : entry.WindupEnd;
            BeginAttack(variant == 3 ? AttackRoute.Roll : AttackRoute.Normal, variant == 3 ? 0 : variant, time, true);
            ulong id = _hero.Actions.ActiveExecutionId;
            if (sample != 4)
            {
                Assert.That(_hero.Combat.Hitbox.QueryCount, Is.Zero);
                Input();
                Step(sample == 0 ? entry.Window11Start : 0.001f);
            }

            var view = _hero.Actions.GetPresentationSnapshot();
            Assert.That(view.ExecutionId, Is.EqualTo(id));
            Assert.That(view.Combat.Attack, Is.SameAs(sample >= 3 ? entry.Charge : entry.Normal));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(36.5f).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T03ThreeSwordHitsUseOrderedSlotsAndOneCostEach(bool charged)
        {
            Set(_hero.Stamina.Config, "_baseRecoveryPerSecond", 0f);
            float expected = 100f;
            for (int i = 0; i < 3; i++)
            {
                Input(attack: true);
                _hero.Controller.Tick(0.001f, 0f);
                _hero.Actions.SubmitAttack(false, _hero.Controller.CurrentInput.Combat.AttackPressId, i, Vector3.forward, _foe);
                Step(0.01f);
                Assert.That(((AttackAction)_hero.Actions.ActiveAction).Command.ComboIndex, Is.EqualTo(i));
                if (charged)
                {
                    Step(0.80f);
                }

                Input();
                Step(0.85f);
                expected -= charged ? 28f : 14f * (1f + (i == 0 ? 0 : i == 1 ? 6553 : 13107) * Q);
                Assert.That(_foe.Health.CurrentHP, Is.EqualTo(expected).Within(0.001f));
            }

            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(9.5f).Within(0.001f));
        }

        [TestCase(WeightClass.Fast, DodgeVariant.QuickStep, AttackRoute.Quickstep, 0.183f)]
        [TestCase(WeightClass.Normal, DodgeVariant.NormalRoll, AttackRoute.Roll, 0.567f)]
        [TestCase(WeightClass.Heavy, DodgeVariant.FatRoll, AttackRoute.Roll, 0.883f)]
        public void T04DodgeFollowupUsesItsOwnMeleeWindow(WeightClass weight, DodgeVariant variant, AttackRoute route, float boundary)
        {
            _hero.SetWeightClassOverride(weight);
            Input(dodge: true, axis: Vector2.up);
            Step(boundary - 0.001f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Variant, Is.EqualTo(variant));
            Input(attack: true);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<DodgeAction>());
            if (!_hero.Actions.PendingRequest.HasValue)
            {
                Input();
                Input(attack: true);
            }

            Step(0.001f);
            Assert.That(((AttackAction)_hero.Actions.ActiveAction).Command.Route, Is.EqualTo(route));
        }

        [Test]
        public void T04SprintSelectsRunAndQuickstepCanDeriveFastRollFirst()
        {
            Input(sprint: true, axis: Vector2.up);
            Step(0.001f);
            Step(0.26f);
            Input(attack: true, sprint: true, axis: Vector2.up);
            Step(Dt);
            Assert.That(((AttackAction)_hero.Actions.ActiveAction).Command.Route, Is.EqualTo(AttackRoute.Run));
            _hero.ResetCharacter();
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Input(dodge: true, axis: Vector2.up);
            Step(0.05f);
            Input();
            Step(0.01f);
            Input(dodge: true, axis: Vector2.up);
            Step(0.15f);
            Step(0.001f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Variant, Is.EqualTo(DodgeVariant.FastRoll));
            Input();
            Step(0.417f);
            Input(attack: true);
            Step(Dt);
            Assert.That(((AttackAction)_hero.Actions.ActiveAction).Command.Route, Is.EqualTo(AttackRoute.Roll));
        }

        [Test]
        public void T06C2RegistersEachSubtrackOnceAcrossTwoBodyParts()
        {
            BeginAttack(AttackRoute.Roll, 2, 0.17f, target: _foe);
            for (int i = 0; i < 8; i++)
            {
                Step(0.018f);
            }

            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(100f - 14f * (1f - 6553 * Q)).Within(0.001f));
            int queries = _hero.Combat.Hitbox.QueryCount;
            Step(0.2f);
            Assert.That(_hero.Combat.Hitbox.QueryCount, Is.EqualTo(queries));
            for (int i = 0; i < 22; i++)
            {
                Step(0.018f);
            }

            Assert.That(_hero.Combat.HitCount, Is.EqualTo(2));
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(73.39987f).Within(0.001f));
            Assert.That(_hero.Combat.Hitbox.SyncsDuringSweeps, Is.Zero);
        }

        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        [TestCase(3, false)]
        public void T07SweepsOnlyLivePortionAndRespectsWalls(int sample, bool hit)
        {
            Set(_sword, "_extendToOwner", false);
            Set(_sword, "_bladeHalfExtents", new Vector3(0.125f, 0.1f, 0.125f));
            foreach (var body in _foe.Combat.Hurtboxes)
            {
                Set(body, "_radius", 0.125f);
                body.Bind(_foe);
            }

            int first = sample == 1 ? 200 : 0;
            int last = sample == 1 ? 350 : 2048;
            if (sample == 3)
            {
                Box("实体阻挡", Origin + new Vector3(0f, 1f, 0.8f), new Vector3(4f, 2f, 0.1f));
            }

            var test = Probe(first, last, (t, id) => new Vector3(sample == 2 ? -1.25f + t * 32f
                : sample == 1 ? 0f : -1f + t * 64f, 0.9f, 1.6f));
            BeginAttack(AttackRoute.Training, 0, 1f / 30f, custom: test);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(hit ? 1 : 0));
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(hit ? 86f : 100f).Within(0.001f));
            int queries = _hero.Combat.Hitbox.QueryCount;
            _hero.TriggerHitstop(1f);
            Step(0.01f);
            Assert.That(_hero.Combat.Hitbox.QueryCount, Is.EqualTo(queries));
        }

        [Test]
        public void T07aPoseTransactionsSynchronizeBeforeFirstQueryAndBatchOnlyOnce()
        {
            CharacterHurtboxComponent part = _foe.Combat.Hurtboxes[0];
            int mask = _scene.HurtboxMask;
            Vector3 old = _foe.Motor.FootPosition + Vector3.up;
            int before = _scene.SyncCount;
            Vector3 far = Origin + Vector3.right * 6f;
            _foe.Motor.Teleport(far);
            Assert.That(_scene.SyncCount, Is.EqualTo(before + 1));
            Assert.That(Physics.OverlapSphere(old, 0.01f, mask), Has.No.Member(part.Receiver));
            Assert.That(Physics.OverlapSphere(far + Vector3.up, 0.01f, mask), Has.Member(part.Receiver));
            _scene.QueueReset(_foe);
            _scene.QueueTeleport(_foe, Origin + Vector3.forward * 1.6f);
            var test = Probe(0, 2048, (t, id) => new Vector3(0f, 0.9f, 1.6f));
            BeginAttack(AttackRoute.Training, 0, Dt, custom: test);
            Assert.That(_scene.SyncCount, Is.EqualTo(before + 2));
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
            Assert.That(_hero.Combat.Hitbox.SyncsDuringSweeps, Is.Zero);
            _foe.ResetCharacter();
            Assert.That(_scene.SyncCount, Is.EqualTo(before + 3));
        }

        [TestCase(false, false, 0f, 0.010f, 15.65217f)]
        [TestCase(true, false, 0.23f, 0.050f, 10.8f)]
        [TestCase(false, true, 0.195f, 0.010f, 7.82609f)]
        [TestCase(false, true, 0.200f, 0.010f, 0f)]
        public void T08CommittedYawAndBakedRootShareTheWindow(bool run, bool windup, float from, float span, float expected)
        {
            _foe.Motor.Teleport(Origin + Vector3.right * 8f);
            AttackDefinition entry = _moves[(int)(run ? Move.RunA1 : windup ? Move.A1Windup : Move.A1)];
            if (from > 0f)
            {
                _foe.Motor.Teleport(Origin + Vector3.forward * 8f);
                BeginAttack(run ? AttackRoute.Run : AttackRoute.Normal, 0, from, true, entry, _foe);
                _foe.Motor.Teleport(_hero.Motor.FootPosition + Vector3.right * 8f);
                Step(span);
            }
            else
            {
                BeginAttack(AttackRoute.Normal, 0, span, true, entry, _foe);
            }

            Assert.That(Mathf.DeltaAngle(0f, _hero.Rotation.YawDegrees), Is.EqualTo(expected).Within(0.05f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T09LungeMatchesKeysOrStopsAtFirstRadiusCrossing(bool target)
        {
            _foe.Motor.Teleport(Origin + Vector3.forward * (target ? 2f : 8f));
            AttackDefinition a = _moves[(int)Move.A1];
            BeginAttack(AttackRoute.Normal, 0, a.FirstActiveTime, custom: a, target: target ? _foe : null);
            Assert.That(_hero.Motor.FootPosition.z - Origin.z, Is.EqualTo(target ? 0.20f : 0.72f).Within(0.02f));
            Step(a.LastActiveTime - a.FirstActiveTime);
            Assert.That(_hero.Motor.FootPosition.z - Origin.z, Is.EqualTo(target ? 0.20f : 1.60f).Within(0.02f));
            if (!target)
            {
                Step(a.Duration - a.LastActiveTime);
                Assert.That(_hero.Motor.FootPosition.z - Origin.z, Is.EqualTo(1.52f).Within(0.02f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T11PowerArmourExpiresAtFirstInterruptBoundary(bool finisher)
        {
            Move move = finisher ? Move.C1 : Move.A1;
            AttackDefinition a = _moves[(int)move];
            Set(a, "_powerArmour", 4f);
            Set(_hero.Combat.Poise, "_poiseDefense", 1f);
            float boundary = a.LastActiveTime + (a.Duration - a.LastActiveTime) * (finisher ? 0.50f : 0.05f);
            Hit(_foe, _hero, 0f, 2f);
            BeginAttack(AttackRoute.Normal, 0, boundary - Q, custom: a);
            Assert.That(_hero.Combat.Interruption, Is.EqualTo(12.5f).Within(0.001f));
            Assert.That(_hero.Combat.Stagger, Is.EqualTo(7.5f).Within(0.001f));
            Hit(_foe, _hero, 0f, 2f);
            Step(Q);
            Assert.That(_hero.Combat.Interruption, Is.EqualTo(115f).Within(0.001f));
            Assert.That(_hero.Combat.Stagger, Is.EqualTo(30f).Within(0.001f));
        }

        [Test]
        public void T12StaggerWinsOverInterruptionAndThawUsesWholeStep()
        {
            Set(_hero.Combat.Poise, "_maxInterruption", 100f);
            Set(_hero.Combat.Poise, "_maxStagger", 100f);
            Hit(_foe, _hero, 0f, 2f);
            Step(0.01f);
            Assert.That(_scene.Damage.LastResult.InterruptionApplied, Is.True);
            Assert.That(_hero.Combat.Interruption, Is.Zero);
            Assert.That(_hero.Combat.Stagger, Is.EqualTo(25f));
            _hero.ResetCharacter();
            _hero.Combat.ApplyResult(new DamageResult(0, _hero, DamageResult.Outcome.Hit, 0f, 0f, 95f, 80f,
                false, false, false, false, default));
            Hit(_foe, _hero, 0f, 2f);
            Step(0.01f);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.Stagger));
            Assert.That(_scene.Damage.LastResult.InterruptionApplied, Is.False);
            Assert.That(_hero.Combat.Interruption + _hero.Combat.Stagger, Is.Zero);
            _hero.ResetCharacter();
            Hit(_foe, _hero, 0f, 0.5f);
            Step(1.99f);
            Step(0.02f);
            Assert.That(_hero.Combat.Interruption, Is.EqualTo(24.4f).Within(0.001f));
            Assert.That(_hero.Combat.Stagger, Is.EqualTo(5f));
        }

        [TestCase(false, 50f, true)]
        [TestCase(false, 50.1f, false)]
        [TestCase(true, 75f, true)]
        [TestCase(true, 75.1f, false)]
        public void T13ShieldArcAndCostUseFrozenFacing(bool large, float angle, bool blocked)
        {
            Block(large);
            Vector3 incoming = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Hit(_foe, _hero, p: 2f, attackOffset: incoming);
            Step(Dt);
            float damage = blocked ? _config.EvaluateDamage(14f, 0f, 0f, true, large ? 160f : 40f) : 14f;
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f - damage).Within(0.001f));
            Assert.That(ReactionOf(_hero), Is.EqualTo(blocked ? Reaction.Block : Reaction.None));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(blocked ? large ? 45f : 40f : 50f).Within(0.001f));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void T13BrokenBlockUsesShieldForCurrentHitAndZeroCostStillAllowsExplicitBreak(bool large, bool free)
        {
            Block(large);
            float balance = free ? 0f : large ? 5f : 10f;
            _hero.Stamina.SpendBlockImpact(50f - balance);
            if (free)
            {
                Set(_config, "_baseBlockCost", 0f);
                Hit(_foe, _hero, p: 2f);
                Step(Dt);
                Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.Block));
            }

            float before = _hero.Health.CurrentHP;
            Hit(_foe, _hero, p: 2f, breaks: free);
            Step(Dt);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.BrokenBlock));
            Assert.That(_hero.Stamina.CurrentStamina, Is.Zero);
            Assert.That(before - _hero.Health.CurrentHP, Is.EqualTo(_config.EvaluateDamage(14f, 0f, 0f, true,
                _hero.Combat.Shield.BaseShieldArmor)).Within(0.001f));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.LogicalDuration, Is.EqualTo(0.933319f).Within(0.00001f));
            Assert.That(_scene.Damage.ProcessedCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T13aRecoveryUsesShieldUntilActualRelease(bool large)
        {
            Set(_hero.Combat, "_overrideShield", true);
            Set(_hero.Combat, "_instanceShield", large ? _great : _light);
            _hero.Stamina.SpendBlockImpact(20f);
            Input(offhand: true);
            _hero.Controller.Tick(0.001f, 0f);
            _hero.Controller.Tick(0.201f, 0f);
            _hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Block, default, ActionTypeFlags.Block,
                45, Vector3.forward, 0d, 0));
            Step(0.082f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(large ? Phase.Warmup : Phase.Held));
            Step(0.018f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Held));
            Input();
            Step(0.020f);
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(30f + 35f * (0.10f * (large ? 0.5f : 0.9f) + 0.02f)).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T13bReleaseDuringBlockHitRevokesDefenseEvenAfterSameFrameRepress(bool repress)
        {
            Block(true);
            Hit(_foe, _hero, p: 1f);
            Step(Dt);
            Hit(_foe, _hero, p: 1f);
            Step(Dt);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.Block));
            float before = _hero.Health.CurrentHP;
            Input();
            if (repress)
            {
                Input(offhand: true);
            }

            Hit(_foe, _hero);
            Step(0.01f);
            Assert.That(before - _hero.Health.CurrentHP, Is.EqualTo(14f).Within(0.001f));
            Step(0.20f);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
        }

        [TestCase(ActionRequestKind.None)]
        [TestCase(ActionRequestKind.Attack)]
        [TestCase(ActionRequestKind.Parry)]
        [TestCase(ActionRequestKind.Dodge)]
        public void T13cResumeOnlyClaimsAnEmptySlot(ActionRequestKind kind)
        {
            Block(true);
            Hit(_foe, _hero, p: 1f);
            Step(0.001f);
            float duration = _hero.Actions.GetPresentationSnapshot().Combat.LogicalDuration;
            Step(duration - 0.06f);
            Input(attack: kind == ActionRequestKind.Attack, offhand: true, parry: kind == ActionRequestKind.Parry,
                dodge: kind == ActionRequestKind.Dodge);
            Step(0.01f);
            ActionRequest? queued = _hero.Actions.PendingRequest;
            Step(0.051f);
            ActionRequest pending = _hero.Actions.PendingRequest.Value;
            Assert.That(pending.Kind, Is.EqualTo(kind == ActionRequestKind.None ? ActionRequestKind.Block : kind));
            Assert.That(pending.SkipWarmup, Is.EqualTo(kind == ActionRequestKind.None));
            if (queued.HasValue)
            {
                Assert.That(pending.InputTime, Is.EqualTo(queued.Value.InputTime));
                Assert.That(pending.Priority, Is.EqualTo(queued.Value.Priority));
            }

            Step(0.001f);
            var view = _hero.Actions.GetPresentationSnapshot();
            Assert.That(view.Kind, Is.EqualTo(pending.Kind));
            if (pending.SkipWarmup)
            {
                Assert.That(view.Combat.Phase, Is.EqualTo(Phase.Held));
            }
        }

        [TestCase(false, 0f, 0f, Reaction.None, 100f, 10f)]
        [TestCase(true, 0f, 0f, Reaction.Recoiled, 0f, 25f)]
        [TestCase(true, 5f, 0f, Reaction.None, 12.5f, 7.5f)]
        [TestCase(true, 0f, 90f, Reaction.Stagger, 0f, 0f)]
        public void T14BlockRecoilUsesAttackersOwnDefenseAndThresholds(bool large, float defense,
            float initialStagger, CombatPresentationSnapshot.ReactionKind reaction, float i, float s)
        {
            Block(large);
            Set(_foe.Combat.Poise, "_poiseDefense", defense);
            Set(_foe.Combat.Poise, "_maxInterruption", 120f);
            Set(_foe.Combat.Poise, "_maxStagger", 100f);
            if (initialStagger > 0f)
            {
                _foe.Combat.ApplyResult(new DamageResult(0, _foe, DamageResult.Outcome.Hit, 0f, 0f, 0f, initialStagger,
                    false, false, false, false, default));
            }

            Hit(_foe, _hero, 0f, 2f);
            Step(0.01f);
            Assert.That(_scene.Damage.ProcessedCount, Is.EqualTo(2));
            Assert.That(ReactionOf(_foe), Is.EqualTo(reaction));
            Assert.That(_foe.Combat.Interruption, Is.EqualTo(i).Within(0.001f));
            Assert.That(_foe.Combat.Stagger, Is.EqualTo(s).Within(0.001f));
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(100f));
        }

        [TestCase(false, 0.099f, 0f, true, false)]
        [TestCase(false, 0.100f, 60f, true, true)]
        [TestCase(false, 0.299f, 0f, true, true)]
        [TestCase(false, 0.300f, 0f, true, false)]
        [TestCase(true, 0.082f, 0f, true, false)]
        [TestCase(true, 0.083f, 60f, true, true)]
        [TestCase(true, 0.249f, 0f, true, true)]
        [TestCase(true, 0.250f, 0f, true, false)]
        [TestCase(false, 0.200f, 60.1f, true, false)]
        [TestCase(false, 0.200f, 0f, false, false)]
        public void T15BothParryWindowsIncludeOnlyOpeningEdge(bool explicitWindow, float time, float angle, bool parryable, bool success)
        {
            Set(_config, "_parryMode", explicitWindow ? CombatConfig.ParryTimingMode.Id13 : CombatConfig.ParryTimingMode.Procedural);
            Vector3 origin = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Input(parry: true);
            Hit(_foe, _hero, parry: parryable, attackOffset: origin);
            Step(time);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(success ? 100f : 86f));
            Assert.That(ReactionOf(_foe), Is.EqualTo(success ? Reaction.Parried : Reaction.None));
            Assert.That(ReactionOf(_hero), Is.EqualTo(!_config.IsParryWindowOpen(time) ? Reaction.FailedParry : Reaction.None));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T15aT16OneRewardForTwoSuccessesThenSubsequentHitUsesNormalDefense(bool large)
        {
            Set(_hero.Combat, "_overrideShield", true);
            Set(_hero.Combat, "_instanceShield", large ? _great : _light);
            int awards = 0;
            ParrySucceededEvent reward = default;
            _hero.Combat.ParrySucceeded += e =>
            {
                awards++;
                reward = e;
            };
            Input(parry: true);
            Step(0.18f);
            ulong id = _hero.Actions.ActiveExecutionId;
            Hit(_foe, _hero);
            Hit(_foe, _hero);
            Step(0.02f);
            Assert.That(awards, Is.EqualTo(1));
            Assert.That(reward.ExecutionId, Is.EqualTo(id));
            Assert.That(reward.BaseFocusReward, Is.EqualTo(50f));
            Assert.That(reward.Defender, Is.SameAs(_hero));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.LocalTime, Is.Zero);
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(35f));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id));
            Assert.That(_foe.Combat.Stagger, Is.EqualTo(50f));
            Hit(_foe, _hero);
            Step(0.01f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(86f));
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.None));
            Assert.That(awards, Is.EqualTo(1));
        }

        [Test]
        public void T17TrainingKnockdownUsesMotorKickAndGroundedGetUp()
        {
            var dummy = (TrainingDummyController)_foe.Controller;
            AttackDefinition test = Probe(0, 2048, (t, i) => new Vector3(0f, 0.9f, -1.6f));
            Set(test, "_overrideStrike", true);
            Set(Get(test, "_strike"), "_knockDown", true);
            Set(Get(test, "_strike"), "_knockUpSpeed", 3f);
            Set(dummy, "_knockdown", test);
            dummy.SetTarget(_hero);
            dummy.Issue(Command.Knockdown);
            Step(0.01f);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.Knockdown));
            Assert.That(_hero.Motor.VerticalSpeed, Is.GreaterThan(0f));
            Vector3 origin = _hero.Motor.FootPosition;
            Step(0.1f);
            Assert.That(origin.z - _hero.Motor.FootPosition.z, Is.EqualTo(0.45f).Within(0.02f));
            Step(0.1f);
            Assert.That(origin.z - _hero.Motor.FootPosition.z, Is.EqualTo(0.60f).Within(0.02f));
            Step(1.3f);
            Step(0.30f);
            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.KnockdownGetUp));
            Step(0.50f);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
        }

        [TestCase(0, 0.04f)]
        [TestCase(1, 0.08f)]
        [TestCase(2, 0.06f)]
        [TestCase(3, 0.10f)]
        public void T18LocalClocksStopBothParticipantsUntilSameThawStep(int kind, float stop)
        {
            if (kind == 2)
            {
                Block(false);
            }
            else if (kind == 3)
            {
                Input(parry: true);
                Step(0.18f);
            }

            Character observer = Actor(false, 30, Origin + Vector3.right * 8f, null);
            Hitstops(0.04f, 0.08f, 0.06f, 0.10f);
            Hit(_foe, _hero, charged: kind == 1);
            Step(0.01f);
            float elapsed = _hero.Actions.ActiveAction?.Elapsed ?? 0f;
            Step(stop - 0.001f);
            Assert.That(_hero.LocalTimeScale, Is.Zero);
            Assert.That(_foe.LocalTimeScale, Is.Zero);
            Assert.That(observer.LocalTimeScale, Is.EqualTo(1f));
            Assert.That(_hero.Actions.ActiveAction?.Elapsed ?? 0f, Is.EqualTo(elapsed));
            Step(0.002f);
            Assert.That(_hero.LocalTimeScale, Is.EqualTo(1f));
            Assert.That(_foe.LocalTimeScale, Is.EqualTo(1f));
        }

        [Test]
        public void T18AttackQueuesDuringHitstopAndPauseRebuildsButtonBaseline()
        {
            BeginAttack(AttackRoute.Normal, 0, 0.35f, custom: _moves[(int)Move.A1]);
            ulong id = _hero.Actions.ActiveExecutionId;
            _hero.TriggerHitstop(0.04f);
            Input(attack: true);
            Input();
            for (int i = 0; i < 4; i++)
            {
                Step(1f / 120f);
                Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id));
                Assert.That(_hero.Actions.ActiveAction.Elapsed, Is.EqualTo(0.35f));
            }

            Assert.That(_hero.Actions.PendingRequest.Value.Attack.PressId, Is.GreaterThan(0u));
            Step(0.12f);
            Step(Dt);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id + 1));
            _hero.ResetCharacter();
            _hero.SetGameplayPaused(true);
            Input(attack: true);
            Step(0.1f);
            _hero.SetGameplayPaused(false);
            Step(Dt);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T19SeparationUsesSharedStartingSnapshotAndNeverSupportsHeads(bool reverse)
        {
            if (reverse)
            {
                _scene.Unregister(_hero);
                _scene.Unregister(_foe);
                _scene.Register(_foe);
                _scene.Register(_hero);
            }

            Set(_config, "_maxSeparationSpeed", 1.2f);
            _foe.Motor.Teleport(Origin + Vector3.right * 0.6f);
            Step(Dt);
            Assert.That(_foe.Motor.FootPosition.x - _hero.Motor.FootPosition.x, Is.EqualTo(0.610f).Within(0.002f));
            Assert.That(_hero.Motor.LastOrdinaryDisplacement.sqrMagnitude, Is.Zero);
            Assert.That(Mathf.Abs(_hero.Motor.LastDisplacement.y), Is.LessThan(0.002f));
            _hero.Motor.Teleport(Origin);
            _foe.Motor.Teleport(Origin);
            Step(Dt);
            Assert.That(_hero.Motor.LastDisplacement.x, Is.EqualTo(-1.2f * Dt).Within(0.002f));
            Assert.That(_foe.Motor.LastDisplacement.x, Is.EqualTo(1.2f * Dt).Within(0.002f));
            _hero.Motor.Teleport(Origin + Vector3.up * _movement.Height);
            _foe.Motor.Teleport(Origin);
            Step(Dt);
            Assert.That(_hero.Motor.Supported, Is.False);
            Assert.That(_hero.Motor.LastDisplacement.x, Is.Zero);
        }

        [Test]
        public void T19PausedInvincibleAndDeadPairsDoNotPush()
        {
            _foe.Motor.Teleport(Origin + Vector3.right * 0.6f);
            Set(_config, "_maxSeparationSpeed", 1.2f);
            _hero.TriggerHitstop(0.1f);
            Step(Dt);
            Assert.That(_foe.Motor.LastDisplacement.x, Is.Zero);
            Step(0.09f);
            Input(dodge: true);
            Step(0.10f);
            Assert.That(_hero.Actions.IsInvincible, Is.True);
            Assert.That(_foe.Motor.LastDisplacement.x, Is.Zero);
            _hero.ResetCharacter();
            _foe.Motor.Teleport(_hero.Motor.FootPosition + Vector3.right * 0.5f);
            Hit(_hero, _foe, 100f);
            Step(Dt);
            Assert.That(_hero.Motor.LastDisplacement.x, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T20TwoQueuedLethalAttacksSurviveSourceDeathAndSkipDeadTarget(bool reverse)
        {
            int deaths = 0;
            _hero.Health.Died += () => deaths++;
            _foe.Health.Died += () => deaths++;
            if (reverse)
            {
                Hit(_foe, _hero, 100f);
                Hit(_hero, _foe, 100f);
            }
            else
            {
                Hit(_hero, _foe, 100f);
                Hit(_foe, _hero, 100f);
            }

            Hit(_hero, _foe, 10f, at: 0.01f);
            Step(0.02f);
            Assert.That(deaths, Is.EqualTo(2));
            Assert.That(_hero.Health.CurrentHP + _foe.Health.CurrentHP, Is.Zero);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<DeathAction>());
            Assert.That(_foe.Actions.ActiveAction, Is.TypeOf<DeathAction>());
            Assert.That(_hero.Actions.ActiveAction.Elapsed, Is.Zero);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
            Assert.That(_scene.Damage.PendingCount, Is.Zero);
        }

        [Test]
        public void T20FlushSupports960EntriesAndStopsAnOverflowingBatch()
        {
            Block(true);
            for (int i = 0; i < 480; i++)
            {
                Hit(_foe, _hero, 0f, at: (479 - i) * 0.00001f);
            }

            Step(0.01f);
            Assert.That(_scene.Damage.PrimaryCount, Is.EqualTo(480));
            Assert.That(_scene.Damage.ProcessedCount, Is.EqualTo(960));
            Assert.That(_scene.Damage.PendingCount, Is.Zero);
            for (int i = 0; i < _config.QueueCapacity; i++)
            {
                Hit(_hero, _foe, 0f);
            }

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("战斗预算溢出，帧 .*执行号 9999，父序 -1"));
            var excess = new DamageRequest(_hero, _foe, _hero.LifeGeneration, _foe.LifeGeneration, 9999, 0, 0f, Vector3.forward,
                Origin, Origin + Vector3.forward, 1f, 0f, 0f, 0f, 0f, false, false, false, 0f, false, default, -1);
            Assert.That(_scene.Damage.Enqueue(in excess), Is.False);
            Assert.That(_scene.Damage.PendingCount, Is.Zero);
        }

        [Test]
        public void T20FlushCommitsOnlyHighestReactionAndInvulnerabilityUsesEndOfA()
        {
            Set(_hero.Combat.Poise, "_maxStagger", 10f);
            Hit(_foe, _hero, 0f, knockdown: true);
            Hit(_foe, _hero, 0f, 1f);
            Step(Dt);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.Stagger));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(1ul));
            _hero.ResetCharacter();
            Input(dodge: true);
            Hit(_foe, _hero);
            Step(0.10f);
            Assert.That(_hero.Actions.IsInvincible, Is.True);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f));
        }

        [TestCase(0f)]
        [TestCase(80f)]
        public void T21DeathWaitsForSupportAndResetInvalidatesOldGeneration(float height)
        {
            uint generation = _hero.LifeGeneration;
            if (height > 0f)
            {
                _hero.Motor.Teleport(Origin + Vector3.up * height);
            }

            Hit(_foe, _hero, 100f);
            Step(Dt);
            ulong id = _hero.Actions.ActiveExecutionId;
            Assert.That(_hero.IsAlive, Is.False);
            Assert.That(_hero.Combat.Hurtboxes[0].Receiver.enabled, Is.False);
            Assert.That(_hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Block, default, ActionTypeFlags.Block,
                45, Vector3.forward, 0d, 0)), Is.False);
            Step(1.50f);
            if (height > 0f)
            {
                Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id));
                for (int i = 0; i < 300 && !_hero.Motor.Supported; i++)
                {
                    Step(Dt);
                }
            }

            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.DeathFinished, Is.True);
            Hit(_foe, _hero, 100f);
            int resetEvents = 0;
            _hero.Health.HealthChanged += (hp, max) =>
            {
                Assert.That(_hero.IsAlive && _hero.Combat.Hurtboxes[0].Receiver.enabled, Is.True);
                Assert.That(_hero.LifeGeneration, Is.EqualTo(generation + 1));
                Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(50f));
                resetEvents++;
            };
            _hero.ResetCharacter();
            Assert.That(resetEvents, Is.EqualTo(1));
            Assert.That(_hero.LifeGeneration, Is.EqualTo(generation + 1));
            Assert.That(_hero.Combat.Hurtboxes[0].Receiver.enabled, Is.True);
            Input(attack: true);
            Step(Dt);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(36.5f).Within(0.001f));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.GreaterThan(id));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void T02AnOldPressCannotChargeAfterTapReleaseOrRepress(int sample)
        {
            Input(attack: true);
            if (sample == 0)
            {
                Input();
            }

            _hero.Controller.Tick(0.001f, 0f);
            uint id = _hero.Controller.CurrentInput.Combat.AttackPressId;
            var command = new AttackCommand(AttackRoute.Normal, 0, id, null, _foe);
            var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee, 15, Vector3.forward, 0d, 0, command);
            Assert.That(_hero.Actions.TrySubmit(request), Is.True);
            if (sample > 0)
            {
                Input();
                if (sample == 2)
                {
                    Input(attack: true);
                }

                _hero.Controller.Tick(0.001f, 0f);
            }

            Step(0.60f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Normal));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(1ul));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(36.5f).Within(0.001f));
        }

        [TestCase(AttackRoute.Run, 13107)]
        [TestCase(AttackRoute.Quickstep, 39321)]
        public void T04SharedRunCUsesTheSelectedWeaponSlot(AttackRoute route, int modifierQ)
        {
            BeginAttack(route, 2, 0.90f, target: _foe);
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(100f - 14f * (1f + modifierQ * Q)).Within(0.001f));
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
        }

        [Test]
        public void T07ZeroDeliverySampleOccursOnlyOncePerExecution()
        {
            AttackDefinition delivery = Probe(0, 1024, (t, i) => new Vector3(0f, 0.9f, 1.6f));
            AttackDefinition windup = _moves[(int)Move.A1Windup];
            Set(windup, "_normal", delivery);
            BeginAttack(AttackRoute.Normal, 0, windup.Window11Start);
            Assert.That(_hero.Combat.Hitbox.QueryCount, Is.EqualTo(1));
            _hero.Combat.Hitbox.TickSweep(delivery, _hero.Actions.ActiveExecutionId, 0f, 0f);
            Assert.That(_hero.Combat.Hitbox.QueryCount, Is.EqualTo(1));
        }

        [Test]
        public void T07aNextASeesPreviousMotorStepBeforeFixedUpdate()
        {
            Set(_sword, "_bladeHalfExtents", new Vector3(0.08f, 0.15f, 0.08f));
            Set(_sword, "_extendToOwner", false);
            _foe.Motor.Teleport(Origin + Vector3.forward * 2.7f);
            var kick = new HitReactionRequest(Reaction.Light, HitDirection.Front, Vector3.back, 2, 1.5f, 0f, 1f, _hero, 80, 0);
            _foe.Actions.ForceEnterHitReaction(kick);
            var delivery = Probe(0, 16384, (t, i) => new Vector3(0f, 0.9f, 1.6f));
            int syncs = _scene.SyncCount;
            BeginAttack(AttackRoute.Training, 0, 0.10f, custom: delivery);
            Assert.That(_hero.Combat.HitCount, Is.Zero);
            Assert.That(_foe.Motor.LastDisplacement.z, Is.EqualTo(-1.125f).Within(0.02f));
            Step(0.005f);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
            Assert.That(_scene.SyncCount - syncs, Is.EqualTo(2));
            _scene.QueueTeleport(_foe, Origin + Vector3.right * 6f);
            _scene.QueueReset(_foe);
            _scene.CommitQueuedPoseChanges();
            Assert.That(_scene.SyncCount - syncs, Is.EqualTo(3));
            Assert.That(Physics.OverlapSphere(Origin + Vector3.right * 6f + Vector3.up, 0.01f, _scene.HurtboxMask),
                Has.Member(_foe.Combat.Hurtboxes[0].Receiver));
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void T13InfiniteStaminaStillHonorsTheStrikeBreakFlag(bool explicitBreak, bool broken)
        {
            Block(true);
            _hero.Stamina.SpendBlockImpact(50f);
            _hero.Stamina.SetInfiniteStamina(true);
            Hit(_foe, _hero, p: 2f, breaks: explicitBreak);
            Step(Dt);
            Assert.That(ReactionOf(_hero), Is.EqualTo(broken ? Reaction.BrokenBlock : Reaction.Block));
            Assert.That(_hero.Stamina.CurrentStamina, Is.Zero);
        }

        [Test]
        public void T15ParryCooldownCountsFromExitAndDoesNotUseRawHitstopTime()
        {
            Input(parry: true);
            Step(_light.AttemptDuration);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(_hero.Combat.ParryCooldown, Is.EqualTo(0.10f).Within(0.00001f));
            _hero.TriggerHitstop(0.2f);
            Input();
            Step(0.01f);
            Input(parry: true);
            Step(0.01f);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
            Assert.That(_hero.Combat.ParryCooldown, Is.EqualTo(0.10f).Within(0.00001f));
            Input();
            Step(0.2f);
            Input(parry: true);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<ParryAction>());
        }

        [Test]
        public void T16FailedParryWinsOverStaggerAndParryBonusOnlyChangesStagger()
        {
            Set(_hero.Combat.Poise, "_maxStagger", 10f);
            Input(parry: true);
            Hit(_foe, _hero, p: 2f);
            Step(0.09f);
            Assert.That(ReactionOf(_hero), Is.EqualTo(Reaction.FailedParry));
            Assert.That(_scene.Damage.LastResult.StaggerApplied, Is.True);
            _hero.ResetCharacter();
            Set(_foe.Combat.Poise, "_maxStagger", 25f);
            Input();
            Step(Dt);
            Input(parry: true);
            Hit(_foe, _hero);
            Step(0.20f);
            Assert.That(ReactionOf(_foe), Is.EqualTo(Reaction.Parried));
            Assert.That(_scene.Damage.LastResult.StaggerApplied, Is.True);
            Assert.That(_foe.Combat.Interruption + _foe.Combat.Stagger, Is.Zero);
        }

        [Test]
        public void T17KickStopsAtWallAndKnockdownWaitsInAir()
        {
            Box("击退墙", Origin + new Vector3(0f, 1f, -0.65f), new Vector3(3f, 2f, 0.2f));
            Hit(_foe, _hero, 0f, knockdown: true);
            Step(Dt);
            Step(0.2f);
            Assert.That(_hero.Motor.FootPosition.z - Origin.z, Is.InRange(-0.25f, 0.01f));
            _hero.ResetCharacter();
            _hero.Motor.Teleport(Origin + Vector3.up * 80f);
            Hit(_foe, _hero, 0f, knockdown: true);
            Step(Dt);
            Step(1.77f);
            Assert.That(_hero.Motor.Supported, Is.False);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.KnockdownHold));
            while (!_hero.Motor.Supported && _hero.Actions.ActiveAction.Elapsed < 7f)
            {
                Step(Dt);
            }

            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.KnockdownGetUp));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T20ContactTimeThenStableIdDecideTheLethalSource(bool earlier)
        {
            Character other = Actor(false, 30, Origin + Vector3.right * 5f, null);
            Hit(other, _hero, 100f, at: 0.001f);
            Hit(_foe, _hero, 100f, at: earlier ? 0.002f : 0.001f);
            Step(Dt);
            Assert.That(_scene.Damage.LastResult.Reaction.Source, Is.SameAs(earlier ? other : _foe));
            Assert.That(_scene.Damage.PendingCount, Is.Zero);
        }

        [Test]
        public void T20IterationGuardClearsDerivedAndUnprocessedEntries()
        {
            Block(true);
            Set(_config, "_flushLimit", 2);
            Hit(_foe, _hero, 0f);
            Hit(_foe, _hero, 0f);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("战斗预算溢出，帧 .*父序 0"));
            Step(Dt);
            Assert.That(_scene.Damage.ProcessedCount, Is.EqualTo(2));
            Assert.That(_scene.Damage.PendingCount, Is.Zero);
        }

        [Test]
        public void SceneHandsBackCollisionAndBothDriversOnDisable()
        {
            Assert.That(Physics.GetIgnoreLayerCollision(10, 10), Is.True);
            _scene.enabled = false;
            Assert.That(_hero.UseInternalUpdate && _foe.UseInternalUpdate, Is.True);
            _scene.enabled = true;
            Assert.That(_scene.ActiveCharacters.Length, Is.EqualTo(2));
            Assert.That(_hero.UseInternalUpdate || _foe.UseInternalUpdate, Is.False);
            Assert.That(_scene.TryGetHurtbox(_foe.Combat.Hurtboxes[1].Receiver.GetInstanceID(), out var found), Is.True);
            Assert.That(found.Owner, Is.SameAs(_foe));
        }

        [Test]
        public void CombatSweepsFlushAndFrameBarriersAllocateZeroAfterWarmup()
        {
            Set(_sword, "_baseDamage", 0f);
            Set(_sword, "_basePoiseDamage", 0f);
            _hero.Stamina.SetInfiniteStamina(true);
            Input();
            AttackDefinition practice = Probe(0, 1024, (t, i) => new Vector3(0f, 0.9f, 1.6f), 4096);
            var command = new AttackCommand(AttackRoute.Training, 0, 1, practice, _foe);
            var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee, 15, Vector3.forward, 0d, 0, command);
            long before = 0;
            int hits = 0;
            for (int frame = 0; frame < 720; frame++)
            {
                if (frame == 120)
                {
                    before = GC.GetAllocatedBytesForCurrentThread();
                }

                if (_hero.Actions.ActiveAction == null)
                {
                    _hero.Actions.TrySubmit(in request);
                }

                Step(1f / 120f);
                hits += _scene.Damage.PrimaryCount;
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(hits, Is.GreaterThan(50));
            Assert.That(bytes, Is.Zero);
            Assert.That(_hero.Combat.Hitbox.SyncsDuringSweeps, Is.Zero);
        }

        [Test]
        public void T01SharedHardwarePressBelongsToOffhandAndIndependentParryStartsOnce()
        {
            Input();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                var bindings = Asset<InputActionAsset>();
                var map = bindings.AddActionMap("Player");
                map.AddAction("Move", InputActionType.Value);
                foreach (string name in new[] { "Sprint", "Crouch", "Jump", "Previous", "Next", "Attack", "Dodge" })
                {
                    map.AddAction(name, InputActionType.Button);
                }

                map.AddAction("Offhand", InputActionType.Button, "<Keyboard>/q");
                map.AddAction("Parry", InputActionType.Button, "<Keyboard>/q").AddBinding("<Gamepad>/leftTrigger");
                Character player = Actor(true, 30, Origin + Vector3.right * 6f, _light, bindings);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                InputSystem.Update();
                Step(Dt);
                Assert.That(player.Actions.ActiveExecutionId, Is.Zero);
                InputSystem.QueueStateEvent(gamepad, new GamepadState { leftTrigger = 1f });
                InputSystem.Update();
                Step(Dt);
                Assert.That(player.Actions.ActiveAction, Is.TypeOf<ParryAction>());
                Assert.That(player.Actions.ActiveExecutionId, Is.EqualTo(1ul));
                Assert.That(player.Stamina.CurrentStamina, Is.EqualTo(35f));
                Step(Dt);
                Assert.That(player.Actions.PendingRequest, Is.Null);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [Test]
        public void T01SameFrameBlockWinsOverAllLowerLegalCandidates()
        {
            Input(offhand: true);
            Step(0.001f);
            Input(attack: true, offhand: true, parry: true, dodge: true);
            Step(0.201f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<BlockAction>());
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(1ul));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(50f));
        }

        [TestCase(0f, 0f)]
        [TestCase(60f, 0.50f)]
        [TestCase(90f, 1f)]
        public void T09AtStopDistanceScalesOnlyTheApproachingVelocity(float yaw, float factor)
        {
            Set(_hero.Combat, "_overrideRadius", true);
            Set(_hero.Combat, "_radius", 0.25f);
            Set(_foe.Combat, "_overrideRadius", true);
            Set(_foe.Combat, "_radius", 0.75f);
            _foe.Motor.Teleport(Origin + Vector3.forward * 2f);
            Set(_config, "_rTTMScale", 0f);
            _hero.Rotation.RequestAttackFacingThisFrame(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, 180f);
            _hero.Rotation.Tick(Dt);
            BeginAttack(AttackRoute.Normal, 0, 0.25f, custom: _moves[(int)Move.A1], target: _foe);
            Vector3 travel = _hero.Motor.LastOrdinaryDisplacement;
            travel.y = 0f;
            Assert.That(travel.magnitude, Is.EqualTo(0.72f * factor).Within(0.02f));
        }

        [Test]
        public void T19ExternalMotionCannotPayForAnOtherwiseStationarySprint()
        {
            _hero.Stamina.SetCombatOverride(true);
            Input(sprint: true);
            Step(0.001f);
            Step(0.251f);
            _hero.Health.HealthChanged += (current, maximum) => _hero.Movement.AddDisplacementThisFrame(Vector3.right * 0.25f);
            Hit(_foe, _hero, 1f);
            Input(sprint: true, axis: Vector2.up);
            Step(Dt);
            var motor = _hero.Motor;
            float gate = _hero.Stamina.Config.RunDisplacementGate;
            Assert.That(_hero.Movement.IsOrdinarySprintStep, Is.True);
            Assert.That(CharacterStaminaComponent.PassesRunDisplacementGate(motor.LastDisplacement, Dt, gate), Is.True);
            Assert.That(CharacterStaminaComponent.PassesRunDisplacementGate(motor.LastOrdinaryDisplacement, Dt, gate), Is.False);
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(50f));
            for (int i = 0; i < 60; i++)
            {
                Step(Dt);
            }

            Assert.That(_hero.Stamina.CurrentStamina, Is.LessThan(50f));
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void T07ProjectedBladeExtendsOnlyTheNearEndTowardItsOwner(bool extend, bool expected)
        {
            _foe.Motor.Teleport(Origin + Vector3.forward * 0.55f);
            foreach (var part in _foe.Combat.Hurtboxes)
            {
                Set(part, "_radius", 0.10f);
                part.Bind(_foe);
            }

            Set(_sword, "_extendToOwner", extend);
            Set(_sword, "_bladeHalfExtents", new Vector3(0.04f, 0.25f, 0.04f));
            var delivery = Probe(0, 2048, (t, i) => new Vector3(0f, 0.9f, 1.7f));
            delivery.TryGetTrack(0, out var track);
            foreach (var key in track.PoseKeys)
            {
                Set(key, "_rotation", Quaternion.Euler(90f, 0f, 0f));
            }

            BeginAttack(AttackRoute.Training, 0, Dt, custom: delivery);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(expected ? 1 : 0));
        }

        [Test]
        public void TrainingComboIssuesThreeDistinctPressesThroughTheNormalSlot()
        {
            var dummy = (TrainingDummyController)_foe.Controller;
            dummy.SetTarget(_hero);
            Set(_foe.Stamina.Config, "_baseRecoveryPerSecond", 0f);
            dummy.Issue(Command.Combo);
            int starts = 0;
            ulong last = 0;
            for (int step = 0; step < 300 && starts < 3; step++)
            {
                Step(Dt);
                if (_foe.Actions.ActiveAction is AttackAction attack && attack.ExecutionId != last)
                {
                    Assert.That(attack.Command.ComboIndex, Is.EqualTo(starts));
                    Assert.That(attack.Command.PressId, Is.EqualTo((uint)starts + 1));
                    Assert.That(attack.Command.Target, Is.SameAs(_hero));
                    last = attack.ExecutionId;
                    starts++;
                }
            }

            Assert.That(starts, Is.EqualTo(3));
            Assert.That(_foe.Stamina.CurrentStamina, Is.EqualTo(9.5f).Within(0.001f));
        }

        [Test]
        public void TrainingShieldChargeAndVariantsUseTheSameActionAdmission()
        {
            var dummy = (TrainingDummyController)_foe.Controller;
            Set(_foe.Combat, "_overrideShield", true);
            Set(_foe.Combat, "_instanceShield", _great);
            dummy.Issue(Command.RaiseShield);
            Step(0.083f);
            Assert.That(_foe.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Held));
            dummy.Issue(Command.ReleaseShield);
            Step(0.01f);
            Assert.That(_foe.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Release));
            Step(0.25f);
            dummy.Issue(Command.Parry);
            Step(0.01f);
            Assert.That(_foe.Actions.ActiveAction, Is.TypeOf<ParryAction>());
            _foe.ResetCharacter();
            dummy.Issue(Command.Charge);
            Step(0.8f);
            Assert.That(_foe.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Charge));
            _foe.ResetCharacter();
            var special = Probe(0, 2048, (t, i) => new Vector3(0f, 0.9f, -1.6f));
            Set(special, "_overrideStrike", true);
            Set(Get(special, "_strike"), "_breaksBlock", true);
            Set(Get(special, "_strike"), "_parryable", AttackDefinition.ParryableMode.Unparryable);
            Set(dummy, "_breakHeavy", special);
            Set(dummy, "_unparryable", special);
            dummy.Issue(Command.Unparryable);
            dummy.Issue(Command.BreaksBlock);
            Step(0.01f);
            Assert.That(_foe.Actions.ActiveAction.Request.Priority, Is.EqualTo(50));
            Assert.That(((AttackAction)_foe.Actions.ActiveAction).Definition, Is.SameAs(special));
        }

        [Test]
        public void GreatshieldTurnsInPlaceOnTheFirstDirectionalFrame()
        {
            Block(true);
            Assert.That(_hero.Targeting, Is.Null);
            Vector3 foot = _hero.Motor.FootPosition;
            float before = _hero.Rotation.YawDegrees;
            Input(offhand: true, axis: Vector2.right);
            Step(Dt);

            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Held));
            Assert.That(_scene.Defense(_hero).IsBlocking, Is.True);
            Assert.That(_hero.Movement.HasFacingOverride, Is.True);
            Assert.That(_hero.Motor.LastOrdinaryDisplacement, Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Distance(foot, _hero.Motor.FootPosition), Is.LessThanOrEqualTo(0.02f));
            AssertCurrentTurn(before, _hero.Controller.WorldMoveDirection, Dt);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void WalkAndRunUseCurrentVelocityOnStartAndOnRedirect(bool sprint, bool lightShield)
        {
            Set(_movement, "_use2DAcceleration", sprint);
            if (lightShield)
            {
                Block(false);
            }

            if (sprint)
            {
                Input(offhand: lightShield, sprint: true);
                Step(0.001f);
                Step(0.251f);
            }

            // 默认 8/60 秒时间窗下，这一正步的走速与跑速均已越过转向门限。
            const float dt = 0.05f;
            float before = _hero.Rotation.YawDegrees;
            Input(offhand: lightShield, sprint: sprint, axis: Vector2.right);
            Step(dt);
            Assert.That(_hero.Movement.Gait, Is.EqualTo(sprint ? Gait.Run : Gait.Walk));
            Assert.That(_hero.Movement.PlanarVelocity.sqrMagnitude, Is.GreaterThanOrEqualTo(0.5625f));
            AssertCurrentTurn(before, _hero.Movement.PlanarVelocity, dt);
            for (int i = 0; i < 3; i++)
            {
                Step(dt);
            }

            before = _hero.Rotation.YawDegrees;
            Input(offhand: lightShield, sprint: sprint, axis: Vector2.up);
            Step(dt);
            AssertCurrentTurn(before, _hero.Movement.PlanarVelocity, dt);
        }

        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void RepeatedFacingPreviewsLeaveHistoryAndDampingForTheMotionStep(bool twoDimensional, bool averaging)
        {
            Set(_movement, "_use2DAcceleration", twoDimensional);
            Set(_movement, "_useInputAveraging", averaging);
            Set(_movement, "_useDirectionSmoothing", true);
            CharacterMovementComponent movement = _hero.Movement;
            CharacterRotationComponent rotation = _hero.Rotation;
            movement.BeginFrameIntent();
            movement.SetMoveIntent(Vector3.right, 1f, true, false);
            movement.SetOverrideVelocityThisFrame(Vector3.right * 3f, Vector3.back * 4f);
            movement.Tick(Dt);
            _hero.Motor.Tick(Dt);
            movement.BeginFrameIntent();
            rotation.BeginFrameIntent();
            movement.SetMoveIntent(Vector3.forward, 1f, false, true);
            movement.LimitSpeedThisFrame(2f);
            Vector3 previous = movement.PlanarVelocity;
            Vector3 history = movement.MeanDesiredVelocity;
            float yaw = rotation.YawDegrees;
            Quaternion pose = _hero.transform.rotation;
            Vector3 expected = movement.PreviewAutonomousFacingDirection(Dt);
            float expectedYaw = rotation.PreviewFrameYaw(Dt);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(movement.PreviewAutonomousFacingDirection(Dt), Is.EqualTo(expected));
                Assert.That(rotation.PreviewFrameYaw(Dt), Is.EqualTo(expectedYaw));
            }

            Assert.That(movement.PlanarVelocity, Is.EqualTo(previous));
            Assert.That(movement.MeanDesiredVelocity, Is.EqualTo(history));
            Assert.That(movement.Gait, Is.EqualTo(Gait.Run));
            Assert.That(movement.IsStealth || movement.HasFacingOverride, Is.False);
            Assert.That(rotation.YawDegrees, Is.EqualTo(yaw));
            Assert.That(_hero.transform.rotation, Is.EqualTo(pose));
            movement.Tick(Dt);
            rotation.Tick(Dt);
            Assert.That(Vector3.Distance(expected, movement.PlanarVelocity), Is.LessThanOrEqualTo(0.00001f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(expectedYaw, rotation.YawDegrees)), Is.LessThanOrEqualTo(0.05f));
        }

        [Test]
        public void IdleBlockIgnoresResidualSpeedAndVelocityOverrideKeepsFacingPrecedence()
        {
            var movement = _hero.Movement;
            var rotation = _hero.Rotation;
            movement.BeginFrameIntent();
            movement.SetOverrideVelocityThisFrame(Vector3.right * 6f, Vector3.right * 6f);
            movement.Tick(Dt);
            _hero.Motor.Tick(Dt);
            movement.BeginFrameIntent();
            rotation.BeginFrameIntent();
            movement.BlockMoveThisFrame();
            float yaw = rotation.YawDegrees;
            Assert.That(movement.PreviewAutonomousFacingDirection(Dt), Is.EqualTo(Vector3.zero));
            movement.Tick(Dt);
            Assert.That(movement.PlanarVelocity.sqrMagnitude, Is.GreaterThan(0.5625f));
            rotation.Tick(Dt);
            Assert.That(rotation.YawDegrees, Is.EqualTo(yaw));

            movement.BeginFrameIntent();
            rotation.BeginFrameIntent();
            movement.BlockMoveThisFrame();
            movement.SetMoveIntent(Vector3.left, 1f, false, false);
            movement.SetOverrideVelocityThisFrame(Vector3.zero, Vector3.right * 2f);
            Assert.That(movement.PreviewAutonomousFacingDirection(Dt), Is.EqualTo(Vector3.right * 2f));
            float predicted = rotation.PreviewFrameYaw(Dt);
            movement.Tick(Dt);
            rotation.Tick(Dt);
            Assert.That(Mathf.DeltaAngle(yaw, rotation.YawDegrees), Is.GreaterThan(0f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(predicted, rotation.YawDegrees)), Is.LessThanOrEqualTo(0.05f));

            movement.SetFacingThisFrame(Vector3.back);
            Assert.That(movement.PreviewAutonomousFacingDirection(Dt), Is.EqualTo(Vector3.back));
            Assert.That(movement.PreviewAutonomousFacingDirection(0f), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void MovingDefensePreviewAndCommitAllocateZeroAcross600Frames()
        {
            Set(_movement, "_useDirectionSmoothing", true);
            float worstAngle = 0f;
            long before = 0;
            for (int i = 0; i < 720; i++)
            {
                if (i == 120)
                {
                    before = GC.GetAllocatedBytesForCurrentThread();
                }

                int side = i / 12 % 4;
                Vector2 axis = side == 0 ? Vector2.right : side == 1 ? Vector2.up : side == 2 ? Vector2.left : Vector2.down;
                Input(sprint: i / 120 % 2 == 0, axis: axis);
                Step(1f / 120f);
                if (i >= 120)
                {
                    worstAngle = Mathf.Max(worstAngle, Vector3.Angle(_scene.Defense(_hero).Forward, _hero.Rotation.Forward));
                }
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
            Assert.That(worstAngle, Is.LessThanOrEqualTo(0.05f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LaterShieldBreakWinsTheFrameAfterTheFirstFrontHitWasBlocked(bool explicitBreak)
        {
            Block(true);
            float balance = explicitBreak ? 20f : 10f;
            _hero.Stamina.SpendBlockImpact(_hero.Stamina.MaxStamina - balance);
            var balances = new List<float>();
            _hero.Stamina.StaminaChanged += (current, maximum) => balances.Add(current);
            ulong blockId = _hero.Actions.ActiveExecutionId;
            Hit(_foe, _hero, damage: 0f, p: 2f, at: 0.001f, attackOffset: Vector3.forward);
            Hit(_foe, _hero, damage: 0f, p: 2f, breaks: explicitBreak, at: 0.010f, attackOffset: Vector3.forward);
            Step(Dt);

            Assert.That(balances, Is.EqualTo(new[] { balance - 5f, balance - 10f }));
            Assert.That(_scene.Damage.PrimaryCount, Is.EqualTo(2));
            Assert.That(_scene.Damage.ProcessedCount, Is.EqualTo(3));
            var snapshot = _hero.Actions.GetPresentationSnapshot();
            Assert.That(snapshot.ExecutionId, Is.EqualTo(blockId + 1));
            Assert.That(snapshot.Combat.Reaction, Is.EqualTo(Reaction.BrokenBlock));
            Assert.That(snapshot.Combat.LogicalDuration, Is.EqualTo(0.933319f).Within(0.00001f));
            Assert.That(DamageSystem.ReactionPriority(Reaction.BrokenBlock), Is.GreaterThan(DamageSystem.ReactionPriority(Reaction.Block)));
        }

        [TestCase(true, AttackRoute.Normal)]
        [TestCase(false, AttackRoute.Run)]
        public void HeldShieldControlsSprintAttackRoute(bool greatshield, AttackRoute expected)
        {
            Block(greatshield);
            Input(offhand: true, sprint: true, axis: Vector2.up);
            Step(0.001f);
            Step(0.251f);
            Assert.That(_hero.Controller.CurrentInput.RunHeld, Is.True);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Held));
            Assert.That(_hero.Movement.IsOrdinarySprintStep, Is.EqualTo(!greatshield));

            Input(attack: true, offhand: true, sprint: true, axis: Vector2.up);
            Step(Dt);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<AttackAction>());
            var command = ((AttackAction)_hero.Actions.ActiveAction).Command;
            Assert.That(command.Route, Is.EqualTo(expected));
            Assert.That(command.ComboIndex, Is.Zero);
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator T21AssembledDeathRetainsOriginalTimeAndFinalBonePose()
        {
            yield return LoadWhitebox();
            foreach (float height in new[] { 0f, 4f, 80f })
            {
                _hero.ResetCharacter();
                _hero.Motor.Teleport(new Vector3(0f, 0.08f + height, 0f));
                Step(Dt);
                _hero.Health.ApplyDamage(_hero.Health.MaxHP);
                _hero.TickPresentation(0f, 0f);
                _heroAnimator.Update(0f);
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death"), Is.True);
                Assert.That(_heroAnimator.GetCurrentAnimatorClipInfo(0)[0].clip.length, Is.EqualTo(5.15f).Within(0.00001f));
                int plays = _hero.Animation.CombatEntryCount;
                for (int i = 0; i < 96; i++)
                {
                    Step(1f / 64f);
                    _heroAnimator.Update(1f / 64f);
                }

                float normalized = _heroAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(1f));
                Assert.That(normalized, Is.EqualTo(1.5f / 5.15f).Within(0.001f));
                Assert.That(_hero.Actions.ActiveExecutionId == 0, Is.EqualTo(height < 80f));
                Assert.That(_hero.Motor.Supported, Is.EqualTo(height < 80f));
                for (int i = 0; i < 256; i++)
                {
                    Step(1f / 64f);
                    _heroAnimator.Update(1f / 64f);
                }

                Transform wrist = _hero.GetComponentInChildren<WeaponComponent>().transform.parent.parent;
                Quaternion last = wrist.localRotation;
                Vector3 position = wrist.localPosition;
                _heroAnimator.Update(0.5f);
                Assert.That(Quaternion.Angle(last, wrist.localRotation), Is.LessThanOrEqualTo(0.05f));
                Assert.That(Vector3.Distance(position, wrist.localPosition), Is.LessThan(0.00001f));
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death"), Is.True);
                _hero.Motor.Teleport(_hero.Motor.FootPosition + Vector3.right);
                _hero.TickPresentation(0f, 1f);
                _heroAnimator.Update(0f);
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death"), Is.True);
                Assert.That(_hero.Animation.CombatEntryCount, Is.EqualTo(plays));
                Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
                _hero.ResetCharacter();
                _heroAnimator.Update(0f);
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death"), Is.False);
                Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(1f));
                TestContext.Out.WriteLine($"T21 height={height} m, death progress at 1.5 s={normalized:F6}, replays=0");
            }
        }

        [UnityTest]
        public IEnumerator T22AssembledBarsRebindOnceProjectAndRecover()
        {
            yield return LoadWhitebox();
            foreach (Character source in new[] { _hero, _hero, _foe })
            {
                _playerHUD.Bind(source);
                _targetHUD.Bind(source);
                Assert.That(_playerHUD.Source, Is.SameAs(source));
                Assert.That(_targetHUD.Source, Is.SameAs(source));
                Assert.That(_playerHUD.Weapon, Is.SameAs(source.Combat.Weapon));
                Assert.That(_playerHUD.Shield, Is.SameAs(source.Combat.Shield));
                Assert.That(Subscriptions(source.Health, "HealthChanged", _playerHUD), Is.EqualTo(1));
                Assert.That(Subscriptions(source.Health, "Died", _targetHUD), Is.EqualTo(1));
                Assert.That(Subscriptions(source.Stamina, "StaminaChanged", _playerHUD), Is.EqualTo(1));
                Assert.That(Subscriptions(source.Combat, "PoiseChanged", _targetHUD), Is.EqualTo(1));
            }

            Assert.That(Subscriptions(_hero.Health, "HealthChanged", _playerHUD), Is.Zero);
            Assert.That(Subscriptions(_hero.Combat, "PoiseChanged", _targetHUD), Is.Zero);
            _hero.Health.ApplyDamage(30f);
            Assert.That(_playerHUD.HealthFill, Is.EqualTo(1f));
            _foe.Health.ApplyDamage(50f);
            _foe.Stamina.TrySpendStartup(60f, 1f, 1, false);
            Assert.That(_playerHUD.HealthFill, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(_targetHUD.HealthFill, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(_targetHUD.transform.Find("HP/Fill").GetComponent<Image>().fillAmount, Is.EqualTo(0.5f));
            Assert.That(_foe.Stamina.CurrentStamina, Is.LessThan(0f));
            Assert.That(_playerHUD.StaminaFill, Is.Zero);
            Transform point = _foe.transform.Find("Points/HUDPoint");
            Camera view = _camera.GetComponent<Camera>();
            Vector3 direction = view.transform.forward;
            foreach (float d in new[] { 15f, 15.01f, -1f, 8f })
            {
                view.transform.position = point.position - direction * d;
                _targetHUD.Project();
                Assert.That(_targetHUD.IsVisible, Is.EqualTo(d > 0f && d <= 15f));
                if (_targetHUD.IsVisible)
                {
                    Assert.That(Vector2.Distance(view.WorldToScreenPoint(point.position), _targetHUD.ScreenPosition), Is.LessThanOrEqualTo(1f));
                }
            }

            _foe.Health.ApplyDamage(50f);
            Assert.That(_targetHUD.IsVisible, Is.False);
            Set(_foe.Health, "_overrideMaxHP", true);
            Set(_foe.Health, "_maxHP", 150f);
            _foe.ResetCharacter();
            Assert.That(_targetHUD.IsVisible, Is.True);
            Assert.That(_targetHUD.HealthFill, Is.EqualTo(1f));
            Assert.That(_playerHUD.StaminaFill, Is.EqualTo(1f));
            _targetHUD.enabled = false;
            Assert.That(Subscriptions(_foe.Health, "HealthChanged", _targetHUD), Is.Zero);
            _targetHUD.enabled = true;
            Assert.That(_targetHUD.Source, Is.SameAs(_foe));
            _playerHUD.Unbind();
            _targetHUD.Unbind();
            Assert.That(Subscriptions(_foe.Health, "Died", _playerHUD), Is.Zero);
            Assert.That(Subscriptions(_foe.Health, "HealthChanged", _targetHUD), Is.Zero);
            Assert.That(_targetHUD.IsVisible, Is.False);
        }

        [UnityTest]
        public IEnumerator T22aBlockSpeedsReplaysAndFrozenPhaseChanges()
        {
            yield return LoadWhitebox();
            int layer = _heroAnimator.GetLayerIndex("ShieldUpper");
            foreach (ShieldDefinition shield in new[] { _light, _great })
            {
                _hero.Combat.ResetTrainingProfile(shield, false);
                for (int level = 1; level <= 5; level++)
                {
                    float duration = shield.GetBlockReactionDuration(level);
                    int before = _hero.Animation.CombatEntryCount;
                    ForceReaction(Reaction.Block, duration);
                    _hero.TickPresentation(0f, 0f);
                    _heroAnimator.Update(0f);
                    Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(layer).IsName("ShieldUpper.BlockHit"), Is.True);
                    Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(shield.BlockHitClip.length / duration).Within(0.001f));
                    Assert.That(_heroAnimator.GetLayerWeight(layer), Is.EqualTo(1f));
                    Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).speedMultiplier, Is.EqualTo(1f));
                    Step(duration * 0.5f);
                    _heroAnimator.Update(duration * 0.5f);
                    Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(layer).normalizedTime, Is.EqualTo(0.5f).Within(0.001f));
                    _hero.TickPresentation(0f, 0f);
                    _heroAnimator.Update(0.1f);
                    Assert.That(_heroAnimator.speed, Is.Zero);
                    Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(shield.BlockHitClip.length / duration).Within(0.001f));
                    Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(layer).normalizedTime, Is.EqualTo(0.5f).Within(0.001f));
                    Assert.That(_hero.Animation.CombatEntryCount, Is.EqualTo(before + 1));
                    TestContext.Out.WriteLine($"T22a shield={shield.ShieldType}, level={level}, duration={duration:F6}, speed={_heroAnimator.GetFloat("ActionSpeed"):F6}, midpoint={_heroAnimator.GetCurrentAnimatorStateInfo(layer).normalizedTime:F6}");
                }

                _hero.ResetCharacter();
                Input(parry: true);
                Step(0.18f);
                _heroAnimator.Update(0f);
                var parry = (ParryAction)_hero.Actions.ActiveAction;
                ulong id = parry.ExecutionId;
                int attempt = _hero.Animation.CombatEntryCount;
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(0.18f / shield.AttemptDuration).Within(0.001f));
                Assert.That(parry.TryEnterSuccess(id), Is.True);
                _hero.TickPresentation(0f, 0f);
                _hero.TickPresentation(0f, 0f);
                _heroAnimator.Update(0f);
                Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id));
                Assert.That(_heroAnimator.GetCurrentAnimatorClipInfo(0)[0].clip, Is.SameAs(shield.SuccessClip));
                Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(shield.SuccessClip.length / shield.SuccessDuration).Within(0.001f));
                Assert.That(_hero.Animation.CombatEntryCount, Is.EqualTo(attempt + 1));
                Assert.That(_heroAnimator.GetLayerWeight(layer), Is.Zero);
                Input();
                Step(Dt);
            }
        }

        [UnityTest]
        public IEnumerator T22aDirectionalReactionsAttackTrailsAndShieldPhases()
        {
            yield return LoadWhitebox();
            var trail = _hero.GetComponentInChildren<TrailRenderer>();
            foreach (Reaction reaction in new[] { Reaction.Light, Reaction.FailedParry, Reaction.Medium, Reaction.Heavy,
                Reaction.Massive, Reaction.Stagger, Reaction.Recoiled, Reaction.Parried, Reaction.BrokenBlock, Reaction.Knockdown })
            {
                foreach (HitDirection direction in Enum.GetValues(typeof(HitDirection)))
                {
                    ForceReaction(reaction, 0.75f, direction);
                    _hero.Actions.ActiveAction.Advance(0.375f);
                    _hero.TickPresentation(0f, 0f);
                    _heroAnimator.Update(0f);
                    var clip = _heroAnimator.GetCurrentAnimatorClipInfo(0)[0].clip;
                    Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(clip.length / 0.75f).Within(0.001f));
                    Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(0.5f).Within(0.001f));
                    int additive = _heroAnimator.GetLayerIndex("HitDirection");
                    bool hasDirection = reaction >= Reaction.Medium && reaction <= Reaction.Stagger;
                    Assert.That(_heroAnimator.GetLayerWeight(additive), Is.EqualTo(hasDirection ? 1f : 0f));
                    if (hasDirection)
                    {
                        Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(additive).IsName("HitDirection." + direction + "MidAdditive"), Is.True);
                    }
                }
            }

            _hero.ResetCharacter();
            _hero.Motor.CalibrateOnFlatGround();
            _foe.Motor.Teleport(new Vector3(8f, 0.08f, 0f));
            BeginAttack(AttackRoute.Roll, 2, 0.2f);
            _heroAnimator.Update(0f);
            var snapshot = _hero.Actions.GetPresentationSnapshot().Combat;
            Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(snapshot.Attack.Clip.length / snapshot.LogicalDuration).Within(0.001f));
            Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(0.2f / snapshot.LogicalDuration).Within(0.001f));
            Assert.That(trail.emitting, Is.True);
            Step(0.2f);
            Assert.That(trail.emitting, Is.False);
            Step(0.20f);
            Assert.That(trail.emitting, Is.True);
            ForceReaction(Reaction.Light, 0.64f);
            _hero.TickPresentation(0f, 0f);
            Assert.That(trail.emitting, Is.False);
            Assert.That(trail.positionCount, Is.Zero);
            _hero.Combat.ResetTrainingProfile(_great, false);
            Input(offhand: true);
            Step(0.001f);
            Step(0.201f);
            _hero.Actions.CancelCurrent(ActionCancelReason.Reset);
            var block = new ActionRequest(ActionRequestKind.Block, default, ActionTypeFlags.Block, 45, Vector3.forward, 0d, 0);
            Assert.That(_hero.Actions.TrySubmit(block), Is.True);
            Step(0.0415f);
            int upper = _heroAnimator.GetLayerIndex("ShieldUpper");
            Assert.That(_heroAnimator.GetLayerWeight(upper), Is.EqualTo(0.5f).Within(0.001f));
            Step(0.0415f);
            Assert.That(_heroAnimator.GetLayerWeight(upper), Is.EqualTo(1f));
            Input();
            Step(0.125f);
            Assert.That(_heroAnimator.GetLayerWeight(upper), Is.EqualTo(0.5f).Within(0.001f));
            Step(0.126f);
            Assert.That(_heroAnimator.GetFloat("ActionSpeed"), Is.EqualTo(1f));
            Assert.That(_heroAnimator.GetLayerWeight(upper), Is.Zero);
        }

        [UnityTest]
        public IEnumerator T23TimestampedA1AndC2AgreeAtThirtySixtyAnd144Hz()
        {
            yield return LoadWhitebox();
            UseFixtureCombatConfig();
            Set(_config, "_baseKickDistance", 0f);
            _hero.Targeting.UnregisterTarget(_foe.Combat.Marker);
            foreach (bool c2 in new[] { false, true })
            {
                int firstOrder = -1;
                Vector3 firstDisplacement = default;
                float firstThaw = 0f;
                foreach (int fps in new[] { 30, 60, 144 })
                {
                    float dt = 1f / fps;
                    _hero.Motor.Teleport(new Vector3(0f, 0.08f, 0f));
                    _foe.Motor.Teleport(new Vector3(0f, 0.08f, 2.0f));
                    _hero.ResetCharacter();
                    _foe.ResetCharacter();
                    _hero.Stamina.FreezeRecovery(60f);
                    Vector3 origin = _hero.Motor.FootPosition;
                    Input();
                    if (c2)
                    {
                        var cmd = new AttackCommand(AttackRoute.Roll, 2, 1, null, null);
                        var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee, 15,
                            Vector3.forward, 0d, 0, cmd);
                        Assert.That(_hero.Actions.TrySubmit(in request), Is.True);
                    }
                    else
                    {
                        Input(attack: true);
                    }

                    int hits = 0;
                    int order = 0;
                    float presentationEdge = -1f;
                    for (int i = 0; i < fps * 3; i++)
                    {
                        if (!c2 && i == fps / 6)
                        {
                            Input();
                        }

                        Step(dt);
                        if (presentationEdge < 0f && _hero.Actions.GetPresentationSnapshot().Combat.Phase == Phase.Normal)
                        {
                            _heroAnimator.Update(0f);
                            Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName(c2 ? "Base Layer.Roll_C2" : "Base Layer.A1"), Is.True);
                            presentationEdge = (i + 1) * dt;
                        }

                        if (_scene.Damage.PrimaryCount > 0)
                        {
                            hits += _scene.Damage.PrimaryCount;
                            order = order * 16 + 1 + (int)_scene.Damage.LastResult.Reaction.Kind;
                        }
                    }

                    Vector3 displacement = _hero.Motor.FootPosition - origin;
                    float edgeDelay = presentationEdge - (c2 ? 0f : 1f / 6f);
                    Assert.That(edgeDelay, Is.InRange(-0.00001f, dt + 0.00001f));
                    float hpSpent = _foe.Health.MaxHP - _foe.Health.CurrentHP;
                    float spSpent = _hero.Stamina.MaxStamina - _hero.Stamina.CurrentStamina;
                    Assert.That(hits, Is.EqualTo(c2 ? 2 : 1), $"fps={fps}, C2={c2}");
                    Assert.That(_foe.Health.CurrentHP, Is.EqualTo(c2 ? 73.39987f : 86f).Within(0.001f));
                    Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(36.5f).Within(0.001f));
                    Assert.That(displacement.z, Is.EqualTo(c2 ? 1.74f : 1.52f).Within(0.02f));
                    _foe.ResetCharacter();
                    Hit(_hero, _foe, 0f, 0.5f);
                    for (int i = 0; i < fps * 5 / 2; i++)
                    {
                        Step(dt);
                    }

                    float thaw = _foe.Combat.Interruption;
                    Assert.That(thaw, Is.InRange(9f, 11f));
                    if (firstOrder < 0)
                    {
                        firstOrder = order;
                        firstDisplacement = displacement;
                        firstThaw = thaw;
                    }

                    Assert.That(order, Is.EqualTo(firstOrder));
                    Assert.That(Vector3.Distance(displacement, firstDisplacement), Is.LessThanOrEqualTo(0.02f));
                    Assert.That(Mathf.Abs(firstThaw - thaw), Is.LessThanOrEqualTo(1f));
                    TestContext.Out.WriteLine($"T23 {(c2 ? "C2" : "A1")} {fps} fps: hits={hits}, HP cost={hpSpent:F5}, SP cost={spSpent:F3}, order={order}, travel={displacement.z:F5} m, thaw={thaw:F5}, edge delay={edgeDelay:F6} s");
                }
            }
        }

        [UnityTest]
        public IEnumerator T23RealHitstopKeepsBothAnimatorsAndOneQueuedPressOnTheLocalClock()
        {
            yield return LoadWhitebox();
            _foe.Motor.Teleport(new Vector3(0f, 0.08f, 10f));
            BeginAttack(AttackRoute.Normal, 0, 0.35f, custom: _hero.Combat.Weapon.GetAttack(AttackRoute.Normal, 0).Normal);
            Hit(_hero, _foe, 14f);
            Step(0.001f);
            var action = _hero.Actions.ActiveAction;
            float time = action.Elapsed;
            ulong id = action.ExecutionId;
            Input(attack: true);
            Input();
            for (int i = 0; i < 4; i++)
            {
                Step(1f / 120f);
                Assert.That(_heroAnimator.speed, Is.Zero);
                Assert.That(_dummyAnimator.speed, Is.Zero);
                Assert.That(action.Elapsed, Is.EqualTo(time));
            }

            Assert.That(_hero.Actions.PendingRequest.HasValue, Is.True);
            Step(0.12f);
            Step(Dt);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(id + 1));
            Assert.That(_heroAnimator.speed, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator T23SixHundredAssembledCombatFramesAllocateZeroWithBothAnimatorsAndHUD()
        {
            yield return LoadWhitebox();
            Set(_foe.Health, "_overrideMaxHP", true);
            Set(_foe.Health, "_maxHP", 100000f);
            _foe.Combat.ResetTrainingProfile(_light, true);
            _foe.Stamina.SetInfiniteStamina(true);
            _hero.Motor.Teleport(new Vector3(0f, 0.08f, 0f));
            var dummy = (TrainingDummyController)_foe.Controller;
            int hits = 0;
            int blocks = 0;
            int separation = 0;
            long total = 0;
            long peak = 0;
            for (int frame = 0; frame < 720; frame++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                if (frame % 120 == 0)
                {
                    _foe.Motor.Teleport(_hero.Motor.FootPosition + Vector3.forward * 0.60f);
                    dummy.SetTarget(_hero);
                    dummy.Issue(Command.RaiseShield);
                }

                if (_hero.Actions.ActiveAction == null)
                {
                    Input(attack: true);
                    Input();
                }

                float distance = Vector3.Distance(_hero.Motor.FootPosition, _foe.Motor.FootPosition);
                Step(Dt);
                _heroAnimator.Update(Dt);
                _dummyAnimator.Update(Dt);
                _targetHUD.Project();
                Canvas.ForceUpdateCanvases();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (frame >= 120)
                {
                    total += bytes;
                    peak = Math.Max(peak, bytes);
                    hits += _scene.Damage.PrimaryCount;
                    blocks += _foe.Actions.GetPresentationSnapshot().Combat.Reaction == Reaction.Block ? 1 : 0;
                    separation += distance < 0.80f ? 1 : 0;
                }
            }

            TestContext.Out.WriteLine($"T23 warmup=120, samples=600, bytes={total}, max/frame={peak}, primary={hits}, block frames={blocks}, overlap frames={separation}");
            Assert.That(hits, Is.GreaterThan(0));
            Assert.That(blocks, Is.GreaterThan(0));
            Assert.That(separation, Is.GreaterThan(0));
            Assert.That(_targetHUD.IsVisible, Is.True);
            Assert.That(_targetHUD.HealthFill, Is.LessThan(1f));
            Assert.That(_playerHUD.Source, Is.SameAs(_hero));
            Assert.That(total, Is.Zero);
        }

        [UnityTest]
        public IEnumerator T24aAssembledSceneOwnsBothDriversAndRecyclesBothColliderKeys()
        {
            yield return LoadWhitebox();
            Assert.That(_scene.ActiveCharacters.Length, Is.EqualTo(2));
            Assert.That(_hero.UseInternalUpdate || _foe.UseInternalUpdate, Is.False);
            Assert.That(_foe.Combat.Marker.Owner, Is.SameAs(_foe));
            Assert.That(_scene.HurtboxMask, Is.EqualTo(1 << LayerMask.NameToLayer("Hurtbox")));
            Assert.That(LayerMask.NameToLayer("Hurtbox"), Is.EqualTo(11));
            Assert.That(Physics.autoSyncTransforms, Is.False);
            Assert.That(_scene.Config.StaticMask.value, Is.EqualTo(LayerMask.GetMask("WorldStatic", "Terrain")));
            Assert.That(_hero.Movement.Config.GroundMask.value & ((1 << 10) | (1 << 11)), Is.Zero);
            _scene.Unregister(_foe);
            GameObject staging = Child("两部位", _foe.transform.parent);
            staging.SetActive(false);
            GameObject copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/EnemyDummy_Stage3.prefab"), staging.transform);
            var other = Child("Second", copy.transform.Find("Hurtboxes"));
            other.layer = LayerMask.NameToLayer("Hurtbox");
            Set(other.AddComponent<CharacterHurtboxComponent>(), "_partId", 1);
            staging.SetActive(true);
            Character actor = copy.GetComponent<Character>();
            for (int k = 0; k < 2; k++)
            {
                Assert.That(_scene.Register(actor), Is.True);
                Assert.That(actor.Combat.ColliderIds.Length, Is.EqualTo(2));
                int sync = _scene.SyncCount;
                int before = actor.Motor.SubmissionCount;
                Step(Dt);
                Assert.That(actor.Motor.SubmissionCount, Is.EqualTo(before + 1));
                Assert.That(_scene.SyncCount, Is.EqualTo(sync + 1));
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(_scene.TryGetHurtbox(actor.Combat.ColliderIds[i], out var body), Is.True);
                    Assert.That(body.Owner, Is.SameAs(actor));
                    Assert.That(body.PartId, Is.EqualTo(i));
                }

                _scene.Unregister(actor);
                Assert.That(_scene.TryGetHurtbox(actor.Combat.ColliderIds[0], out _), Is.False);
                Assert.That(_scene.TryGetHurtbox(actor.Combat.ColliderIds[1], out _), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator T24StationsExerciseLiveThinTargetMutualKillAndProfileReset()
        {
            yield return LoadWhitebox();
            Stage3WhiteboxStation station = _playerHUD.GetComponentInParent<Stage3WhiteboxStation>();
            station.PrepareDrill(0);
            Assert.That(_foe.Combat.Hurtboxes[0].Radius, Is.EqualTo(0.05f).Within(0.001f));
            for (int i = 0; i < 30; i++)
            {
                Step(1f / 30f);
            }

            Assert.That(_foe.Health.CurrentHP, Is.LessThan(_foe.Health.MaxHP));
            station.PrepareDrill(1);
            int mutualHits = 0;
            for (int i = 0; i < 60 && _hero.IsAlive && _foe.IsAlive; i++)
            {
                Step(Dt);
                mutualHits = _scene.Damage.PrimaryCount;
                if (i == 0)
                {
                    Assert.That(_hero.Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.Attack));
                    Assert.That(_foe.Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.Attack));
                }
            }

            Assert.That(mutualHits, Is.EqualTo(2), $"HP={_hero.Health.CurrentHP}/{_foe.Health.CurrentHP}, feet={_hero.Motor.FootPosition}/{_foe.Motor.FootPosition}, yaw={_hero.Rotation.YawDegrees}/{_foe.Rotation.YawDegrees}");
            Assert.That(_hero.IsAlive || _foe.IsAlive, Is.False);
            station.SelectProfile(1);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f));
            Assert.That(_foe.Health.CurrentHP, Is.EqualTo(100f));
            Assert.That(_foe.Combat.Shield, Is.SameAs(_great));
            Assert.That(_foe.Combat.Hurtboxes[0].Radius, Is.EqualTo(26214f * Q).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator T24HeroShieldButtonsResetOnlyHeroAndSynchronizeModelsAndHud()
        {
            yield return LoadWhitebox();
            var station = _playerHUD.GetComponentInParent<Stage3WhiteboxStation>();
            station.SelectProfile(1);
            var woodenView = (GameObject)Get(_hero.Animation, "_woodenShieldView");
            var greatView = (GameObject)Get(_hero.Animation, "_greatshieldView");
            var shieldLabel = _playerHUD.transform.Find("Shield").GetComponent<Text>();
            uint dummyGeneration = _foe.LifeGeneration;
            var sharedConfigs = new Dictionary<ScriptableObject, string>();
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/GameData/Configs" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                sharedConfigs.Add(asset, EditorJsonUtility.ToJson(asset));
            }

            var choices = new[]
            {
                (Button: "主角大盾", Shield: _great, Label: "冰川大盾"),
                (Button: "主角无盾", Shield: (ShieldDefinition)null, Label: "无盾"),
                (Button: "主角木盾", Shield: _light, Label: "木盾")
            };
            foreach (var choice in choices)
            {
                uint generation = _hero.LifeGeneration;
                Button button = station.transform.Find(choice.Button).GetComponent<Button>();
                Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1));
                Assert.That(button.onClick.GetPersistentTarget(0), Is.SameAs(station));
                Assert.That(button.onClick.GetPersistentMethodName(0), Is.EqualTo(nameof(station.SelectHeroShield)));
                button.onClick.Invoke();

                Assert.That(_hero.LifeGeneration, Is.EqualTo(generation + 1));
                Assert.That(_hero.Combat.Shield, Is.SameAs(choice.Shield));
                Assert.That(woodenView.activeSelf, Is.EqualTo(choice.Shield == _light));
                Assert.That(greatView.activeSelf, Is.EqualTo(choice.Shield == _great));
                Assert.That(_playerHUD.Shield, Is.SameAs(choice.Shield));
                Assert.That(shieldLabel.text, Is.EqualTo(choice.Label));
                Assert.That(_foe.LifeGeneration, Is.EqualTo(dummyGeneration));
                Assert.That(_foe.Combat.Shield, Is.SameAs(_great));
                foreach (var config in sharedConfigs)
                {
                    Assert.That(EditorJsonUtility.ToJson(config.Key), Is.EqualTo(config.Value), config.Key.name);
                }
            }
        }

        [UnityTest]
        public IEnumerator T24LegacyScenesRunWithOnlyTheInternalCharacterClock()
        {
            _world.SetActive(false);
            for (int stage = 1; stage <= 2; stage++)
            {
                string path = $"Assets/Scenes/Stage{stage}_WhiteboxTest.unity";
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
                _assembledScene = SceneManager.GetSceneByPath(path);
                bool found = false;
                foreach (GameObject root in _assembledScene.GetRootGameObjects())
                {
                    Assert.That(root.GetComponentsInChildren<CharacterSimulationManager>(true), Is.Empty);
                    foreach (Character actor in root.GetComponentsInChildren<Character>(true))
                    {
                        Assert.That(actor.UseInternalUpdate, Is.True);
                        found = true;
                    }
                }

                Assert.That(found, Is.True);
                yield return SceneManager.UnloadSceneAsync(_assembledScene);
            }
        }

        private void UseFixtureCombatConfig()
        {
            _scene.enabled = false;
            Set(_scene, "_config", _config);
            Set(_hero.Combat, "_config", _config);
            Set(_foe.Combat, "_config", _config);
            _scene.enabled = true;
        }

        private void ForceReaction(Reaction kind, float duration, HitDirection direction = HitDirection.Front)
        {
            var reaction = new HitReactionRequest(kind, direction, Vector3.forward, 2, 0f, 0f, duration, _foe, (ulong)++_sequence, 0);
            _hero.Actions.ForceEnterHitReaction(in reaction);
        }

        private static int Subscriptions(object source, string field, object view)
        {
            var callback = (Delegate)Get(source, field);
            return callback == null ? 0 : Array.FindAll(callback.GetInvocationList(), entry => ReferenceEquals(entry.Target, view)).Length;
        }

        [UnityTest]
        public IEnumerator NormalRollRecoveryKeepsFeetDirectionAndIdlePose([ValueSource(nameof(RollScenarios))] int scenario)
        {
            yield return LoadWhitebox();
            bool combat = scenario >= 3;
            PrepareRollScenario(combat);
            Vector2 axis = scenario % 3 == 0 ? Vector2.up : scenario % 3 == 1 ? Vector2.right : Vector2.down;
            Transform root = _heroAnimator.transform.Find("Skeleton_GRP/root_JNT");
            Transform spine = Array.Find(root.GetComponentsInChildren<Transform>(), t => t.name == "spineC1_mainJoint1_JNT");
            Pose previousRoot = new Pose(root.localPosition, root.localRotation);
            Pose previousSpine = new Pose(spine.localPosition, spine.localRotation);
            Vector3 origin = _hero.Motor.FootPosition;
            Vector3 previousFoot = origin;
            bool sawStart = false;
            bool recovery = false;
            bool fadedToIdle = false;
            float lockedDirection = 0f;
            float recoveryTravel = 0f;
            for (int frame = 1; frame <= 83; frame++)
            {
                Input(dodge: frame == 1, axis: frame == 1 ? axis : Vector2.zero);
                Step(Dt);
                _heroAnimator.Update(Dt);
                var current = _heroAnimator.GetCurrentAnimatorStateInfo(0);
                var next = _heroAnimator.GetNextAnimatorStateInfo(0);
                sawStart |= current.IsName("Base Layer.NormalRollStart");
                float direction = _heroAnimator.GetFloat("RollDirection");
                if (recovery)
                {
                    recoveryTravel += Vector3.Distance(_hero.Motor.FootPosition, previousFoot);
                    Assert.That(direction, Is.EqualTo(lockedDirection));
                }
                else if (next.IsName("Base Layer.NormalRollEnd") || current.IsName("Base Layer.NormalRollEnd"))
                {
                    Assert.That(frame * Dt, Is.EqualTo(0.633f).Within(Dt));
                    Assert.That(Vector3.Distance(origin, _hero.Motor.FootPosition), Is.EqualTo(5.599440f).Within(0.02f));
                    recovery = true;
                    lockedDirection = direction;
                }

                bool nearCut = Mathf.Abs(frame - 38) <= 10 || Mathf.Abs(frame - 65) <= 10;
                CheckRollBoneStep(root, ref previousRoot, nearCut, 0.05f, 0.05f);
                CheckRollBoneStep(spine, ref previousSpine, nearCut, 0.10f, 30f);

                if (_hero.Actions.ActiveExecutionId == 0)
                {
                    Assert.That(frame * Dt, Is.GreaterThanOrEqualTo(1.067f));
                    fadedToIdle |= AssertRollIdleFrame(current, next, combat);
                }

                previousFoot = _hero.Motor.FootPosition;
            }

            Assert.That(sawStart && recovery && fadedToIdle, Is.True);
            Assert.That(recoveryTravel, Is.LessThanOrEqualTo(0.002f));
        }

        private static void CheckRollBoneStep(Transform bone, ref Pose previous, bool nearCut, float maxDistance, float maxAngle)
        {
            var current = new Pose(bone.localPosition, bone.localRotation);
            if (nearCut)
            {
                Assert.That(Vector3.Distance(previous.position, current.position), Is.LessThanOrEqualTo(maxDistance), bone.name);
                Assert.That(Quaternion.Angle(previous.rotation, current.rotation), Is.LessThanOrEqualTo(maxAngle), bone.name);
            }

            previous = current;
        }

        private void PrepareRollScenario(bool combat)
        {
            Vector3 spawn = new Vector3(14f, _hero.Movement.Config.SkinWidth - 0.1f, 1f);
            _camera.transform.position += spawn - _hero.Motor.FootPosition;
            _hero.Motor.Teleport(spawn);
            _foe.Motor.Teleport(spawn + Vector3.forward * 7.2f);
            if (!combat)
            {
                _hero.Targeting.UnregisterTarget(_foe.Combat.Marker);
            }

            _hero.ResetCharacter();
            _hero.Motor.CalibrateOnFlatGround();
            Input();
            for (int frame = 0; frame < 24; frame++)
            {
                Step(Dt);
                _heroAnimator.Update(Dt);
            }

            Assert.That(_hero.Targeting.SoftTarget != null, Is.EqualTo(combat));
        }

        private bool AssertRollIdleFrame(AnimatorStateInfo current, AnimatorStateInfo next, bool combat)
        {
            string ground = combat ? "Base Layer.GroundArmedCombat" : "Base Layer.GroundArmed";
            bool blending = _heroAnimator.IsInTransition(0);
            Assert.That(blending ? next.IsName(ground) : current.IsName(ground), Is.True);
            Assert.That(_heroAnimator.GetFloat("Speed"), Is.Zero);
            Assert.That(_hero.Movement.PlanarVelocity.sqrMagnitude, Is.Zero);
            Assert.That(_heroAnimator.GetFloat("Combat"), Is.EqualTo(combat ? 1f : 0f));
            Assert.That(_heroAnimator.GetBool("CombatLocomotion"), Is.EqualTo(combat));
            var clips = blending ? _heroAnimator.GetNextAnimatorClipInfo(0) : _heroAnimator.GetCurrentAnimatorClipInfo(0);
            Assert.That(clips, Is.Not.Empty);
            foreach (var clip in clips)
            {
                if (clip.weight > 0f)
                {
                    Assert.That(clip.clip.name, Is.EqualTo(combat ? "combatIdle_647d5509" : "idle_ca067b00"));
                }
            }

            return !blending;
        }

        [Test]
        public void OneLargeLastRollStepCannotBecomeTheNextIdleStepsVelocity()
        {
            Input(dodge: true, axis: Vector2.up);
            Step(Dt);
            Input();
            Step(1.1f);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Motor.PlanarActualVelocity.magnitude, Is.GreaterThan(1f));
            Vector3 end = _hero.Motor.FootPosition;
            Step(Dt);
            Assert.That(_hero.Movement.PlanarVelocity.sqrMagnitude, Is.Zero);
            Assert.That(Vector3.Distance(end, _hero.Motor.FootPosition), Is.LessThanOrEqualTo(0.002f));
        }

        [UnityTest]
        public IEnumerator RepeatedNormalRollsKeepTheirDistanceAndAllocateZeroAtThreeFrameRates()
        {
            yield return LoadWhitebox();
            PrepareRollScenario(false);
            Vector3 spawn = _hero.Motor.FootPosition;
            float firstDistance = 0f;
            foreach (int fps in new[] { 30, 60, 144 })
            {
                _hero.Motor.Teleport(spawn);
                _hero.ResetCharacter();
                _hero.Stamina.SetInfiniteStamina(true);
                Input();
                Step(1f / fps);
                float distance = MeasureRolls(fps);
                if (firstDistance == 0f)
                {
                    firstDistance = distance;
                }

                Assert.That(distance, Is.EqualTo(firstDistance).Within(0.02f));
            }
        }

        private float MeasureRolls(int fps)
        {
            float dt = 1f / fps;
            int cycle = fps * 3 / 2;
            long before = 0;
            int finishes = 0;
            float lastDistance = 0f;
            float maxError = 0f;
            Vector3 start = _hero.Motor.FootPosition;
            for (int frame = 0; frame < 720; frame++)
            {
                if (frame == 120)
                {
                    before = GC.GetAllocatedBytesForCurrentThread();
                }

                bool press = frame % cycle == 0;
                if (press)
                {
                    start = _hero.Motor.FootPosition;
                }

                var axis = frame / cycle % 2 == 0 ? Vector2.up : Vector2.down;
                Input(dodge: press, axis: press ? axis : Vector2.zero);
                ulong previous = _hero.Actions.ActiveExecutionId;
                Step(dt);
                _heroAnimator.Update(dt);
                _dummyAnimator.Update(dt);
                if (frame >= 120 && previous != 0 && _hero.Actions.ActiveExecutionId == 0)
                {
                    finishes++;
                    lastDistance = Vector3.Distance(_hero.Motor.FootPosition, start);
                    maxError = Mathf.Max(maxError, Mathf.Abs(lastDistance - 5.599440f));
                }
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.Out.WriteLine($"NormalRoll {fps} fps, warmup=120, samples=600, finishes={finishes}, travel={lastDistance:F6} m, max error={maxError:F6} m, allocated={bytes} B");
            Assert.That(finishes, Is.GreaterThanOrEqualTo(2));
            Assert.That(maxError, Is.LessThanOrEqualTo(0.02f));
            Assert.That(bytes, Is.Zero);
            return lastDistance;
        }

        [UnityTest]
        public IEnumerator B1ChainsIntoC1WindupAtTheLogicalRoot()
        {
            yield return LoadWhitebox();
            PrepareRollScenario(false);
            BeginAttack(AttackRoute.Normal, 1, 0.12f);
            Step(0.60f);
            _heroAnimator.Update(0f);
            Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.B1"), Is.True);
            Input(attack: true);
            Transform root = _heroAnimator.transform.Find("Skeleton_GRP/root_JNT");
            for (int frame = 0; frame < 10; frame++)
            {
                Step(Dt);
                _heroAnimator.Update(Dt);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Attack.MoveId, Is.EqualTo(Move.C1Windup));
                Assert.That(_heroAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Windup_C1"), Is.True);
                Assert.That(new Vector2(root.localPosition.x, root.localPosition.z).magnitude, Is.LessThanOrEqualTo(0.05f));
            }
        }

        private IEnumerator LoadWhitebox()
        {
            _world.SetActive(false);
            const string path = "Assets/Scenes/Stage3_WhiteboxTest.unity";
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
            _assembledScene = SceneManager.GetSceneByPath(path);
            GameObject root = _assembledScene.GetRootGameObjects()[0];
            _scene = root.GetComponentInChildren<CharacterSimulationManager>();
            _scene.ManualDrive = true;
            _hero = root.transform.Find("Hero_Stage3").GetComponent<Character>();
            _foe = root.transform.Find("EnemyDummy_Stage3").GetComponent<Character>();
            _camera = root.GetComponentInChildren<CameraController>();
            _heroAnimator = _hero.Animation.GetComponent<Animator>();
            _dummyAnimator = _foe.Animation.GetComponent<Animator>();
            _input = _hero.GetComponent<PlayerInputComponent>();
            _playerHUD = root.GetComponentInChildren<PlayerHUDView>();
            _targetHUD = root.GetComponentInChildren<CharacterHUDView>();
            _great = AssetDatabase.LoadAssetAtPath<ShieldDefinition>("Assets/GameData/Configs/Stage3/Shields/GlacialGreatshield.asset");
            _light = _hero.Combat.Shield;
            _hero.ResetCharacter();
            _foe.ResetCharacter();
            Input();
            Step(Dt);
            _heroAnimator.Update(0f);
            _dummyAnimator.Update(0f);
        }

        [UnityTearDown]
        public IEnumerator UnloadWhitebox()
        {
            if (_assembledScene.IsValid() && _assembledScene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_assembledScene);
            }
        }
#endif

        private void AssertCurrentTurn(float before, Vector3 direction, float dt)
        {
            float target = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float expected = Mathf.MoveTowardsAngle(before, target, Mathf.Min(720f, _movement.RotationChangeSpeed) * dt);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before, expected)), Is.GreaterThan(0.05f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(expected, _hero.Rotation.YawDegrees)), Is.LessThanOrEqualTo(0.05f));
            Assert.That(Vector3.Angle(_scene.Defense(_hero).Forward, _hero.Rotation.Forward), Is.LessThanOrEqualTo(0.05f));
        }

        private void Step(float dt) => _scene.SimulateFrame(dt);

        private void Input(bool attack = false, bool offhand = false, bool parry = false, bool dodge = false,
            bool sprint = false, Vector2 axis = default)
        {
            var movement = new Stage2InputSnapshot(axis, sprint, dodge, false, false, false, default, 0);
            _input.InjectSnapshot(new Stage3InputSnapshot(movement, attack, offhand, parry));
        }

        private void BeginAttack(AttackRoute route, int index, float dt, bool held = false,
            AttackDefinition custom = null, Character target = null, Vector3 direction = default)
        {
            Input(attack: held);
            _hero.Controller.Tick(0.001f, 0f);
            uint pressId = _hero.Controller.CurrentInput.Combat.AttackPressId;
            var command = new AttackCommand(route, index, pressId, custom, target);
            var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee, 15,
                direction == default ? Vector3.forward : direction, 0d, 0, command);
            Assert.That(_hero.Actions.TrySubmit(in request), Is.True);
            Step(dt);
        }

        private void Block(bool large)
        {
            Set(_hero.Combat, "_instanceShield", large ? _great : _light);
            Set(_hero.Combat, "_overrideShield", true);
            Input(offhand: true);
            Step(0.001f);
            Step(0.201f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.Phase, Is.EqualTo(Phase.Held));
        }

        private void Hit(Character source, Character target, float damage = 14f, float p = 0f, bool parry = true,
            bool breaks = false, bool knockdown = false, float up = 0f, bool charged = false,
            float at = 0f, Vector3 attackOffset = default)
        {
            Vector3 foot = target.Motor.FootPosition;
            Vector3 origin = attackOffset == default ? source.Motor.FootPosition : foot + attackOffset;
            var hit = new DamageRequest(source, target, source.LifeGeneration, target.LifeGeneration,
                (ulong)++_sequence, 0, at, (foot - origin).normalized, origin, foot, damage, 0f, p, 0f, 1f,
                parry, breaks, knockdown, up, charged, DamageRequest.PayloadKind.Primary, -1);
            Assert.That(_scene.Damage.Enqueue(in hit), Is.True);
        }

        private static Reaction ReactionOf(Character c) => c.Actions.GetPresentationSnapshot().Combat.Reaction;

        private Character Actor(bool player, int id, Vector3 position, ShieldDefinition shield, InputActionAsset bindings = null)
        {
            GameObject go = Child(player ? "主角" : "训练靶", _world.transform);
            go.SetActive(false);
            go.layer = 10;
            go.transform.position = position;
            var c = go.AddComponent<Character>();
            Set(c, "_stableId", id);
            Set(c, "_faction", player ? Faction.Player : Faction.Enemy);
            Set(go.AddComponent<CharacterMovementComponent>(), "_config", _movement);
            go.AddComponent<CharacterRotationComponent>();
            go.AddComponent<CharacterMotorComponent>();
            if (player)
            {
                Set(go.AddComponent<PlayerController>(), "_camera", _camera);
                if (bindings != null)
                {
                    Set(go.GetComponent<PlayerInputComponent>(), "_actions", bindings);
                }
            }
            else
            {
                go.AddComponent<TrainingDummyController>();
            }

            var actions = go.AddComponent<CharacterActionComponent>();
            Set(actions, "_config", Asset<ActionConfig>());
            Set(actions, "_dodgeConfig", Asset<DodgeConfig>());
            Set(actions, "_jumpConfig", Asset<JumpConfig>());
            Set(go.AddComponent<CharacterStaminaComponent>(), "_config", Asset<StaminaConfig>());
            Set(go.AddComponent<CharacterHealthComponent>(), "_config", Asset<HealthConfig>());
            var combat = go.AddComponent<CharacterCombatComponent>();
            Set(combat, "_config", _config);
            Set(combat, "_death", Asset<DeathConfig>());
            var poise = Asset<PoiseConfig>();
            Set(poise, "_maxInterruption", 1000f);
            Set(poise, "_maxStagger", 1000f);
            Set(combat, "_poise", poise);
            Set(combat, "_shield", shield);
            var weapon = Child("武器", go.transform).AddComponent<WeaponComponent>();
            Set(weapon, "_definition", _sword);
            weapon.gameObject.AddComponent<HitboxComponent>();
            Set(go.AddComponent<TargetableMarker>(), "_stableId", id);
            for (int i = 0; i < (player ? 1 : 2); i++)
            {
                GameObject part = Child("部位", go.transform);
                part.layer = LayerMask.NameToLayer("Hurtbox");
                Set(part.AddComponent<CharacterHurtboxComponent>(), "_partId", i);
            }

            go.SetActive(true);
            c.InitializeComponents();
            Assert.That(_scene.Register(c), Is.True);
            Assert.That(c.Motor.CalibrateOnFlatGround(), Is.True);
            return c;
        }

        private void BuildDefinitions()
        {
            _sword = Asset<WeaponDefinition>();
            Set(_sword, "_weaponView", _world);
            Set(_sword, "_bladeHalfExtents", new Vector3(0.1f, 0.2f, 1f));
            Set(_sword, "_bladeLocalCenter", Vector3.zero);
            for (int i = (int)Move.A1; i <= (int)Move.C2; i++)
            {
                var attack = Asset<AttackDefinition>();
                Set(attack, "_move", (Move)i);
                Set(attack, "_clip", _clip);
                _moves[i] = attack;
                Bake(attack, (t, track) => new Vector3(0f, 0.9f, 1.1f));
            }

            var light = new[] { Move.A1, Move.B1, Move.C1, Move.A2 };
            var charge = new[] { Move.A1Charge, Move.B1Charge, Move.C1Charge, Move.A2Charge };
            for (int i = 0; i < light.Length; i++)
            {
                var windup = Asset<AttackDefinition>();
                Set(windup, "_move", (Move)i);
                Set(windup, "_clip", _clip);
                Set(windup, "_normal", _moves[(int)light[i]]);
                Set(windup, "_charge", _moves[(int)charge[i]]);
                _moves[i] = windup;
            }

            Slots("_normal", Move.A1Windup, Move.B1Windup, Move.C1Windup);
            Slots("_run", Move.RunA1, Move.RunB1, Move.RunC1);
            Slots("_quickstep", Move.RunA1, Move.RunB1, Move.RunC1);
            Slots("_roll", Move.A2Windup, Move.B2, Move.C2);
        }

        private void Slots(string field, params Move[] moves)
        {
            var slots = (Array)Get(_sword, field);
            for (int i = 0; i < moves.Length; i++)
            {
                Set(slots.GetValue(i), "_attack", _moves[(int)moves[i]]);
            }
        }

        private AttackDefinition Probe(int first, int last, Func<float, int, Vector3> path, int duration = 65536)
        {
            var attack = Asset<AttackDefinition>();
            Set(attack, "_clip", _clip);
            Set(attack, "_useCustomTimeline", true);
            object timing = Get(attack, "_customTimeline");
            Set(timing, "_first", first);
            Set(timing, "_last", last);
            Set(timing, "_duration", duration);
            Set(timing, "_stateEnd", duration);
            Set(timing, "_peak", 0f);
            Set(timing, "_endDistance", 0f);
            Bake(attack, path);
            Assert.That(attack.IsValid(), Is.True);
            return attack;
        }

        private static void Bake(AttackDefinition attack, Func<float, int, Vector3> path)
        {
            var tracks = new AttackDefinition.BakedTrack[attack.MoveId == Move.C2 ? 2 : 1];
            for (int i = 0; i < tracks.Length; i++)
            {
                var track = new AttackDefinition.BakedTrack();
                Set(track, "_subDamageId", i);
                Set(track, "_usePresetWindow", true);
                float start = i == 0 ? attack.FirstActiveTime : 37137 * Q;
                float end = tracks.Length == 2 && i == 0 ? 18568 * Q : attack.LastActiveTime;
                int count = Mathf.Max(1, Mathf.CeilToInt((end - start) * AttackDefinition.BakeRate));
                var keys = new AttackDefinition.PoseKey[count + 1];
                for (int j = 0; j <= count; j++)
                {
                    float t = j == count ? end : Mathf.Lerp(start, end, (float)j / count);
                    var key = new AttackDefinition.PoseKey();
                    Set(key, "_time", t);
                    Set(key, "_position", path(t, i));
                    Set(key, "_rotation", Quaternion.identity);
                    keys[j] = key;
                }

                Set(track, "_poseKeys", keys);
                tracks[i] = track;
            }

            Set(attack, "_tracks", tracks);
        }

        private ShieldDefinition Shield(int type)
        {
            var shield = Asset<ShieldDefinition>();
            Set(shield, "_shieldType", type);
            Set(shield, "_shieldView", _world);
            foreach (string name in new[] { "_blockHitClip", "_brokenBlockClip", "_attemptClip", "_successClip" })
            {
                Set(shield, name, _clip);
            }

            return shield;
        }

        private void Hitstops(float light, float heavy, float block, float parry)
        {
            Set(_config, "_lightHitstop", light);
            Set(_config, "_heavyHitstop", heavy);
            Set(_config, "_blockHitstop", block);
            Set(_config, "_parryHitstop", parry);
        }

        private void Box(string name, Vector3 center, Vector3 size)
        {
            GameObject go = Child(name, _world.transform);
            go.layer = 8;
            go.transform.position = center;
            go.AddComponent<BoxCollider>().size = size;
        }

        private T Asset<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            _assets.Add(asset);
            return asset;
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static object Get(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static void Set(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }
    }
}
