using System.Collections.Generic;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.EditorTools.MapBuilder;
using Towerfall.EditorTools.Prototype;
using Towerfall.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Team = Towerfall.Gameplay.Team;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Towerfall > Build Twin Towers Definitivo: the definitive towers (RedTowerLayout.Specs.Definitive:
    /// width -20 %, same depth and heights, 4 x 2 slabs, toy plastic brick TT_ assets, original islands)
    /// facing each other with 100 units of free space between the floor-5/6 facades (centres (0, 0, 0) and
    /// (0, 0, -146)), joined at floor 6 by the 10-wide indestructible plastic bridge with a reserved
    /// 10 x 10 square in its middle (PlasticBridgeBuilder).
    ///
    /// Own scene (TwinTowers_Definitivo.unity) and own assets: TwinTowers_Lab, RedTower_Lab, their
    /// builders and the original RT_ assets are never opened, rebuilt or modified. The lab lighting
    /// profile and dusk sky are COPIED (TT_ copies), so rebuilding the labs never breaks this scene.
    /// </summary>
    public static class TwinTowersDefinitivoBuilder
    {
        public const string ScenePath = TowerfallMapAssets.SceneDir + "/TwinTowers_Definitivo.unity";
        public const string RedSpawnersRoot = "Red_Spawners";
        public const string BlueSpawnersRoot = "Blue_Spawners";
        /// <summary>Visible width of the central bridge, side to side.</summary>
        public const float BridgeWidth = PlasticBridgeBuilder.Width;
        /// <summary>Free space between the facing floor-5/6 facades.</summary>
        public const float FacadeGap = 100f;
        public const string VolumePath = RedTowerAssets.TTDataDir + "/TT_Volume.asset";
        public const string SkyPath = RedTowerAssets.TTMatDir + "/M_TT_Sky_Dusk.mat";

        public static TowerPlacement Red => TowerPlacement.RedDefinitive;
        public static TowerPlacement Blue => TowerPlacement.BlueDefinitive;
        public static RedTowerLayout.Spec Spec => RedTowerLayout.Specs.Definitive;

        [MenuItem("Towerfall/Build Twin Towers Definitivo")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = Build();
            EditorUtility.DisplayDialog("Towerfall", ok ? "Twin towers (definitivo) built and verified (see Logs/TwinTowersDefinitivoReport.txt)."
                                                         : "Built with verification failures (see Logs/TwinTowersDefinitivoReport.txt).", "OK");
        }

        /// <summary>Non-interactive build. Returns the verifier result.</summary>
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
                EditorUtility.DisplayProgressBar("Towerfall", "Twin towers (definitivo): assets...", 0f);
                var redPrefabs = RedTowerAssets.EnsureAllDefinitive(blockLayer, generatorLayer, RedTowerAssets.Red);
                var bluePrefabs = RedTowerAssets.EnsureAllDefinitive(blockLayer, generatorLayer, RedTowerAssets.Blue);

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var map = new GameObject(StructureSceneScanner.MapRootName).transform;
                BuildTower(map, redPrefabs, Red);
                BuildTower(map, bluePrefabs, Blue);

                BuildLighting(map);
                float midZ = (Red.Center.z + Blue.Center.z) * 0.5f;
                RedTowerLabBuilder.BuildOverviewCamera(new Vector3(-170f, 55f, midZ), new Vector3(0f, 20f, midZ));

                // Red player inside the red entrance (same place as in the labs, on the tower axis).
                var spawn = Red.ToWorld(new Vector3(Red.LocalCenterX, RedTowerLayout.FloorTop(1) + 0.05f, 5f));
                DestructionTestSceneBuilder.AddPrototypeRig(spawn, Red.Rotation(0f));

                var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
                var authority = Object.FindAnyObjectByType<DestructionAuthority>();
                var redRespawn = RedTowerSpawners.Build(redPrefabs["Spawner"], Red, explosions, authority, RedSpawnersRoot);
                RedTowerSpawners.Build(bluePrefabs["Spawner"], Blue, explosions, authority, BlueSpawnersRoot);
                var player = Object.FindAnyObjectByType<PrototypePlayerController>();
                RedTowerSpawners.ConnectPlayer(player, Team.Red, redRespawn);
                AddPlayerVisual(player);
                PlasticBridgeBuilder.Build(authority, Red, Blue);
                RedTowerLabBuilder.EnsureMaterialEntries(DestructionTestSceneBuilder.EnsureMaterialTable());

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return TwinTowersDefinitivoVerifier.Run();
        }

        public const string PlayerVisualPrefab = "Assets/_Towerfall/Prefabs/Player/PF_PlayerVisual.prefab";

        /// <summary>
        /// The visual character of the player, exactly as in TwinTowers_Lab: PF_PlayerVisual (knight model +
        /// Animator AC_PlayerVisual, PlayerVisualDriver, BazookaHoldPose, VisualMuzzleSync, PlayerCrosshair,
        /// PlayerCameraMode, FirstPersonBodyHider, PlayerWeaponLoadout) as a child of Prototype_Player at local
        /// zero, with the same 9 scene references as the lab's prefab instance (camera pivot, player camera,
        /// provisional model, muzzle, player, bazooka). Nothing else of the prefab is overridden.
        /// </summary>
        static void AddPlayerVisual(PrototypePlayerController player)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerVisualPrefab)
                         ?? throw new System.InvalidOperationException($"Missing {PlayerVisualPrefab}");
            var pivot = player.transform.Find("CameraPivot");
            var cam = pivot.GetComponentInChildren<Camera>(true);
            var provisional = cam.transform.Find("Bazooka_Model").GetComponent<MeshRenderer>();
            var muzzle = cam.transform.Find("Muzzle");
            var bazooka = player.GetComponent<Towerfall.Weapons.Bazooka>();

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player.transform);
            visual.name = "PF_PlayerVisual";
            visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            visual.transform.localScale = Vector3.one;
            visual.transform.SetSiblingIndex(pivot.GetSiblingIndex() + 1);

            void Set(System.Type type, params (string field, Object value)[] refs)
            {
                var c = visual.GetComponent(type);
                var so = new SerializedObject(c);
                foreach (var (field, value) in refs)
                {
                    var prop = so.FindProperty(field) ?? throw new System.InvalidOperationException($"{type.Name}.{field} not found");
                    prop.objectReferenceValue = value;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
            Set(typeof(Towerfall.Player.PlayerCameraMode), ("cameraPivot", pivot), ("playerCamera", cam), ("provisionalModel", provisional));
            Set(typeof(Towerfall.Player.Visual.PlayerCrosshair), ("aimCamera", cam));
            Set(typeof(Towerfall.Player.Visual.FirstPersonBodyHider), ("firstPersonCamera", cam));
            Set(typeof(Towerfall.Player.Visual.PlayerVisualDriver), ("player", player), ("bazooka", bazooka), ("cameraPivot", pivot));
            Set(typeof(Towerfall.Player.Visual.VisualMuzzleSync), ("muzzle", muzzle));
        }

        /// <summary>Places one definitive tower (island + tower) under "{Prefix}_Island" (same hierarchy as the labs).</summary>
        static void BuildTower(Transform map, Dictionary<string, GameObject> prefabs, TowerPlacement placement)
        {
            string t = placement.Prefix;
            var island = Group(map, $"{t}_Island");
            var groups = new Dictionary<string, Transform>();
            Ensure(groups, island, $"{t}_Terrain");
            for (int f = 1; f <= RedTowerLayout.Floors; f++)
                foreach (var sub in f >= 5
                             ? new[] { "Floor", "Walls", "Columns", "Windows", "Balconies", "Stairs", "Trim", "Decor" }
                             : new[] { "Floor", "Walls", "Columns", "Stairs", "Trim", "Decor" })
                    Ensure(groups, island, $"{t}_Tower/Floor_{f}/{sub}");
            foreach (var sub in new[] { "Slab", "Parapet", "Turrets", "Pyramid" })
                Ensure(groups, island, $"{t}_Tower/Roof/{sub}");
            Ensure(groups, island, $"{t}_Tower/Flag");

            var layout = RedTowerLayout.Build(placement.Spec, placement.Team, bridgeEnds: true);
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
            go.transform.localPosition = new Vector3(0f, 0.25f, -0.3f);   // in front of the flame
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.range = piece.LightRange;
            light.intensity = piece.LightIntensity;
            light.color = new Color(1f, 0.72f, 0.4f);
        }

        /// <summary>
        /// Same dusk lighting as the labs, using TT_ copies of the lab profile and sky; the fog starts and
        /// ends further away so the other tower (about 150 units away) stays readable.
        /// </summary>
        static void BuildLighting(Transform map)
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath) == null)
                AssetDatabase.CopyAsset(RedTowerLabBuilder.LabVolumePath, VolumePath);
            if (AssetDatabase.LoadAssetAtPath<Material>(SkyPath) == null)
                AssetDatabase.CopyAsset(RedTowerLabBuilder.DuskSkyPath, SkyPath);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);

            var lighting = Group(map, "Lighting");
            var sunGo = new GameObject("Directional Light");
            sunGo.transform.SetParent(lighting, false);
            sunGo.transform.rotation = Quaternion.Euler(24f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.74f, 0.62f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;

            var volumeGo = new GameObject("Global Volume");
            volumeGo.transform.SetParent(lighting, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.50f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.64f, 0.45f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.23f, 0.27f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.36f, 0.22f, 0.48f);
            RenderSettings.fogStartDistance = 170f;
            RenderSettings.fogEndDistance = 430f;
            DynamicGI.UpdateEnvironment();
        }
    }
}
