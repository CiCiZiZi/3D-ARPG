using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Characters.Movement.Actions;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.Editor;
using Game.Items;
using Game.UI;
using Game.World;
using Move = Game.Items.AttackDefinition.Move;
using Object = UnityEngine.Object;
using RuneKind = Game.Characters.Combat.RuneDefinition.RuneKind;

namespace Game.Tests.EditMode
{
    public sealed class Stage4RpgEditModeTests
    {
        private const float Tolerance = 0.001f;

        private static readonly Vector3 Origin = new Vector3(420f, 0f, 420f);

        private GameObject _world;

        private Stage4StatsConfig _conversionConfig;

        private ModifierDefinition _firstModifier;

        private ModifierDefinition _secondModifier;

        [TearDown]
        public void DisposeFixture()
        {
            Object.DestroyImmediate(_world);
            Object.DestroyImmediate(_conversionConfig);
            Object.DestroyImmediate(_firstModifier);
            Object.DestroyImmediate(_secondModifier);
        }

        [Test]
        public void T02StatUnitsAndParentsAreAppliedOnce()
        {
            CharacterStatsComponent stats = CreateHero().Stats;
            Assert.That(Enum.GetValues(typeof(StatType)).Length, Is.EqualTo(70));
            Assert.That(default(StatValue).Percentage, Is.Zero);
            Assert.That(default(StatValue).CompoundingPercentage, Is.Zero);
            Assert.That(default(StatValue).Final, Is.Zero);
            Assert.That(StatValue.Identity.Percentage, Is.EqualTo(1f));
            Assert.That(StatValue.Identity.CompoundingPercentage, Is.EqualTo(1f));
            Assert.That(StatValue.Identity.Add(default(StatModification)).CompoundingPercentage, Is.EqualTo(1f));

            Assert.That(stats.GetStat(StatType.FireDamageOverTime), Is.EqualTo(1f));
            Assert.That(stats.GetStat(StatType.FireDamageTaken), Is.EqualTo(1f));
            Assert.That(stats.GetStat(StatType.StaggerTaken), Is.EqualTo(1f));
            Assert.That(stats.GetStat(StatType.BuildupDealt), Is.EqualTo(1f));
            Assert.That(stats.GetStat(StatType.FireDamageTaken, 0.5f), Is.EqualTo(0.5f));
            var first = new StatModification(StatType.Healing, 20f, 0.20f, 0.20f);
            var second = new StatModification(StatType.Healing, 0f, -0.10f, -0.10f);
            var start = new StatValue(100f, 1f, 1f);
            Assert.That(start.Add(new StatValue(20f, 1.20f, 1.20f)).Add(second).Final, Is.EqualTo(142.56f).Within(Tolerance));
            Assert.That(stats.TrySetModifier(2, 1, new[] { second }), Is.True);
            Assert.That(stats.TrySetModifier(1, 1, new[] { first }), Is.True);
            Assert.That(stats.TrySetModifier(1, 2, new[]
            {
                new StatModification(StatType.DamageTaken, 0f, 0.10f, 0f),
                new StatModification(StatType.ElementalDamageTaken, 0f, 0.20f, 0f),
                new StatModification(StatType.FireDamageTaken, 0f, 0.30f, 0f),
                new StatModification(StatType.FocusGain, 0f, 0.50f, 0f)
            }), Is.True);

            Assert.That(stats.GetStat(StatType.Healing, 100f), Is.EqualTo(142.56f).Within(Tolerance));
            Assert.That(stats.GetStat(StatType.FireDamageTaken), Is.EqualTo(1.60f).Within(Tolerance));
            Assert.That(stats.GetStat(StatType.FocusGainOnHit, 10f), Is.EqualTo(10f));
            stats.MarkDirty();
            Assert.That(stats.GetStat(StatType.Healing, 100f), Is.EqualTo(142.56f).Within(Tolerance));
        }

        [Test]
        public void T03DirtyBatchAndScarletConversionCommitAtomically()
        {
            Character hero = CreateHero();
            CharacterStatsComponent stats = hero.Stats;
            int rebuilds = 0;
            stats.StatsChanged += () => rebuilds++;
            _conversionConfig = ConversionConfig();
            stats.SetConfig(_conversionConfig);
            Assert.That(stats.TrySetModifier(1, 3, new[] { new StatModification(StatType.MovementSpeed, 0f, 0.10f, 0f) }), Is.True);
            Assert.That(stats.IsDirty, Is.True);
            AssertResources(hero, 80f, 60f);
            AssertResources(hero, 80f, 60f);
            Assert.That(rebuilds, Is.EqualTo(1));
            Assert.That(stats.IsDirty, Is.False);

            Assert.That(hero.Equipment.TryEquip(EquipmentSlot.Ring0, ItemId.ScarletRing), Is.True);
            AssertResources(hero, 60f, 80f);
            Assert.That(stats.TrySetModifier(2, 1, ReadOnlyMemory<StatModification>.Empty, StatsConversionFlags.MaxHealth_MaxFocus), Is.True);
            AssertResources(hero, 60f, 80f);
            Assert.That(stats.TrySetModifier(3, 1, ReadOnlyMemory<StatModification>.Empty, StatsConversionFlags.None), Is.True);
            AssertResources(hero, 80f, 60f);
            Assert.That(stats.RemoveModifier(3, 1), Is.True);
            Assert.That(stats.RemoveModifier(2, 1), Is.True);
            AssertResources(hero, 60f, 80f);
            Assert.That(hero.Equipment.TryUnequip(EquipmentSlot.Ring0), Is.True);
            AssertResources(hero, 80f, 60f);
            Assert.That(rebuilds, Is.EqualTo(6));
        }

