using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction.Actions;
using Game.Items;
using Game.World;

namespace Game.Characters.Interaction
{
    [DisallowMultipleComponent]
    public sealed class CharacterInteractionComponent : CharacterComponentBase
    {
        private const float ProbeRadius = 3f;

        private const float SprintSuppression = 0.50f;

        private readonly Collider[] _overlaps = new Collider[Stage4World.InteractionCapacity];

        private readonly InteractableComponent[] _visited = new InteractableComponent[Stage4World.InteractionCapacity];

        private InteractableComponent _registeredWhisper;

        private int _layerMask;

        private double _sprintSuppressionRemaining;

        private ulong _toolExecutionId;

        private ItemId _toolItem;

        public event Action<InteractableComponent> FocusChanged;

        public event Action<Stage4Feedback> Feedback;

        public event Action<ItemId, ulong, bool> ToolVisualChanged;

        public InteractableComponent Current { get; private set; }

        public InteractableComponent RegisteredWhisper => IsRegistered(_registeredWhisper) ? _registeredWhisper : null;

        internal ulong ToolExecutionId => _toolExecutionId;

        internal ItemId ToolItem => _toolItem;

        internal bool SprintSuppressed { get; private set; }

        internal bool CanRespawn => !Owner.IsAlive && Owner.Actions.GetPresentationSnapshot().Combat.DeathFinished;

        protected override void OnInitialize()
        {
            _layerMask = LayerMask.GetMask("Stage4Interactable");
        }

        protected override void OnBindEvents()
        {
            Owner.Actions.Feedback += ForwardFeedback;
        }

        protected override void OnUnbindEvents()
        {
            Owner.Actions.Feedback -= ForwardFeedback;
        }

        public override void ResetComponent()
        {
            _sprintSuppressionRemaining = 0d;
            SprintSuppressed = false;
            EndToolVisual(_toolExecutionId);
            SetFocus(null);
        }

        public bool TryRespawn()
        {
            InteractableComponent whisper = RegisteredWhisper;
            if (!CanRespawn || whisper == null)
            {
                return false;
            }

            if (whisper.TryGetSafeSpawnPose(Owner, out Pose pose))
            {
                return Owner.Simulation.QueueRespawn(Owner, pose.position);
            }

            Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.BlockedDestination, ItemId.None);
            return false;
        }

        internal void Tick(float simDt)
        {
            SetFocus(FindFocus(Owner.Simulation?.World));
            SprintSuppressed = _sprintSuppressionRemaining > 0d || Owner.Actions.ActiveAction is InteractAction;
            if (SprintSuppressed)
            {
                Owner.Movement.SuppressSprintThisFrame();
                _sprintSuppressionRemaining = Math.Max(0d, _sprintSuppressionRemaining - simDt);
            }
        }

        internal bool TrySubmit(double inputTime)
        {
            InteractableComponent target = Current;
            if (target == null || !target.CanInteract(Owner))
            {
                return false;
            }

            if (Owner.Actions.ActiveAction is InteractAction current && current.TryExitChest(target))
            {
                return true;
            }

            Vector3 direction = target.Anchor - Owner.Motor.FootPosition;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 1e-8f)
            {
                direction = Owner.Rotation.Forward;
            }

            var command = new Stage4ActionCommand(ItemId.None, 0, 0, default, -1, null,
                target, target.StateVersion, targetGeneration: target.Generation);
            return Owner.Actions.TrySubmit(new ActionRequest(ActionRequestKind.Interact, DodgeVariant.None, ActionTypeFlags.Default,
                ActionConfig.InteractPriority, direction, inputTime, 0, default, command));
        }

        internal bool IsRegistered(InteractableComponent whisper)
        {
            return whisper != null && _registeredWhisper == whisper && whisper.IsInWorld(Owner);
        }

        internal void ApplyRestEffects(InteractableComponent whisper)
        {
            _registeredWhisper = whisper;
            Owner.StatusEffects?.ClearNegative();
            Owner.Health.ClearRally();
            Owner.Stats.RebuildIfDirty();
            Owner.Health.RestoreForRest();
            Owner.Stamina.RestoreForRest();
        }

        internal void SuppressSprint()
        {
            _sprintSuppressionRemaining = SprintSuppression;
            SprintSuppressed = true;
            Owner.Movement.SuppressSprintThisFrame();
        }

        internal ItemId ResolveTool(FarmToolType tool)
        {
            EquipmentSlot slot = tool switch
            {
                FarmToolType.Axe => EquipmentSlot.ToolAxe,
                FarmToolType.Pickaxe => EquipmentSlot.ToolPickaxe,
                _ => EquipmentSlot.ToolShovel
            };
            return Owner.Equipment.GetEquipped(slot)?.Id ?? Owner.Inventory.FindAvailableTool(tool);
        }

        internal void BeginToolVisual(ItemId item, ulong executionId)
        {
            _toolItem = item;
            _toolExecutionId = executionId;
            ToolVisualChanged?.Invoke(item, executionId, true);
        }

        internal void EndToolVisual(ulong executionId)
        {
            if (executionId != 0 && _toolExecutionId == executionId)
            {
                _toolItem = ItemId.None;
                _toolExecutionId = 0;
                ToolVisualChanged?.Invoke(ItemId.None, executionId, false);
            }
        }

        internal void ClearOnDeath() => ResetComponent();

        private InteractableComponent FindFocus(Stage4World world)
        {
            if (world == null)
            {
                return null;
            }

            int count = Physics.OverlapSphereNonAlloc(Owner.Motor.FootPosition, ProbeRadius, _overlaps,
                _layerMask, QueryTriggerInteraction.Collide);
            if (count == _overlaps.Length)
            {
                world.RecordInteractionOverflow();
                return null;
            }

            InteractableComponent best = null;
            int visited = 0;
            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlaps[i];
                _overlaps[i] = null;
                if (!world.TryGetInteractable(collider.GetInstanceID(), out InteractableComponent target)
                    || Array.IndexOf(_visited, target, 0, visited) >= 0)
                {
                    continue;
                }

                _visited[visited++] = target;
                if (target.CanInteract(Owner) && IsPreferred(target, best))
                {
                    best = target;
                }
            }

            Array.Clear(_visited, 0, visited);
            return best;
        }

        private bool IsPreferred(InteractableComponent target, InteractableComponent best)
        {
            return best == null || target.InteractionPriority > best.InteractionPriority
                || (target.InteractionPriority == best.InteractionPriority
                    && (target == Current || (best != Current && target.StableId < best.StableId)));
        }

        private void SetFocus(InteractableComponent target)
        {
            if (!ReferenceEquals(Current, target))
            {
                Current = target;
                if (!Owner.ResettingResources)
                {
                    FocusChanged?.Invoke(target);
                }
            }
        }

        private void ForwardFeedback(Stage4Feedback feedback) => Feedback?.Invoke(feedback);
    }
}
