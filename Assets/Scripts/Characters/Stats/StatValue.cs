namespace Game.Characters.Stats
{
    public readonly struct StatValue
    {
        public static readonly StatValue Identity = new StatValue(0f, 1f, 1f);

        public StatValue(float baseValue, float percentage, float compoundingPercentage)
        {
            Base = baseValue;
            Percentage = percentage;
            CompoundingPercentage = compoundingPercentage;
        }

        public float Base { get; }

        public float Percentage { get; }

        public float CompoundingPercentage { get; }

        public float Final => (Base * Percentage) * CompoundingPercentage;

        public StatValue Add(in StatValue other)
        {
            return new StatValue(Base + other.Base, Percentage + (other.Percentage - 1f),
                CompoundingPercentage * other.CompoundingPercentage);
        }

        public StatValue Add(in StatModification other)
        {
            return new StatValue(Base + other.Flat, Percentage + other.Additive,
                CompoundingPercentage * (1f + other.CompoundingDelta));
        }
    }
}
