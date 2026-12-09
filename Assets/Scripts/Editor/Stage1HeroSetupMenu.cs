using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Rendering.Universal.ShaderGUI;
using Game.Characters.Presentation;
using Object = UnityEngine.Object;

namespace Game.Editor
{
    public static class Stage1HeroSetupMenu
    {
        internal const string RootBonePath = "Skeleton_GRP/root_JNT";

        private const string ArtPath = "Assets/Art/Characters/Hero";

        private const string LitShaderName = "Universal Render Pipeline/Lit";

        private const float TransitionDuration = 0.12f;

        private static readonly string[] ClipNames =
        {
            "idle", "walk", "jog", "jogLeanL45", "jogLeanR45", "run", "runLeanL45", "runLeanR45",
            "sneakIdle", "sneakWalk", "loopIn", "loop"
        };

        [MenuItem("Tools/3DARPG/Stage 1/Assemble Hero")]
        public static void Setup()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            LoadRequired<GameObject>(Stage1WhiteboxSetupMenu.HeroPath);
            GameObject source = LoadRequired<GameObject>($"{ArtPath}/Model/PlayerMale.prefab");
            Avatar avatar = LoadRequired<Avatar>($"{ArtPath}/Model/PlayerGenericAvatar.asset");
            if (!avatar.isValid || avatar.isHuman || source.transform.Find(RootBonePath) == null
                || source.transform.Find("model_GRP") == null)
            {
                throw new InvalidOperationException("主角模型缺少有效的 Generic Avatar 或骨架与网格层级。");
            }

            int layer = LayerMask.NameToLayer("Character");
            if (layer < 0)
            {
                throw new InvalidOperationException("缺少 Character Layer，请先执行 Setup Whitebox Environment。");
            }

            UpgradeMaterials();
            Dictionary<string, AnimationClip> clips = PrepareClips();
            AnimatorController controller = BuildController(clips);
            AssemblePrefab(source, avatar, controller, layer);
            AssetDatabase.SaveAssets();
            Debug.Log("阶段 1 主角已装配 6 个 URP 材质、12 条动画及 Generic Rig。");
        }

