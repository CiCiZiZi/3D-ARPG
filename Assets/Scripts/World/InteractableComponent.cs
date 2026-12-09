using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Inventory;
using Game.Items;

namespace Game.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SphereCollider))]
    public sealed class InteractableComponent : MonoBehaviour, IInteractable
    {
        internal const float WhisperRadius = 98304f / 65536f;

        internal const float WhisperAnchor = 115780f / 65536f;

        internal const float WhisperDuration = 129979f / 65536f;

        internal const float ChestCone = 4307111f / 65536f;

        internal const float ChestOpenEnter = 120149f / 65536f;

        internal const float ChestOpenExit = 32768f / 65536f;

        internal const float ChestGrabEnter = 57890f / 65536f;

        internal const float ChestGrabExit = 55705f / 65536f;

        internal const float PickupRadius = 1f;

        internal const float PickupDuration = 1f;

        internal const float PickupAnchor = 0.50f;

        internal const float MaximumResourceHp = 4f;

        internal const float ToolDamage = 2f;

        private const double WhisperCooldown = 98304d / 65536d;

        private const float NonToolMultiplier = 131f / 65536f;

        internal static readonly Vector3 ChestHalfSize = new Vector3(1f, 0.5f, 1.5f);

        private static readonly ItemStack[] ChestLoot =
        {
            new ItemStack(ItemId.MushroomSoup, 2),
            new ItemStack(ItemId.StandardArrow, 6)
        };

        [Header("交互与资源配置")]
        [SerializeField] private Stage4World _world;

        [SerializeField] private int _stableId;

        [SerializeField] private InteractionKind _kind;

        [SerializeField] private Transform _spawn;

        [SerializeField] private bool _requiresLineOfSight;

        [SerializeField] private FarmToolType _resourceTool = FarmToolType.NoTool;

        [SerializeField] private GameObject _view;

        private SphereCollider _trigger;

        private double _availableAt;

        private ItemId _pickupItem;

        public int StableId => _stableId;

        public int InteractionPriority => Kind == InteractionKind.Pickup ? 1 : 0;

        public Vector3 Anchor => transform.position;

        public uint StateVersion { get; private set; } = 1;

        public InteractionKind Kind => _kind;

        internal uint Generation { get; private set; } = 1;

        internal bool Activated { get; private set; }

        internal float CooldownRemaining => Mathf.Max(0f, (float)(_availableAt - _world.InteractionClock));

        internal ChestState Chest { get; private set; }

        internal FarmToolType ResourceTool => _resourceTool;

        internal bool IgnoreNonToolDamage => _resourceTool != FarmToolType.Axe;

        internal float ResourceHp { get; private set; } = MaximumResourceHp;

        internal ItemId PickupItem => _pickupItem;

        private void Awake()
        {
            _trigger = GetComponent<SphereCollider>();
        }

        private void OnEnable()
        {
            if (_world != null)
            {
                _world.RegisterInteractable(this, _trigger.GetInstanceID());
            }
        }

        private void OnDisable()
        {
            if (_world != null)
            {
                _world.UnregisterInteractable(this, _trigger.GetInstanceID());
            }
        }

        public bool CanInteract(Character actor)
        {
            if (actor == null || !actor.IsAlive || !CanContinue(actor))
            {
                return false;
            }

            return Kind switch
            {
                InteractionKind.Whisper => CooldownRemaining <= 0f,
                InteractionKind.Chest => Chest != ChestState.Empty,
                InteractionKind.ResourceNode => ResourceHp > 0f,
                InteractionKind.Pickup => _pickupItem != ItemId.None,
                _ => false
            };
        }

        internal bool IsInWorld(Character actor)
        {
            return isActiveAndEnabled && _world != null && actor.Simulation != null && actor.Simulation.World == _world
                && actor.gameObject.scene == gameObject.scene && _world.HasInteractable(this);
        }

        internal bool CanContinue(Character actor)
        {
            return IsInWorld(actor) && Contains(actor.Motor.FootPosition, actor.Rotation.Forward)
                && (!_requiresLineOfSight || _world.HasInteractionSight(actor, this));
        }

        internal bool Contains(Vector3 foot, Vector3 forward)
        {
            Vector3 toward = Anchor - foot;
            if (Kind == InteractionKind.Chest)
            {
                Vector3 local = Quaternion.Inverse(transform.rotation) * toward;
                if (Mathf.Abs(local.x) > ChestHalfSize.x || Mathf.Abs(local.y) > ChestHalfSize.y
                    || Mathf.Abs(local.z) > ChestHalfSize.z)
                {
                    return false;
                }

                return WithinCone(toward, forward, ChestCone);
            }

            float radius = Kind switch
            {
                InteractionKind.Whisper => WhisperRadius,
                InteractionKind.Pickup => PickupRadius,
                _ => _resourceTool == FarmToolType.Axe ? WhisperRadius : 2f
            };
            return toward.sqrMagnitude <= radius * radius && (Kind != InteractionKind.ResourceNode
                || WithinCone(toward, forward, _resourceTool == FarmToolType.Pickaxe ? 60f : 90f));
        }

        internal bool TryGetSafeSpawnPose(Character actor, out Pose pose)
        {
            pose = default;
            if (Kind != InteractionKind.Whisper || !IsInWorld(actor) || _spawn == null || !actor.Motor.CanOccupyFootPose(_spawn.position))
            {
                return false;
            }

            pose = new Pose(_spawn.position, _spawn.rotation);
            return true;
        }

        internal bool TryCommit(Character actor, uint version, ulong executionId, int phase)
        {
            if (Kind != InteractionKind.Whisper || phase != (Activated ? 1 : 0)
                || actor.Interaction == null || !CanCommit(actor, version, executionId))
            {
                return false;
            }

            Activated = true;
            _availableAt = _world.InteractionClock + WhisperCooldown;
            StateVersion++;
            actor.Interaction.ApplyRestEffects(this);
            return true;
        }

        internal bool TryOpenChest(Character actor, uint version, ulong executionId)
        {
            if (Kind != InteractionKind.Chest || Chest != ChestState.Closed || !CanCommit(actor, version, executionId))
            {
                return false;
            }

            Chest = ChestState.OpenHasLoot;
            StateVersion++;
            return true;
        }

        internal bool TryTakeLoot(Character actor, uint version, ulong executionId)
        {
            if (!CanCommit(actor, version, executionId))
            {
                return false;
            }

            if (Kind == InteractionKind.Pickup)
            {
                bool pickedUp = TryStorePickup(actor.Inventory);
                if (pickedUp)
                {
                    SetPickup(ItemId.None, Anchor);
                    actor.Inventory.PublishCurrent();
                }

                return pickedUp;
            }

            if (Kind != InteractionKind.Chest || Chest != ChestState.OpenHasLoot
                || !actor.Inventory.TryAddAll(ChestLoot, false))
            {
                return false;
            }

            Chest = ChestState.Empty;
            StateVersion++;
            actor.Inventory.PublishCurrent();
            return true;
        }

        internal bool TryApplyResourceDamage(in ResourceImpactRequest impact)
        {
            if (Kind != InteractionKind.ResourceNode || Generation != impact.Generation || !(ResourceHp > 0f))
            {
                return false;
            }

            float damage = ResolveResourceDamage(in impact);
            if (!(damage > 0f))
            {
                return false;
            }

            float remaining = Mathf.Max(0f, ResourceHp - damage);
            if (remaining == 0f && !_world.TrySpawnPickup(DropItem(), Anchor))
            {
                return false;
            }

            ResourceHp = remaining;
            if (remaining == 0f)
            {
                StateVersion++;
                SetView(false);
            }

            return true;
        }

        internal void SetPickup(ItemId item, Vector3 position)
        {
            if (item != ItemId.None)
            {
                transform.position = position;
            }

            _pickupItem = item;
            _trigger.enabled = item != ItemId.None;
            SetView(_trigger.enabled);
            StateVersion++;
            Generation++;
        }

        internal void ResetFixture()
        {
            if (Kind == InteractionKind.Pickup)
            {
                SetPickup(ItemId.None, Anchor);
                return;
            }

            Activated = false;
            _availableAt = 0d;
            Chest = ChestState.Closed;
            ResourceHp = MaximumResourceHp;
            SetView(true);
            StateVersion++;
            Generation++;
        }

        private static bool WithinCone(Vector3 toward, Vector3 forward, float fullAngle)
        {
            toward.y = 0f;
            forward.y = 0f;
            return toward.sqrMagnitude == 0f || Vector3.Dot(toward.normalized, forward.normalized)
                >= Mathf.Cos(fullAngle * 0.5f * Mathf.Deg2Rad);
        }

        private bool CanCommit(Character actor, uint version, ulong executionId)
        {
            return version == StateVersion && executionId != 0 && actor.Actions.ActiveExecutionId == executionId
                && actor.Actions.ActiveAction.Request.Stage4.Target == this
                && actor.Actions.ActiveAction.Request.Kind == ActionRequestKind.Interact && actor.Motor.Supported && CanInteract(actor);
        }

        private bool TryStorePickup(CharacterInventoryComponent inventory)
        {
            Span<ItemStack> loot = stackalloc ItemStack[1];
            loot[0] = new ItemStack(_pickupItem, 1);
            return inventory.TryAddAll(loot, false);
        }

        private float ResolveResourceDamage(in ResourceImpactRequest impact)
        {
            if (impact.Tool != ItemId.None)
            {
                return impact.Actor.Equipment.FindItem(impact.Tool)?.CollectionTool == _resourceTool ? ToolDamage : 0f;
            }

            return IgnoreNonToolDamage ? 0f : impact.RawDamage * NonToolMultiplier;
        }

        private ItemId DropItem() => _resourceTool switch
        {
            FarmToolType.Axe => ItemId.Wood,
            FarmToolType.Pickaxe => ItemId.CopperOre,
            _ => ItemId.ExcavatedLoot
        };

        private void SetView(bool visible)
        {
            if (_view != null)
            {
                _view.SetActive(visible);
            }
        }

        internal enum ChestState
        {
            Closed,
            OpenHasLoot,
            Empty
        }
    }
}
