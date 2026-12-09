namespace Game.Characters.Movement
{
    public readonly struct TurnMatch
    {
        public enum Side
        {
            None,
            Left,
            Right
        }

        public enum SpeedBand
        {
            Walk,
            Jog,
            Run
        }

        public Side StartedSide { get; }

        public SpeedBand Speed { get; }

        public TurnRule? GenericRule { get; }

        internal TurnMatch(Side startedSide, SpeedBand speed, TurnRule? genericRule)
        {
            StartedSide = startedSide;
            Speed = speed;
            GenericRule = genericRule;
        }
    }
}