        internal static T LoadRequired<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                throw new InvalidOperationException($"缺少资产 {path}");
            }

            return asset;
        }

        private static void UpgradeMaterials()
        {
            Shader lit = Shader.Find(LitShaderName);
            if (lit == null)
            {
                throw new InvalidOperationException($"缺少 Shader {LitShaderName}");
            }

            UpgradeMaterial(lit, "body_MDL", "baseMaleBodyWhiteSkinDiff");
            UpgradeMaterial(lit, "head_MDL", "headATypeADiff");
            UpgradeMaterial(lit, "eyes_MDL", "eyesATypeADiff");
            UpgradeMaterial(lit, "teeth_MDL", "teethADiff");
            UpgradeMaterial(lit, "Skirt_MDL", "skirtDefaultDiff");
            UpgradeMaterial(lit, "eyeShadows_MDL", "eyeShadowDiff", transparent: true);
        }

        private static void UpgradeMaterial(Shader shader, string materialName, string textureName, bool transparent = false)
        {
            Material material = LoadRequired<Material>($"{ArtPath}/Materials/{materialName}.mat");
            Texture2D texture = LoadRequired<Texture2D>($"{ArtPath}/Textures/{textureName}.png");
            Color color = material.color;
            Vector2 scale = material.mainTextureScale;
            Vector2 offset = material.mainTextureOffset;

            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", scale);
            material.SetTextureOffset("_BaseMap", offset);
            material.SetFloat("_Surface", transparent ? 1f : 0f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_AlphaClip", 0f);
            if (transparent)
            {
                material.SetFloat("_BlendModePreserveSpecular", 0f);
            }

            BaseShaderGUI.SetMaterialKeywords(material, LitGUI.SetMaterialKeywords);
            EditorUtility.SetDirty(material);
        }

        private static Dictionary<string, AnimationClip> PrepareClips()
        {
            var clips = new Dictionary<string, AnimationClip>(ClipNames.Length);
            foreach (string name in ClipNames)
            {
                clips.Add(name, LoadRequired<AnimationClip>($"{ArtPath}/Animations/{name}.anim"));
            }

            foreach (string name in ClipNames)
            {
                AnimationClip clip = clips[name];
                if (name == "jogLeanL45" || name == "jogLeanR45" || name == "runLeanL45" || name == "runLeanR45"
                    || name == "loopIn" || name == "loop")
                {
                    ClearRootTranslation(clip);
                }

                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = name != "loopIn";
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                clip.name = name;
                EditorUtility.SetDirty(clip);
            }

            return clips;
        }

        private static void ClearRootTranslation(AnimationClip clip)
        {
            var bindings = new List<EditorCurveBinding>(3);
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type == typeof(Transform) && binding.path == RootBonePath
                    && (binding.propertyName == "m_LocalPosition.x" || binding.propertyName == "m_LocalPosition.y"
                        || binding.propertyName == "m_LocalPosition.z"))
                {
                    bindings.Add(binding);
                }
            }

            if (bindings.Count > 0)
            {
                AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), new AnimationCurve[bindings.Count]);
            }
        }

        private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
        {
            string path = Stage1WhiteboxSetupMenu.ControllerPath;
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            }

            Stage1WhiteboxSetupMenu.ConfigureParameters(controller);
            if (controller.layers.Length == 0)
            {
                controller.AddLayer("Base Layer");
            }

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState ground = Stage1WhiteboxSetupMenu.State(machine, "Ground", new Vector3(220f, 40f));
            AnimatorState stealth = Stage1WhiteboxSetupMenu.State(machine, "Stealth", new Vector3(500f, 40f));
            AnimatorState start = GetAirborneStart(machine);
            AnimatorState loop = Stage1WhiteboxSetupMenu.State(machine, "AirborneLoop", new Vector3(350f, 290f));
            machine.defaultState = ground;
            BindGroundMotions(controller, clips, ground, stealth);
            start.motion = clips["loopIn"];
            loop.motion = clips["loop"];
            BindTransitions(ground, stealth, start, loop);
            foreach (AnimatorState state in new[] { ground, stealth, start, loop })
            {
                state.writeDefaultValues = true;
                EditorUtility.SetDirty(state);
            }

            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState GetAirborneStart(AnimatorStateMachine machine)
        {
            AnimatorState start = Array.Find(machine.states, child => child.state.name == "Airborne").state;
            if (start != null)
            {
                start.name = "AirborneStart";
                return start;
            }

            return Stage1WhiteboxSetupMenu.State(machine, "AirborneStart", new Vector3(350f, 180f));
        }

        private static void BindGroundMotions(AnimatorController controller, Dictionary<string, AnimationClip> clips,
            AnimatorState ground, AnimatorState stealth)
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(Stage1WhiteboxSetupMenu.ControllerPath);
            BlendTree jog = Blend(controller, subAssets, "Jog Lean", "Lean",
                Child(clips["jogLeanR45"], -1f), Child(clips["jog"], 0f), Child(clips["jogLeanL45"], 1f));
            BlendTree run = Blend(controller, subAssets, "Run Lean", "Lean",
                Child(clips["runLeanR45"], -0.8f), Child(clips["run"], 0f), Child(clips["runLeanL45"], 0.8f));
            ground.motion = Blend(controller, subAssets, "Ground Speed", "Speed",
                Child(clips["idle"], 0f), Child(clips["walk"], 1.5f), Child(jog, 3f), Child(run, 6f));
            stealth.motion = Blend(controller, subAssets, "Stealth Speed", "Speed",
                Child(clips["sneakIdle"], 0f), Child(clips["sneakWalk"], 1.75f));
        }

        internal static BlendTree Blend(AnimatorController controller, Object[] subAssets, string name, string parameter,
            params ChildMotion[] children)
        {
            var tree = Array.Find(subAssets, asset => asset is BlendTree && asset.name == name) as BlendTree;
            if (tree == null)
            {
                tree = new BlendTree
                {
                    name = name,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(tree, controller);
            }

            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = parameter;
            tree.useAutomaticThresholds = false;
            tree.children = children;
            EditorUtility.SetDirty(tree);
            return tree;
        }

        internal static ChildMotion Child(Motion motion, float threshold)
        {
            return new ChildMotion
            {
                motion = motion,
                threshold = threshold,
                timeScale = 1f
            };
        }

        private static void BindTransitions(AnimatorState ground, AnimatorState stealth, AnimatorState start, AnimatorState loop)
        {
            Connect(ground, start, grounded: false);
            Connect(stealth, start, grounded: false);
            Connect(ground, stealth, grounded: true, stealth: true);
            Connect(stealth, ground, grounded: true, stealth: false);
            Connect(start, ground, grounded: true, stealth: false);
            Connect(start, stealth, grounded: true, stealth: true);
            Connect(loop, ground, grounded: true, stealth: false);
            Connect(loop, stealth, grounded: true, stealth: true);
            Connect(start, loop, grounded: false, hasExitTime: true);
        }

        private static void Connect(AnimatorState from, AnimatorState to, bool grounded, bool? stealth = null, bool hasExitTime = false)
        {
            AnimatorStateTransition link = Array.Find(from.transitions, transition => transition.destinationState == to);
            if (link == null)
            {
                link = from.AddTransition(to);
            }

            link.hasExitTime = hasExitTime;
            link.exitTime = hasExitTime ? 1f : 0f;
            link.hasFixedDuration = true;
            link.duration = TransitionDuration;
            link.offset = 0f;
            link.interruptionSource = TransitionInterruptionSource.Destination;
            link.orderedInterruption = false;
            link.conditions = Array.Empty<AnimatorCondition>();
            link.AddCondition(grounded ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Grounded");
            if (stealth.HasValue)
            {
                link.AddCondition(stealth.Value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Stealth");
            }

            EditorUtility.SetDirty(link);
        }

        private static void AssemblePrefab(GameObject source, Avatar avatar, AnimatorController controller, int layer)
        {
            string path = Stage1WhiteboxSetupMenu.HeroPath;
            GameObject hero = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform model = hero.transform.Find("Presentation/Model");
                if (model == null || !model.TryGetComponent(out Animator animator)
                    || !model.TryGetComponent(out CharacterAnimationComponent _))
                {
                    throw new InvalidOperationException($"{path} 缺少 Presentation/Model 及其动画组件。");
                }

                InstallModel(model, source);
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                foreach (Transform child in hero.GetComponentsInChildren<Transform>(true))
                {
                    if (child != hero.transform)
                    {
                        child.gameObject.layer = layer;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(hero, path, out bool saved);
                if (!saved)
                {
                    throw new InvalidOperationException($"无法保存 {path}");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(hero);
            }
        }

        private static void InstallModel(Transform model, GameObject source)
        {
            if (model.Find(RootBonePath) == null || model.Find("model_GRP") == null)
            {
                RemoveChild(model, "Skeleton_GRP");
                RemoveChild(model, "model_GRP");
                GameObject instance = Object.Instantiate(source, model, false);
                while (instance.transform.childCount > 0)
                {
                    instance.transform.GetChild(0).SetParent(model, false);
                }

                Object.DestroyImmediate(instance);
            }

            RemoveChild(model, "Facing");
            if (model.TryGetComponent(out MeshRenderer renderer))
            {
                Object.DestroyImmediate(renderer);
            }

            if (model.TryGetComponent(out MeshFilter filter))
            {
                Object.DestroyImmediate(filter);
            }

            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.localScale = Vector3.one;
            model.Find(RootBonePath).localPosition = Vector3.zero;
        }

        private static void RemoveChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }
    }
}
