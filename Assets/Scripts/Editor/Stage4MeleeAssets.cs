using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using Game.Items;
using Move = Game.Items.AttackDefinition.Move;
using MoveSpec = Game.Editor.Stage4MeleeData.MoveSpec;

namespace Game.Editor
{
    internal static class Stage4MeleeAssets
    {
        private static readonly Move[] Normal =
        {
            Move.GreatswordA3Windup, Move.GreatswordB3Windup, Move.GreatswordC3Windup, Move.GreatswordD3Windup, Move.GreatswordE3Windup
        };

        private static readonly Move[] Run = { Move.GreatswordRunD, Move.GreatswordRunF, Move.GreatswordRunH };

        private static readonly Move[] Roll = { Move.GreatswordB2Windup, Move.GreatswordB1Windup, Move.GreatswordC1Windup };

        private static readonly Move[] Torch = { Move.TorchA, Move.TorchB };

        internal static void Build(Transform model, Transform right, Transform left, Stage4AnimationClips clips,
            ItemDefinition[] items, Dictionary<string, AttackDefinition.RootKey[]> curves)
        {
            WeaponDefinition greatsword = items[(int)ItemId.Greatsword - 1].Weapon;
            WeaponDefinition torch = items[(int)ItemId.Torch - 1].Weapon;
            var attacks = new Dictionary<Move, AttackDefinition>();
            foreach (MoveSpec spec in Stage4MeleeData.Greatsword)
            {
                bool end = spec.Move is Move.GreatswordE3 or Move.GreatswordE3Charge or Move.GreatswordRunH
                    or Move.GreatswordC1 or Move.GreatswordC1Charge;
                AddAttack(attacks, spec, clips, end, curves[spec.Key]);
            }

            AddAttack(attacks, Stage4MeleeData.TorchA, clips, false, Array.Empty<AttackDefinition.RootKey>());
            AddAttack(attacks, Stage4MeleeData.TorchB, clips, true, Array.Empty<AttackDefinition.RootKey>());
            BakeDeliveries(model, right, left, clips, attacks, greatsword, torch);
            BindWindups(attacks);
            ConfigureWeapon(greatsword, attacks, Normal, false);
            ConfigureWeapon(torch, attacks, Torch, true);
            Debug.Log($"Stage 4 烘焙完成，巨剑 {Stage4MeleeData.Greatsword.Length} 招，火把 {Torch.Length} 招。");
        }

        private static void AddAttack(Dictionary<Move, AttackDefinition> attacks, MoveSpec spec, Stage4AnimationClips clips,
            bool comboEnd, AttackDefinition.RootKey[] root)
        {
            AttackDefinition attack = Stage4ItemAssets.GetOrCreate<AttackDefinition>("Attacks/" + spec.Key);
            using var fields = new SerializedObject(attack);
            ConfigureAttack(fields, in spec, clips, comboEnd, root, int.MaxValue);
            fields.ApplyModifiedPropertiesWithoutUndo();
            attacks.Add(spec.Move, attack);
        }

        internal static void ConfigureAttack(SerializedObject fields, in MoveSpec spec, Stage4AnimationClips clips,
            bool comboEnd, AttackDefinition.RootKey[] root, int windowEndLimit)
        {
            fields.FindProperty("_move").intValue = (int)spec.Move;
            fields.FindProperty("_useCustomTimeline").boolValue = true;
            fields.FindProperty("_clip").objectReferenceValue = clips.Get(spec.Key);
            fields.FindProperty("_logicalActiveStart").intValue = spec.ActiveQ;
            fields.FindProperty("_logicalRecoveryStart").intValue = spec.RecoveryQ;
            fields.FindProperty("_exactTimeline").vector3Value = spec.ExactTorchTiming;
            bool charged = spec.Key.EndsWith("Charge", StringComparison.Ordinal);
            fields.FindProperty("_chargedDelivery").boolValue = charged;
            WriteTimeline(fields.FindProperty("_customTimeline"), spec, comboEnd, charged);
            WriteWindows(fields.FindProperty("_authoredWindows"), spec.Windows, windowEndLimit);
            WriteLogicRoot(fields.FindProperty("_logicRoot"), root);
            WriteTracks(fields.FindProperty("_tracks"), spec);
        }

