using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public interface ITargetable
    {
        int StableId { get; }

        Faction Faction { get; }

        bool IsAlive { get; }

        bool IsTargetable { get; }

        bool IsBoss { get; }

        Transform AimPoint { get; }

        float Weight { get; }
    }
}
