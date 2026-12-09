using System;

namespace Game.Characters.Combat
{
    [Flags]
    public enum DamageFlags
    {
        None = 0,
        Continuous = 0x1,
        SpecialAttack = 0x1000,
        EnforceFocusGain = 0x40000
    }
}
