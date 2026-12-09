using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Items;
using Game.World;
using Stage4Buttons = Game.Characters.Controllers.Stage4InputFrame.Buttons;

namespace Game.Characters.Controllers
{
    // 接收 PlayerInputComponent 整理好的玩家输入，根据摄像机方向计算角色的世界移动方向，然后把移动指令交给 CharacterMovementComponent。
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerInputComponent))]
    public sealed class PlayerController : CharacterControllerBase
    {
        [Header("场景相机")]
        [SerializeField] private CameraController _camera;

        private PlayerInputComponent _input;

        private CharacterMovementComponent _movement;

        private Camera _aimCamera;

        private bool _usesStage2;

        private bool _inventoryOpen;

        private Vector3 _lastMoveDirection;

        private double _lastMoveTime = double.NegativeInfinity;

        public event Action<bool> InventoryOpenChanged;

        public bool InventoryOpen => _inventoryOpen;

        internal Vector3 AimWorldDirection { get; private set; }

        protected override void OnInitialize()
        {
            _input = GetComponent<PlayerInputComponent>();
            _movement = Owner.Movement;
            _usesStage2 = Owner.Actions != null || Owner.Stamina != null || Owner.Targeting != null;
            _input.ConfigureStage2Input(Owner.Actions?.DodgeConfig);
            if (Owner.Combat != null)
            {
                _input.ConfigureStage3Input(Owner.Combat.Config);
            }

            if (Owner.Equipment != null)
            {
                _input.ConfigureStage4Input();
            }

            if (_movement != null && _movement.Config != null)
            {
                _input.SetSprintThreshold(_movement.Config.WalkRunInputThreshold);
            }

            if (_camera == null && Camera.main != null)
            {
                _camera = Camera.main.GetComponent<CameraController>();
            }

            if (_camera == null)
            {
                Debug.LogError($"{name} 缺少 {nameof(CameraController)}。", this);
                enabled = false;
            }
            else if (Owner.Equipment != null)
            {
                _aimCamera = _camera.GetComponent<Camera>();
            }
        }

        public override void ResetComponent()
        {
            ClearPendingInput();
            _input.ResetInputState();
        }

        public void SetInventoryOpen(bool open)
        {
            if (open)
            {
                Owner.Actions?.ClearPendingRequest();
            }

            if (_inventoryOpen != open)
            {
                _inventoryOpen = open;
                InventoryOpenChanged?.Invoke(open);
            }
        }

        public override void Tick(float rawDt, float simDt)
        {
            CurrentInput = _input.Sample(rawDt);
            Vector2 axis = CurrentInput.MoveAxis;
            float magnitude = axis.magnitude;
            WorldMoveDirection = magnitude > _movement.Config.SlowWalkInputThreshold
                ? (_camera.PlanarRight * axis.x + _camera.PlanarForward * axis.y).normalized
                : Vector3.zero;
            if (!_usesStage2)
            {
                _movement.SetMoveIntent(WorldMoveDirection, magnitude, CurrentInput.RunHeld, CurrentInput.StealthRequested);
            }
            else if (WorldMoveDirection.sqrMagnitude > 1e-8f)
            {
                _lastMoveDirection = WorldMoveDirection;
                _lastMoveTime = CurrentInput.InputTime;
            }
        }

        internal override void ClearPendingInput()
        {
            base.ClearPendingInput();
            SetInventoryOpen(false);
            _input.RebuildBaseline();
            _lastMoveTime = double.NegativeInfinity;
            _lastMoveDirection = Vector3.zero;
            AimWorldDirection = Vector3.zero;
        }

        internal override void PostTargetingTick(float simDt)
        {
            if (!_usesStage2)
            {
                return;
            }

            CharacterStaminaComponent stamina = Owner.Stamina;
            if (Owner.Equipment != null)
            {
                if (simDt > 0f)
                {
                    ProcessStage4Input();
                }

                ReadAimDirection();
            }

            if (_inventoryOpen)
            {
                stamina?.SetRunButtonHeld(false);
                _movement.SetMoveIntent(Vector3.zero, 0f, false, false);
                return;
            }

            bool suppressSprint = Owner.Interaction != null && Owner.Interaction.SprintSuppressed;
            stamina?.SetRunButtonHeld(CurrentInput.SprintButtonHeld && !suppressSprint);
            float magnitude = CurrentInput.MoveAxis.magnitude;
            CharacterTargetingComponent targeting = Owner.Targeting;
            bool sprint = !suppressSprint && CurrentInput.RunHeld && magnitude > _movement.Config.WalkRunInputThreshold
                && !CurrentInput.IsBlockingRun(targeting != null && targeting.HasHostileTarget)
                && (stamina == null || (!stamina.DisableRun && (stamina.InfiniteStamina || stamina.CurrentStamina > 0f)));
            if (sprint && CurrentInput.StealthRequested)
            {
                _input.ConsumeSprintStealthCancel();
                CurrentInput = _input.Current;
            }

            _movement.SetMoveIntent(WorldMoveDirection, magnitude, sprint, CurrentInput.StealthRequested);
            targeting?.SubmitFacingIntent(sprint);
            if (Owner.Actions != null)
            {
                if (Owner.Combat != null)
                {
                    SubmitCombatInput(Owner.Actions, sprint);
                }

                if ((CurrentInput.Stage4.Pressed & Stage4Buttons.Interact) != 0)
                {
                    SubmitInteractionOrClimb(Owner.Actions);
                }

                SubmitItemInput(Owner.Actions);
                SubmitInputRequests(Owner.Actions);
                TryQueueAutomaticClimb(Owner.Actions, simDt);
                Owner.Actions.TryQueueAutomaticJump(simDt);
            }
        }

        private void SubmitInteractionOrClimb(CharacterActionComponent actions)
        {
            if (Owner.Interaction?.Current != null)
            {
                Owner.Interaction.TrySubmit(CurrentInput.InputTime);
                return;
            }

            if (actions.ClimbConfig == null || Owner.Motor.Mode != LocomotionMode.Grounded || !Owner.Motor.Supported)
            {
                return;
            }

            Stage4World world = Owner.Simulation?.World;
            if (world != null && ((CurrentInput.SprintButtonHeld && world.TryPlanLadder(Owner, true, out ClimbPlan ladder))
                || world.TryPlanLadder(Owner, false, out ladder)))
            {
                SubmitClimb(actions, in ladder, ActionConfig.ClimbPriority);
            }
            else if (Owner.Motor.TryFindClimbEdge(ClimbDirection(), out ClimbPlan edge))
            {
                SubmitClimb(actions, in edge, ActionConfig.ClimbPriority);
            }
        }

        private void TryQueueAutomaticClimb(CharacterActionComponent actions, float simDt)
        {
            if (simDt <= 0f || actions.ClimbConfig == null || actions.ActiveAction != null
                || (actions.PendingRequest.HasValue && actions.PendingRequest.Value.Priority > ActionConfig.AutoClimbPriority)
                || Owner.Motor.Mode != LocomotionMode.Grounded || !Owner.Motor.Supported)
            {
                return;
            }

            Vector3 direction = ClimbDirection();
            float forward = Vector3.Dot(WorldMoveDirection, direction) * CurrentInput.MoveAxis.magnitude;
            if (forward >= ClimbConfig.DirectionThreshold && Owner.Motor.TryFindClimbEdge(direction, out ClimbPlan edge)
                && edge.TargetFoot.y - edge.StartFoot.y <= ClimbConfig.AutoHeight)
            {
                SubmitClimb(actions, in edge, ActionConfig.AutoClimbPriority);
            }
        }

        private Vector3 ClimbDirection()
        {
            return Owner.Motor.TryGetWallDirection(out Vector3 direction) ? direction : Owner.Rotation.Forward;
        }

        private void SubmitClimb(CharacterActionComponent actions, in ClimbPlan plan, int priority)
        {
            var command = new Stage4ActionCommand(default, -1, null, 0, 0, 0, default, in plan);
            actions.TrySubmit(new ActionRequest(ActionRequestKind.Climb, DodgeVariant.None, ActionTypeFlags.Stunt,
                priority, -plan.Outward, CurrentInput.InputTime, 0, default, command));
        }

        private void SubmitItemInput(CharacterActionComponent actions)
        {
            CharacterInventoryComponent inventory = Owner.Inventory;
            if (inventory == null)
            {
                return;
            }

            Stage4InputFrame input = CurrentInput.Stage4;
            if ((input.Pressed & Stage4Buttons.UseFood) != 0)
            {
                SubmitItem(actions, inventory.FoodSlot, -1, inventory.FoodSlotRevision, 0);
            }

            if ((input.Pressed & Stage4Buttons.UseQuick) != 0)
            {
                int index = inventory.SelectedQuickIndex;
                SubmitItem(actions, inventory.GetQuickSlot(index), index, inventory.GetQuickSlotRevision(index), input.ItemPressId);
            }
        }

        private void SubmitItem(CharacterActionComponent actions, ItemId item, int quickSlot, uint revision, uint pressId)
        {
            if (item != ItemId.None)
            {
                var command = new Stage4ActionCommand(item, 0, pressId, default, -1, null,
                    quickSlot: quickSlot, shortcutRevision: revision);
                actions.TrySubmit(new ActionRequest(ActionRequestKind.UseItem, DodgeVariant.None, ActionTypeFlags.Default,
                    ActionConfig.UseItemPriority, Owner.Rotation.Forward, CurrentInput.InputTime, 0, default, command));
            }
        }

        private void ProcessStage4Input()
        {
            Stage4Buttons pressed = CurrentInput.Stage4.Pressed;
            if ((pressed & Stage4Buttons.Inventory) != 0)
            {
                SetInventoryOpen(!_inventoryOpen);
            }

            if (!_inventoryOpen)
            {
                Owner.Equipment.TryCycle((pressed & Stage4Buttons.CycleRight) != 0, (pressed & Stage4Buttons.CycleLeft) != 0);
                if ((pressed & Stage4Buttons.DebugFocus) != 0)
                {
                    Owner.Simulation?.World?.FocusStation?.Perform(Owner, Stage4WhiteboxStation.StationCommand.Focus);
                }
            }
        }

        private void ReadAimDirection()
        {
            Vector3 aim = CurrentInput.Stage4.AimWorldDirection;
            Vector2 stick = _input.AimStick;
            if (aim.sqrMagnitude == 0f && stick.sqrMagnitude > 1e-8f)
            {
                aim = _camera.PlanarRight * stick.x + _camera.PlanarForward * stick.y;
            }
            else if (aim.sqrMagnitude == 0f && _input.HasAimScreenPoint && _aimCamera != null)
            {
                Vector3 foot = Owner.Motor.FootPosition;
                Ray ray = _aimCamera.ScreenPointToRay(_input.AimScreenPoint);
                var plane = new Plane(Vector3.up, foot + Vector3.up * 1.35f);
                if (plane.Raycast(ray, out float distance))
                {
                    aim = ray.GetPoint(distance) - foot;
                }
            }

            aim.y = 0f;
            AimWorldDirection = aim.sqrMagnitude > 1e-8f ? aim.normalized : Vector3.zero;
        }

        private void SubmitCombatInput(CharacterActionComponent actions, bool sprint)
        {
            CombatInputFrame frame = CurrentInput.Combat;
            if (!frame.BlockHeld || frame.OffhandReleased)
            {
                actions.ReleasePendingBlock();
            }

            Vector3 direction = WorldMoveDirection.sqrMagnitude > 0f ? WorldMoveDirection : Owner.Rotation.Forward;
            if (Owner.Targeting != null && Owner.Targeting.TryGetTargetOffset(out Vector3 target) && target.sqrMagnitude > 0f)
            {
                direction = target.normalized;
            }

            Stage4InputFrame rpg = CurrentInput.Stage4;
            if (rpg.RuneSlot >= 0 && (rpg.Pressed & PlayerInputComponent.RuneButtons) != 0)
            {
                Owner.Runes?.TrySubmit(rpg.RuneSlot, direction, CurrentInput.InputTime);
            }

            bool isBow = Owner.Equipment?.Current.Right?.Id == ItemId.ShortBow;
            bool aimRequested = isBow && ((rpg.Pressed | rpg.Held) & Stage4Buttons.Aim) != 0;
            if (isBow && (rpg.Pressed & Stage4Buttons.Aim) != 0)
            {
                actions.SubmitBowAim(rpg.AimPressId, CurrentInput.InputTime, direction);
            }

            if ((rpg.Pressed & Stage4Buttons.OffhandAttack) != 0)
            {
                actions.SubmitOffhandAttack(CurrentInput.InputTime, direction, null);
            }

            for (int i = 0; i < frame.EdgeCount; i++)
            {
                CombatInputFrame.Edge edge = frame.GetEdge(i);
                if (!aimRequested && (edge.Kind & CombatInputFrame.EdgeKind.AttackPressed) != 0)
                {
                    actions.SubmitAttack(sprint, edge.AttackPressId, edge.RawTime, direction, null);
                }

                if ((edge.Kind & CombatInputFrame.EdgeKind.ParryPressed) != 0
                    && (!Owner.Combat.SuppressReleasedOffhandParry
                        || (edge.Kind & CombatInputFrame.EdgeKind.DedicatedParryPressed) != 0))
                {
                    actions.TrySubmit(new ActionRequest(ActionRequestKind.Parry, DodgeVariant.None, ActionTypeFlags.Parry,
                        ActionConfig.ParryPriority, direction, edge.RawTime, 0));
                }

                if ((edge.Kind & CombatInputFrame.EdgeKind.BlockReleased) != 0)
                {
                    actions.ReleasePendingBlock();
                }

                if (frame.BlockHeld && (edge.Kind & CombatInputFrame.EdgeKind.BlockPressed) != 0)
                {
                    actions.TrySubmit(new ActionRequest(ActionRequestKind.Block, DodgeVariant.None, ActionTypeFlags.Block,
                        ActionConfig.BlockPriority, direction, edge.RawTime, 0));
                }
            }
        }

        private void SubmitInputRequests(CharacterActionComponent actions)
        {
            if (CurrentInput.ManualJumpPressed && actions.AllowsManualJump)
            {
                Vector3 direction = WorldMoveDirection.sqrMagnitude > 1e-8f ? WorldMoveDirection : Owner.Rotation.Forward;
                actions.TrySubmit(new ActionRequest(ActionRequestKind.ManualJump, DodgeVariant.None, ActionTypeFlags.Default,
                    ActionConfig.ManualJumpPriority, direction, CurrentInput.InputTime, 0));
            }

            if (!(CurrentInput.TapReleased || CurrentInput.DedicatedDodgePressed) || Owner.WeightClass == WeightClass.Encumbered)
            {
                return;
            }

            bool hasRecentInput = CurrentInput.InputTime - _lastMoveTime < actions.DodgeConfig.UseLastValidMoveInputWindowForQuickstep;
            Vector3 facing = WorldMoveDirection.sqrMagnitude > 1e-8f ? WorldMoveDirection
                : (hasRecentInput ? _lastMoveDirection : -Owner.Rotation.Forward);
            if (actions.ActiveAction is DodgeAction active && active.CanDerive(facing, CurrentInput.InputTime))
            {
                actions.TrySubmit(new ActionRequest(ActionRequestKind.FastRollFromQuickStep, DodgeVariant.FastRoll,
                    ActionTypeFlags.Dodge, ActionConfig.DerivedRollPriority, facing, CurrentInput.InputTime, active.ExecutionId));
                return;
            }

            DodgeVariant variant = Owner.WeightClass == WeightClass.Fast ? DodgeVariant.QuickStep
                : (Owner.WeightClass == WeightClass.Heavy ? DodgeVariant.FatRoll : DodgeVariant.NormalRoll);
            ActionTypeFlags type = variant == DodgeVariant.QuickStep ? ActionTypeFlags.QuickDodge : ActionTypeFlags.Dodge;
            actions.TrySubmit(new ActionRequest(ActionRequestKind.Dodge, variant, type, ActionConfig.DodgePriority,
                facing, CurrentInput.InputTime, 0));
        }
    }
}
