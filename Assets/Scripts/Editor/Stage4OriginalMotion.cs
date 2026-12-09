using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using Move = Game.Items.AttackDefinition.Move;
using Spec = Game.Editor.Stage4AnimationClips.ClipSpec;
using MoveSpec = Game.Editor.Stage4MeleeData.MoveSpec;

namespace Game.Editor
{
    internal sealed class Stage4OriginalMotion
    {
        private const int SampleRate = 30;

        private static readonly string[] Channels =
        {
            "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w"
        };

        private readonly Transform _model;

        private readonly Transform _character;

        private readonly Transform _root;

        private readonly Transform _spine;

        private readonly Arm _right;

        private readonly Arm _left;

        private readonly Transform _rightLeg;

        private readonly Transform _leftLeg;

        private readonly Transform _rightKnee;

        private readonly Transform _leftKnee;

        private readonly Transform[] _bones;

        private readonly Pose[] _rest;

        internal Stage4OriginalMotion(Transform model)
        {
            _model = model;
            _character = model.parent.parent;
            _root = Find("root_JNT");
            _spine = Find("spineC1_mainJoint2_JNT");
            _right = MakeArm("armR1", "RightHandWeaponSocket", "armR1_hand_weapon_socket");
            _left = MakeArm("armL1", "LeftHandShieldSocket", "armL1_forearm_shield_socket");
            _rightLeg = Find("legR1_mainJoint1_JNT");
            _leftLeg = Find("legL1_mainJoint1_JNT");
            _rightKnee = Find("legR1_mainJoint2_JNT");
            _leftKnee = Find("legL1_mainJoint2_JNT");
            _bones = new[] { _root, _spine, _right.Upper, _right.Forearm, _right.Grip, _left.Upper, _left.Forearm,
                _left.Grip, _rightLeg, _leftLeg, _rightKnee, _leftKnee };
            _rest = new Pose[_bones.Length];
            for (int index = 0; index < _bones.Length; index++)
            {
                _rest[index] = new Pose(_bones[index].localPosition, _bones[index].localRotation);
            }
        }

