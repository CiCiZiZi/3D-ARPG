using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using Game.Characters.Presentation;
using Id = Game.Editor.Stage3AnimationClips.Id;
using State = Game.Characters.Presentation.CombatAnimationState;

namespace Game.Editor
{
    internal static class Stage3CombatAnimator
    {
        internal static readonly Id[] Motions =
        {
            Id.WindupA1,
            Id.WindupB1,
            Id.WindupC1,
            Id.WindupA2,
            Id.A1,
            Id.B1,
            Id.C1,
            Id.A1Charge,
            Id.B1Charge,
            Id.C1Charge,
            Id.RunA,
            Id.RunB,
            Id.RunC,
            Id.RollA2,
            Id.RollA2Charge,
            Id.RollB2,
            Id.RollC2,
            Id.WoodAttempt,
            Id.GreatAttempt,
            Id.WoodSuccess,
            Id.GreatSuccess,
            Id.LightFront,
            Id.LightBack,
            Id.LightLeft,
            Id.LightRight,
            Id.Medium,
            Id.Heavy,
            Id.Heavy,
            Id.Heavy,
            Id.BrokenBlock,
            Id.Recoiled,
            Id.Parried,
            Id.KnockdownGround,
            Id.KnockdownFall,
            Id.KnockdownHold,
            Id.GetUp,
            Id.Death,
            Id.RecoilShort,
            Id.RecoilLong,
            Id.RecoilVeryLong,
            Id.WoodHeld,
            Id.GreatHeld,
            Id.GreatRelease,
            Id.WoodBlockHit,
            Id.NoKickHit,
            Id.FrontAdd,
            Id.BackAdd,
            Id.LeftAdd,
            Id.RightAdd
        };

        internal static AnimatorController Build(Stage3AnimationClips clips, Transform model)
        {
            Stage2HeroSetupMenu.EnsureCopy(Stage2HeroSetupMenu.ControllerPath, Stage3CombatSetupMenu.ControllerPath);
            var controller = Stage1HeroSetupMenu.LoadRequired<AnimatorController>(Stage3CombatSetupMenu.ControllerPath);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            Rename(machine, "Ground", "GroundArmed");
            Rename(machine, "GroundCombat", "GroundArmedCombat");
            Rename(machine, "AirborneLoop", "Airborne");
            ReplaceLocomotion(controller, clips);
            FloatParameter(controller, "ActionSpeed");
            FloatParameter(controller, "DirectionSpeed");
            var direction = Layer(controller, "HitDirection", AnimatorLayerBlendingMode.Additive, null);
            var upper = Layer(controller, "ShieldUpper", AnimatorLayerBlendingMode.Override, BuildMask(model));
            foreach (State id in Enum.GetValues(typeof(State)))
            {
                bool add = id >= State.FrontMidAdditive;
                bool shield = id >= State.ShieldHeld && !add;
                AnimatorStateMachine owner = add ? direction : shield ? upper : machine;
                var state = Stage1WhiteboxSetupMenu.State(owner, id.ToString(),
                    new Vector3(1200 + (int)id % 4 * 230, (int)id / 4 * 70));
                state.motion = clips[Motions[(int)id]];
                state.speed = 1f;
                bool sync = id != State.Death && id != State.KnockdownHold
                    && (id < State.ShieldHeld || id >= State.BlockHit);
                state.speedParameter = sync ? (add ? "DirectionSpeed" : "ActionSpeed") : string.Empty;
                state.speedParameterActive = sync;
                state.writeDefaultValues = !add;
                EditorUtility.SetDirty(state);
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void Rename(AnimatorStateMachine machine, string oldName, string newName)
        {
            AnimatorState state = Array.Find(machine.states, item => item.state.name == oldName).state;
            if (state != null)
            {
                state.name = newName;
                EditorUtility.SetDirty(state);
            }
        }

        private static void ReplaceLocomotion(AnimatorController controller, Stage3AnimationClips clips)
        {
            var replacements = new Dictionary<string, Motion>(StringComparer.OrdinalIgnoreCase);
            for (Id id = Id.Idle; id <= Id.CombatWalkFastR45; id++)
            {
                replacements.Add(id.ToString(), clips[id]);
            }

            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller)))
            {
                if (!(obj is BlendTree tree))
                {
                    continue;
                }

                ChildMotion[] children = tree.children;
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i].motion is AnimationClip old && replacements.TryGetValue(old.name, out Motion armed))
                    {
                        children[i].motion = armed;
                    }
                }

                tree.children = children;
                EditorUtility.SetDirty(tree);
            }
        }

        private static void FloatParameter(AnimatorController controller, string name)
        {
            if (!Array.Exists(controller.parameters, p => p.name == name))
            {
                controller.AddParameter(new AnimatorControllerParameter
                {
                    name = name,
                    type = AnimatorControllerParameterType.Float,
                    defaultFloat = 1f
                });
            }
        }

        private static AnimatorStateMachine Layer(AnimatorController controller, string name, AnimatorLayerBlendingMode mode, AvatarMask mask)
        {
            int index = Array.FindIndex(controller.layers, item => item.name == name);
            if (index < 0)
            {
                controller.AddLayer(name);
                index = controller.layers.Length - 1;
            }

            AnimatorControllerLayer[] layers = controller.layers;
            layers[index].blendingMode = mode;
            layers[index].avatarMask = mask;
            layers[index].defaultWeight = 0f;
            controller.layers = layers;
            return layers[index].stateMachine;
        }

        private static AvatarMask BuildMask(Transform model)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(Stage3CombatSetupMenu.MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, Stage3CombatSetupMenu.MaskPath);
            }

            Transform[] bones = model.GetComponentsInChildren<Transform>(true);
            mask.transformCount = bones.Length;
            for (int i = 0; i < bones.Length; i++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[i], model);
                string name = bones[i].name;
                bool active = name.StartsWith("spineC1_mainJoint", StringComparison.Ordinal)
                    && !name.StartsWith("spineC1_mainJoint1", StringComparison.Ordinal);
                active |= path.Contains("/shoulderL1_") || name.StartsWith("armL1_", StringComparison.Ordinal)
                    || path.Contains("/armL1_") || name == "LeftHandShieldSocket";
                mask.SetTransformPath(i, path);
                mask.SetTransformActive(i, active);
            }

            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            }

            EditorUtility.SetDirty(mask);
            return mask;
        }
    }
}
