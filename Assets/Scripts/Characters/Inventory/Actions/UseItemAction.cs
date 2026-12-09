using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Interaction;
using Game.Characters.Presentation;
using Game.Characters.Stats;
using Game.Items;
using Game.World;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;

namespace Game.Characters.Inventory.Actions
{
    internal sealed class UseItemAction : CharacterAction, IStaminaRecoveryModifyingAction
    {
        private const int ItemMovementKey = 3;

        private const float StartDuration = 19f / 60f;

        private const float MaximumAim = 1.25f;

        private const float QueueWindow = 0.10f;

        private ItemDefinition _item;

        private ProjectileSystem _pool;

        private InventoryReservation _reservedItem;

        private InventoryReservation _stagedItem;

        private ProjectileLease _bomb;

        private ProjectileLease _stagedBomb;

        private float _throwAt;

        private float _queueStart;

        private bool _releaseObserved;

        private bool _resolved;

        protected override float Duration => IsBomb ? _item.Use.Duration + (_throwAt - StartDuration) : _item.Use.Duration;

        internal override RpgPresentationSnapshot RpgPresentation
        {
            get
            {
                if (!IsBomb)
                {
                    return new RpgPresentationSnapshot(ExecutionId, Phase.ItemCommit, _item.Id, Elapsed, Duration, Elapsed / Duration);
                }

                if (float.IsFinite(_throwAt))
                {
                    return new RpgPresentationSnapshot(ExecutionId, Phase.ItemCommit, _item.Id, Elapsed - _throwAt,
                        Duration - _throwAt, (Elapsed - _throwAt) / (Duration - _throwAt));
                }

                return Elapsed < StartDuration
                    ? new RpgPresentationSnapshot(ExecutionId, Phase.ItemStart, _item.Id, Elapsed, StartDuration, Elapsed / StartDuration)
                    : new RpgPresentationSnapshot(ExecutionId, Phase.ItemAim, _item.Id, Elapsed - StartDuration,
                        MaximumAim - StartDuration, (Elapsed - StartDuration) / (MaximumAim - StartDuration));
            }
        }

        private bool IsBomb => _item.Use.Projectile == ProjectileKind.Bomb;

        private ItemId Weapon => Owner.Equipment.Current.Right?.Id ?? ItemId.None;

        internal UseItemAction(Character owner) : base(owner)
        {
        }

        public float GetStaminaRecoveryMultiplier(float actionTime) => _item.Use.RecoveryMultiplier;

        public override bool AllowsActionQueueing(float actionTime) =>
            actionTime >= _queueStart && actionTime < Duration;

        public override bool CanInterruptByAction(ActionTypeFlags incomingType, float actionTime) =>
            (incomingType & (ActionTypeFlags.Dodge | ActionTypeFlags.QuickDodge)) != 0;

        internal override bool TryReserveStartup(in ActionRequest request, ulong executionId)
        {
            CharacterInventoryComponent inventory = Owner.Inventory;
            ItemId item = request.Stage4.Item;
            if (!inventory.TryReserve(item, executionId, out _stagedItem))
            {
                return false;
            }

            ProjectileSystem pool = Owner.Simulation.World.Projectiles;
            if (item == ItemId.ConcussiveBomb
                && !pool.TryReserve(ProjectileKind.Bomb, Owner, Owner.LifeGeneration, executionId, out _stagedBomb))
            {
                ReleaseStartup(executionId);
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.PoolFull, item);
                return false;
            }

            return true;
        }

        internal override void CommitStartup(ulong executionId)
        {
            _pool = Owner.Simulation.World.Projectiles;
            _reservedItem = _stagedItem;
            _bomb = _stagedBomb;
            _stagedItem = default;
            _stagedBomb = default;
        }

        internal override void ReleaseStartup(ulong executionId)
        {
            if (_stagedItem.ExecutionId == executionId)
            {
                Owner.Inventory.Release(in _stagedItem);
                Owner.Simulation.World.Projectiles.Release(in _stagedBomb);
                _stagedItem = default;
                _stagedBomb = default;
            }
        }

        internal override void ObserveControl()
        {
            if (IsBomb && !float.IsFinite(_throwAt))
            {
                Stage4InputFrame input = Owner.Controller.CurrentInput.Stage4;
                _releaseObserved |= (input.Held & Stage4InputFrame.Buttons.UseQuick) == 0
                    || input.ItemPressId != Request.Stage4.PressId;
            }
        }

