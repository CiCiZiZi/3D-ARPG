using System;
using UnityEngine;
using UnityEditor;
using Game.Items;
using Id = Game.Editor.Stage3AnimationClips.Id;
using Move = Game.Items.AttackDefinition.Move;

namespace Game.Editor
{
    internal sealed class Stage3AttackBaker
    {
        private readonly Transform _model;

        private readonly Transform _root;

        private readonly Transform _socket;

        private readonly Transform[] _bones;

        private readonly Pose[] _bindPose;

        private readonly Vector3[] _bindScale;

        private readonly Matrix4x4 _rootToCharacter;

        private readonly Quaternion _bindRotation;

        private readonly AttackDefinition[] _attacks = new AttackDefinition[20];

        internal Stage3AttackBaker(Transform model, Transform socket)
        {
            _model = model;
            _root = model.Find(Stage1HeroSetupMenu.RootBonePath);
            _socket = socket;
            Transform character = model.parent.parent;
            _rootToCharacter = character.worldToLocalMatrix * _root.localToWorldMatrix;
            _bindRotation = Quaternion.Inverse(character.rotation) * _root.rotation;
            _bones = model.GetComponentsInChildren<Transform>(true);
            _bindPose = new Pose[_bones.Length];
            _bindScale = new Vector3[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _bindPose[i] = new Pose(_bones[i].localPosition, _bones[i].localRotation);
                _bindScale[i] = _bones[i].localScale;
            }
        }

        internal AttackDefinition this[Move move] => _attacks[(int)move];

