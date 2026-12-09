using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using Game.Characters.Presentation;

namespace Game.Editor
{
    internal static class Stage4Animator
    {
        private static readonly string[] Directions = { "R135", "R90", "R45", "", "L45", "L90", "L135" };

        internal static AnimatorController Build(AnimatorController controller, Transform model, Stage4AnimationClips clips)
        {
            AnimatorStateMachine root = controller.layers[0].stateMachine;
            AnimatorStateMachine torch = UpperLayer(controller, Stage4AnimationPlayback.TorchLayer, BuildMask(model, "TorchUpper", true));
            AnimatorStateMachine item = UpperLayer(controller, Stage4AnimationPlayback.UpperItemLayer, BuildMask(model, "UpperItem", false));
            foreach (Stage4AnimationClips.ClipSpec slot in Stage4AnimationClips.Slots)
            {
                bool upperItem = Stage4AnimationPlayback.IsItemUpper(slot.Key);
                AnimatorStateMachine machine = upperItem ? item : Stage4AnimationPlayback.IsTorchUpper(slot.Key) ? torch : root;
                AnimatorState state = Stage1WhiteboxSetupMenu.State(machine,
                    Stage4AnimationPlayback.StatePrefix + slot.Key, Vector3.zero);
                state.motion = clips.Get(slot.Key);
                state.writeDefaultValues = true;
                bool timed = !slot.Loop && slot.Key is not ("TorchRunLeft180" or "TorchRunRight180");
                state.speed = 1f;
                state.speedParameter = timed ? (upperItem ? Stage4AnimationPlayback.ItemActionSpeedParameter : "ActionSpeed") : string.Empty;
                state.speedParameterActive = timed;
                state.timeParameterActive = Stage4AnimationPlayback.UsesClimbPhase(slot.Key);
                state.timeParameter = state.timeParameterActive ? Stage4AnimationPlayback.ClimbPhaseParameter : string.Empty;
                EditorUtility.SetDirty(state);
            }

            AnimatorStateMachine failure = UpperLayer(controller, Stage4AnimationPlayback.ReturnFailLayer, BuildMask(model, "ReturnFail", false));
            AnimatorState fail = Stage1WhiteboxSetupMenu.State(failure, Stage4AnimationPlayback.StatePrefix + "ReturnFail", Vector3.zero);
            fail.motion = clips.Get("ReturnFail");
            fail.speed = 1f;
            fail.speedParameterActive = false;
            fail.writeDefaultValues = true;
            EditorUtility.SetDirty(fail);

            SetGround(root, Stage4AnimationPlayback.GreatswordGround, GreatswordGround(controller, clips));
            SetGround(root, Stage4AnimationPlayback.GreatswordCombat, GreatswordCombat(controller, clips));
            SetGround(root, Stage4AnimationPlayback.GreatswordStealth, Tree(controller, "Stage4GreatswordStealth", "Speed",
                Clip(clips, "sneakIdle", 0f), Clip(clips, "sneakWalk", 1.75f)));
            SetGround(root, Stage4AnimationPlayback.BowGround, Tree(controller, "Stage4BowGround", "Speed",
                Clip(clips, "BowIdle", 0f), Clip(clips, "walk", 1.5f), Clip(clips, "jog", 3f), Clip(clips, "run", 6f)));
            if (Array.FindIndex(controller.parameters, parameter => parameter.name == Stage4AnimationPlayback.ItemActionSpeedParameter) < 0)
            {
                controller.AddParameter(new AnimatorControllerParameter
                {
                    name = Stage4AnimationPlayback.ItemActionSpeedParameter,
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 1f
                });
            }

            if (Array.FindIndex(controller.parameters, parameter => parameter.name == Stage4AnimationPlayback.ClimbPhaseParameter) < 0)
            {
                controller.AddParameter(Stage4AnimationPlayback.ClimbPhaseParameter, AnimatorControllerParameterType.Float);
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorStateMachine UpperLayer(AnimatorController controller, string name, AvatarMask mask)
        {
            int index = Array.FindIndex(controller.layers, layer => layer.name == name);
            if (index < 0)
            {
                controller.AddLayer(name);
                index = controller.layers.Length - 1;
            }

            AnimatorControllerLayer[] layers = controller.layers;
            layers[index].defaultWeight = 0f;
            layers[index].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[index].avatarMask = mask;
            controller.layers = layers;
            return layers[index].stateMachine;
        }

        private static AvatarMask BuildMask(Transform model, string key, bool torch)
        {
            string path = Stage4AssetSetupMenu.ConfigFolder + key + ".mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (mask == null)
            {
                mask = new AvatarMask { name = key };
                AssetDatabase.CreateAsset(mask, path);
            }

            Transform[] bones = model.GetComponentsInChildren<Transform>(true);
            mask.transformCount = bones.Length;
            for (int index = 0; index < bones.Length; index++)
            {
                string relative = AnimationUtility.CalculateTransformPath(bones[index], model);
                string name = bones[index].name;
                bool upper = name.StartsWith("spineC1_mainJoint", StringComparison.Ordinal)
                    && !name.StartsWith("spineC1_mainJoint1", StringComparison.Ordinal);
                upper |= relative.Contains("/armL1_") || relative.Contains("/shoulderL1_") || name == "LeftHandShieldSocket";
                if (!torch)
                {
                    upper = relative.Contains("/spineC1_mainJoint2_JNT") || relative.Contains("/armL1_")
                        || relative.Contains("/armR1_") || relative.Contains("/shoulderL1_") || relative.Contains("/shoulderR1_");
                }

                mask.SetTransformPath(index, relative);
                mask.SetTransformActive(index, upper);
            }

            for (int index = 0; index < (int)AvatarMaskBodyPart.LastBodyPart; index++)
            {
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)index, false);
            }

            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static BlendTree GreatswordGround(AnimatorController controller, Stage4AnimationClips clips)
        {
            BlendTree jog = Tree(controller, "Stage4GreatswordJogLean", "Lean", Clip(clips, "jogLeanR45", -1f),
                Clip(clips, "jog", 0f), Clip(clips, "jogLeanL45", 1f));
            BlendTree run = Tree(controller, "Stage4GreatswordRunLean", "Lean", Clip(clips, "runLeanR45", -0.8f),
                Clip(clips, "run", 0f), Clip(clips, "runLeanL45", 0.8f));
            return Tree(controller, "Stage4GreatswordGround", "Speed", Clip(clips, "idle", 0f), Clip(clips, "walk", 1.5f),
                MotionAt(jog, 3f), MotionAt(run, 6f));
        }

        private static BlendTree GreatswordCombat(AnimatorController controller, Stage4AnimationClips clips)
        {
            BlendTree slow = DirectionTree(controller, clips, "combatWalkSlow");
            BlendTree fast = DirectionTree(controller, clips, "combatWalkFast");
            return Tree(controller, "Stage4GreatswordCombat", "Speed", Clip(clips, "combatIdle", 0f),
                MotionAt(slow, 1.5f), MotionAt(fast, 3f));
        }

        private static BlendTree DirectionTree(AnimatorController controller, Stage4AnimationClips clips, string key)
        {
            var children = new ChildMotion[9];
            children[0] = Clip(clips, key + "180", -180f);
            for (int index = 0; index < Directions.Length; index++)
            {
                children[index + 1] = Clip(clips, key + Directions[index], -135f + index * 45f);
            }

            children[8] = Clip(clips, key + "180", 180f);
            return Tree(controller, "Stage4_" + key, "Direction", children);
        }

        private static void SetGround(AnimatorStateMachine machine, string name, Motion motion)
        {
            AnimatorState state = Stage1WhiteboxSetupMenu.State(machine, name, Vector3.zero);
            state.motion = motion;
            state.writeDefaultValues = true;
            EditorUtility.SetDirty(state);
        }

        private static BlendTree Tree(AnimatorController owner, string name, string parameter, params ChildMotion[] children)
        {
            string path = AssetDatabase.GetAssetPath(owner);
            BlendTree tree = null;
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is BlendTree candidate && candidate.name == name)
                {
                    tree = candidate;
                    break;
                }
            }

            if (tree == null)
            {
                tree = new BlendTree { name = name, hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(tree, owner);
            }

            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = parameter;
            tree.useAutomaticThresholds = false;
            tree.children = children;
            EditorUtility.SetDirty(tree);
            return tree;
        }

        private static ChildMotion Clip(Stage4AnimationClips clips, string key, float threshold)
        {
            return MotionAt(clips.Get(key), threshold);
        }

        private static ChildMotion MotionAt(Motion motion, float threshold)
        {
            return new ChildMotion { motion = motion, threshold = threshold, timeScale = 1f };
        }
    }
}
