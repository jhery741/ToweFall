using System;
using System.IO;
using System.Linq;
using Towerfall.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Blue team design (2026-12-06), from the blue knight the user downloaded from Tripo
    /// (C:\Animaciones\animacionesHoy\azul, copied unchanged to Assets/Characters/KnightBlue):
    ///   importer: same scale as the red knight (1.8384) so both skeletons match exactly, mesh only (no animation, no
    ///   avatar, no embedded material); azul_normal imported as a normal map;
    ///   M_CharacterBlue: URP Lit with the downloaded textures (base colour + normal) and the downloaded material's own
    ///   values (no metallic map: the download has none);
    ///   PF_NetPlayer: TeamSkin with the red / blue meshes and the blue material (cosmetic only);
    ///   Resources/TeamPortraits: one portrait per team rendered from the real models (waiting room and summary).
    /// Idempotent; the original files (red knight, downloaded FBX and textures) are never modified.
    /// </summary>
    public static class TeamSkinBuilder
    {
        public const string RedFbx = "Assets/Characters/Knight/tripo_convert_6ef4aafc-3b63-45e4-9aed-58d16625e3e6.fbx";
        public const string BlueFbx = "Assets/Characters/KnightBlue/tripo_convert_453ef675-604b-4094-9ca6-fa7292fdc16f.fbx";
        public const string BlueBase = "Assets/Characters/KnightBlue/texture/azul_basecolor.jpg";
        public const string BlueNormal = "Assets/Characters/KnightBlue/texture/azul_normal.jpg";
        public const string BlueMaterial = "Assets/Characters/KnightBlue/Materials/M_CharacterBlue.mat";
        public const string RedMaterial = "Assets/Characters/Knight/Materials/M_Character.mat";
        public const string NetPlayer = "Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab";
        public const string PortraitDir = "Assets/_Towerfall/Resources/TeamPortraits";
        const string IdleClip = "Rifle Idle";
        const int PortraitSize = 256;

        [MenuItem("Towerfall/Build Team Skins (blue Tripo knight)")]
        public static void BuildFromMenu() => Debug.Log(Build());

        public static string Build()
        {
            var report = new System.Text.StringBuilder();
            // ---- importers
            var ri = (ModelImporter)AssetImporter.GetAtPath(RedFbx) ?? throw new InvalidOperationException("missing " + RedFbx);
            var bi = (ModelImporter)AssetImporter.GetAtPath(BlueFbx) ?? throw new InvalidOperationException("missing " + BlueFbx);
            bi.globalScale = ri.globalScale; bi.useFileScale = ri.useFileScale;
            bi.animationType = ModelImporterAnimationType.Generic; bi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            bi.importAnimation = false; bi.importBlendShapes = ri.importBlendShapes;
            bi.materialImportMode = ModelImporterMaterialImportMode.None;
            bi.SaveAndReimport();
            var ni = (TextureImporter)AssetImporter.GetAtPath(BlueNormal) ?? throw new InvalidOperationException("missing " + BlueNormal);
            if (ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }

            var redSmr = AssetDatabase.LoadAssetAtPath<GameObject>(RedFbx).GetComponentInChildren<SkinnedMeshRenderer>(true);
            var blueSmr = AssetDatabase.LoadAssetAtPath<GameObject>(BlueFbx).GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!redSmr.bones.Select(b => b.name).SequenceEqual(blueSmr.bones.Select(b => b.name)))
                throw new InvalidOperationException("blue knight skeleton differs from the red one: not applied");
            report.Append($"meshes red {redSmr.sharedMesh.vertexCount} v / blue {blueSmr.sharedMesh.vertexCount} v, {blueSmr.bones.Length} bones same order; ");

            // ---- material
            Directory.CreateDirectory(Path.GetDirectoryName(BlueMaterial));
            var red = AssetDatabase.LoadAssetAtPath<Material>(RedMaterial);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BlueMaterial);
            if (mat == null) { mat = new Material(red) { name = "M_CharacterBlue" }; AssetDatabase.CreateAsset(mat, BlueMaterial); }
            else mat.CopyPropertiesFromMaterial(red);
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BlueBase);
            var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BlueNormal);
            mat.SetTexture("_BaseMap", baseTex); mat.SetTexture("_MainTex", baseTex);
            mat.SetColor("_BaseColor", Color.white); mat.SetColor("_Color", Color.white);
            mat.SetTexture("_BumpMap", normalTex); mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.1f);   // the downloaded material's values
            EditorUtility.SetDirty(mat);
            report.Append($"material {mat.name} ({baseTex.name}, {normalTex.name}); ");

            // ---- player prefab
            var root = PrefabUtility.LoadPrefabContents(NetPlayer);
            try
            {
                if (!root.TryGetComponent(out TeamSkin skin)) skin = root.AddComponent<TeamSkin>();
                var so = new SerializedObject(skin);
                so.FindProperty("redMesh").objectReferenceValue = redSmr.sharedMesh;
                so.FindProperty("blueMesh").objectReferenceValue = blueSmr.sharedMesh;
                var mats = so.FindProperty("blueMaterials");
                mats.arraySize = 1; mats.GetArrayElementAtIndex(0).objectReferenceValue = mat;
                so.ApplyModifiedPropertiesWithoutUndo();
                int bodies = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.sharedMesh == redSmr.sharedMesh);
                PrefabUtility.SaveAsPrefabAsset(root, NetPlayer);
                report.Append($"PF_NetPlayer: TeamSkin ({bodies} knight body renderer); ");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }

            // ---- portraits
            report.Append(Portraits(redSmr.sharedMesh, blueSmr.sharedMesh, mat));
            AssetDatabase.SaveAssets();
            return report + "|";
        }

        /// <summary>Head-and-shoulders portrait of each team's knight (Rifle Idle pose), transparent background.</summary>
        static string Portraits(Mesh redMesh, Mesh blueMesh, Material blueMat)
        {
            Directory.CreateDirectory(PortraitDir);
            var prev = SceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var knight = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RedFbx));
            if (!knight.TryGetComponent(out Animator an)) an = knight.AddComponent<Animator>();
            if (an.avatar == null) an.avatar = AssetDatabase.LoadAllAssetsAtPath(RedFbx).OfType<Avatar>().First();
            var smr = knight.GetComponentInChildren<SkinnedMeshRenderer>();
            var idle = AssetDatabase.FindAssets("t:AnimationClip " + IdleClip).Select(AssetDatabase.GUIDToAssetPath)
                .SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>()).FirstOrDefault(c => c.name == IdleClip);
            var light = new GameObject("Key").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.3f;
            light.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
            var fill = new GameObject("Fill").AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = 0.55f;
            fill.transform.rotation = Quaternion.Euler(15f, -120f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.5f);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 26f; cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(PortraitSize, PortraitSize, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            string result = "";
            AnimationMode.StartAnimationMode();
            try
            {
                foreach (var (team, mesh, mats) in new[] { ("Red", redMesh, smr.sharedMaterials), ("Blue", blueMesh, new[] { blueMat }) })
                {
                    TeamSkin.Swap(smr, mesh, mats);
                    if (idle != null) { AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(knight, idle, 0f); AnimationMode.EndSampling(); }
                    knight.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var head = an.GetBoneTransform(HumanBodyBones.Head);
                    Vector3 target = head != null ? head.position + Vector3.down * 0.12f : Vector3.up * 1.2f;
                    cam.transform.position = target + new Vector3(0.75f, 0.12f, 2.1f);
                    cam.transform.LookAt(target);
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(PortraitSize, PortraitSize, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, PortraitSize, PortraitSize), 0, 0); tex.Apply();
                    RenderTexture.active = null;
                    string path = $"{PortraitDir}/Portrait_{team}.png";
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                    ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
                    ti.SaveAndReimport();
                    result += $"portrait {path}; ";
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt);
                if (!string.IsNullOrEmpty(prev)) EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
            }
            return result;
        }
    }
}