        internal void Bake(Stage3AnimationClips clips)
        {
            for (int i = 0; i < _attacks.Length; i++)
            {
                Move move = i < 17 ? (Move)i : i == 17 ? Move.A1Charge : Move.A1;
                string name = i < 17 ? "straightSword" + move : i == 17 ? "TrainingBreakHeavy"
                    : i == 18 ? "TrainingUnparryable" : "TrainingKnockdown";
                AttackDefinition attack = Stage3CombatSetupMenu.Config<AttackDefinition>("Attacks/" + name);
                _attacks[i] = attack;
                using (var data = new SerializedObject(attack))
                {
                    data.FindProperty("_move").enumValueIndex = (int)move;
                    data.ApplyModifiedPropertiesWithoutUndo();
                    if (!attack.IsWindup)
                    {
                        RestorePose();
                        BakeDelivery(data, attack, clips.Raw(Stage3CombatAnimator.Motions[(int)move]));
                    }

                    if (i >= 17)
                    {
                        ConfigureTraining(data, i);
                    }

                    data.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            RestorePose();
        }

        internal void BindCleanClips(Stage3AnimationClips clips)
        {
            foreach (AttackDefinition attack in _attacks)
            {
                Stage1WhiteboxSetupMenu.SetReference(attack, "_clip", clips[Stage3CombatAnimator.Motions[(int)attack.MoveId]]);
            }

            BindWindup(Move.A1Windup, Move.A1, Move.A1Charge);
            BindWindup(Move.B1Windup, Move.B1, Move.B1Charge);
            BindWindup(Move.C1Windup, Move.C1, Move.C1Charge);
            BindWindup(Move.A2Windup, Move.A2, Move.A2Charge);
            foreach (AttackDefinition attack in _attacks)
            {
                if (!attack.IsValid())
                {
                    throw new InvalidOperationException("招式或刀轨不完整：" + attack.name);
                }
            }
        }

        internal static void BakeStage4(Transform model, Transform socket, AttackDefinition target, AnimationClip rawClip, WeaponDefinition weapon)
        {
            if (target.IsWindup)
            {
                throw new InvalidOperationException("不能将预备动作烘焙为 Stage 4 命中轨。");
            }

            using var data = new SerializedObject(target);
            BakeStage4(model, socket, data, rawClip, weapon, target.Duration, target);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void BakeStage4(Transform model, Transform socket, SerializedObject data, AnimationClip rawClip,
            WeaponDefinition weapon, float duration, AttackDefinition existing = null)
        {
            SerializedProperty tracks = data.FindProperty("_tracks");
            if (!(duration > 0f) || tracks.arraySize == 0 || rawClip == null || !(weapon.BladeHalfExtents.sqrMagnitude > 0f))
            {
                throw new InvalidOperationException("Stage 4 烘焙需要有效的出招时轴、刀盒与动画。");
            }

            var baker = new Stage3AttackBaker(model, socket);
            try
            {
                baker.BakeAuthoredTracks(tracks, rawClip, duration, existing);
            }
            finally
            {
                baker.RestorePose();
            }
        }

        private void BakeAuthoredTracks(SerializedProperty tracks, AnimationClip clip, float duration, AttackDefinition existing)
        {
            float timeScale = clip.length / duration;
            for (int index = 0; index < tracks.arraySize; index++)
            {
                SerializedProperty track = tracks.GetArrayElementAtIndex(index);
                float start = track.FindPropertyRelative("_start").floatValue;
                float end = track.FindPropertyRelative("_end").floatValue;
                if (existing != null)
                {
                    if (!existing.TryGetTrack(index, out var window))
                    {
                        throw new InvalidOperationException("无法读取 Stage 4 命中轨：" + existing.name);
                    }

                    start = window.Start;
                    end = window.End;
                }

                SerializedProperty keys = track.FindPropertyRelative("_poseKeys");
                int firstGrid = Mathf.FloorToInt(start * AttackDefinition.BakeRate) + 1;
                int lastGrid = Mathf.CeilToInt(end * AttackDefinition.BakeRate) - 1;
                keys.arraySize = lastGrid - firstGrid + 3;
                Quaternion previous = Quaternion.identity;
                for (int key = 0; key < keys.arraySize; key++)
                {
                    float time = key == 0 ? start : key == keys.arraySize - 1 ? end
                        : (firstGrid + key - 1) / (float)AttackDefinition.BakeRate;
                    previous = SampleStage4Key(keys.GetArrayElementAtIndex(key), clip, time, timeScale, previous);
                }
            }

        }

        private Quaternion SampleStage4Key(SerializedProperty key, AnimationClip clip, float time, float timeScale, Quaternion previous)
        {
            clip.SampleAnimation(_model.gameObject, Mathf.Min(clip.length, time * timeScale));
            Vector3 position = _rootToCharacter.MultiplyPoint3x4(_root.InverseTransformPoint(_socket.position));
            Quaternion rotation = (_bindRotation * Quaternion.Inverse(_root.rotation) * _socket.rotation).normalized;
            if (Quaternion.Dot(previous, rotation) < 0f)
            {
                rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
            }

            key.FindPropertyRelative("_time").floatValue = time;
            key.FindPropertyRelative("_position").vector3Value = position;
            key.FindPropertyRelative("_rotation").quaternionValue = rotation;
            return rotation;
        }

        private void BindWindup(Move windup, Move normal, Move charge)
        {
            Stage1WhiteboxSetupMenu.SetReference(this[windup], "_normal", this[normal]);
            Stage1WhiteboxSetupMenu.SetReference(this[windup], "_charge", this[charge]);
        }

        private void BakeDelivery(SerializedObject data, AttackDefinition attack, AnimationClip raw)
        {
            bool doubleTrack = attack.MoveId == Move.C2;
            var tracks = data.FindProperty("_tracks");
            tracks.arraySize = doubleTrack ? 2 : 1;
            for (int i = 0; i < tracks.arraySize; i++)
            {
                var track = tracks.GetArrayElementAtIndex(i);
                track.FindPropertyRelative("_subDamageId").intValue = i;
                track.FindPropertyRelative("_usePresetWindow").boolValue = true;
                float start = i == 0 ? attack.FirstActiveTime : 37137f / 65536f;
                float end = doubleTrack && i == 0 ? 18568f / 65536f : attack.LastActiveTime;
                var keys = track.FindPropertyRelative("_poseKeys");
                int firstGrid = Mathf.FloorToInt(start * AttackDefinition.BakeRate) + 1;
                int lastGrid = Mathf.CeilToInt(end * AttackDefinition.BakeRate) - 1;
                keys.arraySize = lastGrid - firstGrid + 3;
                Quaternion previous = Quaternion.identity;
                for (int k = 0; k < keys.arraySize; k++)
                {
                    float time = k == 0 ? start : k == keys.arraySize - 1 ? end : (firstGrid + k - 1) / (float)AttackDefinition.BakeRate;
                    raw.SampleAnimation(_model.gameObject, time);
                    // 同一采样刻消去动画根运动，再放回角色静止时的骨架坐标系。
                    Vector3 position = _rootToCharacter.MultiplyPoint3x4(_root.InverseTransformPoint(_socket.position));
                    Quaternion rotation = (_bindRotation * Quaternion.Inverse(_root.rotation) * _socket.rotation).normalized;
                    if (k > 0 && Quaternion.Dot(previous, rotation) < 0f)
                    {
                        rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
                    }

                    var key = keys.GetArrayElementAtIndex(k);
                    key.FindPropertyRelative("_time").floatValue = time;
                    key.FindPropertyRelative("_position").vector3Value = position;
                    key.FindPropertyRelative("_rotation").quaternionValue = rotation;
                    previous = rotation;
                }
            }
        }

        private static void ConfigureTraining(SerializedObject data, int index)
        {
            bool heavy = index == 17;
            data.FindProperty("_overrideStrike").boolValue = true;
            var strike = data.FindProperty("_strike");
            strike.FindPropertyRelative("_moveCompoundingMod").floatValue = heavy ? 1f : 0f;
            strike.FindPropertyRelative("_poiseDamageOffset").floatValue = heavy ? 1f : 0f;
            strike.FindPropertyRelative("_kickbackMulti").floatValue = heavy ? 2f : 1f;
            strike.FindPropertyRelative("_breaksBlock").boolValue = heavy;
            strike.FindPropertyRelative("_parryable").enumValueIndex = index == 18 ? (int)AttackDefinition.ParryableMode.Unparryable : 0;
            strike.FindPropertyRelative("_knockDown").boolValue = index == 19;
            strike.FindPropertyRelative("_knockUpSpeed").floatValue = index == 19 ? 3f : 0f;
        }

        private void RestorePose()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].SetLocalPositionAndRotation(_bindPose[i].position, _bindPose[i].rotation);
                _bones[i].localScale = _bindScale[i];
            }
        }
    }
}
