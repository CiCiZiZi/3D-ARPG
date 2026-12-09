using UnityEngine;
using Game.Characters.Core;
using Game.Items;

namespace Game.Characters.Combat
{
    internal readonly struct DefenseSnapshot
    {
        public int StableId { get; }

        public uint LifeGeneration { get; }

        public ulong ActiveExecutionId { get; }

        public ActionRequestKind ActiveKind { get; }

        public CombatPresentationSnapshot.PhaseKind Phase { get; }

        public float ActionTime { get; }

        public Vector3 FootPosition { get; }

        public Vector3 Forward { get; }

        public bool IsInvincible { get; }

        public bool IsBlocking { get; }

        public ShieldDefinition Shield { get; }

        public float BodyArmor { get; }

        public float ShieldArmor { get; }

        public float PoiseDefense { get; }

        public float ActivePowerArmour { get; }

        internal DefenseSnapshot(int stableId, uint lifeGeneration, ulong activeExecutionId, ActionRequestKind activeKind,
            CombatPresentationSnapshot.PhaseKind phase, float actionTime, Vector3 footPosition,
            Vector3 forward, bool isInvincible, bool isBlocking, ShieldDefinition shield,
            float bodyArmor, float shieldArmor, float poiseDefense, float activePowerArmour)
        {
            StableId = stableId;
            LifeGeneration = lifeGeneration;
            ActiveExecutionId = activeExecutionId;
            ActiveKind = activeKind;
            Phase = phase;
            ActionTime = actionTime;
            FootPosition = footPosition;
            Forward = forward;
            IsInvincible = isInvincible;
            IsBlocking = isBlocking;
            Shield = shield;
            BodyArmor = bodyArmor;
            ShieldArmor = shieldArmor;
            PoiseDefense = poiseDefense;
            ActivePowerArmour = activePowerArmour;
        }

        public ulong ParryExecutionId => ActiveKind == ActionRequestKind.Parry ? ActiveExecutionId : 0;
    }
}
