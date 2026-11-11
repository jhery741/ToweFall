using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.EditorTools.MapBuilder
{
    public enum Team { Red, Blue }

    /// <summary>Materials, meshes and prefabs used by the map (created or updated in place).</summary>
    public sealed class MapLibrary
    {
        readonly Dictionary<string, GameObject> prefabs = new();
        public Mesh Cube, GrassCube;
        public Material Grass, Dirt, Rock, Skybox;

        public void Add(string key, GameObject prefab) => prefabs[key] = prefab;

        public GameObject Get(PieceKind kind, Team team)
        {
            string key = kind switch
            {
                PieceKind.Trim => team == Team.Red ? "Trim_Red" : "Trim_Blue",
                PieceKind.Banner => team == Team.Red ? "Banner_Red" : "Banner_Blue",
                PieceKind.Crystal => team == Team.Red ? "Crystal_Red" : "Crystal_Blue",
                _ => kind.ToString()
            };
            if (!prefabs.TryGetValue(key, out var p))
                throw new InvalidOperationException($"Missing prefab for {kind} ({key})");
            return p;
        }
    }

    public static class TowerfallMapAssets
    {
        public const string Root = "Assets/_Towerfall";
        public const string MaterialDir = Root + "/Art/Materials";
        public const string MeshDir = Root + "/Art/Meshes";
        public const string BlockDir = Root + "/Prefabs/Blocks";
        public const string PropDir = Root + "/Prefabs/Props";
        public const string SceneDir = Root + "/Scenes";

        public static MapLibrary EnsureAll(int blockLayer, int generatorLayer)
        {
            foreach (var dir in new[] { MaterialDir, MeshDir, BlockDir, PropDir, SceneDir })
                EnsureFolder(dir);

            var lib = new MapLibrary();

            // ---- materials (flat colours, no textures: low poly / voxel look)
            var stoneA = Mat("M_Stone_A", new Color(0.56f, 0.55f, 0.58f));
            var stoneB = Mat("M_Stone_B", new Color(0.50f, 0.49f, 0.52f));
            var stoneC = Mat("M_Stone_C", new Color(0.63f, 0.61f, 0.63f));
            var stoneDark = Mat("M_Stone_Dark", new Color(0.38f, 0.37f, 0.41f));
            var stoneStair = Mat("M_Stone_Stair", new Color(0.82f, 0.80f, 0.76f));   // light grey: stairs stand out
            var grass = Mat("M_Grass", new Color(0.36f, 0.62f, 0.25f));
            var dirt = Mat("M_Dirt", new Color(0.45f, 0.32f, 0.22f));
            var rock = Mat("M_Rock", new Color(0.44f, 0.39f, 0.45f));
            var path = Mat("M_Path", new Color(0.66f, 0.60f, 0.52f));
            var wood = Mat("M_Wood", new Color(0.50f, 0.34f, 0.20f));
            var leaves = Mat("M_Leaves", new Color(0.29f, 0.54f, 0.22f));
            var trimRed = Mat("M_Trim_Red", new Color(0.70f, 0.15f, 0.15f));
            var trimBlue = Mat("M_Trim_Blue", new Color(0.15f, 0.30f, 0.75f));
            var bannerRed = Mat("M_Banner_Red", new Color(0.80f, 0.10f, 0.10f));
            var bannerBlue = Mat("M_Banner_Blue", new Color(0.12f, 0.30f, 0.85f));
            var crystalRed = Mat("M_Crystal_Red", new Color(1f, 0.25f, 0.3f), 0.8f, new Color(2.5f, 0.3f, 0.35f));
            var crystalBlue = Mat("M_Crystal_Blue", new Color(0.3f, 0.7f, 1f), 0.8f, new Color(0.4f, 1.2f, 3f));
            var flame = Mat("M_Torch_Flame", new Color(1f, 0.7f, 0.3f), 0.1f, new Color(3f, 1.6f, 0.5f));

            lib.Grass = grass; lib.Dirt = dirt; lib.Rock = rock;
            lib.Skybox = SkyboxMaterial();

            // ---- meshes
            lib.Cube = SaveMesh("Block_Cube", BuildCube(false));
            lib.GrassCube = SaveMesh("Block_GrassCube", BuildCube(true));
            var crystalMesh = SaveMesh("Crystal_Octahedron", BuildOctahedron(0.6f, 1f));

            // ---- block prefabs (1x1x1, own BoxCollider each)
            void Block(string name, Material[] mats, Mesh mesh = null, Vector3? scale = null, int? layer = null) =>
                lib.Add(name, MakeMeshPrefab(BlockDir, "Block_" + name, mesh ?? lib.Cube, mats,
                                             scale ?? Vector3.one, layer ?? blockLayer, ColliderType.Box));

            Block("StoneA", new[] { stoneA });
            Block("StoneB", new[] { stoneB });
            Block("StoneC", new[] { stoneC });
            Block("StoneDark", new[] { stoneDark });
            Block("Trim_Red", new[] { trimRed }, layer: generatorLayer);
            Block("Trim_Blue", new[] { trimBlue }, layer: generatorLayer);
            Block("Grass", new[] { dirt, grass }, lib.GrassCube);   // submesh 0 = sides/bottom, 1 = top
            Block("Dirt", new[] { dirt });
            Block("Rock", new[] { rock });
            Block("Path", new[] { path });
            Block("Wood", new[] { wood });
            var half = new Vector3(1f, 0.5f, 1f);
            Block("SlabA", new[] { stoneA }, scale: half);         // floor slabs (same stones as full blocks)
            Block("SlabB", new[] { stoneB }, scale: half);
            Block("SlabC", new[] { stoneC }, scale: half);
            Block("PillarCap", new[] { stoneDark }, scale: half);  // same stone as the pillar
            Block("StairStep", new[] { stoneStair }, scale: half);
            Block("EntryStep", new[] { path }, scale: half);

            // ---- prop prefabs
            lib.Add("Banner_Red", MakeMeshPrefab(PropDir, "Banner_Red", lib.Cube, new[] { bannerRed },
                                                 new Vector3(1.6f, 2.8f, 0.1f), blockLayer, ColliderType.Box));
            lib.Add("Banner_Blue", MakeMeshPrefab(PropDir, "Banner_Blue", lib.Cube, new[] { bannerBlue },
                                                  new Vector3(1.6f, 2.8f, 0.1f), blockLayer, ColliderType.Box));
            lib.Add("Bush", MakeMeshPrefab(PropDir, "Bush", lib.Cube, new[] { leaves },
                                           new Vector3(0.8f, 0.8f, 0.8f), blockLayer, ColliderType.Box));
            lib.Add("Crystal_Red", MakeMeshPrefab(PropDir, "Crystal_Red", crystalMesh, new[] { crystalRed },
                                                  Vector3.one, generatorLayer, ColliderType.ConvexMesh));
            lib.Add("Crystal_Blue", MakeMeshPrefab(PropDir, "Crystal_Blue", crystalMesh, new[] { crystalBlue },
                                                   Vector3.one, generatorLayer, ColliderType.ConvexMesh));
            lib.Add("Torch", MakeTorchPrefab(lib.Cube, wood, flame, blockLayer));

            AssetDatabase.SaveAssets();
            return lib;
        }

        // ------------------------------------------------------------ materials

        static Material Mat(string name, Color color, float smoothness = 0.1f, Color? emission = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? throw new InvalidOperationException("URP Lit shader not found");
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;

            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material SkyboxMaterial()
        {
            var shader = Shader.Find("Skybox/Procedural");
            if (shader == null) return null;
            string path = $"{MaterialDir}/M_Skybox.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_SkyTint", new Color(0.42f, 0.62f, 1f));
            m.SetColor("_GroundColor", new Color(0.55f, 0.70f, 0.90f));
            m.SetFloat("_AtmosphereThickness", 0.75f);
            m.SetFloat("_Exposure", 1.25f);
            m.SetFloat("_SunSize", 0.03f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // --------------------------------------------------------------- meshes

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            mesh.name = name;
            string path = $"{MeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            return existing;
        }

        /// <summary>Unit cube centered on the origin. splitTop puts the +Y face in submesh 1.</summary>
        static Mesh BuildCube(bool splitTop)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var side = new List<int>();
            var top = new List<int>();

            void Face(Vector3 n, Vector3 u, Vector3 v, List<int> tris)
            {
                int i = verts.Count;
                Vector3 c = n * 0.5f;
                verts.Add(c - u * 0.5f - v * 0.5f);
                verts.Add(c + u * 0.5f - v * 0.5f);
                verts.Add(c + u * 0.5f + v * 0.5f);
                verts.Add(c - u * 0.5f + v * 0.5f);
                for (int k = 0; k < 4; k++) normals.Add(n);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0));
                uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                Tri(tris, verts, n, i, i + 1, i + 2);
                Tri(tris, verts, n, i, i + 2, i + 3);
            }

            Face(Vector3.up, Vector3.right, Vector3.forward, splitTop ? top : side);
            Face(Vector3.down, Vector3.right, Vector3.forward, side);
            Face(Vector3.right, Vector3.forward, Vector3.up, side);
            Face(Vector3.left, Vector3.forward, Vector3.up, side);
            Face(Vector3.forward, Vector3.right, Vector3.up, side);
            Face(Vector3.back, Vector3.right, Vector3.up, side);

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = splitTop ? 2 : 1;
            mesh.SetTriangles(side, 0);
            if (splitTop) mesh.SetTriangles(top, 1);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Low poly crystal: octahedron with flat-shaded faces.</summary>
        static Mesh BuildOctahedron(float radius, float halfHeight)
        {
            Vector3 top = new(0, halfHeight, 0), bottom = new(0, -halfHeight, 0);
            Vector3[] ring = { new(radius, 0, 0), new(0, 0, radius), new(-radius, 0, 0), new(0, 0, -radius) };

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var tris = new List<int>();

            void FlatTri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                Vector3 centroid = (a + b + c) / 3f;
                if (Vector3.Dot(n, centroid) < 0) { (b, c) = (c, b); n = -n; }
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                normals.Add(n); normals.Add(n); normals.Add(n);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            for (int k = 0; k < 4; k++)
            {
                Vector3 r0 = ring[k], r1 = ring[(k + 1) % 4];
                FlatTri(top, r0, r1);
                FlatTri(bottom, r0, r1);
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Adds a triangle whose front face points along n (Unity front = Cross(b-a, c-a)).</summary>
        static void Tri(List<int> tris, List<Vector3> v, Vector3 n, int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n) < 0) (b, c) = (c, b);
            tris.Add(a); tris.Add(b); tris.Add(c);
        }

        // -------------------------------------------------------------- prefabs

        enum ColliderType { Box, ConvexMesh }

        static GameObject MakeMeshPrefab(string dir, string name, Mesh mesh, Material[] mats,
                                         Vector3 scale, int layer, ColliderType collider)
        {
            var go = new GameObject(name) { layer = layer };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.On;
            if (collider == ColliderType.Box) go.AddComponent<BoxCollider>();
            else
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
            }
            go.transform.localScale = scale;
            return SavePrefab(go, $"{dir}/{name}.prefab");
        }

        static GameObject MakeTorchPrefab(Mesh cube, Material wood, Material flame, int layer)
        {
            var root = new GameObject("Torch") { layer = layer };
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.25f, 0.67f, 0.25f);
            box.center = new Vector3(0f, 0.01f, 0f);

            void Part(string name, Material mat, Vector3 pos, Vector3 scale, ShadowCastingMode shadows)
            {
                var p = new GameObject(name) { layer = layer };
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos;
                p.transform.localScale = scale;
                p.AddComponent<MeshFilter>().sharedMesh = cube;
                var r = p.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = shadows;
            }

            Part("Stick", wood, new Vector3(0f, -0.1f, 0f), new Vector3(0.15f, 0.45f, 0.15f), ShadowCastingMode.On);
            Part("Flame", flame, new Vector3(0f, 0.22f, 0f), new Vector3(0.25f, 0.25f, 0.25f), ShadowCastingMode.Off);
            return SavePrefab(root, $"{PropDir}/Torch.prefab");
        }

        static GameObject SavePrefab(GameObject go, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        // --------------------------------------------------------------- folders

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
