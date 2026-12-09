using Game.Items;

namespace Game.Characters.Combat
{
    internal readonly struct RpgStrikeSnapshot
    {
        internal RpgStrikeSnapshot(ItemId sourceItem, DamageDelivery delivery, DamageSchool school,
            DamageFlags flags, float damageFlat, float additiveMultiplier, float compoundingMultiplier,
            float buildupMultiplier, float focusOnHitBase, float fireDotMultiplier)
            : this(sourceItem, school, delivery, flags, damageFlat, additiveMultiplier, compoundingMultiplier,
                buildupMultiplier, focusOnHitBase, fireDotMultiplier)
        {
        }

        internal RpgStrikeSnapshot(ItemId sourceItem, DamageSchool school, DamageDelivery delivery,
            DamageFlags flags, float damageFlat, float additiveMultiplier, float compoundingMultiplier,
            float buildupMultiplier, float focusOnHitBase, float fireDotMultiplier)
        {
            SourceItem = sourceItem;
            Delivery = delivery;
            School = school;
            Flags = flags;
            DamageFlat = damageFlat;
            AdditiveMultiplier = additiveMultiplier;
            CompoundingMultiplier = compoundingMultiplier;
            BuildupMultiplier = buildupMultiplier;
            FocusOnHitBase = focusOnHitBase;
            FireDotMultiplier = fireDotMultiplier;
        }

        internal ItemId SourceItem { get; }

        internal DamageDelivery Delivery { get; }

        internal DamageSchool School { get; }

        internal DamageFlags Flags { get; }

        internal float DamageFlat { get; }

        internal float AdditiveMultiplier { get; }

        internal float CompoundingMultiplier { get; }

        internal float BuildupMultiplier { get; }

        internal float FocusOnHitBase { get; }

        internal float FireDotMultiplier { get; }
    }
}
