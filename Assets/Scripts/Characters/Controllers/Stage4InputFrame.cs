using System;
using UnityEngine;

namespace Game.Characters.Controllers
{
    internal readonly struct Stage4InputFrame
    {
        internal Stage4InputFrame(Buttons held, Buttons pressed, Buttons released, uint aimPressId,
            uint itemPressId, Vector3 aimWorldDirection, int runeSlot)
        {
            Held = held;
            Pressed = pressed;
            Released = released;
            AimPressId = aimPressId;
            ItemPressId = itemPressId;
            AimWorldDirection = aimWorldDirection;
            RuneSlot = runeSlot;
        }

        internal Buttons Held { get; }

        internal Buttons Pressed { get; }

        internal Buttons Released { get; }

        internal uint AimPressId { get; }

        internal uint ItemPressId { get; }

        internal Vector3 AimWorldDirection { get; }

        internal int RuneSlot { get; }

        internal Stage4InputFrame WithoutEdges()
        {
            return new Stage4InputFrame(Held, 0, 0, AimPressId, ItemPressId, AimWorldDirection, -1);
        }

        [Flags]
        internal enum Buttons
        {
            CycleRight = 1 << 0,
            CycleLeft = 1 << 1,
            UseFood = 1 << 2,
            UseQuick = 1 << 3,
            Interact = 1 << 4,
            Aim = 1 << 5,
            OffhandAttack = 1 << 6,
            Rune0 = 1 << 7,
            Rune1 = 1 << 8,
            Rune2 = 1 << 9,
            Rune3 = 1 << 10,
            Inventory = 1 << 11,
            DebugFocus = 1 << 12
        }
    }
}
