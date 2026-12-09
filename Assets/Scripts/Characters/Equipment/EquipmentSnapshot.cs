using Game.Characters.Movement;
using Game.Items;

namespace Game.Characters.Equipment
{
    public readonly struct EquipmentSnapshot
    {
        internal EquipmentSnapshot(uint version, int rightIndex, int leftIndex, ItemDefinition right,
            ItemDefinition selectedLeft, ItemDefinition effectiveLeft, bool leftHidden, float equippedWeight,
            float loadRatio, WeightClass weightClass)
        {
            Version = version;
            RightIndex = rightIndex;
            LeftIndex = leftIndex;
            Right = right;
            SelectedLeft = selectedLeft;
            EffectiveLeft = effectiveLeft;
            LeftHidden = leftHidden;
            EquippedWeight = equippedWeight;
            LoadRatio = loadRatio;
            WeightClass = weightClass;
        }

        public uint Version { get; }

        public int RightIndex { get; }

        public int LeftIndex { get; }

        public ItemDefinition Right { get; }

        public ItemDefinition SelectedLeft { get; }

        public ItemDefinition EffectiveLeft { get; }

        public bool LeftHidden { get; }

        public float EquippedWeight { get; }

        public float LoadRatio { get; }

        public WeightClass WeightClass { get; }
    }
}
