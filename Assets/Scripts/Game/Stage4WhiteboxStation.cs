using System;
using UnityEngine;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Inventory;
using Game.Characters.Stats;
using Game.Items;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage4WhiteboxStation : MonoBehaviour
    {
        private const float FocusRadius = 1.50f;

        private const int FixtureSlowKey = 45;

        private const int ConversionFixtureId = 4701;

        private static readonly int[] ArmorMasks = { 8, 5, 10, 15 };

        private static readonly ItemId[] Armor = { ItemId.Helmet, ItemId.Armor, ItemId.Pants, ItemId.Gloves };

        private static readonly StatModification[] ConversionFixture =
        {
            new StatModification(StatType.MaxFocus, 20f, 0f, 0f),
            new StatModification(StatType.HealthCap, 0f, -0.20f, 0f),
            new StatModification(StatType.FocusCap, 0f, -0.50f, 0f)
        };

        private static readonly EquipmentSlot[] ToolSlots = { EquipmentSlot.ToolAxe, EquipmentSlot.ToolPickaxe, EquipmentSlot.ToolShovel };

        private static readonly ItemId[] Tools = { ItemId.CopperAxe, ItemId.CopperPickaxe, ItemId.CopperShovel };

        [Header("白模补给与复位")]
        [SerializeField] private Character _hero;

        [SerializeField] private Transform _initialSpawn;

        [SerializeField] private Transform _returnSpawn;

        [SerializeField] private Transform _equipmentSpawn;

        [SerializeField] private Transform _meleeSpawn;

        [SerializeField] private Transform _foodSpawn;

        [SerializeField] private Transform _toolSpawn;

        [SerializeField] private Transform _bombSpawn;

        [Header("爬边、梯子与平台")]
        [SerializeField] private Transform _climbSpawn;

        [SerializeField] private Transform _ladderTopSpawn;

        [SerializeField] private Transform _platformSpawn;

        [Header("回返点和训练靶")]
        [SerializeField] private GameObject _returnBlocker;

        [SerializeField] private Character[] _trainingTargets;

        [SerializeField] private Transform[] _trainingSpawns;

        private readonly ItemStack[] _storedTools = new ItemStack[Tools.Length];

        private int _filler;

        private bool _slow;

        private bool _toolsStored;

        private bool _shieldsRaised;

        private int _kit;

        private Transform _currentSpawn;

        public bool Perform(Character hero, StationCommand command)
        {
            if (hero != _hero || hero.Simulation == null)
            {
                return false;
            }

            switch (command)
            {
                case StationCommand.Focus:
                    return hero.IsAlive && (hero.Motor.FootPosition - transform.position).sqrMagnitude <= FocusRadius * FocusRadius
                        && hero.Focus.AddFocus(hero.Focus.MaxFocus) > 0f;
                case StationCommand.EquipmentKit:
                    return ApplyArmorKit(hero.Equipment, ArmorMasks[_kit]);
                case StationCommand.ResetActor:
                    return MoveTo(_initialSpawn, true);
                case StationCommand.ToggleInfiniteArrows:
                    hero.Inventory.SetInfiniteArrows(!hero.Inventory.InfiniteArrows);
                    return true;
                case StationCommand.ResetWorldFixture:
                    hero.Simulation.World.Showcase?.StopShowcase();
                    ResetFixtures(hero.Simulation);
                    return true;
                default:
                    return false;
            }
        }

        public void RespawnAtWhisper()
        {
            _hero.Simulation?.World?.Showcase?.StopShowcase();
            _hero.Interaction.TryRespawn();
        }

        public void ResetTraining() => Perform(_hero, StationCommand.ResetActor);

        public void ResetHere() => MoveTo(_currentSpawn != null ? _currentSpawn : _initialSpawn, true);

        public void ToggleInfiniteArrows() => Perform(_hero, StationCommand.ToggleInfiniteArrows);

        public void ResetWorldFixture() => Perform(_hero, StationCommand.ResetWorldFixture);

        public void VisitArrival() => MoveTo(_initialSpawn, false);

        public void VisitReturnWhisper() => MoveTo(_returnSpawn, false);

        public void VisitEquipment() => MoveTo(_equipmentSpawn, false);

        public void VisitMelee() => MoveTo(_meleeSpawn, false);

        public void VisitFood() => MoveTo(_foodSpawn, false);

        public void VisitTools() => MoveTo(_toolSpawn, false);

        public void VisitBombs() => MoveTo(_bombSpawn, false);

        public void VisitClimb() => MoveTo(_climbSpawn, false);

        public void VisitLadderTop() => MoveTo(_ladderTopSpawn, false);

        public void VisitPlatforms() => MoveTo(_platformSpawn, false);

        public void SelectEquipmentKit(int kit)
        {
            if ((uint)kit < ArmorMasks.Length)
            {
                _kit = kit;
                Perform(_hero, StationCommand.EquipmentKit);
            }
        }

        public void ToggleScarletConversion()
        {
            CharacterEquipmentComponent equipment = _hero.Equipment;
            int index = (int)EquipmentSlot.Ring0;
            int free = -1;
            for (; index <= (int)EquipmentSlot.Ring2; index++)
            {
                ItemDefinition item = equipment.GetEquipped((EquipmentSlot)index);
                if (item?.Id == ItemId.ScarletRing)
                {
                    break;
                }

                if (item == null && free < 0)
                {
                    free = index;
                }
            }

            bool changed = index <= (int)EquipmentSlot.Ring2
                ? equipment.TryUnequip((EquipmentSlot)index)
                : equipment.TryEquip(free >= 0 ? (EquipmentSlot)free : EquipmentSlot.Ring1, ItemId.ScarletRing);
            if (changed && _hero.Stats.TrySetModifier(ConversionFixtureId, 1, ConversionFixture))
            {
                _hero.Stats.RebuildIfDirty();
            }
        }

        public void ToggleReturnBlocker() => _returnBlocker.SetActive(!_returnBlocker.activeSelf);

        public void SwapRuneTargetIds() => _hero.Simulation.ExchangeTrainingIds(_trainingTargets[0], _trainingTargets[1]);

        public void IssueTrainingAttack()
        {
            var controller = (TrainingDummyController)_trainingTargets[0].Controller;
            controller.SetTarget(_hero);
            controller.Issue(TrainingDummyController.TrainingCommand.Light);
        }

        public void ToggleTrainingShields()
        {
            _shieldsRaised = !_shieldsRaised;
            TrainingDummyController.TrainingCommand command = _shieldsRaised
                ? TrainingDummyController.TrainingCommand.RaiseShield : TrainingDummyController.TrainingCommand.ReleaseShield;
            ((TrainingDummyController)_trainingTargets[3].Controller).Issue(command);
            ((TrainingDummyController)_trainingTargets[4].Controller).Issue(command);
        }

        public void TogglePlatforms()
        {
            Stage4World world = _hero.Simulation.World;
            world.SetPlatformsPaused(!world.PlatformsPaused);
        }

        public void ToggleSlow()
        {
            _slow = !_slow;
            if (_slow)
            {
                _hero.Movement.SetSpeedMultiplier(FixtureSlowKey, 0.70f);
            }
            else
            {
                _hero.Movement.RemoveSpeedMultiplier(FixtureSlowKey);
            }
        }

        public void DrainStamina()
        {
            _hero.Stamina.SpendBlockImpact(_hero.Stamina.CurrentStamina);
            _hero.Stamina.FreezeRecovery(0.50f);
        }

        public void ToggleFullBag()
        {
            CharacterInventoryComponent bag = _hero.Inventory;
            if (_filler > 0)
            {
                ClearBagFiller();
                return;
            }

            int count = 0;
            for (int i = 0; i < bag.Capacity; i++)
            {
                ItemStack stack = bag.GetSlot(i);
                if (stack.Item is ItemId.None or ItemId.Wood)
                {
                    count += 99 - stack.Count;
                }
            }

            Span<ItemStack> fill = stackalloc ItemStack[1];
            fill[0] = new ItemStack(ItemId.Wood, count);
            if (bag.TryAddAll(fill))
            {
                _filler = count;
            }
        }

        public void ToggleTools()
        {
            CharacterInventoryComponent bag = _hero.Inventory;
            if (_toolsStored)
            {
                if (bag.TryAddAll(_storedTools))
                {
                    Array.Clear(_storedTools, 0, _storedTools.Length);
                    _toolsStored = false;
                }

                return;
            }

            for (int i = 0; i < Tools.Length; i++)
            {
                _hero.Equipment.TryUnequip(ToolSlots[i]);
                int removed = bag.RemoveAvailable(Tools[i], bag.Count(Tools[i]));
                _storedTools[i] = new ItemStack(Tools[i], removed);
                _toolsStored |= removed > 0;
            }
        }

        internal bool PrepareShowcase(Transform spawn)
        {
            ClearBagFiller();
            if (_toolsStored)
            {
                ToggleTools();
            }

            CharacterSimulationManager simulation = _hero.Simulation;
            simulation.World.ResetWorldFixture();
            _returnBlocker.SetActive(false);
            ResetTrainingTargets(simulation);
            return QueueVisit(spawn, true);
        }

        internal bool VisitForShowcase(Transform spawn) => QueueVisit(spawn, false);

        internal void ClearBagFiller()
        {
            if (_filler > 0)
            {
                _hero.Inventory.RemoveAvailable(ItemId.Wood, _filler);
                _filler = 0;
            }
        }

        internal void ClearScarletConversionFixture()
        {
            if (_hero.Stats.RemoveModifier(ConversionFixtureId, 1))
            {
                _hero.Stats.RebuildIfDirty();
            }
        }

        internal void ResetTrainingTargets(CharacterSimulationManager simulation)
        {
            _shieldsRaised = false;
            for (int i = 0; i < _trainingTargets.Length; i++)
            {
                if (_trainingTargets[i].Simulation != simulation)
                {
                    continue;
                }

                PlaceTrainingTarget(_trainingTargets[i], _trainingSpawns[i]);
            }
        }

        internal void PlaceTrainingTarget(Character target, Transform spawn)
        {
            CharacterSimulationManager simulation = _hero.Simulation;
            simulation.QueueReset(target);
            simulation.QueueStationVisit(target, spawn);
        }

        private bool MoveTo(Transform spawn, bool reset)
        {
            _hero.Simulation?.World?.Showcase?.StopShowcase();
            return QueueVisit(spawn, reset);
        }

        private bool QueueVisit(Transform spawn, bool reset)
        {
            if (_hero.Simulation == null || (!reset && !_hero.IsAlive) || !_hero.Motor.CanOccupyFootPose(spawn.position))
            {
                return false;
            }

            if (reset)
            {
                _slow = false;
                _hero.Simulation.QueueReset(_hero);
            }

            _currentSpawn = spawn;
            _hero.Simulation.QueueStationVisit(_hero, spawn);
            return true;
        }

        private static bool ApplyArmorKit(CharacterEquipmentComponent equipment, int mask)
        {
            Span<ItemId> armor = stackalloc ItemId[Armor.Length];
            for (int i = 0; i < armor.Length; i++)
            {
                armor[i] = (mask & (1 << i)) != 0 ? Armor[i] : ItemId.None;
            }

            return equipment.TryApplyTrainingArmor(armor);
        }

        private void ResetFixtures(CharacterSimulationManager simulation)
        {
            simulation.World.ResetWorldFixture();
            _returnBlocker.SetActive(false);
            if (_trainingTargets[0].StableId > _trainingTargets[1].StableId)
            {
                SwapRuneTargetIds();
            }

            ResetTrainingTargets(simulation);
        }

        public enum StationCommand
        {
            Focus,
            EquipmentKit,
            ResetActor,
            ToggleInfiniteArrows,
            ResetWorldFixture
        }
    }
}
