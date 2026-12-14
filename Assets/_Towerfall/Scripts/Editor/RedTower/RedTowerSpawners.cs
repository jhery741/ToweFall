using System.Collections.Generic;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// The 28 spawn platforms of the red tower (4 per floor + 4 on the roof terrace), placed in the
    /// RedTower_Lab scene under their own scene root "RedTower_Spawners" - NOT under the
    /// Towerfall_Map/Red_Island hierarchy that the structure scanner reads, so they are never graph
    /// nodes or anchors.
    ///
    /// Layout (local tower coordinates), symmetric about both room axes: centre 1.5 from the inner
    /// face of the side walls and 8.5 from the inner face of the front/back walls on every level,
    /// clear of stairs (and their approach), slab holes, columns, doors, ladders and torches.
    /// </summary>
    public static class RedTowerSpawners
    {
        public const string RootName = "RedTower_Spawners";
        public const int Levels = 7;              // floors 1..6 + roof terrace (7)
        public static readonly Vector3 PlatformSize = new(2.4f, 0.4f, 2.4f);
        public const float Mass = 80f;            // tuned in SpawnerPhysicsPlayTests (sweep)

        static readonly Vector2[] LowerCorners = { new(2.5f, 9.5f), new(37.5f, 9.5f), new(2.5f, 30.5f), new(37.5f, 30.5f) };
        static readonly Vector2[] UpperCorners = { new(-0.5f, 6.5f), new(40.5f, 6.5f), new(-0.5f, 33.5f), new(40.5f, 33.5f) };

        /// <summary>Walking surface of a level: floor top for floors 1..6, roof slab top for the terrace.</summary>
        public static float Surface(int level) =>
            level <= RedTowerLayout.Floors ? RedTowerLayout.FloorTop(level) : RedTowerLayout.RoofSlabBottom + RedTowerLayout.SlabThickness;

        /// <summary>Platform centre (local tower coordinates) for a level and corner (0..3).</summary>
        public static Vector3 LocalCenter(int level, int corner) => LocalCenter(RedTowerLayout.Specs.Original, level, corner);

        /// <summary>
        /// Platform centre for a tower spec: same distances to the walls as the original (the corners on
        /// the far side move with the narrower width); floors 5-6 front-left can be moved back (spec).
        /// </summary>
        public static Vector3 LocalCenter(RedTowerLayout.Spec spec, int level, int corner)
        {
            var c = (level <= 4 ? LowerCorners : UpperCorners)[corner];
            float x = c.x > 20f ? c.x + 2 * (spec.CenterX - 20) : c.x;
            float z = level is 5 or 6 && corner == 0 ? spec.SpawnerFrontLeftUpperZ : c.y;
            return new Vector3(x, Surface(level) + PlatformSize.y * 0.5f + 0.002f, z);
        }

        public static string LevelName(int level) => level <= RedTowerLayout.Floors ? $"Floor_{level}" : "Terrace";

        /// <summary>Red tower lab (original behaviour): red platforms under "RedTower_Spawners".</summary>
        public static RespawnService Build(GameObject prefab, Team team, ExplosionSystem explosions, DestructionAuthority authority) =>
            Build(prefab, TowerPlacement.For(team), explosions, authority, RootName);

        /// <summary>
        /// One team's platforms under their own scene root, with their own registry, physics and respawn
        /// service (players of that team face their tower centre) - teams never share a registry.
        /// </summary>
        public static RespawnService Build(GameObject prefab, TowerPlacement placement, ExplosionSystem explosions,
                                           DestructionAuthority authority, string rootName)
        {
            var team = placement.Team;
            var root = new GameObject(rootName);
            var registry = root.AddComponent<SpawnRegistry>();
            var physics = root.AddComponent<SpawnPlatformPhysics>();
            Set(physics, "explosions", explosions);
            Set(physics, "authority", authority);
            Set(physics, "registry", registry);
            var respawn = root.AddComponent<RespawnService>();
            Set(respawn, "registry", registry);
            var so = new SerializedObject(respawn);
            so.FindProperty("facePoint").vector3Value = placement.ToWorld(new Vector3(placement.LocalCenterX, 0f, 20f));   // tower centre
            so.ApplyModifiedPropertiesWithoutUndo();

            for (int level = 1; level <= Levels; level++)
            {
                var group = new GameObject(LevelName(level)).transform;
                group.SetParent(root.transform, false);
                for (int corner = 0; corner < 4; corner++)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                    go.name = $"Spawner_{team}_{(level <= RedTowerLayout.Floors ? "F" + level : "T")}_{corner}";
                    go.transform.SetPositionAndRotation(placement.ToWorld(LocalCenter(placement.Spec, level, corner)), placement.Rotation(0f));
                    var sp = go.GetComponent<SpawnPlatform>();
                    sp.Configure(team, level, corner);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(sp);
                }
            }
            return respawn;
        }

        /// <summary>Gives the lab player its team and connects it to the respawn service.</summary>
        public static void ConnectPlayer(Towerfall.Player.PrototypePlayerController player, Team team, RespawnService respawn)
        {
            var member = player.GetComponent<TeamMember>();
            if (member == null) member = player.gameObject.AddComponent<TeamMember>();
            var so = new SerializedObject(member);
            so.FindProperty("team").enumValueIndex = (int)team;
            so.ApplyModifiedPropertiesWithoutUndo();
            Set(player, "respawnService", respawn);
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Spawner prefab: dark basalt base, bronze rim, flush team-coloured crystal inlay. One box
        /// collider (2.4 x 0.4 x 2.4), Rigidbody (interpolated, continuous collision), Generator
        /// layer, shared physics material. Same physics and geometry for every team.
        /// </summary>
        public static GameObject Prefab(string dir, Mesh cube, Material basalt, Material bronze, Material plate, Material core,
                                        Team team, int generatorLayer, string physicsMaterialPath, string namePrefix = "RT_")
        {
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(physicsMaterialPath);
            if (pm == null) { pm = new PhysicsMaterial("PM_Spawner"); AssetDatabase.CreateAsset(pm, physicsMaterialPath); }
            pm.staticFriction = 0.6f;
            pm.dynamicFriction = 0.45f;
            pm.bounciness = 0.05f;
            pm.frictionCombine = PhysicsMaterialCombine.Average;
            pm.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(pm);

            var root = new GameObject($"{namePrefix}Spawner_{team}") { layer = generatorLayer };
            var box = root.AddComponent<BoxCollider>();
            box.size = PlatformSize;
            box.sharedMaterial = pm;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = Mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            root.AddComponent<SpawnPlatform>();

            void Part(string name, Material m, Vector3 pos, Vector3 scale, float yaw = 0f, bool shadows = true)
            {
                var p = new GameObject(name) { layer = generatorLayer };
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos;
                p.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                p.transform.localScale = scale;
                p.AddComponent<MeshFilter>().sharedMesh = cube;
                var r = p.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Part("Base", basalt, new Vector3(0f, -0.03f, 0f), new Vector3(2.4f, 0.34f, 2.4f));
            Part("Plate", plate, new Vector3(0f, 0.16f, 0f), new Vector3(2.08f, 0.04f, 2.08f));
            Part("Rim_N", bronze, new Vector3(0f, 0.16f, 1.12f), new Vector3(2.4f, 0.08f, 0.16f));
            Part("Rim_S", bronze, new Vector3(0f, 0.16f, -1.12f), new Vector3(2.4f, 0.08f, 0.16f));
            Part("Rim_E", bronze, new Vector3(1.12f, 0.16f, 0f), new Vector3(0.16f, 0.08f, 2.08f));
            Part("Rim_W", bronze, new Vector3(-1.12f, 0.16f, 0f), new Vector3(0.16f, 0.08f, 2.08f));
            Part("Core", core, new Vector3(0f, 0.175f, 0f), new Vector3(0.95f, 0.05f, 0.95f), 45f, false);
            Part("Core_Ring", bronze, new Vector3(0f, 0.17f, 0f), new Vector3(1.25f, 0.04f, 1.25f), 45f);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{dir}/{namePrefix}Spawner_{team}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