        private static void WriteTimeline(SerializedProperty timeline, MoveSpec spec, bool comboEnd, bool charged)
        {
            int[] tracks = spec.Tracks;
            bool windup = spec.WindupQ > 0;
            int last = -1;
            for (int index = 2; index < tracks.Length; index += 3)
            {
                last = Mathf.Max(last, tracks[index]);
            }

            timeline.FindPropertyRelative("_duration").intValue = spec.DurationQ;
            timeline.FindPropertyRelative("_stateEnd").intValue = windup ? spec.WindupQ : spec.DurationQ;
            timeline.FindPropertyRelative("_window11").intValue = windup ? spec.WindowStart(11) : 0;
            timeline.FindPropertyRelative("_window12").intValue = windup ? spec.WindowStart(12) : 0;
            timeline.FindPropertyRelative("_first").intValue = windup ? -1 : tracks[1];
            timeline.FindPropertyRelative("_last").intValue = last;
            timeline.FindPropertyRelative("_optimalDistance").intValue = 16384;
            timeline.FindPropertyRelative("_peak").floatValue = 0f;
            timeline.FindPropertyRelative("_endDistance").floatValue = 0f;
            timeline.FindPropertyRelative("_comboEnd").boolValue = comboEnd;
            bool direct = spec.Move is Move.GreatswordRunD or Move.GreatswordRunF or Move.GreatswordRunH;
            SerializedProperty strike = timeline.FindPropertyRelative("_strike");
            strike.FindPropertyRelative("_moveCompoundingMod").floatValue = charged ? 0.50f : direct ? 0.25f : 0f;
            strike.FindPropertyRelative("_poiseDamageOffset").floatValue = charged ? 1f : direct ? 0.50f : 0f;
            strike.FindPropertyRelative("_kickbackMulti").floatValue = charged ? 1.50f : 1f;
        }

        internal static void WriteWindows(SerializedProperty windows, int[] source, int endLimit)
        {
            windows.arraySize = source.Length / 4;
            for (int index = 0; index < windows.arraySize; index++)
            {
                int offset = index * 4;
                SerializedProperty window = windows.GetArrayElementAtIndex(index);
                window.FindPropertyRelative("_id").intValue = source[offset];
                window.FindPropertyRelative("_mask").intValue = source[offset + 1];
                window.FindPropertyRelative("_start").floatValue = source[offset + 2] * AttackDefinition.Q;
                window.FindPropertyRelative("_end").floatValue = Mathf.Min(source[offset + 3], endLimit) * AttackDefinition.Q;
            }
        }

        private static void WriteLogicRoot(SerializedProperty keys, AttackDefinition.RootKey[] source)
        {
            keys.arraySize = source.Length;
            for (int index = 0; index < source.Length; index++)
            {
                SerializedProperty key = keys.GetArrayElementAtIndex(index);
                key.FindPropertyRelative("_time").intValue = source[index].TimeQ;
                key.FindPropertyRelative("_x").intValue = source[index].XQ;
                key.FindPropertyRelative("_y").intValue = source[index].YQ;
                key.FindPropertyRelative("_z").intValue = source[index].ZQ;
                key.FindPropertyRelative("_yaw").intValue = source[index].YawQ;
            }
        }

        private static void WriteTracks(SerializedProperty tracks, MoveSpec spec)
        {
            tracks.arraySize = spec.Tracks.Length / 3;
            for (int index = 0; index < tracks.arraySize; index++)
            {
                SerializedProperty track = tracks.GetArrayElementAtIndex(index);
                track.FindPropertyRelative("_subDamageId").intValue = spec.Tracks[index * 3];
                track.FindPropertyRelative("_usePresetWindow").boolValue = false;
                track.FindPropertyRelative("_useAlternateStrikeData").boolValue = false;
                track.FindPropertyRelative("_start").floatValue = spec.TrackStart(index);
                track.FindPropertyRelative("_end").floatValue = spec.TrackEnd(index);
            }
        }

