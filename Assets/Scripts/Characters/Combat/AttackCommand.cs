using Game.Characters.Core;
using Game.Items;

namespace Game.Characters.Combat
{
    public readonly struct AttackCommand
    {
        public AttackRoute Route { get; }

        public int ComboIndex { get; }

        public uint PressId { get; }

        public AttackDefinition TrainingOverride { get; }

        public Character Target { get; }

        public AttackCommand(AttackRoute route, int comboIndex, uint pressId, AttackDefinition trainingOverride,
            Character target)
        {
            Route = route;
            ComboIndex = comboIndex;
            PressId = pressId;
            TrainingOverride = trainingOverride;
            Target = target;
        }
    }
}