        internal AnimationClip Create(in Spec spec)
        {
            var clip = new AnimationClip { name = spec.Key, frameRate = 60f };
            var curves = new CurveSet[_bones.Length];
            for (int index = 0; index < _bones.Length; index++)
            {
                curves[index] = new CurveSet(AnimationUtility.CalculateTransformPath(_bones[index], _model));
            }

            MoveSpec? move = FindMove(spec.Key);
            var times = new SortedSet<float>();
            int count = Mathf.CeilToInt(spec.Duration * SampleRate);
            for (int index = 0; index <= count; index++)
            {
                times.Add(spec.Duration * index / count);
            }

            if (move.HasValue)
            {
                MarkStrokeTimes(times, move.Value, spec.Duration);
            }

            foreach (float time in times)
            {
                Restore();
                PoseFrame(spec.Key, time / spec.Duration, move);
                for (int index = 0; index < curves.Length; index++)
                {
                    curves[index].Add(time, _bones[index]);
                }
            }

            Restore();
            foreach (CurveSet curve in curves)
            {
                curve.Write(clip);
            }

            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private static MoveSpec? FindMove(string key)
        {
            if (key == Stage4MeleeData.TorchA.Key)
            {
                return Stage4MeleeData.TorchA;
            }

            if (key == Stage4MeleeData.TorchB.Key)
            {
                return Stage4MeleeData.TorchB;
            }

            foreach (MoveSpec move in Stage4MeleeData.Greatsword)
            {
                if (key == move.Key)
                {
                    return move;
                }
            }

            return Stage4RuneAssets.FindMotion(key);
        }

        private static void MarkStrokeTimes(SortedSet<float> times, MoveSpec move, float length)
        {
            for (int index = 0; index < move.Tracks.Length / 3; index++)
            {
                float start = move.TrackStart(index);
                float end = move.TrackEnd(index);
                times.Add(length * start / move.Duration);
                times.Add(length * ((start + end) * 0.5f) / move.Duration);
                times.Add(length * end / move.Duration);
            }
        }

        private void PoseFrame(string key, float normalized, MoveSpec? move)
        {
            if (move.HasValue)
            {
                PoseStrike(move.Value, normalized);
            }
            else if (key.StartsWith("Torch", StringComparison.Ordinal))
            {
                PoseTorch(key, normalized);
            }
            else if (key.StartsWith("Bow", StringComparison.Ordinal) || key.StartsWith("Arrow", StringComparison.Ordinal) || key == "Quickshot")
            {
                PoseBow(key, normalized);
            }
            else if (key.StartsWith("Return", StringComparison.Ordinal) || key is "Heal" or "WhisperInteract")
            {
                PoseUtility(key, normalized);
            }
            else if (key == "FoodEat" || key.StartsWith("DrinkPotion", StringComparison.Ordinal) || key == "BladeOil")
            {
                PoseConsumable(key, normalized);
            }
            else if (key.StartsWith("Bomb", StringComparison.Ordinal))
            {
                PoseBomb(key, normalized);
            }
            else if (key.StartsWith("Chest", StringComparison.Ordinal) || key == "Pickup")
            {
                PoseLoot(key, normalized);
            }
            else if (key is "ChopTree" or "MineOre" or "DigSpot")
            {
                PoseTool(key, normalized);
            }
            else if (key.StartsWith("Edge", StringComparison.Ordinal))
            {
                PoseEdge(key, normalized);
            }
            else if (key.StartsWith("Ladder", StringComparison.Ordinal))
            {
                PoseLadder(key, normalized);
            }
            else
            {
                PoseStride(key, normalized);
            }
        }

        private void PoseStrike(MoveSpec move, float normalized)
        {
            bool torch = move.ExactTorchTiming.x > 0f;
            float sign = (move.Move == Move.TorchA || (int)move.Move % 2 == 0) ? 1f : -1f;
            float angle = StrokeAngle(move, normalized * move.Duration) * sign;
            float radians = angle * Mathf.Deg2Rad;
            float height = 0.98f + 0.15f * Mathf.Sin(normalized * (float)Math.PI);
            RotateLocal(_spine, 7f + 9f * Mathf.Sin(normalized * Mathf.PI), angle * 0.26f, 0f);
            Vector3 axis = new Vector3(Mathf.Sin(radians), 0.24f * Mathf.Sin(normalized * (float)Math.PI), Mathf.Cos(radians));
            Vector3 grip = new Vector3(Mathf.Sin(radians) * (torch ? 0.33f : 0.39f), height,
                (torch ? 0.53f : 0.48f) + 0.10f * Mathf.Cos(radians));
            SetArm(torch ? _left : _right, grip, axis);
            if (!torch)
            {
                SetArm(_left, grip - axis * 0.14f + new Vector3(-0.11f, 0f, 0.01f), axis);
            }

            RotateLocal(_rightLeg, -10f * Mathf.Sin(normalized * Mathf.PI), 0f, 0f);
            RotateLocal(_leftLeg, 8f * Mathf.Sin(normalized * Mathf.PI), 0f, 0f);
        }

        private static float StrokeAngle(MoveSpec move, float time)
        {
            if (move.Tracks.Length == 0)
            {
                return Mathf.SmoothStep(-22f, -76f, Mathf.Clamp01(time / move.Duration));
            }

            if (time < move.TrackStart(0))
            {
                return Mathf.SmoothStep(-24f, -72f, time / move.TrackStart(0));
            }

            int count = move.Tracks.Length / 3;
            for (int index = 0; index < count; index++)
            {
                float start = move.TrackStart(index);
                float end = move.TrackEnd(index);
                if (time < end)
                {
                    float side = index % 2 == 0 ? 1f : -1f;
                    return side * Mathf.SmoothStep(-72f, 72f, Mathf.Clamp01((time - start) / (end - start)));
                }
            }

            float last = move.TrackEnd(count - 1);
            float settle = Mathf.Clamp01((time - last) / Mathf.Max(0.001f, move.Duration - last));
            return Mathf.SmoothStep(count == 1 ? 72f : -72f, 0f, settle);
        }

        private void PoseStride(string key, float phase)
        {
            bool idle = key.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0;
            float wave = Mathf.Sin(phase * Mathf.PI * 2f);
            float stride = idle ? 0f : key.StartsWith("run", StringComparison.Ordinal) ? 39f
                : key.StartsWith("jog", StringComparison.Ordinal) || key.Contains("Fast") ? 27f : 15f;
            float direction = DirectionAngle(key) * Mathf.Deg2Rad;
            float pitch = Mathf.Cos(direction) * stride * wave;
            float roll = Mathf.Sin(direction) * stride * wave;
            RotateLocal(_rightLeg, pitch, 0f, roll);
            RotateLocal(_leftLeg, -pitch, 0f, -roll);
            RotateLocal(_rightKnee, Mathf.Max(0f, -wave * stride * 0.6f), 0f, 0f);
            RotateLocal(_leftKnee, Mathf.Max(0f, wave * stride * 0.6f), 0f, 0f);
            float lean = key.Contains("LeanL") ? -12f : key.Contains("LeanR") ? 12f : 0f;
            RotateLocal(_spine, key.StartsWith("sneak", StringComparison.Ordinal) ? 15f : stride * 0.25f, wave * 5f, lean);
            Vector3 grip = new Vector3(0.26f, 1.03f + wave * 0.045f, 0.31f);
            Vector3 axis = new Vector3(0.60f, 0.75f, 0.28f);
            SetArm(_right, grip, axis);
            SetArm(_left, grip + new Vector3(-0.27f, -0.09f, -0.05f), axis);
        }

        private static float DirectionAngle(string key)
        {
            if (key.EndsWith("180", StringComparison.Ordinal))
            {
                return 180f;
            }

            int side = key.LastIndexOfAny(new[] { 'R', 'L' });
            return side >= 0 && int.TryParse(key.Substring(side + 1), out int angle) ? (key[side] == 'L' ? -angle : angle) : 0f;
        }

        private void PoseTorch(string key, float phase)
        {
            float raise = key == "TorchWarmup" ? Mathf.SmoothStep(0f, 1f, phase) : key == "TorchHeld" ? 1f : 0f;
            float sway = Mathf.Sin(phase * Mathf.PI * 2f);
            float turn = key == "TorchRunLeft180" ? -1f : key == "TorchRunRight180" ? 1f : 0f;
            RotateLocal(_spine, 4f, turn * Mathf.Sin(phase * Mathf.PI) * 55f, sway * 2f);
            if (turn != 0f)
            {
                RotateLocal(_rightLeg, -24f * sway, turn * 17f * phase, 0f);
                RotateLocal(_leftLeg, 24f * sway, turn * 17f * phase, 0f);
            }

            SetArm(_left, new Vector3(-0.37f, 0.81f + 0.48f * raise + sway * 0.016f, 0.22f + 0.16f * raise),
                new Vector3(-0.14f, 0.96f, 0.22f));
        }

        private void PoseBow(string key, float phase)
        {
            bool release = key is "Quickshot" or "BowFollowUp" or "ArrowResolve" or "ArrowChargedResolve";
            float wave = Mathf.Sin(phase * Mathf.PI * 2f);
            float draw = key == "ArrowFullHold" ? 1f : release ? 1f - Mathf.SmoothStep(0f, 1f, phase)
                : key == "ArrowWindup" ? Mathf.SmoothStep(0f, 1f, phase) : key == "BowIdle" ? 0f : 0.35f + 0.12f * wave;
            RotateLocal(_spine, -3f, 12f + draw * 20f, -4f);
            SetArm(_right, new Vector3(0.20f, 1.14f + 0.09f * draw, 0.54f), new Vector3(0.03f, 0.98f, 0.17f));
            SetArm(_left, new Vector3(-0.18f - 0.14f * draw, 1.11f + 0.13f * draw, 0.46f - 0.39f * draw), Vector3.forward);
        }

        private void PoseUtility(string key, float phase)
        {
            float reach = key switch
            {
                "ReturnStart" => Mathf.SmoothStep(0f, 1f, phase),
                "ReturnLoop" => 0.95f + 0.05f * Mathf.Cos(phase * 2f * Mathf.PI),
                "ReturnSuccess" or "ReturnFail" => 1f - Mathf.SmoothStep(0f, 1f, phase),
                _ => Mathf.Sin(phase * Mathf.PI)
            };
            float bow = key == "WhisperInteract" ? 28f : key == "ReturnFail" ? -10f : 8f;
            RotateLocal(_spine, bow * reach, 0f, 0f);
            float height = (key == "WhisperInteract" ? -0.12f : 0.34f) * reach;
            SetArm(_right, new Vector3(0.28f - 0.14f * reach, 0.93f + height, 0.20f + 0.25f * reach), Vector3.up);
            SetArm(_left, new Vector3(-0.28f + 0.14f * reach, 0.93f + height, 0.20f + 0.25f * reach), Vector3.up);
        }

        private void PoseConsumable(string key, float time)
        {
            float raise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time * 4f))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.67f) * 3f)));
            if (key == "BladeOil")
            {
                float stroke = Mathf.Sin(time * Mathf.PI * 2f);
                RotateLocal(_spine, 15f * raise, 12f * raise, 0f);
                SetArm(_right, new Vector3(0.28f, 0.91f + 0.13f * raise, 0.42f), Vector3.right);
                SetArm(_left, new Vector3(-0.25f + 0.42f * raise, 0.92f + 0.07f * stroke, 0.43f), Vector3.up);
                return;
            }

            bool torch = key == "DrinkPotionOneHandTorch";
            bool heavy = key == "DrinkPotionGreatsword";
            bool empty = key == "DrinkPotion";
            float gesture = key == "FoodEat" ? 0.025f * Mathf.Sin(time * 8f * Mathf.PI) : 0f;
            RotateLocal(_spine, (key == "FoodEat" ? 6f : -9f) * raise, heavy ? -12f * raise : 0f, 0f);
            SetArm(_right, new Vector3(0.28f - 0.22f * raise, 0.93f + (0.44f + gesture) * raise, 0.21f + 0.05f * raise),
                new Vector3(0.1f, 1f, -0.55f * raise));
            SetArm(_left, new Vector3(torch ? -0.37f : -0.25f, torch ? 1.22f : 0.88f + (empty ? 0.1f : 0f) * raise,
                heavy ? 0.12f : 0.27f), heavy ? Vector3.back : Vector3.up);
        }

        private void PoseBomb(string key, float time)
        {
            float ready = key == "BombStart" ? Mathf.SmoothStep(0f, 1f, time) : 1f;
            float throwProgress = key == "BombThrow" ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time * 1.7f)) : 0f;
            float recover = key == "BombThrow" ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.62f) / 0.38f)) : 0f;
            float hold = key == "BombAim" ? Mathf.Sin(time * 2f * Mathf.PI) * 0.018f : 0f;
            RotateLocal(_spine, (23f * throwProgress - 8f * ready) * (1f - recover),
                (-24f * ready + 42f * throwProgress) * (1f - recover), 0f);
            SetArm(_right, new Vector3(0.27f + 0.16f * ready, 0.90f + (0.35f * ready + hold) * (1f - recover),
                0.19f + (-0.28f * ready + 0.69f * throwProgress) * (1f - recover)), new Vector3(0.24f, 1f, throwProgress));
            SetArm(_left, new Vector3(-0.27f, 0.92f + 0.09f * ready, 0.24f + 0.17f * ready), Vector3.up);
            RotateLocal(_rightLeg, -10f * ready * (1f - recover), 0f, 0f);
            RotateLocal(_leftLeg, 14f * ready * (1f - recover), 0f, 0f);
        }

        private void PoseTool(string key, float time)
        {
            float hit = key == "DigSpot" ? 0.95f : key == "MineOre" ? 0.39f : 0.38f;
            float lift = time < hit ? Mathf.Sin(time / hit * Mathf.PI * 0.75f) : 0.71f * (1f - time) / (1f - hit);
            float bend = Mathf.Sin(time * Mathf.PI);
            float side = key == "ChopTree" ? 0.34f * Mathf.Sin(2f * Mathf.PI * time) : 0f;
            float height = key == "DigSpot" ? 0.88f : 1.02f + 0.38f * lift;
            var hand = new Vector3(0.22f + side, height - 0.13f * bend, 0.26f + 0.25f * bend);
            RotateLocal(_spine, (key == "DigSpot" ? 34f : 18f) * bend, side * 80f, 0f);
            SetArm(_right, hand, new Vector3(side, 0.70f, 0.35f + bend));
            SetArm(_left, hand + new Vector3(-0.28f, -0.15f, 0.09f), Vector3.up);
            RotateLocal(_rightKnee, 15f * bend, 0f, 0f);
            RotateLocal(_leftKnee, 23f * bend, 0f, 0f);
        }

        private void PoseLoot(string key, float time)
        {
            float reach = key switch
            {
                "ChestOpen" => Mathf.SmoothStep(0f, 1f, time),
                "ChestLoop" => 1f - 0.07f * (1f - Mathf.Cos(2f * Mathf.PI * time)),
                "ChestExit" => 1f - Mathf.SmoothStep(0f, 1f, time),
                "ChestGrab" => 0.72f + 0.28f * Mathf.Sin(Mathf.PI * time),
                _ => Mathf.Sin(Mathf.PI * time)
            };
            float squeeze = key == "ChestGrab" ? 0.11f : 0f;
            RotateLocal(_spine, 39f * reach, 0f, 0f);
            RotateLocal(_rightKnee, 25f * reach, 0f, 0f);
            RotateLocal(_leftKnee, 29f * reach, 0f, 0f);
            SetArm(_right, new Vector3(0.26f - squeeze * reach, 0.91f - 0.35f * reach, 0.2f + 0.38f * reach), Vector3.forward);
            SetArm(_left, new Vector3(-0.26f + squeeze * reach, 0.91f - 0.26f * reach, 0.2f + 0.36f * reach), Vector3.forward);
        }

        private void PoseEdge(string key, float time)
        {
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time * 3f));
            float settle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.65f) / 0.35f));
            float brace = reach * settle;
            float height = key switch
            {
                "Edge0_5m" => 0.16f,
                "Edge2m" => 0.60f,
                _ => 0.40f
            };
            bool greatsword = key == "EdgeGreatsword1m";
            RotateLocal(_spine, 26f * brace, greatsword ? -22f * brace : 0f, 0f);
            SetArm(_left, new Vector3(-0.28f, 0.96f + height * brace, 0.16f + 0.42f * brace), Vector3.forward);
            SetArm(_right, new Vector3(0.28f, 0.96f + height * brace, 0.16f + (greatsword ? -0.14f : 0.42f) * brace),
                greatsword ? Vector3.up : Vector3.forward);
            RotateLocal(_rightLeg, -49f * brace, 0f, 0f);
            RotateLocal(_leftLeg, -31f * Mathf.Sin(Mathf.PI * time), 0f, 0f);
            RotateLocal(_rightKnee, 38f * brace, 0f, 0f);
            RotateLocal(_leftKnee, 23f * brace, 0f, 0f);
        }

        private void PoseLadder(string key, float time)
        {
            float wave = Mathf.Sin(time * 2f * Mathf.PI);
            float grip = 1f;
            float step = key switch
            {
                "LadderUp" => wave,
                "LadderSlowDown" => -Mathf.Cos(time * 2f * Mathf.PI),
                "LadderIdleL" => -0.64f + 0.03f * wave,
                "LadderIdleR" => 0.64f + 0.03f * wave,
                "LadderSlide" => 0.07f * wave,
                "LadderSlideEnter" => 0.55f * (1f - time),
                "LadderSlideToIdleL" => -0.64f * time,
                "LadderSlideToIdleR" => 0.64f * time,
                "LadderOnTopLeft" => -Mathf.Sin(time * Mathf.PI),
                "LadderOnTopRight" => Mathf.Sin(time * Mathf.PI),
                "LadderKick" => 1.8f * Mathf.Sin(Mathf.PI * time),
                _ => 0.5f * Mathf.Sin(Mathf.PI * time)
            };
            if (key is "LadderOnBottom" or "LadderOnTopLeft" or "LadderOnTopRight")
            {
                grip = Mathf.SmoothStep(0f, 1f, time);
            }
            else if (key is "LadderOffTop" or "LadderOffBottom" or "LadderKick")
            {
                grip = key == "LadderKick" ? 0.30f : 1f - Mathf.SmoothStep(0f, 1f, time);
            }

            RotateLocal(_spine, 14f * grip, 9f * step * grip, 0f);
            SetArm(_right, new Vector3(0.30f, 0.93f + (0.40f + 0.14f * step) * grip, 0.15f + 0.44f * grip), Vector3.forward);
            SetArm(_left, new Vector3(-0.30f, 0.93f + (0.40f - 0.14f * step) * grip, 0.15f + 0.44f * grip), Vector3.forward);
            RotateLocal(_rightLeg, -16f * grip - 24f * step, 0f, 0f);
            RotateLocal(_leftLeg, -16f * grip + 24f * step, 0f, 0f);
            RotateLocal(_rightKnee, Mathf.Max(0f, 22f * (grip + step)), 0f, 0f);
            RotateLocal(_leftKnee, Mathf.Max(0f, 22f * (grip - step)), 0f, 0f);
        }

        private void SetArm(Arm arm, Vector3 localGoal, Vector3 localBlade)
        {
            Vector3 goal = _character.TransformPoint(localGoal);
            Vector3 upper = arm.Forearm.position - arm.Upper.position;
            arm.Upper.rotation = Quaternion.FromToRotation(upper, goal - arm.Upper.position) * arm.Upper.rotation;
            Vector3 forearm = arm.Grip.position - arm.Forearm.position;
            arm.Forearm.rotation = Quaternion.FromToRotation(forearm, goal - arm.Forearm.position) * arm.Forearm.rotation;
            Vector3 axis = _character.TransformDirection(localBlade).normalized;
            Vector3 front = Vector3.ProjectOnPlane(_character.forward, axis);
            if (front.sqrMagnitude < 0.001f)
            {
                front = Vector3.ProjectOnPlane(_character.up, axis);
            }

            Quaternion orientation = Quaternion.LookRotation(front, axis);
            arm.Grip.rotation = orientation * Quaternion.Inverse(arm.Attachment.localRotation);
            arm.Grip.position += goal - arm.Attachment.position;
        }

        private static void RotateLocal(Transform bone, float pitch, float yaw, float roll)
        {
            bone.localRotation *= Quaternion.Euler(pitch, yaw, roll);
        }

        private Arm MakeArm(string prefix, string socket, string mount)
        {
            return new Arm(Find(prefix + "_mainJoint1_JNT"), Find(prefix + "_mainJoint2_JNT"), Find(mount), Find(socket));
        }

        private Transform Find(string bone)
        {
            Transform match = Array.Find(_model.GetComponentsInChildren<Transform>(true), node => node.name == bone);
            return match != null ? match : throw new InvalidDataException("Hero 骨架缺少 " + bone);
        }

        private void Restore()
        {
            for (int index = 0; index < _bones.Length; index++)
            {
                _bones[index].SetLocalPositionAndRotation(_rest[index].position, _rest[index].rotation);
            }
        }

        private readonly struct Arm
        {
            internal Arm(Transform upper, Transform forearm, Transform grip, Transform attachment)
            {
                Upper = upper;
                Forearm = forearm;
                Grip = grip;
                Attachment = attachment;
            }

            internal Transform Upper { get; }

            internal Transform Forearm { get; }

            internal Transform Grip { get; }

            internal Transform Attachment { get; }
        }

        private sealed class CurveSet
        {
            private readonly string _path;

            private readonly List<Keyframe>[] _keys = new List<Keyframe>[Channels.Length];

            internal CurveSet(string path)
            {
                _path = path;
                for (int index = 0; index < _keys.Length; index++)
                {
                    _keys[index] = new List<Keyframe>();
                }
            }

            internal void Add(float time, Transform bone)
            {
                Vector3 p = bone.localPosition;
                Quaternion q = bone.localRotation;
                _keys[0].Add(new Keyframe(time, p.x));
                _keys[1].Add(new Keyframe(time, p.y));
                _keys[2].Add(new Keyframe(time, p.z));
                _keys[3].Add(new Keyframe(time, q.x));
                _keys[4].Add(new Keyframe(time, q.y));
                _keys[5].Add(new Keyframe(time, q.z));
                _keys[6].Add(new Keyframe(time, q.w));
            }

            internal void Write(AnimationClip clip)
            {
                for (int index = 0; index < Channels.Length; index++)
                {
                    EditorCurveBinding binding = EditorCurveBinding.FloatCurve(_path, typeof(Transform), Channels[index]);
                    AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(_keys[index].ToArray()));
                }
            }
        }
    }
}