        protected override bool MeetsStartConditions(in ActionRequest request)
        {
            Stage4ActionCommand command = request.Stage4;
            CharacterInventoryComponent inventory = Owner.Inventory;
            if (!Owner.Motor.Supported || Owner.Motor.IsSourceFalling || Owner.Simulation?.World == null
                || !MatchesShortcut(in command, inventory) || !inventory.HasAvailable(command.Item))
            {
                return false;
            }

            ItemDefinition item = Owner.Equipment.FindItem(command.Item);
            if (item == null || item.Kind is not (ItemDefinition.ItemKind.Food or ItemDefinition.ItemKind.Consumable)
                || !(item.Use.Duration > 0f) || !(item.Use.Anchor > 0f))
            {
                return false;
            }

            if (item.Kind == ItemDefinition.ItemKind.Food && inventory.FoodCooldownRemaining > 0f)
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.FoodOnCooldown, item.Id,
                    remaining: inventory.FoodCooldownRemaining);
                return false;
            }

            if (item.Id == ItemId.FlamescaleOil && !ValidOilWeapon(Weapon))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.WrongWeapon, item.Id);
                return false;
            }

            if (item.Use.Projectile == ProjectileKind.Bomb && !Owner.Simulation.World.Projectiles.HasCapacity(ProjectileKind.Bomb))
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.PoolFull, item.Id);
                return false;
            }

            return item.Use.Modifier == null || Owner.StatusEffects.CanApply(item.Use.Modifier, ModifierSource(item));
        }

        protected override void OnStart(in ActionRequest request)
        {
            _item = Owner.Equipment.FindItem(request.Stage4.Item);
            _throwAt = float.PositiveInfinity;
            _queueStart = Duration - QueueWindow;
            _releaseObserved = _resolved = false;
            ObserveControl();
        }

        protected override void PrepareStep(float simDt)
        {
            if (!IsBomb || float.IsFinite(_throwAt) || !Owner.Motor.Supported || Owner.Motor.IsSourceFalling)
            {
                return;
            }

            float releaseAt = _releaseObserved ? Mathf.Clamp(Elapsed, StartDuration, MaximumAim) : MaximumAim;
            if (Elapsed + simDt >= releaseAt)
            {
                _throwAt = releaseAt;
                _queueStart = Duration - QueueWindow;
                Direction = ResolveAim();
            }
        }

        protected override void Tick(float simDt)
        {
            if (!Owner.Motor.Supported || Owner.Motor.IsSourceFalling)
            {
                Owner.Actions.CancelCurrent(ActionCancelReason.LostGround);
                return;
            }

            ApplyMovement();
            float anchor = IsBomb ? _item.Use.Anchor + (_throwAt - StartDuration) : _item.Use.Anchor;
            if (!_resolved && StepEndTime >= anchor)
            {
                _resolved = true;
                CommitItem(IsBomb ? Mathf.Max(0f, anchor - Elapsed) / StepRate : 0f);
            }
        }

        protected override void OnEnd() => ReturnReservations();

        protected override void OnCancel(ActionCancelReason reason) => ReturnReservations();

        private static bool MatchesShortcut(in Stage4ActionCommand command, CharacterInventoryComponent inventory)
        {
            int index = command.QuickSlot;
            return index == -1 ? inventory.FoodSlot == command.Item && inventory.FoodSlotRevision == command.ShortcutRevision
                : (uint)index < 3 && inventory.SelectedQuickIndex == index && inventory.GetQuickSlot(index) == command.Item
                    && inventory.GetQuickSlotRevision(index) == command.ShortcutRevision;
        }

        private static bool ValidOilWeapon(ItemId item) => item is ItemId.Sword or ItemId.Greatsword;

        private ItemId ModifierSource(ItemDefinition item) => item.Id == ItemId.FlamescaleOil ? Weapon : item.Id;

        private Vector3 ResolveAim()
        {
            ITargetable target = Owner.Targeting?.HardTarget;
            if (target != null && target.IsAlive && target.IsTargetable)
            {
                Vector3 toward = target.AimPoint.position - Owner.Simulation.StartFoot(Owner);
                toward.y = 0f;
                if (toward.sqrMagnitude > 1e-8f)
                {
                    return toward.normalized;
                }
            }

            return Owner.Controller is PlayerController player && player.AimWorldDirection.sqrMagnitude > 1e-8f
                ? player.AimWorldDirection : Owner.Rotation.Forward;
        }

        private void ApplyMovement()
        {
            if (IsBomb && !float.IsFinite(_throwAt))
            {
                Owner.Movement.LimitSpeedThisFrame(10f);
            }
            else if (_item.Use.AllowMovement && !IsBomb)
            {
                Owner.Movement.SetActionSpeedMultiplierThisFrame(ItemMovementKey, _item.Use.MovementMultiplier);
                Owner.Movement.SuppressSprintThisFrame();
            }
            else
            {
                Owner.Movement.BlockMoveThisFrame();
                Owner.Movement.SetActionSpeedMultiplierThisFrame(ItemMovementKey, 0f);
                if (IsBomb)
                {
                    Owner.Rotation.BlockTurnThisFrame();
                }
            }
        }

        private void CommitItem(float frameOffset)
        {
            CharacterInventoryComponent inventory = Owner.Inventory;
            ItemDefinition.UseProfile use = _item.Use;
            ItemId source = ModifierSource(_item);
            if (_reservedItem.ExecutionId != ExecutionId || !inventory.CanCommit(in _reservedItem))
            {
                ReturnReservations();
                return;
            }

            if (use.Modifier != null && !Owner.StatusEffects.CanApply(use.Modifier, source))
            {
                if (_item.Id == ItemId.FlamescaleOil && !ValidOilWeapon(source))
                {
                    Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.WrongWeapon, _item.Id);
                }

                ReturnReservations();
                return;
            }

            if (IsBomb && !_pool.TryLaunchBomb(in _bomb, Direction, frameOffset))
            {
                ReturnReservations();
                return;
            }

            inventory.Commit(in _reservedItem, false);
            _reservedItem = default;
            _bomb = default;
            if (use.Modifier != null)
            {
                Owner.StatusEffects.TryApply(use.Modifier, source);
            }

            if (_item.Kind == ItemDefinition.ItemKind.Food)
            {
                inventory.StartFoodCooldown();
            }

            if (use.DirectHeal > 0f)
            {
                Owner.Health.Heal(Owner.Stats.GetStat(StatType.Healing, use.DirectHeal));
            }

            inventory.PublishCurrent();
            if (IsBomb)
            {
                _pool.PublishCurrent();
            }
        }

        private void ReturnReservations()
        {
            _pool.Release(in _bomb);
            Owner.Inventory.Release(in _reservedItem);
            _reservedItem = default;
            _bomb = default;
        }
    }
}
