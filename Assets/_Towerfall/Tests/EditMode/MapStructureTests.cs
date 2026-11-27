using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Towerfall.Destruction;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>Structural graph of the real generated map (Towerfall_Map.unity, opened additively).</summary>
    public class MapStructureTests
    {
        const string MapScene = "Assets/_Towerfall/Scenes/Towerfall_Map.unity";

        Scene scene;
        bool openedByTest;
        StructureScan scan;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(MapScene);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(MapScene, OpenSceneMode.Additive);
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == StructureSceneScanner.MapRootName);
            Assert.IsNotNull(root, "Towerfall_Map root not found.");
            scan = StructureSceneScanner.Scan(root, BlockMaterialTable.CreateDefault());
        }

        [TearDown]
        public void TearDown()
        {
            if (openedByTest && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        int[] Nodes(System.Func<PieceRecord, bool> predicate) =>
            Enumerable.Range(0, scan.Pieces.Length).Where(i => predicate(scan.Pieces[i])).ToArray();

        static bool Under(PieceRecord p, string group)
        {
            for (var t = p.Transform; t != null; t = t.parent)
                if (t.name == group) return true;
            return false;
        }

        [Test]
        public void Map_ScansCleanly_AndEverythingIsSupportedAtStart()
        {
            CollectionAssert.IsEmpty(scan.Warnings);
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            Assert.GreaterOrEqual(scan.AnchorCount[0], 16);
            Assert.AreEqual(scan.AnchorCount[0], scan.AnchorCount[1], "Both islands must have the same anchor core.");
            Assert.AreEqual(Nodes(p => p.Region == StructureRegion.RedIsland).Length,
                            Nodes(p => p.Region == StructureRegion.BlueIsland).Length);
            TestContext.WriteLine($"{scan.Graph.NodeCount} nodes, anchors {scan.AnchorCount[0]}/{scan.AnchorCount[1]}, built in {scan.BuildMilliseconds:0.0} ms");
        }

        [Test]
        public void SmallHoleInAWall_DetachesNothing()
        {
            // 3 x 3 hole in a free stretch of the red bridge-side wall (local x 11, z 4..6, y 5..7):
            // no stairs, slits, torches or banners rest on it.
            var hole = Nodes(p => Under(p, "Red_Tower") && !p.Leaf && LocalIdIn(p.Name, 11, 11, 5, 7, 4, 6));
            Assert.AreEqual(9, hole.Length);
            foreach (int i in hole) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();

            Assert.AreEqual(0, r.Detached.Count);
            TestContext.WriteLine($"Visited {r.NodesVisited} nodes.");
        }

        int[] FloorTwoFlight() => Nodes(p => Under(p, "Red_Tower") && p.Kind == "StairStep" && p.Name.Contains("_f2_"));

        [Test]
        public void StairFlight_IsHeldByItsEnds_WhenTheWallBehindItIsDestroyed()
        {
            // Every front-wall piece the floor 2 flight leans on (local z 0, x 2..9, y 5..8).
            var flight = FloorTwoFlight();
            Assert.AreEqual(16, flight.Length);
            var wall = Nodes(p => Under(p, "Red_Tower") && !p.Leaf && LocalIdIn(p.Name, 2, 9, 5, 8, 0, 0));
            foreach (int i in wall) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();

            Assert.AreEqual(0, r.Detached.Count, "The flight still rests on the floor 2 slab and the floor 3 landing.");
            Assert.IsTrue(flight.All(scan.Graph.IsIntact));
            TestContext.WriteLine($"{wall.Length} wall pieces destroyed, {scan.StairLinks} stair links in the map.");
        }

        [Test]
        public void StairFlight_FallsAsOneSection_WhenItLosesEverySupport()
        {
            var flight = FloorTwoFlight();
            var flightSet = flight.ToHashSet();
            // Destroy every structural piece touching the flight (wall behind, slab under the first
            // step, landing next to the last one). The steps themselves stay.
            var supports = flight.SelectMany(i => scan.Graph.Neighbors(i).ToArray())
                                 .Where(n => !flightSet.Contains(n) && !scan.Graph.IsLeaf(n))
                                 .Distinct().ToArray();
            Assert.Greater(supports.Length, 0);
            foreach (int i in supports) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();

            Assert.AreEqual(1, r.Detached.Count, "The linked flight must fall as one section, not float.");
            CollectionAssert.AreEquivalent(flight, r.Detached[0]);
            TestContext.WriteLine($"{supports.Length} supports destroyed -> section of {r.Detached[0].Length} steps.");
        }

        [Test]
        public void CuttingTheTowerFromTheIsland_DropsTheTowerButNotTheBridge()
        {
            // Every red tower piece touching the island (bottom below y 0.5): walls + ground slab + entry steps.
            var baseRing = Nodes(p => Under(p, "Red_Tower") && !p.Leaf && p.Bounds.min.y < 0.5f);
            foreach (int i in baseRing) scan.Graph.Destroy(i);

            var watch = Stopwatch.StartNew();
            var r = scan.Graph.Resolve();
            watch.Stop();

            Assert.AreEqual(1, r.Detached.Count, "The tower falls as one section.");
            var fallen = r.Detached[0].ToHashSet();
            var removed = baseRing.ToHashSet();
            var tower = Nodes(p => Under(p, "Red_Tower") || Under(p, "Red_Generator") || Under(p, "Red_Platforms"))
                        .Where(i => !removed.Contains(i) && scan.Graph.State(i) != NodeState.Destroyed).ToArray();
            CollectionAssert.IsSubsetOf(tower, fallen);
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.Bridge).All(scan.Graph.IsIntact), "Bridge stays on the blue tower.");
            Assert.IsTrue(Nodes(p => Under(p, "Red_Terrain") && !p.Leaf).All(scan.Graph.IsIntact), "Island stays.");
            TestContext.WriteLine($"Section of {r.Detached[0].Length} pieces, {r.NodesVisited} nodes visited, {watch.Elapsed.TotalMilliseconds:0.00} ms");
        }

        [Test]
        public void DestroyingTheAnchorCore_DropsTheWholeIslandAndTower()
        {
            var anchors = Nodes(p => p.Anchor && p.Region == StructureRegion.RedIsland);
            foreach (int i in anchors) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();

            var red = Nodes(p => p.Region == StructureRegion.RedIsland && !p.Anchor);
            Assert.IsTrue(red.All(i => scan.Graph.State(i) != NodeState.Intact), "Nothing of the red island stays up.");
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.Bridge).All(scan.Graph.IsIntact), "Bridge stays on the blue tower.");
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.BlueIsland).All(scan.Graph.IsIntact));
            TestContext.WriteLine($"{r.Detached.Count} section(s), {r.Detached.Sum(c => c.Length)} pieces");
        }

        [Test]
        public void CuttingTheBridgeInTheMiddle_DropsNothingElse()
        {
            // Bridge x -10..9: removing the 4 pieces at x = 0 leaves two cantilevers, each on its tower.
            var middle = Nodes(p => p.Region == StructureRegion.Bridge && Mathf.Approximately(p.Bounds.min.x, 0f));
            Assert.AreEqual(4, middle.Length);
            foreach (int i in middle) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();

            Assert.AreEqual(0, r.Detached.Count);
        }

        static bool LocalIdIn(string name, int x0, int x1, int y0, int y1, int z0, int z1)
        {
            var p = name.Split('_');
            if (p.Length < 5 || !int.TryParse(p[^3], out int x) || !int.TryParse(p[^2], out int y) || !int.TryParse(p[^1], out int z))
                return false;
            return x >= x0 && x <= x1 && y >= y0 && y <= y1 && z >= z0 && z <= z1;
        }
    }
}
