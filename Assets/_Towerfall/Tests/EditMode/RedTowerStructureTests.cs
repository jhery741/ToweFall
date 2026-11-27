using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Towerfall.Destruction;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>
    /// Red test tower (RedTower_Lab.unity, opened additively): approved dimensions and behaviour of
    /// the new rectangular blocks inside the existing structural graph.
    /// </summary>
    public class RedTowerStructureTests
    {
        const string LabScene = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
        static readonly Vector3 Offset = new(-20f, 0f, -20f);   // local tower -> world
        const float Eps = 0.02f;

        Scene scene;
        bool openedByTest;
        StructureScan scan;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(LabScene);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(LabScene, OpenSceneMode.Additive);
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == StructureSceneScanner.MapRootName);
            Assert.IsNotNull(root, "Towerfall_Map root not found in the lab scene.");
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

        static bool In(PieceRecord p, int floor, string sub) => Under(p, $"Floor_{floor}") && p.Transform.parent.name == sub;

        Bounds Enc(int[] ids)
        {
            var b = scan.Pieces[ids[0]].Bounds;
            foreach (int i in ids) b.Encapsulate(scan.Pieces[i].Bounds);
            return b;
        }

        static bool Near(float a, float b) => Mathf.Abs(a - b) < Eps;

        // ------------------------------------------------------------------ layout

        [Test]
        public void Lab_ScansCleanly_AndEverythingIsSupportedAtStart()
        {
            // The lab only contains the red island: the two "group not found" warnings are expected.
            CollectionAssert.IsEmpty(scan.Warnings.Where(w => !w.StartsWith("Group '")));
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.RedIsland]);
            TestContext.WriteLine($"{scan.Graph.NodeCount} nodes, built in {scan.BuildMilliseconds:0.0} ms");
        }

        [Test]
        public void Blocks_HaveTheApprovedDimensions()
        {
            var walls = Nodes(p => p.Kind is "WallA" or "WallB" or "WallC");
            var floors = Nodes(p => p.Kind is "FloorA" or "FloorB");
            // Floors 1-4: 4 floors x 2 courses x 78 blocks - 4 (entrance) = 620.
            // Floors 5-6: 2 floors x 2 courses x 90 blocks - 48 windows - 2 balcony doors = 310.
            Assert.AreEqual(930, walls.Length, "2 x 2 wall blocks");
            // 4 x 400 + 2 x 529 + 529 (roof) - 10 stair holes x 6 tiles - 2 roof hatches x 2 tiles = 3123.
            Assert.AreEqual(3123, floors.Length, "2 x 2 floor tiles");
            foreach (int i in walls)
            {
                var s = scan.Pieces[i].Bounds.size;
                Assert.IsTrue(Near(s.y, 2f) && ((Near(s.x, 2f) && Near(s.z, 1f)) || (Near(s.x, 1f) && Near(s.z, 2f))),
                              $"{scan.Pieces[i].Name}: {s}");
            }
            foreach (int i in floors)
            {
                var s = scan.Pieces[i].Bounds.size;
                Assert.IsTrue(Near(s.x, 2f) && Near(s.y, 0.5f) && Near(s.z, 2f), $"{scan.Pieces[i].Name}: {s}");
            }
            Assert.IsTrue(Nodes(p => !p.Leaf && Under(p, "Red_Tower")).All(i => scan.Pieces[i].Transform.GetComponent<Rigidbody>() == null),
                          "Intact blocks must not carry their own Rigidbody.");
        }

        [Test]
        public void SixFloors_WithClearHeights4And5_AndTheApprovedTotalHeight()
        {
            float[] slabBottom = { 0f, 4.5f, 9f, 13.5f, 18f, 23.5f, 29f };
            for (int f = 1; f <= 6; f++)
            {
                var slab = Enc(Nodes(p => !p.Leaf && In(p, f, "Floor")));
                float size = f <= 4 ? 40f : 46f;
                Assert.IsTrue(Near(slab.min.y, slabBottom[f - 1]) && Near(slab.size.y, 0.5f), $"floor {f} slab y {slab.min.y}..{slab.max.y}");
                Assert.IsTrue(Near(slab.size.x, size) && Near(slab.size.z, size), $"floor {f} footprint {slab.size}");
                Assert.IsTrue(Near(slab.center.x, 0f) && Near(slab.center.z, 0f), $"floor {f} is not centred: {slab.center}");
                float clear = slabBottom[f] - slab.max.y;
                Assert.AreEqual(f <= 4 ? 4f : 5f, clear, Eps, $"floor {f} clear height");
                var walls = Enc(Nodes(p => !p.Leaf && In(p, f, "Walls")));
                Assert.AreEqual(slab.max.y, walls.min.y, Eps, $"floor {f} walls start on the slab");
                Assert.AreEqual(slabBottom[f], walls.max.y, Eps, $"floor {f} walls reach the next slab");
            }

            // Tall stepped roof like the reference (requested after the first review): tip at 47.5,
            // large flag (6.4 x 1.8 = 11.52 high, 9 wide) on top.
            var tower = Enc(Nodes(p => !p.Leaf && Under(p, "Red_Tower")));
            Assert.AreEqual(47.5f, tower.max.y, Eps, "roof tip");
            var flag = Enc(Nodes(p => p.Kind == "Flag"));
            Assert.AreEqual(59.02f, flag.max.y, 0.1f, "flag top");
            Assert.Greater(flag.size.x, 8.5f, "large flag");
        }

        [Test]
        public void Stairs_TwoFourWideFlightsPerRoom_RiseHalfAUnitPerStep()
        {
            for (int f = 1; f <= 5; f++)
            {
                var all = Nodes(p => p.Kind == "StairStep" && p.Name.Contains($"_f{f}_"));
                var flights = all.GroupBy(i => scan.Pieces[i].Name.Substring(scan.Pieces[i].Name.LastIndexOf("_z"))).ToArray();
                Assert.AreEqual(2, flights.Length, $"floor {f}: two stairs up");
                var here = Enc(Nodes(p => !p.Leaf && In(p, f, "Floor")));
                var next = Enc(Nodes(p => !p.Leaf && In(p, f + 1, "Floor")));
                foreach (var flight in flights)
                {
                    var steps = flight.Select(i => scan.Pieces[i].Bounds).OrderBy(b => b.min.y).ToArray();
                    Assert.AreEqual(f <= 4 ? 8 : 10, steps.Length, $"flight {f}{flight.Key}");
                    Assert.AreEqual(here.max.y, steps[0].min.y, Eps, $"flight {f}{flight.Key} starts on its floor");
                    foreach (var b in steps)
                    {
                        Assert.AreEqual(0.5f, b.size.y, Eps);
                        Assert.AreEqual(4f, b.size.z, Eps, "4 wide");
                    }
                    Assert.AreEqual(0.5f, next.max.y - steps[^1].max.y, Eps, $"flight {f}{flight.Key}: last rise onto the next floor");
                }
            }
            Assert.AreEqual(8 * 7 + 2 * 9, scan.StairLinks, "every flight is linked step to step");
        }

        [Test]
        public void RoofLadders_HangFromFloor6TheColumnsAndTheRoof_AndFallWhenTheyAreGone()
        {
            var ladders = Nodes(p => p.Kind == "Ladder");
            Assert.AreEqual(2, ladders.Length, "two ladders to the roof");
            foreach (int ladder in ladders) CheckLadder(ladder);
            Assert.IsFalse(Nodes(p => p.Kind is "Crystal" or "Pedestal").Any(), "the floor 6 crystal was replaced");

            var held = scan.Graph.Neighbors(ladders[0]).ToArray().Where(n => !scan.Graph.IsLeaf(n)).ToArray();
            foreach (int n in held) scan.Graph.Destroy(n);
            scan.Graph.Resolve();
            Assert.AreNotEqual(NodeState.Intact, scan.Graph.State(ladders[0]), "Without its supports the ladder breaks or falls.");
        }

        void CheckLadder(int ladder)
        {
            var lb = scan.Pieces[ladder].Bounds;
            Assert.AreEqual(24f, lb.min.y, Eps, "starts on floor 6");
            Assert.AreEqual(29.5f, lb.max.y, Eps, "ends flush with the roof surface");
            Assert.AreEqual(11, scan.Pieces[ladder].Colliders.Length, "11 climbable steps");

            var supports = scan.Graph.Neighbors(ladder).ToArray().Where(n => !scan.Graph.IsLeaf(n)).ToArray();
            Assert.IsTrue(supports.Any(n => In(scan.Pieces[n], 6, "Floor")), "rests on the floor 6 slab");
            Assert.IsTrue(supports.Any(n => scan.Pieces[n].Kind is "Column" or "ColumnHalf"), "leans on a column");
            Assert.IsTrue(supports.Any(n => Under(scan.Pieces[n], "Roof")), "reaches the roof slab at the hatch");
        }

        // --------------------------------------------------------------- destruction

        [Test]
        public void SmallHoleInAWall_DetachesNothing()
        {
            var hole = Nodes(p => !p.Leaf && In(p, 2, "Walls") && p.Bounds.max.z <= -19f + Eps
                                  && p.Bounds.min.x >= -10f - Eps && p.Bounds.max.x <= -6f + Eps);
            Assert.AreEqual(4, hole.Length, "2 x 2 blocks of the floor 2 front wall");
            foreach (int i in hole) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();
            Assert.AreEqual(0, r.Detached.Count);
        }

        [Test]
        public void SlabTileDestroyed_DetachesNothing()
        {
            int tile = Nodes(p => !p.Leaf && In(p, 3, "Floor") && Near(p.Bounds.center.x, 1f) && Near(p.Bounds.center.z, 1f)).Single();
            scan.Graph.Destroy(tile);
            Assert.AreEqual(0, scan.Graph.Resolve().Detached.Count);
        }

        [Test]
        public void DestroyingTheWallsAroundAWindow_BreaksItsGlass()
        {
            var glass = Nodes(p => p.Kind == "StainedGlass").First();
            var supports = scan.Graph.Neighbors(glass).ToArray().Where(n => !scan.Graph.IsLeaf(n)).ToArray();
            Assert.GreaterOrEqual(supports.Length, 3);
            Assert.IsTrue(supports.All(n => scan.Pieces[n].Kind.StartsWith("Wall")), "Glass may only hang from wall blocks.");
            foreach (int n in supports) scan.Graph.Destroy(n);
            var r = scan.Graph.Resolve();
            Assert.AreEqual(NodeState.Destroyed, scan.Graph.State(glass));
            CollectionAssert.Contains(r.Destroyed, glass);
        }

        [Test]
        public void EveryWindowPaneAndArch_HangsOnlyFromWalls()
        {
            var deco = Nodes(p => p.Kind is "Glass" or "StainedGlass" or "Arch");
            Assert.AreEqual(96, deco.Length, "48 panes + 48 arches");
            foreach (int d in deco)
            {
                var nb = scan.Graph.Neighbors(d).ToArray().Where(n => !scan.Graph.IsLeaf(n)).ToArray();
                Assert.GreaterOrEqual(nb.Length, 2, scan.Pieces[d].Name);
                Assert.IsTrue(nb.All(n => scan.Pieces[n].Kind.StartsWith("Wall")), $"{scan.Pieces[d].Name} touches a non-wall piece");
            }
        }

        [Test]
        public void CuttingFloor4Supports_DropsTheUpperFloorsAsOneSection_WithTheirWindows()
        {
            var cut = Nodes(p => !p.Leaf && (In(p, 4, "Walls") || In(p, 4, "Columns")));
            var upper = Nodes(p => !p.Leaf && (Under(p, "Floor_5") || Under(p, "Floor_6") || Under(p, "Roof") || Under(p, "Red_Generator")));
            var windows = Nodes(p => p.Kind is "Glass" or "StainedGlass" or "Arch" or "Corbel" or "Flag");
            foreach (int i in cut) scan.Graph.Destroy(i);

            var sw = Stopwatch.StartNew();
            var r = scan.Graph.Resolve();
            sw.Stop();

            Assert.AreEqual(1, r.Detached.Count, "The upper floors fall as one section.");
            CollectionAssert.IsSubsetOf(upper, r.Detached[0]);
            CollectionAssert.IsSubsetOf(windows, r.Detached[0], "Glass, arches, corbels and the flag fall with their walls.");
            Assert.IsTrue(Nodes(p => !p.Leaf && (Under(p, "Floor_1") || Under(p, "Floor_2") || Under(p, "Floor_3") || In(p, 4, "Floor")))
                          .All(scan.Graph.IsIntact), "Floors 1-3 and the floor 4 slab stay up.");
            TestContext.WriteLine($"cut {cut.Length} -> section of {r.Detached[0].Length} pieces, resolve {sw.Elapsed.TotalMilliseconds:0.00} ms, visited {r.NodesVisited}");
        }

        [Test]
        public void CuttingTheGroundFloorWalls_DropsTheWholeTowerAboveIt()
        {
            var cut = Nodes(p => !p.Leaf && (In(p, 1, "Walls") || In(p, 1, "Columns")));
            foreach (int i in cut) scan.Graph.Destroy(i);
            var sw = Stopwatch.StartNew();
            var r = scan.Graph.Resolve();
            sw.Stop();

            var above = Nodes(p => !p.Leaf && Under(p, "Red_Tower") && !Under(p, "Floor_1"));
            Assert.AreEqual(1, r.Detached.Count);
            CollectionAssert.IsSubsetOf(above, r.Detached[0]);
            Assert.IsTrue(Nodes(p => Under(p, "Red_Terrain")).All(scan.Graph.IsIntact), "The ground stays.");
            Assert.IsTrue(Nodes(p => !p.Leaf && In(p, 1, "Floor")).All(scan.Graph.IsIntact), "The ground floor slab stays on the ground.");
            TestContext.WriteLine($"cut {cut.Length} -> section of {r.Detached[0].Length} pieces, resolve {sw.Elapsed.TotalMilliseconds:0.00} ms, visited {r.NodesVisited}");
        }

        [Test]
        public void DestroyingTheAnchorCore_DropsEverything()
        {
            var anchors = Nodes(p => p.Anchor);
            foreach (int i in anchors) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            Assert.IsTrue(Enumerable.Range(0, scan.Pieces.Length).All(i => !scan.Graph.IsIntact(i)));
        }

        [Test]
        public void RocketSizedDamage_DestroysOneWholeWallBlock()
        {
            // A direct rocket hit (130 damage at the centre) destroys one whole 2 x 2 wall block, nothing detaches.
            int wall = Nodes(p => !p.Leaf && In(p, 2, "Walls")).First();
            Assert.IsTrue(scan.Graph.Damage(wall, 130f));
            var r = scan.Graph.Resolve();
            CollectionAssert.Contains(r.Destroyed, wall);
            Assert.IsTrue(r.Destroyed.All(i => i == wall || scan.Graph.IsLeaf(i)), "Only the block (and decorations hanging only from it) break.");
            Assert.AreEqual(0, r.Detached.Count);
        }
    }
}
