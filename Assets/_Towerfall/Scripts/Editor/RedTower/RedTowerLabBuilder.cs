using System.Collections.Generic;
using Towerfall.Destruction;
using Towerfall.EditorTools.MapBuilder;
using Towerfall.EditorTools.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Towerfall > Build Red Tower Lab: builds the six-floor red test tower on an anchored test
    /// ground in its own scene (RedTower_Lab.unity), with the destruction systems, the prototype
    /// player and the bazooka. Towerfall_Map.unity (blue tower, bridge, islands) is never opened
    /// or modified.
    /// </summary>
    public static class RedTowerLabBuilder
    {
        public const string ScenePath = TowerfallMapAssets.SceneDir + "/RedTower_Lab.unity";
        public const string OverviewCameraName = "Overview Camera";

        /// <summary>Local tower coordinates -> world: the lower footprint (0..40) is centred on the origin.</summary>
        public static readonly Vector3 Offset = new(-20f, 0f, -20f);

        // Inside the entrance, facing into the tower (+z).
        static readonly Vector3 SpawnLocal = new(20f, RedTowerLayout.FloorTop(1) + 0.05f, 5f);

        [MenuItem("Towerfall/Build Red Tower Lab")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var ok = Build();
            EditorUtility.DisplayDialog("Towerfall", ok ? "Red tower lab built and verified (see Logs/RedTowerReport.txt)."
                                                         : "Red tower lab built with verification failures (see Logs/RedTowerReport.txt).", "OK");
        }

        /// <summary>Non-interactive build (no dialogs). Returns the verifier result.</summary>
        public static bool Build()
        {
            int blockLayer = LayerMask.NameToLayer("Block");
            int generatorLayer = LayerMask.NameToLayer("Generator");
            if (blockLayer < 0 || generatorLayer < 0)
            {
                Debug.LogError("[Towerfall] Layers 'Block' and 'Generator' are required.");
                return false;
            }

            try
            {
                EditorUtility.DisplayProgressBar("Towerfall", "Red tower: assets...", 0f);
                var prefabs = RedTowerAssets.EnsureAll(blockLayer, generatorLayer);
                foreach (var path in RedTowerAssets.Obsolete)
                    if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var map = new GameObject(StructureSceneScanner.MapRootName).transform;
                BuildTower(map, prefabs, TowerPlacement.Red);

                BuildLighting(map);
                BuildOverviewCamera();
                DestructionTestSceneBuilder.AddPrototypeRig(SpawnLocal + Offset, Quaternion.identity);
                var respawn = RedTowerSpawners.Build(prefabs["Spawner"], Towerfall.Gameplay.Team.Red,
                                                     Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>(),
                                                     Object.FindAnyObjectByType<DestructionAuthority>());
                RedTowerSpawners.ConnectPlayer(Object.FindAnyObjectByType<Towerfall.Player.PrototypePlayerController>(),
                                               Towerfall.Gameplay.Team.Red, respawn);
                EnsureMaterialEntries(DestructionTestSceneBuilder.EnsureMaterialTable());

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            return RedTowerVerifier.Run();
        }

        /// <summary>
        /// Places one tower (island + tower) under "{Prefix}_Island" of the map root, transformed by the
        /// placement. For the red placement this is exactly the original red tower.
        /// </summary>
        public static void BuildTower(Transform map, Dictionary<string, GameObject> prefabs, TowerPlacement placement,
                                      bool bridgeEnds = false)
        {
            string t = placement.Prefix;
            var island = Group(map, $"{t}_Island");
            var groups = new Dictionary<string, Transform>();

            // Fixed hierarchy order (readability in the Hierarchy window).
            Ensure(groups, island, $"{t}_Terrain");
            for (int f = 1; f <= RedTowerLayout.Floors; f++)
                foreach (var sub in f >= 5
                             ? new[] { "Floor", "Walls", "Columns", "Windows", "Balconies", "Stairs", "Trim", "Decor" }
                             : new[] { "Floor", "Walls", "Columns", "Stairs", "Trim", "Decor" })
                    Ensure(groups, island, $"{t}_Tower/Floor_{f}/{sub}");
            foreach (var sub in new[] { "Slab", "Parapet", "Turrets", "Pyramid" })
                Ensure(groups, island, $"{t}_Tower/Roof/{sub}");
            Ensure(groups, island, $"{t}_Tower/Flag");

            var layout = RedTowerLayout.Build(placement.Team, bridgeEnds);
            for (int i = 0; i < layout.Count; i++)
            {
                if (i % 400 == 0)
                    EditorUtility.DisplayProgressBar("Towerfall", $"{t} tower: placing pieces...", 0.1f + 0.8f * i / layout.Count);
                var piece = layout[i];
                var parent = Ensure(groups, island, piece.Group);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[piece.Prefab], parent);
                go.name = piece.Name;
                go.transform.SetPositionAndRotation(placement.ToWorld(piece.Center), placement.Rotation(piece.Yaw));
                if (piece.LightRange > 0f) AddLight(go.transform, piece);
            }
        }

        // ------------------------------------------------------------------ data

        /// <summary>
        /// Health/density of the new piece kinds. Only missing entries are added: existing values are
        /// never changed. Big blocks get more health than the 1 x 1 x 1 stones so that one rocket
        /// does not open a disproportionate hole (bazooka: 130 max damage, radius 3.5).
        /// </summary>
        static readonly (string kind, float hp, float density)[] Kinds =
        {
            ("WallA", 120f, 2.5f), ("WallB", 120f, 2.5f), ("WallC", 120f, 2.5f), ("WallHalf", 90f, 2.5f),
            ("FloorA", 100f, 2.4f), ("FloorB", 100f, 2.4f),
            ("Column", 200f, 2.6f), ("ColumnHalf", 160f, 2.6f),
            ("Cornice", 80f, 2.6f), ("Plinth", 120f, 2.6f),
            ("RoofTile", 90f, 2.4f), ("RoofRed", 90f, 2.4f), ("RoofBlock", 110f, 2.4f), ("RoofBlockRed", 110f, 2.4f),
            ("Balcony", 70f, 0.8f), ("Balustrade", 60f, 2.4f), ("BalustradeEnd", 60f, 2.4f),
            ("Pedestal", 300f, 2.6f),
            ("IslandTop", 150f, 2.7f), ("IslandRock", 150f, 2.7f),
            ("Glass", 1f, 2.5f), ("StainedGlass", 1f, 2.5f),
            ("Arch", 40f, 2.4f), ("Corbel", 60f, 2.4f), ("Capital", 60f, 2.4f),
            ("Flame", 1f, 2f), ("Flag", 1f, 0.5f), ("Ladder", 40f, 0.7f),
        };

        internal static void EnsureMaterialEntries(BlockMaterialTable table)
        {
            var have = new HashSet<string>();
            foreach (var e in table.Entries) have.Add(e.Kind);
            bool changed = false;
            foreach (var (kind, hp, density) in Kinds)
            {
                if (have.Contains(kind)) continue;
                table.Entries.Add(new BlockMaterialTable.Entry { Kind = kind, MaxHp = hp, Density = density });
                changed = true;
            }
            if (!changed) return;
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
        }

        // ----------------------------------------------------------------- scene

        static Transform Ensure(Dictionary<string, Transform> groups, Transform island, string path)
        {
            if (groups.TryGetValue(path, out var t)) return t;
            int slash = path.LastIndexOf('/');
            var parent = slash < 0 ? island : Ensure(groups, island, path.Substring(0, slash));
            t = Group(parent, slash < 0 ? path : path.Substring(slash + 1));
            groups[path] = t;
            return t;
        }

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void AddLight(Transform parent, TowerPiece piece)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.range = piece.LightRange;
            light.intensity = piece.LightIntensity;
            if (piece.Prefab == "Crystal") light.color = new Color(1f, 0.3f, 0.3f);
            else
            {
                go.transform.localPosition = new Vector3(0f, 0.25f, -0.3f);   // in front of the flame
                light.color = new Color(1f, 0.72f, 0.4f);
            }
        }

        public const string LabVolumePath = "Assets/_Towerfall/Data/RedTower/RedTowerLab_Volume.asset";
        public const string DuskSkyPath = RedTowerAssets.MatDir + "/M_RT_Sky_Dusk.mat";

        /// <summary>
        /// Lab-only lighting (scene RenderSettings, never project settings): violet dusk sky, low warm
        /// sun, warm trilight ambient so interiors are not tinted blue, light violet fog and the lab's
        /// own post-processing profile. No extra lights: the glow comes from emissive materials + bloom.
        /// </summary>
        internal static void BuildLighting(Transform map)
        {
            var lighting = Group(map, "Lighting");
            var sunGo = new GameObject("Directional Light");
            sunGo.transform.SetParent(lighting, false);
            sunGo.transform.rotation = Quaternion.Euler(24f, -35f, 0f);   // low dusk sun
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.74f, 0.62f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;

            var volumeGo = new GameObject("Global Volume");
            volumeGo.transform.SetParent(lighting, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = EnsureLabVolumeProfile();

            RenderSettings.skybox = EnsureDuskSky();
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.50f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.64f, 0.45f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.23f, 0.27f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.36f, 0.22f, 0.48f);
            RenderSettings.fogStartDistance = 110f;
            RenderSettings.fogEndDistance = 320f;
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// Violet dusk sky as a generated 360 panorama (Skybox/Panoramic): orange glow on the horizon
        /// towards the sun, magenta-violet band, deep indigo zenith with a few stars, dark violet below.
        /// </summary>
        static Material EnsureDuskSky()
        {
            const string texPath = RedTowerAssets.TexDir + "/T_Sky_Dusk.png";
            const int w = 1024, h = 512;
            var px = new Color[w * h];
            Color ground = new(0.10f, 0.05f, 0.16f), groundHorizon = new(0.22f, 0.10f, 0.28f),
                  orange = new(0.98f, 0.52f, 0.32f), magenta = new(0.72f, 0.28f, 0.58f),
                  violet = new(0.36f, 0.17f, 0.58f), zenith = new(0.08f, 0.05f, 0.22f);
            for (int y = 0; y < h; y++)
            {
                float e = (y + 0.5f) / h * 2f - 1f;    // -1 (nadir) .. 1 (zenith), 0 = horizon
                for (int x = 0; x < w; x++)
                {
                    float az = (x + 0.5f) / w * Mathf.PI * 2f;
                    float sunSide = 0.5f + 0.5f * Mathf.Cos(az - Mathf.PI * 0.8f);   // warmer towards the sun
                    Color c;
                    if (e < 0f) c = Color.Lerp(groundHorizon, ground, Mathf.Clamp01(-e * 4f));
                    else if (e < 0.08f) c = Color.Lerp(Color.Lerp(magenta, orange, sunSide), magenta, e / 0.08f);
                    else if (e < 0.45f) c = Color.Lerp(magenta, violet, (e - 0.08f) / 0.37f);
                    else c = Color.Lerp(violet, zenith, Mathf.Clamp01((e - 0.45f) / 0.45f));
                    if (e > 0.3f && RedTowerLayout.Hash(x, y, 777) % 1000 < 2) c = Color.Lerp(c, Color.white, 0.75f);   // stars
                    px[y * w + x] = c;
                }
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            System.IO.File.WriteAllBytes(texPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(texPath);
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();

            var shader = Shader.Find("Skybox/Panoramic");
            if (shader == null) return AssetDatabase.LoadAssetAtPath<Material>(TowerfallMapAssets.MaterialDir + "/M_Skybox.mat");
            var m = AssetDatabase.LoadAssetAtPath<Material>(DuskSkyPath);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, DuskSkyPath); }
            m.shader = shader;
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.SetFloat("_Mapping", 1f);     // latitude-longitude
            m.SetFloat("_ImageType", 0f);   // 360 degrees
            m.SetFloat("_Exposure", 1f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The lab's own profile (the map's SampleSceneProfile is never touched). Rebuilt each time.</summary>
        static VolumeProfile EnsureLabVolumeProfile()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Towerfall/Data/RedTower"))
                AssetDatabase.CreateFolder("Assets/_Towerfall/Data", "RedTower");
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(LabVolumePath) != null) AssetDatabase.DeleteAsset(LabVolumePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, LabVolumePath);

            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(true);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }

            var bloom = Add<Bloom>();
            bloom.intensity.Override(0.8f);
            bloom.threshold.Override(0.95f);
            bloom.scatter.Override(0.65f);
            var tone = Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
            var color = Add<ColorAdjustments>();
            color.postExposure.Override(0.5f);
            color.contrast.Override(8f);
            color.saturation.Override(12f);
            var vignette = Add<Vignette>();
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.35f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        /// <summary>Disabled overview camera (screenshots / inspection). The player camera is the main one.</summary>
        internal static void BuildOverviewCamera() => BuildOverviewCamera(new Vector3(-72f, 30f, -86f), new Vector3(0f, 20f, 0f));

        internal static void BuildOverviewCamera(Vector3 position, Vector3 lookAt)
        {
            var go = new GameObject(OverviewCameraName);
            go.transform.position = position;
            go.transform.LookAt(lookAt);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            cam.enabled = false;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }
    }
}
