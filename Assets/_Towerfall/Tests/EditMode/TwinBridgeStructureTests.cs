using System.Linq;
using NUnit.Framework;
using Towerfall.Bridge;
using Towerfall.Destruction;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>
    /// Central bridge of TwinTowers_Lab: geometry, independence from the structural graph and the
    /// support rule (footprint on intact AND connected structure), checked on the graph alone.
    /// </summary>
    public class TwinBridgeStructureTests
    {
        const string Lab = "Assets/_Towerfall/Scenes/TwinTowers_Lab.unity";
        const float Eps = 0.02f;

        Scene scene;
        bool openedByTest;
        StructureScan scan;
        TowerBridge bridge;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(Lab);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(Lab, OpenSceneMode.Additive);
            var map = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);
            scan = StructureSceneScanner.Scan(map, BlockMaterialTable.CreateDefault());
            bridge = scene.GetRootGameObjects().First(g => g.name == "Twin_Bridge").GetComponent<TowerBridge>();
            TowerBridge.FindSupports(scan, bridge.Red);
            TowerBridge.FindSupports(scan, bridge.Blue);
        }

        [TearDown]
        public void TearDown()
        {
            if (openedByTest && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        static bool Under(PieceRecord p, string g)
        {
            for (var t = p.Transform; t != null; t = t.parent) if (t.name == g) return true;
            return false;
        }

        int[] Nodes(System.Func<PieceRecord, bool> f) => Enumerable.Range(0, scan.Pieces.Length).Where(i => f(scan.Pieces[i])).ToArray();

        float Fraction(TowerBridge.End e) => TowerBridge.SupportedFraction(scan.Graph, e, scan.Graph.ComputeSupportFull());

        // ------------------------------------------------------------------------- geometry

        [Test]
        public void Bridge_IsOneIndestructibleBody_OutsideTheGraph()
        {
            Assert.IsFalse(scan.Pieces.Any(p => p.Transform.IsChildOf(bridge.transform)), "never a graph node");
            Assert.IsFalse(bridge.transform.IsChildOf(scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName).transform));
            var bodies = bridge.GetComponentsInChildren<Rigidbody>(true);
            Assert.AreEqual(1, bodies.Length, "one physical piece");
            Assert.IsTrue(bodies[0].isKinematic);
            int env = LayerMask.NameToLayer("Environment");
            Assert.IsTrue(bridge.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == env), "Environment layer: explosions never damage it");
            Assert.AreEqual(3, bridge.GetComponentsInChildren<BoxCollider>(true).Length, "span + two ends, one body");
        }

        [Test]
        public void Bridge_ReferencesExactlyTheTwoIslandTerrains()
        {
            var map = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName).transform;
            var names = bridge.Islands.Select(t => t.parent.name + "/" + t.name).OrderBy(n => n).ToArray();
            CollectionAssert.AreEqual(new[] { "Blue_Island/Blue_Terrain", "Red_Island/Red_Terrain" }, names);
            Assert.IsTrue(bridge.Islands.All(t => t.IsChildOf(map) && t.GetComponentsInChildren<Collider>(true).Length > 0));
            Assert.IsFalse(bridge.Islands.Any(t => t.GetComponentsInChildren<Transform>(true).Any(c => c.name.EndsWith("_Tower"))), "never the towers");
        }

        [Test]
        public void Bridge_TopIsFlushWithFloor6_EndsEnterThreeUnits_NoIntersection()
        {
            var cols = bridge.GetComponentsInChildren<BoxCollider>(true).Select(c => new Bounds(c.transform.TransformPoint(c.center), c.size)).ToArray();
            foreach (var b in cols) Assert.AreEqual(24f, b.max.y, Eps, "top at the floor-6 surface: no step");
            var vis = bridge.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            Assert.AreEqual(24f, vis.max.y, Eps);
            Assert.AreEqual(6f, vis.size.x, Eps, "as wide as the doorway");
            Assert.AreEqual(-19f, vis.max.z, Eps, "3 units into the red room (inner face -22)");
            Assert.AreEqual(-71f, vis.min.z, Eps, "3 units into the blue room (inner face -68)");
            // The colliders stay inside the slab, a hair away from the jambs and the next floor tiles.
            var all = cols[0]; foreach (var b in cols) all.Encapsulate(b);
            Assert.Greater(all.min.x, vis.min.x); Assert.Less(all.max.x, vis.max.x);
            Assert.Less(all.max.z, vis.max.z); Assert.Greater(all.min.z, vis.min.z);
            Assert.LessOrEqual(vis.size.x - all.size.x, 0.1f + 1e-4f, "clearance of a few centimetres only");
            foreach (var p in scan.Pieces.Where(p => !p.Leaf))
                foreach (var b in cols)
                {
                    bool hit = b.min.x < p.Bounds.max.x - Eps && b.max.x > p.Bounds.min.x + Eps && b.min.y < p.Bounds.max.y - Eps &&
                               b.max.y > p.Bounds.min.y + Eps && b.min.z < p.Bounds.max.z - Eps && b.max.z > p.Bounds.min.z + Eps;
                    Assert.IsFalse(hit, $"bridge intersects {p.Name}");
                }
        }

        [Test]
        public void BothEnds_RestEntirelyOnConnectedStructuralFloor()
        {
            Assert.Greater(bridge.Red.Supports.Count, 0);
            Assert.Greater(bridge.Blue.Supports.Count, 0);
            Assert.AreEqual(1f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(1f, Fraction(bridge.Blue), 1e-3f);
            // The supports are floor: the bearing floor and the top of the floor-5 facade wall, all in their tower.
            Assert.IsTrue(bridge.Red.Supports.All(s => scan.Pieces[s.node].Region == StructureRegion.RedIsland));
            Assert.IsTrue(bridge.Red.Supports.Any(s => scan.Pieces[s.node].Name.Contains("bearing")));
        }

        // ----------------------------------------------------------------- support rule

        [Test]
        public void SidePiecesDestroyed_FloorRemains_EndStillSupported()
        {
            // Walls beside the door, the lintel above it and the cornice next to it (red side).
            var side = Nodes(p => !p.Leaf && p.Region == StructureRegion.RedIsland && p.Bounds.min.y >= 23.5f - Eps && p.Bounds.max.y <= 29f + Eps &&
                                  p.Bounds.max.z <= -21.9f && p.Bounds.min.z >= -24.1f && Mathf.Abs(p.Bounds.center.x) < 7f &&
                                  !bridge.Red.Supports.Any(s => s.node == IndexOf(p)));
            Assert.Greater(side.Length, 5);
            foreach (int i in side) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            Assert.AreEqual(1f, Fraction(bridge.Red), 1e-3f, "side supports are not part of the bearing floor");
        }

        int IndexOf(PieceRecord p) => System.Array.IndexOf(scan.Pieces, p);

        [Test]
        public void PartOfTheFloorLeft_EndStillSupported()
        {
            // Destroy one of the three bearing columns (x -3..-1): 2/3 of the footprint remains.
            var part = bridge.Red.Supports.Where(s => scan.Pieces[s.node].Bounds.max.x <= -1f + Eps).Select(s => s.node).ToArray();
            Assert.Greater(part.Length, 0);
            foreach (int i in part) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            float f = Fraction(bridge.Red);
            Assert.AreEqual(2f / 3f, f, 0.02f);
            Assert.GreaterOrEqual(f, bridge.MinSupportedFraction, "enough structural floor under part of the end");
        }

        [Test]
        public void FloorOfOneEndDestroyed_ThatEndUnsupported_OtherIntact()
        {
            foreach (var s in bridge.Red.Supports) scan.Graph.Destroy(s.node);
            scan.Graph.Resolve();
            Assert.AreEqual(0f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(1f, Fraction(bridge.Blue), 1e-3f);
        }

        [Test]
        public void DetachedFloor_StillExists_ButIsNotASupport()
        {
            // Cut the red floor-4 walls and columns: floors 5-6 (with the bearing floor) detach as one section.
            var cut = Nodes(p => !p.Leaf && Under(p, "Red_Tower") && Under(p, "Floor_4") &&
                                 (p.Transform.parent.name == "Walls" || p.Transform.parent.name == "Columns"));
            foreach (int i in cut) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            Assert.IsTrue(bridge.Red.Supports.All(s => scan.Graph.State(s.node) == NodeState.Detached), "the bearing pieces still exist, detached");
            var connected = scan.Graph.ComputeSupportFull();
            Assert.IsTrue(bridge.Red.Supports.All(s => !connected[s.node]), "not connected to the red anchors");
            Assert.AreEqual(0f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(1f, Fraction(bridge.Blue), 1e-3f);
        }

        [Test]
        public void BothFloorsDestroyed_NoEndSupported()
        {
            foreach (var s in bridge.Red.Supports.Concat(bridge.Blue.Supports)) scan.Graph.Destroy(s.node);
            scan.Graph.Resolve();
            Assert.AreEqual(0f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(0f, Fraction(bridge.Blue), 1e-3f);
        }
    }
}
