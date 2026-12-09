using UnityEngine;
using Game.Characters.Core;

namespace Game.World
{
    public interface IInteractable
    {
        int StableId { get; }

        int InteractionPriority { get; }

        Vector3 Anchor { get; }

        bool CanInteract(Character actor);
    }
}
