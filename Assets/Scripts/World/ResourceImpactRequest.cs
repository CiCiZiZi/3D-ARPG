using Game.Characters.Core;
using Game.Items;

namespace Game.World
{
    internal readonly struct ResourceImpactRequest
    {
        internal InteractableComponent Target { get; }

        internal uint Generation { get; }

        internal Character Actor { get; }

        internal uint ActorGeneration { get; }

        internal ulong ExecutionId { get; }

        internal int SubDamageId { get; }

        internal float SampleTime { get; }

        internal ItemId Tool { get; }

        internal float RawDamage { get; }

        internal ResourceImpactRequest(InteractableComponent target, uint generation, Character actor, uint actorGeneration,
            ulong executionId, int subDamageId, float sampleTime, ItemId tool, float rawDamage)
        {
            Target = target;
            Generation = generation;
            Actor = actor;
            ActorGeneration = actorGeneration;
            ExecutionId = executionId;
            SubDamageId = subDamageId;
            SampleTime = sampleTime;
            Tool = tool;
            RawDamage = rawDamage;
        }
    }
}
