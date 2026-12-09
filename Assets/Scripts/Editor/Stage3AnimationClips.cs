using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using UnityEditorInternal;
using Object = UnityEngine.Object;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Game.EditModeTests")]

namespace Game.Editor
{
    internal sealed class Stage3AnimationClips : IDisposable
    {
        internal const string Folder = "Assets/Art/Characters/Hero/Animations/Stage3/";

        private const string Source = "F:/dsh_workspaces/NoRestfortheWickeds/动画资源提取/WickedAnimationValidation/Assets/Extracted/Animations/";

        private const string SharedCombat = "CAB-c96cdae22def2c264391645ea79e4d4c";

        private const string StraightSword = "CAB-23b29681441dac8ddd1bbf0ad4506e14";

        private const string Greatshield = "CAB-fdc51b115548f0b7186d2c250b087e8d";

        private const string WoodenShield = "CAB-166c03b3fc235a799e9dc7ffb7e6f8bd";

        private const string DeathCandidate = "CAB-6f73217dbfbbc410182e1df1685370fd.sharedAssets";

        internal static readonly Entry[] Manifest =
        {
            new Entry("combat/onehandshared/idle/idle_ca067b00.anim", SharedCombat, 1150279958142022241L, true, RootRule.Keep),
            new Entry("combat/onehandshared/idle/combatIdle_647d5509.anim", SharedCombat, -8716274272457885061L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/walk_436ab3b8.anim", SharedCombat, 8659965463675542366L, true, RootRule.Keep),
            new Entry("combat/onehandshared/jog/jog_bc22de6d.anim", SharedCombat, 6807648183736022765L, true, RootRule.Keep),
            new Entry("combat/onehandshared/jog/jogLeanL45_0d168cc7.anim", SharedCombat, 4558999865732678616L, true, RootRule.Keep),
            new Entry("combat/onehandshared/jog/jogLeanR45_d351fda0.anim", SharedCombat, -724687698842426394L, true, RootRule.Keep),
            new Entry("combat/onehandshared/run/run_91062215.anim", SharedCombat, 7088877985314670203L, true, RootRule.Keep),
            new Entry("combat/onehandshared/run/runLeanL45_de0a5ba9.anim", SharedCombat, 9022656437490573908L, true, RootRule.XZ),
            new Entry("combat/onehandshared/run/runLeanR45_b8051a10.anim", SharedCombat, -2724447456275613251L, true, RootRule.XZ),
            new Entry("combat/onehandshared/idle/sneakIdle_8660346a.anim", SharedCombat, 7520815413289133190L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/sneakWalk_50d07964.anim", SharedCombat, 8131901575613408338L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlow_2d604bcd.anim", SharedCombat, 6495460946157606244L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowL45_692a5d84.anim", SharedCombat, 1025747977936066062L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowL90_eb38493c.anim", SharedCombat, 7713573775177709901L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowL135_bfc5592b.anim", SharedCombat, 5953138610497309284L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlow180_1f588906.anim", SharedCombat, 7509420638753526881L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowR135_fabb9d11.anim", SharedCombat, 8732387789233308244L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowR90_0cb1b5d5.anim", SharedCombat, -5915685321702954596L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkSlowR45_f53169be.anim", SharedCombat, 5195913843669354704L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFast_7d98e19a.anim", SharedCombat, -2036158392232239641L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastL45_408412da.anim", SharedCombat, -6830281703930639230L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastL90_18468bf8.anim", SharedCombat, 3058898910896263603L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastL135_622b84ff.anim", SharedCombat, -8992904418567647793L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFast180_6835f467.anim", SharedCombat, -7979937064561105831L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastR135_513cbd5d.anim", SharedCombat, 3191155725019589704L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastR90_cc08036f.anim", SharedCombat, 5717277187540590022L, true, RootRule.Keep),
            new Entry("combat/onehandshared/walk/combatWalkFastR45_5c64211a.anim", SharedCombat, 6359232393374166195L, true, RootRule.Keep),
            new Entry("shared/Take_001_Cut_cb8552fe.anim", StraightSword, 2245760926094513452L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackA1_6a3b87c3.anim", StraightSword, 8231461572736478398L, false, RootRule.XZ),
            new Entry("shared/attackA1Charged_b1328c98.anim", StraightSword, 7692395668626166713L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/Take_001_Cut_ad011149.anim", SharedCombat, -7941630938106079226L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/Take_001_e8e42f35.anim", SharedCombat, 434904426989151101L, false, RootRule.XZ),
            new Entry("shared/attackB1Charged_c2c64dc4.anim", StraightSword, 4178560041394764052L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/Take_001_Cut_1a8fa01c.anim", StraightSword, -6011096750548320315L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackC1_e018a163.anim", StraightSword, 5726307298588755145L, false, RootRule.XZ),
            new Entry("shared/attackC1Charged_335813ea.anim", StraightSword, -4255123667346230906L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackFromRunA_17f88ad8.anim", StraightSword, 5083457710975741398L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackFromRunB_898ef42a.anim", StraightSword, 6394743695415741967L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackFromRunC_2893799f.anim", StraightSword, 8878578996803236985L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/Take_001_Cut_e0e776b8.anim", StraightSword, 8691487152746287397L, false, RootRule.XZ),
            new Entry("shared/attackA2_b6e7502e.anim", StraightSword, -9126286346452495372L, false, RootRule.XZ),
            new Entry("combat/straightswords/attacks/attackA2Charged_6a66e1f7.anim", StraightSword, 9001895559013802295L, false, RootRule.XZ),
            new Entry("shared/attackB2_ee8b0e6e.anim", StraightSword, 9118617411212199059L, false, RootRule.XZ),
            new Entry("shared/attackC2_0c16cfeb.anim", StraightSword, -1606627533170132969L, false, RootRule.XZ),
            new Entry("combat/onehandshared/attacks/blockIdle_9f60f792.anim", SharedCombat, -8130662353337519926L, true, RootRule.Keep),
            new Entry("combat/shield/attacks/blockIdleLoop_a9750f04.anim", SharedCombat, -7715868685308494252L, true, RootRule.Keep),
            new Entry("shared/greatShieldBlockIdleOut_6f2d4dfe.anim", Greatshield, -1008680402659694234L, false, RootRule.XZ),
            new Entry("shared/blockIdleHitReact_72d4b8d7.anim", WoodenShield, 8615387661495587993L, false, RootRule.XZ),
            new Entry("shared/blockIdleHitReact_72d4b8d7.anim", Greatshield, 8615387661495587993L, false, RootRule.XZ),
            new Entry("shared/shieldBlockHitReactUB_c24b0365.anim", WoodenShield, 761059810205870765L, false, RootRule.Keep),
            new Entry("shared/blockBreak_1e77ec25.anim", WoodenShield, -2373468716026035632L, false, RootRule.Keep),
            new Entry("shared/blockParryFull_2b09263e.anim", WoodenShield, 8384070514770482748L, false, RootRule.XZ),
            new Entry("shared/blockParryContact_e72f3163.anim", WoodenShield, -2239168963227052484L, false, RootRule.XZ),
            new Entry("shared/blockParryFull_2b09263e.anim", Greatshield, 8384070514770482748L, false, RootRule.XZ),
            new Entry("shared/Take_001_a7f3a802.anim", Greatshield, 2481818385325135420L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/hitReactLight_304234cd.anim", SharedCombat, 177147522188540769L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/backLight_9e7d7e82.anim", SharedCombat, -8594315663933313220L, false, RootRule.Keep),
            new Entry("combat/onehandshared/hitreactions/hitReactLightL_cfe8effb.anim", SharedCombat, -2392754122119098925L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/hitReactLightR_dd78bd34.anim", SharedCombat, -7066035150556450067L, false, RootRule.Keep),
            new Entry("shared/frontMid_4dbae942.anim", WoodenShield, -4648842257378784283L, false, RootRule.XZ),
            new Entry("shared/frontHeavy_5000f9b1.anim", WoodenShield, -1871210415464581997L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/frontMidAdditive_8d29afa7.anim", SharedCombat, -1385217489293045820L, false, RootRule.Keep, additive: true),
            new Entry("combat/onehandshared/hitreactions/backMidAdditive_cffb9231.anim", SharedCombat, -5968541371740196880L, false, RootRule.Keep, additive: true),
            new Entry("combat/onehandshared/hitreactions/leftMidAdditive_0f3a7ce6.anim", SharedCombat, -8790314386408415810L, false, RootRule.Keep, additive: true),
            new Entry("combat/onehandshared/hitreactions/rightMidAdditive_bcee6188.anim", SharedCombat, -4144121864019171179L, false, RootRule.Keep, additive: true),
            new Entry("combat/onehandshared/hitreactions/blockedHitReact_d6f795e0.anim", SharedCombat, 1305845974352104167L, false, RootRule.XZ),
            new Entry("shared/blockedHitReactShort_0a17ee07.anim", Greatshield, 7421351457814420567L, false, RootRule.XZ),
            new Entry("shared/blockedHitReactLong_a6748051.anim", Greatshield, 1550156871227553020L, false, RootRule.XZ),
            new Entry("shared/blockedHitReactVeryLong_d67b43e9.anim", Greatshield, 530406816814164641L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/parriedHitReact_9cced5ad.anim", SharedCombat, 7710350493808138453L, false, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/knockdownFront_f376a0d6.anim", SharedCombat, 4025997663704020641L, false, RootRule.XZ),
            new Entry("shared/knockdownFallFront_25419e6f.anim", WoodenShield, -2139325845757209093L, false, RootRule.XYZ),
            new Entry("shared/knockdownFallFrontLoop_153dee24.anim", Greatshield, -4137665444148503028L, true, RootRule.XZ),
            new Entry("combat/onehandshared/hitreactions/knockdownFrontGetup_1067762c.anim", SharedCombat, 3546023104558776394L, false, RootRule.XZ),
            new Entry("shared/raiderDeath_08755d92.anim", DeathCandidate, 3L, false, RootRule.XZ)
        };

        private readonly Dictionary<string, AnimationClip> _raw = new Dictionary<string, AnimationClip>();

        private readonly Dictionary<string, AnimationClip> _clean = new Dictionary<string, AnimationClip>();

        internal AnimationClip this[Id id] => _clean[Manifest[(int)id].Path];

        internal AnimationClip Raw(Id id)
        {
            string path = Manifest[(int)id].Path;
            if (!_raw.TryGetValue(path, out AnimationClip clip))
            {
                string source = Source + path;
                if (!File.Exists(source))
                {
                    throw new FileNotFoundException("冻结清单缺少源片", source);
                }

                Object[] objects = InternalEditorUtility.LoadSerializedFileAndForget(Path.GetFullPath(source));
                if (objects.Length != 1 || !(objects[0] is AnimationClip loaded))
                {
                    throw new InvalidDataException("源文件必须包含一个动画片段：" + path);
                }

                clip = loaded;
                _raw.Add(path, clip);
            }

            return clip;
        }

        internal void CleanCopies()
        {
            foreach (Id id in Enum.GetValues(typeof(Id)))
            {
                Entry entry = Manifest[(int)id];
                if (_clean.ContainsKey(entry.Path))
                {
                    continue;
                }

                if (!entry.Additive && entry.Root == RootRule.Keep)
                {
                    ValidateRootXZ(Raw(id), Source + entry.Path);
                }

                string path = Folder + entry.Path;
                Stage1WhiteboxSetupMenu.EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                string stamp = "Combat.2/" + entry.Root + "/" + entry.Loop + "/" + Digest(Source + entry.Path) + "/";
                AssetImporter importer = AssetImporter.GetAtPath(path);
                if (clip == null || importer.userData != stamp + Digest(path) || EditorUtility.IsDirty(clip))
                {
                    if (clip == null)
                    {
                        clip = new AnimationClip();
                        AssetDatabase.CreateAsset(clip, path);
                    }

                    EditorUtility.CopySerialized(Raw(id), clip);
                    clip.name = Path.GetFileNameWithoutExtension(path);
                    Stage2AnimationClips.CleanRoot(clip, Stage2AnimationClips.RotationRule.RemoveTwist,
                        entry.Root != RootRule.Keep, entry.Root == RootRule.XYZ, true);
                    AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                    settings.loopTime = entry.Loop;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    EditorUtility.SetDirty(clip);
                    AssetDatabase.SaveAssetIfDirty(clip);
                    importer = AssetImporter.GetAtPath(path);
                    importer.userData = stamp + Digest(path);
                    AssetDatabase.WriteImportSettingsIfDirty(path);
                }

                if (!entry.Additive)
                {
                    ValidateRootXZ(clip, path);
                }

                _clean.Add(entry.Path, clip);
            }
        }

        public void Dispose()
        {
            foreach (AnimationClip clip in _raw.Values)
            {
                Object.DestroyImmediate(clip);
            }
        }

        private static void ValidateRootXZ(AnimationClip clip, string path)
        {
            const string bone = Stage1HeroSetupMenu.RootBonePath;
            var x = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalPosition.x"));
            var z = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalPosition.z"));
            CheckRootKeys(x, z, path);
            CheckRootKeys(z, x, path);
        }

        private static void CheckRootKeys(AnimationCurve axis, AnimationCurve other, string path)
        {
            if (axis == null)
            {
                return;
            }

            foreach (Keyframe key in axis.keys)
            {
                float cross = other?.Evaluate(key.time) ?? 0f;
                float squared = key.value * key.value + cross * cross;
                if (!(squared <= 0.05f * 0.05f))
                {
                    throw new InvalidDataException($"{path} 的根骨在 {key.time:F6} s 水平偏移 {Mathf.Sqrt(squared):F6} m，超过 0.05 m。");
                }
            }
        }

        private static string Digest(string path)
        {
            using (var hash = SHA256.Create())
            using (var file = File.OpenRead(path))
            {
                return Convert.ToBase64String(hash.ComputeHash(file));
            }
        }

        internal enum Id
        {
            Idle,
            CombatIdle,
            Walk,
            Jog,
            JogLeanL45,
            JogLeanR45,
            Run,
            RunLeanL45,
            RunLeanR45,
            SneakIdle,
            SneakWalk,
            CombatWalkSlow,
            CombatWalkSlowL45,
            CombatWalkSlowL90,
            CombatWalkSlowL135,
            CombatWalkSlow180,
            CombatWalkSlowR135,
            CombatWalkSlowR90,
            CombatWalkSlowR45,
            CombatWalkFast,
            CombatWalkFastL45,
            CombatWalkFastL90,
            CombatWalkFastL135,
            CombatWalkFast180,
            CombatWalkFastR135,
            CombatWalkFastR90,
            CombatWalkFastR45,
            WindupA1,
            A1,
            A1Charge,
            WindupB1,
            B1,
            B1Charge,
            WindupC1,
            C1,
            C1Charge,
            RunA,
            RunB,
            RunC,
            WindupA2,
            RollA2,
            RollA2Charge,
            RollB2,
            RollC2,
            WoodHeld,
            GreatHeld,
            GreatRelease,
            WoodBlockHit,
            GreatBlockHit,
            NoKickHit,
            BrokenBlock,
            WoodAttempt,
            WoodSuccess,
            GreatAttempt,
            GreatSuccess,
            LightFront,
            LightBack,
            LightLeft,
            LightRight,
            Medium,
            Heavy,
            FrontAdd,
            BackAdd,
            LeftAdd,
            RightAdd,
            Recoiled,
            RecoilShort,
            RecoilLong,
            RecoilVeryLong,
            Parried,
            KnockdownGround,
            KnockdownFall,
            KnockdownHold,
            GetUp,
            Death
        }

        internal enum RootRule
        {
            Keep,
            XZ,
            XYZ
        }

        internal readonly struct Entry
        {
            internal string Path { get; }

            internal string Cab { get; }

            internal long PathId { get; }

            internal bool Loop { get; }

            internal RootRule Root { get; }

            internal bool Additive { get; }

            internal Entry(string path, string cab, long pathId, bool loop, RootRule root, bool additive = false)
            {
                Path = path;
                Cab = cab;
                PathId = pathId;
                Loop = loop;
                Root = root;
                Additive = additive;
            }
        }
    }
}
