using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Diagnostics;
using Towerfall.Player;
using Towerfall.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Towerfall.EditorTools.Prototype
{
    /// <summary>
    /// Towerfall > Create Destruction Test Scene: copies Towerfall_Map.unity into
    /// Destruction_Prototype.unity and adds the destruction systems, a provisional
    /// first-person player with a bazooka and the debug HUD. The original map scene is
    /// never modified.
    /// </summary>
    public static class DestructionTestSceneBuilder
    {
        const string MapScene = "Assets/_Towerfall/Scenes/Towerfall_Map.unity";
        const string TestScene = "Assets/_Towerfall/Scenes/Destruction_Prototype.unity";
        const string DataFolder = "Assets/_Towerfall/Data/Destruction";
        const string TablePath = DataFolder + "/BlockMaterials.asset";
        const string CubeMesh = "Assets/_Towerfall/Art/Meshes/Block_Cube.asset";
        const string CrystalMesh = "Assets/_Towerfall/Art/Meshes/Crystal_Octahedron.asset";
        const string FlameMat = "Assets/_Towerfall/Art/Materials/M_Torch_Flame.mat";
        const string DarkMat = "Assets/_Towerfall/Art/Materials/M_Stone_Dark.mat";

        // Red rooftop, between the generator pedestal and the bridge opening, facing the bridge.
        static readonly Vector3 SpawnPosition = new(-12.5f, 13.05f, -3.5f);

        [MenuItem("Towerfall/Create Destruction Test Scene")]
        public static void Create()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MapScene) == null)
            {
                EditorUtility.DisplayDialog("Towerfall", "Towerfall_Map.unity not found. Run Towerfall > Build Map first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScene) != null)
            {
                if (!EditorUtility.DisplayDialog("Towerfall", "Destruction_Prototype.unity already exists. Recreate it from the current map?", "Recreate", "Cancel"))
                    return;
                AssetDatabase.DeleteAsset(TestScene);
            }
            if (!AssetDatabase.CopyAsset(MapScene, TestScene))
            {
                Debug.LogError("[Towerfall] Could not copy the map scene.");
                return;
            }

            var scene = EditorSceneManager.OpenScene(TestScene, OpenSceneMode.Single);

            // The map's overview camera is replaced by the player's camera.
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == "Main Camera") root.SetActive(false);

            AddPrototypeRig(SpawnPosition, Quaternion.Euler(0f, 90f, 0f));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, TestScene);
            Debug.Log($"[Towerfall] Created {TestScene}. Press Play to test destruction.");
        }

        /// <summary>
        /// Adds the destruction systems (authority, view, debris, explosions, projectiles, HUD) and the
        /// provisional first-person player with its bazooka to the active scene. Shared by the
        /// destruction prototype and the red tower lab.
        /// </summary>
        public static void AddPrototypeRig(Vector3 spawnPosition, Quaternion spawnRotation)
        {
            var table = EnsureMaterialTable();
            var cube = AssetDatabase.LoadAssetAtPath<Mesh>(CubeMesh);
            var crystal = AssetDatabase.LoadAssetAtPath<Mesh>(CrystalMesh);
            var flame = AssetDatabase.LoadAssetAtPath<Material>(FlameMat);
            var dark = AssetDatabase.LoadAssetAtPath<Material>(DarkMat);

            // ---- systems
            var systems = new GameObject("Destruction_Systems");
            var authority = systems.AddComponent<DestructionAuthority>();
            var view = systems.AddComponent<StructureView>();
            var debris = new GameObject("DebrisPool").AddComponent<DebrisPool>();
            debris.transform.SetParent(systems.transform, false);
            var fx = new GameObject("ExplosionFx").AddComponent<ExplosionFx>();
            fx.transform.SetParent(systems.transform, false);
            var explosions = systems.AddComponent<ExplosionSystem>();
            var projectiles = new GameObject("ProjectilePool").AddComponent<ProjectilePool>();
            projectiles.transform.SetParent(systems.transform, false);
            var hud = systems.AddComponent<DestructionDebugHUD>();

            Set(authority, "materials", table);
            Set(authority, "view", view);
            Set(view, "debris", debris);
            Set(debris, "mesh", cube);
            Set(fx, "mesh", crystal);
            Set(fx, "material", flame);
            Set(explosions, "authority", authority);
            Set(explosions, "fx", fx);
            Set(projectiles, "explosions", explosions);
            Set(projectiles, "mesh", cube);
            Set(projectiles, "material", flame);
            Set(hud, "authority", authority);
            Set(hud, "view", view);
            Set(hud, "debris", debris);
            Set(hud, "projectiles", projectiles);

            // ---- player
            int playerLayer = LayerMask.NameToLayer("Player");
            var player = new GameObject("Prototype_Player") { layer = playerLayer };
            player.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.55f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.05f;

            var pivot = new GameObject("CameraPivot") { layer = playerLayer };
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            var camGo = new GameObject("PlayerCamera") { layer = playerLayer, tag = "MainCamera" };
            camGo.transform.SetParent(pivot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 75f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            camGo.AddComponent<AudioListener>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            // Simple view model: a tube on the right of the screen + muzzle.
            var model = new GameObject("Bazooka_Model") { layer = playerLayer };
            model.transform.SetParent(camGo.transform, false);
            model.transform.localPosition = new Vector3(0.28f, -0.25f, 0.55f);
            model.transform.localScale = new Vector3(0.14f, 0.14f, 0.8f);
            model.AddComponent<MeshFilter>().sharedMesh = cube;
            var mr = model.AddComponent<MeshRenderer>();
            mr.sharedMaterial = dark;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var muzzle = new GameObject("Muzzle") { layer = playerLayer };
            muzzle.transform.SetParent(camGo.transform, false);
            muzzle.transform.localPosition = new Vector3(0.28f, -0.22f, 1.0f);

            var controller = player.AddComponent<PrototypePlayerController>();
            Set(controller, "cameraPivot", pivot.transform);
            var bazooka = player.AddComponent<Bazooka>();
            Set(bazooka, "aimCamera", cam);
            Set(bazooka, "muzzle", muzzle.transform);
            Set(bazooka, "projectiles", projectiles);
        }

        public static BlockMaterialTable EnsureMaterialTable()
        {
            var table = AssetDatabase.LoadAssetAtPath<BlockMaterialTable>(TablePath);
            if (table != null) return table;
            if (!AssetDatabase.IsValidFolder("Assets/_Towerfall/Data")) AssetDatabase.CreateFolder("Assets/_Towerfall", "Data");
            if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/_Towerfall/Data", "Destruction");
            table = ScriptableObject.CreateInstance<BlockMaterialTable>();
            table.ResetToDefaults();
            AssetDatabase.CreateAsset(table, TablePath);
            AssetDatabase.SaveAssets();
            return table;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[Towerfall] {target.GetType().Name}.{field} not found.");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
