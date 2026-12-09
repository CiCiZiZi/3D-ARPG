using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using Game.Characters.Combat;
using Game.Items;
using Move = Game.Items.AttackDefinition.Move;
using MoveSpec = Game.Editor.Stage4MeleeData.MoveSpec;
using RuneKind = Game.Characters.Combat.RuneDefinition.RuneKind;

namespace Game.Editor
{
    internal static class Stage4RuneAssets
    {
        private static readonly int[] DashWindows = { 4, 10, 78643, 109226, 4, 240, 57890, 109226, 2, -1, 78643, 109226, 10, -1, 0, 109226 };

        private static readonly int[] DashKeys = { 0, 0, 0, 0, 0, 54600, 0, 0, 397326, 0, 109200, 0, 0, 444972, 0 };

        private static readonly RuneSpec[] CombatRunes =
        {
            new RuneSpec(RuneKind.ChargeStrike, ItemId.Sword, 100f, DamageSchool.Physical, 3f, 1f, 1f, false, 78643, 74274,
                new MoveSpec("chargeStrike", Move.RuneChargeStrike, 109226, 0, 49152, 56797, DashWindows,
                    new[] { 0, 57747, 74274 }, 101, DashKeys)),
            new RuneSpec(RuneKind.FireDash, ItemId.Sword, 100f, DamageSchool.Heat, 2.5f, 2f, 1f, false, 78643, 57890,
                new MoveSpec("fireDash", Move.RuneFireDash, 109226, 0, 49152, 56797, DashWindows,
                    new[] { 0, 49152, 56797 }, 101, DashKeys)),
            new RuneSpec(RuneKind.BreakerThrust, ItemId.Greatsword, 50f, DamageSchool.Physical, 1f, 1f, 1f, true, 88473, 88473,
                new MoveSpec("breakerThrust", Move.RuneBreakerThrust, 123424, 0, 43690, 61166,
                    new[] { 10, -1, 21845, 123426, 6, -1, 67720, 123426, 4, -1, 70997, 123426, 2, -1, 88473, 123426 },
                    new[] { 0, 36044, 88473 }, 103, new[] { 0, 0, 0, 0, 0, 55692, 0, 0, 67247, 0, 111384, 0, 0, 53855, 0 })),
            new RuneSpec(RuneKind.FireSlam, ItemId.Greatsword, 100f, DamageSchool.Heat, 1f, 1f, 2f, true, 197700, 184593,
                new MoveSpec("fireSlam", Move.RuneFireSlam, 251221, 0, 63351, 145271,
                    new[] { 4, -1, 184593, 251221, 2, -1, 197700, 251221, 10, -1, 122333, 251221 },
                    new[] { 0, 63351, 85196, 1, 86486, 145271 }, 231,
                    new[] { 0, 0, 0, 0, 0, 125580, 0, 0, 266321, 0, 251160, 0, 0, 206808, 0 }))
        };

        private static readonly int[] ReturnWindows = { 4, -1, 264328, 354986, 43, -1, 160563, 190054, 42, -1, 160425, 192050 };

        private static readonly int[] HealWindows =
        {
            2, -1, 85196, 112503, 4, -1, 85196, 112503, 10, -1, 54613, 76458, 6, -1, 85196, 112503, 43, 0, 54613, 76458
        };

        internal static ReadOnlySpan<RuneSpec> WeaponRunes => CombatRunes;

        internal static MoveSpec? FindMotion(string key)
        {
            foreach (RuneSpec spec in CombatRunes)
            {
                if (spec.Motion.Key == key)
                {
                    return spec.Motion;
                }
            }

            return null;
        }

        internal static RuneDefinition[] Build(Transform model, Transform socket, Stage4AnimationClips clips,
            ItemDefinition[] items, Dictionary<string, AttackDefinition.RootKey[]> curves)
        {
            var definitions = new RuneDefinition[6];
            foreach (RuneSpec spec in CombatRunes)
            {
                WeaponDefinition weapon = items[(int)spec.Weapon - 1].Weapon;
                AttackDefinition attack = BakeAttack(model, socket, clips, weapon, in spec, curves[spec.Motion.Key]);
                definitions[(int)spec.Kind] = WriteWeaponRune(in spec, attack);
            }

            definitions[(int)RuneKind.Return] = WriteUtilityRune("return", RuneKind.Return, 316629, 160563, 0, 0, DamageSchool.None, ReturnWindows);
            definitions[(int)RuneKind.Heal] = WriteUtilityRune("heal", RuneKind.Heal, 76458, 54613, 13107, 17476, DamageSchool.Physical, HealWindows);
            return definitions;
        }

