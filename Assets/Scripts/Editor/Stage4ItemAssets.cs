using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using Game.Characters.Stats;
using Game.Characters.Status;
using Game.Items;
using Game.World;
using Kind = Game.Items.ItemDefinition.ItemKind;
using static Game.Editor.Stage1HeroSetupMenu;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    internal static class Stage4ItemAssets
    {
        private static readonly ItemSpec[] Specs =
        {
            new ItemSpec("bloodRustedSword", Kind.Equipment, 15f, HandType.OneHandedMeleeWeapon, 1),
            new ItemSpec("shatteredSun", Kind.Equipment, 45f, HandType.TwoHandedMeleeWeapon, 14, 29),
            new ItemSpec("shortBow", Kind.Equipment, 20f, HandType.RangedMainHandWeapon, 21, 26),
            new ItemSpec("woodenShield", Kind.Equipment, 10f, HandType.Shield),
            new ItemSpec("glacialGreatshield", Kind.Equipment, 35f, HandType.Shield),
            new ItemSpec("simpleTorch", Kind.Equipment, 5f, HandType.OffHandWeapon, 26),
            new ItemSpec("recklessTallbearHelmet", Kind.Equipment, 30f),
            new ItemSpec("ashenKnightArmor", Kind.Equipment, 100f),
            new ItemSpec("heroPrologueCerimPants", Kind.Equipment, 45f),
            new ItemSpec("stalkingJaysHands", Kind.Equipment, 10f),
            new ItemSpec("agilityRing", Kind.Equipment),
            new ItemSpec("scarletRing", Kind.Equipment),
            new ItemSpec("solaceRing", Kind.Equipment),
            new ItemSpec("copperWoodcuttersAxe", Kind.Tool, tool: FarmToolType.Axe),
            new ItemSpec("copperPickaxe", Kind.Tool, tool: FarmToolType.Pickaxe),
            new ItemSpec("copperShovel", Kind.Tool, tool: FarmToolType.Shovel),
            new ItemSpec("mushroomSoup", Kind.Food),
            new ItemSpec("rancidMeatJerky", Kind.Food),
            new ItemSpec("smallVialOfFocus", Kind.Consumable),
            new ItemSpec("flamescaleOil", Kind.Consumable),
            new ItemSpec("concussiveBomb", Kind.Consumable),
            new ItemSpec("standardArrow", Kind.Ammo),
            new ItemSpec("copperOre", Kind.Resource),
            new ItemSpec("wood", Kind.Resource),
            new ItemSpec("excavatedLoot", Kind.Resource)
        };

        internal static int ItemCount => Specs.Length;

        internal static ItemDefinition[] Build()
        {
            var items = new ItemDefinition[Specs.Length];
            for (int index = 0; index < Specs.Length; index++)
            {
                ItemId id = (ItemId)(index + 1);
                ref readonly ItemSpec spec = ref Specs[index];
                ItemDefinition item = GetOrCreate<ItemDefinition>("Items/" + spec.Key);
                ConfigureItem(item, id, in spec);
                items[index] = item;
            }

            return items;
        }

        internal static string Key(ItemId item) => Specs[(int)item - 1].Key;

        internal static bool ContainsKey(string key)
        {
            foreach (ItemSpec spec in Specs)
            {
                if (spec.Key == key)
                {
                    return true;
                }
            }

            return false;
        }

        internal static T GetOrCreate<T>(string key) where T : ScriptableObject
        {
            string path = Stage4AssetSetupMenu.ConfigFolder + key + ".asset";
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        internal static void SetStats(SerializedProperty array, ReadOnlySpan<StatModification> stats)
        {
            array.arraySize = stats.Length;
            for (int index = 0; index < stats.Length; index++)
            {
                SerializedProperty line = array.GetArrayElementAtIndex(index);
                line.FindPropertyRelative("_type").intValue = (int)stats[index].Type;
                line.FindPropertyRelative("_flat").floatValue = stats[index].Flat;
                line.FindPropertyRelative("_additive").floatValue = stats[index].Additive;
                line.FindPropertyRelative("_compoundingDelta").floatValue = stats[index].CompoundingDelta;
            }
        }

        internal static ModifierDefinition ConfigureModifier(string key, int id, float duration,
            ModifierExclusiveGroup group, bool negative, in StatModification stat)
        {
            var asset = GetOrCreate<ModifierDefinition>("Modifiers/" + key);
            using var fields = new SerializedObject(asset);
            fields.FindProperty("_stableId").intValue = id;
            fields.FindProperty("_duration").floatValue = duration;
            fields.FindProperty("_group").intValue = (int)group;
            fields.FindProperty("_stacking").intValue = (int)ModifierDefinition.DurationStacking.RefreshDuration;
            fields.FindProperty("_removeOnDeath").boolValue = true;
            fields.FindProperty("_isNegative").boolValue = negative;
            SetStats(fields.FindProperty("_stats"), new[] { stat });
            fields.ApplyModifiedPropertiesWithoutUndo();
            return asset;
        }

        private static void ConfigureItem(ItemDefinition item, ItemId id, in ItemSpec spec)
        {
            using var fields = new SerializedObject(item);
            fields.FindProperty("_id").intValue = (int)id;
            fields.FindProperty("_kind").intValue = (int)spec.Kind;
            fields.FindProperty("_weight").floatValue = spec.Weight;
            fields.FindProperty("_maxItemsInStack").intValue = 99;
            fields.FindProperty("_handType").intValue = (int)spec.Hand;
            fields.FindProperty("_weaponClass").intValue = spec.WeaponClass;
            fields.FindProperty("_weaponType").intValue = spec.WeaponType;
            fields.FindProperty("_collectionTool").intValue = (int)spec.Tool;
            fields.FindProperty("_glow").boolValue = id == ItemId.Torch;
            fields.FindProperty("_torchRaiseDuration").floatValue = id == ItemId.Torch ? 0.766667f : 0f;
            GameObject view = spec.Hand != HandType.None || spec.Kind == Kind.Tool
                ? LoadRequired<GameObject>(Stage4StaticAssetImporter.ViewPath(spec.Key)) : null;
            fields.FindProperty("_view").objectReferenceValue = view;
            fields.FindProperty("_icon").objectReferenceValue = LoadRequired<Sprite>(Stage4StaticAssetImporter.IconPath(spec.Key));
            WeaponDefinition weapon = id is (>= ItemId.Sword and <= ItemId.ShortBow) or ItemId.Torch
                ? Weapon(id, view) : null;
            ShieldDefinition shield = id is ItemId.WoodenShield or ItemId.GlacialGreatshield ? Shield(id, view) : null;
            fields.FindProperty("_weapon").objectReferenceValue = weapon;
            fields.FindProperty("_shield").objectReferenceValue = shield;
            fields.FindProperty("_holdProfile").objectReferenceValue = id == ItemId.Torch
                ? LoadRequired<ShieldDefinition>(Stage4AssetSetupMenu.ConfigFolder + "Shields/WoodenShield.asset") : shield;
            fields.FindProperty("_conversion").intValue = id == ItemId.ScarletRing ? (int)StatsConversionFlags.MaxHealth_MaxFocus : 0;
            SetStats(fields.FindProperty("_modifiers"), ItemStats(id));
            if (id == ItemId.ShortBow)
            {
                ConfigureBow(fields.FindProperty("_bow"));
            }

            if (spec.Kind is Kind.Food or Kind.Consumable)
            {
                ConfigureUse(fields.FindProperty("_use"), id);
            }

            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static WeaponDefinition Weapon(ItemId id, GameObject view)
        {
            string key = "Weapons/" + Key(id);
            WeaponDefinition weapon;
            if (id == ItemId.Sword)
            {
                string source = Stage3CombatSetupMenu.ConfigFolder + "Weapons/BloodRustedSword.asset";
                weapon = Stage4AssetSetupMenu.CopyDefinition<WeaponDefinition>(source, key + ".asset");
            }
            else
            {
                weapon = GetOrCreate<WeaponDefinition>(key);
            }

            using var fields = new SerializedObject(weapon);
            fields.FindProperty("_weaponView").objectReferenceValue = view;
            fields.FindProperty("_focusGainOnHit").floatValue = 10f;
            fields.FindProperty("_usesMeleeRoutes").boolValue = id == ItemId.Sword;
            fields.FindProperty("_startupFreeze").floatValue = id is ItemId.Greatsword or ItemId.Torch ? 0.5f : -1f;
            if (id == ItemId.Greatsword)
            {
                fields.FindProperty("_baseDamage").floatValue = 28f;
                fields.FindProperty("_basePoiseDamage").floatValue = Q(144179);
                fields.FindProperty("_baseAttackStaminaCost").floatValue = 20.25f;
                fields.FindProperty("_bladeHalfExtents").vector3Value = new Vector3(Q(8519), Q(65536), Q(6144));
                fields.FindProperty("_bladeLocalCenter").vector3Value = Vector3.up * Q(19005);
            }
            else if (id == ItemId.ShortBow)
            {
                fields.FindProperty("_baseDamage").floatValue = 14f;
                fields.FindProperty("_basePoiseDamage").floatValue = 1f;
                fields.FindProperty("_baseAttackStaminaCost").floatValue = 0f;
            }
            else if (id == ItemId.Torch)
            {
                fields.FindProperty("_baseDamage").floatValue = 8f;
                fields.FindProperty("_basePoiseDamage").floatValue = 1f;
                fields.FindProperty("_baseAttackStaminaCost").floatValue = 6f;
                fields.FindProperty("_damageSchool").intValue = 4;
                fields.FindProperty("_socketName").stringValue = "LeftHandShieldSocket";
                fields.FindProperty("_bladeHalfExtents").vector3Value = new Vector3(0.08f, 0.35f, 0.08f);
                fields.FindProperty("_bladeLocalCenter").vector3Value = Vector3.up * 0.20f;
                fields.FindProperty("_extendToOwner").boolValue = false;
                fields.FindProperty("_projectColliderToGround").boolValue = false;
            }

            fields.ApplyModifiedPropertiesWithoutUndo();
            if (!weapon.IsValid())
            {
                throw new InvalidDataException("Stage 4 武器无效：" + id);
            }

            return weapon;
        }

        private static ShieldDefinition Shield(ItemId id, GameObject view)
        {
            string path = "Shields/" + id + ".asset";
            var shield = Stage4AssetSetupMenu.CopyDefinition<ShieldDefinition>(Stage3CombatSetupMenu.ConfigFolder + path, path);
            SetReference(shield, "_shieldView", view);
            if (!shield.IsValid())
            {
                throw new InvalidDataException("Stage 4 盾牌无效：" + id);
            }

            return shield;
        }

        private static StatModification[] ItemStats(ItemId item)
        {
            switch (item)
            {
                case ItemId.Helmet:
                    return Armor(10f, 2f);
                case ItemId.Armor:
                    return Armor(40f, 8f);
                case ItemId.Pants:
                    return Armor(15f, 3f);
                case ItemId.Gloves:
                    return Armor(5f, 1f);
                case ItemId.AgilityRing:
                    return new[]
                    {
                        new StatModification(StatType.MovementSpeed, 0f, Q(6553), 0f),
                        new StatModification(StatType.ActionStaminaCost, 0f, Q(-13107), 0f),
                        new StatModification(StatType.RunStaminaCost, 0f, Q(-16384), 0f)
                    };
                case ItemId.SolaceRing:
                    return new[] { new StatModification(StatType.HealthRally, 0.40f, 0f, 0f) };
                default:
                    return Array.Empty<StatModification>();
            }
        }

        private static StatModification[] Armor(float physical, float elemental)
        {
            return new[]
            {
                new StatModification(StatType.Armor, physical, 0f, 0f),
                new StatModification(StatType.ElementalArmor, elemental, 0f, 0f)
            };
        }

        private static void ConfigureBow(SerializedProperty bow)
        {
            SetFloat(bow, "_windup", Q(141994));
            SetFloat(bow, "_resolve", Q(87381));
            SetFloat(bow, "_chargedResolve", Q(80827));
            SetFloat(bow, "_release", Q(21846));
            SetFloat(bow, "_chargedRelease", Q(26871));
            SetFloat(bow, "_quickDuration", 80f / 60f);
            SetFloat(bow, "_quickRelease", Q(32768));
            SetFloat(bow, "_followDuration", 51f / 60f);
            SetFloat(bow, "_followRelease", Q(24029));
            SetFloat(bow, "_targetSmoothTime", Q(9830));
            SetFloat(bow, "_smoothTime", Q(18350));
            SetFloat(bow, "_maxYawSpeed", 1500f);
            SetFloat(bow, "_chargeSpeed", 3f);
            bow.FindPropertyRelative("_projectile").intValue = (int)ProjectileKind.Arrow;
        }

        private static void ConfigureUse(SerializedProperty use, ItemId id)
        {
            (int duration, int anchor) = id switch
            {
                ItemId.FocusVial => (196608, 69905),
                ItemId.FlamescaleOil => (109226, 45875),
                ItemId.ConcussiveBomb => (162805, 100487),
                _ => (133988, 70997)
            };
            bool mobile = id is ItemId.MushroomSoup or ItemId.Jerky or ItemId.FocusVial;
            SetFloat(use, "_duration", Q(duration));
            SetFloat(use, "_anchor", Q(anchor));
            SetFloat(use, "_movementMultiplier", mobile ? 0.65f : 0f);
            SetFloat(use, "_recoveryMultiplier", 0.5f);
            SetFloat(use, "_directHeal", id == ItemId.MushroomSoup ? 70f : 0f);
            use.FindPropertyRelative("_allowMovement").boolValue = mobile;
            use.FindPropertyRelative("_projectile").intValue = id == ItemId.ConcussiveBomb ? (int)ProjectileKind.Bomb : 0;
            use.FindPropertyRelative("_modifier").objectReferenceValue = CreateUseModifier(id);
        }

        private static ModifierDefinition CreateUseModifier(ItemId id)
        {
            if (id is not (ItemId.Jerky or ItemId.FocusVial or ItemId.FlamescaleOil))
            {
                return null;
            }

            bool oil = id == ItemId.FlamescaleOil;
            float duration = id == ItemId.Jerky ? 10f : oil ? 60f : 180f;
            StatModification stat = id == ItemId.Jerky
                ? new StatModification(StatType.HealthRegen, 2f, 0f, 0f)
                : new StatModification(oil ? StatType.FireDamage : StatType.FocusGain, 0f, 0.20f, 0f);
            return ConfigureModifier(Key(id), (int)id, duration, oil ? ModifierExclusiveGroup.WeaponOil : ModifierExclusiveGroup.None,
                false, in stat);
        }

        private static void SetFloat(SerializedProperty parent, string name, float value)
        {
            parent.FindPropertyRelative(name).floatValue = value;
        }

        private static float Q(int value) => value / 65536f;

        private readonly struct ItemSpec
        {
            internal ItemSpec(string key, Kind kind, float weight = 0f, HandType hand = HandType.None, int weaponClass = 0,
                int weaponType = 0, FarmToolType tool = FarmToolType.NoTool)
            {
                Key = key;
                Kind = kind;
                Weight = weight;
                Hand = hand;
                WeaponClass = weaponClass;
                WeaponType = weaponType;
                Tool = tool;
            }

            internal string Key { get; }

            internal Kind Kind { get; }

            internal float Weight { get; }

            internal HandType Hand { get; }

            internal int WeaponClass { get; }

            internal int WeaponType { get; }

            internal FarmToolType Tool { get; }
        }
    }
}
