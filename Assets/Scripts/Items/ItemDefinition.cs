using System;
using UnityEngine;
using Game.Characters.Equipment;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.World;

namespace Game.Items
{
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("物品与槽位")]
        [SerializeField] private ItemId _id;

        [SerializeField] private ItemKind _kind;

        [SerializeField] private float _weight;

        [SerializeField] private int _maxItemsInStack = 99;

        [Header("手持与工具")]
        [SerializeField] private HandType _handType;

        [SerializeField] private int _weaponClass;

        [SerializeField] private int _weaponType;

        [SerializeField] private int _quiverType;

        [SerializeField] private WeaponDefinition _weapon;

        [SerializeField] private ShieldDefinition _shield;

        [SerializeField] private ShieldDefinition _holdProfile;

        [SerializeField] private bool _glow;

        [SerializeField] private float _torchRaiseDuration;

        [SerializeField] private FarmToolType _collectionTool = FarmToolType.NoTool;

        [Header("表现")]
        [SerializeField] private GameObject _view;

        [SerializeField] private Sprite _icon;

        [Header("物品参数")]
        [SerializeField] private UseProfile _use;

        [SerializeField] private BowProfile _bow;

        [SerializeField] private StatModification.Serialized[] _modifiers = Array.Empty<StatModification.Serialized>();

        [SerializeField] private StatsConversionFlags _conversion;

        private StatModification[] _decodedModifiers;

        public ItemId Id => _id;

        public ItemKind Kind => _kind;

        public HandType HandType => _handType;

        public int WeaponClass => _weaponClass;

        public int WeaponType => _weaponType;

        public int QuiverType => _quiverType;

        public float Weight => _weight;

        public int MaxItemsInStack => _maxItemsInStack;

        public WeaponDefinition Weapon => _weapon;

        public ShieldDefinition Shield => _shield;

        public ShieldDefinition HoldProfile => _holdProfile;

        public bool Glow => _glow;

        public float TorchRaiseDuration => _torchRaiseDuration;

        public FarmToolType CollectionTool => _collectionTool;

        public GameObject View => _view;

        public Sprite Icon => _icon;

        public UseProfile Use => _use;

        public BowProfile Bow => _bow;

        public ReadOnlySpan<StatModification> Modifiers => _decodedModifiers ??= StatModification.Serialized.Decode(_modifiers);

        public StatsConversionFlags Conversion => _conversion;

        private void OnValidate()
        {
            _decodedModifiers = null;
        }

        public bool Accepts(EquipmentSlot slot)
        {
            if (Kind == ItemKind.Tool)
            {
                return slot switch
                {
                    EquipmentSlot.ToolAxe => CollectionTool == FarmToolType.Axe,
                    EquipmentSlot.ToolPickaxe => CollectionTool == FarmToolType.Pickaxe,
                    EquipmentSlot.ToolShovel => CollectionTool == FarmToolType.Shovel,
                    _ => false
                };
            }

            if (Kind != ItemKind.Equipment)
            {
                return false;
            }

            return slot switch
            {
                EquipmentSlot.Head => Id == ItemId.Helmet,
                EquipmentSlot.Chest => Id == ItemId.Armor,
                EquipmentSlot.Legs => Id == ItemId.Pants,
                EquipmentSlot.Hands => Id == ItemId.Gloves,
                >= EquipmentSlot.LeftHand0 and <= EquipmentSlot.LeftHand2 =>
                    HandType is HandType.Shield or HandType.OffHandWeapon or HandType.Quiver,
                >= EquipmentSlot.RightHand0 and <= EquipmentSlot.RightHand2 =>
                    HandType is HandType.OneHandedMeleeWeapon or HandType.TwoHandedMeleeWeapon or HandType.RangedMainHandWeapon,
                >= EquipmentSlot.Ring0 and <= EquipmentSlot.Ring2 => Id is >= ItemId.AgilityRing and <= ItemId.SolaceRing,
                _ => false
            };
        }

        public enum ItemKind
        {
            Equipment = 0,
            Tool,
            Food,
            Consumable,
            Ammo,
            Resource
        }

        [Serializable]
        public struct UseProfile
        {
            [SerializeField] private float _duration;

            [SerializeField] private float _anchor;

            [SerializeField] private float _movementMultiplier;

            [SerializeField] private float _recoveryMultiplier;

            [SerializeField] private float _directHeal;

            [SerializeField] private bool _allowMovement;

            [SerializeField] private ModifierDefinition _modifier;

            [SerializeField] private ProjectileKind _projectile;

            public float Duration => _duration;

            public float Anchor => _anchor;

            public float MovementMultiplier => _movementMultiplier;

            public float RecoveryMultiplier => _recoveryMultiplier;

            public float DirectHeal => _directHeal;

            public bool AllowMovement => _allowMovement;

            public ModifierDefinition Modifier => _modifier;

            public ProjectileKind Projectile => _projectile;
        }

        [Serializable]
        public struct BowProfile
        {
            [SerializeField] private float _windup;

            [SerializeField] private float _resolve;

            [SerializeField] private float _chargedResolve;

            [SerializeField] private float _release;

            [SerializeField] private float _chargedRelease;

            [SerializeField] private float _quickDuration;

            [SerializeField] private float _quickRelease;

            [SerializeField] private float _followDuration;

            [SerializeField] private float _followRelease;

            [SerializeField] private float _targetSmoothTime;

            [SerializeField] private float _smoothTime;

            [SerializeField] private float _maxYawSpeed;

            [SerializeField] private float _chargeSpeed;

            [SerializeField] private ProjectileKind _projectile;

            public float Windup => _windup;

            public float Resolve => _resolve;

            public float ChargedResolve => _chargedResolve;

            public float Release => _release;

            public float ChargedRelease => _chargedRelease;

            public float QuickDuration => _quickDuration;

            public float QuickRelease => _quickRelease;

            public float FollowDuration => _followDuration;

            public float FollowRelease => _followRelease;

            public float TargetSmoothTime => _targetSmoothTime;

            public float SmoothTime => _smoothTime;

            public float MaxYawSpeed => _maxYawSpeed;

            public float ChargeSpeed => _chargeSpeed;

            public ProjectileKind Projectile => _projectile;
        }
    }
}
