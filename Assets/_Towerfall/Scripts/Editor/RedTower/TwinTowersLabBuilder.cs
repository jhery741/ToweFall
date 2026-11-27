using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.EditorTools.MapBuilder;
using Team = Towerfall.Gameplay.Team;
using Towerfall.EditorTools.Prototype;
using Towerfall.Gameplay;
using Towerfall.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Towerfall > Build Twin Towers Lab: the red tower (exactly as in RedTower_Lab, same position)
    /// and the blue tower (same layout, rotated 180 degrees, centre (0, 0, -90)) facing each other,
    /// main facades 50 units apart, joined at floor 6 by the central bridge (TwinBridgeBuilder). One destruction system for both islands; one set of
    /// spawn platforms, registry, physics and respawn service per team. RedTower_Lab.unity and
    /// Towerfall_Map.unity are never opened or modified.
    /// </summary>
    public static class TwinTowersLabBuilder
    {
        public const string ScenePath = TowerfallMapAssets.SceneDir + "/TwinTowers_Lab.unity";
        public const string RedSpawnersRoot = "Red_Spawners";
        public const string BlueSpawnersRoot = "Blue_Spawners";

        [MenuItem("Towerfall/Build Twin Towers Lab")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = Build();
            EditorUtility.DisplayDialog("Towerfall", ok ? "Twin towers lab built and verified (see Logs/TwinTowersReport.txt)."
                                                         : "Twin towers lab built with verification failures (see Logs/TwinTowersReport.txt).", "OK");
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
                EditorUtility.DisplayProgressBar("Towerfall", "Twin towers: assets...", 0f);
                var redPrefabs = RedTowerAssets.EnsureAll(blockLayer, generatorLayer, RedTowerAssets.Red);
                var bluePrefabs = RedTowerAssets.EnsureAll(blockLayer, generatorLayer, RedTowerAssets.Blue);

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var map = new GameObject(StructureSceneScanner.MapRootName).transform;
                // Floor 6 of both towers prepared for the central bridge (door, bearing floor, no front balcony).
                RedTowerLabBuilder.BuildTower(map, redPrefabs, TowerPlacement.Red, bridgeEnds: true);
                RedTowerLabBuilder.BuildTower(map, bluePrefabs, TowerPlacement.Blue, bridgeEnds: true);

                RedTowerLabBuilder.BuildLighting(map);
                // Side view of both towers and the gap between them.
                RedTowerLabBuilder.BuildOverviewCamera(new Vector3(-120f, 42f, -45f), new Vector3(0f, 20f, -45f));

                // Red player inside the red entrance (as in RedTower_Lab).
                var spawn = TowerPlacement.Red.ToWorld(new Vector3(20f, RedTowerLayout.FloorTop(1) + 0.05f, 5f));
                DestructionTestSceneBuilder.AddPrototypeRig(spawn, TowerPlacement.Red.Rotation(0f));

                var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
                var authority = Object.FindAnyObjectByType<DestructionAuthority>();
                var redRespawn = RedTowerSpawners.Build(redPrefabs["Spawner"], TowerPlacement.Red, explosions, authority, RedSpawnersRoot);
                RedTowerSpawners.Build(bluePrefabs["Spawner"], TowerPlacement.Blue, explosions, authority, BlueSpawnersRoot);
                RedTowerSpawners.ConnectPlayer(Object.FindAnyObjectByType<PrototypePlayerController>(), Team.Red, redRespawn);
                TwinBridgeBuilder.Build(authority);
                RedTowerLabBuilder.EnsureMaterialEntries(DestructionTestSceneBuilder.EnsureMaterialTable());

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return TwinTowersVerifier.Run();
        }
    }
}
