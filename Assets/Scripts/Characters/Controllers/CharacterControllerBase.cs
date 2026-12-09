using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Controllers
{
    [DisallowMultipleComponent]
    public abstract class CharacterControllerBase : CharacterComponentBase
    {
        internal CharacterControlInput CurrentInput { get; private protected set; }

        internal Vector3 WorldMoveDirection { get; private protected set; }

        public abstract void Tick(float rawDt, float simDt);

        internal virtual void PostTargetingTick(float simDt)
        {
        }

        internal virtual void ClearPendingInput()
        {
            CurrentInput = default;
            WorldMoveDirection = Vector3.zero;
        }
    }
}
