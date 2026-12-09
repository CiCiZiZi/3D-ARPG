#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Inventory.Actions;
using Game.Characters.Movement;
using Game.Characters.Movement.Actions;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.Items;
using Game.UI;
using Game.World;
using Object = UnityEngine.Object;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;
using Stage4Buttons = Game.Characters.Controllers.Stage4InputFrame.Buttons;

namespace Game.Tests.PlayMode
{
    public sealed class Stage4RpgPlayModeTests
    {
        private const string Stage4Hero = "Assets/Prefabs/Characters/Hero_Stage4.prefab";

        private const string Stage4Dummy = "Assets/Prefabs/Characters/EnemyDummy_Stage4.prefab";

        private const string Stage3Hero = "Assets/Prefabs/Characters/Hero_Stage3.prefab";

        private const float Dt = 1f / 60f;

        private const float Tolerance = 0.001f;

        private static readonly Vector3 Origin = new Vector3(460f, 0f, 460f);

        private GameObject _world;

        private Character _hero;

        private Character _dummy;

        private CharacterSimulationManager _manager;

        private PlayerInputComponent _input;

        private ItemDefinition _quiver;

        private ProjectileSystem _projectiles;

        private Stage4StatsConfig _fixtureStats;

        [SetUp]
        public void MakeFixture()
        {
            _world = new GameObject("Stage4 PlayMode");
            _world.SetActive(false);
            CameraController camera = CreateCamera();
            _hero = Spawn(Stage4Hero, Origin, camera);
            _dummy = Spawn(Stage4Dummy, Origin + Vector3.forward * 2f, camera);
            MakeFloor(_hero.GetComponent<CharacterMovementComponent>().Config.SkinWidth);
            _manager = Child("调度").AddComponent<CharacterSimulationManager>();
            _manager.ManualDrive = true;
            _world.SetActive(true);
            _manager.Configure(_hero.Combat.Config);
            var arena = Child("Stage4 World").AddComponent<Stage4World>();
            _manager.ConfigureStage4(arena);
            _projectiles = arena.Projectiles;
            Assert.That(_manager.Register(_hero), Is.True);
            Assert.That(_manager.Register(_dummy), Is.True);
            Physics.SyncTransforms();
            Assert.That(_hero.Motor.CalibrateOnFlatGround(), Is.True);
            Assert.That(_dummy.Motor.CalibrateOnFlatGround(), Is.True);
            _input = _hero.GetComponent<PlayerInputComponent>();
            Step();
        }

        [TearDown]
        public void DisposeFixture()
        {
            if (_manager != null)
            {
                _manager.enabled = false;
            }

            Object.DestroyImmediate(_world);
            Object.DestroyImmediate(_quiver);
            Object.DestroyImmediate(_fixtureStats);
        }

        [Test]
        public void T03ScarletClampsHealthWithoutDeathAndResetPublishesOnce()
        {
            int deaths = 0;
            _hero.Health.Died += () => deaths++;
            var caps = new[]
            {
                new StatModification(StatType.MaxFocus, 20f, 0f, 0f),
                new StatModification(StatType.HealthCap, 0f, -0.20f, 0f),
                new StatModification(StatType.FocusCap, 0f, -0.50f, 0f)
            };
            Assert.That(_hero.Stats.TrySetModifier(1, 1, caps), Is.True);
            Step();
            AssertHealthAndFocus(80f, 80f, 60f);
            Equip(EquipmentSlot.Ring0, ItemId.ScarletRing);
            AssertHealthAndFocus(60f, 60f, 80f);
            Assert.That(_hero.IsAlive, Is.True);
            Assert.That(deaths, Is.Zero);
            Assert.That(_hero.Equipment.TryUnequip(EquipmentSlot.Ring0), Is.True);
            AssertHealthAndFocus(80f, 60f, 60f);

            var snapshots = new List<string>();
            _hero.Health.HealthChanged += (_, _) => Record("HP", snapshots);
            _hero.Stamina.StaminaChanged += (_, _) => Record("SP", snapshots);
            _hero.Combat.PoiseChanged += (_, _, _, _) => Record("Poise", snapshots);
            _hero.Equipment.EquipmentChanged += _ => Record("Equipment", snapshots);
            _hero.Inventory.InventoryChanged += () => Record("Inventory", snapshots);
            _hero.ResetCharacter();
            CollectionAssert.AreEqual(new[] { "HP", "SP", "Poise", "Equipment", "Inventory" }, snapshots);
            AssertHealthAndFocus(100f, 100f, 100f);
        }

        [TestCase(8, 10f, WeightClass.Fast, DodgeVariant.QuickStep, 1.10f, 1.20f)]
        [TestCase(5, 75f, WeightClass.Normal, DodgeVariant.NormalRoll, 1f, 1f)]
        [TestCase(10, 110f, WeightClass.Heavy, DodgeVariant.FatRoll, 0.90f, 0.80f)]
        [TestCase(15, 185f, WeightClass.Encumbered, DodgeVariant.None, 0.85f, 0.60f)]
        public void T05RealEquipmentUpdatesWeightAndIssuedDodge(int kit, float weight, WeightClass tier,
            DodgeVariant variant, float speed, float recovery)
        {
            Assert.That(_hero.Equipment.TryUnequip(EquipmentSlot.RightHand0), Is.True);
            Assert.That(_hero.Equipment.TryUnequip(EquipmentSlot.LeftHand0), Is.True);
            EquipArmor(kit);
            Assert.That(_hero.Equipment.Current.EquippedWeight, Is.EqualTo(weight));
            Assert.That(_hero.WeightClass, Is.EqualTo(tier));
            Assert.That(_hero.Movement.MovementWeightMultiplier, Is.EqualTo(speed));
            Assert.That(_hero.Stamina.RecoveryMultiplier, Is.EqualTo(recovery));
            _hero.SetWeightClassOverride(WeightClass.Fast);
            Assert.That(_hero.WeightClass, Is.EqualTo(tier));
            SetInput(dodge: true, axis: Vector2.up);
            Step();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Variant, Is.EqualTo(variant));
            if (variant != DodgeVariant.None)
            {
                Assert.That(_hero.Actions.ActiveAction.Request.Kind, Is.EqualTo(ActionRequestKind.Dodge));
            }
            else
            {
                Assert.That(_hero.Actions.ActiveAction, Is.Null);
                Assert.That(_hero.Actions.PendingRequest, Is.Null);
            }
        }

