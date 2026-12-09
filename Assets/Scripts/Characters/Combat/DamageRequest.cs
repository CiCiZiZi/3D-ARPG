using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    internal readonly struct DamageRequest
    {
        public Character Attacker { get; }

        public Character Target { get; }

        public uint AttackerGeneration { get; }

        public uint TargetGeneration { get; }

        public ulong ActionExecutionId { get; }

        public int SubDamageId { get; }

        public float SampleTime { get; }

        public Vector3 TravelDirection { get; }

        public Vector3 AttackerFoot { get; }

        public Vector3 TargetFoot { get; }

        public float WeaponBaseDamage { get; }

        public float MoveCompoundingMod { get; }

        public float PoiseDamage { get; }

        public float ExtraStagger { get; }

        public float KickbackMulti { get; }

        public bool Parryable { get; }

        public bool BreaksBlock { get; }

        public bool Knockdown { get; }

        public float KnockUpSpeed { get; }

        public bool IsCharged { get; }

        public PayloadKind Kind { get; }

        public int ParentSequence { get; }

        internal RpgStrikeSnapshot Strike { get; }

        internal DamageDelivery Delivery => Strike.Delivery;

        internal DamageSchool School => Delivery == DamageDelivery.Legacy ? DamageSchool.Physical : Strike.School;

        internal DamageFlags Flags => Strike.Flags;

        internal DamageRequest(Character attacker, Character target, uint attackerGeneration, uint targetGeneration,
            ulong actionExecutionId, int subDamageId, float sampleTime, Vector3 travelDirection,
            Vector3 attackerFoot, Vector3 targetFoot, float weaponBaseDamage, float moveCompoundingMod,
            float poiseDamage, float extraStagger, float kickbackMulti, bool parryable,
            bool breaksBlock, bool knockdown, float knockUpSpeed, bool isCharged, PayloadKind kind,
            int parentSequence)
            : this(attacker, target, attackerGeneration, targetGeneration, actionExecutionId, subDamageId, sampleTime,
                travelDirection, attackerFoot, targetFoot, weaponBaseDamage, moveCompoundingMod, poiseDamage,
                extraStagger, kickbackMulti, parryable, breaksBlock, knockdown, knockUpSpeed, isCharged, kind, parentSequence, default)
        {
        }

        internal DamageRequest(Character attacker, Character target, uint attackerGeneration, uint targetGeneration,
            ulong actionExecutionId, int subDamageId, float sampleTime, Vector3 travelDirection,
            Vector3 attackerFoot, Vector3 targetFoot, float weaponBaseDamage, float moveCompoundingMod,
            float poiseDamage, float extraStagger, float kickbackMulti, bool parryable, bool breaksBlock,
            bool knockdown, float knockUpSpeed, bool isCharged, PayloadKind kind, int parentSequence, in RpgStrikeSnapshot strike)
        {
            Strike = strike;
            Attacker = attacker;
            Target = target;
            AttackerGeneration = attackerGeneration;
            TargetGeneration = targetGeneration;
            ActionExecutionId = actionExecutionId;
            SubDamageId = subDamageId;
            SampleTime = sampleTime;
            TravelDirection = travelDirection;
            AttackerFoot = attackerFoot;
            TargetFoot = targetFoot;
            WeaponBaseDamage = weaponBaseDamage;
            MoveCompoundingMod = moveCompoundingMod;
            PoiseDamage = poiseDamage;
            ExtraStagger = extraStagger;
            KickbackMulti = kickbackMulti;
            Parryable = parryable;
            BreaksBlock = breaksBlock;
            Knockdown = knockdown;
            KnockUpSpeed = knockUpSpeed;
            IsCharged = isCharged;
            Kind = kind;
            ParentSequence = parentSequence;
        }

        internal enum PayloadKind
        {
            Primary,
            BlockRecoil,
            ParryStagger,
            StatusCascade = 3
        }
    }
}
