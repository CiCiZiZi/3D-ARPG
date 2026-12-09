using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;

namespace Game.Items
{
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Header("血锈直剑")]
        [SerializeField] private float _baseDamage = 14f;

        [SerializeField] private float _basePoiseDamage = 78643f * AttackDefinition.Q;

        [SerializeField] private float _baseAttackStaminaCost = 13.5f;

        [SerializeField] private int _damageSchool = 9;

        [SerializeField] private bool _defaultParryable = true;

        [SerializeField] private float _focusGainOnHit;

        [SerializeField] private float _startupFreeze = -1f;

        [SerializeField] private GameObject _weaponView;

        [SerializeField] private string _socketName = "RightHandWeaponSocket";

        [Header("刀刃判定盒")]
        [SerializeField] private Vector3 _bladeHalfExtents = new Vector3(3538f, 41156f, 1310f) * AttackDefinition.Q;

        [SerializeField] private Vector3 _bladeLocalCenter = Vector3.up * (12189f * AttackDefinition.Q);

        [SerializeField] private bool _extendToOwner = true;

        [SerializeField] private float _extendToOwnerFactor = 0.75f;

        [SerializeField] private bool _projectColliderToGround = true;

        [Header("直剑反应时长")]
        [SerializeField] private float _recoiledDuration = 1.099991f;

        [SerializeField] private float _parriedDuration = 1.566666f;

        [SerializeField] private float[] _recoilFallbackDurations = { 0.933319f, 1.100311f, 1.083328f, 1.416656f };

        [Header("路线槽与普通、蓄力覆盖")]
        [SerializeField] private bool _usesMeleeRoutes = true;

        [SerializeField] private int _normalRouteLength = 3;

        [SerializeField] private bool _offhandOnly;

        [SerializeField] private Slot[] _normal =
        {
            new Slot(0, 0f, 1f),
            new Slot(6553, 0f, 1f),
            new Slot(13107, 1f, 1f)
        };

        [SerializeField] private Slot[] _run =
        {
            new Slot(0, 0f, 1.5f),
            new Slot(6553, 0f, 1.5f),
            new Slot(13107, 1f, 1.5f)
        };

        [SerializeField] private Slot[] _quickstep =
        {
            new Slot(0, 0f, 1.5f),
            new Slot(6553, 0f, 1.5f),
            new Slot(39321, 0f, 1.5f)
        };

        [SerializeField] private Slot[] _roll =
        {
            new Slot(),
            new Slot(-13107, 0f, 1f),
            new Slot(-6553, 0f, 1.5f)
        };

        public float BaseDamage => _baseDamage;

        public float BasePoiseDamage => _basePoiseDamage;

        public float BaseAttackStaminaCost => _baseAttackStaminaCost;

        public int DamageSchool => _damageSchool;

        public bool DefaultParryable => _defaultParryable;

        public float FocusGainOnHit => _focusGainOnHit;

        internal float StartupFreeze => _startupFreeze;

        public GameObject WeaponView => _weaponView;

        public string SocketName => _socketName;

        public Vector3 BladeHalfExtents => _bladeHalfExtents;

        public Vector3 BladeLocalCenter => _bladeLocalCenter;

        public bool ExtendToOwner => _extendToOwner;

        public float ExtendToOwnerFactor => _extendToOwnerFactor;

        public bool ProjectColliderToGround => _projectColliderToGround;

        public float RecoiledDuration => _recoiledDuration;

        public float ParriedDuration => _parriedDuration;

        public ReadOnlySpan<float> RecoilFallbackDurations => _recoilFallbackDurations;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogWarning("武器定义需要有效的刀盒、视图、三段路线及打击覆盖。", this);
            }
        }

        public bool IsValid()
        {
            if (!ActionConfig.IsNonNegative(BaseDamage) || !ActionConfig.IsNonNegative(BasePoiseDamage)
                || !ActionConfig.IsNonNegative(BaseAttackStaminaCost) || DamageSchool < 0 || WeaponView == null
                || string.IsNullOrWhiteSpace(SocketName) || !CombatConfig.Positive(BladeHalfExtents.x)
                || !CombatConfig.Positive(BladeHalfExtents.y) || !CombatConfig.Positive(BladeHalfExtents.z)
                || !float.IsFinite(BladeLocalCenter.sqrMagnitude) || !ActionConfig.IsUnit(ExtendToOwnerFactor)
                || !CombatConfig.Positive(RecoiledDuration) || !CombatConfig.Positive(ParriedDuration)
                || RecoilFallbackDurations.Length != 4)
            {
                return false;
            }

            foreach (float duration in RecoilFallbackDurations)
            {
                if (!CombatConfig.Positive(duration))
                {
                    return false;
                }
            }

            return ActionConfig.IsNonNegative(FocusGainOnHit)
                && float.IsFinite(_startupFreeze) && _startupFreeze >= -1f
                && (!_usesMeleeRoutes || (ValidSlots(_normal, _normalRouteLength)
                    && (_offhandOnly || (ValidSlots(_run, 3) && ValidSlots(_quickstep, 3) && ValidSlots(_roll, 3)))));
        }

        public AttackDefinition GetAttack(AttackRoute route, int index)
        {
            return GetSlot(route, index)?.Attack;
        }

        public bool TryGetEffectiveStrikeData(AttackRoute route, int index, bool charged, int trackIndex,
            out AttackDefinition.StrikeData strike)
        {
            strike = default;
            Slot slot = GetSlot(route, index);
            AttackDefinition entry = slot?.Attack;
            if (entry == null)
            {
                return false;
            }

            AttackDefinition attack = entry.IsWindup ? (charged ? entry.Charge : entry.Normal) : entry;
            if (attack == null || !attack.TryGetTrack(trackIndex, out AttackDefinition.HitTrack track))
            {
                return false;
            }

            strike = track.UseAlternateStrikeData ? track.AlternateStrikeData : slot.Resolve(attack, charged);
            return true;
        }

        private Slot GetSlot(AttackRoute route, int index)
        {
            if (!_usesMeleeRoutes)
            {
                return null;
            }

            Slot[] slots;
            switch (route)
            {
                case AttackRoute.Normal when !_offhandOnly:
                case AttackRoute.Offhand when _offhandOnly:
                    slots = _normal;
                    break;
                case AttackRoute.Run:
                    slots = _run;
                    break;
                case AttackRoute.Quickstep:
                    slots = _quickstep;
                    break;
                case AttackRoute.Roll:
                    slots = _roll;
                    break;
                default:
                    return null;
            }

            return slots != null && (uint)index < slots.Length ? slots[index] : null;
        }

        private static bool ValidSlots(Slot[] slots, int count)
        {
            if (count <= 0 || slots == null || slots.Length != count)
            {
                return false;
            }

            foreach (Slot slot in slots)
            {
                if (slot == null || !slot.IsValid())
                {
                    return false;
                }
            }

            return true;
        }

        [Serializable]
        private sealed class Slot
        {
            [SerializeField] private AttackDefinition _attack;

            [SerializeField] private bool _override;

            [SerializeField] private AttackDefinition.StrikeSettings _strike = new AttackDefinition.StrikeSettings();

            [SerializeField] private bool _chargeOverride;

            [SerializeField] private AttackDefinition.StrikeSettings _chargeStrike = new AttackDefinition.StrikeSettings();

            internal AttackDefinition Attack => _attack;

            internal Slot()
            {
                _override = false;
            }

            internal Slot(int modifierQ, float poiseOffset, float kick)
            {
                _override = true;
                _strike = new AttackDefinition.StrikeSettings(modifierQ, poiseOffset, kick);
            }

            internal AttackDefinition.StrikeData Resolve(AttackDefinition attack, bool charged)
            {
                if (charged)
                {
                    return _chargeOverride ? _chargeStrike.Value : attack.BaseStrike;
                }

                return _override ? _strike.Value : attack.BaseStrike;
            }

            internal bool IsValid()
            {
                return _attack != null && _attack.IsValid() && (!_override || (_strike != null && _strike.Value.IsValid()))
                    && (!_chargeOverride || (_chargeStrike != null && _chargeStrike.Value.IsValid()));
            }
        }
    }
}
