using System;

namespace Game.Characters.Core
{
    [Flags]
    public enum ActionTypeFlags : int
    {
        None = 0,
        Default = 1,
        Melee = 2,
        Ranged = 4,
        Special = 8,
        Dodge = 16,
        QuickDodge = 32,
        Block = 64,
        Parry = 128,
        Finisher = 256,
        MeleeMiss = 512,
        Turn = 1024,
        Stunt = 2048,
        All = -1
    }
}
