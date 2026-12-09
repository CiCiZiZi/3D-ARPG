using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    internal readonly struct HitReactionRequest
    {
        public CombatPresentationSnapshot.ReactionKind Kind { get; }

        public HitDirection Direction { get; }

        public Vector3 TravelDirection { get; }

        public int PoiseLevel { get; }

        public float KickDistance { get; }

        public float KnockUpSpeed { get; }

        public float Duration { get; }

        public Character Source { get; }

        public ulong SourceExecutionId { get; }

        public int SubDamageId { get; }

        internal HitReactionRequest(CombatPresentationSnapshot.ReactionKind kind, HitDirection direction,
            Vector3 travelDirection, int poiseLevel, float kickDistance, float knockUpSpeed,
            float duration, Character source, ulong sourceExecutionId, int subDamageId)
        {
            Kind = kind;
            Direction = direction;
            TravelDirection = travelDirection;
            PoiseLevel = poiseLevel;
            KickDistance = kickDistance;
            KnockUpSpeed = knockUpSpeed;
            Duration = duration;
            Source = source;
            SourceExecutionId = sourceExecutionId;
            SubDamageId = subDamageId;
        }
    }
}
