using Game.Characters.Core;

namespace Game.World
{
    internal readonly struct ProjectileLease
    {
        internal ProjectileLease(ProjectileKind kind, int slot, uint token, Character owner, uint generation,
            ulong executionId)
        {
            Kind = kind;
            Slot = slot;
            Token = token;
            Owner = owner;
            Generation = generation;
            ExecutionId = executionId;
        }

        internal ProjectileKind Kind { get; }

        internal int Slot { get; }

        internal uint Token { get; }

        internal Character Owner { get; }

        internal uint Generation { get; }

        internal ulong ExecutionId { get; }
    }
}