        [Test]
        public void T05WeightChangeDropsStaleRequestsAndNormalAttackRemainsAvailable()
        {
            Assert.That(_hero.Actions.TrySubmit(Dodge(DodgeVariant.QuickStep)), Is.True);
            Equip(EquipmentSlot.Chest, ItemId.Armor);
            Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Heavy));
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
            _hero.Actions.SubmitAttack(true, 1, 0d, Vector3.forward, _dummy);
            Assert.That(_hero.Actions.PendingRequest.Value.Attack.Route, Is.EqualTo(AttackRoute.Run));
            Equip(EquipmentSlot.Head, ItemId.Helmet);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
            _hero.Actions.SubmitAttack(true, 2, 0d, Vector3.forward, _dummy);
            Assert.That(_hero.Actions.PendingRequest.Value.Attack.Route, Is.EqualTo(AttackRoute.Run));
            Equip(EquipmentSlot.Legs, ItemId.Pants);
            Assert.That(_hero.Actions.PendingRequest, Is.Null);
            Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Encumbered));
            Assert.That(_hero.Actions.TrySubmit(Dodge(DodgeVariant.FatRoll)), Is.False);
            var run = new AttackCommand(AttackRoute.Run, 0, 1, null, _dummy);
            Assert.That(_hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Attack, DodgeVariant.None,
                ActionTypeFlags.Melee, ActionConfig.AttackPriority, Vector3.forward, 0d, 0, run)), Is.False);
            _hero.Actions.SubmitAttack(true, 1, 0d, Vector3.forward, _dummy);
            Assert.That(_hero.Actions.PendingRequest.Value.Attack.Route, Is.EqualTo(AttackRoute.Normal));
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<AttackAction>());
        }

        [Test]
        public void T05QuickstepDerivationUsesTheSameExecutionAndFastWeight()
        {
            SetInput(dodge: true, axis: Vector2.up);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction.Request.Variant, Is.EqualTo(DodgeVariant.QuickStep));
            ulong first = _hero.Actions.ActiveExecutionId;
            SetInput(axis: Vector2.up);
            Step(0.001f);
            SetInput(dodge: true, axis: Vector2.up);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction.Request.Variant, Is.EqualTo(DodgeVariant.FastRoll));
            Assert.That(_hero.Actions.ActiveAction.Request.SourceExecutionId, Is.EqualTo(first));
        }

        [TestCase(false, 40f, 7.168f)]
        [TestCase(true, 160f, 4.256f)]
        public void T07Stage4ArmorAndShieldUseSealedDamageFormula(bool great, float shieldArmor, float spent)
        {
            EquipArmor(3);
            if (great)
            {
                Press(Stage4Buttons.CycleLeft);
            }

            Assert.That(_hero.Health.BodyArmor, Is.EqualTo(50f));
            Assert.That(_hero.Combat.Shield.BaseShieldArmor, Is.EqualTo(shieldArmor));
            Character legacy = Spawn(Stage3Hero, Origin + Vector3.right * 6f, _world.GetComponentInChildren<CameraController>());
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(60f));
            Assert.That(legacy.Stamina.CurrentStamina, Is.EqualTo(50f));
            HoldShield();
            float hp = _hero.Health.CurrentHP;
            Vector3 attacker = _dummy.Motor.FootPosition;
            Vector3 defender = _hero.Motor.FootPosition;
            var request = new DamageRequest(_dummy, _hero, _dummy.LifeGeneration, _hero.LifeGeneration,
                1, 0, 0f, (defender - attacker).normalized, attacker, defender, 14f, 0f, 0f, 0f, 1f,
                false, false, false, 0f, false, DamageRequest.PayloadKind.Primary, -1);
            Assert.That(_manager.Damage.Enqueue(request), Is.True);
            Step();
            Assert.That(hp - _hero.Health.CurrentHP, Is.EqualTo(spent).Within(Tolerance));
        }

        [Test]
        public void T07AgilityRingComposesMovementAndAttackFeesOnce()
        {
            Equip(EquipmentSlot.Ring0, ItemId.AgilityRing);
            Assert.That(_hero.Stats.GetStat(StatType.MovementSpeed), Is.EqualTo(1f + 6553f / 65536f));
            Assert.That(_hero.Stats.GetStat(StatType.RunStaminaCost), Is.EqualTo(7.5f));
            SetInput(attack: true);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<AttackAction>());
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(60f - 13.5f * (1f - 13107f / 65536f)).Within(Tolerance));
        }

        [Test]
        public void T07AttackFeeAtZeroIsAdmittedWithoutStamina()
        {
            Assert.That(_hero.Stats.TrySetModifier(10, 1, new[]
            {
                new StatModification(StatType.AttackStaminaCost, 0f, 0f, -1f)
            }), Is.True);
            _hero.Stamina.SpendBlockImpact(60f);
            Assert.That(_hero.Stamina.CurrentStamina, Is.Zero);
            SetInput(attack: true);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<AttackAction>());
            Assert.That(_hero.Stamina.CurrentStamina, Is.Zero);
        }

        [Test]
        public void T08SwitchingHidesShieldAndHeldButtonDoesNotRearmIt()
        {
            CharacterEquipmentComponent equipment = _hero.Equipment;
            var model = _hero.GetComponentInChildren<CharacterModelComponent>(true);
            Assert.That(model.GetView(ItemId.WoodenShield).activeSelf, Is.True);
            SetInput(Stage4Buttons.CycleRight, offhand: true);
            _hero.TickControlAndAction(0.001f, 0f);
            Assert.That(equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
            SetInput(offhand: true);
            Step(0.001f);
            Press(Stage4Buttons.CycleRight, true);
            AssertHiddenShield(ItemId.Greatsword, model);
            Press(Stage4Buttons.CycleRight, true);
            AssertHiddenShield(ItemId.ShortBow, model);
            Press(Stage4Buttons.CycleRight, true);
            Assert.That(equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
            Assert.That(equipment.Current.LeftIndex, Is.Zero);
            Assert.That(model.GetView(ItemId.WoodenShield).activeSelf, Is.True);
            Assert.That(_hero.Combat.Shield, Is.Not.Null);
            Step(0.25f);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(_hero.Combat.CaptureDefense().IsBlocking, Is.False);
            SetInput();
            Step(0.001f);
            HoldShield();
        }

        [Test]
        public void T08TorchDarkensOnHideAndQuiverOnlyShowsWithWeaponType26()
        {
            Press(Stage4Buttons.CycleLeft);
            Press(Stage4Buttons.CycleLeft);
            var equipment = _hero.Equipment;
            var model = _hero.GetComponentInChildren<CharacterModelComponent>(true);
            GameObject torch = model.GetView(ItemId.Torch);
            Assert.That(torch.activeSelf, Is.True);
            _hero.Combat.SetTorchRaised(true);
            Assert.That(model.TorchLit, Is.True);
            Assert.That(equipment.TryCycle(true, false), Is.True);
            Assert.That(equipment.Current.LeftIndex, Is.EqualTo(2));
            Assert.That(torch.activeSelf, Is.False);
            Assert.That(model.TorchLit, Is.False);
            Assert.That(equipment.TryCycle(true, false), Is.True);
            Assert.That(torch.activeSelf, Is.False);
            Assert.That(equipment.TryCycle(true, false), Is.True);
            Assert.That(torch, Is.SameAs(model.GetView(ItemId.Torch)));
            Assert.That(torch.activeSelf, Is.True);
            Assert.That(model.TorchLit, Is.False);
            Assert.That(_hero.Combat.Shield, Is.Null);

            _quiver = ScriptableObject.CreateInstance<ItemDefinition>();
            using var data = new SerializedObject(_quiver);
            data.FindProperty("_quiverType").intValue = 1;
            data.FindProperty("_handType").intValue = (int)HandType.Quiver;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(_quiver.Accepts(EquipmentSlot.LeftHand0), Is.True);
            Assert.That(CharacterEquipmentComponent.LeftHandHiddenByRightHand(null, _quiver), Is.True);
            Assert.That(CharacterEquipmentComponent.LeftHandHiddenByRightHand(equipment.FindItem(ItemId.Sword), _quiver), Is.True);
            Assert.That(CharacterEquipmentComponent.LeftHandHiddenByRightHand(equipment.FindItem(ItemId.Greatsword), _quiver), Is.True);
            ItemDefinition bow = equipment.FindItem(ItemId.ShortBow);
            Assert.That(bow.WeaponType, Is.EqualTo(26));
            Assert.That(CharacterEquipmentComponent.LeftHandHiddenByRightHand(bow, _quiver), Is.False);
        }

        [Test]
        public void T09TorchThresholdWarmupAndForcedSwitchClearLight()
        {
            EquipTorch();
            CharacterModelComponent model = _hero.GetComponentInChildren<CharacterModelComponent>(true);
            int lightsOff = 0;
            _hero.Combat.TorchRaisedChanged += value =>
            {
                if (!value)
                {
                    lightsOff++;
                }
            };
            SetInput(offhand: true);
            Step(0.001f);
            Step(0.20f);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(model.TorchLit, Is.False);
            Step(0.001f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(RpgPresentationSnapshot.PhaseKind.TorchWarmup));
            Assert.That(model.TorchLit, Is.False);
            AdvanceActionTo(0.767f);
            Light light = model.GetView(ItemId.Torch).GetComponentInChildren<Light>(true);
            Assert.That(model.TorchLit, Is.True);
            Assert.That(light.intensity, Is.EqualTo(1.5f));
            Assert.That(light.range, Is.EqualTo(6f));
            Assert.That(light.colorTemperature, Is.EqualTo(3000f));
            Assert.That(_hero.Combat.Shield, Is.Null);
            Assert.That(_hero.Combat.CaptureDefense().IsBlocking, Is.False);
            Assert.That(_hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Parry, default, ActionTypeFlags.Parry,
                ActionConfig.ParryPriority, Vector3.forward, 0d, 0)), Is.False);
            var reaction = new HitReactionRequest(CombatPresentationSnapshot.ReactionKind.Light, HitDirection.Front,
                Vector3.back, 2, 0f, 0f, 0.20f, _dummy, 90, 0);
            _hero.Actions.ForceEnterHitReaction(in reaction);
            Assert.That(model.TorchLit, Is.False);
            Assert.That(lightsOff, Is.EqualTo(1));
            Step(0.25f);
            Assert.That(model.TorchLit, Is.False);
            _hero.ResetCharacter();
            Assert.That(model.TorchLit, Is.False);
            SetInput();
            Step();
            SetInput(offhand: true);
            Step(0.001f);
            Step(0.21f);
            AdvanceActionTo(0.767f);
            Assert.That(model.TorchLit, Is.True);
            _hero.ResetCharacter();
            Assert.That(model.TorchLit, Is.False);
        }

        [Test]
        public void T09TorchAThenBHitOnceEachAndSpendSix()
        {
            EquipTorch();
            MoveDummy(new Vector3(0f, 0f, 1.00f));
            _dummy.Combat.ResetTrainingProfile(null, true);
            SetStats(_dummy, new StatModification(StatType.BurnBuildupResistance, 1f, 0f, 0f));
            float hp = _dummy.Health.CurrentHP;
            float sp = _hero.Stamina.CurrentStamina;
            StartOffhand();
            Assert.That(ActiveAttack().Definition.MoveId, Is.EqualTo(AttackDefinition.Move.TorchA));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(sp - 6f).Within(Tolerance));
            ulong first = _hero.Actions.ActiveExecutionId;
            AdvanceActionTo(0.62f);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(hp - 8f).Within(Tolerance));

            sp = _hero.Stamina.CurrentStamina;
            StartOffhand();
            Assert.That(ActiveAttack().Definition.MoveId, Is.EqualTo(AttackDefinition.Move.TorchB));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.GreaterThan(first));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(sp - 6f).Within(Tolerance));
            AdvanceActionTo(0.90f);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1),
                $"B 轨末端，主角 {_hero.Motor.FootPosition}，训练靶 {_dummy.Motor.FootPosition}，朝向 {_hero.Rotation.YawDegrees}。");
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(hp - 16f).Within(Tolerance));
            Assert.That(_hero.Combat.Shield, Is.Null);
        }

        [Test]
        public void T09TorchAttackExtinguishesImmediatelyAndRequiresANewHold()
        {
            EquipTorch();
            MoveDummy(new Vector3(5f, 0f, 7f));
            var model = _hero.GetComponentInChildren<CharacterModelComponent>(true);
            RaiseTorch();
            Assert.That(model.TorchLit, Is.True);

            SetInput(Stage4Buttons.OffhandAttack, offhand: true);
            Step(0.001f);
            AttackAction attack = ActiveAttack();
            Assert.That(attack.Request.Kind, Is.EqualTo(ActionRequestKind.OffhandAttack));
            Assert.That(model.TorchLit, Is.False);

            SetInput(offhand: true);
            int frames = Mathf.CeilToInt(attack.Definition.Duration / Dt) + 2;
            for (int frame = 0; frame < frames; frame++)
            {
                Step();
                Assert.That(model.TorchLit, Is.False, $"attack frame {frame}");
            }

            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Step(0.25f);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(model.TorchLit, Is.False);

            SetInput();
            Step(0.001f);
            RaiseTorch();
            Assert.That(model.TorchLit, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T11A3DeliveryKeepsExecutionAndChargesOnce(bool charged)
        {
            Press(Stage4Buttons.CycleRight);
            MoveDummy(new Vector3(5f, 0f, 7f));
            SetInput(attack: true);
            Step(0.001f);
            AttackAction action = ActiveAttack();
            Assert.That(action.Definition.MoveId, Is.EqualTo(AttackDefinition.Move.GreatswordA3Windup));
            ulong id = _hero.Actions.ActiveExecutionId;
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(39.75f).Within(Tolerance));
            if (charged)
            {
                AdvanceActionTo(49152 * AttackDefinition.Q);
            }

            SetInput();
            if (!charged)
            {
                AdvanceActionTo(5461 * AttackDefinition.Q - 0.0005f);
                Assert.That(action.Definition.IsWindup, Is.True);
            }

            Step(0.001f);
            Assert.That(action.Definition.MoveId, Is.EqualTo(charged ? AttackDefinition.Move.GreatswordA3Charge : AttackDefinition.Move.GreatswordA3));
            Assert.That(action.Charged, Is.EqualTo(charged));
            Assert.That(action.ExecutionId, Is.EqualTo(id));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(39.75f).Within(Tolerance));
        }

        [Test]
        public void T11B3WindupKeepsItsBackwardLogicRoot()
        {
            var windup = AssetDatabase.LoadAssetAtPath<AttackDefinition>(
                "Assets/GameData/Configs/Stage4/Attacks/greatswordComboB3Windup.asset");
            float rear = 0f;
            foreach (AttackDefinition.RootKey key in windup.LogicRootKeys)
            {
                rear = Mathf.Min(rear, windup.EvaluateLogicRoot(key.Time).z);
            }

            Assert.That(rear, Is.LessThan(0f));
        }

        [Test]
        public void T11FastLogicRootSweepsThinTargetWithStationaryBladeTrack()
        {
            Press(Stage4Buttons.CycleRight);
            MoveDummy(new Vector3(0f, 0f, 3.5f));
            _dummy.Combat.ResetTrainingProfile(null, true, 0.025f);
            Physics.SyncTransforms();
            var source = AssetDatabase.LoadAssetAtPath<AttackDefinition>(
                "Assets/GameData/Configs/Stage4/Attacks/greatswordRunAttackD.asset");
            AttackDefinition definition = Object.Instantiate(source);
            try
            {
                SetRootOnlySweep(definition);
                Assert.That(definition.IsValid(), Is.True);
                Assert.That(definition.TryGetTrack(0, out var track), Is.True);
                Assert.That(track.PoseKeys[0].Position, Is.EqualTo(track.PoseKeys[1].Position));
                Assert.That(track.PoseKeys[0].Rotation, Is.EqualTo(track.PoseKeys[1].Rotation));
                Assert.That(definition.EvaluateLunge(track.End), Is.Zero);
                float initial = _dummy.Health.CurrentHP;
                _hero.Actions.SubmitAttack(false, 1, 0d, Vector3.forward, null, definition);
                Step(0.001f);
                AttackAction active = ActiveAttack();
                Assert.That(active.Definition, Is.SameAs(definition));
                AdvanceActionTo(track.Start - 0.001f);
                Assert.That(_hero.Combat.HitCount, Is.Zero);

                // 薄靶在两个离散采样点之间，局部刀轨的姿态恒定。
                Step(track.End - active.Elapsed + 0.001f);
                Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
                Assert.That(_dummy.Health.CurrentHP, Is.LessThan(initial));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void T11AgilityRingAppliesTheExactGreatswordStartupFee()
        {
            Press(Stage4Buttons.CycleRight);
            Equip(EquipmentSlot.Ring0, ItemId.AgilityRing);
            const float cost = 20.25f * (1f - 13107f / 65536f);
            float initial = _hero.Stamina.CurrentStamina;
            SetInput(attack: true);
            Step(0.001f);
            AttackAction attack = ActiveAttack();
            Assert.That(attack.Definition.MoveId, Is.EqualTo(AttackDefinition.Move.GreatswordA3Windup));
            float resolvedCost = _hero.Stamina.ResolveActionCost(attack.GetStartupCost(attack.Request), true);
            Assert.That(resolvedCost, Is.EqualTo(cost));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(initial - cost));
        }

        [TestCase("greatswordComboD3")]
        [TestCase("greatswordComboD3Charge")]
        [TestCase("greatswordComboE3")]
        [TestCase("greatswordRunAttackH")]
        public void T11TwoBakedTracksHitOnceEachAcrossTwoHurtboxes(string key)
        {
            ReplaceWithDoubleHurtboxDummy();
            Press(Stage4Buttons.CycleRight);
            MoveDummy(new Vector3(0f, 0f, 1.35f));
            _dummy.Combat.ResetTrainingProfile(null, true);
            float initial = _dummy.Health.CurrentHP;
            AttackDefinition definition = AssetDatabase.LoadAssetAtPath<AttackDefinition>(
                "Assets/GameData/Configs/Stage4/Attacks/" + key + ".asset");
            _hero.Actions.SubmitAttack(false, 1, 0d, Vector3.forward, _dummy, definition);
            Step(0.001f);
            Assert.That(ActiveAttack().Definition, Is.SameAs(definition));
            Assert.That(definition.TryGetTrack(0, out var first), Is.True);
            Assert.That(definition.TryGetTrack(1, out var second), Is.True);
            AdvanceActionTo((first.End + second.Start) * 0.5f);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(1));
            float firstHP = _dummy.Health.CurrentHP;
            Assert.That(firstHP, Is.LessThan(initial));
            AdvanceActionTo(second.End + 0.005f);
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(2));
            Assert.That(firstHP - _dummy.Health.CurrentHP, Is.EqualTo(initial - firstHP).Within(Tolerance));
        }

        [Test]
        public void T12QuickshotAndFollowUpEachLaunchAtTheirAnchor()
        {
            EquipBow();
            MoveDummy(new Vector3(9f, 0f, 10f));
            SetInput(attack: true);
            Step(0.001f);
            const float quick = 32768 * AttackDefinition.Q;
            AdvanceActionTo(quick - 0.001f);
            Assert.That(_projectiles.LaunchCount, Is.Zero);
            Step(0.002f);
            AssertShot(1, 30f, 14f, 1f, 23);
            SetInput();
            AdvanceActionTo(quick + 0.10f + 0.001f);
            SetInput(attack: true);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction.Request.Stage4.Mode, Is.EqualTo(Stage4ActionCommand.BowMode.FollowUp));
            const float follow = 24029 * AttackDefinition.Q;
            AdvanceActionTo(follow - 0.001f);
            Assert.That(_projectiles.LaunchCount, Is.EqualTo(1));
            Step(0.002f);
            AssertShot(2, 30f, 14f, 1f, 22);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T12AimReleaseLatchesAtZeroStepAndSweepsThinTarget(bool charged)
        {
            EquipBow();
            MoveDummy(new Vector3(0f, 0f, 3f));
            foreach (CharacterHurtboxComponent part in _dummy.Combat.Hurtboxes)
            {
                if (part.Receiver is CapsuleCollider capsule)
                {
                    capsule.radius = 0.04f;
                }
            }

            Physics.SyncTransforms();
            SetInput(Stage4Buttons.Aim);
            Step(0.001f);
            const float windup = 141994 * AttackDefinition.Q;
            AdvanceActionTo(charged ? windup : windup - 0.05f);
            Assert.That(((BowAimAction)_hero.Actions.ActiveAction).Charge, charged ? Is.EqualTo(1f) : Is.LessThan(1f));
            SetInput(Stage4Buttons.Aim, attack: true);
            Step(0.001f);
            Assert.That(_projectiles.LaunchCount, Is.Zero);
            SetInput();
            _hero.TickControlAndAction(0.001f, 0f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.Not.EqualTo(RpgPresentationSnapshot.PhaseKind.BowRelease));
            Step(0.001f);
            float releaseAt = _hero.Actions.ActiveAction.Elapsed - 0.001f;
            float anchor = (charged ? 26871 : 21846) * AttackDefinition.Q;
            AdvanceActionTo(releaseAt + anchor - 0.002f);
            Assert.That(_projectiles.LaunchCount, Is.Zero);
            Step(0.004f);
            AssertShot(1, charged ? 60f : 30f, charged ? 28f : 14f, charged ? 2f : 1f, 23);
            Step(0.20f);
            Assert.That(_projectiles.LastImpact.Target, Is.SameAs(_dummy));
            Assert.That(_projectiles.LastImpact.Parryable, Is.False);
            Assert.That(_projectiles.LastImpact.BreaksBlock, Is.False);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.Zero);
        }

        [Test]
        public void T13PoolPartitionsAreIndependentAndAFullPoolDoesNotChargeAmmo()
        {
            EquipBow();
            var arrows = new ProjectileLease[48];
            for (int index = 0; index < arrows.Length; index++)
            {
                Assert.That(_projectiles.TryReserve(ProjectileKind.Arrow, _hero, _hero.LifeGeneration, (ulong)index + 10, out arrows[index]), Is.True);
            }

            SetInput(attack: true);
            Step();
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.PoolFull));
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(24));
            for (int index = 0; index < 16; index++)
            {
                Assert.That(_projectiles.TryReserve(ProjectileKind.Bomb, _hero, _hero.LifeGeneration, (ulong)index + 100, out var bomb), Is.True);
                Assert.That(bomb.Slot, Is.GreaterThanOrEqualTo(48));
            }

            Assert.That(_projectiles.HasCapacity(ProjectileKind.Bomb), Is.False);
            _projectiles.Release(arrows[0]);
            Assert.That(_projectiles.TryReserve(ProjectileKind.Arrow, _hero, _hero.LifeGeneration, 999, out var latest), Is.True);
            Assert.That(latest.Slot, Is.EqualTo(arrows[0].Slot));
            _projectiles.Release(arrows[0]);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.EqualTo(48));
            Assert.That(_projectiles.Count(ProjectileKind.Bomb), Is.EqualTo(16));
        }

        [Test]
        public void T13DodgeReturnsPrelaunchLeasesAndMissingAmmoLeavesPoolFree()
        {
            EquipBow();
            SetInput(attack: true);
            Step();
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.EqualTo(1));
            SetInput(dodge: true, axis: Vector2.up);
            Step();
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.Zero);
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(24));
            _hero.ResetCharacter();
            for (ulong index = 1; index <= 24; index++)
            {
                Assert.That(_hero.Inventory.TryReserve(ItemId.StandardArrow, index, out var reserved), Is.True);
                Assert.That(_hero.Inventory.Commit(reserved), Is.True);
            }

            SetInput();
            Step();
            SetInput(attack: true);
            Step();
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.NoAmmo));
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.Zero);
        }

        [Test]
        public void T13ArrowsStopOnWallAndInfiniteAmmoDoesNotDecrement()
        {
            EquipBow();
            _hero.Inventory.SetInfiniteArrows(true);
            MoveDummy(new Vector3(0f, 0f, 4f));
            GameObject wall = Child("薄墙");
            wall.layer = LayerMask.NameToLayer("WorldStatic");
            wall.transform.position = Origin + new Vector3(0f, 1.35f, 1.4f);
            wall.AddComponent<BoxCollider>().size = new Vector3(5f, 3f, 0.03f);
            Physics.SyncTransforms();
            SetInput(attack: true);
            Step(0.001f);
            AdvanceActionTo(0.501f);
            AssertShot(1, 30f, 14f, 1f, 24);
            Step(0.10f);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.Zero);
            Assert.That(_projectiles.LastImpact.Target, Is.Null);
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(100f));
        }

        [Test]
        public void T13CommittedArrowSurvivesSwapAndDeathButExpiresAndClearsOnReset()
        {
            EquipBow();
            MoveDummy(new Vector3(9f, 0f, 12f));
            SetInput(attack: true);
            Step(0.001f);
            AdvanceActionTo(0.501f);
            _hero.Actions.CancelCurrent(ActionCancelReason.Replaced);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.Equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.EqualTo(1));
            _hero.Health.ApplyDamage(1000f);
            Assert.That(_hero.IsAlive, Is.False);
            Step(2.997f);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.EqualTo(1));
            Step(0.010f);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.Zero);

            _hero.ResetCharacter();
            SetInput();
            Step();
            EquipBow();
            SetInput(attack: true);
            Step(0.001f);
            AdvanceActionTo(0.501f);
            Assert.That(_projectiles.Count(ProjectileKind.Arrow, true), Is.EqualTo(1));
            uint generation = _hero.LifeGeneration;
            _hero.ResetCharacter();
            Assert.That(_hero.LifeGeneration, Is.EqualTo(generation + 1));
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.Zero);
        }

        [Test]
        public void T14SameSweepAwardsEachEnemyExactlyOnceAndAppliesFocusGainOnce()
        {
            Character second = Spawn(Stage4Dummy, Origin + Vector3.right * 2f, null);
            SetActorId(second, 3);
            Assert.That(_manager.Register(second), Is.True);
            QueueSwing(11, _dummy, second);
            Step();
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(_manager.Damage.PrimaryCount, Is.EqualTo(2));

            SetStats(_hero, new StatModification(StatType.FocusGain, 0f, 0.20f, 0f));
            QueueSwing(12, _dummy, second);
            Step();
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(44f).Within(Tolerance));
            Assert.That(_manager.Damage.PrimaryCount, Is.EqualTo(2));
        }

        [TestCase(DamageDelivery.Periodic, DamageFlags.Continuous, 0f)]
        [TestCase(DamageDelivery.Melee, DamageFlags.Continuous, 0f)]
        [TestCase(DamageDelivery.WeaponRune, DamageFlags.SpecialAttack, 0f)]
        [TestCase(DamageDelivery.WeaponRune, DamageFlags.SpecialAttack | DamageFlags.EnforceFocusGain, 10f)]
        [TestCase(DamageDelivery.Melee, DamageFlags.Continuous | DamageFlags.EnforceFocusGain, 10f)]
        public void T14FocusFlagsGateOnlyTheAward(DamageDelivery delivery, DamageFlags flags, float expected)
        {
            QueueImpact(_hero, _dummy, DamageSchool.Physical, delivery, flags, 14f);
            Step();
            Assert.That(_manager.Damage.LastResult.AmountTaken, Is.EqualTo(14f).Within(Tolerance));
            Assert.That(_manager.Damage.LastResult.Flags, Is.EqualTo(flags));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(expected).Within(Tolerance));
        }

        [TestCase(Faction.Player)]
        [TestCase(Faction.Neutral)]
        public void T14NonEnemiesAwardNoFocus(Faction faction)
        {
            using var data = new SerializedObject(_dummy);
            data.FindProperty("_faction").intValue = (int)faction;
            data.ApplyModifiedPropertiesWithoutUndo();
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(_dummy.Health.MaxHP));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);
        }

        [Test]
        public void T14BlockingInvulnerabilityAndLethalDamageUseTheActualOutcome()
        {
            _dummy.Combat.ResetTrainingProfile(_hero.Combat.Shield, true);
            _dummy.Rotation.ApplyTeleportRotation(Quaternion.Euler(0f, 180f, 0f));
            _dummy.GetComponent<TrainingDummyController>().Issue(TrainingDummyController.TrainingCommand.RaiseShield);
            for (int i = 0; i < 75 && !_dummy.Combat.CaptureDefense().IsBlocking; i++)
            {
                Step();
            }

            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Arrow, DamageFlags.None, 14f);
            Step();
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Blocked));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);

            _dummy.ResetCharacter();
            Assert.That(_dummy.Actions.TrySubmit(DodgeFor(_dummy)), Is.True);
            for (int i = 0; i < 60 && !_dummy.Actions.IsInvincible; i++)
            {
                Step();
            }

            Assert.That(_dummy.Actions.IsInvincible, Is.True);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step(0.001f);
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Invulnerable));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);

            _dummy.ResetCharacter();
            _dummy.Health.ApplyDamage(_dummy.Health.CurrentHP - 1f);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            Assert.That(_dummy.IsAlive, Is.False);
            Assert.That(_manager.Damage.LastResult.AmountTaken, Is.EqualTo(1f));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(10f));
        }

        [Test]
        public void T14ParryIsFixedAndDeduplicatedAndFocusLimitsOnlyClamp()
        {
            CharacterFocusComponent focus = _hero.Focus;
            Assert.That(focus.CanSpend(0f), Is.True);
            Assert.That(focus.CanSpend(-1f) || focus.CanSpend(float.NaN) || focus.CanSpend(float.PositiveInfinity), Is.False);
            SetStats(_hero, new StatModification(StatType.FocusGain, 0f, 0.20f, 0f));
            _hero.Combat.AwardParry(_dummy, 31);
            _hero.Combat.AwardParry(_dummy, 31);
            Assert.That(focus.CurrentFocus, Is.EqualTo(50f));

            focus.AddFocus(90f);
            Assert.That(focus.CurrentFocus, Is.EqualTo(100f));
            SetStats(_hero, new StatModification(StatType.MaxFocus, 10.6f, 0f, 0f));
            Assert.That(focus.MaxFocus, Is.EqualTo(111f));
            Assert.That(focus.CurrentFocus, Is.EqualTo(100f));
            SetStats(_hero, new StatModification(StatType.FocusCap, 0f, -0.4f, 0f),
                new StatModification(StatType.FocusRegen, 3f, 0f, 0f), new StatModification(StatType.FocusDrain, 13f, 0f, 0f));
            Assert.That(focus.MaxFocus, Is.EqualTo(60f).Within(Tolerance));
            Assert.That(focus.CurrentFocus, Is.EqualTo(60f).Within(Tolerance));
            Step(0.75f);
            Assert.That(focus.CurrentFocus, Is.EqualTo(52.5f).Within(Tolerance));
            Step(6f);
            Assert.That(focus.CurrentFocus, Is.Zero);
            Step(0.25f);
            Assert.That(focus.CurrentFocus, Is.Zero);

            _hero.Combat.AwardParry(_dummy, 32);
            int notifications = 0;
            focus.FocusChanged += (current, max) =>
            {
                Assert.That(_hero.ResettingResources, Is.False);
                Assert.That(current, Is.Zero);
                Assert.That(max, Is.EqualTo(100f));
                notifications++;
            };
            _hero.ResetCharacter();
            Assert.That(notifications, Is.EqualTo(1));
        }

        [TestCase(false, 0, 100f, 1f)]
        [TestCase(false, 1, 100f, 1f)]
        [TestCase(true, 0, 50f, 1f)]
        [TestCase(true, 1, 100f, 2f)]
        public void T15RuneFeesCommitOnlyAtStartupAndForcedInterruptionDoesNotRefund(bool greatsword, int slot, float cost, float armour)
        {
            if (greatsword)
            {
                Press(Stage4Buttons.CycleRight);
            }

            _hero.Focus.AddFocus(100f);
            Assert.That(_hero.Runes.TrySubmit(slot, Vector3.forward, 0d), Is.True);
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(100f));
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<CastRuneAction>());
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(100f - cost));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(_hero.Stamina.MaxStamina));
            Assert.That(_hero.Combat.CaptureDefense().ActivePowerArmour, Is.EqualTo(armour));
            ForceHit();
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<HitReactionAction>());
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(100f - cost));
        }

        [Test]
        public void T15SelectAndDpadCastWithoutCyclingOrSynthesizingAnEdgeOnRelease()
        {
            _hero.Focus.AddFocus(100f);
            using var settings = new HardwareInputScope();
            var pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            try
            {
                Step();
                var chord = new GamepadState().WithButton(GamepadButton.Select).WithButton(GamepadButton.DpadRight);
                InputSystem.QueueStateEvent(pad, chord);
                InputSystem.Update();
                Step(0.001f);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Rune, Is.EqualTo(RuneDefinition.RuneKind.FireDash));
                Assert.That(_hero.Focus.CurrentFocus, Is.Zero);
                Assert.That(_hero.Equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
                uint version = _hero.Equipment.LoadoutVersion;
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadRight));
                InputSystem.Update();
                Step(0.001f);
                Assert.That(_hero.Equipment.LoadoutVersion, Is.EqualTo(version));
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
            }
        }

        [Test]
        public void T15ExactFocusThresholdAndQueuedWeaponVersionAreRechecked()
        {
            _hero.Focus.AddFocus(99.999f);
            Assert.That(_hero.Runes.TrySubmit(0, Vector3.forward, 0d), Is.False);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.NoFocus));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(99.999f));
            _hero.Focus.AddFocus(1f);
            Assert.That(_hero.Runes.TrySubmit(1, Vector3.forward, 1d), Is.True);
            Assert.That(_hero.Actions.PendingRequest.HasValue, Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.Actions.PendingRequest.HasValue, Is.False);
            Step(0.10f);
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(100f));
        }

        [TestCase(DamageSchool.Physical, StatType.PhysicalArmor, StatType.PhysicalDamageTaken)]
        [TestCase(DamageSchool.Bleed, StatType.PhysicalArmor, StatType.BleedDamageTaken)]
        [TestCase(DamageSchool.Heat, StatType.FireArmor, StatType.FireDamageTaken)]
        [TestCase(DamageSchool.Cold, StatType.IceArmor, StatType.IceDamageTaken)]
        [TestCase(DamageSchool.Electric, StatType.LightningArmor, StatType.LightningDamageTaken)]
        [TestCase(DamageSchool.Plague, StatType.PlagueArmor, StatType.PlagueDamageTaken)]
        [TestCase(DamageSchool.None, StatType.PhysicalArmor, StatType.DamageTaken)]
        public void T15EachSchoolUsesItsArmorAndTakenMultiplier(DamageSchool school, StatType armour, StatType taken)
        {
            SetStats(_dummy, new StatModification(armour, 50f, 0f, 0f), new StatModification(taken, 0f, 0.5f, 0f));
            QueueImpact(_hero, _dummy, school, DamageDelivery.Melee, DamageFlags.None, 10f);
            Step();
            Assert.That(_manager.Damage.LastResult.School, Is.EqualTo(school));
            float expected = school == DamageSchool.None ? 15f : 12f;
            Assert.That(_manager.Damage.LastResult.AmountTaken, Is.EqualTo(expected).Within(Tolerance));
        }

        [TestCase(DamageDelivery.Melee, 1f)]
        [TestCase(DamageDelivery.Periodic, 0.20f)]
        [TestCase(DamageDelivery.Cascade, 0.20f)]
        public void T15OnlyDirectDamageUsesTheOneHpFloor(DamageDelivery delivery, float expected)
        {
            SetStats(_dummy, new StatModification(StatType.FireArmor, 50f, 0f, 0f));
            QueueImpact(_hero, _dummy, DamageSchool.Heat, delivery, DamageFlags.Continuous, 0.25f);
            Step();
            Assert.That(_manager.Damage.LastResult.AmountTaken, Is.EqualTo(expected).Within(Tolerance));
            if (delivery != DamageDelivery.Melee)
            {
                Assert.That(_manager.Damage.LastResult.InterruptionDamage, Is.Zero);
                Assert.That(_manager.Damage.LastResult.StaggerDamage, Is.Zero);
                Assert.That(_hero.AdvanceLocalTime(0.001f), Is.EqualTo(0.001f));
            }
        }

        [Test]
        public void T15FireSlamSweepsTwoIndependentKnockdownsWithOneDamageSnapshot()
        {
            Press(Stage4Buttons.CycleRight);
            _dummy.Health.StageTrainingLimit(1000f);
            _dummy.Combat.ResetTrainingProfile(null, true);
            SetStats(_dummy, new StatModification(StatType.FireArmor, 50f, 0f, 0f),
                new StatModification(StatType.PhysicalArmor, 500f, 0f, 0f), new StatModification(StatType.FireDamageTaken, 0f, 0.50f, 0f),
                new StatModification(StatType.BurnBuildupResistance, 1f, 0f, 0f));
            SetStats(_hero, new StatModification(StatType.OverallDamageDealt, 2f, 0.10f, 0f),
                new StatModification(StatType.Damage, 3f, 0.20f, 0f), new StatModification(StatType.RuneDamage, 4f, 0.30f, 0.25f),
                new StatModification(StatType.FireDamage, 5f, 0.20f, 0.10f));
            _hero.Focus.AddFocus(100f);
            RuneDefinition rune = _hero.Runes.GetRune(1);
            Assert.That(rune.Attack.TryGetTrack(0, out AttackDefinition.HitTrack first), Is.True);
            Assert.That(rune.Attack.TryGetTrack(1, out AttackDefinition.HitTrack second), Is.True);
            float expected = (_hero.Combat.Weapon.BaseDamage + 14f) * 1.8f * 1.25f * 1.10f * 2f * 0.8f * 1.50f;
            MoveDummy(Vector3.forward * 2.75f);
            Assert.That(_hero.Runes.TrySubmit(1, Vector3.forward, 0d), Is.True);
            Step(0.001f);
            float gap = (first.End + second.Start) * 0.5f;
            AdvanceActionTo(gap);
            AssertRuneImpact(1, expected);
            float firstHP = _dummy.Health.CurrentHP;

            MoveDummy(_hero.Motor.FootPosition - Origin + Vector3.forward * 1.05f);
            AdvanceActionTo(second.Start - 0.001f);
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(firstHP));
            AdvanceActionTo(second.End);
            AssertRuneImpact(2, expected);
            Assert.That(firstHP - _dummy.Health.CurrentHP, Is.EqualTo(expected).Within(Tolerance));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);
        }

        [TestCase(70f, 1f, 70f)]
        [TestCase(70f, 1.25f, 80f)]
        [TestCase(10f, 1.25f, 100f)]
        public void T15HealIsStationaryAndDischargesExactlyOnceAtItsAnchor(float damage, float healing, float expected)
        {
            _hero.Health.ApplyDamage(damage);
            SetStats(_hero, new StatModification(StatType.Healing, 0f, healing - 1f, 0f));
            Vector3 foot = _hero.Motor.FootPosition;
            float anchor = _hero.Runes.GetRune(3).Anchor;
            Assert.That(_hero.Runes.TrySubmit(3, Vector3.forward, 0d), Is.True);
            SetInput(axis: Vector2.up);
            Step(0.001f);
            AdvanceActionTo(anchor - 0.001f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f - damage));
            Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.False);
            AdvanceActionTo(anchor);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(expected).Within(Tolerance));
            Step(0.05f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(expected).Within(Tolerance));
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, foot), Is.LessThanOrEqualTo(0.02f));
            Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.True);
            Step(0.001f);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<DodgeAction>());
        }

        [Test]
        public void T16ReturnWithoutRegistrationRejectsAndBlockedAnchorFailsWithoutTravel()
        {
            Assert.That(_hero.Runes.TrySubmit(2, Vector3.forward, 0d), Is.False);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.NoWhisperRegistered));
            InteractableComponent whisper = MakeWhisper(1, Vector3.zero);
            RegisterWhisper(whisper);
            MoveHero(Vector3.right * 4f);
            Vector3 original = _hero.Motor.FootPosition;
            GameObject block = BlockWhisper(whisper);
            StartReturn();
            AdvanceActionTo(_hero.Runes.GetRune(2).Anchor);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.BlockedDestination));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnFail));
            _manager.CommitQueuedPoseChanges();
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, original), Is.LessThanOrEqualTo(0.02f));
            Object.DestroyImmediate(block);
        }

        [Test]
        public void T16ReturnCrossesThreePhasesAndCommitsOnceAtTheBoundary()
        {
            InteractableComponent whisper = MakeWhisper(1, Vector3.zero);
            RegisterWhisper(whisper);
            MoveHero(Vector3.right * 4f);
            _hero.Health.ApplyDamage(35f);
            _hero.Stamina.SpendBlockImpact(15f);
            _hero.Stamina.FreezeRecovery(20f);
            _hero.Focus.AddFocus(27f);
            Vector3 original = _hero.Motor.FootPosition;
            float stamina = _hero.Stamina.CurrentStamina;
            ulong executionId = StartReturn();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnStart));
            AdvanceActionTo(1.50f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnLoop));
            AdvanceActionTo(_hero.Runes.GetRune(2).Anchor);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, original), Is.LessThanOrEqualTo(0.02f));
            Assert.That(_hero.Actions.CanPreserveReturn(executionId), Is.True);

            int syncs = _manager.SyncCount;
            _manager.CommitQueuedPoseChanges();
            Assert.That(_manager.SyncCount, Is.EqualTo(syncs + 1));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(executionId));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnSuccess));
            Assert.That(_hero.Actions.CanPreserveReturn(executionId), Is.False);
            Assert.That(whisper.TryGetSafeSpawnPose(_hero, out Pose spawn), Is.True);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, spawn.position), Is.LessThanOrEqualTo(0.02f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(_hero.Rotation.YawDegrees, spawn.rotation.eulerAngles.y)), Is.LessThanOrEqualTo(0.05f));
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(65f));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(stamina));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(27f));
            Assert.That(_hero.Actions.PendingRequest.HasValue, Is.False);
            Assert.That(_manager.QueueReturnTeleport(_hero, spawn.position, executionId), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void T16WaitingTravelRechecksWhisperIdentityAndClearance(bool removeWhisper)
        {
            InteractableComponent whisper = MakeWhisper(1, Vector3.zero);
            RegisterWhisper(whisper);
            MoveHero(Vector3.right * 4f);
            Vector3 original = _hero.Motor.FootPosition;
            ulong executionId = StartReturn();
            AdvanceActionTo(_hero.Runes.GetRune(2).Anchor);
            Assert.That(_hero.Actions.CanPreserveReturn(executionId), Is.True);
            if (removeWhisper)
            {
                whisper.gameObject.SetActive(false);
            }
            else
            {
                BlockWhisper(whisper);
            }

            _manager.CommitQueuedPoseChanges();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnFail));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(executionId));
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(removeWhisper
                ? Stage4Feedback.Reason.NoWhisperRegistered : Stage4Feedback.Reason.BlockedDestination));
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, original), Is.LessThanOrEqualTo(0.02f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T16RepeatOrDodgePlaysHalfSecondFailureUnderTheSameExecution(bool dodge)
        {
            RegisterWhisper(MakeWhisper(1, Vector3.zero));
            MoveHero(Vector3.right * 4f);
            Vector3 original = _hero.Motor.FootPosition;
            ulong executionId = StartReturn();
            AdvanceActionTo(1.60f);
            float cancelledAt = _hero.Actions.ActiveAction.Elapsed;
            bool admitted = dodge ? _hero.Actions.TrySubmit(DodgeFor(_hero)) : _hero.Runes.TrySubmit(2, Vector3.forward, 1d);
            Assert.That(admitted, Is.True);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(executionId));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ReturnFail));
            AdvanceActionTo(cancelledAt + 0.499f);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(executionId));
            Step(0.00101f);
            _manager.CommitQueuedPoseChanges();
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, original), Is.LessThanOrEqualTo(0.02f));
            if (dodge)
            {
                Step();
                Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<DodgeAction>());
                Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(executionId + 1));
                Assert.That(_hero.Stamina.ActionFreeze, Is.GreaterThan(0f));
            }
        }

        [Test]
        public void T16ForcedHitFadesOnlyTheUpperFailureLayerAndDeathOrResetClearsIt()
        {
            RegisterWhisper(MakeWhisper(1, Vector3.zero));
            MoveHero(Vector3.right * 4f);
            Vector3 original = _hero.Motor.FootPosition;
            ulong interrupted = StartReturn();
            ForceHit();
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<HitReactionAction>());
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.FailureExecutionId, Is.EqualTo(interrupted));
            Animator animator = _hero.GetComponentInChildren<Animator>();
            int layer = animator.GetLayerIndex(Stage4AnimationPlayback.ReturnFailLayer);
            Assert.That(layer, Is.GreaterThan(0));
            _hero.TickPresentation(0f, 1f);
            Assert.That(animator.GetLayerWeight(layer), Is.EqualTo(1f));
            Step(0.25f);
            Assert.That(animator.GetLayerWeight(layer), Is.EqualTo(0.50f).Within(Tolerance));
            Step(0.25f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.FailureExecutionId, Is.Zero);
            Assert.That(animator.GetLayerWeight(layer), Is.Zero);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, original), Is.LessThanOrEqualTo(0.02f));

            _hero.ResetCharacter();
            StartReturn();
            ForceHit();
            _hero.Health.ApplyDamage(_hero.Health.MaxHP);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.FailureExecutionId, Is.Zero);
            _hero.ResetCharacter();
            StartReturn();
            ForceHit();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.FailureExecutionId, Is.Not.Zero);
            _hero.ResetCharacter();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.FailureExecutionId, Is.Zero);
            Assert.That(animator.GetLayerWeight(layer), Is.Zero);
        }

        [Test]
        public void T17RawDamageUsesBuildupResistanceAndCommitsOnlyOnAValidDirectHit()
        {
            SetStats(_dummy, new StatModification(StatType.BuildupResistance, 0.25f, 0f, 0f));
            QueueImpact(_hero, _dummy, DamageSchool.Heat, DamageDelivery.Melee, DamageFlags.None, 40f);
            Step();
            Assert.That(_manager.Damage.LastResult.BuildupApplied, Is.EqualTo(30f));
            Assert.That(_dummy.StatusEffects.GetStatus(DamageBuildupType.Burn).Level, Is.EqualTo(30f));
            Assert.That(_dummy.StatusEffects.IsActive(DamageBuildupType.Burn), Is.False);
            SetStats(_dummy, new StatModification(StatType.BuildupThresholdCoefficient, 0f, -0.50f, 0f));
            Assert.That(_dummy.StatusEffects.GetStatus(DamageBuildupType.Burn).Threshold, Is.EqualTo(20f));
            Assert.That(_dummy.StatusEffects.IsActive(DamageBuildupType.Burn), Is.True);

            _dummy.ResetCharacter();
            _dummy.Combat.ResetTrainingProfile(_hero.Combat.Shield, true);
            _dummy.Rotation.ApplyTeleportRotation(Quaternion.Euler(0f, 180f, 0f));
            _dummy.GetComponent<TrainingDummyController>().Issue(TrainingDummyController.TrainingCommand.RaiseShield);
            for (int i = 0; i < 75 && !_dummy.Combat.CaptureDefense().IsBlocking; i++)
            {
                Step();
            }

            QueueImpact(_hero, _dummy, DamageSchool.Cold, DamageDelivery.Arrow, DamageFlags.None, 10f);
            Step();
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Blocked));
            Assert.That(_manager.Damage.LastResult.BuildupApplied, Is.Zero);
            Assert.That(_dummy.StatusEffects.GetStatus(DamageBuildupType.Frost).Level, Is.Zero);
            _dummy.ResetCharacter();
            Assert.That(_dummy.Actions.TrySubmit(DodgeFor(_dummy)), Is.True);
            for (int i = 0; i < 60 && !_dummy.Actions.IsInvincible; i++)
            {
                Step();
            }

            Assert.That(_dummy.Actions.IsInvincible, Is.True);
            QueueImpact(_hero, _dummy, DamageSchool.Plague, DamageDelivery.WeaponRune, DamageFlags.None, 10f);
            Step(0.001f);
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Invulnerable));
            Assert.That(_dummy.StatusEffects.GetStatus(DamageBuildupType.Infection).Level, Is.Zero);
        }

        [Test]
        public void T19FlushFreezeClearsVelocityAndActionMotionAndKeepsTheHitstopClockIndependent()
        {
            const float epsilon = 1e-5f;
            SetStats(_hero, new StatModification(StatType.SlowDown, 30f, 0f, 0f));
            Assert.That(_hero.StatusTimeScale, Is.EqualTo(0.70f).Within(1e-5f));
            SetStats(_hero, new StatModification(StatType.SlowDown, 100f, 0f, 0f));
            Assert.That(_hero.StatusTimeScale, Is.EqualTo(epsilon));
            Assert.That(_hero.StatusEffects.IsFrozen, Is.False);
            SetStats(_hero);

            SetInput(axis: Vector2.right);
            for (int frame = 0; frame < 15; frame++)
            {
                Step();
            }

            Assert.That(_hero.Movement.PlanarVelocity.sqrMagnitude, Is.GreaterThan(0f));
            _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Frost, 49f, default);
            _hero.Health.HealthChanged += (_, _) =>
            {
                _hero.Movement.SetOverrideVelocityThisFrame(Vector3.right * 8f, Vector3.right * 8f);
                _hero.Movement.AddDisplacementThisFrame(Vector3.right);
            };
            Vector3 foot = _hero.Motor.FootPosition;
            SetInput(attack: true);
            QueueImpact(_dummy, _hero, DamageSchool.Cold, DamageDelivery.Melee, DamageFlags.None, 4f);
            Step();
            Assert.That(_hero.StatusEffects.IsFrozen, Is.True);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<AttackAction>());
            Assert.That(_hero.StatusTimeScale, Is.EqualTo(epsilon));
            Assert.That(_hero.Movement.PlanarVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(_hero.Motor.LastSubmittedStep.PlanarDisplacement, Is.EqualTo(Vector3.zero));
            Assert.That(_hero.Motor.LastSubmittedStep.ExtraDisplacement, Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, foot), Is.LessThanOrEqualTo(0.02f));
            Assert.That(_hero.Stats.GetStat(StatType.ElementalDamageTaken), Is.EqualTo(0.50f));
            Assert.That(_hero.Stats.GetStat(StatType.StaggerTaken), Is.Zero);
            Assert.That(_hero.LocalTimeScale, Is.EqualTo(1f));
            Animator animator = _hero.GetComponentInChildren<Animator>();
            _hero.TickPresentation(0f, 0.5f);
            Assert.That(animator.speed, Is.EqualTo(0.5f * epsilon));
            Assert.That(_hero.LocalTimeScale, Is.EqualTo(1f));
        }

        [Test]
        public void T19FrozenDodgeSpendsOnlyTheIntegratedRootDisplacementAndDoesNotForceYaw()
        {
            _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
            float yaw = _hero.Rotation.YawDegrees;
            var dodge = new ActionRequest(ActionRequestKind.Dodge, DodgeVariant.QuickStep, ActionTypeFlags.Dodge,
                ActionConfig.DodgePriority, Vector3.right, 0d, 0);
            Assert.That(_hero.Actions.TrySubmit(in dodge), Is.True);
            Step(1f / 144f);
            var action = (DodgeAction)_hero.Actions.ActiveAction;
            Assert.That(action.Elapsed, Is.EqualTo((1f / 144f) * 1e-5f));
            Assert.That(_hero.Motor.LastSubmittedStep.PlanarDisplacement.magnitude, Is.LessThan(0.00001f));
            Assert.That(_hero.Motor.LastSubmittedStep.PlanarVelocity.magnitude, Is.LessThan(0.001f));
            Assert.That(_hero.Rotation.YawDegrees, Is.EqualTo(yaw));
        }

        [Test]
        public void T19B3PreservesTheFullRealStepAcrossRoundedAndSplitActionCursors()
        {
            var action = new RecoveryProbeAction(_hero);
            ActionRequest request = DodgeFor(_hero);
            action.StartExecution(in request, 901, false);
            action.Advance(2f);
            typeof(CharacterActionComponent).GetField("_current", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_hero.Actions, action);

            const float tinyStep = 1f / 144f;
            SetStats(_hero, new StatModification(StatType.SlowDown, 100f, 0f, 0f));
            _hero.Actions.Tick(tinyStep);
            Assert.That(action.Elapsed, Is.EqualTo(2f));
            _hero.Actions.FinishMotionStep(tinyStep);
            AssertRecoverySlice(tinyStep, 0.50f * tinyStep);
            _hero.Stamina.Tick(tinyStep);

            const float realStep = 0.1f;
            SetStats(_hero, new StatModification(StatType.SlowDown, 30f, 0f, 0f));
            _hero.Actions.Tick(realStep);
            _hero.Actions.FinishMotionStep(realStep);
            float beforeBoundary = (float)(((double)RecoveryProbeAction.Boundary - 2f) / ((double)realStep * _hero.StatusTimeScale) * realStep);
            AssertRecoverySlice(realStep, 0.50f * beforeBoundary + (realStep - beforeBoundary));
        }

        [TestCase(true, false, 0.35f)]
        [TestCase(true, true, 1.50f)]
        [TestCase(false, false, 1.50f)]
        public void T19FrozenLethalDamageUsesTheShatterDurationOnlyForNonBosses(bool frozen, bool boss, float duration)
        {
            if (boss)
            {
                _fixtureStats = ScriptableObject.CreateInstance<Stage4StatsConfig>();
                using var data = new SerializedObject(_fixtureStats);
                data.FindProperty("_isBoss").boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
                _dummy.Stats.SetConfig(_fixtureStats);
            }

            _dummy.Health.ApplyDamage(_dummy.Health.CurrentHP - 1f);
            if (frozen)
            {
                _dummy.StatusEffects.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
            }

            bool shatter = frozen && !boss;
            int deaths = 0;
            _dummy.Health.Died += () =>
            {
                deaths++;
                Assert.That(_dummy.Health.FrozenShatter, Is.EqualTo(shatter));
            };
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            ActionPresentationSnapshot view = _dummy.Actions.GetPresentationSnapshot();
            Assert.That(view.Rpg.Shatter, Is.EqualTo(shatter));
            Assert.That(view.Rpg.Phase, Is.EqualTo(shatter ? Phase.FrozenShatter : Phase.Idle));
            Assert.That(view.Combat.LogicalDuration, Is.EqualTo(duration));
            Assert.That(_manager.Damage.LastResult.FrozenShatter, Is.EqualTo(shatter));
            Assert.That(_manager.Damage.ProcessedCount, Is.EqualTo(1));
            Step(duration - 0.001f);
            Assert.That(_dummy.Actions.GetPresentationSnapshot().Combat.DeathFinished, Is.False);
            Step(0.0011f);
            Assert.That(_dummy.Actions.GetPresentationSnapshot().Combat.DeathFinished, Is.True);
            Assert.That(_dummy.Motor.Supported, Is.True);
            Assert.That(deaths, Is.EqualTo(1));
            _dummy.ResetCharacter();
            Assert.That(_dummy.Health.FrozenShatter, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T20BurnPulsesAtCompleteSecondsAndUsesTheLatchedDotMultiplier(bool active)
        {
            SetStats(_hero, new StatModification(StatType.FireDamageOverTime, 0f, 0.20f, 0f),
                new StatModification(StatType.FireDamage, 0f, 0.75f, 0f));
            SetStats(_dummy, new StatModification(StatType.FireArmor, 50f, 0f, 0f),
                new StatModification(StatType.FireDamageTaken, 0f, 0.25f, 0f));
            var origin = MakeImpact(_hero, _dummy, DamageSchool.Heat, DamageDelivery.Melee, DamageFlags.None, 40f, 11);
            _dummy.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, active ? 40f : 20f, in origin);
            float hp = _dummy.Health.CurrentHP;
            float fraction = (active ? 3277f : (655f + 2621f) * 0.5f) / 65536f;
            float pulse = 100f * fraction * 0.8f * 1.20f * 1.25f;
            Step(0.999f);
            Assert.That(_manager.Damage.ProcessedCount, Is.Zero);
            Step(0.0011f);
            Assert.That(_manager.Damage.ProcessedCount, Is.EqualTo(1));
            Assert.That(hp - _dummy.Health.CurrentHP, Is.EqualTo(pulse).Within(Tolerance));
            Assert.That(_manager.Damage.LastResult.Flags, Is.EqualTo(DamageFlags.Continuous));
            Assert.That(_manager.Damage.LastResult.BuildupApplied, Is.Zero);
            Step(1f);
            Assert.That(hp - _dummy.Health.CurrentHP, Is.EqualTo(2f * pulse).Within(Tolerance));

            float oldHp = _dummy.Health.CurrentHP;
            float oldLevel = _dummy.StatusEffects.GetStatus(DamageBuildupType.Burn).Level;
            _hero.ResetCharacter();
            Step(1.05f);
            Assert.That(_manager.Damage.ProcessedCount, Is.Zero);
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(oldHp));
            Assert.That(_dummy.StatusEffects.GetStatus(DamageBuildupType.Burn).Level, Is.LessThan(oldLevel));
        }

        [TestCase(DamageBuildupType.Burn, DamageSchool.Electric, DamageSchool.Heat, 2f, 6f)]
        [TestCase(DamageBuildupType.Frost, DamageSchool.Physical, DamageSchool.Cold, 4f, 5f)]
        public void T20OlderStatusReactsBeforeNewBuildupAndItsCascadeIncludesTheRadiusBoundary(DamageBuildupType type,
            DamageSchool trigger, DamageSchool school, float radius, float damage)
        {
            Vector3 center = Vector3.forward * 7f;
            MoveDummy(center);
            Character boundary = AddEnemy(3, center + Vector3.right * radius);
            Character outside = AddEnemy(4, center + Vector3.left * (radius + 0.0625f));
            float before = boundary.Health.CurrentHP;
            _dummy.StatusEffects.ApplyBuildup(type, _dummy.StatusEffects.GetStatus(type).Threshold, default);
            QueueImpact(_hero, _dummy, trigger, DamageDelivery.Melee, DamageFlags.None, 4f);
            Step();
            Assert.That(_dummy.StatusEffects.GetStatus(type).Level, Is.Zero);
            Assert.That(_manager.Damage.ProcessedCount, Is.EqualTo(3));
            Assert.That(_manager.Damage.LastResult.School, Is.EqualTo(school));
            Assert.That(_manager.Damage.LastResult.Flags, Is.EqualTo(DamageFlags.SpecialAttack));
            Assert.That(boundary.Health.CurrentHP, Is.EqualTo(before - damage).Within(Tolerance));
            Assert.That(outside.Health.CurrentHP, Is.EqualTo(outside.Health.MaxHP));
            if (type == DamageBuildupType.Frost)
            {
                Assert.That(_dummy.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(1f));
            }
        }

        [Test]
        public void T20ShockSelectsFourVisibleTargetsInDistanceAndIdOrderWithoutRecursion()
        {
            Vector3 position = Vector3.forward * 7f;
            MoveDummy(position);
            Character blocked = AddEnemy(3, position + Vector3.forward * 0.50f);
            Character tieFirst = AddEnemy(4, position + Vector3.back * 0.75f);
            Character tieNext = AddEnemy(5, position + Vector3.left * 0.75f);
            Character tieExcluded = AddEnemy(6, position + Vector3.right * 0.75f);
            Character closer = AddEnemy(7, position + Vector3.right * 0.50f);
            GameObject wall = Child("Cascade wall");
            wall.layer = LayerMask.NameToLayer("WorldStatic");
            wall.transform.position = Origin + position + new Vector3(0f, 0.9f, 0.25f);
            wall.AddComponent<BoxCollider>().size = new Vector3(0.18f, 1f, 0.07f);
            tieFirst.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, 40f, default);

            var order = new List<int>();
            foreach (Character target in new[] { _dummy, tieFirst, tieNext, closer, blocked, tieExcluded })
            {
                target.Health.HealthChanged += (_, _) => order.Add(target.StableId);
            }

            QueueImpact(_hero, _dummy, DamageSchool.Electric, DamageDelivery.Melee, DamageFlags.None, 40f);
            Step();
            CollectionAssert.AreEqual(new[] { _dummy.StableId, _dummy.StableId, 7, 4, 5 }, order);
            Assert.That(_manager.Damage.ProcessedCount, Is.EqualTo(5));
            Assert.That(_manager.Damage.PrimaryCount, Is.EqualTo(1));
            Assert.That(_manager.Damage.LastResult.AmountTaken, Is.EqualTo(8f).Within(Tolerance));
            Assert.That(_dummy.StatusEffects.IsActive(DamageBuildupType.Shock), Is.True);
            Assert.That(tieFirst.StatusEffects.IsActive(DamageBuildupType.Burn), Is.True);
            Assert.That(tieFirst.StatusEffects.GetStatus(DamageBuildupType.Shock).Level, Is.Zero);
        }

        [Test]
        public void T20InfectionFlammableIsVisibleToTheNextHitInTheSameFlush()
        {
            _dummy.StatusEffects.ApplyBuildup(DamageBuildupType.Infection, 50f, default);
            Assert.That(_dummy.Stats.GetStat(StatType.Healing), Is.EqualTo(0.50f));
            var health = new List<float>();
            _dummy.Health.HealthChanged += (current, _) => health.Add(current);
            float before = _dummy.Health.CurrentHP;
            QueueImpact(_hero, _dummy, DamageSchool.Heat, DamageDelivery.Melee, DamageFlags.None, 10f);
            Assert.That(_manager.Damage.Enqueue(MakeImpact(_hero, _dummy, DamageSchool.Heat,
                DamageDelivery.Melee, DamageFlags.None, 10f, 11)), Is.True);
            Step();
            Assert.That(health.Count, Is.EqualTo(2));
            Assert.That(before - health[0], Is.EqualTo(10f).Within(Tolerance));
            Assert.That(health[0] - health[1], Is.EqualTo(12.5f).Within(Tolerance));
            Assert.That(_dummy.Stats.GetStat(StatType.FireDamageTaken), Is.EqualTo(1.25f));
        }

        [Test]
        public void T21OilBindsToTheActiveMeleeWeaponAndKeepsCountingWhileUnequipped()
        {
            ModifierDefinition oil = UseModifier(ItemId.FlamescaleOil);
            Assert.That(_hero.StatusEffects.TryApply(oil, ItemId.ShortBow), Is.False);
            Assert.That(_hero.StatusEffects.TryApply(oil, ItemId.Sword), Is.True);
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);
            RpgStrikeSnapshot rune = _hero.Combat.CaptureStrike(ItemId.Sword, DamageDelivery.WeaponRune, DamageSchool.Physical,
                DamageFlags.SpecialAttack, false, 0f);
            Assert.That(rune.School, Is.EqualTo(DamageSchool.Physical));
            AssertOilStrike(ItemId.Torch, DamageSchool.Physical, 1f);

            Step(20f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            AssertOilStrike(ItemId.Greatsword, DamageSchool.Physical, 1f);
            Step(10f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);
            Step(29.75f);
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);
            Step(0.25f);
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);

            Assert.That(_hero.StatusEffects.TryApply(oil, ItemId.Sword), Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.StatusEffects.TryApply(oil, ItemId.Greatsword), Is.True);
            AssertOilStrike(ItemId.Greatsword, DamageSchool.Heat, 1.20f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);
        }

        [Test]
        public void T21RestAndDeathClearTheirModifiersAndTimedRecoveryUsesTheActualLifetime()
        {
            CharacterStatusEffectComponent status = _hero.StatusEffects;
            Assert.That(status.TryApply(UseModifier(ItemId.Jerky), ItemId.None), Is.True);
            _hero.Health.ApplyDamage(40f);
            Step(9.98f);
            Step(0.05f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(80f).Within(Tolerance));
            Assert.That(_hero.Stats.GetStat(StatType.HealthRegen), Is.Zero);

            Assert.That(status.TryApply(UseModifier(ItemId.Jerky), ItemId.None), Is.True);
            Assert.That(status.TryApply(UseModifier(ItemId.FocusVial), ItemId.None), Is.True);
            Assert.That(status.TryApply(UseModifier(ItemId.FlamescaleOil), ItemId.Sword), Is.True);
            status.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
            status.ApplyBuildup(DamageBuildupType.Infection, 50f, default);
            status.ApplyInfectionFlammable();
            _hero.Focus.AddFocus(32f);
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            _hero.Health.ApplyRallyFromImpact(25f);
            Assert.That(_hero.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(1f));
            _hero.Interaction.ApplyRestEffects(MakeWhisper(1, Vector3.zero));
            Assert.That(_hero.Health.RallyAmount, Is.Zero);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(_hero.Health.MaxHP));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(32f));
            Assert.That(_hero.Stats.GetStat(StatType.Healing), Is.EqualTo(1f));
            Assert.That(_hero.Stats.GetStat(StatType.FireDamageTaken), Is.EqualTo(1f));
            Assert.That(_hero.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(0.25f));
            Assert.That(_hero.Stats.GetStat(StatType.HealthRegen), Is.EqualTo(2f));
            Assert.That(_hero.Stats.GetStat(StatType.FocusGain), Is.EqualTo(1.20f));
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);

            status.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
            _hero.Health.ApplyRallyFromImpact(25f);
            _hero.Health.ApplyDamage(_hero.Health.CurrentHP);
            Assert.That(_hero.Health.RallyAmount, Is.Zero);
            Assert.That(_hero.Stats.GetStat(StatType.HealthRegen), Is.Zero);
            Assert.That(_hero.Stats.GetStat(StatType.FocusGain), Is.EqualTo(1f));
            Assert.That(_hero.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(0.25f));
            Assert.That(_hero.StatusTimeScale, Is.EqualTo(1f));
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);
        }

        [Test]
        public void T21FrostGraceUsesItsLastRefreshAndDuplicateRefreshesDoNotStack()
        {
            CharacterStatusEffectComponent status = _dummy.StatusEffects;
            status.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
            double refresh = 6554d / 65536d;
            status.Tick((float)(2d * refresh + 0.05d));
            status.ClearBuildup(DamageBuildupType.Frost);
            Assert.That(_dummy.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(1f));
            status.Tick(29.949f);
            Assert.That(_dummy.Stats.GetStat(StatType.FrostBuildupResistance), Is.EqualTo(1f));
            status.Tick(0.002f);
            Assert.That(_dummy.Stats.GetStat(StatType.FrostBuildupResistance), Is.Zero);
        }

        [Test]
        public void T22RallyOverwritesOnHitAndZeroOrPositiveHealthLossThroughAShield()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 20f);
            Step();
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(8f));
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 25f);
            Step();
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(10f));
            Assert.That(_hero.Health.RallyTime, Is.Zero);

            HoldShield();
            CombatConfig combat = _hero.Combat.Config;
            combat.GetArmorPenetration(1, out float flat, out float percent);
            float shield = CombatConfig.EffectiveArmor(_hero.Combat.CaptureDefense().ShieldArmor, flat, percent);
            float resistance = Mathf.Clamp01(combat.EvaluateArmorResistance(shield) + 0.20f);
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Arrow, DamageFlags.None, 10f / (1f - resistance));
            Step();
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Blocked));
            Assert.That(_manager.Damage.LastResult.HpSpent, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(4f).Within(Tolerance));

            SetStats(_hero, new StatModification(StatType.DamageTaken, 0f, -1f, 0f));
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Arrow, DamageFlags.None, 10f);
            Step();
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Blocked));
            Assert.That(_manager.Damage.LastResult.HpSpent, Is.Zero);
            Assert.That(_hero.Health.RallyAmount, Is.Zero);
            Assert.That(_hero.Health.RallyTime, Is.Zero);
        }

        [Test]
        public void T22AnonymousAndInvulnerableHitsLeaveRallyBalanceAndClockIntact()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            _hero.Health.ApplyRallyFromImpact(25f);
            _hero.Health.TickRally(0.25f);
            float hp = _hero.Health.CurrentHP;
            var strike = new RpgStrikeSnapshot(ItemId.None, DamageSchool.Physical, DamageDelivery.Explosion,
                DamageFlags.SpecialAttack, 0f, 1f, 1f, 1f, 0f, 1f);
            Vector3 foot = _hero.Motor.FootPosition;
            var anonymous = new DamageRequest(null, _hero, 0, _hero.LifeGeneration, 1, 0, 0f, Vector3.back,
                foot + Vector3.forward, foot, 10f, 0f, 0f, 0f, 0f, false, false, false, 0f, false,
                DamageRequest.PayloadKind.Primary, -1, in strike);
            Assert.That(_manager.Damage.Enqueue(in anonymous), Is.True);
            Step();
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(hp - 10f));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(10f));
            Assert.That(_hero.Health.RallyTime, Is.GreaterThanOrEqualTo(0.25d));

            Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.True);
            for (int i = 0; i < 60 && !_hero.Actions.IsInvincible; i++)
            {
                Step();
            }

            Assert.That(_hero.Actions.IsInvincible, Is.True);
            double clock = _hero.Health.RallyTime;
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 10f);
            Step(0.001f);
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Invulnerable));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(10f));
            Assert.That(_hero.Health.RallyTime, Is.GreaterThanOrEqualTo(clock));
        }

        [Test]
        public void T22RallyRedeemsTheHealingAdjustedValueEvenWhenHealthIsAlreadyFull()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            SetStats(_hero, new StatModification(StatType.Healing, 0f, 0f, -0.50f));
            _hero.Health.ApplyDamage(40f);
            _hero.Health.ApplyRallyFromImpact(25f);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(62f));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(8f));
            Assert.That(_hero.Health.RallyTime, Is.Zero);
            _hero.Health.Heal(100f);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(6f));
            Assert.That(_hero.Health.RallyTime, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T23TradesUseStableImpactOrderAcrossRegistrationOrder(bool reverse)
        {
            _dummy.Health.StageTrainingLimit(100f);
            _dummy.ResetCharacter();
            if (reverse)
            {
                _manager.Unregister(_hero);
                _manager.Unregister(_dummy);
                Assert.That(_manager.Register(_dummy), Is.True);
                Assert.That(_manager.Register(_hero), Is.True);
            }

            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            SetStats(_dummy, new StatModification(StatType.HealthRally, 0.40f, 0f, 0f));
            _hero.Health.ApplyDamage(40f);
            _dummy.Health.ApplyDamage(40f);
            _hero.Health.ApplyRallyFromImpact(25f);
            _dummy.Health.ApplyRallyFromImpact(25f);
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f);
            Step();
            Assert.That(_manager.Damage.PrimaryCount, Is.EqualTo(2));
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(50f).Within(Tolerance));
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(50f).Within(Tolerance));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(5.6f).Within(Tolerance));
            Assert.That(_dummy.Health.RallyAmount, Is.EqualTo(1.6f).Within(Tolerance));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(10f));

            _hero.Health.ApplyDamage(49f);
            _dummy.Health.ApplyDamage(49f);
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 5f);
            QueueImpact(_hero, _dummy, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 5f);
            Step();
            Assert.That(_hero.IsAlive, Is.False);
            Assert.That(_dummy.IsAlive, Is.False);
            Assert.That(_hero.Health.RallyAmount, Is.Zero);
            Assert.That(_dummy.Health.RallyAmount, Is.Zero);
        }

        [Test]
        public void T23FireSlamRedeemsBothTracksAndStaleGenerationCannotChangeHealthOrFocus()
        {
            Press(Stage4Buttons.CycleRight);
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            _dummy.Health.StageTrainingLimit(1000f);
            _dummy.Combat.ResetTrainingProfile(null, true);
            SetStats(_dummy, new StatModification(StatType.BurnBuildupResistance, 1f, 0f, 0f));
            _hero.Health.ApplyDamage(60f);
            _hero.Health.ApplyRallyFromImpact(150f);
            _hero.Focus.AddFocus(100f);
            RuneDefinition rune = _hero.Runes.GetRune(1);
            Assert.That(rune.Attack.TryGetTrack(0, out AttackDefinition.HitTrack first), Is.True);
            Assert.That(rune.Attack.TryGetTrack(1, out AttackDefinition.HitTrack second), Is.True);
            MoveDummy(Vector3.forward * 2.75f);
            Assert.That(_hero.Runes.TrySubmit(1, Vector3.forward, 0d), Is.True);
            Step(0.001f);
            int recoveries = 0;
            _hero.Health.RallyChanged += _ => recoveries++;
            AdvanceActionTo((first.End + second.Start) * 0.5f);
            Assert.That(recoveries, Is.EqualTo(1));
            float spent = _manager.Damage.LastResult.HpSpent;
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(60f - spent * 4f / 14f).Within(Tolerance));
            MoveDummy(_hero.Motor.FootPosition - Origin + Vector3.forward * 1.05f);
            AdvanceActionTo(second.End);
            Assert.That(recoveries, Is.EqualTo(2));
            spent += _manager.Damage.LastResult.HpSpent;
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(60f - spent * 4f / 14f).Within(Tolerance));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);

            DamageRequest stale = MakeImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 5f, 99);
            _dummy.ResetCharacter();
            Assert.That(_manager.Damage.Enqueue(in stale), Is.True);
            float hp = _hero.Health.CurrentHP;
            Step();
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(hp));
            Assert.That(recoveries, Is.EqualTo(2));
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);
        }

        [Test]
        public void T23HudCloneRebindAndDisableDetachEveryOldResourceAndStatusEvent()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            Equip(EquipmentSlot.Head, ItemId.Helmet);
            var hud = Child("HUD").AddComponent<PlayerHUDView>();
            hud.Bind(_hero);
            Assert.That(hud.GetArmorIcon(EquipmentSlot.Head), Is.SameAs(_hero.Equipment.GetEquipped(EquipmentSlot.Head).Icon));
            Assert.That(hud.GetWeaponRune(0), Is.SameAs(_hero.Runes.GetRune(0)));
            Assert.That(hud.GetUtilityRune(1), Is.SameAs(_hero.Runes.GetRune(3)));
            PlayerHUDView clone = Object.Instantiate(hud.gameObject, _world.transform).GetComponent<PlayerHUDView>();
            clone.Bind(_dummy);
            _hero.Health.ApplyDamage(40f);
            _hero.Health.ApplyRallyFromImpact(25f);
            _hero.Focus.AddFocus(50f);
            _hero.Inventory.StartFoodCooldown();
            _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, 40f, default);
            _hero.Actions.ReportStage4Feedback(Stage4Feedback.Reason.NoAmmo, ItemId.StandardArrow);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(hud.LeftHandHidden, Is.True);
            Assert.That(hud.FocusFill, Is.EqualTo(0.5f));
            Assert.That(hud.FoodCooldownRemaining, Is.EqualTo(8f));
            Assert.That(hud.IsStatusActive(DamageBuildupType.Burn), Is.True);
            Assert.That(hud.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.NoAmmo));
            Assert.That(clone.HealthFill, Is.EqualTo(1f));
            Assert.That(clone.RallyEndFill, Is.Zero);
            Assert.That(clone.FocusFill, Is.Zero);
            Assert.That(clone.FoodCooldownRemaining, Is.Zero);
            Assert.That(clone.IsStatusActive(DamageBuildupType.Burn), Is.False);
            Assert.That(clone.LeftHandHidden, Is.False);
            Assert.That(clone.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.None));
            Assert.That(clone.GetArmorIcon(EquipmentSlot.Head), Is.Null);
            Assert.That(clone.GetWeaponRune(0), Is.Null);

            clone.gameObject.SetActive(false);
            _dummy.Health.ApplyDamage(_dummy.Health.CurrentHP * 0.5f);
            Assert.That(clone.Source, Is.Null);
            Assert.That(clone.HealthFill, Is.Zero);
            clone.gameObject.SetActive(true);
            Assert.That(clone.Source, Is.SameAs(_dummy));
            Assert.That(clone.HealthFill, Is.EqualTo(0.5f).Within(Tolerance));
        }

        [Test]
        public void T23ResetPublishesOneRallyAndFourOrderedStatusSnapshotsAfterResourceReset()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            _hero.Health.ApplyRallyFromImpact(25f);
            for (int i = 0; i < 4; i++)
            {
                _hero.StatusEffects.ApplyBuildup((DamageBuildupType)i, 10f, default);
            }

            var statusOrder = new List<DamageBuildupType>();
            var rally = new List<float>();
            _hero.StatusEffects.StatusChanged += snapshot =>
            {
                Assert.That(_hero.ResettingResources, Is.False);
                Assert.That(snapshot.Level, Is.Zero);
                Assert.That(snapshot.Threshold, Is.GreaterThan(0f));
                Assert.That(snapshot.Active, Is.False);
                statusOrder.Add(snapshot.Type);
            };
            _hero.Health.RallyChanged += amount =>
            {
                Assert.That(_hero.ResettingResources, Is.False);
                rally.Add(amount);
            };
            _hero.ResetCharacter();
            CollectionAssert.AreEqual(new[] { DamageBuildupType.Burn, DamageBuildupType.Frost,
                DamageBuildupType.Shock, DamageBuildupType.Infection }, statusOrder);
            CollectionAssert.AreEqual(new[] { 0f }, rally);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void T24RallyAndHudTrackFourFiveAndSixSecondsAcrossManualFrameRates(int fps)
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            _hero.Health.ApplyDamage(40f);
            _hero.Health.ApplyRallyFromImpact(25f);
            var hud = Child("HUD").AddComponent<PlayerHUDView>();
            hud.Bind(_hero);
            Assert.That(hud.RallyStartFill, Is.EqualTo(0.60f).Within(Tolerance));
            Assert.That(hud.RallyEndFill, Is.EqualTo(0.70f).Within(Tolerance));
            DriveFrames(fps, 4);
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(10f));
            Assert.That(_hero.Health.RallySteps, Is.EqualTo(240));
            DriveFrames(fps, 1);
            double expected = 10d;
            for (int k = 241; k <= 300; k++)
            {
                expected *= 1d - 0.20d * (k / 60d - 4d);
            }

            Assert.That(_hero.Health.RallySteps, Is.EqualTo(300));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(expected).Within(Tolerance));
            DriveFrames(fps, 1);
            Assert.That(_hero.Health.RallyTime, Is.Zero);
            Assert.That(_hero.Health.RallySteps, Is.Zero);
            Assert.That(hud.RallyEndFill, Is.Zero);
            _hero.Health.ApplyRallyFromImpact(150f);
            Assert.That(hud.RallyStartFill, Is.EqualTo(0.60f).Within(Tolerance));
            Assert.That(hud.RallyEndFill, Is.EqualTo(1f));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(60f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T31KeyboardAndGamepadInteractOnThePressFrame(bool gamepad)
        {
            MakeWhisper(1, Vector3.zero);
            using var settings = new HardwareInputScope();
            InputDevice device = gamepad ? InputSystem.AddDevice<Gamepad>() : InputSystem.AddDevice<Keyboard>();
            try
            {
                Step();
                if (device is Gamepad pad)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North));
                }
                else
                {
                    InputSystem.QueueStateEvent((Keyboard)device, new KeyboardState(Key.E));
                }

                InputSystem.Update();
                Step(0.001f);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Kind, Is.EqualTo(ActionRequestKind.Interact));
                Assert.That(_hero.Interaction.RegisteredWhisper, Is.Null);
            }
            finally
            {
                InputSystem.RemoveDevice(device);
            }
        }

        [Test]
        public void T31WhisperAnchorsRestAndRespawnAtLatestRegistration()
        {
            InteractableComponent first = MakeWhisper(1, Vector3.zero);
            InteractableComponent latest = MakeWhisper(2, Vector3.right * 4f);
            _hero.Health.ApplyDamage(40f);
            _hero.Stamina.SpendBlockImpact(20f);
            _hero.Stamina.FreezeRecovery(20f);
            _hero.Focus.AddFocus(32f);
            Step();
            Press(Stage4Buttons.Interact);
            AdvanceActionTo(InteractableComponent.WhisperAnchor - 0.001f);
            Assert.That(_hero.Interaction.RegisteredWhisper, Is.Null);
            ForceHit();
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(60f));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(40f));
            Assert.That(first.Activated, Is.False);
            Step(0.50f);

            RegisterWhisper(first);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(_hero.Health.MaxHP));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(_hero.Stamina.MaxStamina));
            Assert.That(_hero.Stamina.GeneralFreeze, Is.Zero);
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(32f));
            Assert.That(first.CooldownRemaining, Is.GreaterThan(1.25f));
            Assert.That(first.CanInteract(_hero), Is.False);

            MoveHero(Vector3.right * 4f);
            RegisterWhisper(latest);
            Assert.That(_hero.Interaction.RegisteredWhisper, Is.SameAs(latest));
            int arrows = _hero.Inventory.Count(ItemId.StandardArrow);
            uint generation = _hero.LifeGeneration;
            _hero.Health.ApplyDamage(_hero.Health.MaxHP);
            Assert.That(_hero.Interaction.TryRespawn(), Is.False);
            Step(2f);
            Assert.That(_hero.Interaction.TryRespawn(), Is.True);
            Assert.That(_hero.Interaction.TryRespawn(), Is.False);
            _manager.CommitQueuedPoseChanges();
            Assert.That(_hero.IsAlive, Is.True);
            Assert.That(_hero.Focus.CurrentFocus, Is.Zero);
            Assert.That(_hero.LifeGeneration, Is.EqualTo(generation + 1));
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(arrows));
            Assert.That(_hero.Interaction.RegisteredWhisper, Is.SameAs(latest));
            Assert.That(latest.TryGetSafeSpawnPose(_hero, out Pose pose), Is.True);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, pose.position), Is.LessThanOrEqualTo(0.02f));
        }

        [Test]
        public void T31WhispersKeepEqualFocusAndSuppressSprintForHalfASecondAfterExit()
        {
            InteractableComponent second = MakeWhisper(2, Vector3.zero);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(second));
            InteractableComponent first = MakeWhisper(1, Vector3.right * 0.5f);
            int focusChanges = 0;
            _hero.Interaction.FocusChanged += _ => focusChanges++;
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(second));
            Assert.That(focusChanges, Is.Zero);
            second.gameObject.SetActive(false);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(first));
            Assert.That(focusChanges, Is.EqualTo(1));

            Press(Stage4Buttons.Interact);
            Assert.That(_hero.Interaction.SprintSuppressed, Is.True);
            Vector3 interactionFoot = _hero.Motor.FootPosition;
            SetInput(axis: Vector2.up, sprint: true);
            AdvanceActionTo(InteractableComponent.WhisperDuration - 0.001f);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, interactionFoot), Is.LessThanOrEqualTo(0.02f));
            Step(0.00101f);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            SetInput(axis: Vector2.up, sprint: true);
            for (int i = 0; i < 30; i++)
            {
                Step();
                Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.False);
            }

            Step();
            Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.True);
        }

        [Test]
        public void T22ValidElementalCascadeOverwritesVictimRallyWhileInvulnerableHitsDoNot()
        {
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            QueueImpact(_dummy, _hero, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 25f);
            Step();
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(10f));
            QueueImpact(_dummy, _hero, DamageSchool.Heat, DamageDelivery.Cascade, DamageFlags.SpecialAttack, 15f);
            Step();
            Assert.That(_manager.Damage.LastResult.HpSpent, Is.EqualTo(15f).Within(Tolerance));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(6f).Within(Tolerance));
            Assert.That(_hero.Health.RallyTime, Is.Zero);

            Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.True);
            for (int i = 0; i < 60 && !_hero.Actions.IsInvincible; i++)
            {
                Step();
            }

            Assert.That(_hero.Actions.IsInvincible, Is.True);
            QueueImpact(_dummy, _hero, DamageSchool.Heat, DamageDelivery.Cascade, DamageFlags.SpecialAttack, 15f);
            Step(0.001f);
            Assert.That(_manager.Damage.LastResult.Result, Is.EqualTo(DamageResult.Outcome.Hit));
            Assert.That(_manager.Damage.LastResult.HpSpent, Is.EqualTo(15f).Within(Tolerance));
            Assert.That(_hero.Health.RallyAmount, Is.EqualTo(6f).Within(Tolerance));
        }

        [TestCase(90f, 0f, 80f)]
        [TestCase(40f, 0f, 100f)]
        [TestCase(90f, -0.50f, 45f)]
        public void T26SoupHealsOnceAtItsAnchorAndSharesTheEightSecondCooldown(float lost, float healing, float expected)
        {
            SetStats(_hero, new StatModification(StatType.Healing, 0f, 0f, healing));
            _hero.Health.ApplyDamage(lost);
            int soup = _hero.Inventory.Count(ItemId.MushroomSoup);
            Press(Stage4Buttons.UseFood);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<UseItemAction>());
            const float anchor = 70997f / 65536f;
            AdvanceActionTo(anchor - 0.01f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(100f - lost).Within(Tolerance));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup));
            AdvanceActionTo(anchor);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(expected).Within(Tolerance));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup - 1));
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.EqualTo(8f));
            Step(1f);
            Assert.That(_hero.Inventory.SetFoodSlot(ItemId.Jerky), Is.True);
            Press(Stage4Buttons.UseFood);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Stage4Feedback feedback = _hero.Actions.LastFeedback;
            Assert.That(feedback.Code, Is.EqualTo(Stage4Feedback.Reason.FoodOnCooldown));
            Assert.That(feedback.Item, Is.EqualTo(ItemId.Jerky));
            Assert.That(feedback.Remaining, Is.GreaterThan(6.99f));
            Step(6.99f);
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.GreaterThan(0f));
            Step(0.0081f);
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.Zero);
            Press(Stage4Buttons.UseFood);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<UseItemAction>());
        }

        [Test]
        public void T26JerkyIntegratesExactlyTenSecondsAndVialChangesOnlyFocusGain()
        {
            _hero.Health.ApplyDamage(50f);
            Assert.That(_hero.Inventory.SetFoodSlot(ItemId.Jerky), Is.True);
            Press(Stage4Buttons.UseFood);
            AdvanceActionTo(70997f / 65536f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(50f));
            Assert.That(_hero.Stats.GetStat(StatType.HealthRegen), Is.EqualTo(2f));
            Step(9.75f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(69.50f).Within(Tolerance));
            Step(0.50f);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(70f).Within(Tolerance));
            Assert.That(_hero.Stats.GetStat(StatType.HealthRegen), Is.Zero);

            _hero.Focus.AddFocus(20f);
            SelectItem(ItemId.FocusVial);
            Press(Stage4Buttons.UseQuick);
            AdvanceActionTo(69905f / 65536f);
            Assert.That(_hero.Stats.GetStat(StatType.FocusGain, 1f), Is.EqualTo(1.20f).Within(Tolerance));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(20f));
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.Zero);
            Step(179.75f);
            Assert.That(_hero.Stats.GetStat(StatType.FocusGain, 1f), Is.EqualTo(1.20f).Within(Tolerance));
            Step(0.25f);
            Assert.That(_hero.Stats.GetStat(StatType.FocusGain, 1f), Is.EqualTo(1f));
            Assert.That(_hero.Focus.CurrentFocus, Is.EqualTo(20f));
        }

        [Test]
        public void T26BladeOilLocksMovementGatesTheWeaponAndReplacesItsExclusiveGroup()
        {
            SelectItem(ItemId.FlamescaleOil);
            int count = _hero.Inventory.Count(ItemId.FlamescaleOil);
            EquipBow();
            Press(Stage4Buttons.UseQuick);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.WrongWeapon));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Inventory.Count(ItemId.FlamescaleOil), Is.EqualTo(count));
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Press(Stage4Buttons.UseQuick);
            SetInput(axis: Vector2.right, sprint: true);
            const float anchor = 45875f / 65536f;
            AdvanceActionTo(anchor - 0.01f);
            Assert.That(_hero.Motor.LastSubmittedStep.PlanarDisplacement, Is.EqualTo(Vector3.zero));
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);
            AdvanceActionTo(anchor);
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);
            Assert.That(_hero.Inventory.Count(ItemId.FlamescaleOil), Is.EqualTo(count - 1));
            SetInput();
            Step(59.75f);
            AssertOilStrike(ItemId.Sword, DamageSchool.Heat, 1.20f);
            Step(0.25f);
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);

            Assert.That(_hero.StatusEffects.TryApply(UseModifier(ItemId.FlamescaleOil), ItemId.Sword), Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Press(Stage4Buttons.UseQuick);
            AdvanceActionTo(anchor);
            AssertOilStrike(ItemId.Greatsword, DamageSchool.Heat, 1.20f);
            Step(1f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            AssertOilStrike(ItemId.Sword, DamageSchool.Physical, 1f);
        }

        [Test]
        public void T27FoodCombinesSpeedSourcesAndDodgeReleasesTheUncommittedReservation()
        {
            Equip(EquipmentSlot.Legs, ItemId.Pants);
            Assert.That(_hero.WeightClass, Is.EqualTo(WeightClass.Normal));
            SetInput(axis: Vector2.right);
            WalkFrames(12);
            float baseSpeed = _hero.Movement.MeanDesiredVelocity.magnitude;
            Assert.That(baseSpeed, Is.GreaterThan(0f));
            SetStats(_hero, new StatModification(StatType.SlowDown, 30f, 0f, 0f));
            int count = _hero.Inventory.Count(ItemId.MushroomSoup);
            SetInput(Stage4Buttons.UseFood, axis: Vector2.right, sprint: true);
            Step();
            SetInput(axis: Vector2.right, sprint: true);
            WalkFrames(12);
            Assert.That(_hero.Movement.MeanDesiredVelocity.magnitude, Is.EqualTo(baseSpeed * 0.455f).Within(Tolerance));
            Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.False);
            var item = (UseItemAction)_hero.Actions.ActiveAction;
            Assert.That(item.GetStaminaRecoveryMultiplier(item.Elapsed), Is.EqualTo(0.50f));
            Assert.That(item.CanInterruptByAction(ActionTypeFlags.Dodge, 0f), Is.True);
            Assert.That(item.CanInterruptByAction(ActionTypeFlags.QuickDodge, 1f), Is.True);
            Assert.That(item.AllowsActionQueueing(133988f / 65536f - 0.101f), Is.False);
            Assert.That(item.AllowsActionQueueing(133988f / 65536f - 0.10f), Is.True);
            Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.True);
            SetInput(axis: Vector2.right);
            Step();
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<DodgeAction>());
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(count));
            Assert.That(_hero.Inventory.TryReserve(ItemId.MushroomSoup, 950, out var reservation), Is.True);
            _hero.Inventory.Release(in reservation);
            _hero.Actions.CancelCurrent(ActionCancelReason.Replaced);
            WalkFrames(15);
            Assert.That(_hero.Movement.MeanDesiredVelocity.magnitude, Is.EqualTo(baseSpeed * 0.70f).Within(Tolerance));
            SetStats(_hero);
            WalkFrames(15);
            Assert.That(_hero.Movement.MeanDesiredVelocity.magnitude, Is.EqualTo(baseSpeed).Within(Tolerance));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T27ForcedInterruptionClearsItemIntentWithoutRefundingCommittedFood(bool lethal)
        {
            int count = _hero.Inventory.Count(ItemId.MushroomSoup);
            Press(Stage4Buttons.UseFood);
            if (lethal)
            {
                AdvanceActionTo(70997f / 65536f);
            }

            SetInput(axis: Vector2.right, sprint: true);
            Step();
            if (lethal)
            {
                _hero.Health.ApplyDamage(_hero.Health.MaxHP);
            }
            else
            {
                ForceHit();
            }

            Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.False);
            Assert.That(_hero.Movement.HasFacingOverride, Is.False);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Kind,
                Is.EqualTo(lethal ? ActionRequestKind.Death : ActionRequestKind.HitReaction));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(count - (lethal ? 1 : 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T28BombQuickReleaseAndAutomaticThrowUseTheExactSpawnAnchors(bool hold)
        {
            MoveDummy(Vector3.back * 8f);
            SelectItem(ItemId.ConcussiveBomb);
            int bombs = _hero.Inventory.Count(ItemId.ConcussiveBomb);
            SetInput(Stage4Buttons.UseQuick);
            Step(0.001f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ItemStart));
            if (!hold)
            {
                SetInput();
                Step(0.001f);
            }

            const float start = 19f / 60f;
            float release = hold ? 1.25f : start;
            float spawn = 100487f / 65536f + (release - start);
            AdvanceActionTo(release - 0.001f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(hold ? Phase.ItemAim : Phase.ItemStart));
            AdvanceActionTo(release);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.ItemCommit));
            AdvanceActionTo(spawn - 0.001f);
            Assert.That(_projectiles.LaunchCount, Is.Zero);
            Assert.That(_hero.Inventory.Count(ItemId.ConcussiveBomb), Is.EqualTo(bombs));
            AdvanceActionTo(spawn);
            Assert.That(_projectiles.LaunchCount, Is.EqualTo(1));
            ProjectileLaunch launch = _projectiles.LastLaunch;
            Assert.That(launch.InitialVelocity.magnitude, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(launch.InitialVelocity.y, Is.EqualTo(launch.InitialVelocity.z).Within(Tolerance));
            Assert.That(launch.Gravity, Is.EqualTo(40f));
            Assert.That(launch.Radius, Is.EqualTo(0.12f));
            Assert.That(launch.Lifetime, Is.EqualTo(3f));
            Assert.That(launch.FrameOffset, Is.EqualTo(0.001f).Within(0.00001f));
            Assert.That(_hero.Inventory.Count(ItemId.ConcussiveBomb), Is.EqualTo(bombs - 1));
            Assert.That(_projectiles.Count(ProjectileKind.Bomb, true), Is.EqualTo(1));

            float elapsed = _hero.Actions.ActiveAction.Elapsed;
            _hero.TriggerHitstop(1.25f);
            Step(1f);
            Assert.That(_hero.Actions.ActiveAction.Elapsed, Is.EqualTo(elapsed));
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
            Assert.That(_projectiles.Count(ProjectileKind.Bomb), Is.Zero);
            Step();
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
        }

        [Test]
        public void T28BlastIncludesTheTwoMetreBoundaryAndObeysStaticSightInStableOrder()
        {
            Vector3 area = Vector3.forward * 6f;
            MoveDummy(area + Vector3.right * 2f);
            Character inside = AddEnemy(5, area + Vector3.back * 1.50f);
            Character outside = AddEnemy(3, area + Vector3.left * 2.001f);
            Character hidden = AddEnemy(4, area + Vector3.forward * 1.80f);
            BoxCollider wall = MakeWall(area + new Vector3(0f, 1f, 0.90f), new Vector3(1.1f, 2f, 0.10f));
            Assert.That(wall.isTrigger, Is.False);
            Step();
            Vector3 center = HurtboxAnchor(_dummy) - Vector3.right * 2f;
            var order = new List<int>();
            _dummy.Health.HealthChanged += (_, _) => order.Add(_dummy.StableId);
            inside.Health.HealthChanged += (_, _) => order.Add(inside.StableId);
            LaunchExpiryBlast(_hero, center, 801);
            Step(2.999f);
            Assert.That(_projectiles.ExplosionCount, Is.Zero);
            Step(0.0011f);
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
            Assert.That(_projectiles.Count(ProjectileKind.Bomb), Is.Zero);
            CollectionAssert.AreEqual(new[] { _dummy.StableId, inside.StableId }, order);
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(_dummy.Health.MaxHP - 25f).Within(Tolerance));
            Assert.That(inside.Health.CurrentHP, Is.EqualTo(inside.Health.MaxHP - 25f).Within(Tolerance));
            Assert.That(outside.Health.CurrentHP, Is.EqualTo(outside.Health.MaxHP));
            Assert.That(hidden.Health.CurrentHP, Is.EqualTo(hidden.Health.MaxHP));
            DamageRequest hit = _projectiles.LastImpact;
            Assert.That(hit.Target, Is.SameAs(inside));
            Assert.That(hit.TravelDirection, Is.EqualTo(Vector3.back));
            Assert.That(hit.School, Is.EqualTo(DamageSchool.Physical));
            Assert.That(hit.Delivery, Is.EqualTo(DamageDelivery.Explosion));
            Assert.That(hit.Flags, Is.EqualTo(DamageFlags.SpecialAttack));
            Assert.That(hit.PoiseDamage, Is.EqualTo(3f));
            Assert.That(hit.KickbackMulti, Is.EqualTo(1f));
            Assert.That(hit.Knockdown, Is.True);
            Assert.That(hit.Parryable || hit.BreaksBlock, Is.False);
            Step(1f);
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
        }

        [TestCase(false, 0.25f)]
        [TestCase(false, 0.08f)]
        [TestCase(true, 0f)]
        public void T28MuzzleContactAtStaticWallOrEnemyExplodesOnceBeforeTheSpawnPoint(bool enemy, float wallDepth)
        {
            if (enemy)
            {
                MoveDummy(Vector3.forward * 0.57f);
            }
            else
            {
                MoveDummy(Vector3.forward * 1.72f);
                MakeWall(new Vector3(0f, 1.35f, wallDepth), new Vector3(1.30f, 0.60f, 0.06f));
            }

            Step();
            SelectItem(ItemId.ConcussiveBomb);
            Press(Stage4Buttons.UseQuick);
            AdvanceActionTo(100487f / 65536f);
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
            Assert.That(_projectiles.Count(ProjectileKind.Bomb), Is.Zero);
            float offset = _projectiles.LastExplosionCenter.z - Origin.z;
            Assert.That(offset, Is.InRange(0f, 0.35f));
            if (!enemy)
            {
                Assert.That(offset, Is.EqualTo(wallDepth - 0.03f).Within(Tolerance));
            }

            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(_dummy.Health.MaxHP - (enemy ? 25f : 0f)).Within(Tolerance));
            Step();
            Assert.That(_projectiles.ExplosionCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T28BombDoesNotUseTheShieldOrParryButRespectsDodgeInvulnerability(bool invulnerable)
        {
            if (invulnerable)
            {
                Assert.That(_hero.Actions.TrySubmit(DodgeFor(_hero)), Is.True);
                for (int i = 0; i < 60 && !_hero.Actions.IsInvincible; i++)
                {
                    Step();
                }

                Assert.That(_hero.Actions.IsInvincible, Is.True);
            }
            else
            {
                HoldShield();
            }

            _hero.TriggerHitstop(5f);
            float hp = _hero.Health.CurrentHP;
            float stamina = _hero.Stamina.CurrentStamina;
            LaunchExpiryBlast(_dummy, HurtboxAnchor(_hero) + Vector3.forward * 0.80f, 803);
            Step(3f);
            Assert.That(_manager.Damage.LastResult.Result,
                Is.EqualTo(invulnerable ? DamageResult.Outcome.Invulnerable : DamageResult.Outcome.Hit));
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(hp - (invulnerable ? 0f : 25f)).Within(Tolerance));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(stamina));
            Assert.That(_manager.Damage.ProcessedCount, Is.EqualTo(1));
            Assert.That(_dummy.Health.CurrentHP, Is.EqualTo(_dummy.Health.MaxHP));
        }

        [Test]
        public void T28BombPoolSaturationLeavesTheArrowPartitionAndInventoryUntouched()
        {
            SelectItem(ItemId.ConcussiveBomb);
            int bombs = _hero.Inventory.Count(ItemId.ConcussiveBomb);
            var leases = new ProjectileLease[16];
            for (int i = 0; i < leases.Length; i++)
            {
                Assert.That(_projectiles.TryReserve(ProjectileKind.Bomb, _hero, _hero.LifeGeneration, (ulong)(100 + i), out leases[i]), Is.True);
            }

            Press(Stage4Buttons.UseQuick);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.PoolFull));
            Assert.That(_hero.Inventory.Count(ItemId.ConcussiveBomb), Is.EqualTo(bombs));
            for (int i = 0; i < 48; i++)
            {
                Assert.That(_projectiles.TryReserve(ProjectileKind.Arrow, _hero, _hero.LifeGeneration, (ulong)(200 + i), out _), Is.True);
            }

            Assert.That(_projectiles.HasCapacity(ProjectileKind.Arrow), Is.False);
            _projectiles.Release(in leases[0]);
            Press(Stage4Buttons.UseQuick);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<UseItemAction>());
            Assert.That(_projectiles.Count(ProjectileKind.Arrow), Is.EqualTo(48));
            _hero.Actions.CancelCurrent(ActionCancelReason.Teleport);
            Assert.That(_projectiles.Count(ProjectileKind.Bomb), Is.EqualTo(15));
            Assert.That(_hero.Inventory.Count(ItemId.ConcussiveBomb), Is.EqualTo(bombs));
            _hero.ResetCharacter();
            Assert.That(_projectiles.Count(ProjectileKind.Bomb) + _projectiles.Count(ProjectileKind.Arrow), Is.Zero);
        }

        private static Vector3 HurtboxAnchor(Character character) =>
            character.Motor.FootPosition + Vector3.up * (0.5f * character.Movement.Config.Height);

        private void LaunchExpiryBlast(Character owner, Vector3 center, ulong executionId)
        {
            Vector3 velocity = Vector3.right * 20f;
            var strike = new RpgStrikeSnapshot(ItemId.ConcussiveBomb, DamageSchool.Physical, DamageDelivery.Explosion,
                DamageFlags.SpecialAttack, 0f, 1f, 1f, 1f, 0f, 1f);
            var launch = new ProjectileLaunch(center - velocity * 3f + Vector3.up * 180f, velocity,
                0.12f, 3f, 40f, 0f, in strike, 25f, 3f, true);
            Assert.That(_projectiles.TryReserve(ProjectileKind.Bomb, owner, owner.LifeGeneration, executionId, out var bomb), Is.True);
            Assert.That(_projectiles.TryLaunch(in bomb, in launch), Is.True);
        }

        private BoxCollider MakeWall(Vector3 offset, Vector3 size)
        {
            GameObject block = Child("Stage 4 static occluder");
            block.layer = LayerMask.NameToLayer("WorldStatic");
            block.transform.position = Origin + offset;
            BoxCollider collider = block.AddComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        [Test]
        public void T29EqualFocusSurvivesReregistrationAndPickupWinsImmediately()
        {
            InteractableComponent current = MakeWhisper(20, Vector3.zero);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(current));
            InteractableComponent lower = MakeWhisper(10, Vector3.right * 0.50f);
            current.gameObject.SetActive(false);
            current.gameObject.SetActive(true);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(current));

            InteractableComponent[] pickups = MakePickupPool();
            Assert.That(_manager.World.TrySpawnPickup(ItemId.Wood, _hero.Motor.FootPosition + Vector3.back), Is.True);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(pickups[0]));
            Press(Stage4Buttons.Interact);
            _hero.Actions.CancelCurrent(ActionCancelReason.Teleport);
            SetInput(axis: Vector2.left, sprint: true);
            for (int i = 0; i < 32; i++)
            {
                Step(1f / 64f);
                Assert.That(_hero.Interaction.SprintSuppressed, Is.True);
                Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.False);
            }

            Step(1f / 64f);
            Assert.That(_hero.Interaction.SprintSuppressed, Is.False);
            Assert.That(_hero.Movement.SprintRequestedThisFrame, Is.True);
            Assert.That(_manager.World.CountPickups(), Is.EqualTo(1));
            Assert.That(lower.Activated, Is.False);
        }

        [Test]
        public void T29InteractionIgnoresItsOwnColliderButRejectsASeparateStaticOccluder()
        {
            InteractableComponent chest = MakeFixtureInteractable(20, InteractionKind.Chest, Vector3.forward);
            var box = chest.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(0.6f, 0.8f, 0.6f);
            box.center = Vector3.up * 0.35f;
            var shield = MakeWall(new Vector3(0f, 0.48f, 0.60f), new Vector3(0.32f, 0.83f, 0.02f));
            Step();
            Assert.That(_hero.Interaction.Current, Is.Null);
            shield.enabled = false;
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(chest));
        }

        [Test]
        public void T30ChestOpensOnceAndTransfersBothStacksOnTheSameExecution()
        {
            InteractableComponent chest = MakeFixtureInteractable(20, InteractionKind.Chest, Vector3.forward * 1.25f);
            int soup = _hero.Inventory.Count(ItemId.MushroomSoup);
            int arrows = _hero.Inventory.Count(ItemId.StandardArrow);
            uint version = chest.StateVersion;
            ulong execution = StartChest();
            AdvanceActionTo(InteractableComponent.ChestOpenEnter - 0.001f);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Closed));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup));
            AdvanceActionTo(InteractableComponent.ChestOpenEnter);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.OpenHasLoot));
            Assert.That(chest.StateVersion, Is.EqualTo(version + 1));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.InteractLoop));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(execution));
            AdvanceActionTo(InteractableComponent.ChestOpenEnter + InteractableComponent.ChestGrabEnter);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Empty));
            Assert.That(chest.StateVersion, Is.EqualTo(version + 2));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Phase, Is.EqualTo(Phase.InteractExit));
            Assert.That(_hero.Actions.ActiveExecutionId, Is.EqualTo(execution));
            Step(1f);
            for (int i = 0; i < 3; i++)
            {
                Press(Stage4Buttons.Interact);
                Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            }

            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup + 2));
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(arrows + 6));
        }

        [Test]
        public void T30FullChestKeepsAllItsLootAndRetryStartsWithGrab()
        {
            CharacterInventoryComponent bag = _hero.Inventory;
            int soup = bag.Count(ItemId.MushroomSoup);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.StandardArrow, 99 - bag.Count(ItemId.StandardArrow)) }), Is.True);
            FillEmptyBagSlots();
            InteractableComponent chest = MakeFixtureInteractable(20, InteractionKind.Chest, Vector3.forward);
            uint version = chest.StateVersion;
            StartChest();
            AdvanceActionTo(InteractableComponent.ChestOpenEnter + InteractableComponent.ChestGrabEnter);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.OpenHasLoot));
            Assert.That(chest.StateVersion, Is.EqualTo(version + 1));
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.InventoryFull));
            Assert.That(bag.Count(ItemId.MushroomSoup), Is.EqualTo(soup));
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(99));
            Step(1f);

            Assert.That(bag.RemoveAvailable(ItemId.Wood, 99), Is.EqualTo(99));
            StartChest();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.ChestGrab, Is.True);
            AdvanceActionTo(InteractableComponent.ChestGrabEnter);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Empty));
            Assert.That(chest.StateVersion, Is.EqualTo(version + 2));
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(105));
            Assert.That(bag.Count(ItemId.MushroomSoup), Is.EqualTo(soup + 2));
        }

        [Test]
        public void T30InterruptionBeforeOpenLeavesTheChestClosedAndOpenExitPreservesLoot()
        {
            InteractableComponent chest = MakeFixtureInteractable(20, InteractionKind.Chest, Vector3.forward);
            int soup = _hero.Inventory.Count(ItemId.MushroomSoup);
            int arrows = _hero.Inventory.Count(ItemId.StandardArrow);
            uint version = chest.StateVersion;
            StartChest();
            AdvanceActionTo(InteractableComponent.ChestOpenEnter - 0.001f);
            ForceHit();
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Closed));
            Assert.That(chest.StateVersion, Is.EqualTo(version));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup));
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(arrows));
            Step(0.50f);

            StartChest();
            AdvanceActionTo(InteractableComponent.ChestOpenEnter);
            Press(Stage4Buttons.Interact);
            var view = _hero.Actions.GetPresentationSnapshot().Rpg;
            Assert.That(view.Phase, Is.EqualTo(Phase.InteractExit));
            Assert.That(view.Duration, Is.EqualTo(InteractableComponent.ChestOpenExit));
            Step(0.50f);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.OpenHasLoot));
            Assert.That(_hero.Inventory.Count(ItemId.MushroomSoup), Is.EqualTo(soup));
        }

        [Test]
        public void T31WhisperRespawnPreservesChestDropResourceHpAndWorldClock()
        {
            InteractableComponent chest = MakeFixtureInteractable(20, InteractionKind.Chest, Vector3.forward);
            StartChest();
            AdvanceActionTo(InteractableComponent.ChestOpenEnter + InteractableComponent.ChestGrabEnter);
            Step(1f);
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Empty));
            InteractableComponent[] pickups = MakePickupPool();
            Stage4World world = _manager.World;
            Assert.That(world.TrySpawnPickup(ItemId.Wood, Origin + Vector3.left * 3f), Is.True);
            InteractableComponent ore = MakeFixtureInteractable(21, InteractionKind.ResourceNode, Vector3.right * 4f, FarmToolType.Pickaxe);
            var impact = new ResourceImpactRequest(ore, ore.Generation, _hero, _hero.LifeGeneration, 700, 0, 0f, ItemId.CopperPickaxe, 2f);
            Assert.That(world.TryQueueResourceImpact(in impact), Is.True);
            Step();
            Assert.That(ore.ResourceHp, Is.EqualTo(2f));

            InteractableComponent whisper = MakeWhisper(23, Vector3.back * 4f);
            MoveHero(Vector3.back * 4f);
            RegisterWhisper(whisper);
            int arrows = _hero.Inventory.Count(ItemId.StandardArrow);
            Vector3 pickupPosition = pickups[0].Anchor;
            double beforeDeath = world.InteractionClock;
            _hero.Health.ApplyDamage(_hero.Health.MaxHP);
            Step(2f);
            double beforeRespawn = world.InteractionClock;
            Assert.That(_hero.Interaction.TryRespawn(), Is.True);
            _manager.CommitQueuedPoseChanges();
            Assert.That(_hero.IsAlive, Is.True);
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(arrows));
            Assert.That(chest.Chest, Is.EqualTo(InteractableComponent.ChestState.Empty));
            Assert.That(pickups[0].PickupItem, Is.EqualTo(ItemId.Wood));
            Assert.That(pickups[0].Anchor, Is.EqualTo(pickupPosition));
            Assert.That(ore.ResourceHp, Is.EqualTo(2f));
            Assert.That(beforeRespawn, Is.EqualTo(beforeDeath + 2d));
            Assert.That(world.InteractionClock, Is.EqualTo(beforeRespawn));
        }

        [TestCase(FarmToolType.Axe, ItemId.CopperAxe, ItemId.Wood, 62259, 162747)]
        [TestCase(FarmToolType.Pickaxe, ItemId.CopperPickaxe, ItemId.CopperOre, 64443, 163840)]
        [TestCase(FarmToolType.Shovel, ItemId.CopperShovel, ItemId.ExcavatedLoot, 169301, 177020)]
        public void T32ToolsSpendOnceCutAtTheirOwnAnchorAndCreateOneDrop(FarmToolType kind, ItemId tool,
            ItemId drop, int anchorQ, int durationQ)
        {
            InteractableComponent[] slots = MakePickupPool();
            InteractableComponent node = MakeFixtureInteractable(21, InteractionKind.ResourceNode, Vector3.forward * 1.20f, kind);
            var model = _hero.GetComponentInChildren<CharacterModelComponent>();
            float stamina = _hero.Stamina.CurrentStamina;
            Step();
            Press(Stage4Buttons.Interact);
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(stamina - 5f).Within(Tolerance));
            Assert.That(_hero.Stamina.ActionFreeze, Is.EqualTo(0.50f - 0.002f).Within(Tolerance));
            Assert.That(model.GetView(tool).activeSelf, Is.True);
            Assert.That(model.GetView(tool).transform.parent.name, Is.EqualTo("ToolSocket"));
            Assert.That(model.GetView(ItemId.Sword).activeSelf || model.GetView(ItemId.WoodenShield).activeSelf, Is.False);
            float anchor = anchorQ / 65536f;
            AdvanceActionTo(anchor - 0.001f);
            Assert.That(node.ResourceHp, Is.EqualTo(4f));
            AdvanceActionTo(anchor);
            Assert.That(node.ResourceHp, Is.EqualTo(2f));
            Assert.That(_manager.World.CountPickups(), Is.Zero);
            AdvanceActionTo(durationQ / 65536f - 0.001f);
            Step(0.0011f);
            Assert.That(model.GetView(tool).activeSelf, Is.False);
            Assert.That(model.GetView(ItemId.Sword).activeSelf && model.GetView(ItemId.WoodenShield).activeSelf, Is.True);
            Press(Stage4Buttons.Interact);
            AdvanceActionTo(anchor);
            Assert.That(node.ResourceHp, Is.Zero);
            Assert.That(_manager.World.CountPickups(), Is.EqualTo(1));
            Assert.That(slots[0].PickupItem, Is.EqualTo(drop));
            Step(10f);
            Assert.That(_manager.World.CountPickups(), Is.EqualTo(1));
            Assert.That(_manager.World.ResourceCommitCount, Is.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T32ToolFallbackRemainsInTheBagAndVisualsRestoreWhenInterrupted(bool dies)
        {
            Assert.That(_hero.Equipment.TryUnequip(EquipmentSlot.ToolAxe), Is.True);
            var model = _hero.GetComponentInChildren<CharacterModelComponent>();
            InteractableComponent node = MakeFixtureInteractable(21, InteractionKind.ResourceNode, Vector3.forward, FarmToolType.Axe);
            Step();
            Press(Stage4Buttons.Interact);
            Assert.That(model.GetView(ItemId.CopperAxe).activeSelf, Is.True);
            Assert.That(_hero.Equipment.GetEquipped(EquipmentSlot.ToolAxe), Is.Null);
            Assert.That(_hero.Inventory.Count(ItemId.CopperAxe), Is.EqualTo(1));
            if (dies)
            {
                _hero.Health.ApplyDamage(_hero.Health.MaxHP);
            }
            else
            {
                ForceHit();
            }

            Assert.That(node.ResourceHp, Is.EqualTo(4f));
            Assert.That(model.GetView(ItemId.CopperAxe).activeSelf, Is.False);
            Assert.That(model.GetView(ItemId.Sword).activeSelf, Is.True);
            Assert.That(_hero.Inventory.Count(ItemId.CopperAxe), Is.EqualTo(1));
        }

        [Test]
        public void T32MissingToolReportsItsTypeWithoutStaminaOrDamage()
        {
            Assert.That(_hero.Equipment.TryUnequip(EquipmentSlot.ToolShovel), Is.True);
            Assert.That(_hero.Inventory.RemoveAvailable(ItemId.CopperShovel, 1), Is.EqualTo(1));
            InteractableComponent spot = MakeFixtureInteractable(21, InteractionKind.ResourceNode, Vector3.forward, FarmToolType.Shovel);
            float stamina = _hero.Stamina.CurrentStamina;
            Step();
            Press(Stage4Buttons.Interact);
            Assert.That(_hero.Actions.ActiveExecutionId, Is.Zero);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.ToolRequired));
            Assert.That(_hero.Actions.LastFeedback.Tool, Is.EqualTo(FarmToolType.Shovel));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(stamina));
            Assert.That(spot.ResourceHp, Is.EqualTo(4f));
        }

        [Test]
        public void T32MeleeUsesTheRawFractionOnceForTreeAndCannotDamageOreOrDigSpot()
        {
            MoveDummy(Vector3.forward * 9f);
            Vector3 point = Vector3.forward * 1.10f;
            InteractableComponent tree = MakeFixtureInteractable(21, InteractionKind.ResourceNode, point, FarmToolType.Axe);
            InteractableComponent ore = MakeFixtureInteractable(22, InteractionKind.ResourceNode, point, FarmToolType.Pickaxe);
            InteractableComponent spot = MakeFixtureInteractable(23, InteractionKind.ResourceNode, point, FarmToolType.Shovel);
            SetInput(attack: true);
            Step();
            AttackAction action = ActiveAttack();
            WeaponDefinition weapon = action.ActiveWeapon;
            Assert.That(weapon.TryGetEffectiveStrikeData(action.Command.Route, action.Command.ComboIndex, false, 0, out var move), Is.True);
            float raw = weapon.BaseDamage * (1f + move.MoveCompoundingMod);
            SetInput();
            WalkFrames(120);
            Assert.That(tree.ResourceHp, Is.EqualTo(4f - raw * (131f / 65536f)).Within(Tolerance));
            Assert.That(ore.ResourceHp, Is.EqualTo(4f));
            Assert.That(spot.ResourceHp, Is.EqualTo(4f));
            Assert.That(_manager.World.ResourceCommitCount, Is.EqualTo(1));
        }

        [Test]
        public void T32PickupFromBehindWaitsForHalfASecondAndRetainsItsSlotWhenFull()
        {
            InteractableComponent[] slots = MakePickupPool();
            FillEmptyBagSlots();
            Assert.That(_manager.World.TrySpawnPickup(ItemId.ExcavatedLoot, _hero.Motor.FootPosition + Vector3.back), Is.True);
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(slots[0]));
            Press(Stage4Buttons.Interact);
            AdvanceActionTo(0.499f);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.Not.EqualTo(Stage4Feedback.Reason.InventoryFull));
            AdvanceActionTo(0.50f);
            Assert.That(_hero.Actions.LastFeedback.Code, Is.EqualTo(Stage4Feedback.Reason.InventoryFull));
            Assert.That(_manager.World.CountPickups(), Is.EqualTo(1));
            Assert.That(_hero.Inventory.Count(ItemId.ExcavatedLoot), Is.Zero);
            Step(0.51f);
            Assert.That(_hero.Inventory.RemoveAvailable(ItemId.Wood, 99), Is.EqualTo(99));
            Press(Stage4Buttons.Interact);
            AdvanceActionTo(0.50f);
            Assert.That(_manager.World.CountPickups(), Is.Zero);
            Assert.That(_hero.Inventory.Count(ItemId.ExcavatedLoot), Is.EqualTo(1));
            Step(0.51f);
            Press(Stage4Buttons.Interact);
            Assert.That(_hero.Inventory.Count(ItemId.ExcavatedLoot), Is.EqualTo(1));
        }

        private ulong StartChest()
        {
            Step();
            Press(Stage4Buttons.Interact);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Interaction, Is.EqualTo(InteractionKind.Chest));
            return _hero.Actions.ActiveExecutionId;
        }

        private void FillEmptyBagSlots()
        {
            CharacterInventoryComponent bag = _hero.Inventory;
            int empty = 0;
            for (int i = 0; i < bag.Capacity; i++)
            {
                if (bag.GetSlot(i).Count == 0)
                {
                    empty++;
                }
            }

            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, empty * 99) }), Is.True);
        }

        private InteractableComponent MakeFixtureInteractable(int id, InteractionKind kind, Vector3 offset,
            FarmToolType tool = FarmToolType.NoTool)
        {
            GameObject node = Child("Stage 4 fixture " + id);
            node.SetActive(false);
            node.layer = LayerMask.NameToLayer("Stage4Interactable");
            node.transform.position = Origin + offset;
            var target = node.AddComponent<InteractableComponent>();
            var trigger = node.GetComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.up * 0.50f;
            trigger.radius = 0.55f;
            trigger.enabled = kind != InteractionKind.Pickup;
            using var fields = new SerializedObject(target);
            fields.FindProperty("_world").objectReferenceValue = _manager.World;
            fields.FindProperty("_stableId").intValue = id;
            fields.FindProperty("_kind").intValue = (int)kind;
            fields.FindProperty("_resourceTool").intValue = (int)tool;
            fields.FindProperty("_requiresLineOfSight").boolValue = true;
            fields.ApplyModifiedPropertiesWithoutUndo();
            node.SetActive(true);
            return target;
        }

        private InteractableComponent[] MakePickupPool()
        {
            var slots = new InteractableComponent[Stage4World.PickupCapacity];
            using var fields = new SerializedObject(_manager.World);
            SerializedProperty pickups = fields.FindProperty("_pickups");
            pickups.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = MakeFixtureInteractable(100 + i, InteractionKind.Pickup, Vector3.zero);
                pickups.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            }

            fields.ApplyModifiedPropertiesWithoutUndo();
            return slots;
        }

        [TestCase(false, false, false)]
        [TestCase(false, true, false)]
        [TestCase(true, false, false)]
        [TestCase(true, true, false)]
        [TestCase(true, false, true)]
        [TestCase(true, true, true)]
        public void T26FoodAndQuickInputsUseTheirOwnShortcutUnlessDpadBelongsToRunes(bool gamepad, bool quick, bool modifier)
        {
            SelectItem(ItemId.FocusVial);
            using var settings = new HardwareInputScope();
            InputDevice device = gamepad ? InputSystem.AddDevice<Gamepad>() : InputSystem.AddDevice<Keyboard>();
            try
            {
                Step();
                Stage4Buttons expected = quick ? Stage4Buttons.UseQuick : Stage4Buttons.UseFood;
                if (device is Gamepad pad)
                {
                    var state = new GamepadState().WithButton(quick ? GamepadButton.DpadUp : GamepadButton.DpadDown);
                    if (modifier)
                    {
                        state = state.WithButton(GamepadButton.Select);
                    }

                    InputSystem.QueueStateEvent(pad, state);
                }
                else
                {
                    InputSystem.QueueStateEvent((Keyboard)device, new KeyboardState(quick ? Key.G : Key.H));
                }

                InputSystem.Update();
                Step(0.001f);
                Stage4InputFrame input = _hero.Controller.CurrentInput.Stage4;
                if (modifier)
                {
                    Assert.That(input.Pressed & expected, Is.EqualTo((Stage4Buttons)0));
                    Assert.That(input.RuneSlot, Is.EqualTo(quick ? 2 : 3));
                    Assert.That(_hero.Actions.ActiveAction, Is.Not.TypeOf<UseItemAction>());
                }
                else
                {
                    Assert.That(input.Pressed & expected, Is.EqualTo(expected));
                    Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<UseItemAction>());
                    Assert.That(_hero.Actions.ActiveAction.Request.Stage4.Item, Is.EqualTo(quick ? ItemId.FocusVial : ItemId.MushroomSoup));
                }
            }
            finally
            {
                InputSystem.RemoveDevice(device);
            }
        }

        [UnityTest]
        public IEnumerator T29GeneratedWhiteboxStartsWithWhisperAndFindsBothExplorationStations()
        {
            _world.SetActive(false);
            var scene = EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Stage4_WhiteboxTest.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            AsyncOperation unload = null;
            CharacterSimulationManager simulation = null;
            try
            {
                yield return null;
                GameObject root = Array.Find(scene.GetRootGameObjects(), item => item.name == "Stage 4 Exploration");
                var world = root.GetComponentInChildren<Stage4World>();
                simulation = world.Simulation;
                AssertWhiteboxStations(world, root.GetComponentInChildren<Stage4WhiteboxStation>());
            }
            finally
            {
                if (simulation != null)
                {
                    simulation.enabled = false;
                }

                if (scene.IsValid() && scene.isLoaded)
                {
                    unload = SceneManager.UnloadSceneAsync(scene);
                }
            }

            yield return unload;
        }

        [Test]
        public void T32WorldImpactOrderAndDeduplicationUseTheLastPickupSlotOnce()
        {
            InteractableComponent[] pickups = MakePickupPool();
            Stage4World world = _manager.World;
            for (int i = 0; i < pickups.Length - 1; i++)
            {
                Assert.That(world.TrySpawnPickup(ItemId.Wood, Origin + Vector3.back * 3f), Is.True);
            }

            InteractableComponent tree = MakeFixtureInteractable(24, InteractionKind.ResourceNode, Vector3.forward, FarmToolType.Axe);
            InteractableComponent ore = MakeFixtureInteractable(25, InteractionKind.ResourceNode, Vector3.left * 2f, FarmToolType.Pickaxe);
            var a = new ResourceImpactRequest(tree, tree.Generation, _hero, _hero.LifeGeneration, 700, 0, 0f, ItemId.CopperAxe, 2f);
            var b = new ResourceImpactRequest(ore, ore.Generation, _hero, _hero.LifeGeneration, 700, 0, 0f, ItemId.CopperPickaxe, 2f);
            Assert.That(world.TryQueueResourceImpact(in a), Is.True);
            Assert.That(world.TryQueueResourceImpact(in b), Is.True);
            Step();
            Assert.That(world.TryQueueResourceImpact(in a), Is.False);
            Assert.That(world.TryQueueResourceImpact(in b), Is.False);
            Assert.That(tree.ResourceHp, Is.EqualTo(2f));
            Assert.That(ore.ResourceHp, Is.EqualTo(2f));

            var later = new ResourceImpactRequest(tree, tree.Generation, _hero, _hero.LifeGeneration, 701, 0, 0.01f, ItemId.CopperAxe, 2f);
            var first = new ResourceImpactRequest(ore, ore.Generation, _hero, _hero.LifeGeneration, 701, 0, 0f, ItemId.CopperPickaxe, 2f);
            Assert.That(world.TryQueueResourceImpact(in later), Is.True);
            Assert.That(world.TryQueueResourceImpact(in first), Is.True);
            Step();
            Assert.That(world.CountPickups(), Is.EqualTo(32));
            Assert.That(pickups[31].PickupItem, Is.EqualTo(ItemId.CopperOre));
            Assert.That(ore.ResourceHp, Is.Zero);
            Assert.That(tree.ResourceHp, Is.EqualTo(2f));
            Assert.That(world.PickupOverflowCount, Is.EqualTo(1));
        }

        [TestCase(ItemId.Sword, false, "DrinkPotionOneHand")]
        [TestCase(ItemId.Sword, true, "DrinkPotionOneHandTorch")]
        [TestCase(ItemId.Greatsword, false, "DrinkPotionGreatsword")]
        [TestCase(ItemId.ShortBow, false, "DrinkPotion")]
        public void T26VialUsesTheMatchingUpperItemClipWithoutTakingOverLocomotion(ItemId weapon, bool torch, string clip)
        {
            if (weapon == ItemId.Greatsword)
            {
                Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            }
            else if (weapon == ItemId.ShortBow)
            {
                EquipBow();
            }

            if (torch)
            {
                EquipTorch();
            }

            SelectItem(ItemId.FocusVial);
            SetInput(axis: Vector2.right);
            WalkFrames(12);
            SetInput(Stage4Buttons.UseQuick, axis: Vector2.right);
            Step();
            Animator animator = _hero.GetComponentInChildren<Animator>();
            animator.Update(0f);
            int layer = animator.GetLayerIndex("UpperItem");
            Assert.That(animator.GetLayerWeight(layer), Is.EqualTo(1f));
            Assert.That(animator.GetCurrentAnimatorStateInfo(layer).fullPathHash, Is.EqualTo(Animator.StringToHash("UpperItem.Stage4_" + clip)));
            Assert.That(_hero.Movement.MeanDesiredVelocity.sqrMagnitude, Is.GreaterThan(0f));
            _hero.Actions.CancelCurrent(ActionCancelReason.Replaced);
            SetInput();
            Step();
            Assert.That(animator.GetLayerWeight(layer), Is.Zero);
        }

        [TestCase(0.30f)]
        [TestCase(2.50f)]
        public void T33PhysicalEdgeProbeIncludesHeightEndpointsAtOneMetre(float height)
        {
            MoveTrainingTargetAside();
            FixtureEdge(height, 1f);
            Assert.That(_hero.Motor.TryGetWallDirection(out _), Is.False);
            Assert.That(_hero.Motor.TryFindClimbEdge(Vector3.forward, out ClimbPlan plan), Is.True);
            Assert.That(plan.TargetFoot.y - plan.StartFoot.y, Is.EqualTo(height).Within(Tolerance));
            Assert.That(plan.EdgeIndex, Is.EqualTo(height < 1f ? 0 : 2));
        }

        [Test]
        public void T33OverheadColliderCannotBeMistakenForTheEdgeTop()
        {
            MoveTrainingTargetAside();
            BoxCollider ledge = FixtureEdge(1f);
            Vector3 roof = ledge.bounds.center;
            roof.y = ledge.bounds.max.y + 0.90f;
            FixtureBox("Roof over the ledge", roof, new Vector3(2.4f, 0.18f, 2f), "WorldStatic");
            Physics.SyncTransforms();
            Assert.That(_hero.Motor.TryFindClimbEdge(Vector3.forward, out _), Is.False);
            SetInput(Stage4Buttons.Interact);
            Step();
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T33ShortHardwarePressImmediatelySelectsTheGreatswordEdge(bool gamepad)
        {
            MoveTrainingTargetAside();
            FixtureEdge(1.5f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            using var hardware = new HardwareInputScope();
            InputDevice device = gamepad ? InputSystem.AddDevice<Gamepad>() : InputSystem.AddDevice<Keyboard>();
            try
            {
                if (device is Gamepad pad)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North));
                }
                else
                {
                    InputSystem.QueueStateEvent((Keyboard)device, new KeyboardState(Key.E));
                }

                InputSystem.Update();
                Step(0.001f);
                RpgPresentationSnapshot view = _hero.Actions.GetPresentationSnapshot().Rpg;
                Assert.That(view.Phase, Is.EqualTo(Phase.Edge));
                Assert.That(view.EdgeIndex, Is.EqualTo(1));
                Assert.That(view.Duration, Is.EqualTo(96119f / 65536f));
                Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Climbing));
                AssertBaseClip("EdgeGreatsword1m");
            }
            finally
            {
                InputSystem.RemoveDevice(device);
            }
        }

        [TestCase(0.81f, true)]
        [TestCase(0.8105f, false)]
        public void T33AutomaticClimbStopsAtPointEightyOneAndManualStillWorks(float height, bool automatic)
        {
            MoveTrainingTargetAside();
            FixtureEdge(height);
            SetInput(axis: Vector2.up * 0.50f);
            Step(0.001f);
            Assert.That(_hero.Motor.Mode == LocomotionMode.Climbing, Is.EqualTo(automatic));
            if (!automatic)
            {
                SetInput(Stage4Buttons.Interact);
                Step(0.001f);
            }

            Assert.That(_hero.Actions.ActiveAction.Request.Priority, Is.EqualTo(automatic ? 11 : 27));
        }

        [Test]
        public void T33EdgeCrossesVerticalAnchorAndStartsQueuedDodgeOnlyAfterGrounding()
        {
            MoveTrainingTargetAside();
            BoxCollider ledge = FixtureEdge(1f);
            CharacterController capsule = _hero.GetComponent<CharacterController>();
            capsule.stepOffset = 0.13f;
            Vector3 start = _hero.Motor.FootPosition;
            StartEnvironmentClimb();
            Assert.That(capsule.stepOffset, Is.Zero);
            Step(0.30f);
            Assert.That(_hero.Motor.FootPosition.z, Is.EqualTo(start.z).Within(Tolerance));
            Step(0.21f);
            Assert.That(_hero.Motor.FootPosition.y, Is.EqualTo(ledge.bounds.max.y + capsule.skinWidth).Within(0.02f));
            Assert.That(_hero.Motor.FootPosition.z - start.z, Is.Positive);
            Step(0.21f);
            SetInput(dodge: true);
            Step();
            Assert.That(_hero.Actions.PendingRequest?.Kind, Is.EqualTo(ActionRequestKind.Dodge));
            SetInput();
            Step(0.80f);
            Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
            Assert.That(_hero.Motor.Supported, Is.True);
            Assert.That(_hero.Actions.ActiveAction, Is.Null);
            Assert.That(capsule.stepOffset, Is.EqualTo(0.13f));
            Step();
            Assert.That(_hero.Actions.ActiveAction.Request.Kind, Is.EqualTo(ActionRequestKind.Dodge));
        }

        [TestCase("surface")]
        [TestCase("blocked")]
        [TestCase("reset")]
        [TestCase("hit")]
        [TestCase("death")]
        public void T33EdgeInterruptionRestoresStepOffsetAndReleasesTheMotor(string cause)
        {
            MoveTrainingTargetAside();
            BoxCollider ledge = FixtureEdge(1f);
            CharacterController capsule = _hero.GetComponent<CharacterController>();
            capsule.stepOffset = 0.14f;
            Vector3 start = _hero.Motor.FootPosition;
            StartEnvironmentClimb();
            switch (cause)
            {
                case "surface":
                    ledge.enabled = false;
                    Step();
                    break;
                case "blocked":
                    FixtureBox("Ledge path cap", start + Vector3.up * (capsule.height + 0.14f),
                        new Vector3(1.2f, 0.08f, 0.45f), "WorldStatic");
                    Step(0.20f);
                    Assert.That(_hero.Motor.FootPosition.y - start.y, Is.LessThan(0.20f));
                    break;
                case "reset":
                    _hero.ResetCharacter();
                    break;
                case "hit":
                    ForceHit();
                    break;
                case "death":
                    _hero.Health.ApplyDamage(_hero.Health.CurrentHP);
                    break;
            }

            Assert.That(_hero.Motor.Mode, Is.Not.EqualTo(LocomotionMode.Climbing));
            Assert.That(_hero.Actions.ActiveAction, Is.Not.TypeOf<ClimbAction>());
            Assert.That(capsule.stepOffset, Is.EqualTo(0.14f));
        }

        [Test]
        public void T34BottomEntryClimbsAtTheHangDistanceAndExitsAtTheTop()
        {
            LadderComponent ladder = FixtureLadder(false);
            StartEnvironmentClimb();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.GetOnBottom));
            AssertBaseClip("LadderOnBottom");
            Step(28f / 60f);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.IdleRightFootDown));
            Assert.That(_hero.Motor.FootPosition.z - ladder.Bottom.z, Is.EqualTo(LadderComponent.DistanceFromLadder).Within(0.02f));
            Assert.That(((ClimbAction)_hero.Actions.ActiveAction).GetStaminaRecoveryMultiplier(0f), Is.Zero);
            SetInput(axis: Vector2.up, sprint: true);
            for (int i = 0; i < 100 && _hero.Actions.GetPresentationSnapshot().Rpg.Ladder != LadderState.GetOffTop; i++)
            {
                Step(0.10f);
            }

            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.GetOffTop));
            AssertBaseClip("LadderOffTop");
            Step(1.20f);
            Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, ladder.ExitTop), Is.LessThanOrEqualTo(0.02f));
        }

        [TestCase(false, LadderState.GetOnTopFromRight, "LadderOnTopRight")]
        [TestCase(true, LadderState.GetOnTopFromLeft, "LadderOnTopLeft")]
        public void T34TopEntriesAndSlideUseTheSevenMetreLadder(bool left, LadderState entry, string clip)
        {
            LadderComponent ladder = FixtureLadder(false);
            StandAtLadderTop(ladder, left);
            StartEnvironmentClimb();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(entry));
            AssertBaseClip(clip);
            Step(79f / 60f);
            float top = _hero.Motor.FootPosition.y;
            SetInput(axis: Vector2.down, sprint: true);
            Step(ClimbAction.SlideEntryTime * 0.50f);
            AssertBaseClip("LadderSlideEnter");
            Step(ClimbAction.SlideEntryTime * 0.50f);
            Assert.That(_hero.Motor.FootPosition.y, Is.EqualTo(top).Within(Tolerance));
            Step(1f);
            Assert.That(top - _hero.Motor.FootPosition.y, Is.EqualTo(5.10f).Within(0.02f));
            AssertBaseClip("LadderSlide");
            if (left)
            {
                Step(0.45f);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.GetOffBottom));
                AssertBaseClip("LadderOffBottom");
                Step(22f / 60f);
                Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
                Assert.That(Vector3.Distance(_hero.Motor.FootPosition, ladder.ExitBottom), Is.LessThanOrEqualTo(0.02f));
            }
            else
            {
                SetInput();
                Step(0.1f);
                AssertBaseClip("LadderSlideToIdleR");
                Step(40f / 60f);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.IdleRightFootDown));
                SetInput(axis: Vector2.down);
                Step(0.15f);
                AssertBaseClip("LadderSlowDown");
            }
        }

        [Test]
        public void T34LettingGoSavesTheLeftFootPhaseForTheNextUpCycle()
        {
            FixtureLadder(false);
            StartEnvironmentClimb();
            Step(28f / 60f);
            SetInput(axis: Vector2.up);
            for (int i = 0; i < 80 && _hero.Actions.GetPresentationSnapshot().Rpg.Progress < 0.50f; i++)
            {
                Step();
            }

            float phase = _hero.Actions.GetPresentationSnapshot().Rpg.Progress;
            Assert.That(phase, Is.InRange(0.50f, 0.65f));
            SetInput();
            Step();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder, Is.EqualTo(LadderState.IdleLeftFootDown));
            AssertBaseClip("LadderIdleL");
            float height = _hero.Motor.FootPosition.y;
            Step(0.5f);
            Assert.That(_hero.Motor.FootPosition.y, Is.EqualTo(height));
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Progress, Is.EqualTo(phase));
            SetInput(axis: Vector2.up);
            Step();
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Progress, Is.GreaterThan(phase));
            AssertBaseClip("LadderUp");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T35KickDeploysOnceAtTheAnchorWithoutMovingTheHero(bool kickable)
        {
            LadderComponent ladder = FixtureLadder(kickable);
            Vector3 bottom = _hero.Motor.FootPosition;
            Assert.That(ladder.TryPlan(_hero, false, out _), Is.EqualTo(!kickable));
            StandAtLadderTop(ladder, false);
            Vector3 start = _hero.Motor.FootPosition;
            StartEnvironmentClimb(sprint: true);
            Assert.That(_hero.Actions.GetPresentationSnapshot().Rpg.Ladder,
                Is.EqualTo(kickable ? LadderState.KickDown : LadderState.GetOnTopFromRight));
            Step(0.598f);
            Assert.That(ladder.DeploymentCount, Is.Zero);
            Step(0.002f);
            Assert.That(ladder.DeploymentCount, Is.EqualTo(kickable ? 1 : 0));
            Step(0.84f);
            Assert.That(ladder.DeploymentCount, Is.EqualTo(kickable ? 1 : 0));
            if (kickable)
            {
                Assert.That(ladder.IsDeployed, Is.True);
                Assert.That(Vector3.Distance(_hero.Motor.FootPosition, start), Is.LessThanOrEqualTo(0.02f));
                Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Grounded));
                _hero.Motor.Teleport(_hero.Motor.RootPositionAtFoot(bottom));
                Assert.That(ladder.TryPlan(_hero, false, out _), Is.True);
            }
        }

        [TestCase("hit")]
        [TestCase("teleport")]
        [TestCase("shatter")]
        public void T35ClimbAttachmentAndPendingMoveEndOnForcedInterruption(string cause)
        {
            LadderComponent ladder = FixtureLadder(false);
            CharacterController capsule = _hero.GetComponent<CharacterController>();
            capsule.stepOffset = 0.15f;
            Vector3 start = _hero.Motor.FootPosition;
            StartEnvironmentClimb();
            Step(28f / 60f);
            SetInput(axis: Vector2.up);
            Step(0.35f);
            ulong execution = _hero.Actions.ActiveExecutionId;
            ClimbPlan plan = _hero.Actions.ActiveAction.Request.Stage4.Climb;
            _hero.Motor.SubmitClimb(execution, in plan, Vector3.up, false);
            if (cause == "teleport")
            {
                _hero.Motor.Teleport(_hero.Motor.RootPositionAtFoot(start));
            }
            else if (cause == "hit")
            {
                ForceHit();
            }
            else
            {
                _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Frost, 50f, default);
                _hero.Health.ApplyDamage(_hero.Health.CurrentHP, true);
                Assert.That(_hero.Actions.GetPresentationSnapshot().Combat.LogicalDuration, Is.EqualTo(0.35f));
            }

            Assert.That(ladder.IsAttached(_hero, execution, plan.Version), Is.False);
            Assert.That(_hero.Motor.Mode, Is.Not.EqualTo(LocomotionMode.Climbing));
            Assert.That(capsule.stepOffset, Is.EqualTo(0.15f));
            Vector3 before = _hero.Motor.FootPosition;
            Step();
            Assert.That(_hero.Motor.FootPosition.y - before.y, Is.LessThanOrEqualTo(0.02f));
        }

        [Test]
        public void T36WorldAdvancesEveryTrackAndCombinesNestedPosesOnce()
        {
            var ping = FixturePlatform("Ping", Origin + new Vector3(8f, 1f, 0f), 1,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, Vector3.right * 4f });
            var loop = FixturePlatform("Loop", Origin + new Vector3(8f, 1f, 8f), 2, MovingPlatformComponent.TrackMode.AutomaticLooping,
                new[] { Vector3.zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 3f), new Vector3(0f, 0f, 3f), Vector3.zero });
            var parent = FixturePlatform("Parent yaw", Origin + new Vector3(-8f, 1f, -8f), 3,
                MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            var child = FixturePlatform("Child path", Vector3.forward * 2f, 4,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, Vector3.right * 4f }, parent);
            Stage4World world = _manager.World;
            world.UnregisterPlatform(parent);
            world.RegisterPlatform(parent);
            Vector3 pingStart = ping.transform.position;
            Vector3 loopStart = loop.transform.position;
            Vector3 point = child.transform.position + new Vector3(0.25f, 0.4f, 0.3f);
            world.AdvancePlatforms(1f);
            Quaternion yaw = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(Quaternion.Angle(parent.transform.rotation, yaw), Is.LessThanOrEqualTo(0.05f));
            PlatformMotionSample sample = child.Sample(point);
            Vector3 expected = parent.transform.position + yaw * new Vector3(2.25f, 0.4f, 2.3f);
            Assert.That(Vector3.Distance(point + sample.FootDelta, expected), Is.LessThanOrEqualTo(0.02f));
            Assert.That(sample.YawDelta, Is.EqualTo(90f).Within(0.05f));
            Assert.That(sample.Previous.position.z, Is.EqualTo(point.z - 0.3f).Within(Tolerance));
            world.AdvancePlatforms(1f);
            Assert.That(ping.transform.position - pingStart, Is.EqualTo(Vector3.right * 4f));
            Assert.That(loop.transform.position - loopStart, Is.EqualTo(Vector3.right * 4f));
            world.AdvancePlatforms(2f);
            Assert.That(ping.transform.position, Is.EqualTo(pingStart));
            world.AdvancePlatforms(4f);
            Assert.That(loop.transform.position, Is.EqualTo(loopStart));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void T37NestedRiderMaintainsRelativeFootAndYawWithOneMovePerStep(int fps)
        {
            var parent = FixturePlatform("Nested parent", Origin + Vector3.up, 1,
                MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            var child = FixturePlatform("Nested child", new Vector3(0f, 0.70f, 0.90f), 2,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, new Vector3(4f, 0.4f, 0f) }, parent);
            StandOnPlatform(child, new Vector3(0.4f, 0f, 0.2f));
            Vector3 relative = child.transform.InverseTransformPoint(_hero.Motor.FootPosition);
            float yaw = _hero.Rotation.YawDegrees;
            float stamina = _hero.Stamina.CurrentStamina;
            SetInput(sprint: true);
            for (int i = 0; i < fps; i++)
            {
                int moves = _hero.Motor.MoveWorldCount;
                Step(1f / fps);
                Assert.That(_hero.Motor.MoveWorldCount - moves, Is.EqualTo(1), $"frame {i}");
                Assert.That(_hero.Motor.LastOrdinaryDisplacement, Is.EqualTo(Vector3.zero));
                Assert.That(_hero.Motor.Supported, Is.True, $"frame {i}");
                float error = Vector3.Distance(child.transform.InverseTransformPoint(_hero.Motor.FootPosition), relative);
                Assert.That(error, Is.LessThanOrEqualTo(0.02f), $"frame {i}");
            }

            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw + 90f, _hero.Rotation.YawDegrees)), Is.LessThanOrEqualTo(0.05f));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(stamina));
        }

        [TestCase(0.10f)]
        [TestCase(0.00001f)]
        public void T37UnregisteredRotatorHandsOffTangentialVelocityExactlyOnce(float rawDt)
        {
            var rotor = FixturePlatform("Rotator", Origin + Vector3.up * 3f, 1,
                MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            StandOnPlatform(rotor, new Vector3(0.7f, 0f, 0.6f));
            Vector3 before = _hero.Motor.FootPosition;
            Step(rawDt);
            Vector3 expected = rawDt > 1e-5f ? rotor.Sample(before).FootDelta : Vector3.zero;
            rotor.gameObject.SetActive(false);
            Vector3 start = _hero.Motor.FootPosition;
            Step(rawDt);
            Vector3 first = Vector3.ProjectOnPlane(_hero.Motor.FootPosition - start, Vector3.up);
            Assert.That(Vector3.Distance(first, expected), Is.LessThanOrEqualTo(0.02f));
            start = _hero.Motor.FootPosition;
            Step(rawDt);
            Vector3 second = Vector3.ProjectOnPlane(_hero.Motor.FootPosition - start, Vector3.up);
            Assert.That(Vector3.Distance(second, expected), Is.LessThanOrEqualTo(0.02f));
            for (int i = 0; i < 20 && !_hero.Motor.Supported; i++)
            {
                Step(0.10f);
            }

            Assert.That(_hero.Motor.Supported, Is.True);
            Vector3 floor = _hero.Motor.FootPosition;
            Step(0.10f);
            Assert.That(Vector3.Distance(_hero.Motor.FootPosition, floor), Is.LessThanOrEqualTo(0.02f));
        }

        [Test]
        public void T37KnockupIncludesVerticalPlatformVelocityWithoutDoubleTravel()
        {
            var lift = FixturePlatform("Lift", Origin + Vector3.up, 1, MovingPlatformComponent.TrackMode.PingPong,
                new[] { Vector3.zero, new Vector3(0.8f, 2f, 0f) });
            StandOnPlatform(lift, Vector3.zero);
            Step(0.45f);
            const float dt = 0.05f;
            const float knockup = 3f;
            var reaction = new HitReactionRequest(Reaction.Knockdown, HitDirection.Front, Vector3.back,
                2, 0f, knockup, 0.7f, _dummy, 486, 0);
            _hero.Actions.ForceEnterHitReaction(in reaction);
            Vector3 start = _hero.Motor.FootPosition;
            int moves = _hero.Motor.MoveWorldCount;
            Step(dt);
            Vector3 carry = lift.Sample(start).FootDelta / dt;
            float gravity = _hero.Movement.Config.Gravity;
            Assert.That(_hero.Motor.MoveWorldCount - moves, Is.EqualTo(1));
            Assert.That(_hero.Motor.VerticalSpeed, Is.EqualTo(knockup - gravity * dt + carry.y).Within(Tolerance));
            Assert.That(_hero.Motor.FootPosition.y - start.y,
                Is.EqualTo((knockup + carry.y - gravity * dt * 0.5f) * dt).Within(0.02f));
            Assert.That(_hero.Motor.LastOrdinaryDisplacement, Is.EqualTo(Vector3.zero));
            start = _hero.Motor.FootPosition;
            Step(dt);
            Assert.That(_hero.Motor.FootPosition.x - start.x, Is.EqualTo(carry.x * dt).Within(0.02f));
            Assert.That(_hero.Motor.VerticalSpeed, Is.EqualTo(knockup - gravity * dt * 2f + carry.y).Within(Tolerance));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T37CombinedSweepClipsAgainstStaticWallOrCeilingWithOneMove(bool ceiling)
        {
            Vector3 travel = ceiling ? Vector3.up * 2f : Vector3.right * 4f;
            var platform = FixturePlatform("Obstructed platform", Origin + Vector3.up, 1,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, travel });
            StandOnPlatform(platform, Vector3.zero);
            Vector3 foot = _hero.Motor.FootPosition;
            CharacterController capsule = _hero.GetComponent<CharacterController>();
            BoxCollider obstacle = ceiling
                ? FixtureBox("Low ceiling", foot + Vector3.up * (capsule.height + 0.21f), new Vector3(6f, 0.20f, 6f), "WorldStatic")
                : FixtureBox("Side wall", foot + new Vector3(0.80f, 1f, 0f), new Vector3(0.16f, 2.2f, 5f), "WorldStatic");
            int count = _hero.Motor.MoveWorldCount;
            Step(0.50f);
            Vector3 actual = _hero.Motor.FootPosition;
            Assert.That(_hero.Motor.MoveWorldCount - count, Is.EqualTo(1));
            Assert.That(_hero.Motor.LastOrdinaryDisplacement, Is.EqualTo(Vector3.zero));
            if (ceiling)
            {
                Assert.That(actual.y + capsule.height, Is.LessThanOrEqualTo(obstacle.bounds.min.y + 0.02f));
            }
            else
            {
                Assert.That(actual.x + capsule.radius, Is.LessThanOrEqualTo(obstacle.bounds.min.x + 0.02f));
            }
        }

        [Test]
        public void T38PlatformBoundaryUsesWorldTimeWhileCharacterHitstopFreezesItsTimers()
        {
            var platform = FixturePlatform("Platform during hitstop", Origin + Vector3.up, 1,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, Vector3.right * 4f });
            StandOnPlatform(platform, Vector3.zero);
            _hero.Inventory.StartFoodCooldown();
            _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, 15f, default);
            _hero.TriggerHitstop(1f);
            float cooldown = _hero.Inventory.FoodCooldownRemaining;
            float status = _hero.StatusEffects.GetStatus(DamageBuildupType.Burn).SinceLastAdd;
            Vector3 before = platform.transform.position;
            int sync = _manager.SyncCount;
            Step(0.5f);
            Assert.That(platform.transform.position.x - before.x, Is.EqualTo(0.625f).Within(Tolerance));
            Assert.That(_manager.SyncCount - sync, Is.EqualTo(1));
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.EqualTo(cooldown));
            Assert.That(_hero.StatusEffects.GetStatus(DamageBuildupType.Burn).SinceLastAdd, Is.EqualTo(status));
            _manager.World.SetPaused(true);
            before = platform.transform.position;
            Step(0.5f);
            Assert.That(platform.transform.position, Is.EqualTo(before));
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.EqualTo(cooldown));
            _manager.World.SetPaused(false);
            _manager.World.SetPlatformsPaused(true);
            Step(0.6f);
            Assert.That(platform.transform.position, Is.EqualTo(before));
            Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.LessThan(cooldown));
        }

        [Test]
        public void T38FlushFreezeCancelsTheClimbStepAndResetPublishesCompleteSnapshotsInOrder()
        {
            MoveTrainingTargetAside();
            FixtureEdge(1f);
            Assert.That(_hero.Equipment.TryCycle(true, false), Is.True);
            CharacterController capsule = _hero.GetComponent<CharacterController>();
            capsule.stepOffset = 0.13f;
            StartEnvironmentClimb();
            _hero.StatusEffects.ApplyBuildup(DamageBuildupType.Frost, 49f, default);
            _hero.Inventory.StartFoodCooldown();
            Vector3 start = _hero.Motor.FootPosition;
            _hero.Movement.AddDisplacementThisFrame(Vector3.right);
            _hero.Rotation.RequestPlatformYawThisFrame(135f);
            QueueImpact(_dummy, _hero, DamageSchool.Cold, DamageDelivery.Melee, DamageFlags.None, 4f);
            Step(0.18f);
            Assert.That(_hero.StatusEffects.IsFrozen, Is.True);
            Assert.That(_hero.Motor.FootPosition, Is.EqualTo(start));
            Assert.That(_hero.Motor.LastSubmittedStep.ExtraDisplacement, Is.EqualTo(Vector3.zero));
            Assert.That(_hero.Rotation.YawDegrees, Is.Zero);
            Assert.That(_hero.Actions.ActiveAction, Is.Not.TypeOf<ClimbAction>());
            Assert.That(capsule.stepOffset, Is.EqualTo(0.13f));
            var events = new List<string>();
            _hero.Health.HealthChanged += (_, _) =>
            {
                Assert.That(_hero.Combat.Weapon, Is.SameAs(_hero.Equipment.Current.Right.Weapon));
                Assert.That(_hero.Inventory.FoodCooldownRemaining, Is.Zero);
                Record("HP", events);
            };
            _hero.Stamina.StaminaChanged += (_, _) => Record("SP", events);
            _hero.Focus.FocusChanged += (_, _) => Record("Focus", events);
            _hero.Combat.PoiseChanged += (_, _, _, _) => Record("Poise", events);
            _hero.Equipment.EquipmentChanged += _ => Record("Equipment", events);
            _hero.Inventory.InventoryChanged += () => Record("Inventory", events);
            _hero.StatusEffects.StatusChanged += snapshot => Record(snapshot.Type.ToString(), events);
            _hero.ResetCharacter();
            CollectionAssert.AreEqual(new[] { "HP", "SP", "Focus", "Poise", "Equipment", "Inventory", "Burn", "Frost", "Shock", "Infection" }, events);
            Assert.That(_hero.Equipment.Current.Right.Id, Is.EqualTo(ItemId.Greatsword));
        }

        private void MoveTrainingTargetAside()
        {
            _dummy.Motor.Teleport(_dummy.transform.position + Vector3.right * 9f);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void T41ManualDriveHasZeroAllocationAcrossSixLivePipelines(int fps)
        {
            const int warmup = 120;
            const int samples = 600;
            AllocationScenario scenario = PrepareAllocationScenario();
            float dt = 1f / fps;
            var managed = new long[samples];
            var frameCounter = new long[samples];
            var allocationEvents = new long[samples];
            const ProfilerRecorderOptions localThread = ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
            using var frameRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1,
                localThread | ProfilerRecorderOptions.Default);
            Assert.That(frameRecorder.Valid, Is.True);
            for (int frame = 0; frame < warmup; frame++)
            {
                scenario.Warmup(frame, dt);
            }

            scenario.BeginMeasurement();
            long managedProbe;
            using (var threadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 4096, localThread))
            {
                managedProbe = VerifyAllocationProbe(threadRecorder);
                for (int frame = 0; frame < samples; frame++)
                {
                    long profilerStart = frameRecorder.CurrentValue;
                    int eventsBefore = threadRecorder.Count;
                    long managedStart = GC.GetAllocatedBytesForCurrentThread();
                    scenario.Drive(frame, fps, dt);
                    managed[frame] = GC.GetAllocatedBytesForCurrentThread() - managedStart;
                    allocationEvents[frame] = threadRecorder.Count - eventsBefore;
                    frameCounter[frame] = frameRecorder.CurrentValue - profilerStart;
                }
            }

            (long managedPeak, long managedTotal, int firstManaged) = AllocationTotals(managed);
            (long profilerPeak, long profilerTotal, int firstProfiler) = AllocationTotals(frameCounter);
            (long eventPeak, long eventTotal, int firstEvent) = AllocationTotals(allocationEvents);
            TestContext.WriteLine($"T41 fps={fps} warmup={warmup} samples={samples} managedPeak={managedPeak} managedTotal={managedTotal} "
                + $"profilerPeak={profilerPeak} profilerTotal={profilerTotal} firstProfiler={firstProfiler} "
                + $"profilerEventPeak={eventPeak} profilerEventTotal={eventTotal} firstManaged={firstManaged} firstEvent={firstEvent} "
                + $"managedProbeBytes={managedProbe}");
            scenario.AssertCoverage(fps);
            Assert.That(firstManaged, Is.EqualTo(-1), $"首次主线程分配帧 {firstManaged}，峰值 {managedPeak} B");
            Assert.That(managedTotal, Is.Zero);
            Assert.That(firstProfiler, Is.EqualTo(-1), $"Profiler 帧计数首次增长于帧 {firstProfiler}，峰值 {profilerPeak} B");
            Assert.That(profilerTotal, Is.Zero);
            Assert.That(firstEvent, Is.EqualTo(-1), $"Profiler 首次主线程分配帧 {firstEvent}");
            Assert.That(eventTotal, Is.Zero);
        }

        private static long VerifyAllocationProbe(ProfilerRecorder recorder)
        {
            Assert.That(recorder.Valid, Is.True);
            int before = recorder.Count;
            long managedBefore = GC.GetAllocatedBytesForCurrentThread();
            GC.KeepAlive(new byte[256]);
            long managedDelta = GC.GetAllocatedBytesForCurrentThread() - managedBefore;
            Assert.That(recorder.Count, Is.GreaterThan(before), "Profiler 应记录采样前的主线程对照分配");
            return managedDelta;
        }

        private AllocationScenario PrepareAllocationScenario()
        {
            MoveDummy(Vector3.forward * 2f);
            EquipBow();
            Equip(EquipmentSlot.Ring0, ItemId.SolaceRing);
            Character supplies = AddAllocationHero(3, new Vector3(-8f, 0f, 0f));
            supplies.Health.ApplyDamage(35f);
            Assert.That(supplies.Inventory.SetQuickSlot(0, ItemId.ConcussiveBomb), Is.True);
            Assert.That(supplies.Inventory.SelectQuickSlot(0), Is.True);
            FixtureBox("Bomb muzzle stop", Origin + new Vector3(-8f, 1.35f, 0.36f), new Vector3(1f, 1f, 0.04f), "WorldStatic");
            Character whisperer = AddAllocationHero(4, Vector3.right * 8f);
            MakeWhisper(1, new Vector3(8f, 0f, 0.75f));
            Character rider = AddAllocationHero(5, new Vector3(8f, 0f, 8f));
            Character burning = AddEnemy(6, new Vector3(4f, 0f, -6f));
            Character cascade = AddEnemy(7, new Vector3(5f, 0f, -6f));
            Character gatherer = AddAllocationHero(8, new Vector3(-8f, 0f, -6f));
            MakeFixtureInteractable(2, InteractionKind.ResourceNode, new Vector3(-8f, 0f, -5.25f), FarmToolType.Axe);
            MakePickupPool();

            MovingPlatformComponent parent = FixturePlatform("Audit rotor", Origin + new Vector3(8f, 1f, 8f), 1,
                MovingPlatformComponent.TrackMode.AutomaticLooping360, Array.Empty<Vector3>());
            MovingPlatformComponent child = FixturePlatform("Audit moving child", new Vector3(0f, 0.65f, 0.90f), 2,
                MovingPlatformComponent.TrackMode.PingPong, new[] { Vector3.zero, new Vector3(2f, 0.35f, 0f) }, parent);
            Physics.SyncTransforms();
            Vector3 foot = child.transform.position + Vector3.up * (0.20f + rider.Movement.Config.SkinWidth) + Vector3.right * 0.25f;
            rider.Motor.Teleport(rider.Motor.RootPositionAtFoot(foot));
            Assert.That(rider.Motor.Supported, Is.True);
            return new AllocationScenario(_manager, child, _hero, _dummy, supplies, whisperer, rider, burning, cascade, gatherer);
        }

        private Character AddAllocationHero(int id, Vector3 offset)
        {
            Character hero = Spawn(Stage4Hero, Origin + offset, _world.GetComponentInChildren<CameraController>());
            SetActorId(hero, id);
            Assert.That(_manager.Register(hero), Is.True);
            Physics.SyncTransforms();
            Assert.That(hero.Motor.CalibrateOnFlatGround(), Is.True);
            return hero;
        }

        private static (long Peak, long Total, int First) AllocationTotals(long[] frames)
        {
            long peak = 0;
            long total = 0;
            int first = -1;
            for (int i = 0; i < frames.Length; i++)
            {
                peak = Math.Max(peak, frames[i]);
                total += frames[i];
                if (first < 0 && frames[i] != 0)
                {
                    first = i;
                }
            }

            return (peak, total, first);
        }

        private BoxCollider FixtureEdge(float height, float distance = 0.62f)
        {
            Vector3 foot = _hero.Motor.FootPosition;
            BoxCollider edge = FixtureBox("Ledge", foot + Vector3.forward * (distance + 1f),
                new Vector3(2.4f, height * 2f, 2f), "WorldStatic");
            Physics.SyncTransforms();
            return edge;
        }

        private BoxCollider FixtureBox(string name, Vector3 center, Vector3 size, string layer)
        {
            GameObject node = Child(name);
            node.layer = LayerMask.NameToLayer(layer);
            node.transform.position = center;
            BoxCollider box = node.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        private LadderComponent FixtureLadder(bool kickable)
        {
            MoveTrainingTargetAside();
            Vector3 foot = _hero.Motor.FootPosition;
            GameObject node = Child("Fixture ladder");
            node.SetActive(false);
            node.transform.position = foot - Vector3.forward * 0.47f;
            var ladder = node.AddComponent<LadderComponent>();
            BoxCollider body = FixtureBox("Ladder collision", node.transform.position + Vector3.up * 3.5f,
                new Vector3(0.8f, 7f, 0.18f), "Stage4Platform");
            body.transform.SetParent(node.transform, true);
            using var data = new SerializedObject(ladder);
            data.FindProperty("_world").objectReferenceValue = _manager.World;
            data.FindProperty("_stableId").intValue = 1;
            data.FindProperty("_canKickDown").boolValue = kickable;
            data.FindProperty("_deployment").objectReferenceValue = body.gameObject;
            data.ApplyModifiedPropertiesWithoutUndo();
            node.SetActive(true);
            float floor = foot.y - _hero.Movement.Config.SkinWidth;
            Vector3 deck = new Vector3(ladder.Top.x, floor + 3.5f, ladder.Top.z + 0.5f);
            var deckSize = new Vector3(1.6f, 7f, 1.7f);
            FixtureBox("Right deck", deck + Vector3.right * 1.28f, deckSize, "WorldStatic");
            FixtureBox("Left deck", deck + Vector3.left * 1.28f, deckSize, "WorldStatic");
            Physics.SyncTransforms();
            return ladder;
        }

        private void StandAtLadderTop(LadderComponent ladder, bool left)
        {
            Vector3 pose = ladder.Top + new Vector3(left ? -0.53f : 0.53f, 0f, 0.40f);
            _hero.Motor.Teleport(_hero.Motor.RootPositionAtFoot(pose));
            Assert.That(_hero.Motor.Supported, Is.True);
        }

        private void StartEnvironmentClimb(bool sprint = false)
        {
            SetInput(Stage4Buttons.Interact, sprint: sprint);
            Step(0.001f);
            Assert.That(_hero.Motor.Mode, Is.EqualTo(LocomotionMode.Climbing));
        }

        private void AssertBaseClip(string clip)
        {
            Animator animator = _hero.GetComponentInChildren<Animator>();
            animator.Update(0f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).fullPathHash,
                Is.EqualTo(Animator.StringToHash("Base Layer.Stage4_" + clip)), clip);
        }

        private MovingPlatformComponent FixturePlatform(string name, Vector3 position, int id, MovingPlatformComponent.TrackMode mode,
            Vector3[] points, MovingPlatformComponent parent = null)
        {
            GameObject node = Child(name);
            node.SetActive(false);
            if (parent != null)
            {
                node.transform.SetParent(parent.transform, false);
            }

            node.transform.localPosition = position;
            node.layer = LayerMask.NameToLayer("Stage4Platform");
            node.AddComponent<BoxCollider>().size = new Vector3(2.4f, 0.4f, 2.4f);
            var platform = node.AddComponent<MovingPlatformComponent>();
            using var data = new SerializedObject(platform);
            data.FindProperty("_world").objectReferenceValue = _manager.World;
            data.FindProperty("_parent").objectReferenceValue = parent;
            data.FindProperty("_stableId").intValue = id;
            data.FindProperty("_mode").intValue = (int)mode;
            SerializedProperty track = data.FindProperty("_points");
            track.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                track.GetArrayElementAtIndex(i).vector3Value = points[i];
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            node.SetActive(true);
            return platform;
        }

        private void StandOnPlatform(MovingPlatformComponent platform, Vector3 offset)
        {
            Physics.SyncTransforms();
            Vector3 foot = platform.transform.position + offset;
            foot.y = platform.GetComponent<BoxCollider>().bounds.max.y + _hero.Movement.Config.SkinWidth;
            _hero.Motor.Teleport(_hero.Motor.RootPositionAtFoot(foot));
            Assert.That(_hero.Motor.Supported, Is.True);
        }

        private static void AssertWhiteboxStations(Stage4World world, Stage4WhiteboxStation station)
        {
            world.Simulation.ManualDrive = true;
            world.Simulation.SimulateFrame(Dt);
            Character hero = world.Simulation.ActiveCharacters[0];
            Assert.That(hero.Interaction.Current?.Kind, Is.EqualTo(InteractionKind.Whisper));
            station.VisitFood();
            world.Simulation.SimulateFrame(Dt);
            Assert.That(hero.Interaction.Current?.Kind, Is.EqualTo(InteractionKind.Chest));
            station.VisitTools();
            world.Simulation.SimulateFrame(Dt);
            Assert.That(hero.Interaction.Current?.ResourceTool, Is.EqualTo(FarmToolType.Pickaxe));
            Assert.That(world.TrySpawnPickup(ItemId.CopperOre, hero.Motor.FootPosition + Vector3.back * 0.50f), Is.True);
            world.Simulation.SimulateFrame(Dt);
            Assert.That(hero.Interaction.Current?.Kind, Is.EqualTo(InteractionKind.Pickup));
            station.ToggleInfiniteArrows();
            Assert.That(hero.Inventory.InfiniteArrows, Is.True);
            station.ResetWorldFixture();
            Assert.That(world.CountPickups(), Is.Zero);
        }

        private void SelectItem(ItemId item)
        {
            Assert.That(_hero.Inventory.SetQuickSlot(0, item), Is.True);
            Assert.That(_hero.Inventory.SelectQuickSlot(0), Is.True);
        }

        private void WalkFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Step();
            }
        }

        private void AssertRecoverySlice(float seconds, float weighted)
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = typeof(CharacterStaminaComponent);
            Assert.That((float)type.GetField("_actionStepSeconds", fields).GetValue(_hero.Stamina), Is.EqualTo(seconds));
            Assert.That((float)type.GetField("_weightedRecoverySeconds", fields).GetValue(_hero.Stamina),
                Is.EqualTo(weighted).Within(1e-5f));
        }

        private Character AddEnemy(int id, Vector3 offset)
        {
            Character enemy = Spawn(Stage4Dummy, Origin + offset, null);
            SetActorId(enemy, id);
            Assert.That(_manager.Register(enemy), Is.True);
            return enemy;
        }

        private ModifierDefinition UseModifier(ItemId item) => _hero.Equipment.FindItem(item).Use.Modifier;

        private void AssertOilStrike(ItemId source, DamageSchool school, float additive)
        {
            RpgStrikeSnapshot strike = _hero.Combat.CaptureStrike(source, DamageDelivery.Melee, DamageSchool.Physical,
                DamageFlags.None, false, 0f);
            Assert.That(strike.School, Is.EqualTo(school));
            Assert.That(strike.AdditiveMultiplier, Is.EqualTo(additive).Within(Tolerance));
        }

        private void DriveFrames(int fps, int seconds)
        {
            for (int i = 0; i < fps * seconds; i++)
            {
                Step(1f / fps);
            }
        }

        private void QueueSwing(ulong executionId, Character first, Character second)
        {
            _hero.Combat.BeginAttack(executionId);
            DamageRequest a = MakeImpact(_hero, first, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f, executionId);
            DamageRequest b = MakeImpact(_hero, second, DamageSchool.Physical, DamageDelivery.Melee, DamageFlags.None, 14f, executionId);
            Assert.That(_hero.Combat.TryQueueHit(in a), Is.True);
            Assert.That(_hero.Combat.TryQueueHit(in a), Is.False);
            Assert.That(_hero.Combat.TryQueueHit(in b), Is.True);
        }

        private void QueueImpact(Character source, Character target, DamageSchool school, DamageDelivery delivery, DamageFlags flags, float damage)
        {
            DamageRequest request = MakeImpact(source, target, school, delivery, flags, damage, 10);
            bool queued = delivery is DamageDelivery.Periodic or DamageDelivery.Cascade
                ? _manager.Damage.EnqueueStatus(in request) : _manager.Damage.Enqueue(in request);
            Assert.That(queued, Is.True);
        }

        private static DamageRequest MakeImpact(Character source, Character target, DamageSchool school, DamageDelivery delivery,
            DamageFlags flags, float damage, ulong executionId)
        {
            RpgStrikeSnapshot strike = source.Combat.CaptureStrike(ItemId.Sword, delivery, school, flags, false, 10f);
            Vector3 start = source.Motor.FootPosition;
            Vector3 end = target.Motor.FootPosition;
            return new DamageRequest(source, target, source.LifeGeneration, target.LifeGeneration, executionId, 0, 0f,
                end - start, start, end, damage, 0f, 0f, 0f, 0f, true, false, false, 0f, false,
                delivery == DamageDelivery.Cascade ? DamageRequest.PayloadKind.StatusCascade : DamageRequest.PayloadKind.Primary, -1, strike);
        }

        private static void SetStats(Character actor, params StatModification[] modifiers)
        {
            Assert.That(actor.Stats.TrySetModifier(10000, 1, modifiers), Is.True);
            actor.Stats.RebuildIfDirty();
        }

        private static void SetActorId(Character actor, int id)
        {
            using var data = new SerializedObject(actor);
            data.FindProperty("_stableId").intValue = id;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static ActionRequest DodgeFor(Character actor)
        {
            DodgeVariant variant = actor.WeightClass == WeightClass.Fast ? DodgeVariant.QuickStep
                : actor.WeightClass == WeightClass.Heavy ? DodgeVariant.FatRoll : DodgeVariant.NormalRoll;
            return Dodge(variant);
        }

        private void ForceHit()
        {
            var reaction = new HitReactionRequest(Reaction.Light, HitDirection.Front, Vector3.back, 2, 0f, 0f, 0.25f, _dummy, 20, 0);
            _hero.Actions.ForceEnterHitReaction(in reaction);
        }

        private void AssertRuneImpact(int tracks, float expected)
        {
            Assert.That(_hero.Combat.HitCount, Is.EqualTo(tracks));
            DamageResult result = _manager.Damage.LastResult;
            Assert.That(result.School, Is.EqualTo(DamageSchool.Heat));
            Assert.That(result.Flags, Is.EqualTo(DamageFlags.SpecialAttack));
            Assert.That(result.Reaction.Kind, Is.EqualTo(Reaction.Knockdown));
            Assert.That(result.AmountTaken, Is.EqualTo(expected).Within(Tolerance));
        }

        private InteractableComponent MakeWhisper(int id, Vector3 offset)
        {
            GameObject node = Child("Whisper " + id);
            node.SetActive(false);
            node.layer = LayerMask.NameToLayer("Stage4Interactable");
            node.transform.position = Origin + offset;
            Transform spawn = Child("Safe Spawn " + id).transform;
            spawn.SetParent(node.transform, false);
            spawn.SetLocalPositionAndRotation(Vector3.forward * 0.75f, Quaternion.Euler(0f, 75f, 0f));
            var whisper = node.AddComponent<InteractableComponent>();
            var trigger = node.GetComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = InteractableComponent.WhisperRadius;
            using var data = new SerializedObject(whisper);
            data.FindProperty("_world").objectReferenceValue = _manager.World;
            data.FindProperty("_spawn").objectReferenceValue = spawn;
            data.FindProperty("_stableId").intValue = id;
            data.ApplyModifiedPropertiesWithoutUndo();
            node.SetActive(true);
            return whisper;
        }

        private GameObject BlockWhisper(InteractableComponent whisper)
        {
            Assert.That(whisper.TryGetSafeSpawnPose(_hero, out Pose spawn), Is.True);
            GameObject block = Child("Blocked Spawn");
            block.layer = LayerMask.NameToLayer("WorldStatic");
            block.transform.position = spawn.position + Vector3.up * 0.7f;
            block.AddComponent<BoxCollider>().size = Vector3.one;
            Physics.SyncTransforms();
            return block;
        }

        private void RegisterWhisper(InteractableComponent whisper)
        {
            Step();
            Assert.That(_hero.Interaction.Current, Is.SameAs(whisper));
            Press(Stage4Buttons.Interact);
            AdvanceActionTo(InteractableComponent.WhisperDuration - 0.001f);
            Step(0.00101f);
            Assert.That(_hero.Interaction.RegisteredWhisper, Is.SameAs(whisper));
        }

        private ulong StartReturn()
        {
            Press(Stage4Buttons.Rune2);
            Assert.That(_hero.Actions.ActiveAction, Is.TypeOf<CastRuneAction>());
            return _hero.Actions.ActiveExecutionId;
        }

        private void MoveHero(Vector3 offset)
        {
            _hero.Motor.Teleport(Origin + offset);
            Assert.That(_hero.Motor.CalibrateOnFlatGround(), Is.True);
            Physics.SyncTransforms();
        }

        private void AdvanceActionTo(float time)
        {
            for (int count = 0; count < 520; count++)
            {
                CharacterAction action = _hero.Actions.ActiveAction;
                Assert.That(action, Is.Not.Null);
                float remaining = time - action.Elapsed;
                if (remaining <= 1e-7f)
                {
                    return;
                }

                Step(_hero.LocalTimeScale == 0f ? Dt : Mathf.Min(remaining, Dt));
            }

            Assert.Fail($"动作时间未到 {time}。");
        }

        private AttackAction ActiveAttack()
        {
            var active = _hero.Actions.ActiveAction as AttackAction;
            Assert.That(active, Is.Not.Null);
            return active;
        }

        private static void SetRootOnlySweep(AttackDefinition definition)
        {
            int start = Mathf.RoundToInt(definition.FirstActiveTime / AttackDefinition.Q);
            const int travel = 8 * 65536;
            int end = start + 512;
            using var data = new SerializedObject(definition);
            data.FindProperty("_customTimeline").FindPropertyRelative("_last").intValue = end;
            var track = data.FindProperty("_tracks").GetArrayElementAtIndex(0);
            track.FindPropertyRelative("_usePresetWindow").boolValue = false;
            track.FindPropertyRelative("_start").floatValue = start * AttackDefinition.Q;
            track.FindPropertyRelative("_end").floatValue = end * AttackDefinition.Q;
            var poses = track.FindPropertyRelative("_poseKeys");
            poses.arraySize = 2;
            for (int index = 0; index < poses.arraySize; index++)
            {
                var pose = poses.GetArrayElementAtIndex(index);
                pose.FindPropertyRelative("_time").floatValue = (index == 0 ? start : end) * AttackDefinition.Q;
                pose.FindPropertyRelative("_position").vector3Value = Vector3.up;
                pose.FindPropertyRelative("_rotation").quaternionValue = Quaternion.identity;
            }

            var root = data.FindProperty("_logicRoot");
            root.arraySize = 3;
            SetRootKey(root.GetArrayElementAtIndex(0), 0, 0);
            SetRootKey(root.GetArrayElementAtIndex(1), start, 0);
            SetRootKey(root.GetArrayElementAtIndex(2), end, travel);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRootKey(SerializedProperty key, int time, int z)
        {
            key.FindPropertyRelative("_time").intValue = time;
            key.FindPropertyRelative("_x").intValue = 0;
            key.FindPropertyRelative("_y").intValue = 0;
            key.FindPropertyRelative("_z").intValue = z;
            key.FindPropertyRelative("_yaw").intValue = 0;
        }

        private void RaiseTorch()
        {
            SetInput(offhand: true);
            Step(0.001f);
            Step(0.21f);
            AdvanceActionTo(0.767f);
        }

        private void StartOffhand()
        {
            SetInput(Stage4Buttons.OffhandAttack);
            Step(0.001f);
            SetInput();
            Step(0.001f);
        }

        private void EquipTorch()
        {
            Press(Stage4Buttons.CycleLeft);
            Press(Stage4Buttons.CycleLeft);
            Assert.That(_hero.Equipment.Current.EffectiveLeft.Id, Is.EqualTo(ItemId.Torch));
        }

        private void EquipBow()
        {
            Press(Stage4Buttons.CycleRight);
            Press(Stage4Buttons.CycleRight);
            Assert.That(_hero.Equipment.Current.Right.Id, Is.EqualTo(ItemId.ShortBow));
        }

        private void MoveDummy(Vector3 offset)
        {
            _dummy.Motor.Teleport(Origin + offset);
            Assert.That(_dummy.Motor.CalibrateOnFlatGround(), Is.True);
            Physics.SyncTransforms();
        }

        private void ReplaceWithDoubleHurtboxDummy()
        {
            Object.DestroyImmediate(_dummy.gameObject);
            _dummy = Spawn(Stage4Dummy, Origin + Vector3.forward * 2f, null, true);
            Assert.That(_manager.Register(_dummy), Is.True);
            Assert.That(_dummy.Combat.Hurtboxes.Length, Is.EqualTo(2));
        }

        private void AssertShot(int count, float speed, float damage, float poise, int ammo)
        {
            Assert.That(_projectiles.LaunchCount, Is.EqualTo(count));
            ProjectileLaunch shot = _projectiles.LastLaunch;
            Assert.That(shot.InitialVelocity.magnitude, Is.EqualTo(speed).Within(Tolerance));
            Assert.That(shot.BaseDamage, Is.EqualTo(damage).Within(Tolerance));
            Assert.That(shot.PoiseDamage, Is.EqualTo(poise).Within(Tolerance));
            Assert.That(shot.Strike.FocusOnHitBase, Is.EqualTo(_hero.Equipment.Current.Right.Weapon.FocusGainOnHit));
            Assert.That(_hero.Inventory.Count(ItemId.StandardArrow), Is.EqualTo(ammo));
        }

        private void AssertHealthAndFocus(float health, float current, float focus)
        {
            Assert.That(_hero.Health.MaxHP, Is.EqualTo(health).Within(Tolerance));
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(current).Within(Tolerance));
            Assert.That(_hero.Stats.EffectiveMaxFocus, Is.EqualTo(focus).Within(Tolerance));
        }

        private void Record(string name, List<string> snapshots)
        {
            Assert.That(_hero.ResettingResources, Is.False);
            Assert.That(_hero.Health.CurrentHP, Is.EqualTo(_hero.Health.MaxHP));
            Assert.That(_hero.Stamina.CurrentStamina, Is.EqualTo(_hero.Stamina.MaxStamina));
            snapshots.Add(name);
        }

        private void EquipArmor(int slots)
        {
            if ((slots & 1) != 0)
            {
                Equip(EquipmentSlot.Head, ItemId.Helmet);
            }

            if ((slots & 2) != 0)
            {
                Equip(EquipmentSlot.Chest, ItemId.Armor);
            }

            if ((slots & 4) != 0)
            {
                Equip(EquipmentSlot.Legs, ItemId.Pants);
            }

            if ((slots & 8) != 0)
            {
                Equip(EquipmentSlot.Hands, ItemId.Gloves);
            }
        }

        private void Equip(EquipmentSlot slot, ItemId id)
        {
            Assert.That(_hero.Equipment.TryEquip(slot, id), Is.True, id.ToString());
        }

        private void AssertHiddenShield(ItemId weapon, CharacterModelComponent model)
        {
            Assert.That(_hero.Equipment.Current.Right.Id, Is.EqualTo(weapon));
            Assert.That(_hero.Equipment.Current.LeftIndex, Is.Zero);
            Assert.That(_hero.Equipment.Current.SelectedLeft.Id, Is.EqualTo(ItemId.WoodenShield));
            Assert.That(_hero.Equipment.Current.EffectiveLeft, Is.Null);
            Assert.That(model.GetView(ItemId.WoodenShield).activeSelf, Is.False);
            Assert.That(_hero.Combat.Shield, Is.Null);
            Assert.That(_hero.Combat.CaptureDefense().IsBlocking, Is.False);
            Assert.That(_hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Block, default, ActionTypeFlags.Block,
                ActionConfig.BlockPriority, Vector3.forward, 0d, 0)), Is.False);
            Assert.That(_hero.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Parry, default, ActionTypeFlags.Parry,
                ActionConfig.ParryPriority, Vector3.forward, 0d, 0)), Is.False);
        }

        private void HoldShield()
        {
            SetInput(offhand: true);
            for (int frame = 0; frame < 60 && !_hero.Combat.CaptureDefense().IsBlocking; frame++)
            {
                Step();
            }

            Assert.That(_hero.Combat.CaptureDefense().IsBlocking, Is.True);
        }

        private void Press(Stage4Buttons button, bool offhand = false)
        {
            SetInput(button, offhand);
            Step(0.001f);
            SetInput(offhand: offhand);
            Step(0.001f);
        }

        private void SetInput(Stage4Buttons buttons = 0, bool offhand = false, bool dodge = false, bool attack = false,
            Vector2 axis = default, bool sprint = false)
        {
            var movement = new Stage2InputSnapshot(axis, sprint, dodge, false, false, false, default, 0);
            var combat = new Stage3InputSnapshot(movement, attack, offhand, false);
            _input.InjectSnapshot(new Stage4InputSnapshot(combat, buttons, Vector3.forward));
        }

        private void Step(float dt = Dt) => _manager.SimulateFrame(dt);

        private static ActionRequest Dodge(DodgeVariant variant)
        {
            return new ActionRequest(ActionRequestKind.Dodge, variant, ActionTypeFlags.Dodge, ActionConfig.DodgePriority,
                Vector3.forward, 0d, 0);
        }

        private CameraController CreateCamera()
        {
            GameObject node = Child("相机");
            node.transform.SetPositionAndRotation(Origin + Vector3.up * 12f, Quaternion.Euler(75f, 0f, 0f));
            node.AddComponent<Camera>();
            return node.AddComponent<CameraController>();
        }

        private void MakeFloor(float skin)
        {
            GameObject floor = Child("地面");
            floor.layer = LayerMask.NameToLayer("WorldStatic");
            floor.transform.position = Origin + Vector3.down * (0.5f + skin);
            floor.AddComponent<BoxCollider>().size = new Vector3(30f, 1f, 30f);
        }

        private Character Spawn(string path, Vector3 position, CameraController camera, bool doubleHurtbox = false)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            GameObject inactive = Child("装配");
            inactive.SetActive(false);
            GameObject actor = Object.Instantiate(prefab, position, Quaternion.identity, inactive.transform);
            if (actor.TryGetComponent(out PlayerController player))
            {
                using var data = new SerializedObject(player);
                data.FindProperty("_camera").objectReferenceValue = camera;
                data.ApplyModifiedPropertiesWithoutUndo();
            }

            if (doubleHurtbox)
            {
                var body = actor.GetComponentInChildren<CharacterHurtboxComponent>(true);
                GameObject duplicate = Object.Instantiate(body.gameObject, body.transform.parent);
                using var part = new SerializedObject(duplicate.GetComponent<CharacterHurtboxComponent>());
                part.FindProperty("_partId").intValue = 1;
                part.ApplyModifiedPropertiesWithoutUndo();
            }

            inactive.SetActive(true);
            return actor.GetComponent<Character>();
        }

        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(_world.transform);
            return child;
        }

        private sealed class AllocationScenario
        {
            private readonly CharacterSimulationManager _simulation;

            private readonly MovingPlatformComponent _platform;

            private readonly Character _bow;

            private readonly Character _target;

            private readonly Character _supplies;

            private readonly Character _whisperer;

            private readonly Character _rider;

            private readonly Character _burning;

            private readonly Character _cascade;

            private readonly PlayerInputComponent _bowInput;

            private readonly PlayerInputComponent _supplyInput;

            private readonly PlayerInputComponent _whisperInput;

            private readonly PlayerInputComponent _gatheringInput;

            private int _dotCount;

            private int _carryCount;

            private int _leaveCount;

            private int _rallyCount;

            private int _decayCount;

            private int _redeemCount;

            private int _shatterCount;

            private int _queuedHits;

            private bool _hadArrowLease;

            private bool _returnedArrow;

            private uint _whispererGeneration;

            private readonly int _foodAtStart;

            private readonly int _bombsAtStart;

            private readonly float _targetHp;

            private readonly float _cascadeHp;

            internal AllocationScenario(CharacterSimulationManager simulation, MovingPlatformComponent platform,
                Character bow, Character target, Character supplies, Character whisperer, Character rider,
                Character burning, Character cascade, Character gatherer)
            {
                _simulation = simulation;
                _platform = platform;
                _bow = bow;
                _target = target;
                _supplies = supplies;
                _whisperer = whisperer;
                _rider = rider;
                _burning = burning;
                _cascade = cascade;
                _bowInput = bow.GetComponent<PlayerInputComponent>();
                _supplyInput = supplies.GetComponent<PlayerInputComponent>();
                _whisperInput = whisperer.GetComponent<PlayerInputComponent>();
                _gatheringInput = gatherer.GetComponent<PlayerInputComponent>();
                _foodAtStart = supplies.Inventory.Count(ItemId.MushroomSoup);
                _bombsAtStart = supplies.Inventory.Count(ItemId.ConcussiveBomb);
                _targetHp = target.Health.CurrentHP;
                _cascadeHp = cascade.Health.CurrentHP;
            }

            internal void Warmup(int frame, float dt)
            {
                if (frame == 0)
                {
                    Feed(_bowInput, attack: true);
                    Queue(_supplies, _burning, DamageSchool.Heat, 45f, 501);
                    Queue(_target, _whisperer, DamageSchool.Cold, 72f, 502);
                }
                else if (frame == 1)
                {
                    Feed(_bowInput);
                    _bow.Actions.CancelCurrent(ActionCancelReason.Teleport);
                }
                else if (frame == 4)
                {
                    Queue(_supplies, _burning, DamageSchool.Electric, 4f, 503);
                }

                _simulation.SimulateFrame(dt);
            }

            internal void BeginMeasurement()
            {
                _bow.ResetCharacter();
                _target.ResetCharacter();
                _supplies.ResetCharacter();
                _whisperer.ResetCharacter();
                _burning.ResetCharacter();
                _cascade.ResetCharacter();
                _supplies.Health.ApplyDamage(35f);
                _whispererGeneration = _whisperer.LifeGeneration;
                _queuedHits = 0;
            }

            internal void Drive(int frame, int fps, float dt)
            {
                bool first = frame == 0;
                Feed(_bowInput, attack: frame == Frame(3.58f, fps));
                Stage4Buttons supply = first ? Stage4Buttons.UseFood : frame == Frame(2.10f, fps) ? Stage4Buttons.UseQuick : 0;
                Feed(_supplyInput, supply);
                Feed(_whisperInput, first ? Stage4Buttons.Interact : 0);
                Feed(_gatheringInput, first || frame == Frame(2.56f, fps) ? Stage4Buttons.Interact : 0);
                QueueScheduledImpacts(frame, fps);
                if (frame == Frame(2.60f, fps))
                {
                    var launch = new HitReactionRequest(Reaction.Knockdown, HitDirection.Front, Vector3.back,
                        2, 0f, 5f, 0.70f, _target, 606, 0);
                    _rider.Actions.ForceEnterHitReaction(in launch);
                }

                if (!_whisperer.IsAlive)
                {
                    _whisperer.Interaction.TryRespawn();
                }

                Vector3 foot = _rider.Motor.FootPosition;
                bool onPlatform = _rider.Motor.Supported;
                float rally = _bow.Health.RallyAmount;
                float hp = _bow.Health.CurrentHP;
                bool shatter = _whisperer.Health.FrozenShatter;
                _simulation.SimulateFrame(dt);
                ObserveDamage(rally, hp, shatter);
                ObservePlatform(foot, onPlatform);
                int arrows = _simulation.World.Projectiles.Count(ProjectileKind.Arrow);
                _hadArrowLease |= arrows > 0;
                _returnedArrow |= _hadArrowLease && arrows == 0;
            }

            internal void AssertCoverage(int fps)
            {
                Stage4World world = _simulation.World;
                ProjectileSystem projectiles = world.Projectiles;
                int hit = projectiles.LastImpact.Target == _target && _target.Health.CurrentHP < _targetHp ? 1 : 0;
                int food = _foodAtStart - _supplies.Inventory.Count(ItemId.MushroomSoup);
                int bomb = _bombsAtStart - _supplies.Inventory.Count(ItemId.ConcussiveBomb);
                int whisper = _whisperer.Interaction.RegisteredWhisper != null ? 1 : 0;
                int cascade = _cascade.Health.CurrentHP < _cascadeHp ? 1 : 0;
                uint respawn = _whisperer.LifeGeneration - _whispererGeneration;
                int hitKeyOverflow = 0;
                foreach (Character actor in _simulation.ActiveCharacters)
                {
                    hitKeyOverflow += actor.Combat.HitKeyOverflowCount;
                }

                TestContext.WriteLine($"T41 coverage fps={fps} hit={hit} recycledArrow={_returnedArrow} food={food} bomb={bomb} "
                    + $"explosion={projectiles.ExplosionCount} whisper={whisper} resource={world.ResourceCommitCount} pickup={world.CountPickups()} "
                    + $"carry={_carryCount} leave={_leaveCount} dot={_dotCount} cascade={cascade} rally={_rallyCount} decay={_decayCount} "
                    + $"redeem={_redeemCount} shatter={_shatterCount} respawn={respawn} queuedHits={_queuedHits}");
                int[] overflows =
                {
                    projectiles.ArrowOverflowCount, projectiles.BombOverflowCount, projectiles.QueryOverflowCount,
                    world.InteractionOverflowCount, world.ResourceOverflowCount, world.PickupOverflowCount, world.PlatformOverflowCount,
                    _simulation.Damage.AbortCount, hitKeyOverflow
                };
                TestContext.WriteLine($"T41 overflows fps={fps} arrow/bomb/projectileQuery/interaction/resource/pickup/platform/damage/hitKey={string.Join("/", overflows)}");
                Assert.That(overflows, Is.All.EqualTo(0));
                Assert.That(hit, Is.Positive, "短弓命中");
                Assert.That(_returnedArrow, Is.True, "实弹回收");
                Assert.That(food, Is.Positive, "食物锚点");
                Assert.That(bomb, Is.Positive, "炸弹锚点");
                Assert.That(projectiles.ExplosionCount, Is.Positive, "炸弹爆炸");
                Assert.That(whisper, Is.Positive, "低语登记");
                Assert.That(world.ResourceCommitCount, Is.EqualTo(2), "采集提交");
                Assert.That(world.CountPickups(), Is.EqualTo(1), "掉落池");
                Assert.That(_carryCount, Is.Positive, "嵌套平台跟随");
                Assert.That(_leaveCount, Is.Positive, "继承速度离台");
                Assert.That(_dotCount, Is.Positive, "灼烧脉冲");
                Assert.That(cascade, Is.Positive, "灼烧引爆级联");
                Assert.That(_rallyCount, Is.Positive, "虚血入账");
                Assert.That(_decayCount, Is.Positive, "虚血衰减");
                Assert.That(_redeemCount, Is.Positive, "箭命中兑现虚血");
                Assert.That(_shatterCount, Is.EqualTo(1), "冻结碎裂");
                Assert.That(respawn, Is.EqualTo(1), "低语复活复用角色");
                Assert.That(_queuedHits, Is.EqualTo(5), "命中键记录");
            }

            private void QueueScheduledImpacts(int frame, int fps)
            {
                if (frame == 0)
                {
                    Queue(_target, _bow, DamageSchool.Physical, 30f, 601);
                    Queue(_supplies, _burning, DamageSchool.Heat, 45f, 602);
                }

                if (frame == Frame(1.65f, fps))
                {
                    Queue(_supplies, _burning, DamageSchool.Electric, 4f, 603);
                }

                if (frame == Frame(2.15f, fps))
                {
                    Queue(_target, _whisperer, DamageSchool.Cold, 72f, 604);
                }

                if (frame == Frame(2.31f, fps))
                {
                    Queue(_target, _whisperer, DamageSchool.Physical, 120f, 605);
                }
            }

            private void Queue(Character source, Character target, DamageSchool school, float damage, ulong execution)
            {
                source.Combat.BeginAttack(execution);
                DamageRequest request = MakeImpact(source, target, school, DamageDelivery.Melee, DamageFlags.None, damage, execution);
                _queuedHits += source.Combat.TryQueueHit(in request) ? 1 : 0;
            }

            private void ObserveDamage(float rally, float hp, bool wasShattered)
            {
                float amount = _bow.Health.RallyAmount;
                _rallyCount += rally == 0f && amount > 0f ? 1 : 0;
                _decayCount += _bow.Health.RallySteps > 240 && amount < rally && _bow.Health.CurrentHP == hp ? 1 : 0;
                _redeemCount += amount < rally && _bow.Health.CurrentHP > hp ? 1 : 0;
                _shatterCount += !wasShattered && _whisperer.Health.FrozenShatter ? 1 : 0;
                DamageResult result = _simulation.Damage.LastResult;
                _dotCount += _simulation.Damage.ProcessedCount > 0 && result.Target == _burning && result.HpSpent > 0f
                    && (result.Flags & DamageFlags.Continuous) != 0 ? 1 : 0;
            }

            private void ObservePlatform(Vector3 previousFoot, bool wasSupported)
            {
                PlatformMotionSample pose = _platform.Sample(previousFoot);
                Vector3 actual = _rider.Motor.FootPosition - previousFoot;
                if (wasSupported && pose.FootDelta.sqrMagnitude > 0f)
                {
                    _carryCount += _rider.Motor.Supported && (actual - pose.FootDelta).sqrMagnitude < 0.0004f ? 1 : 0;
                    _leaveCount += !_rider.Motor.Supported && _rider.Motor.VerticalSpeed > 0f
                        && Vector3.ProjectOnPlane(actual, Vector3.up).sqrMagnitude > 0f ? 1 : 0;
                }
            }

            private static int Frame(float seconds, int fps) => Mathf.CeilToInt(seconds * fps);

            private static void Feed(PlayerInputComponent input, Stage4Buttons buttons = 0, bool attack = false)
            {
                var move = new Stage2InputSnapshot(Vector2.zero, false, false, false, false, false, default, 0);
                var combat = new Stage3InputSnapshot(move, attack, false, false);
                input.InjectSnapshot(new Stage4InputSnapshot(combat, buttons, Vector3.forward));
            }
        }

        private sealed class HardwareInputScope : IDisposable
        {
            private readonly InputSettings _previous = InputSystem.settings;

            private readonly InputSettings _settings;

            internal HardwareInputScope()
            {
                _settings = Object.Instantiate(_previous);
                _settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings = _settings;
            }

            public void Dispose()
            {
                InputSystem.settings = _previous;
                Object.DestroyImmediate(_settings);
            }
        }

        private sealed class RecoveryProbeAction : CharacterAction, IStaminaRecoveryModifyingAction
        {
            internal const float Boundary = 2.025f;

            protected override float Duration => 5f;

            internal RecoveryProbeAction(Character owner) : base(owner)
            {
            }

            public float GetStaminaRecoveryMultiplier(float actionTime) => actionTime < Boundary ? 0.50f : 1f;

            internal override float NextRecoveryBoundary(float time, float end) =>
                time < Boundary && Boundary < end ? Boundary : end;

            protected override void OnStart(in ActionRequest request) => Owner.Movement.ClearAutonomousMotion();

            protected override void Tick(float simDt) => Owner.Movement.BlockMoveThisFrame();
        }
    }
}
#endif
