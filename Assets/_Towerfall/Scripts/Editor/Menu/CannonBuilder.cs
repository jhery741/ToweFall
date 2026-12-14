using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Towerfall.Netcode;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Launch cannons (2026-12-12). A toy cannon built from simple shapes (the plastic-brick style of the towers; no
    /// Tripo coins), merged into few meshes so each cannon is 5 renderers: base, team trim, carriage (wood + iron
    /// wheels), barrel (iron) and the team bands (tinted per team by a property block, one shared material).
    ///   Art/Cannon: M_Cannon_Iron, M_Cannon_Wood, M_Cannon_Team and the meshes;
    ///   Prefabs/Cannon/PF_Cannon: root = feet; Turret (yaw) / Barrel (pitch, pivot at CannonRules.PivotHeight); one
    ///   BoxCollider (2.6 x 2.2 x 2.6) so it cannot be walked through; CannonView;
    ///   PF_NetMatch: NetCannonSystem (eight cannons) and PF_NetPlayer: NetCannonUser.
    /// Idempotent.
    /// </summary>
    public static class CannonBuilder
    {
        const string ArtDir = "Assets/_Towerfall/Art/Cannon";
        const string PrefabDir = "Assets/_Towerfall/Prefabs/Cannon";
        public const string PrefabPath = PrefabDir + "/PF_Cannon.prefab";
        const string MatchPath = "Assets/_Towerfall/Prefabs/Net/PF_NetMatch.prefab";
        const string PlayerPath = "Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab";

        [MenuItem("Towerfall/Build Launch Cannons")]
        public static void BuildFromMenu() => Debug.Log(Build());

        static Material Lit(string name, Color c, float metallic, float smooth)
        {
            string path = $"{ArtDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Primitive part (mesh + local transform) to merge.</summary>
        struct Part { public PrimitiveType Type; public Vector3 Pos, Euler, Scale; public int Sub; }

        static Mesh Merge(string name, IEnumerable<Part> parts, int submeshes)
        {
            var bySub = new List<CombineInstance>[submeshes];
            for (int i = 0; i < submeshes; i++) bySub[i] = new List<CombineInstance>();
            var temps = new List<GameObject>();
            foreach (var p in parts)
            {
                var go = GameObject.CreatePrimitive(p.Type); temps.Add(go);
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                bySub[p.Sub].Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(p.Pos, Quaternion.Euler(p.Euler), p.Scale) });
            }
            var subMeshes = new List<CombineInstance>();
            for (int i = 0; i < submeshes; i++)
            {
                var m = new Mesh(); m.CombineMeshes(bySub[i].ToArray(), true, true);
                subMeshes.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity });
            }
            var result = new Mesh { name = name };
            result.CombineMeshes(subMeshes.ToArray(), false, true);
            result.RecalculateBounds();
            foreach (var t in temps) UnityEngine.Object.DestroyImmediate(t);
            foreach (var s in subMeshes) UnityEngine.Object.DestroyImmediate(s.mesh);
            string path = $"{ArtDir}/Mesh_{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(result, existing); UnityEngine.Object.DestroyImmediate(result); return existing; }
            AssetDatabase.CreateAsset(result, path);
            return result;
        }

        static Part P(PrimitiveType t, Vector3 pos, Vector3 euler, Vector3 scale, int sub = 0) => new Part { Type = t, Pos = pos, Euler = euler, Scale = scale, Sub = sub };

        static GameObject Renderer(string name, Transform parent, Mesh mesh, params Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
            return go;
        }

        public static string Build()
        {
            Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh();
            var iron = Lit("M_Cannon_Iron", new Color(0.2f, 0.21f, 0.23f), 0.75f, 0.5f);
            var wood = Lit("M_Cannon_Wood", new Color(0.55f, 0.36f, 0.2f), 0f, 0.35f);
            var team = Lit("M_Cannon_Team", Color.white, 0.1f, 0.55f);
            var stone = Lit("M_Cannon_Stone", new Color(0.62f, 0.6f, 0.56f), 0f, 0.2f);
            float turretY = 0.32f, barrelLocalY = CannonRules.PivotHeight - turretY;
            // 2026-12-12: a platform of stone slabs under the cannon (3 x 3 m, SlabHeight high): two layers of four slabs,
            // the upper layer turned a quarter (staggered joints), a thin gap between slabs so they read as slabs
            float H = CannonRules.SlabHeight, half = CannonRules.SlabHalf, layerH = H * 0.5f, gap = 0.04f;
            var slabParts = new List<Part>();
            for (int layer = 0; layer < 2; layer++)
                for (int a = 0; a < 2; a++)
                    for (int b = 0; b < 2; b++)
                    {
                        float sx = half - gap, sz = half - gap;
                        float x = (a - 0.5f) * half, z = (b - 0.5f) * half;
                        if (layer == 1) { x *= 1f; z *= 1f; sx -= 0.02f; sz -= 0.02f; }
                        slabParts.Add(P(PrimitiveType.Cube, new Vector3(x, layerH * (layer + 0.5f), z), new Vector3(0f, layer == 1 ? 90f : 0f, 0f), new Vector3(sx, layerH - gap * 0.5f, sz)));
                    }
            var slabMesh = Merge("CannonSlabs", slabParts, 1);

            // base: low round platform (wood) with a team trim
            var baseMesh = Merge("CannonBase", new[] { P(PrimitiveType.Cylinder, new Vector3(0f, 0.13f, 0f), Vector3.zero, new Vector3(2.7f, 0.13f, 2.7f)) }, 1);
            var trimMesh = Merge("CannonTrim", new[] { P(PrimitiveType.Cylinder, new Vector3(0f, 0.29f, 0f), Vector3.zero, new Vector3(2.85f, 0.035f, 2.85f)) }, 1);
            // carriage (turret): two cheeks and a bed in wood (sub 0), four wheels and the axles in iron (sub 1)
            var carriage = new List<Part>
            {
                P(PrimitiveType.Cube, new Vector3(-0.55f, 0.62f, -0.05f), Vector3.zero, new Vector3(0.24f, 1.1f, 1.9f)),
                P(PrimitiveType.Cube, new Vector3(0.55f, 0.62f, -0.05f), Vector3.zero, new Vector3(0.24f, 1.1f, 1.9f)),
                P(PrimitiveType.Cube, new Vector3(0f, 0.2f, -0.05f), Vector3.zero, new Vector3(1.34f, 0.22f, 1.9f)),
            };
            foreach (float x in new[] { -0.8f, 0.8f })
                foreach (float z in new[] { -0.62f, 0.55f })
                    carriage.Add(P(PrimitiveType.Cylinder, new Vector3(x, 0.42f, z), new Vector3(0f, 0f, 90f), new Vector3(0.84f, 0.08f, 0.84f), 1));
            carriage.Add(P(PrimitiveType.Cylinder, new Vector3(0f, 0.42f, -0.62f), new Vector3(0f, 0f, 90f), new Vector3(0.12f, 0.85f, 0.12f), 1));
            carriage.Add(P(PrimitiveType.Cylinder, new Vector3(0f, 0.42f, 0.55f), new Vector3(0f, 0f, 90f), new Vector3(0.12f, 0.85f, 0.12f), 1));
            carriage.Add(P(PrimitiveType.Cylinder, new Vector3(0f, barrelLocalY, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.2f, 0.7f, 0.2f), 1));   // trunnion
            var carriageMesh = Merge("CannonCarriage", carriage, 2);
            // barrel (local to the pitch pivot): tube, breech knob, muzzle swell in iron; two team bands
            float L = CannonRules.BarrelLength;
            var barrelMesh = Merge("CannonBarrel", new[]
            {
                P(PrimitiveType.Cylinder, new Vector3(0f, 0f, (L - 0.7f) * 0.5f), new Vector3(90f, 0f, 0f), new Vector3(0.62f, (L + 0.7f) * 0.5f, 0.62f)),
                P(PrimitiveType.Sphere, new Vector3(0f, 0f, -0.72f), Vector3.zero, new Vector3(0.62f, 0.62f, 0.62f)),
                P(PrimitiveType.Cylinder, new Vector3(0f, 0f, L - 0.12f), new Vector3(90f, 0f, 0f), new Vector3(0.78f, 0.12f, 0.78f)),
            }, 1);
            var bandMesh = Merge("CannonBands", new[]
            {
                P(PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.05f), new Vector3(90f, 0f, 0f), new Vector3(0.7f, 0.08f, 0.7f)),
                P(PrimitiveType.Cylinder, new Vector3(0f, 0f, L - 0.4f), new Vector3(90f, 0f, 0f), new Vector3(0.7f, 0.06f, 0.7f)),
            }, 1);

            var root = new GameObject("PF_Cannon");
            try
            {
                Renderer("Slabs", root.transform, slabMesh, stone);
                var slabBox = root.AddComponent<BoxCollider>(); slabBox.center = new Vector3(0f, H * 0.5f, 0f); slabBox.size = new Vector3(half * 2f, H, half * 2f);
                var mount = new GameObject("Mount").transform; mount.SetParent(root.transform, false); mount.localPosition = new Vector3(0f, H, 0f);   // the cannon on the slabs
                var baseGo = Renderer("Base", mount, baseMesh, wood);
                var trimGo = Renderer("Trim", mount, trimMesh, team);
                var turret = new GameObject("Turret").transform; turret.SetParent(mount, false); turret.localPosition = new Vector3(0f, turretY, 0f);
                Renderer("Carriage", turret, carriageMesh, wood, iron);
                var barrel = new GameObject("Barrel").transform; barrel.SetParent(turret, false); barrel.localPosition = new Vector3(0f, barrelLocalY, 0f);
                Renderer("Tube", barrel, barrelMesh, iron);
                var bandsGo = Renderer("Bands", barrel, bandMesh, team);
                var box = root.AddComponent<BoxCollider>(); box.center = new Vector3(0f, H + 1.1f, 0f); box.size = new Vector3(2.6f, 2.2f, 2.6f);
                var view = root.AddComponent<CannonView>();
                var so = new SerializedObject(view);
                so.FindProperty("turret").objectReferenceValue = turret;
                so.FindProperty("barrel").objectReferenceValue = barrel;
                var tr = so.FindProperty("teamRenderers"); tr.arraySize = 2;
                tr.GetArrayElementAtIndex(0).objectReferenceValue = trimGo.GetComponent<Renderer>();
                tr.GetArrayElementAtIndex(1).objectReferenceValue = bandsGo.GetComponent<Renderer>();
                so.FindProperty("body").objectReferenceValue = box;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (root.GetComponentsInChildren<Rigidbody>(true).Length != 0) throw new InvalidOperationException("no Rigidbody on a cannon");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            int tris = prefab.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3);

            var match = PrefabUtility.LoadPrefabContents(MatchPath);
            try
            {
                if (!match.TryGetComponent(out NetCannonSystem sys)) sys = match.AddComponent<NetCannonSystem>();
                var so = new SerializedObject(sys); so.FindProperty("viewPrefab").objectReferenceValue = prefab; so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(match, MatchPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(match); }
            var player = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                if (!player.TryGetComponent(out NetCannonUser _)) player.AddComponent<NetCannonUser>();
                PrefabUtility.SaveAsPrefabAsset(player, PlayerPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            AssetDatabase.SaveAssets();
            return $"{PrefabPath}: {tris} triangles, 6 renderers (slabs), 4 materials, 2 colliders; NetCannonSystem on PF_NetMatch, NetCannonUser on PF_NetPlayer|";
        }
    }
}
