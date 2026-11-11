using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Towerfall.EditorTools.MapBuilder
{
    /// <summary>
    /// Builds the Towerfall map (two mirrored floating islands + towers + bridge)
    /// into Assets/_Towerfall/Scenes/Towerfall_Map.unity. Deterministic and re-runnable:
    /// it only replaces the "Towerfall_Map" and "Main Camera" roots it owns.
    /// No gameplay, destruction, players or networking.
    /// </summary>
    public static class TowerfallMapBuilder
    {
        public const string RootName = "Towerfall_Map";
        public const string CameraName = "Main Camera";
        public const string ScenePath = TowerfallMapAssets.SceneDir + "/Towerfall_Map.unity";

        // World layout (1 unit = 1 block). Towers are 12 wide and the bridge is 20 long,
        // so the red tower spans x -22..-10, the bridge -10..10 and the blue tower 10..22.
        public const int BridgeLength = 20;
        public const int BridgeWidth = 4;
        public const int BridgeY = 12;   // occupies y 12..13 -> top = rooftop slab top (13)
        const float TowerOffsetX = TowerLayout.Size + BridgeLength / 2f;   // 22
        const float TowerOffsetZ = -TowerLayout.Size / 2f;                 // -6 (towers centred on z = 0)

        [MenuItem("Towerfall/Build Map")]
        public static void BuildMap()
        {
            int blockLayer = LayerMask.NameToLayer("Block");
            int generatorLayer = LayerMask.NameToLayer("Generator");
            int environmentLayer = LayerMask.NameToLayer("Environment");
            if (blockLayer < 0 || generatorLayer < 0 || environmentLayer < 0)
            {
                EditorUtility.DisplayDialog("Towerfall",
                    "Layers 'Block', 'Generator' and 'Environment' are required (Project Settings > Tags and Layers).", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                EditorUtility.DisplayProgressBar("Towerfall", "Creating materials and prefabs...", 0f);
                var lib = TowerfallMapAssets.EnsureAll(blockLayer, generatorLayer);

                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null
                    ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                foreach (var go in scene.GetRootGameObjects())
                    if (go.name == RootName || go.name == CameraName)
                        Object.DestroyImmediate(go);

                var layout = TowerLayout.Build();
                var map = new GameObject(RootName).transform;

                BuildTeam(map, lib, layout, Team.Red, 0f);
                BuildTeam(map, lib, layout, Team.Blue, 0.45f);
                BuildBridge(map, lib);
                BuildEnvironment(map, lib, environmentLayer);
                BuildLighting(map, lib);
                BuildCamera();

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            TowerfallMapVerifier.Run(showDialog: true);
        }

        // ------------------------------------------------------------------ teams

        static void BuildTeam(Transform map, MapLibrary lib, List<PieceSpec> layout, Team team, float progress0)
        {
            string t = team.ToString();
            var island = Group(map, $"{t}_Island");
            var terrain = Group(island, $"{t}_Terrain");
            var tower = Group(island, $"{t}_Tower");
            var generator = Group(island, $"{t}_Generator");
            var platforms = Group(island, $"{t}_Platforms");
            var floors = new Transform[5];
            for (int n = 1; n <= 4; n++) floors[n] = Group(tower, $"Floor_{n}");

            for (int i = 0; i < layout.Count; i++)
            {
                var spec = layout[i];
                if (i % 250 == 0)
                    EditorUtility.DisplayProgressBar("Towerfall", $"Building {t} island...", progress0 + 0.45f * i / layout.Count);

                Transform parent = spec.Group switch
                {
                    PieceGroup.Terrain => terrain,
                    PieceGroup.Generator => generator,
                    PieceGroup.Platforms => platforms,
                    _ => floors[Mathf.Clamp(spec.Floor, 1, 4)]
                };

                var go = Place(lib.Get(spec.Kind, team), parent,
                               $"{(spec.IsBlock ? "B" : "P")}_{spec.Kind}_{spec.Id}",
                               ToWorld(spec.Center, team),
                               Quaternion.Euler(0f, team == Team.Red ? spec.Yaw : -spec.Yaw, 0f));

                if (spec.HasLight) AddPointLight(go.transform, spec, team);
            }
        }

        /// <summary>Red uses the layout as is; blue is its mirror image across x = 0.</summary>
        public static Vector3 ToWorld(Vector3 local, Team team) => team == Team.Red
            ? new Vector3(local.x - TowerOffsetX, local.y, local.z + TowerOffsetZ)
            : new Vector3(TowerOffsetX - local.x, local.y, local.z + TowerOffsetZ);

        static void AddPointLight(Transform parent, PieceSpec spec, Team team)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            ApplyLightDefaults(go, light, spec.Kind, team);
            if (spec.LightRange > 0f) light.range = spec.LightRange;
            if (spec.LightIntensity > 0f) light.intensity = spec.LightIntensity;
        }

        static void ApplyLightDefaults(GameObject go, Light light, PieceKind kind, Team team)
        {
            if (kind == PieceKind.Crystal)
            {
                light.color = team == Team.Red ? new Color(1f, 0.3f, 0.3f) : new Color(0.35f, 0.65f, 1f);
                light.range = 10f;
                light.intensity = 4f;
            }
            else
            {
                go.transform.localPosition = new Vector3(0f, 0.25f, -0.3f);
                light.color = new Color(1f, 0.72f, 0.4f);
                light.range = 6f;
                light.intensity = 2.5f;
            }
        }

        // ----------------------------------------------------------------- bridge

        static void BuildBridge(Transform map, MapLibrary lib)
        {
            EditorUtility.DisplayProgressBar("Towerfall", "Building bridge...", 0.9f);
            var bridge = Group(map, "Central_Bridge");
            int halfL = BridgeLength / 2, halfW = BridgeWidth / 2;

            for (int x = -halfL; x < halfL; x++)
            for (int z = -halfW; z < halfW; z++)
            {
                bool edge = z == -halfW || z == halfW - 1;
                // Mirror-symmetric shade: cell x and its mirror (-x - 1) get the same variant.
                var kind = edge ? PieceKind.StoneDark : TowerLayout.StoneVariant(Mathf.Min(x, -x - 1), BridgeY, z);
                Place(lib.Get(kind, Team.Red), bridge, $"B_{kind}_{x}_{BridgeY}_{z}",
                      new Vector3(x + 0.5f, BridgeY + 0.5f, z + 0.5f), Quaternion.identity);
            }
        }

        // ------------------------------------------------------------ environment

        static void BuildEnvironment(Transform map, MapLibrary lib, int layer)
        {
            var env = Group(map, "Environment");
            // Small decorative floating islands far from the play area (no colliders).
            DecorIsland(env, lib, "Decor_Island_1", new Vector3(-62f, 9f, 38f), 5, layer);
            DecorIsland(env, lib, "Decor_Island_2", new Vector3(62f, 9f, 38f), 5, layer);
            DecorIsland(env, lib, "Decor_Island_3", new Vector3(-38f, -5f, 64f), 4, layer);
            DecorIsland(env, lib, "Decor_Island_4", new Vector3(38f, -5f, 64f), 4, layer);
            DecorIsland(env, lib, "Decor_Island_5", new Vector3(0f, 22f, 95f), 6, layer);
        }

        static void DecorIsland(Transform parent, MapLibrary lib, string name, Vector3 origin, int size, int layer)
        {
            var root = Group(parent, name);
            root.position = origin;
            for (int d = 0, s = size; s > 0; d++, s = d < 2 ? size : s - 2)
            {
                for (int x = 0; x < s; x++)
                for (int z = 0; z < s; z++)
                {
                    var go = new GameObject("d") { layer = layer };
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = new Vector3(x - s / 2f + 0.5f, -d, z - s / 2f + 0.5f);
                    var mf = go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    if (d == 0) { mf.sharedMesh = lib.GrassCube; mr.sharedMaterials = new[] { lib.Dirt, lib.Grass }; }
                    else { mf.sharedMesh = lib.Cube; mr.sharedMaterial = d == 1 ? lib.Dirt : lib.Rock; }
                }
            }
        }

        // --------------------------------------------------------------- lighting

        static void BuildLighting(Transform map, MapLibrary lib)
        {
            var lighting = Group(map, "Lighting");

            var sunGo = new GameObject("Directional Light");
            sunGo.transform.SetParent(lighting, false);
            sunGo.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.92f, 0.80f);   // warm
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;

            var volumeGo = new GameObject("Global Volume");
            volumeGo.transform.SetParent(lighting, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");

            if (lib.Skybox != null) RenderSettings.skybox = lib.Skybox;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            DynamicGI.UpdateEnvironment();
        }

        static void BuildCamera()
        {
            var go = new GameObject(CameraName) { tag = "MainCamera" };
            go.transform.position = new Vector3(0f, 9f, -46f);
            go.transform.LookAt(new Vector3(0f, 4f, 0f));
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 300f;
            go.AddComponent<AudioListener>();
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }

        // ---------------------------------------------------------------- helpers

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static GameObject Place(GameObject prefab, Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(position, rotation);
            return go;
        }
    }
}
