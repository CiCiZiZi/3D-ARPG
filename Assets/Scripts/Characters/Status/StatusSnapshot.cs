using UnityEngine;

namespace Game.Characters.Status
{
    public readonly struct StatusSnapshot
    {
        public StatusSnapshot(DamageBuildupType type, float level, float threshold, bool active, float sinceLastAdd)
        {
            Type = type;
            Level = level;
            Threshold = threshold;
            Active = active;
            SinceLastAdd = sinceLastAdd;
        }

        public DamageBuildupType Type { get; }

        public float Level { get; }

        public float Threshold { get; }

        public bool Active { get; }

        public float SinceLastAdd { get; }

        public float Normalized => Threshold > 0f ? Mathf.Clamp01(Level / Threshold) : 0f;
    }
}