        private static void BakeDeliveries(Transform model, Transform right, Transform left, Stage4AnimationClips clips,
            Dictionary<Move, AttackDefinition> attacks, WeaponDefinition greatsword, WeaponDefinition torch)
        {
            foreach (var pair in attacks)
            {
                AttackDefinition attack = pair.Value;
                if (!attack.IsWindup)
                {
                    bool offhand = pair.Key is Move.TorchA or Move.TorchB;
                    Stage3AttackBaker.BakeStage4(model, offhand ? left : right, attack, clips.GetRaw(attack.name),
                        offhand ? torch : greatsword);
                }
            }
        }

        private static void BindWindups(Dictionary<Move, AttackDefinition> attacks)
        {
            Bind(attacks, Move.GreatswordA3Windup, Move.GreatswordA3, Move.GreatswordA3Charge);
            Bind(attacks, Move.GreatswordB3Windup, Move.GreatswordB3, Move.GreatswordB3Charge);
            Bind(attacks, Move.GreatswordC3Windup, Move.GreatswordC3, Move.GreatswordC3Charge);
            Bind(attacks, Move.GreatswordD3Windup, Move.GreatswordD3, Move.GreatswordD3Charge);
            Bind(attacks, Move.GreatswordE3Windup, Move.GreatswordE3, Move.GreatswordE3Charge);
            Bind(attacks, Move.GreatswordB2Windup, Move.GreatswordB2, Move.GreatswordB2Charge);
            Bind(attacks, Move.GreatswordB1Windup, Move.GreatswordB1, Move.GreatswordB1Charge);
            Bind(attacks, Move.GreatswordC1Windup, Move.GreatswordC1, Move.GreatswordC1Charge);
        }

        private static void Bind(Dictionary<Move, AttackDefinition> attacks, Move windup, Move normal, Move charge)
        {
            using var fields = new SerializedObject(attacks[windup]);
            fields.FindProperty("_normal").objectReferenceValue = attacks[normal];
            fields.FindProperty("_charge").objectReferenceValue = attacks[charge];
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureWeapon(WeaponDefinition weapon, Dictionary<Move, AttackDefinition> attacks,
            Move[] normal, bool offhand)
        {
            using var fields = new SerializedObject(weapon);
            fields.FindProperty("_usesMeleeRoutes").boolValue = true;
            fields.FindProperty("_offhandOnly").boolValue = offhand;
            fields.FindProperty("_normalRouteLength").intValue = normal.Length;
            WriteRoute(fields.FindProperty("_normal"), normal, attacks);
            WriteRoute(fields.FindProperty("_run"), offhand ? Array.Empty<Move>() : Run, attacks);
            WriteRoute(fields.FindProperty("_quickstep"), offhand ? Array.Empty<Move>() : Run, attacks);
            WriteRoute(fields.FindProperty("_roll"), offhand ? Array.Empty<Move>() : Roll, attacks);
            fields.ApplyModifiedPropertiesWithoutUndo();
            if (!weapon.IsValid())
            {
                throw new InvalidDataException("Stage 4 招式、路线时轴或刀轨不完整：" + weapon.name);
            }
        }

        private static void WriteRoute(SerializedProperty route, Move[] moves, Dictionary<Move, AttackDefinition> attacks)
        {
            route.arraySize = moves.Length;
            for (int index = 0; index < moves.Length; index++)
            {
                SerializedProperty slot = route.GetArrayElementAtIndex(index);
                slot.FindPropertyRelative("_attack").objectReferenceValue = attacks[moves[index]];
                slot.FindPropertyRelative("_override").boolValue = false;
                slot.FindPropertyRelative("_chargeOverride").boolValue = false;
            }
        }
    }
}
