using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public readonly struct ParrySucceededEvent
    {
        public Character Defender { get; }

        public Character Attacker { get; }

        public ulong ExecutionId { get; }

        public float BaseFocusReward { get; }

        public ParrySucceededEvent(Character defender, Character attacker, ulong executionId, float baseFocusReward)
        {
            Defender = defender;
            Attacker = attacker;
            ExecutionId = executionId;
            BaseFocusReward = baseFocusReward;
        }
    }
}
