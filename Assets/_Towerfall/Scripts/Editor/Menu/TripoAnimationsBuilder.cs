using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Tripo preset animations of the knight (exported from Tripo Studio, model c20f8c1f "caballero guerrero", FBX with
    /// Mixamo bone names, in place) integrated in the player's two Animator Controllers:
    ///   importer of TripoKnight_Anims.fbx: Humanoid (own avatar, 52 bones), the 13 source clips plus trimmed game clips
    ///   TF_Jump, TF_Land, TF_HitHead, TF_HitBody, TF_Death, TF_Throw, TF_Hook (humanoid retarget to the game knight);
    ///   AM_TF_Legs (legs + root) avatar mask;
    ///   layers "TF_Legs" (legs only: jump / land, the arms keep the weapon pose) and "TF_Full" (whole body: hits, death,
    ///   bomb throw, hook) appended to AC_PlayerVisual (bazooka) and AC_GreatSword_Test (sword), weight 0 by default:
    ///   NetPlayerAnimFx drives their weights and cross-fades (a humanoid override layer with an empty state is not
    ///   pass-through, so the weight must be 0 when nothing plays). Idempotent: the TF_ layers are rebuilt each run.
    /// </summary>
    public static class TripoAnimationsBuilder
    {
        public const string Fbx = "Assets/Characters/Knight/Animations/Tripo/TripoKnight_Anims.fbx";
        const string MaskPath = "Assets/Characters/Knight/Animations/Tripo/AM_TF_Legs.mask";
        static readonly string[] Controllers =
        {
            "Assets/Characters/Knight/AC_PlayerVisual.controller",
            "Assets/_Scratch/CharacterFit/GreatSword/AC_GreatSword_Test.controller",
        };

        // game clip, source clip, first / last frame (24 fps), loop
        static readonly (string name, string source, float first, float last, bool loop)[] Segments =
        {
            ("TF_Jump", "jump", 2, 9, false),
            ("TF_Land", "jump_down", 44, 51, false),
            ("TF_HitHead", "hit_to_head", 0, 20, false),
            ("TF_HitBody", "hit_to_body_01", 0, 24, false),
            ("TF_Death", "fall", 27, 60, false),
            ("TF_Throw", "pitch_baseball", 26, 52, false),
            ("TF_Hook", "shoot", 40, 44, true),
            // Tripo AI animations generated for the sword (2026-12-05, 20 coins each), matched by the start of their prompt
            ("TF_SwordWalk", "A knight walks forward", 0, 94, true),
            ("TF_SwordJump", "A knight jumps straight up", 0, 20, false),
            ("TF_SwordLand", "A knight jumps straight up", 30, 46, false),
            ("TF_SwordBlock", "A knight raises a heavy", 12, 70, true),
        };
        const string SwordController = "Assets/_Scratch/CharacterFit/GreatSword/AC_GreatSword_Test.controller";
        public const string MoveSpeedParam = "MoveSpeed";
        /// <summary>Speeds (m/s) of the sword locomotion blend: walk clip up to WalkSpeed, run clip from RunSpeed.</summary>
        public const float WalkSpeed = 2.2f, RunSpeed = 5.5f;

        public static readonly string[] LegStates = { "TF_Jump", "TF_Land" };
        public static readonly string[] FullStates = { "TF_HitHead", "TF_HitBody", "TF_Death", "TF_Throw", "TF_Hook" };

        [MenuItem("Towerfall/Build Tripo Animations")]
        public static void BuildFromMenu() => Debug.Log(Build());

        public static string Build()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx) ?? throw new InvalidOperationException("missing " + Fbx);
            var sources = imp.defaultClipAnimations;
            var list = new List<ModelImporterClipAnimation>();
            foreach (var c in sources) { Configure(c, c.name == "fall"); c.loopTime = c.name == "idle"; c.loopPose = c.loopTime; list.Add(c); }
            foreach (var s in Segments)
            {
                var src = sources.FirstOrDefault(c => c.name == s.source) ?? sources.FirstOrDefault(c => c.name.StartsWith(s.source)) ?? throw new InvalidOperationException("no clip " + s.source);
                var c = new ModelImporterClipAnimation { name = s.name, takeName = src.takeName, firstFrame = s.first, lastFrame = s.last, loopTime = s.loop, loopPose = s.loop };
                Configure(c, s.name == "TF_Death");
                list.Add(c);
            }
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.clipAnimations = list.ToArray();
            imp.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().Where(c => c.name.StartsWith("TF_")).ToDictionary(c => c.name);

            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, MaskPath); }
            // legs only. 2026-12-05: Root was active here and Body not: the layer then imposed the body root without its
            // height and the knight sank 0.6 m into the floor during bazooka jumps. The body now comes from locomotion.
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var p = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(p, p == AvatarMaskBodyPart.LeftLeg || p == AvatarMaskBodyPart.RightLeg
                                                     || p == AvatarMaskBodyPart.LeftFootIK || p == AvatarMaskBodyPart.RightFootIK);
            }
            EditorUtility.SetDirty(mask);

            var mixamo = MixamoJumpClips();

            var report = new List<string>();
            foreach (var path in Controllers)
            {
                var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                if (ac == null) { report.Add("missing " + path); continue; }
                for (int i = ac.layers.Length - 1; i >= 0; i--) if (ac.layers[i].name.StartsWith("TF_")) ac.RemoveLayer(i);
                bool sword = path == SwordController;
                if (!sword)
                {
                    BazookaLegsLayer(ac, BazookaJumpClips());   // 2026-12-06: the user's Mixamo rifle jumps
                    AddLayer(ac, "TF_Full", null, FullStates, clips);
                }
                else
                {
                    // sword: jump / fall / land with the AI sword clips on the whole body (arms in the sword hold; the grip
                    // IK keeps the hands on the hilt), the guard on the upper body, the walk in the Run state's blend
                    // 2026-12-05: Mixamo great sword jumps given by the user (both hands on the hilt): standing / moving
                    // take-off blended by MoveSpeed and held in the air, the two-handed crouch as the landing
                    var swordAir = new Dictionary<string, AnimationClip>(clips) { ["TF_Jump"] = clips["TF_SwordJump"], ["TF_Land"] = mixamo.land ?? clips["TF_SwordLand"] };
                    AddLayer(ac, "TF_Legs", null, LegStates, swordAir);
                    if (mixamo.standing != null && mixamo.moving != null) SwordJumpBlend(ac, mixamo.standing, mixamo.moving);
                    AddLayer(ac, "TF_Full", null, FullStates, clips);
                    var upper = ac.layers.Select(l => l.avatarMask).FirstOrDefault(m => m != null && m.name.Contains("UpperBody"));
                    AddLayer(ac, "TF_Guard", upper, new[] { "TF_SwordBlock" }, clips);
                    SwordLocomotion(ac, clips["TF_SwordWalk"]);
                }
                EditorUtility.SetDirty(ac);
                report.Add($"{System.IO.Path.GetFileNameWithoutExtension(path)}: {ac.layers.Length} layers");
            }
            AssetDatabase.SaveAssets();
            return $"Tripo clips {string.Join(",", clips.Keys.Select(k => $"{k} {clips[k].length:0.00}s"))}; {string.Join("; ", report)}|";
        }

        const string MixamoDir = "Assets/Characters/Knight/Animations/MixamoJumps";
        const string BazookaMaskPath = "Assets/Characters/Knight/Animations/MixamoJumps/AM_TF_BazookaJump.mask";
        const string BazookaController = "Assets/Characters/Knight/AC_PlayerVisual.controller";
        /// <summary>States of the bazooka TF_Legs layer: take-off, held in the air (entered by itself after TF_Jump), landing.</summary>
        public static readonly string[] BazookaLegStates = { "TF_Jump", "TF_Air", "TF_Land" };
        /// <summary>Playback speed of TF_Air: its few frames settle slowly into the tucked pose, then it holds.</summary>
        public const float BazookaAirSpeed = 0.35f;

        // 2026-12-06: bazooka jump / air / landing from the user's Mixamo rifle jumps (30 fps), added NEXT TO the clips
        // already in those files (MX_SwordLand of saltoconArma is used by the sword controller and stays as it is).
        //   saltoConArmaQuieto (stationary rifle jump, 27 frames): 3-8 push off the ground to the top, 8-13 top of the jump
        //   saltoconArma (rifle jump landing, 20 frames): 9 feet touch the ground, 14 deepest crouch, 20 standing again
        static readonly (string file, string clip, float first, float last)[] BazookaSegments =
        {
            ("saltoConArmaQuieto.fbx", "MX_BazJump", 3, 8),
            ("saltoConArmaQuieto.fbx", "MX_BazAir", 8, 13),
            ("saltoconArma.fbx", "MX_BazLand", 9, 20),
        };

        [MenuItem("Towerfall/Build Bazooka Jump Animations")]
        public static void BuildBazookaFromMenu() => Debug.Log(BuildBazookaJumps());

        /// <summary>
        /// Only the bazooka jump: adds the MX_Baz sub-clips to the two rifle FBX (their other clips untouched) and rebuilds
        /// the TF_Legs layer of AC_PlayerVisual in place (same name and position; TF_Full and the sword controller untouched).
        /// </summary>
        public static string BuildBazookaJumps()
        {
            var clips = BazookaJumpClips();
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(BazookaController) ?? throw new InvalidOperationException("missing " + BazookaController);
            BazookaLegsLayer(ac, clips);
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            return string.Join(", ", clips.Select(k => $"{k.Key} {k.Value.length:0.00}s")) + "|";
        }

        /// <summary>
        /// Imports the bazooka sub-clips (Humanoid, the project's X Bot avatar like the other Mixamo clips): rotation and
        /// XZ in place, body height baked as in the file ("Original": the hips come down in the landing crouch while the
        /// feet stay on the floor). The file's other clips are kept with all their settings.
        /// </summary>
        static Dictionary<string, AnimationClip> BazookaJumpClips()
        {
            var avatar = AssetDatabase.LoadAllAssetsAtPath("Assets/Characters/Knight/Animations/Reference/X Bot.fbx").OfType<Avatar>().FirstOrDefault()
                         ?? throw new InvalidOperationException("missing X Bot avatar");
            foreach (var file in BazookaSegments.Select(b => b.file).Distinct())
            {
                string path = $"{MixamoDir}/{file}";
                var imp = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new InvalidOperationException("missing " + path);
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; imp.sourceAvatar = avatar;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                string take = imp.defaultClipAnimations.First().takeName;
                var list = imp.clipAnimations.Where(c => !c.name.StartsWith("MX_Baz")).ToList();
                foreach (var b in BazookaSegments.Where(b => b.file == file))
                {
                    var c = new ModelImporterClipAnimation { name = b.clip, takeName = take, firstFrame = b.first, lastFrame = b.last };
                    c.lockRootRotation = true; c.keepOriginalOrientation = true;
                    c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.heightFromFeet = false;
                    c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                    c.loopTime = false;
                    list.Add(c);
                }
                imp.clipAnimations = list.ToArray();
                imp.SaveAndReimport();
            }
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var b in BazookaSegments)
                clips[b.clip] = AssetDatabase.LoadAllAssetsAtPath($"{MixamoDir}/{b.file}").OfType<AnimationClip>().FirstOrDefault(x => x.name == b.clip)
                                ?? throw new InvalidOperationException("no clip " + b.clip);
            return clips;
        }

        /// <summary>
        /// TF_Legs of the bazooka controller: Empty, TF_Jump (MX_BazJump) -> by itself at its end -> TF_Air (MX_BazAir,
        /// slowed, holds its last pose while airborne), TF_Land (MX_BazLand). NetPlayerAnimFx cross-fades TF_Jump / TF_Land
        /// by name as before. Mask: body + legs (no arms, no head): the BazookaHoldPose hand IK keeps the weapon.
        /// </summary>
        static void BazookaLegsLayer(AnimatorController ac, Dictionary<string, AnimationClip> clips)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(BazookaMaskPath);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, BazookaMaskPath); }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var p = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(p, p == AvatarMaskBodyPart.Body || p == AvatarMaskBodyPart.LeftLeg || p == AvatarMaskBodyPart.RightLeg
                                                     || p == AvatarMaskBodyPart.LeftFootIK || p == AvatarMaskBodyPart.RightFootIK);
            }
            EditorUtility.SetDirty(mask);

            var sm = new AnimatorStateMachine { name = "TF_Legs", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, ac);
            var empty = sm.AddState("Empty", new Vector3(250, 0, 0));
            empty.writeDefaultValues = false;
            sm.defaultState = empty;
            AnimatorState State(string name, AnimationClip clip, float x)
            {
                var st = sm.AddState(name, new Vector3(x, 90, 0));
                st.motion = clip; st.writeDefaultValues = false;
                return st;
            }
            var jump = State("TF_Jump", clips["MX_BazJump"], 250);
            var air = State("TF_Air", clips["MX_BazAir"], 470);
            State("TF_Land", clips["MX_BazLand"], 690);
            air.speed = BazookaAirSpeed;
            var tr = jump.AddTransition(air);
            tr.hasExitTime = true; tr.exitTime = 1f; tr.hasFixedDuration = true; tr.duration = 0.05f;

            var layers = ac.layers;
            int idx = Array.FindIndex(layers, l => l.name == "TF_Legs");
            if (idx < 0)
            {
                ac.AddLayer(new AnimatorControllerLayer { name = "TF_Legs", stateMachine = sm, avatarMask = mask, defaultWeight = 0f, blendingMode = AnimatorLayerBlendingMode.Override });
                return;
            }
            var old = layers[idx].stateMachine;
            layers[idx].stateMachine = sm;
            layers[idx].avatarMask = mask;
            layers[idx].defaultWeight = 0f;
            ac.layers = layers;
            if (old != null)
            {
                foreach (var s in old.states) UnityEngine.Object.DestroyImmediate(s.state, true);
                UnityEngine.Object.DestroyImmediate(old, true);
            }
        }

        /// <summary>
        /// The user's Mixamo jumps (X Bot skeleton, no mesh): Humanoid with the project's X Bot avatar, in place, the
        /// vertical movement NOT baked into the pose (the controller gives the height). Sub-clips: MX_SwordJumpStand
        /// (saltoquieto take-off to the top), MX_SwordJumpMove (saltoMovimiento), MX_SwordLand (saltoconArma, crouch with
        /// both hands on the hilt), MX_RifleJump (saltoConArmaQuieto, whole take, unused). The bazooka sub-clips (MX_Baz*) live in
        /// the same files: see BazookaJumpClips.
        /// </summary>
        static (AnimationClip standing, AnimationClip moving, AnimationClip land) MixamoJumpClips()
        {
            var avatar = AssetDatabase.LoadAllAssetsAtPath("Assets/Characters/Knight/Animations/Reference/X Bot.fbx").OfType<Avatar>().FirstOrDefault();
            var files = new (string file, string clip, float first, float last)[]
            {
                ("saltoquieto.fbx", "MX_SwordJumpStand", 0, 14),
                ("saltoMovimiento.fbx", "MX_SwordJumpMove", 0, 10),
                ("saltoconArma.fbx", "MX_SwordLand", 0, 20),
                ("saltoConArmaQuieto.fbx", "MX_RifleJump", 0, 27),
            };
            foreach (var f in files)
            {
                string path = $"{MixamoDir}/{f.file}";
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null || avatar == null) continue;
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; imp.sourceAvatar = avatar;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                var src = imp.defaultClipAnimations.First();
                var c = new ModelImporterClipAnimation { name = f.clip, takeName = src.takeName, firstFrame = f.first, lastFrame = Mathf.Min(f.last, src.lastFrame) };
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                // height baked as in the project's other Mixamo clips (Original): without it the body fell to ground level
                c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.heightFromFeet = false;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                c.loopTime = false;
                // keep the bazooka sub-clips of the same file (BazookaJumpClips adds them with their settings)
                imp.clipAnimations = new[] { c }.Concat(imp.clipAnimations.Where(x => x.name.StartsWith("MX_Baz"))).ToArray();
                imp.SaveAndReimport();
            }
            AnimationClip Load(string file) => AssetDatabase.LoadAllAssetsAtPath($"{MixamoDir}/{file}").OfType<AnimationClip>().FirstOrDefault(x => x.name.StartsWith("MX_"));
            return (Load("saltoquieto.fbx"), Load("saltoMovimiento.fbx"), Load("saltoconArma.fbx"));
        }

        /// <summary>TF_Jump of the sword controller: 1D blend by MoveSpeed between the standing and the moving jump.</summary>
        static void SwordJumpBlend(AnimatorController ac, AnimationClip standing, AnimationClip moving)
        {
            var layer = ac.layers.First(l => l.name == "TF_Legs");
            var st = layer.stateMachine.states.Select(x => x.state).First(x => x.name == "TF_Jump");
            var bt = new BlendTree { name = "SwordJump", blendType = BlendTreeType.Simple1D, blendParameter = MoveSpeedParam, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(bt, ac);
            bt.AddChild(standing, 0f);
            bt.AddChild(moving, 4f);
            st.motion = bt;
        }

        /// <summary>The Run state of the sword controller becomes a 1D blend (MoveSpeed): sword walk -> great sword run.</summary>
        static void SwordLocomotion(AnimatorController ac, AnimationClip walk)
        {
            if (!ac.parameters.Any(p => p.name == MoveSpeedParam)) ac.AddParameter(MoveSpeedParam, AnimatorControllerParameterType.Float);
            var run = ac.layers[0].stateMachine.states.Select(s => s.state).First(s => s.name == "Run");
            var runClip = run.motion as AnimationClip;
            if (run.motion is BlendTree old) runClip = old.children.Select(c => c.motion).OfType<AnimationClip>().Last();
            if (run.motion is BlendTree prev) { run.motion = null; UnityEngine.Object.DestroyImmediate(prev, true); }
            var bt = new BlendTree { name = "SwordMove", blendType = BlendTreeType.Simple1D, blendParameter = MoveSpeedParam, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(bt, ac);
            bt.AddChild(walk, WalkSpeed);
            bt.AddChild(runClip, RunSpeed);
            run.motion = bt;
        }

        static void Configure(ModelImporterClipAnimation c, bool keepHeight)
        {
            c.lockRootRotation = true; c.keepOriginalOrientation = true;
            c.lockRootHeightY = true; c.keepOriginalPositionY = keepHeight; c.heightFromFeet = !keepHeight;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
        }

        static void AddLayer(AnimatorController ac, string name, AvatarMask mask, string[] states, Dictionary<string, AnimationClip> clips)
        {
            var sm = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, ac);
            var empty = sm.AddState("Empty", new Vector3(250, 0, 0));
            empty.writeDefaultValues = false;
            sm.defaultState = empty;
            int k = 0;
            foreach (var s in states)
            {
                var st = sm.AddState(s, new Vector3(250 + 220 * (k % 3), 90 + 70 * (k / 3), 0)); k++;
                st.motion = clips[s];
                st.writeDefaultValues = false;
            }
            ac.AddLayer(new AnimatorControllerLayer
            {
                name = name, stateMachine = sm, avatarMask = mask, defaultWeight = 0f, blendingMode = AnimatorLayerBlendingMode.Override,
            });
        }
    }
}
