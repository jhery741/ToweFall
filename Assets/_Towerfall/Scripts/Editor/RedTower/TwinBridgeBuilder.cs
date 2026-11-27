using Towerfall.Bridge;
using Towerfall.Destruction;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// The central bridge of TwinTowers_Lab: one continuous dark-stone slab between the floor-6 doors
    /// of both towers, its two ends resting on the bearing floors prepared by
    /// RedTowerLayout.Build(team, bridgeEnds: true).
    ///
    /// World geometry (from the tower placements, nothing hard-coded per tower):
    ///   span: x -3..3, y 23..24, between the floor-6 main facades (z -23 red, -67 blue), 1 thick;
    ///   ends: x -3..3, y 23.5..24, 4 long (1 through the wall + 3 inside each room), 0.5 thick;
    ///   top at y 24 = floor 6 surface: no step anywhere.
    /// One Rigidbody (kinematic until a support is lost), three box colliders, Environment layer,
    /// scene root "Twin_Bridge" outside Towerfall_Map: never part of the structural graph, never damaged.
    /// </summary>
    public static class TwinBridgeBuilder
    {
        public const string RootName = "Twin_Bridge";
        const float StoneDensity = 2.6f;
        /// <summary>Gap between the bridge collider and the door jambs (each side) and the floor tile at each tip.</summary>
        public const float SideClearance = 0.05f;

        public static TowerBridge Build(DestructionAuthority authority)
        {
            float top = RedTowerLayout.FloorTop(6);                       // 24
            float endBottom = RedTowerLayout.BridgeBearingTop;            // 23.5
            float spanBottom = top - 1f;                                  // 23
            // Footprints of the two ends and the facade planes, from the tower placements.
            Bounds Footprint(TowerPlacement t)
            {
                var a = t.ToWorld(new Vector3(RedTowerLayout.BridgeX0, endBottom, RedTowerLayout.BridgeZ0));
                var b = t.ToWorld(new Vector3(RedTowerLayout.BridgeX1, top, RedTowerLayout.BridgeZ1));
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                return bounds;
            }
            float FacadeZ(TowerPlacement t) => t.ToWorld(new Vector3(20f, 0f, RedTowerLayout.UpperMin)).z;   // outer face of floor 6
            var redEnd = Footprint(TowerPlacement.Red);
            var blueEnd = Footprint(TowerPlacement.Blue);
            float zRed = FacadeZ(TowerPlacement.Red), zBlue = FacadeZ(TowerPlacement.Blue);
            var spanSize = new Vector3(redEnd.size.x, top - spanBottom, Mathf.Abs(zRed - zBlue));
            var spanCentre = new Vector3(redEnd.center.x, (top + spanBottom) * 0.5f, (zRed + zBlue) * 0.5f);
            var endSize = redEnd.size;

            var (mat, spanMesh, endMesh) = RedTowerAssets.EnsureBridgeAssets(spanSize, endSize);
            int layer = LayerMask.NameToLayer("Environment");

            var root = new GameObject(RootName) { layer = layer };
            root.transform.position = spanCentre;
            // tip: direction of the end's tip inside the room (0 for the span), see SideClearance.
            void Part(string name, Mesh mesh, Vector3 worldCentre, Vector3 size, float tip = 0f)
            {
                var go = new GameObject(name) { layer = layer };
                go.transform.SetParent(root.transform, false);
                go.transform.position = worldCentre;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                // The slab looks exactly as wide as the 6-unit doorway, but its collider leaves a small side
                // clearance: faces flush with the door jambs and the floor tiles beside the door would make
                // PhysX wedge the body in place the moment it turns dynamic.
                // Same at the tip of each end, which touches the next floor tile: turning about the hinge,
                // the corners above the pivot first swing a few hundredths towards that tile.
                var col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(size.x - 2f * SideClearance, size.y, size.z - Mathf.Abs(tip) * SideClearance);
                col.center = new Vector3(0f, 0f, -tip * SideClearance * 0.5f);
            }
            Part("Span", spanMesh, spanCentre, spanSize);
            Part("End_Red", endMesh, redEnd.center, endSize, Mathf.Sign(redEnd.center.z - spanCentre.z));
            Part("End_Blue", endMesh, blueEnd.center, endSize, Mathf.Sign(blueEnd.center.z - spanCentre.z));

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = (spanSize.x * spanSize.y * spanSize.z + 2f * endSize.x * endSize.y * endSize.z) * StoneDensity;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var bridge = root.AddComponent<TowerBridge>();
            var so = new SerializedObject(bridge);
            so.FindProperty("authority").objectReferenceValue = authority;
            void SetEnd(string prop, Bounds fp, float facadeZ)
            {
                var e = so.FindProperty(prop);
                e.FindPropertyRelative("FootprintMin").vector3Value = new Vector3(fp.min.x, endBottom, fp.min.z);
                e.FindPropertyRelative("FootprintMax").vector3Value = new Vector3(fp.max.x, endBottom, fp.max.z);
                e.FindPropertyRelative("Pivot").vector3Value = new Vector3(fp.center.x, spanBottom, facadeZ);
            }
            SetEnd("red", redEnd, zRed);
            SetEnd("blue", blueEnd, zBlue);
            // Island terrains (Towerfall_Map/<Team>_Island/<Team>_Terrain): ignored only during free fall.
            var islands = so.FindProperty("islands");
            var map = authority.transform.root.gameObject.scene.GetRootGameObjects();
            var terrains = new System.Collections.Generic.List<Transform>();
            foreach (var sceneRoot in map)
                if (sceneRoot.name == StructureSceneScanner.MapRootName)
                    foreach (Transform group in sceneRoot.transform)
                        foreach (Transform child in group)
                            if (child.name.EndsWith("_Terrain")) terrains.Add(child);
            islands.arraySize = terrains.Count;
            for (int i = 0; i < terrains.Count; i++) islands.GetArrayElementAtIndex(i).objectReferenceValue = terrains[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return bridge;
        }
    }
}
