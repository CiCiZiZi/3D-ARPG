using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    internal sealed class Stage2AnimatorController
    {
        private readonly AnimatorController _controller;

        private readonly AnimatorStateMachine _machine;

        private readonly Object[] _subAssets;

        private readonly Dictionary<string, AnimationClip> _clips;

        private Stage2AnimatorController(AnimatorController controller, Dictionary<string, AnimationClip> clips)
        {
            _controller = controller;
            _machine = controller.layers[0].stateMachine;
            _subAssets = AssetDatabase.LoadAllAssetsAtPath(Stage2HeroSetupMenu.ControllerPath);
            _clips = clips;
        }

        internal static AnimatorController Build(Dictionary<string, AnimationClip> clips)
        {
            Stage2HeroSetupMenu.EnsureCopy(Stage1WhiteboxSetupMenu.ControllerPath, Stage2HeroSetupMenu.ControllerPath);
            AnimatorController controller = Stage1HeroSetupMenu.LoadRequired<AnimatorController>(Stage2HeroSetupMenu.ControllerPath);
            var graph = new Stage2AnimatorController(controller, clips);
            graph.Configure();
            return controller;
        }

        private void Configure()
        {
            Stage1WhiteboxSetupMenu.ConfigureParameters(_controller);
            foreach (string parameter in new[] { "Combat", "QuickStepDirection", "RollDirection", "LandingSpeed" })
            {
                _controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
            }

            _controller.AddParameter("CombatLocomotion", AnimatorControllerParameterType.Bool);
            BuildCombat();
            Motion quick = DirectionTree("QuickStep Direction", "QuickStepDirection", new[]
            {
                "quickStepBack", "quickStepL135", "quickStepL", "quickStepL45", "quickStepFront",
                "quickStepR45", "quickStepR", "quickStepR135", "quickStepBack"
            });
            State("QuickStep", quick, 1.15f, 800, 0);
            BuildRolls();
            State("Jump", _clips["autoJump"], 1f, 800, 450);
            State("JumpLandLight", Tree("Light Landing Speed", "LandingSpeed",
                Child(_clips["Take_001__1_"], 0f), Child(_clips["landToRun"], 5f)), 1f, 1040, 435);
            State("JumpLandHeavy", _clips["Take_001"], 1f, 1040, 490);
            State("RunTurnLeft180", _clips["runToL180"], 1f, 800, 570);
            State("RunTurnRight180", _clips["runToR180"], 1f, 1040, 570);
            EditorUtility.SetDirty(_machine);
            EditorUtility.SetDirty(_controller);
        }

        private void BuildCombat()
        {
            Motion slow = WalkTree("Slow");
            Motion fast = WalkTree("Fast");
            Motion speed = Tree("Combat Speed", "Speed", Child(_clips["combatIdle"], 0f), Child(slow, 1.5f), Child(fast, 3f));
            AnimatorState combat = State("GroundCombat", speed, 1f, 260, -70);
            AnimatorState ground = Existing("Ground");
            AnimatorState stealth = Existing("Stealth");
            AnimatorState air = Existing("AirborneStart");
            Connect(ground, combat, true, false, true);
            Connect(combat, ground, true, false, false);
            Connect(stealth, combat, true, false, true);
            Connect(combat, stealth, true, true, null);
            Connect(air, combat, true, false, true);
            Connect(combat, air, false, null, null);
        }

        private Motion WalkTree(string speed)
        {
            string prefix = "combatWalk" + speed;
            return DirectionTree("Combat " + speed + " Direction", "Direction", new[]
            {
                prefix + "180", prefix + "R135", prefix + "R90", prefix + "R45", prefix,
                prefix + "L45", prefix + "L90", prefix + "L135", prefix + "180"
            });
        }

        private Motion DirectionTree(string name, string parameter, string[] clips)
        {
            var children = new ChildMotion[clips.Length];
            for (int index = 0; index < clips.Length; index++)
            {
                children[index] = Child(_clips[clips[index]], -180f + 45f * index);
            }

            return Tree(name, parameter, children);
        }

        private void BuildRolls()
        {
            Motion start = RollTree(false, false);
            Motion end = RollTree(false, true);
            State("FastRollStart", start, 1.10f, 800, 90);
            State("FastRollEnd", end, 1f, 1040, 90);
            State("NormalRollStart", start, 1f, 800, 190);
            State("NormalRollEnd", end, 1f, 1040, 190);
            State("FatRollStart", RollTree(true, false), 1f, 800, 290);
            State("FatRollEnd", RollTree(true, true), 1f, 1040, 290);
        }

        private Motion RollTree(bool fat, bool end)
        {
            string prefix = fat ? "combatFatRoll" : "combatRoll";
            string suffix = end ? (fat ? "ToIdle" : "ToCombatIdle") : "";
            string label = (fat ? "Fat Roll " : "Roll ") + (end ? "End" : "Start");
            Motion front = _clips[prefix + suffix];
            if (!fat)
            {
                front = Tree(label + " Front", "Combat", Child(_clips[end ? "rollToIdle" : "roll"], 0f), Child(front, 1f));
            }

            Motion back = _clips[prefix + (fat ? "180" : "Back") + suffix];
            return Tree(label + " Direction", "RollDirection", Child(back, -180f),
                Child(_clips[prefix + "L135" + suffix], -135f), Child(_clips[prefix + "L90" + suffix], -90f), Child(front, 0f),
                Child(_clips[prefix + "R90" + suffix], 90f), Child(_clips[prefix + "R135" + suffix], 135f), Child(back, 180f));
        }

        private AnimatorState State(string name, Motion motion, float speed, int x, int y)
        {
            AnimatorState state = Stage1WhiteboxSetupMenu.State(_machine, name, new Vector3(x, y));
            state.writeDefaultValues = true;
            state.speed = speed;
            state.motion = motion;
            EditorUtility.SetDirty(state);
            return state;
        }

        private AnimatorState Existing(string name) => Array.Find(_machine.states, item => item.state.name == name).state;

        private Motion Tree(string name, string parameter, params ChildMotion[] children)
        {
            return Stage1HeroSetupMenu.Blend(_controller, _subAssets, name, parameter, children);
        }

        private static ChildMotion Child(Motion motion, float threshold) => Stage1HeroSetupMenu.Child(motion, threshold);

        private static void Connect(AnimatorState from, AnimatorState to, bool grounded, bool? stealth, bool? combat)
        {
            AnimatorStateTransition link = Array.Find(from.transitions, item => item.destinationState == to) ?? from.AddTransition(to);
            link.hasExitTime = false;
            link.exitTime = 0f;
            link.hasFixedDuration = true;
            link.duration = 0.12f;
            link.offset = 0f;
            link.interruptionSource = TransitionInterruptionSource.Destination;
            link.orderedInterruption = false;
            link.conditions = Array.Empty<AnimatorCondition>();
            link.AddCondition(grounded ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Grounded");
            if (stealth.HasValue)
            {
                link.AddCondition(stealth.Value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Stealth");
            }

            if (combat.HasValue)
            {
                link.AddCondition(combat.Value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "CombatLocomotion");
            }

            // 回战斗地面比原有通用回 Ground 的条件更具体。
            if (combat == true)
            {
                var ordered = new List<AnimatorStateTransition>(from.transitions);
                ordered.Remove(link);
                ordered.Insert(0, link);
                from.transitions = ordered.ToArray();
            }

            EditorUtility.SetDirty(link);
        }
    }
}
