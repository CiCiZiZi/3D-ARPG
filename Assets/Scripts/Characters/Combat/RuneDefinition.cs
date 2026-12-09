using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Items;

namespace Game.Characters.Combat
{
    public sealed class RuneDefinition : ScriptableObject
    {
        [Header("符文与时间轴")]
        [SerializeField] private RuneKind _kind;

        [SerializeField] private ItemId _requiredWeapon;

        [SerializeField] private float _focusCost;

        [SerializeField] private float _duration;

        [SerializeField] private float _anchor;

        [SerializeField] private float _activeStart;

        [SerializeField] private float _recoveryStart;

        [SerializeField] private float _dodgeCancelStart;

        [SerializeField] private float _actionCancelStart;

        [Header("战斗载荷")]
        [SerializeField] private AttackDefinition _attack;

        [SerializeField] private DamageSchool _school;

        [SerializeField] private float _moveCompoundingMod;

        [SerializeField] private float _poiseDamageOffset;

        [SerializeField] private float _kickbackMulti;

        [SerializeField] private bool _knockdown;

        [SerializeField] private float _powerArmour;

        [Header("原始打断窗")]
        [SerializeField] private ActionConfig.Window[] _originalWindows = Array.Empty<ActionConfig.Window>();

        public RuneKind Kind => _kind;

        public ItemId RequiredWeapon => _requiredWeapon;

        public float FocusCost => _focusCost;

        public float Duration => _duration;

        public float Anchor => _anchor;

        public AttackDefinition Attack => _attack;

        public DamageSchool School => _school;

        public float MoveCompoundingMod => _moveCompoundingMod;

        public float PoiseDamageOffset => _poiseDamageOffset;

        public float KickbackMulti => _kickbackMulti;

        public bool Knockdown => _knockdown;

        public float PowerArmour => _powerArmour;

        public float ActiveStart => _activeStart;

        public float RecoveryStart => _recoveryStart;

        public float DodgeCancelStart => _dodgeCancelStart;

        public float ActionCancelStart => _actionCancelStart;

        internal ReadOnlySpan<ActionConfig.Window> OriginalWindows => _originalWindows;

        public enum RuneKind
        {
            ChargeStrike = 0,
            FireDash = 1,
            BreakerThrust = 2,
            FireSlam = 3,
            Return = 4,
            Heal = 5
        }
    }
}