        [TestCase(59.5f, 0.35f, WeightClass.Fast, WeightClass.Normal, 1.10f, 1.20f)]
        [TestCase(102f, 0.60f, WeightClass.Normal, WeightClass.Heavy, 1f, 1f)]
        [TestCase(170f, 1.00f, WeightClass.Heavy, WeightClass.Encumbered, 0.90f, 0.80f)]
        public void T04ExactLoadBoundaryAndAdjacentFloats(float weight, float threshold, WeightClass below,
            WeightClass above, float speed, float recovery)
        {
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(CharacterEquipmentComponent.CalculateLoadRatio(weight, 170f)), Is.EqualTo(below));
            int bits = BitConverter.SingleToInt32Bits(threshold);
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(BitConverter.Int32BitsToSingle(bits - 1)), Is.EqualTo(below));
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(threshold), Is.EqualTo(below));
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(BitConverter.Int32BitsToSingle(bits + 1)), Is.EqualTo(above));
            var config = AssetDatabase.LoadAssetAtPath<ActionConfig>(Stage4AssetSetupMenu.ConfigFolder + "ActionConfig.asset");
            ActionConfig.WeightProfile profile = config.GetWeightProfile(below);
            Assert.That(profile.SpeedMultiplier, Is.EqualTo(speed));
            Assert.That(profile.RecoveryMultiplier, Is.EqualTo(recovery));
        }

        [Test]
        public void T04OverloadAndZeroCapacityReachTheLastWeightProfile()
        {
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(CharacterEquipmentComponent.CalculateLoadRatio(170.0001f, 170f)),
                Is.EqualTo(WeightClass.Encumbered));
            float ratio = CharacterEquipmentComponent.CalculateLoadRatio(0f, 0f);
            Assert.That(float.IsPositiveInfinity(ratio), Is.True);
            Assert.That(CharacterEquipmentComponent.ClassifyLoad(ratio), Is.EqualTo(WeightClass.Encumbered));
            var config = AssetDatabase.LoadAssetAtPath<ActionConfig>(Stage4AssetSetupMenu.ConfigFolder + "ActionConfig.asset");
            ActionConfig.WeightProfile profile = config.GetWeightProfile(WeightClass.Encumbered);
            Assert.That(profile.SpeedMultiplier, Is.EqualTo(0.85f));
            Assert.That(profile.RecoveryMultiplier, Is.EqualTo(0.60f));
        }

        [Test]
        public void T06SlotsValidateAndSwapAsOneLoadout()
        {
            Character hero = CreateHero();
            var equipment = hero.Equipment;
            Assert.That(Enum.GetValues(typeof(EquipmentSlot)).Length, Is.EqualTo(16));
            Assert.That(equipment.Current.EquippedWeight, Is.EqualTo(25f));
            Assert.That(equipment.TryEquip(EquipmentSlot.Head, ItemId.Sword), Is.False);
            Assert.That(equipment.TryEquip(EquipmentSlot.ToolPickaxe, ItemId.CopperAxe), Is.False);
            Assert.That(equipment.TryEquip((EquipmentSlot)4, ItemId.WoodenShield), Is.False);
            Assert.That(hero.Inventory.TryReserve(ItemId.Helmet, 1, out var helmet), Is.True);
            Assert.That(equipment.TryEquip(EquipmentSlot.Head, ItemId.Helmet), Is.False);
            Assert.That(hero.Inventory.Commit(helmet), Is.True);
            Assert.That(equipment.TryEquip(EquipmentSlot.Head, ItemId.Helmet), Is.False);

            Assert.That(equipment.TryEquip(EquipmentSlot.Ring0, ItemId.ScarletRing), Is.True);
            Assert.That(equipment.TryEquip(EquipmentSlot.Ring1, ItemId.ScarletRing), Is.True);
            Assert.That(equipment.GetEquipped(EquipmentSlot.Ring0), Is.Null);
            Assert.That(equipment.GetEquipped(EquipmentSlot.Ring1).Id, Is.EqualTo(ItemId.ScarletRing));
            Assert.That(hero.Inventory.Count(ItemId.ScarletRing), Is.Zero);
            Assert.That(equipment.TryEquip(EquipmentSlot.RightHand2, ItemId.Greatsword), Is.True);
            Assert.That(equipment.GetEquipped(EquipmentSlot.RightHand2).Id, Is.EqualTo(ItemId.Greatsword));
            Assert.That(equipment.GetEquipped(EquipmentSlot.RightHand1).Id, Is.EqualTo(ItemId.ShortBow));

            int publishes = 0;
            equipment.EquipmentChanged += _ => publishes++;
            uint version = equipment.Current.Version;
            Assert.That(equipment.TryCycle(true, true), Is.True);
            Assert.That(publishes, Is.EqualTo(1));
            Assert.That(equipment.Current.Version, Is.EqualTo(version + 1));
            Assert.That(equipment.Current.RightIndex, Is.EqualTo(1));
            Assert.That(equipment.Current.LeftIndex, Is.EqualTo(1));
            Assert.That(equipment.Current.EquippedWeight, Is.EqualTo(20f));
            Assert.That(equipment.Current.LeftHidden, Is.True);
            Assert.That(equipment.TryCycle(true, false), Is.True);
            Assert.That(equipment.Current.EquippedWeight, Is.EqualTo(45f));
            Assert.That(equipment.TryCycle(true, false), Is.True);
            Assert.That(equipment.Current.RightIndex, Is.Zero);
            Assert.That(equipment.Current.LeftIndex, Is.EqualTo(1));
            Assert.That(equipment.Current.EquippedWeight, Is.EqualTo(50f));
        }

        [Test]
        public void T06FullBagAndReservationsHaveAtomicBoundaries()
        {
            Character hero = CreateHero();
            CharacterInventoryComponent bag = hero.Inventory;
            Assert.That(bag.Capacity, Is.EqualTo(24));
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.StandardArrow, 80) }), Is.True);
            Assert.That(bag.GetSlot(12).Count, Is.EqualTo(99));
            Assert.That(bag.GetSlot(13).Count, Is.EqualTo(5));
            Assert.That(bag.TryReserve(ItemId.StandardArrow, 42, out var first), Is.True);
            Assert.That(bag.TryReserve(ItemId.StandardArrow, 43, out var second), Is.True);
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(104));
            bag.Release(first);
            bag.Release(first);
            Assert.That(bag.Commit(first), Is.False);
            Assert.That(bag.Commit(second), Is.True);
            Assert.That(bag.Commit(second), Is.False);
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(103));
            Assert.That(bag.TryReserve(ItemId.StandardArrow, 44, out var stale), Is.True);
            hero.ResetCharacter();
            Assert.That(bag.Commit(stale), Is.False);
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(103));
            Assert.That(bag.SetFoodSlot(ItemId.Jerky), Is.True);
            Assert.That(bag.SetQuickSlot(2, ItemId.Jerky), Is.False);
            Assert.That(bag.SetQuickSlot(2, ItemId.FocusVial), Is.True);
            Assert.That(bag.SelectQuickSlot(2), Is.True);
            Assert.That(bag.FoodSlot, Is.EqualTo(ItemId.Jerky));
            Assert.That(bag.GetQuickSlot(bag.SelectedQuickIndex), Is.EqualTo(ItemId.FocusVial));
            Assert.That(hero.Motor.CalibrateOnFlatGround(), Is.True);
            AssertFullBag(hero);
        }

        [Test]
        public void T10GreatswordRowsAndBakedTracksMatchFrozenWindows()
        {
            var distinct = new HashSet<AttackDefinition>();
            int windups = 0;
            foreach (Stage4MeleeData.MoveSpec row in Stage4MeleeData.Greatsword)
            {
                AttackDefinition attack = AttackAsset(row.Key);
                Assert.That(distinct.Add(attack), Is.True, row.Key);
                Assert.That(attack.IsValid(), Is.True, row.Key);
                Assert.That(attack.Clip.name, Is.EqualTo(row.Key));
                Assert.That(attack.Duration, Is.EqualTo(row.Duration));
                Assert.That(attack.ActiveStart, Is.EqualTo(row.ActiveQ * AttackDefinition.Q));
                Assert.That(attack.RecoveryStart, Is.EqualTo(row.RecoveryQ * AttackDefinition.Q));
                Assert.That(attack.TrackCount, Is.EqualTo(row.Tracks.Length / 3), row.Key);
                AssertRootWitness(attack, row);
                if (row.WindupQ > 0)
                {
                    windups++;
                    string key = row.Key.Substring(0, row.Key.Length - "Windup".Length);
                    Assert.That(attack.Normal, Is.SameAs(AttackAsset(key)));
                    Assert.That(attack.Charge, Is.SameAs(AttackAsset(key + "Charge")));
                }

                for (int index = 0; index < attack.TrackCount; index++)
                {
                    Assert.That(attack.TryGetTrack(index, out var track), Is.True);
                    Assert.That(track.SubDamageId, Is.EqualTo(row.Tracks[index * 3]), row.Key);
                    Assert.That(track.Start, Is.EqualTo(row.TrackStart(index)), row.Key);
                    Assert.That(track.End, Is.EqualTo(row.TrackEnd(index)), row.Key);
                    Assert.That(track.PoseKeys.Length, Is.GreaterThan(1));
                }
            }

            Assert.That(distinct.Count, Is.EqualTo(27));
            Assert.That(windups, Is.EqualTo(8));
            var separate = AttackAsset("greatswordComboB3Charge");
            Assert.That(separate.ActiveStart, Is.EqualTo(56797 * AttackDefinition.Q));
            Assert.That(separate.RecoveryStart, Is.EqualTo(61166 * AttackDefinition.Q));
            Assert.That(separate.LastActiveTime, Is.EqualTo(51336 * AttackDefinition.Q));
            AssertGreatswordRoutes();
        }

        [Test]
        public void T10AllSeventyClipsAreBoundWithSpecifiedTimingLoopAndCleanRoot()
        {
            Assert.That(Stage4AnimationClips.Slots.Length, Is.GreaterThanOrEqualTo(70));
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.HeroPrefab);
            Animator animator = hero.GetComponentInChildren<Animator>(true);
            var attached = new HashSet<AnimationClip>(animator.runtimeAnimatorController.animationClips);
            float peak = 0f;
            foreach (Stage4AnimationClips.ClipSpec slot in Stage4AnimationClips.Slots.AsSpan(0, 70))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Stage4AnimationClips.Folder + slot.Key + ".anim");
                Assert.That(clip, Is.Not.Null, slot.Key);
                Assert.That(attached.Contains(clip), Is.True, slot.Key);
                Assert.That(clip.length, Is.EqualTo(slot.Duration).Within(1e-5f), slot.Key);
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(slot.Loop), slot.Key);
                float root = Stage4AnimationClips.RootXZPeak(clip);
                Assert.That(root, Is.LessThanOrEqualTo(0.05f), slot.Key);
                Assert.That(Stage4AnimationClips.RootYTwistPeak(clip), Is.LessThanOrEqualTo(0.1f), slot.Key);
                peak = Mathf.Max(peak, root);
                if (slot.Root == Stage4AnimationClips.RootRule.XYZ)
                {
                    var y = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(
                        Stage1HeroSetupMenu.RootBonePath, typeof(Transform), "m_LocalPosition.y"));
                    foreach (Keyframe keyframe in y.keys)
                    {
                        Assert.That(Mathf.Abs(keyframe.value), Is.LessThanOrEqualTo(0.001f), slot.Key);
                    }
                }
            }

            Debug.Log($"Stage 4.2 动画 70/70，根骨 XZ 峰值 {peak:F6} m。");
        }

        [Test]
        public void T10GreatswordBlendTreesUseStage1ParameterRanges()
        {
            var trees = new Dictionary<string, BlendTree>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(Stage4AssetSetupMenu.ControllerPath))
            {
                if (asset is BlendTree tree && tree.name.StartsWith("Stage4Greatsword", StringComparison.Ordinal))
                {
                    trees.Add(tree.name, tree);
                }
            }

            AssertBlendThresholds(trees["Stage4GreatswordJogLean"], "Lean", -1f, 0f, 1f);
            AssertBlendThresholds(trees["Stage4GreatswordRunLean"], "Lean", -0.8f, 0f, 0.8f);
            AssertBlendThresholds(trees["Stage4GreatswordStealth"], "Speed", 0f, 1.75f);
        }

        [TestCase("greatswordComboB1Charge", 0.20f, false)]
        [TestCase("idle", 0.03f, false)]
        [TestCase("idle", 0.04f, true)]
        public void T10OwnedClipCleansRootWithoutEditingSource(string slotKey, float horizontal, bool reject)
        {
            const float vertical = 0.25f;
            Stage4AnimationClips.ClipSpec slot = Array.Find(Stage4AnimationClips.Slots, entry => entry.Key == slotKey);
            string unique = AssetDatabase.GenerateUniqueAssetPath("Assets/Stage4RootCleanupTest");
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", Path.GetFileName(unique)));
            try
            {
                string source = folder + "/Source.anim";
                AssetDatabase.CreateAsset(CreateOwnedRootClip(slot.Duration, horizontal, vertical), source);
                var raw = AssetDatabase.LoadAssetAtPath<AnimationClip>(source);
                string digest = Stage4StaticAssetImporter.HashFile(source);
                Assert.That(Stage4AnimationClips.RootYTwistPeak(raw), Is.EqualTo(90f).Within(Tolerance));
                if (reject)
                {
                    Assert.That(Stage4AnimationClips.RootXZPeak(raw), Is.GreaterThan(0.05f));
                    Assert.Throws<InvalidDataException>(() => Stage4AnimationClips.SaveCleanCopy(raw, slot, folder + "/"));
                    Assert.That(AssetDatabase.LoadMainAssetAtPath(folder + "/" + slotKey + ".anim"), Is.Null);
                }
                else
                {
                    AnimationClip cleaned = Stage4AnimationClips.SaveCleanCopy(raw, slot, folder + "/");
                    Assert.That(Stage4AnimationClips.RootXZPeak(cleaned), Is.LessThanOrEqualTo(0.05f));
                    Assert.That(Stage4AnimationClips.RootYTwistPeak(cleaned), Is.LessThanOrEqualTo(0.1f));
                    Assert.That(AnimationUtility.GetEditorCurve(cleaned, RootBinding("m_LocalRotation.y")), Is.Not.Null);
                    var y = AnimationUtility.GetEditorCurve(cleaned, RootBinding("m_LocalPosition.y"));
                    for (int frame = 0, last = Mathf.CeilToInt(cleaned.length * 240f); frame <= last; frame++)
                    {
                        float time = Mathf.Min(cleaned.length, frame / 240f);
                        float expected = slot.Root == Stage4AnimationClips.RootRule.XYZ ? 0f : vertical * (time / slot.Duration);
                        Assert.That(y.Evaluate(time), Is.EqualTo(expected).Within(Tolerance), $"root Y @ {time:G9}s");
                    }
                }

                Assert.That(Stage4StaticAssetImporter.HashFile(source), Is.EqualTo(digest));
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void T10AttackCostAndResolutionAreSafeWithAnEmptyMainHand()
        {
            Character hero = CreateHero();
            Assert.That(hero.Equipment.TryUnequip(EquipmentSlot.RightHand0), Is.True);
            var action = new AttackAction(hero);
            var command = new AttackCommand(AttackRoute.Normal, 0, 0, null, null);
            var request = new ActionRequest(ActionRequestKind.Attack, default, ActionTypeFlags.Melee,
                ActionConfig.AttackPriority, Vector3.forward, 0d, 0, command);
            Assert.That(action.GetStartupCost(in request), Is.Zero);
            Assert.That(action.CanStart(in request), Is.False);
        }

        [Test]
        public void T12BowDefinitionRetainsExactLogicalAnchors()
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Items/shortBow.asset");
            Assert.That(item.Bow.QuickDuration, Is.EqualTo(80f / 60f));
            Assert.That(item.Bow.QuickRelease, Is.EqualTo(32768 * AttackDefinition.Q));
            Assert.That(item.Bow.FollowDuration, Is.EqualTo(51f / 60f));
            Assert.That(item.Bow.FollowRelease, Is.EqualTo(24029 * AttackDefinition.Q));
            Assert.That(item.Bow.Windup, Is.EqualTo(141994 * AttackDefinition.Q));
            Assert.That(item.Bow.Resolve, Is.EqualTo(87381 * AttackDefinition.Q));
            Assert.That(item.Bow.ChargedResolve, Is.EqualTo(80827 * AttackDefinition.Q));
            Assert.That(item.Bow.Release, Is.EqualTo(21846 * AttackDefinition.Q));
            Assert.That(item.Bow.ChargedRelease, Is.EqualTo(26871 * AttackDefinition.Q));
            Assert.That(item.Weapon.FocusGainOnHit, Is.EqualTo(10f));
        }

        [Test]
        public void T15RuneAssetsMatchFixedPointTimingsAndAuditKeys()
        {
            (string Key, RuneKind Kind, ItemId Weapon, int Cost, int Duration, int A, int R, int Armor, DamageSchool School,
                float Mod, int Poise, bool Knock, int Dodge, int Cancel, int[] Tracks, int Keys, int Mid, int End)[] rows =
            {
                ("chargeStrike", RuneKind.ChargeStrike, ItemId.Sword, 100, 109226,
                    49152, 56797, 1, DamageSchool.Physical, 3f, 1, false, 78643, 74274, new[] { 57747, 74274 }, 101, 397326, 444972),
                ("fireDash", RuneKind.FireDash, ItemId.Sword, 100, 109226,
                    49152, 56797, 1, DamageSchool.Heat, 2.5f, 2, false, 78643, 57890, new[] { 49152, 56797 }, 101, 397326, 444972),
                ("breakerThrust", RuneKind.BreakerThrust, ItemId.Greatsword, 50, 123424,
                    43690, 61166, 1, DamageSchool.Physical, 1f, 1, true, 88473, 88473, new[] { 36044, 88473 }, 103, 67247, 53855),
                ("fireSlam", RuneKind.FireSlam, ItemId.Greatsword, 100, 251221,
                    63351, 145271, 2, DamageSchool.Heat, 1f, 1, true, 197700, 184593, new[] { 63351, 85196, 86486, 145271 }, 231, 266321, 206808)
            };

            foreach (var row in rows)
            {
                RuneDefinition rune = RuneAsset(row.Key);
                Assert.That(rune.Kind, Is.EqualTo(row.Kind));
                Assert.That(rune.RequiredWeapon, Is.EqualTo(row.Weapon));
                Assert.That(rune.FocusCost, Is.EqualTo(row.Cost));
                Assert.That(rune.Duration, Is.EqualTo(row.Duration * AttackDefinition.Q));
                Assert.That(rune.ActiveStart, Is.EqualTo(row.A * AttackDefinition.Q));
                Assert.That(rune.RecoveryStart, Is.EqualTo(row.R * AttackDefinition.Q));
                Assert.That(rune.DodgeCancelStart, Is.EqualTo(row.Dodge * AttackDefinition.Q));
                Assert.That(rune.ActionCancelStart, Is.EqualTo(row.Cancel * AttackDefinition.Q));
                Assert.That(rune.School, Is.EqualTo(row.School));
                Assert.That(rune.PowerArmour, Is.EqualTo(row.Armor));
                Assert.That(rune.MoveCompoundingMod, Is.EqualTo(row.Mod));
                Assert.That(rune.PoiseDamageOffset, Is.EqualTo(row.Poise));
                Assert.That(rune.KickbackMulti, Is.EqualTo(2f));
                Assert.That(rune.Knockdown, Is.EqualTo(row.Knock));
                AttackDefinition attack = rune.Attack;
                Assert.That(attack.IsValid(), Is.True, row.Key);
                Assert.That(attack.OptimalDistance, Is.EqualTo(0.25f));
                Assert.That(attack.TrackCount, Is.EqualTo(row.Tracks.Length / 2));
                for (int i = 0; i < attack.TrackCount; i++)
                {
                    Assert.That(attack.TryGetTrack(i, out AttackDefinition.HitTrack track), Is.True);
                    Assert.That(track.SubDamageId, Is.EqualTo(i));
                    Assert.That(track.Start, Is.EqualTo(row.Tracks[i * 2] * AttackDefinition.Q));
                    Assert.That(track.End, Is.EqualTo(row.Tracks[i * 2 + 1] * AttackDefinition.Q));
                    Assert.That(track.Contains(track.Start), Is.True);
                    Assert.That(track.Contains(track.End), Is.False);
                }

                Assert.That(attack.BaseStrike.IsParryable(false), Is.True);
                Assert.That(attack.BaseStrike.BreaksBlock, Is.False);
                Assert.That(attack.BaseStrike.KnockDown, Is.EqualTo(row.Knock));
                AssertRuneKeys(attack, row.Keys, row.Mid, row.End);
            }

            RuneDefinition breaker = RuneAsset("breakerThrust");
            for (int i = 0; i < breaker.OriginalWindows.Length; i++)
            {
                Assert.That(breaker.OriginalWindows[i].End, Is.EqualTo(123426 * AttackDefinition.Q));
                Assert.That(breaker.Attack.AuthoredWindows[i].End, Is.EqualTo(breaker.Duration));
            }
        }

        [Test]
        public void T15RuneSlotsFollowWeaponAndUtilityAnchorsRemainExact()
        {
            Character hero = CreateHero();
            Assert.That(hero.Runes.GetRune(0), Is.SameAs(RuneAsset("chargeStrike")));
            Assert.That(hero.Runes.GetRune(1), Is.SameAs(RuneAsset("fireDash")));
            Assert.That(hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(hero.Runes.GetRune(0), Is.SameAs(RuneAsset("breakerThrust")));
            Assert.That(hero.Runes.GetRune(1), Is.SameAs(RuneAsset("fireSlam")));
            Assert.That(hero.Equipment.TryCycle(true, false), Is.True);
            Assert.That(hero.Runes.GetRune(0), Is.Null);
            Assert.That(hero.Runes.GetRune(1), Is.Null);
            Assert.That(hero.Equipment.TryUnequip(EquipmentSlot.RightHand2), Is.True);
            Assert.That(hero.Runes.GetRune(0), Is.Null);
            Assert.That(hero.Runes.GetRune(1), Is.Null);

            RuneDefinition recall = hero.Runes.GetRune(2);
            RuneDefinition heal = hero.Runes.GetRune(3);
            Assert.That(recall.Kind, Is.EqualTo(RuneKind.Return));
            Assert.That(recall.FocusCost, Is.Zero);
            Assert.That(recall.Duration, Is.EqualTo(316629 * AttackDefinition.Q));
            Assert.That(recall.Anchor, Is.EqualTo(160563 * AttackDefinition.Q));
            Assert.That(heal.Kind, Is.EqualTo(RuneKind.Heal));
            Assert.That(heal.FocusCost, Is.Zero);
            Assert.That(heal.Duration, Is.EqualTo(76458 * AttackDefinition.Q));
            Assert.That(heal.ActiveStart, Is.EqualTo(13107 * AttackDefinition.Q));
            Assert.That(heal.RecoveryStart, Is.EqualTo(17476 * AttackDefinition.Q));
            Assert.That(heal.DodgeCancelStart, Is.EqualTo(54613 * AttackDefinition.Q));
            Assert.That(heal.Anchor, Is.EqualTo(54613 * AttackDefinition.Q));
        }

        [Test]
        public void T15OwnedRuneCurvesKeepAllIntegerChannels()
        {
            string path = Stage4MeleeData.RootCurvePath;
            byte[] original = File.Exists(path) ? File.ReadAllBytes(path) : null;
            var rows = new List<string>();
            foreach (string key in new[] { "chargeStrike", "fireDash", "breakerThrust", "fireSlam" })
            {
                ReadOnlySpan<AttackDefinition.RootKey> curve = RuneAsset(key).Attack.LogicRootKeys;
                var samples = new int[curve.Length * 5];
                for (int i = 0; i < curve.Length; i++)
                {
                    AttackDefinition.RootKey sample = curve[i];
                    int index = i * 5;
                    samples[index] = sample.TimeQ;
                    samples[index + 1] = sample.XQ;
                    samples[index + 2] = sample.YQ;
                    samples[index + 3] = sample.ZQ;
                    samples[index + 4] = sample.YawQ;
                }

                samples[6] = -387;
                samples[7] = 164;
                samples[8] = 1972;
                samples[9] = -51;
                rows.Add("{\"Key\":\"" + key + "\",\"Samples\":[" + string.Join(",", samples) + "]}");
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "{\"Schema\":1,\"Curves\":[" + string.Join(",", rows) + "]}");
                Dictionary<string, AttackDefinition.RootKey[]> result = Stage4MeleeData.ReadCurves();
                foreach (string key in new[] { "chargeStrike", "fireDash", "breakerThrust", "fireSlam" })
                {
                    AttackDefinition.RootKey sample = result[key][1];
                    CollectionAssert.AreEqual(new[] { 1092, -387, 164, 1972, -51 },
                        new[] { sample.TimeQ, sample.XQ, sample.YQ, sample.ZQ, sample.YawQ });
                    Assert.That(result[key].Length, Is.EqualTo(RuneAsset(key).Attack.LogicRootKeys.Length));
                }
            }
            finally
            {
                if (original == null)
                {
                    File.Delete(path);
                }
                else
                {
                    File.WriteAllBytes(path, original);
                }
            }
        }

        [Test]
        public void T15ExactClipsHaveDistinctStatesAndCleanRoots()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Stage4AssetSetupMenu.ControllerPath);
            var keys = new[] { "chargeStrike", "fireDash", "breakerThrust", "fireSlam", "ReturnStart",
                "ReturnLoop", "ReturnSuccess", "ReturnFail", "Heal", "WhisperInteract" };
            float[] lengths = { 2.1f, 1.666667f, 2.533333f, 3.833334f, 1.5f, 0.5f, 2.333334f, 0.5f, 2.083334f, 1.983334f };
            Assert.That(Stage4AnimationClips.Slots.Length, Is.GreaterThanOrEqualTo(80));
            for (int i = 0; i < keys.Length; i++)
            {
                AnimationClip clip = ExactClip(keys[i]);
                ChildAnimatorState state = Array.Find(controller.layers[0].stateMachine.states,
                    candidate => candidate.state.name == Stage4AnimationPlayback.StatePrefix + keys[i]);
                Assert.That(state.state.motion, Is.SameAs(clip));
                Assert.That(clip.length, Is.EqualTo(lengths[i]).Within(1e-5f));
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(keys[i] == "ReturnLoop"));
                Assert.That(Stage4AnimationClips.RootXZPeak(clip), Is.LessThanOrEqualTo(0.05f));
                Assert.That(Stage4AnimationClips.RootYTwistPeak(clip), Is.LessThanOrEqualTo(0.1f));
            }

            AnimatorControllerLayer failure = Array.Find(controller.layers, layer => layer.name == Stage4AnimationPlayback.ReturnFailLayer);
            Assert.That(failure.defaultWeight, Is.Zero);
            Assert.That(failure.stateMachine.defaultState.motion, Is.SameAs(ExactClip("ReturnFail")));
            AvatarMask mask = failure.avatarMask;
            Assert.That(AssetDatabase.GetAssetPath(mask), Is.EqualTo(Stage4AssetSetupMenu.ConfigFolder + "ReturnFail.mask"));
            Assert.That(IsBoneMasked(mask, "armR1_mainJoint1_JNT"), Is.True);
            Assert.That(IsBoneMasked(mask, "armL1_mainJoint1_JNT"), Is.True);
            Assert.That(IsBoneMasked(mask, "legR1_mainJoint1_JNT"), Is.False);
        }

        [TestCase(DamageBuildupType.Burn, 40f)]
        [TestCase(DamageBuildupType.Frost, 50f)]
        [TestCase(DamageBuildupType.Shock, 40f)]
        [TestCase(DamageBuildupType.Infection, 50f)]
        public void T17ThresholdUsesTheAbsoluteSlotAndReactsToLiveStatChanges(DamageBuildupType type, float threshold)
        {
            Character hero = CreateHero();
            CharacterStatusEffectComponent status = hero.StatusEffects;
            Assert.That(status.GetStatus(type).Threshold, Is.EqualTo(threshold));
            Assert.That(status.ApplyBuildup(type, threshold - 1f, default), Is.EqualTo(threshold - 1f));
            Assert.That(status.IsActive(type), Is.False);
            Assert.That(status.ApplyBuildup(type, 2f, default), Is.EqualTo(1f));
            Assert.That(status.IsActive(type), Is.True);
            status.ClearNegative();

            status.ApplyBuildup(type, threshold * 0.70f, default);
            _conversionConfig = ConversionConfig();
            using var fields = new SerializedObject(_conversionConfig);
            fields.FindProperty("_expectedHealth").floatValue = 80f;
            fields.ApplyModifiedPropertiesWithoutUndo();
            hero.Stats.SetConfig(_conversionConfig);
            Assert.That(status.GetStatus(type).Threshold, Is.EqualTo(threshold * 0.8f).Within(Tolerance));
            Assert.That(status.GetStatus(type).Level, Is.EqualTo(threshold * 0.70f).Within(Tolerance));
            Assert.That(status.IsActive(type), Is.False);

            _firstModifier = MakeStatusModifier(304, 10f, false, new StatModification(StatType.BuildupThresholdCoefficient, 0f, -0.25f, 0f));
            Assert.That(status.TryApply(_firstModifier, ItemId.None), Is.True);
            StatusSnapshot activated = status.GetStatus(type);
            Assert.That(activated.Threshold, Is.EqualTo(threshold * 0.6f).Within(Tolerance));
            Assert.That(activated.Level, Is.EqualTo(activated.Threshold));
            Assert.That(activated.Active, Is.True);
            fields.FindProperty("_expectedHealth").floatValue = 0f;
            fields.ApplyModifiedPropertiesWithoutUndo();
            hero.Stats.SetConfig(_conversionConfig);
            Assert.That(status.GetStatus(type).Level, Is.Zero);
            Assert.That(status.IsActive(type), Is.False);
        }

        [Test]
        public void T18OnlyThePartBeyondTheDrainDelayDrainsAndInfectionTracksItsCurrentLevel()
        {
            Character hero = CreateHero();
            CharacterStatusEffectComponent status = hero.StatusEffects;
            status.ApplyBuildup(DamageBuildupType.Burn, 20f, default);
            status.ApplyBuildup(DamageBuildupType.Infection, 25f, default);
            status.Tick(2.98f);
            Assert.That(status.GetStatus(DamageBuildupType.Burn).Level, Is.EqualTo(20f));
            Assert.That(hero.Stats.GetStat(StatType.Healing), Is.EqualTo(1f + (-3276f - 16384f * 0.5f) / 65536f).Within(Tolerance));
            status.Tick(0.05f);
            Assert.That(status.GetStatus(DamageBuildupType.Burn).Level, Is.EqualTo(20f - 0.03f * (6553f / 65536f) * 40f).Within(Tolerance));
            float level = status.GetStatus(DamageBuildupType.Infection).Normalized;
            Assert.That(hero.Stats.GetStat(StatType.Healing), Is.EqualTo(1f + (-3276f - 16384f * level) / 65536f).Within(Tolerance));
        }

        [TestCase(DamageBuildupType.Burn, false)]
        [TestCase(DamageBuildupType.Frost, true)]
        [TestCase(DamageBuildupType.Shock, true)]
        [TestCase(DamageBuildupType.Infection, false)]
        public void T18ActiveRefillUsesItsOwnRuleAndClearsExactlyOnce(DamageBuildupType type, bool ignored)
        {
            CharacterStatusEffectComponent status = CreateHero().StatusEffects;
            int entries = 0;
            int clears = 0;
            StatusSnapshot previous = default;
            status.StatusChanged += Observe;
            float threshold = status.GetStatus(type).Threshold;
            status.ApplyBuildup(type, threshold, default);
            status.Tick(0.5f);
            StatusSnapshot before = status.GetStatus(type);
            float added = status.ApplyBuildup(type, threshold, default);
            StatusSnapshot after = status.GetStatus(type);
            Assert.That(added, Is.EqualTo(ignored ? 0f : threshold - before.Level).Within(Tolerance));
            Assert.That(after.Level, Is.EqualTo(ignored ? before.Level : threshold));
            Assert.That(after.SinceLastAdd, Is.EqualTo(ignored ? 0.5f : 0f));
            Assert.That(entries, Is.EqualTo(1));
            status.Tick(25f);
            status.Tick(1f);
            Assert.That(clears, Is.EqualTo(1));
            Assert.That(status.GetStatus(type).SinceLastAdd, Is.Zero);

            void Observe(StatusSnapshot current)
            {
                if (current.Type == type)
                {
                    entries += current.Active && !previous.Active ? 1 : 0;
                    clears += current.Level == 0f && previous.Level > 0f ? 1 : 0;
                    previous = current;
                }
            }
        }

        [Test]
        public void T18AnExactBurnExitSuppressesTheCoincidentPulseAndResetsItsCursor()
        {
            Character hero = CreateHero();
            CharacterSimulationManager manager = CreateManualSimulation(hero);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.DummyPrefab);
            Character source = Object.Instantiate(prefab, Origin + Vector3.forward * 4f, Quaternion.identity, _world.transform)
                .GetComponent<Character>();
            Assert.That(manager.Register(source), Is.True);
            var strike = new RpgStrikeSnapshot(ItemId.None, DamageSchool.Heat, DamageDelivery.Melee, DamageFlags.None,
                0f, 1f, 1f, 1f, 0f, 1f);
            var origin = new DamageRequest(source, hero, source.LifeGeneration, hero.LifeGeneration, 1, 0, 0f,
                Vector3.back, source.Motor.FootPosition, hero.Motor.FootPosition, 40f, 0f, 0f, 0f, 0f, false, false,
                false, 0f, false, DamageRequest.PayloadKind.Primary, -1, in strike);
            var drain = new StatModification(StatType.BurnBuildupRecoveryRate, 1f - 13107f / 65536f, 0f, 0f);
            Assert.That(hero.Stats.TrySetModifier(303, 1, new[] { drain }), Is.True);
            hero.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, 40f, in origin);
            hero.StatusEffects.Tick(1f);
            Assert.That(hero.StatusEffects.GetStatus(DamageBuildupType.Burn).Level, Is.Zero);
            Assert.That(manager.Damage.PendingCount, Is.Zero);
            Assert.That(hero.Stats.RemoveModifier(303, 1), Is.True);
            hero.StatusEffects.ApplyBuildup(DamageBuildupType.Burn, 40f, in origin);
            hero.StatusEffects.Tick(0.75f);
            Assert.That(manager.Damage.PendingCount, Is.Zero);
            hero.StatusEffects.Tick(0.25f);
            Assert.That(manager.Damage.PendingCount, Is.EqualTo(1));
        }

        [TestCase(false, 10f, 10f)]
        [TestCase(true, 10f, 14f)]
        [TestCase(true, 599f, 600f)]
        public void T21TimedModifiersRefreshOrAddWithAnExactExpiryAndCap(bool add, float duration, float expiry)
        {
            Character hero = CreateHero();
            var stat = new StatModification(StatType.FocusGain, 0f, 0.20f, 0f);
            _firstModifier = MakeStatusModifier(500, 10f, add, in stat);
            _secondModifier = MakeStatusModifier(500, duration, add, in stat);
            Assert.That(hero.StatusEffects.TryApply(_firstModifier, ItemId.None), Is.True);
            hero.StatusEffects.Tick(6f);
            Assert.That(hero.StatusEffects.TryApply(_secondModifier, ItemId.None), Is.True);
            Assert.That(hero.Stats.GetStat(StatType.FocusGain), Is.EqualTo(1.2f).Within(Tolerance));
            hero.StatusEffects.Tick(expiry - 0.25f);
            Assert.That(hero.Stats.GetStat(StatType.FocusGain), Is.EqualTo(1.2f).Within(Tolerance));
            hero.StatusEffects.Tick(0.25f);
            Assert.That(hero.Stats.GetStat(StatType.FocusGain), Is.EqualTo(1f));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void T24RallyUsesTheSameSixtyHertzProductUnderManualDrive(int fps)
        {
            Character hero = CreateHero();
            CharacterSimulationManager manager = CreateManualSimulation(hero);
            Assert.That(hero.Equipment.TryEquip(EquipmentSlot.Ring0, ItemId.SolaceRing), Is.True);
            hero.Health.ApplyRallyFromImpact(25f);
            double expected = 10d;
            for (int frame = 1; frame <= 6 * fps; frame++)
            {
                manager.SimulateFrame(1f / fps);
                if (frame == 4 * fps)
                {
                    Assert.That(hero.Health.RallyAmount, Is.EqualTo(10f));
                    Assert.That(hero.Health.RallySteps, Is.EqualTo(240));
                }
                else if (frame == 5 * fps)
                {
                    for (int k = 241; k <= 300; k++)
                    {
                        expected *= 1d - 0.2d * (k / 60d - 4d);
                    }

                    Assert.That(hero.Health.RallyAmount, Is.EqualTo(expected).Within(Tolerance));
                    Assert.That(hero.Health.RallySteps, Is.EqualTo(300));
                }
            }

            Assert.That(hero.Health.RallyAmount, Is.Zero);
            Assert.That(hero.Health.RallyTime, Is.Zero);
            Assert.That(hero.Health.RallySteps, Is.Zero);
        }

        [Test]
        public void T40AssetSetupIsIdempotentAndInteractIsImmediate()
        {
            string input = Stage4StaticAssetImporter.HashFile(Stage3CombatSetupMenu.InputPath);
            string sealedBefore = SealedSignature();
            var warnings = new List<string>();
            Application.logMessageReceived += CaptureWarning;
            try
            {
                Stage4AssetSetupMenu.Setup(forceRebuild: true);
                Stage4WhiteboxSetupMenu.Setup();
                string first = Stage4OutputSignature();
                string[] firstIds = GeneratedIds(first);
                AssertStage4Assets();
                AssertNoRepeatedStage4Components();
                Assert.That(Stage4StaticAssetImporter.HashFile(Stage3CombatSetupMenu.InputPath), Is.EqualTo(input));
                Assert.That(SealedSignature(), Is.EqualTo(sealedBefore));
                Stage4AssetSetupMenu.Setup(forceRebuild: true);
                Stage4WhiteboxSetupMenu.Setup();
                string second = Stage4OutputSignature();
                Assert.That(second, Is.EqualTo(first));
                CollectionAssert.AreEqual(firstIds, GeneratedIds(second));
                AssertStage4Assets();
                AssertNoRepeatedStage4Components();
            }
            finally
            {
                Application.logMessageReceived -= CaptureWarning;
            }

            Assert.That(warnings, Is.Empty);
            Assert.That(Stage4StaticAssetImporter.HashFile(Stage3CombatSetupMenu.InputPath), Is.EqualTo(input));
            Assert.That(SealedSignature(), Is.EqualTo(sealedBefore));
            TestContext.WriteLine("T40 rounds=2 warnings=0 duplicateComponents=0 assetHashes=identical");

            void CaptureWarning(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Warning || message.Contains("Main Object Name", StringComparison.Ordinal))
                {
                    warnings.Add(message);
                }
            }
        }

        [Test]
        public void T39EveryClipMatchesTheFinalManifestAndCleanRoot()
        {
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string row in File.ReadLines(Stage4AssetSetupMenu.StampPath))
            {
                int separator = row.LastIndexOf(' ');
                if (separator > 0 && row.StartsWith(Stage4AnimationClips.Folder, StringComparison.Ordinal))
                {
                    hashes.Add(row.Substring(0, separator), row.Substring(separator + 1));
                }
            }

            var keys = new HashSet<string>(StringComparer.Ordinal);
            var counts = new int[6];
            float xz = 0f;
            float y = 0f;
            float twist = 0f;
            foreach (Stage4AnimationClips.ClipSpec slot in Stage4AnimationClips.Slots)
            {
                Assert.That(keys.Add(slot.Key), Is.True, slot.Key);
                AnimationClip clip = ExactClip(slot.Key);
                Assert.That(clip, Is.Not.Null, slot.Key);
                string path = AssetDatabase.GetAssetPath(clip);
                Assert.That(hashes.TryGetValue(path, out string hash), Is.True, path);
                Assert.That(hash, Does.Match("^[a-f0-9]{64}$"), slot.Key);
                Assert.That(Stage4StaticAssetImporter.HashFile(path), Is.EqualTo(hash), path);
                Assert.That(clip.length, Is.EqualTo(slot.Duration).Within(1e-5f), slot.Key);
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(slot.Loop), slot.Key);
                float horizontal = Stage4AnimationClips.RootXZPeak(clip);
                float yaw = Stage4AnimationClips.RootYTwistPeak(clip);
                Assert.That(horizontal, Is.LessThanOrEqualTo(0.05f), slot.Key);
                Assert.That(yaw, Is.LessThanOrEqualTo(0.1f), slot.Key);
                xz = Mathf.Max(xz, horizontal);
                twist = Mathf.Max(twist, yaw);
                if (slot.Root == Stage4AnimationClips.RootRule.XYZ)
                {
                    float vertical = Stage4AnimationClips.RootYPeak(clip);
                    Assert.That(vertical, Is.LessThanOrEqualTo(0.001f), slot.Key);
                    y = Mathf.Max(y, vertical);
                }

                counts[ClipCategory(slot.Key)]++;
                TestContext.WriteLine($"{slot.Key} {hash} {slot.Duration:F6} {slot.Loop} {slot.Root}");
            }

            CollectionAssert.AreEqual(new[] { 27, 27, 16, 9, 18, 18 }, counts);
            Assert.That(AssetDatabase.FindAssets("t:AnimationClip", new[] { Stage4AnimationClips.Folder.TrimEnd('/') }).Length,
                Is.EqualTo(115));
            TestContext.WriteLine(FormattableString.Invariant($"T39 clips=115 categories=27/27/16/9/18/18 peakXZ={xz:F6} peakY={y:F6} peakTwist={twist:F6}"));
        }

        [Test]
        public void T39StaticModelsIconsAndHeroMountsMatchTheAudit()
        {
            var models = new (string Key, Vector3 Size)[]
            {
                ("bloodRustedSword", new Vector3(0.10f, 0.95f, 0.04f)),
                ("shatteredSun", new Vector3(0.18f, 1.55f, 0.07f)),
                ("shortBow", new Vector3(0.08f, 1.15f, 0.26f)),
                ("woodenShield", new Vector3(0.55f, 0.70f, 0.09f)),
                ("glacialGreatshield", new Vector3(0.78f, 1.15f, 0.12f)),
                ("simpleTorch", new Vector3(0.09f, 0.55f, 0.09f)),
                ("copperPickaxe", new Vector3(0.42f, 0.85f, 0.12f)),
                ("copperWoodcuttersAxe", new Vector3(0.34f, 0.75f, 0.11f)),
                ("copperShovel", new Vector3(0.30f, 0.90f, 0.10f)),
                ("smallChest", new Vector3(0.80f, 0.55f, 0.60f)),
                ("cerimWhisper", new Vector3(0.65f, 1.10f, 0.65f)),
                ("ladder", new Vector3(0.80f, 7f, 0.18f)),
                ("copperOre", new Vector3(0.85f, 0.70f, 0.80f)),
                ("cuttableTree", new Vector3(0.40f, 3f, 0.40f)),
                ("digSpot", new Vector3(0.80f, 0.10f, 0.80f))
            };
            var importer = new Stage4StaticAssetImporter();
            int fallbackCount = 0;
            foreach ((string key, Vector3 size) in models)
            {
                fallbackCount += VerifyStaticMesh(importer.Model(key), size) ? 1 : 0;
            }

            for (int id = (int)ItemId.Sword; id <= (int)ItemId.ExcavatedLoot; id++)
            {
                string key = Stage4ItemAssets.Key((ItemId)id);
                string path = Stage4StaticAssetImporter.IconPath(key);
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(icon, Is.Not.Null, key);
                Assert.That(icon.rect.width * icon.rect.height, Is.GreaterThan(0f), key);
                Assert.That(Stage4StaticAssetImporter.HashFile(path), Is.EqualTo(importer.Icon(key).ExportHash), key);
            }

            Assert.That(Directory.GetFiles(Stage4StaticAssetImporter.ArtFolder + "Icons", "*.png").Length, Is.EqualTo(25));
            AssertHeroMounts(importer);
            TestContext.WriteLine($"T39 models=15 modelFallbacks={fallbackCount} icons=25 mounts=12 invalidAssets=0");
        }

        [Test]
        public void T39WhiteboxHasEightStationsAndTheStage4CombatBudget()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Stage4WhiteboxSetupMenu.ScenePath);
            try
            {
                GameObject root = Array.Find(scene.GetRootGameObjects(), node => node.name == "Stage 4 Exploration");
                Transform map = root.transform;
                BoxCollider floor = map.Find("Geometry/Floor").GetComponent<BoxCollider>();
                CheckStation(map, floor, "Equipment Table", -8f, 0f);
                CheckStation(map, floor, "Melee and Runes", 8f, 0f);
                CheckStation(map, floor, "Bow and Bombs", 8f, 16f);
                CheckStation(map, floor, "Food and Chest", -8f, 12f);
                CheckStation(map, floor, "Tools and Resources", -8f, 24f);
                CheckStation(map, floor, "Edges and Ladders", 8f, 30f);
                CheckStation(map, floor, "Moving Platforms", 22f, 30f);
                CheckStation(map, floor, "Whisper — Arrival", 0f, 0f);
                CheckStation(map, floor, "Whisper — Return", 0f, 22f);
                Assert.That(map.Find("Whisper — Return/Return Landing Blocker").gameObject.activeSelf, Is.False);
                Assert.That(map.Find("Melee and Runes/20 m lane").localScale.x, Is.EqualTo(20f));
                Assert.That(map.Find("Bow and Bombs/30 m lane").localScale.x, Is.EqualTo(30f));
                var actors = root.GetComponentsInChildren<Character>(true);
                Assert.That(actors.Length, Is.EqualTo(8));
                Assert.That(root.GetComponentsInChildren<PlayerController>(true).Length, Is.EqualTo(1));
                Assert.That(root.GetComponentsInChildren<TrainingDummyController>(true).Length, Is.EqualTo(7));
                Assert.That(map.Find("Double Hurtbox Target").GetComponentsInChildren<CharacterHurtboxComponent>(true).Length, Is.EqualTo(2));
                var simulation = root.GetComponentInChildren<CharacterSimulationManager>();
                using var fields = new SerializedObject(simulation);
                SerializedProperty initial = fields.FindProperty("_initialCharacters");
                Assert.That(initial.arraySize, Is.EqualTo(8));
                var registered = new HashSet<Character>();
                for (int i = 0; i < initial.arraySize; i++)
                {
                    Assert.That(registered.Add((Character)initial.GetArrayElementAtIndex(i).objectReferenceValue), Is.True);
                }

                CollectionAssert.AreEquivalent(actors, registered);
                AssertStage4CombatBudget((CombatConfig)fields.FindProperty("_config").objectReferenceValue);
                AssertWhiteboxInitialLoadout(map.Find("Hero_Stage4").gameObject);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }

            TestContext.WriteLine("T39 stations=8 characters=8 D14=8/8/2/128/128/512/2048 platformLayer=13");
        }

        private static int ClipCategory(string key)
        {
            if (key.StartsWith("greatsword", StringComparison.Ordinal))
            {
                return 0;
            }

            if (key.StartsWith("Torch", StringComparison.Ordinal) || key.StartsWith("Bow", StringComparison.Ordinal)
                || key.StartsWith("Arrow", StringComparison.Ordinal) || key == "Quickshot")
            {
                return 2;
            }

            if (key is "chargeStrike" or "fireDash" or "breakerThrust" or "fireSlam" or "Heal"
                || key.StartsWith("Return", StringComparison.Ordinal))
            {
                return 3;
            }

            if (key.StartsWith("Edge", StringComparison.Ordinal) || key.StartsWith("Ladder", StringComparison.Ordinal))
            {
                return 5;
            }

            return char.IsLower(key[0]) ? 1 : 4;
        }

        private static bool VerifyStaticMesh(Stage4StaticAssetImporter.ModelEntry audit, Vector3 whiteboxSize)
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4StaticAssetImporter.ViewPath(audit.Key));
            Assert.That(view, Is.Not.Null, audit.Key);
            Mesh mesh = view.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh, Is.Not.Null, audit.Key);
            Stage4StaticAssetImporter.MeshData source = Stage4StaticAssetImporter.ReadMesh(audit);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0), audit.Key);
            CollectionAssert.AreEqual(source.Positions, mesh.vertices, audit.Key);
            Assert.That(mesh.subMeshCount, Is.EqualTo(source.Submeshes.Length), audit.Key);
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                int[] triangles = mesh.GetTriangles(i);
                Assert.That(triangles.Length, Is.GreaterThanOrEqualTo(3), audit.Key);
                CollectionAssert.AreEqual(source.Submeshes[i].Triangles, triangles, audit.Key);
            }

            foreach (Material material in view.GetComponent<MeshRenderer>().sharedMaterials)
            {
                Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"), audit.Key);
            }

            bool fallback = !string.IsNullOrEmpty(audit.Fallback);
            if (fallback)
            {
                Assert.That(Vector3.Distance(mesh.bounds.size, whiteboxSize), Is.LessThanOrEqualTo(1e-5f), audit.Key);
            }

            TestContext.WriteLine($"{audit.Key} vertices={mesh.vertexCount} bounds={mesh.bounds.size} source={audit.Fallback ?? audit.Mesh.SourceHash}");
            return fallback;
        }

        private static void AssertHeroMounts(Stage4StaticAssetImporter importer)
        {
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.HeroPrefab);
            using var model = new SerializedObject(hero.GetComponentInChildren<CharacterModelComponent>(true));
            Transform right = AssertSocket(model, "_rightHandWeaponSocket", "armR1_hand_weapon_socket");
            Transform left = AssertSocket(model, "_leftHandShieldSocket", "armL1_forearm_shield_socket");
            Transform tool = AssertSocket(model, "_toolSocket", "armR1_hand_weapon_socket");
            Transform back = AssertSocket(model, "_backSocket", "spineC1_backR_weapon_socket");
            ItemId[] held =
            {
                ItemId.Sword, ItemId.Greatsword, ItemId.ShortBow, ItemId.WoodenShield, ItemId.GlacialGreatshield,
                ItemId.Torch, ItemId.CopperAxe, ItemId.CopperPickaxe, ItemId.CopperShovel
            };
            foreach (ItemId item in held)
            {
                Stage4StaticAssetImporter.ModelEntry pose = importer.Model(Stage4ItemAssets.Key(item));
                Transform socket = pose.Socket == "ToolSocket" ? tool : pose.Socket == "RightHandWeaponSocket" ? right : left;
                AssertMount(socket, item, pose.Position, pose.Euler);
                if (socket == right)
                {
                    AssertMount(back, item, Vector3.zero, Vector3.zero);
                    Assert.That(back.Find("Stage4_" + item).gameObject.activeSelf, Is.False);
                }
            }

            Light torch = left.Find("Stage4_Torch").GetComponentInChildren<Light>(true);
            Assert.That(Vector3.Distance(torch.transform.localPosition, Vector3.up * 0.45f), Is.LessThanOrEqualTo(0.005f));
        }

        private static Transform AssertSocket(SerializedObject model, string field, string bone)
        {
            var socket = (Transform)model.FindProperty(field).objectReferenceValue;
            Assert.That(socket.parent.name, Is.EqualTo(bone));
            return socket;
        }

        private static void AssertMount(Transform socket, ItemId item, Vector3 position, Vector3 euler)
        {
            Transform mounted = socket.Find("Stage4_" + item);
            Assert.That(mounted, Is.Not.Null, item.ToString());
            Assert.That(Vector3.Distance(mounted.localPosition, position), Is.LessThanOrEqualTo(0.005f), mounted.name);
            Assert.That(Quaternion.Angle(mounted.localRotation, Quaternion.Euler(euler)), Is.LessThanOrEqualTo(1f), mounted.name);
            Assert.That(mounted.localScale, Is.EqualTo(Vector3.one), mounted.name);
        }

        private static void CheckStation(Transform root, BoxCollider floor, string name, float x, float z)
        {
            Transform station = root.Find(name);
            Assert.That(station, Is.Not.Null, name);
            Assert.That(station.position.x, Is.EqualTo(x), name);
            Assert.That(station.position.z, Is.EqualTo(z), name);
            Transform spawn = station.Find("Safe Spawn");
            Assert.That(spawn, Is.Not.Null, name);
            Vector3 floorPoint = floor.transform.InverseTransformPoint(spawn.position);
            Vector3 half = floor.size * 0.5f;
            Assert.That(Mathf.Abs(floorPoint.x - floor.center.x), Is.LessThan(half.x), name);
            Assert.That(Mathf.Abs(floorPoint.z - floor.center.z), Is.LessThan(half.z), name);
            Assert.That(spawn.position.y, Is.EqualTo(floor.bounds.max.y + 0.02f).Within(1e-5f), name);
        }

        private static void AssertStage4CombatBudget(CombatConfig config)
        {
            Assert.That(AssetDatabase.GetAssetPath(config), Is.EqualTo(Stage4AssetSetupMenu.ConfigFolder + "CombatConfig.asset"));
            CollectionAssert.AreEqual(new[] { 8, 8, 2, 128, 128, 512, 2048 }, new[]
            {
                config.MaxCharacters, config.MaxHurtboxesPerCharacter, config.MaxTracks, config.QueryCapacity,
                config.HitKeyCapacity, config.QueueCapacity, config.FlushLimit
            });
            Assert.That(LayerMask.NameToLayer("Stage4Platform"), Is.EqualTo(13));
            Assert.That(config.StaticMask.value & (1 << 13), Is.EqualTo(1 << 13));
        }

        private static void AssertWhiteboxInitialLoadout(GameObject hero)
        {
            using var equipment = new SerializedObject(hero.GetComponent<CharacterEquipmentComponent>());
            SerializedProperty slots = equipment.FindProperty("_initialEquipment");
            ItemId[] expected = new ItemId[slots.arraySize];
            expected[(int)EquipmentSlot.RightHand0] = ItemId.Sword;
            expected[(int)EquipmentSlot.RightHand1] = ItemId.Greatsword;
            expected[(int)EquipmentSlot.RightHand2] = ItemId.ShortBow;
            expected[(int)EquipmentSlot.LeftHand0] = ItemId.WoodenShield;
            expected[(int)EquipmentSlot.LeftHand1] = ItemId.GlacialGreatshield;
            expected[(int)EquipmentSlot.LeftHand2] = ItemId.Torch;
            expected[(int)EquipmentSlot.ToolAxe] = ItemId.CopperAxe;
            expected[(int)EquipmentSlot.ToolPickaxe] = ItemId.CopperPickaxe;
            expected[(int)EquipmentSlot.ToolShovel] = ItemId.CopperShovel;
            for (int i = 0; i < expected.Length; i++)
            {
                var item = (ItemDefinition)slots.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(item?.Id ?? ItemId.None, Is.EqualTo(expected[i]), ((EquipmentSlot)i).ToString());
            }

            using var bag = new SerializedObject(hero.GetComponent<CharacterInventoryComponent>());
            SerializedProperty stacks = bag.FindProperty("_initialItems");
            var contents = new Dictionary<ItemId, int>();
            for (int i = 0; i < stacks.arraySize; i++)
            {
                SerializedProperty stack = stacks.GetArrayElementAtIndex(i);
                contents.Add((ItemId)stack.FindPropertyRelative("_item").intValue, stack.FindPropertyRelative("_count").intValue);
            }

            Assert.That(contents, Is.EquivalentTo(new Dictionary<ItemId, int>
            {
                { ItemId.Helmet, 1 }, { ItemId.Armor, 1 }, { ItemId.Pants, 1 }, { ItemId.Gloves, 1 },
                { ItemId.AgilityRing, 1 }, { ItemId.ScarletRing, 1 }, { ItemId.SolaceRing, 1 },
                { ItemId.MushroomSoup, 4 }, { ItemId.Jerky, 2 }, { ItemId.FocusVial, 2 },
                { ItemId.FlamescaleOil, 2 }, { ItemId.ConcussiveBomb, 3 }, { ItemId.StandardArrow, 24 }
            }));
        }

        private static void AssertNoRepeatedStage4Components()
        {
            AssertNoRepeatedComponents(AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.HeroPrefab));
            AssertNoRepeatedComponents(AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.DummyPrefab));
            var scene = EditorSceneManager.OpenPreviewScene(Stage4WhiteboxSetupMenu.ScenePath);
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    AssertNoRepeatedComponents(root);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void AssertNoRepeatedComponents(GameObject root)
        {
            var types = new HashSet<Type>();
            foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
            {
                types.Clear();
                foreach (Component component in node.GetComponents<Component>())
                {
                    Assert.That(component, Is.Not.Null, node.name);
                    Assert.That(types.Add(component.GetType()), Is.True, node.name + "/" + component.GetType().Name);
                }
            }
        }

        [Test]
        public void T25AllTwentyFourStacksHaveExactlyNinetyNineUnitsAndRejectPartialAdds()
        {
            CharacterInventoryComponent bag = CreateHero().Inventory;
            for (int i = 0; i < bag.Capacity; i++)
            {
                ItemStack stack = bag.GetSlot(i);
                if (stack.Count > 0)
                {
                    Assert.That(bag.RemoveAvailable(stack.Item, stack.Count), Is.EqualTo(stack.Count));
                }
            }

            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 98) }), Is.True);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 1) }), Is.True);
            Assert.That(bag.GetSlot(0).Count, Is.EqualTo(99));
            Assert.That(bag.GetSlot(1).Count, Is.Zero);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 23 * 99 - 1) }), Is.True);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 1), new ItemStack(ItemId.CopperOre, 1) }), Is.False);
            Assert.That(bag.Count(ItemId.Wood), Is.EqualTo(24 * 99 - 1));
            Assert.That(bag.Count(ItemId.CopperOre), Is.Zero);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 1) }), Is.True);
            for (int i = 0; i < 24; i++)
            {
                Assert.That(bag.GetSlot(i).Count, Is.EqualTo(99));
            }

            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, 1) }), Is.False);
        }

        [Test]
        public void T25ShortcutRevisionsAndReservationReleasesAreIndependent()
        {
            Character hero = CreateHero();
            CharacterInventoryComponent bag = hero.Inventory;
            uint foodVersion = bag.FoodSlotRevision;
            var revisions = new[] { bag.GetQuickSlotRevision(0), bag.GetQuickSlotRevision(1), bag.GetQuickSlotRevision(2) };
            Assert.That(bag.SetFoodSlot(ItemId.Jerky), Is.True);
            Assert.That(bag.FoodSlotRevision, Is.EqualTo(foodVersion + 1));
            Assert.That(bag.SetQuickSlot(1, ItemId.ConcussiveBomb), Is.True);
            Assert.That(bag.SelectQuickSlot(2), Is.True);
            Assert.That(bag.GetQuickSlotRevision(0), Is.EqualTo(revisions[0]));
            Assert.That(bag.GetQuickSlotRevision(1), Is.EqualTo(revisions[1] + 1));
            Assert.That(bag.GetQuickSlotRevision(2), Is.EqualTo(revisions[2]));
            Assert.That(bag.SetQuickSlot(1, ItemId.ConcussiveBomb), Is.True);
            Assert.That(bag.GetQuickSlotRevision(1), Is.EqualTo(revisions[1] + 1));
            Assert.That(bag.SetQuickSlot(0, ItemId.Jerky), Is.False);
            Assert.That(bag.SetFoodSlot(ItemId.FlamescaleOil), Is.False);

            Assert.That(bag.TryReserve(ItemId.Jerky, 40, out var first), Is.True);
            Assert.That(bag.TryReserve(ItemId.Jerky, 41, out var second), Is.True);
            Assert.That(bag.HasAvailable(ItemId.Jerky), Is.False);
            bag.Release(in first);
            bag.Release(in first);
            Assert.That(bag.HasAvailable(ItemId.Jerky), Is.True);
            Assert.That(bag.TryReserve(ItemId.Jerky, 42, out var third), Is.True);
            Assert.That(bag.HasAvailable(ItemId.Jerky), Is.False);
            Assert.That(bag.Commit(in second), Is.True);
            Assert.That(bag.Count(ItemId.Jerky), Is.EqualTo(1));
            hero.ResetCharacter();
            Assert.That(bag.Commit(in third), Is.False);
            Assert.That(bag.HasAvailable(ItemId.Jerky), Is.True);
        }

        [TestCase(InteractionKind.Whisper, FarmToolType.NoTool, 1.50f, 360f)]
        [TestCase(InteractionKind.ResourceNode, FarmToolType.Axe, 1.50f, 90f)]
        [TestCase(InteractionKind.ResourceNode, FarmToolType.Pickaxe, 2f, 60f)]
        [TestCase(InteractionKind.ResourceNode, FarmToolType.Shovel, 2f, 90f)]
        [TestCase(InteractionKind.Pickup, FarmToolType.NoTool, 1f, 360f)]
        public void T29SphereAndConeIncludeTheirEndpoints(InteractionKind kind, FarmToolType tool, float radius, float angle)
        {
            InteractableComponent target = MakeShape(kind, tool);
            Assert.That(target.Contains(Vector3.back * radius, Vector3.forward), Is.True);
            Assert.That(target.Contains(Vector3.back * NextFloat(radius), Vector3.forward), Is.False);
            Assert.That(target.Contains(Vector3.down * 0.10f, Vector3.back), Is.True);
            Vector3 foot = Vector3.back * 0.75f;
            if (angle < 360f)
            {
                Vector3 facing = Facing(angle * 0.5f);
                Assert.That(target.Contains(foot, facing), Is.True);
                Assert.That(target.Contains(foot, Facing(angle * 0.5f + 0.001f)), Is.False);
            }
            else
            {
                Assert.That(target.Contains(foot, Vector3.back), Is.True);
            }
        }

        [Test]
        public void T29ChestUsesLocalBoxHalfExtentsAndItsExactCone()
        {
            InteractableComponent chest = MakeShape(InteractionKind.Chest, FarmToolType.NoTool);
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] sizes = { 1f, 0.50f, 1.50f };
            for (int i = 0; i < axes.Length; i++)
            {
                Vector3 axis = axes[i];
                Assert.That(chest.Contains(-axis * sizes[i], axis), Is.True);
                Assert.That(chest.Contains(-axis * NextFloat(sizes[i]), axis), Is.False);
            }

            float half = (4307111f / 65536f) * 0.5f;
            Assert.That(chest.Contains(Vector3.back, Facing(half)), Is.True);
            Assert.That(chest.Contains(Vector3.back, Facing(half + 0.001f)), Is.False);
            chest.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(chest.Contains(Vector3.left * 1.49f, Vector3.right), Is.True);
            Assert.That(chest.Contains(Vector3.back * 1.01f, Vector3.forward), Is.False);
        }

        [Test]
        public void T40AllOneHundredFifteenClipsMatchTheirRootAndLayerContracts()
        {
            Assert.That(Stage4AnimationClips.Slots.Length, Is.EqualTo(115));
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Stage4AssetSetupMenu.ControllerPath);
            var upper = Array.Find(controller.layers, layer => layer.name == "UpperItem");
            Assert.That(upper, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(upper.avatarMask), Is.EqualTo(Stage4AssetSetupMenu.ConfigFolder + "UpperItem.mask"));
            Assert.That(IsBoneMasked(upper.avatarMask, "spineC1_mainJoint2_JNT"), Is.True);
            Assert.That(IsBoneMasked(upper.avatarMask, "root_JNT"), Is.False);
            Assert.That(IsBoneMasked(upper.avatarMask, "legL1_mainJoint1_JNT"), Is.False);
            float horizontal = 0f;
            float twist = 0f;
            float vertical = 0f;
            int climb = 0;
            foreach (Stage4AnimationClips.ClipSpec slot in Stage4AnimationClips.Slots)
            {
                AnimationClip clip = ExactClip(slot.Key);
                Assert.That(clip, Is.Not.Null, slot.Key);
                Assert.That(clip.length, Is.EqualTo(slot.Duration).Within(1e-5f), slot.Key);
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(slot.Loop), slot.Key);
                horizontal = Mathf.Max(horizontal, Stage4AnimationClips.RootXZPeak(clip));
                twist = Mathf.Max(twist, Stage4AnimationClips.RootYTwistPeak(clip));
                if (slot.Root == Stage4AnimationClips.RootRule.XYZ)
                {
                    vertical = Mathf.Max(vertical, Stage4AnimationClips.RootYPeak(clip));
                }

                if (slot.Key.StartsWith("Edge", StringComparison.Ordinal) || slot.Key.StartsWith("Ladder", StringComparison.Ordinal))
                {
                    climb++;
                    Assert.That(slot.Root, Is.EqualTo(Stage4AnimationClips.RootRule.XYZ), slot.Key);
                    AnimatorState state = Array.Find(controller.layers[0].stateMachine.states, candidate => candidate.state.motion == clip).state;
                    Assert.That(state, Is.Not.Null, slot.Key);
                    if (slot.Key == "LadderSlowDown")
                    {
                        Assert.That(state.speed, Is.EqualTo(1f));
                        Assert.That(state.timeParameterActive, Is.True);
                        Assert.That(state.timeParameter, Is.EqualTo(Stage4AnimationPlayback.ClimbPhaseParameter));
                    }
                }

                if (Stage4AnimationPlayback.IsItemUpper(slot.Key))
                {
                    Assert.That(Array.Exists(upper.stateMachine.states, state => state.state.motion == clip), Is.True, slot.Key);
                    Assert.That(Array.Exists(controller.layers[0].stateMachine.states, state => state.state.motion == clip), Is.False, slot.Key);
                }
            }

            Assert.That(horizontal, Is.LessThanOrEqualTo(0.05f));
            Assert.That(twist, Is.LessThanOrEqualTo(0.1f));
            Assert.That(vertical, Is.LessThanOrEqualTo(0.001f));
            Assert.That(climb, Is.EqualTo(18));
            Debug.Log($"Stage 4.6 115/115 剪辑，XZ {horizontal:F6} m，Y {vertical:F6} m，Y Twist {twist:F6}°。");
        }

        [TestCase(70)]
        [TestCase(80)]
        [TestCase(97)]
        [TestCase(115)]
        public void T40OwnedAnimationManifestValidatesEachReleasedSlotCount(int count)
        {
            string root = Path.GetFullPath(Path.Combine("Library", "Stage4Owned-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            string previous = Environment.GetEnvironmentVariable(Stage4AnimationClips.OwnedSourceVariable);
            string output = null;
            GameObject prefab = null;
            try
            {
                string manifest = WriteOwnedClips(root, count);
                Environment.SetEnvironmentVariable(Stage4AnimationClips.OwnedSourceVariable, root);
                string signature = Stage4AnimationClips.InputSignature();
                string[] rows = signature.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int imports = 0;
                for (int i = 1; i < rows.Length; i++)
                {
                    imports += rows[i].EndsWith(" Original", StringComparison.Ordinal) ? 0 : 1;
                }

                Assert.That(rows.Length - 1, Is.EqualTo(115));
                Assert.That(imports, Is.EqualTo(count));
                if (count == 115)
                {
                    string parent = Stage4AnimationClips.Folder.TrimEnd('/');
                    string unique = AssetDatabase.GenerateUniqueAssetPath(parent + "/RoundTrip");
                    output = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, Path.GetFileName(unique)));
                    prefab = PrefabUtility.LoadPrefabContents(Stage3CombatSetupMenu.HeroPrefab);
                    using var clips = new Stage4AnimationClips(prefab.transform.Find("Presentation/Model"));
                    clips.CleanCopies(output + "/");
                    AssertOwnedCurves(clips);
                }

                Assert.That(File.ReadAllText(Path.Combine(root, Stage4AnimationClips.OwnedManifestName)), Is.EqualTo(manifest));
                Assert.That(Stage4AnimationClips.InputSignature(), Is.EqualTo(signature));
            }
            finally
            {
                Environment.SetEnvironmentVariable(Stage4AnimationClips.OwnedSourceVariable, previous);
                if (prefab != null)
                {
                    PrefabUtility.UnloadPrefabContents(prefab);
                }

                if (output != null)
                {
                    AssetDatabase.DeleteAsset(output);
                }

                foreach (string path in Directory.GetFiles(root))
                {
                    File.Delete(path);
                }

                Directory.Delete(root);
            }
        }

        [Test]
        public void T33EdgeBoundariesAcceptEndpointsAndRejectAdjacentFloats()
        {
            float angleDot = Mathf.Cos(50f * Mathf.Deg2Rad);
            Assert.That(ClimbConfig.IsEdgeGeometry(0.30f, 1f, angleDot, 1f), Is.True);
            Assert.That(ClimbConfig.IsEdgeGeometry(2.50f, 1f, angleDot, 1f), Is.True);
            Assert.That(ClimbConfig.IsEdgeGeometry(PreviousFloat(0.30f), 1f, angleDot, 1f), Is.False);
            Assert.That(ClimbConfig.IsEdgeGeometry(NextFloat(2.50f), 1f, angleDot, 1f), Is.False);
            Assert.That(ClimbConfig.IsEdgeGeometry(1f, NextFloat(1f), angleDot, 1f), Is.False);
            Assert.That(ClimbConfig.IsEdgeGeometry(1f, 1f, PreviousFloat(angleDot), 1f), Is.False);
            Assert.That(ClimbConfig.IsEdgeGeometry(1f, 1f, angleDot, PreviousFloat(1f)), Is.False);
            Assert.That(ClimbConfig.SelectEdge(1.5f), Is.EqualTo(1));
            Assert.That(ClimbConfig.SelectEdge(NextFloat(1.5f)), Is.EqualTo(2));
            Assert.That(ClimbConfig.SelectEdge(0.75f), Is.Zero);
        }

        [TestCase(0, false, 0.5f, 29928, 22937, 13107, "Edge0_5m")]
        [TestCase(1, false, 1f, 98304, 45875, 24029, "Edge1m")]
        [TestCase(2, true, 2f, 115780, 77550, 45875, "Edge2m")]
        [TestCase(1, true, 1f, 96119, 27306, 25122, "EdgeGreatsword1m")]
        public void T33EdgeProfilesUseExactQTiming(int index, bool greatsword, float height, int duration,
            int interruptible, int verticalEnd, string clip)
        {
            var config = AssetDatabase.LoadAssetAtPath<ClimbConfig>(Stage4AssetSetupMenu.ClimbConfigPath);
            ClimbConfig.EdgeProfile profile = config.GetEdge(index, greatsword);
            Assert.That(profile.IdealHeight, Is.EqualTo(height));
            Assert.That(profile.Duration, Is.EqualTo(duration / 65536f));
            Assert.That(profile.InterruptibleTime, Is.EqualTo(interruptible / 65536f));
            Assert.That(profile.ScalableYEnd, Is.EqualTo(verticalEnd / 65536f));
            Assert.That(profile.RotationSpeed, Is.EqualTo(720f));
            Assert.That(profile.Clip, Is.SameAs(ExactClip(clip)));
        }

        [Test]
        public void T34LadderUsesIndependentPositiveCurvesAndAnalyticSpeedIntegral()
        {
            var config = AssetDatabase.LoadAssetAtPath<ClimbConfig>(Stage4AssetSetupMenu.ClimbConfigPath);
            const double phase = 0.23;
            double normal = config.EvaluateLadderCurve(LadderState.Climbing, false, phase);
            double fast = config.EvaluateLadderCurve(LadderState.Climbing, true, phase);
            double down = config.EvaluateLadderCurve(LadderState.GetOffBottom, false, phase);
            Assert.That(fast, Is.Not.EqualTo(normal));
            Assert.That(down, Is.Not.EqualTo(normal));
            Assert.That(config.EvaluateLadderCurve(LadderState.Climbing, false, 4d + phase), Is.EqualTo(4d + normal).Within(1e-5d));
            Assert.That(config.LadderSpeed(false, true) / config.LadderSpeed(false, false), Is.EqualTo(1.35d).Within(1e-5d));
            double speed = 0d;
            double descent = ClimbAction.IntegrateSpeed(ref speed, 6d, 20d, 1d);
            Assert.That(speed, Is.EqualTo(6d));
            Assert.That(descent, Is.EqualTo(5.10d).Within(1e-5d));
            double fraction = LadderComponent.DistanceFromLadder;
            Assert.That(LadderComponent.IsInApproach(new Vector3(0f, 0.25f, (float)fraction), Vector3.zero, Vector3.forward, 0.5f), Is.True);
            Assert.That(LadderComponent.IsInApproach(new Vector3(0f, NextFloat(0.25f), (float)fraction),
                Vector3.zero, Vector3.forward, 0.5f), Is.False);
            Assert.That(LadderComponent.IsInApproach(Vector3.forward * NextFloat((float)fraction),
                Vector3.zero, Vector3.forward, 0.5f), Is.False);
        }

        [Test]
        public void T34LadderOnlyConsumesPhaseThroughTheFirstHeightEndpoint()
        {
            var config = ScriptableObject.CreateInstance<ClimbConfig>();
            try
            {
                var curve = new ClimbConfig.LadderCurve(1f, Vector2.zero, new Vector2(0.25f, 0.56f),
                    new Vector2(0.75f, 0.28f), new Vector2(1f, 0.56f));
                config.SetLadderCurves(in curve, in curve, in curve);
                double end = 0.80d;
                bool clipped = config.ClipLadderPhase(LadderState.Climbing, false, 0d, ref end, 6.55d, 7d, 1d, out double travel);
                Assert.That(clipped, Is.True);
                Assert.That(travel, Is.EqualTo(0.45d).Within(1e-5d));
                Assert.That(end, Is.EqualTo(0.25d * 0.45d / 0.56d).Within(1e-5d));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [TestCase("open")]
        [TestCase("nonfinite")]
        [TestCase("duration")]
        [TestCase("cycle")]
        public void T36RejectsInvalidTrackBeforeRegistration(string reason)
        {
            _world = new GameObject("Platform validation");
            var root = _world.AddComponent<MovingPlatformComponent>();
            var childObject = new GameObject("Child platform");
            childObject.transform.SetParent(_world.transform);
            var child = childObject.AddComponent<MovingPlatformComponent>();
            using var rootData = new SerializedObject(root);
            using var childData = new SerializedObject(child);
            rootData.FindProperty("_stableId").intValue = 1;
            childData.FindProperty("_stableId").intValue = 2;
            if (reason == "cycle")
            {
                rootData.FindProperty("_parent").objectReferenceValue = child;
                childData.FindProperty("_parent").objectReferenceValue = root;
            }
            else if (reason == "duration")
            {
                rootData.FindProperty("_segmentSeconds").floatValue = 0f;
            }
            else if (reason == "open")
            {
                rootData.FindProperty("_mode").intValue = (int)MovingPlatformComponent.TrackMode.AutomaticLooping;
            }
            else
            {
                rootData.FindProperty("_points").GetArrayElementAtIndex(1).vector3Value = new Vector3(float.PositiveInfinity, 0f, 0f);
            }

            rootData.ApplyModifiedPropertiesWithoutUndo();
            childData.ApplyModifiedPropertiesWithoutUndo();
            Assert.Throws<ArgumentException>(() => root.ValidateTrack());
        }

        private static string WriteOwnedClips(string root, int count)
        {
            var entries = new string[count];
            for (int i = 0; i < count; i++)
            {
                string key = Stage4AnimationClips.Slots[i].Key;
                string name = key + ".anim";
                string path = Path.Combine(root, name);
                File.Copy(Stage4AnimationClips.Folder + name, path);
                entries[i] = "{\"Key\":\"" + key + "\",\"File\":\"" + name + "\",\"SHA256\":\""
                    + Stage4StaticAssetImporter.HashFile(path) + "\"}";
            }

            string manifest = "{\"Schema\":1,\"Clips\":[" + string.Join(",", entries) + "]}";
            File.WriteAllText(Path.Combine(root, Stage4AnimationClips.OwnedManifestName), manifest);
            return manifest;
        }

        private static void AssertOwnedCurves(Stage4AnimationClips clips)
        {
            foreach (Stage4AnimationClips.ClipSpec slot in Stage4AnimationClips.Slots)
            {
                AnimationClip source = clips.GetRaw(slot.Key);
                AnimationClip clean = clips.Get(slot.Key);
                Assert.That(clean.length, Is.EqualTo(slot.Duration).Within(1e-5f), slot.Key);
                Assert.That(Stage4AnimationClips.RootXZPeak(clean), Is.LessThanOrEqualTo(0.05f), slot.Key);
                Assert.That(Stage4AnimationClips.RootYTwistPeak(clean), Is.LessThanOrEqualTo(0.1f), slot.Key);
                if (slot.Root == Stage4AnimationClips.RootRule.XYZ)
                {
                    Assert.That(Stage4AnimationClips.RootYPeak(clean), Is.LessThanOrEqualTo(0.001f), slot.Key);
                }

                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
                {
                    if (binding.path != Stage1HeroSetupMenu.RootBonePath)
                    {
                        Keyframe[] original = AnimationUtility.GetEditorCurve(source, binding).keys;
                        Keyframe[] copied = AnimationUtility.GetEditorCurve(clean, binding).keys;
                        CollectionAssert.AreEqual(original, copied, slot.Key + " " + binding.path + " " + binding.propertyName);
                    }
                }
            }
        }

        private InteractableComponent MakeShape(InteractionKind kind, FarmToolType tool)
        {
            _world = new GameObject("Stage 4 shape");
            GameObject root = _world;
            var target = root.AddComponent<InteractableComponent>();
            using var fields = new SerializedObject(target);
            fields.FindProperty("_kind").intValue = (int)kind;
            fields.FindProperty("_resourceTool").intValue = (int)tool;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return target;
        }

        private static Vector3 Facing(float degrees) =>
            new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

        private static float NextFloat(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value) + 1);

        private static float PreviousFloat(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value) - 1);

        private static RuneDefinition RuneAsset(string key)
        {
            var rune = AssetDatabase.LoadAssetAtPath<RuneDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Runes/" + key + ".asset");
            Assert.That(rune, Is.Not.Null, key);
            return rune;
        }

        private static AnimationClip ExactClip(string key)
        {
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(Stage4AnimationClips.Folder + key + ".anim");
        }

        private static bool IsBoneMasked(AvatarMask mask, string name)
        {
            for (int i = 0; i < mask.transformCount; i++)
            {
                if (mask.GetTransformPath(i).EndsWith("/" + name, StringComparison.Ordinal))
                {
                    return mask.GetTransformActive(i);
                }
            }

            Assert.Fail("AvatarMask 缺少骨骼 " + name);
            return false;
        }

        private static void AssertRuneKeys(AttackDefinition attack, int keyCount, int middleZ, int finalZ)
        {
            ReadOnlySpan<AttackDefinition.RootKey> keys = attack.LogicRootKeys;
            Assert.That(keys.Length, Is.EqualTo(keyCount));
            Assert.That(keys[0].Position, Is.EqualTo(Vector3.zero));
            Assert.That(keys[keyCount / 2].TimeQ, Is.EqualTo(1092 * (keyCount / 2)));
            Assert.That(keys[keyCount / 2].ZQ, Is.EqualTo(middleZ));
            Assert.That(keys[keyCount - 1].TimeQ, Is.EqualTo(1092 * (keyCount - 1)));
            Assert.That(keys[keyCount - 1].ZQ, Is.EqualTo(finalZ));
        }

        private static string Stage4OutputSignature()
        {
            string scene = Stage4WhiteboxSetupMenu.ScenePath;
            return Stage4AssetSetupMenu.OutputSignature()
                + scene + " " + Stage4StaticAssetImporter.HashFile(scene) + "\n"
                + scene + ".meta " + Stage4StaticAssetImporter.HashFile(scene + ".meta") + "\n"
                + "ProjectSettings/TagManager.asset " + Stage4StaticAssetImporter.HashFile("ProjectSettings/TagManager.asset") + "\n";
        }

        private static void AssertBlendThresholds(BlendTree tree, string parameter, params float[] expected)
        {
            Assert.That(tree.blendParameter, Is.EqualTo(parameter), tree.name);
            ChildMotion[] children = tree.children;
            Assert.That(children.Length, Is.EqualTo(expected.Length), tree.name);
            for (int index = 0; index < children.Length; index++)
            {
                Assert.That(children[index].threshold, Is.EqualTo(expected[index]), tree.name);
            }
        }

        private static AnimationClip CreateOwnedRootClip(float duration, float horizontal, float vertical)
        {
            var clip = new AnimationClip { name = "Source", frameRate = 60f };
            Quaternion rotation = Quaternion.AngleAxis(90f, Vector3.up);
            EditorCurveBinding[] bindings =
            {
                RootBinding("m_LocalPosition.x"), RootBinding("m_LocalPosition.y"), RootBinding("m_LocalPosition.z"),
                RootBinding("m_LocalRotation.x"), RootBinding("m_LocalRotation.y"), RootBinding("m_LocalRotation.z"),
                RootBinding("m_LocalRotation.w")
            };
            AnimationCurve[] curves =
            {
                AnimationCurve.Linear(0f, 0f, duration, horizontal),
                AnimationCurve.Linear(0f, 0f, duration, vertical),
                AnimationCurve.Linear(0f, 0f, duration, horizontal),
                AnimationCurve.Constant(0f, duration, rotation.x),
                AnimationCurve.Constant(0f, duration, rotation.y),
                AnimationCurve.Constant(0f, duration, rotation.z),
                AnimationCurve.Constant(0f, duration, rotation.w)
            };
            AnimationUtility.SetEditorCurves(clip, bindings, curves);
            return clip;
        }

        private static EditorCurveBinding RootBinding(string property)
        {
            return EditorCurveBinding.FloatCurve(Stage1HeroSetupMenu.RootBonePath, typeof(Transform), property);
        }

        private static AttackDefinition AttackAsset(string key)
        {
            return AssetDatabase.LoadAssetAtPath<AttackDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Attacks/" + key + ".asset");
        }

        private static void AssertGreatswordRoutes()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Weapons/shatteredSun.asset");
            for (int index = 0; index < 5; index++)
            {
                AttackDefinition windup = weapon.GetAttack(AttackRoute.Normal, index);
                Assert.That(windup, Is.Not.Null);
                Assert.That(windup.Normal.IsComboEnd, Is.EqualTo(index == 4));
                Assert.That(windup.Charge.IsComboEnd, Is.EqualTo(index == 4));
            }

            Assert.That(weapon.GetAttack(AttackRoute.Normal, 5), Is.Null);
            Move[] runs = { Move.GreatswordRunD, Move.GreatswordRunF, Move.GreatswordRunH };
            for (int index = 0; index < runs.Length; index++)
            {
                AttackDefinition run = weapon.GetAttack(AttackRoute.Run, index);
                Assert.That(run.MoveId, Is.EqualTo(runs[index]));
                Assert.That(weapon.GetAttack(AttackRoute.Quickstep, index), Is.SameAs(run));
                Assert.That(run.IsComboEnd, Is.EqualTo(index == 2));
                Assert.That(weapon.GetAttack(AttackRoute.Roll, index).Normal.IsComboEnd, Is.EqualTo(index == 2));
            }
        }

        private static void AssertRootWitness(AttackDefinition attack, Stage4MeleeData.MoveSpec row)
        {
            ReadOnlySpan<AttackDefinition.RootKey> keys = attack.LogicRootKeys;
            Assert.That(keys.Length, Is.EqualTo(row.RootCount), row.Key);
            int[] indices = { 0, keys.Length / 2, keys.Length - 1 };
            for (int index = 0; index < indices.Length; index++)
            {
                AttackDefinition.RootKey key = keys[indices[index]];
                int offset = index * 5;
                int[] actual = { key.TimeQ, key.XQ, key.YQ, key.ZQ, key.YawQ };
                CollectionAssert.AreEqual(row.RootWitness.AsSpan(offset, 5).ToArray(), actual, row.Key);
            }

            Assert.That(attack.EvaluateLogicRoot(attack.Duration + 1f), Is.EqualTo(keys[keys.Length - 1].Position));
        }

        private static string SealedSignature()
        {
            var result = new StringBuilder();
            string[] paths = Directory.GetFiles("Assets", "*", SearchOption.AllDirectories);
            Array.Sort(paths, StringComparer.Ordinal);
            foreach (string file in paths)
            {
                string path = file.Replace('\\', '/');
                if (!path.EndsWith(".cs", StringComparison.Ordinal) && !path.Contains("/Stage4/")
                    && !path.EndsWith("/Stage4.meta", StringComparison.Ordinal) && !path.Contains("_Stage4.")
                    && !path.StartsWith(Stage4WhiteboxSetupMenu.ScenePath, StringComparison.Ordinal)
                    && !path.Contains("/Stage4Rpg"))
                {
                    result.Append(path).Append(' ').AppendLine(Stage4StaticAssetImporter.HashFile(path));
                }
            }

            return result.ToString();
        }

        private static string[] GeneratedIds(string fingerprint)
        {
            var output = new List<string>();
            foreach (string row in fingerprint.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string path = row.Substring(0, row.LastIndexOf(' '));
                if (path.EndsWith(".meta", StringComparison.Ordinal) || !path.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (path == Stage4WhiteboxSetupMenu.ScenePath)
                {
                    output.Add(path + " " + AssetDatabase.AssetPathToGUID(path));
                    continue;
                }

                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId))
                    {
                        output.Add($"{path} {guid}/{localId}");
                    }
                }
            }

            output.Sort(StringComparer.Ordinal);
            return output.ToArray();
        }

        private static void AssertFullBag(Character hero)
        {
            var equipment = hero.Equipment;
            var bag = hero.Inventory;
            int empty = 0;
            for (int index = 0; index < bag.Capacity; index++)
            {
                if (bag.GetSlot(index).Count == 0)
                {
                    empty++;
                }
            }

            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.Wood, empty * 99) }), Is.True);
            Assert.That(bag.TryAddAll(new[] { new ItemStack(ItemId.StandardArrow, 1), new ItemStack(ItemId.CopperOre, 1) }), Is.False);
            Assert.That(bag.Count(ItemId.StandardArrow), Is.EqualTo(103));
            Assert.That(bag.Count(ItemId.CopperOre), Is.Zero);
            uint version = equipment.Current.Version;
            Assert.That(equipment.TryUnequip(EquipmentSlot.RightHand0), Is.False);
            Assert.That(equipment.Current.Right.Id, Is.EqualTo(ItemId.Sword));
            Assert.That(equipment.Current.Version, Is.EqualTo(version));
            Assert.That(bag.Count(ItemId.Wood), Is.EqualTo(empty * 99));
        }

        private static void AssertStage4Assets()
        {
            string json = File.ReadAllText(Stage4AssetSetupMenu.InputPath);
            Assert.That(Regex.IsMatch(json, @"""name""\s*:\s*""Interact""[^}]*""interactions""\s*:\s*"""""), Is.True);
            var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Stage4AssetSetupMenu.InputPath);
            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Stage3CombatSetupMenu.InputPath);
            Assert.That(input.FindAction("Player/Interact", true).id, Is.EqualTo(source.FindAction("Player/Interact", true).id));
            Assert.That(input.FindAction("Player/Interact", true).interactions ?? "", Is.Empty);
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.HeroPrefab);
            var dummy = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.DummyPrefab);
            Assert.That(hero.GetComponentsInChildren<CharacterModelComponent>(true).Length, Is.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterEquipmentComponent>().Length, Is.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterInventoryComponent>().Length, Is.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterFocusComponent>().Length, Is.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterRuneComponent>().Length, Is.EqualTo(1));
            Assert.That(hero.GetComponents<CharacterInteractionComponent>().Length, Is.EqualTo(1));
            Assert.That(LayerMask.NameToLayer("Stage4Interactable"), Is.InRange(8, 31));
            int platformLayer = LayerMask.NameToLayer("Stage4Platform");
            Assert.That(platformLayer, Is.InRange(8, 31));
            int platformBit = 1 << platformLayer;
            using var movementData = new SerializedObject(hero.GetComponent<CharacterMovementComponent>());
            using var climbData = new SerializedObject(hero.GetComponent<CharacterActionComponent>());
            var movementConfig = (MovementConfig)movementData.FindProperty("_config").objectReferenceValue;
            Assert.That(AssetDatabase.GetAssetPath(movementConfig), Is.EqualTo(Stage4AssetSetupMenu.ConfigFolder + "MovementConfig.asset"));
            Assert.That(movementConfig.GroundMask.value & platformBit, Is.EqualTo(platformBit));
            Assert.That(movementConfig.SolidMask.value & platformBit, Is.EqualTo(platformBit));
            Assert.That(hero.GetComponent<CharacterCombatComponent>().Config.StaticMask.value & platformBit, Is.EqualTo(platformBit));
            Assert.That(AssetDatabase.GetAssetPath(climbData.FindProperty("_climbConfig").objectReferenceValue),
                Is.EqualTo(Stage4AssetSetupMenu.ClimbConfigPath));
            Assert.That(AssetDatabase.FindAssets("t:RuneDefinition", new[] { Stage4AssetSetupMenu.ConfigFolder.TrimEnd('/') }).Length, Is.EqualTo(6));
            Assert.That(AssetDatabase.LoadAssetAtPath<AvatarMask>(Stage4AssetSetupMenu.ConfigFolder + "ReturnFail.mask"), Is.Not.Null);
            Assert.That(dummy.GetComponents<CharacterStatsComponent>().Length, Is.EqualTo(1));
            var statusConfig = AssetDatabase.LoadAssetAtPath<StatusEffectConfig>(Stage4AssetSetupMenu.StatusConfigPath);
            Assert.That(statusConfig, Is.Not.Null);
            Assert.That(statusConfig.FrostGrace.Duration, Is.EqualTo(30f));
            Assert.That(statusConfig.FrostGrace.RemoveOnDeath && !statusConfig.FrostGrace.IsNegative, Is.True);
            Assert.That(statusConfig.InfectionFlammable.Duration, Is.EqualTo(15f));
            Assert.That(statusConfig.InfectionFlammable.RemoveOnDeath && statusConfig.InfectionFlammable.IsNegative, Is.True);
            AssertStatusConfig(hero, statusConfig);
            AssertStatusConfig(dummy, statusConfig);
            AssertHUDAssembly();
            var animator = hero.GetComponentInChildren<Animator>(true);
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(AssetDatabase.GetAssetPath(animator.runtimeAnimatorController), Is.EqualTo(Stage4AssetSetupMenu.ControllerPath));
            var sword = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4StaticAssetImporter.ViewPath("bloodRustedSword"));
            Assert.That(sword.GetComponent<MeshRenderer>().sharedMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(sword.GetComponent<MeshFilter>().sharedMesh.bounds.size.y, Is.EqualTo(0.95f).Within(0.005f));
        }

        private static void AssertStatusConfig(GameObject prefab, StatusEffectConfig config)
        {
            var status = prefab.GetComponents<CharacterStatusEffectComponent>();
            Assert.That(status.Length, Is.EqualTo(1));
            using var serialized = new SerializedObject(status[0]);
            Assert.That(serialized.FindProperty("_config").objectReferenceValue, Is.SameAs(config));
        }

        private static void AssertHUDAssembly()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Stage4WhiteboxSetupMenu.ScenePath);
            try
            {
                GameObject root = Array.Find(scene.GetRootGameObjects(), item => item.name == "Stage 4 Exploration");
                Assert.That(root, Is.Not.Null);
                var views = root.GetComponentsInChildren<PlayerHUDView>(true);
                Assert.That(views.Length, Is.EqualTo(1));
                using var view = new SerializedObject(views[0]);
                Assert.That(view.FindProperty("_initialCharacter").objectReferenceValue, Is.Not.Null);
                Assert.That(view.FindProperty("_rally").objectReferenceValue, Is.Not.Null);
                Assert.That(view.FindProperty("_statusBars").arraySize, Is.EqualTo(4));
                Assert.That(view.FindProperty("_inventoryIcons").arraySize, Is.EqualTo(24));
                Assert.That(view.FindProperty("_shortcutIcons").arraySize, Is.EqualTo(4));
                Assert.That(root.GetComponentsInChildren<InteractableComponent>(true).Length, Is.EqualTo(39));
                Assert.That(root.transform.Find("Food and Chest/SmallChest"), Is.Not.Null);
                Assert.That(root.transform.Find("Food and Chest/Equal Priority Sphere"), Is.Not.Null);
                Assert.That(root.transform.Find("Tools and Resources/CuttableTree"), Is.Not.Null);
                Assert.That(root.transform.Find("Tools and Resources/CopperOre"), Is.Not.Null);
                Assert.That(root.transform.Find("Tools and Resources/DigSpot"), Is.Not.Null);
                Assert.That(root.GetComponentsInChildren<LadderComponent>(true).Length, Is.EqualTo(2));
                Assert.That(root.GetComponentsInChildren<MovingPlatformComponent>(true).Length, Is.EqualTo(5));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static ModifierDefinition MakeStatusModifier(int id, float duration, bool add, in StatModification stat)
        {
            var definition = ScriptableObject.CreateInstance<ModifierDefinition>();
            using var fields = new SerializedObject(definition);
            fields.FindProperty("_stableId").intValue = id;
            fields.FindProperty("_duration").floatValue = duration;
            fields.FindProperty("_stacking").intValue = add ? 1 : 0;
            Stage4ItemAssets.SetStats(fields.FindProperty("_stats"), new[] { stat });
            fields.ApplyModifiedPropertiesWithoutUndo();
            return definition;
        }

        private CharacterSimulationManager CreateManualSimulation(Character hero)
        {
            var driver = new GameObject("ManualDrive");
            driver.transform.SetParent(_world.transform);
            var manager = driver.AddComponent<CharacterSimulationManager>();
            manager.ManualDrive = true;
            manager.Configure(hero.Combat.Config);
            Assert.That(manager.Register(hero), Is.True);
            return manager;
        }

        private static void AssertResources(Character hero, float health, float focus)
        {
            hero.Stats.RebuildIfDirty();
            Assert.That(hero.Health.MaxHP, Is.EqualTo(health).Within(Tolerance));
            Assert.That(hero.Stats.EffectiveMaxFocus, Is.EqualTo(focus).Within(Tolerance));
        }

        private static Stage4StatsConfig ConversionConfig()
        {
            var config = ScriptableObject.CreateInstance<Stage4StatsConfig>();
            using var data = new SerializedObject(config);
            Stage4ItemAssets.SetStats(data.FindProperty("_baseStats"), new[]
            {
                new StatModification(StatType.MaxFocus, 120f, 0f, 0f),
                new StatModification(StatType.HealthCap, 0f, -0.20f, 0f),
                new StatModification(StatType.FocusCap, 0f, -0.50f, 0f),
                new StatModification(StatType.MaxStamina, 60f, 0f, 0f),
                new StatModification(StatType.EquipmentLoad, 170f, 0f, 0f)
            });
            data.ApplyModifiedPropertiesWithoutUndo();
            return config;
        }

        private Character CreateHero()
        {
            _world = new GameObject("Stage4 EditMode");
            var camera = new GameObject("相机");
            camera.transform.SetParent(_world.transform);
            camera.transform.SetPositionAndRotation(Origin + Vector3.up * 12f, Quaternion.Euler(75f, 0f, 0f));
            camera.AddComponent<Camera>();
            var cameraController = camera.AddComponent<CameraController>();
            var floor = new GameObject("地面") { layer = LayerMask.NameToLayer("WorldStatic") };
            floor.transform.SetParent(_world.transform);
            floor.transform.position = Origin + Vector3.down * 0.53f;
            floor.AddComponent<BoxCollider>().size = new Vector3(20f, 1f, 20f);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Stage4AssetSetupMenu.HeroPrefab);
            Character hero = Object.Instantiate(prefab, Origin, Quaternion.identity, _world.transform).GetComponent<Character>();
            using var controller = new SerializedObject(hero.GetComponent<PlayerController>());
            controller.FindProperty("_camera").objectReferenceValue = cameraController;
            controller.ApplyModifiedPropertiesWithoutUndo();
            hero.InitializeComponents();
            Assert.That(hero.IsInitialized, Is.True);
            Physics.SyncTransforms();
            Assert.That(hero.Motor.CalibrateOnFlatGround(), Is.True);
            return hero;
        }
    }
}