        private static AttackDefinition BakeAttack(Transform model, Transform socket, Stage4AnimationClips clips,
            WeaponDefinition weapon, in RuneSpec spec, AttackDefinition.RootKey[] curve)
        {
            MoveSpec motion = spec.Motion;
            string path = Stage4AssetSetupMenu.ConfigFolder + "Attacks/" + motion.Key + ".asset";
            var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
            if (attack == null)
            {
                attack = ScriptableObject.CreateInstance<AttackDefinition>();
                attack.name = motion.Key;
            }

            using (var fields = new SerializedObject(attack))
            {
                Stage4MeleeAssets.ConfigureAttack(fields, in motion, clips, true, curve, motion.DurationQ);
                fields.FindProperty("_powerArmour").floatValue = spec.Armour;
                SerializedProperty strike = fields.FindProperty("_customTimeline").FindPropertyRelative("_strike");
                strike.FindPropertyRelative("_moveCompoundingMod").floatValue = spec.DamageMod;
                strike.FindPropertyRelative("_poiseDamageOffset").floatValue = spec.Poise;
                strike.FindPropertyRelative("_kickbackMulti").floatValue = 2f;
                strike.FindPropertyRelative("_parryable").intValue = (int)AttackDefinition.ParryableMode.Parryable;
                strike.FindPropertyRelative("_knockDown").boolValue = spec.Knockdown;
                Stage3AttackBaker.BakeStage4(model, socket, fields, clips.GetRaw(motion.Key), weapon, motion.Duration);
                fields.ApplyModifiedPropertiesWithoutUndo();
            }

            if (!attack.IsValid())
            {
                throw new InvalidDataException("符文刀轨不完整：" + motion.Key);
            }

            if (!EditorUtility.IsPersistent(attack))
            {
                AssetDatabase.CreateAsset(attack, path);
            }

            return attack;
        }

        private static RuneDefinition WriteWeaponRune(in RuneSpec spec, AttackDefinition attack)
        {
            MoveSpec motion = spec.Motion;
            var rune = Stage4ItemAssets.GetOrCreate<RuneDefinition>("Runes/" + motion.Key);
            using var fields = new SerializedObject(rune);
            WriteTiming(fields, spec.Kind, spec.School, motion.DurationQ, 0, motion.ActiveQ, motion.RecoveryQ, motion.Windows);
            fields.FindProperty("_requiredWeapon").intValue = (int)spec.Weapon;
            fields.FindProperty("_focusCost").floatValue = spec.Cost;
            fields.FindProperty("_attack").objectReferenceValue = attack;
            fields.FindProperty("_moveCompoundingMod").floatValue = spec.DamageMod;
            fields.FindProperty("_poiseDamageOffset").floatValue = spec.Poise;
            fields.FindProperty("_kickbackMulti").floatValue = 2f;
            fields.FindProperty("_knockdown").boolValue = spec.Knockdown;
            fields.FindProperty("_powerArmour").floatValue = spec.Armour;
            fields.FindProperty("_dodgeCancelStart").floatValue = spec.DodgeCancelQ * AttackDefinition.Q;
            fields.FindProperty("_actionCancelStart").floatValue = spec.ActionCancelQ * AttackDefinition.Q;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return rune;
        }

        private static RuneDefinition WriteUtilityRune(string key, RuneKind kind, int duration, int anchor, int active,
            int recovery, DamageSchool school, int[] windows)
        {
            var rune = Stage4ItemAssets.GetOrCreate<RuneDefinition>("Runes/" + key);
            using var fields = new SerializedObject(rune);
            WriteTiming(fields, kind, school, duration, anchor, active, recovery, windows);
            fields.FindProperty("_dodgeCancelStart").floatValue = (kind == RuneKind.Heal ? anchor : duration) * AttackDefinition.Q;
            fields.FindProperty("_actionCancelStart").floatValue = duration * AttackDefinition.Q;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return rune;
        }

        private static void WriteTiming(SerializedObject fields, RuneKind kind, DamageSchool school, int duration, int anchor,
            int active, int recovery, int[] windows)
        {
            fields.FindProperty("_kind").intValue = (int)kind;
            fields.FindProperty("_school").intValue = (int)school;
            fields.FindProperty("_duration").floatValue = duration * AttackDefinition.Q;
            fields.FindProperty("_anchor").floatValue = anchor * AttackDefinition.Q;
            fields.FindProperty("_activeStart").floatValue = active * AttackDefinition.Q;
            fields.FindProperty("_recoveryStart").floatValue = recovery * AttackDefinition.Q;
            Stage4MeleeAssets.WriteWindows(fields.FindProperty("_originalWindows"), windows, int.MaxValue);
        }

        internal readonly struct RuneSpec
        {
            internal RuneSpec(RuneKind kind, ItemId weapon, float cost, DamageSchool school, float damageMod, float poise,
                float armour, bool knockdown, int dodgeCancelQ, int actionCancelQ, MoveSpec motion)
            {
                Kind = kind;
                Weapon = weapon;
                Cost = cost;
                School = school;
                DamageMod = damageMod;
                Poise = poise;
                Armour = armour;
                Knockdown = knockdown;
                DodgeCancelQ = dodgeCancelQ;
                ActionCancelQ = actionCancelQ;
                Motion = motion;
            }

            internal RuneKind Kind { get; }

            internal ItemId Weapon { get; }

            internal float Cost { get; }

            internal DamageSchool School { get; }

            internal float DamageMod { get; }

            internal float Poise { get; }

            internal float Armour { get; }

            internal bool Knockdown { get; }

            internal int DodgeCancelQ { get; }

            internal int ActionCancelQ { get; }

            internal MoveSpec Motion { get; }
        }
    }
}
