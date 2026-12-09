namespace Game.Characters.Movement
{
    public readonly struct LandingSample
    {
        public float SourceDrop { get; }

        public float GeometricDrop { get; }

        public float RelativeSeverity { get; }

        public FallBand Band { get; }

        public LandingSample(float sourceDrop, float geometricDrop, float relativeSeverity, FallBand band)
        {
            SourceDrop = sourceDrop;
            GeometricDrop = geometricDrop;
            RelativeSeverity = relativeSeverity;
            Band = band;
        }
    }

    public enum FallBand
    {
        Safe,
        DamageRange,
        Lethal
    }
}
