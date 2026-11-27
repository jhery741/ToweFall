using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Towerfall.Destruction;

namespace Towerfall.Tests
{
    /// <summary>Connectivity rules on small synthetic structures (no scene needed).</summary>
    public class StructureGraphTests
    {
        const byte Red = StructureRegion.RedIsland, Blue = StructureRegion.BlueIsland, Bridge = StructureRegion.Bridge;

        static int Cube(StructureGraphBuilder b, int x, int y, int z, byte region = Red, bool anchor = false, float hp = 100f)
            => b.AddStructural(x, y * 2, z, 1, 2, 1, hp, region, anchor);

        static HashSet<int> AllDetached(DestructionResult r) => new(r.Detached.SelectMany(c => c));

        [Test]
        public void Column_CutInTheMiddle_TopDetaches()
        {
            var b = new StructureGraphBuilder();
            int a = Cube(b, 0, 0, 0, anchor: true);
            int c1 = Cube(b, 0, 1, 0), c2 = Cube(b, 0, 2, 0), c3 = Cube(b, 0, 3, 0), c4 = Cube(b, 0, 4, 0);
            var g = b.Build();

            g.Destroy(c2);
            var r = g.Resolve();

            CollectionAssert.AreEqual(new[] { c2 }, r.Destroyed);
            Assert.AreEqual(1, r.Detached.Count);
            CollectionAssert.AreEqual(new[] { c3, c4 }, r.Detached[0]);
            Assert.IsTrue(g.IsIntact(a));
            Assert.IsTrue(g.IsIntact(c1));
        }

        [Test]
        public void Loop_WithAlternativePath_DoesNotDetach()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, anchor: true);
            int left = Cube(b, 0, 1, 0);
            Cube(b, 0, 2, 0); Cube(b, 1, 2, 0); Cube(b, 2, 2, 0); Cube(b, 2, 1, 0);
            Cube(b, 2, 0, 0, anchor: true);
            var g = b.Build();

            g.Destroy(left);
            var r = g.Resolve();

            Assert.AreEqual(0, r.Detached.Count);
        }

        [Test]
        public void HalfHeightPieces_ConnectOnlyThroughFaces()
        {
            var b = new StructureGraphBuilder();
            int full = b.AddStructural(0, 0, 0, 1, 2, 1, 100, Red, true);   // y 0..1
            int slab = b.AddStructural(0, 2, 0, 1, 1, 1, 100, Red, false);  // y 1..1.5, on top
            int step = b.AddStructural(1, 3, 0, 1, 1, 1, 100, Red, false);  // y 1.5..2, diagonal: edge contact only
            var g = b.Build();

            Assert.IsTrue(g.Neighbors(full).ToArray().Contains(slab));
            Assert.IsFalse(g.Neighbors(slab).ToArray().Contains(step));
            Assert.AreEqual(0, g.Neighbors(step).Length);
        }

        static (StructureGraph g, int[] redCol, int[] blueCol, int[] bridge) TwoTowersWithBridge()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, Red, anchor: true);
            var red = new[] { Cube(b, 0, 1, 0, Red), Cube(b, 0, 2, 0, Red), Cube(b, 0, 3, 0, Red) };
            Cube(b, 4, 0, 0, Blue, anchor: true);
            var blue = new[] { Cube(b, 4, 1, 0, Blue), Cube(b, 4, 2, 0, Blue), Cube(b, 4, 3, 0, Blue) };
            var bridge = new[] { Cube(b, 1, 3, 0, Bridge), Cube(b, 2, 3, 0, Bridge), Cube(b, 3, 3, 0, Bridge) };
            return (b.Build(), red, blue, bridge);
        }

        [Test]
        public void Bridge_DoesNotHoldUpATowerWhoseBaseIsCut()
        {
            var (g, red, _, bridge) = TwoTowersWithBridge();

            g.Destroy(red[0]);
            var r = g.Resolve();

            Assert.AreEqual(1, r.Detached.Count);
            CollectionAssert.AreEquivalent(new[] { red[1], red[2] }, r.Detached[0]);
            Assert.IsTrue(bridge.All(g.IsIntact), "The bridge stays attached to the blue tower.");
        }

        [Test]
        public void Bridge_FallsWhenBothTowersAreCut()
        {
            var (g, red, blue, bridge) = TwoTowersWithBridge();

            g.Destroy(red[0]);
            g.Destroy(blue[0]);
            var r = g.Resolve();

            Assert.AreEqual(3, r.Detached.Count);
            Assert.IsTrue(bridge.All(i => g.State(i) == NodeState.Detached));
        }

        [Test]
        public void CuttingTheIslandUnderATower_DropsIslandPieceAndTowerTogether()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, anchor: true);
            int cut = Cube(b, 1, 0, 0);
            int i2 = Cube(b, 2, 0, 0), i3 = Cube(b, 3, 0, 0);
            int t1 = Cube(b, 3, 1, 0), t2 = Cube(b, 3, 2, 0);
            var g = b.Build();

            g.Destroy(cut);
            var r = g.Resolve();

            Assert.AreEqual(1, r.Detached.Count);
            CollectionAssert.AreEquivalent(new[] { i2, i3, t1, t2 }, r.Detached[0]);
        }

        [Test]
        public void DestroyingEveryAnchor_DropsTheWholeIsland()
        {
            var b = new StructureGraphBuilder();
            int a1 = Cube(b, 0, 0, 0, anchor: true, hp: 450f), a2 = Cube(b, 1, 0, 0, anchor: true, hp: 450f);
            var rest = new[] { Cube(b, 0, 1, 0), Cube(b, 1, 1, 0), Cube(b, 2, 1, 0), Cube(b, 2, 2, 0) };
            var g = b.Build();

            g.Destroy(a1);
            Assert.AreEqual(0, g.Resolve().Detached.Count, "One anchor left still holds everything.");
            Assert.IsFalse(g.Damage(a2, 449f));
            Assert.IsTrue(g.Damage(a2, 1f));
            var r = g.Resolve();

            Assert.AreEqual(1, r.Detached.Count);
            CollectionAssert.AreEquivalent(rest, r.Detached[0]);
        }

        [Test]
        public void LinkedSteps_ShareSupport_ButNeverCreateIt()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, anchor: true);
            int s0 = b.AddStructural(1, 0, 0, 1, 1, 1, 80, Red, false);   // touches the anchor's face
            int s1 = b.AddStructural(2, 1, 0, 1, 1, 1, 80, Red, false);   // diagonal: edge contact only
            int s2 = b.AddStructural(3, 2, 0, 1, 1, 1, 80, Red, false);
            b.AddLink(s0, s1);
            b.AddLink(s1, s2);
            var g = b.Build();

            Assert.IsTrue(g.ComputeSupportFull()[s2], "Linked steps share the support of the first one.");

            g.Destroy(s0);
            var r = g.Resolve();
            Assert.AreEqual(1, r.Detached.Count, "Without a real support the linked steps fall together.");
            CollectionAssert.AreEquivalent(new[] { s1, s2 }, r.Detached[0]);
        }

        [Test]
        public void Decoration_FallsWithItsSection()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, anchor: true);
            int c1 = Cube(b, 0, 1, 0), c2 = Cube(b, 0, 2, 0);
            int banner = b.AddLeaf(1.0f, 2.2f, 0.2f, 1.1f, 2.8f, 0.8f, 1f, Red);  // on the +X face of c2
            var g = b.Build();

            g.Destroy(c1);
            var r = g.Resolve();

            CollectionAssert.AreEquivalent(new[] { c2, banner }, r.Detached.Single());
        }

        [Test]
        public void Decoration_BreaksWhenItsSupportIsDestroyed()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0, anchor: true);
            int c1 = Cube(b, 0, 1, 0);
            int torch = b.AddLeaf(1.005f, 1.2f, 0.4f, 1.25f, 1.8f, 0.6f, 1f, Red);
            var g = b.Build();

            g.Destroy(c1);
            var r = g.Resolve();

            CollectionAssert.AreEquivalent(new[] { c1, torch }, r.Destroyed);
            Assert.AreEqual(0, r.Detached.Count);
        }

        [Test]
        public void Damage_DestroysOnlyWhenHealthIsDepleted()
        {
            var b = new StructureGraphBuilder();
            int a = Cube(b, 0, 0, 0, anchor: true, hp: 100f);
            var g = b.Build();

            Assert.IsFalse(g.Damage(a, 60f));
            Assert.IsFalse(g.HasPending);
            Assert.IsTrue(g.Damage(a, 40f));
            Assert.IsTrue(g.HasPending);
            Assert.IsFalse(g.Damage(a, 10f), "Already queued.");
        }

        // ---------------------------------------------------------- randomised

        /// <summary>Two 6x6x6 islands with a bottom anchor core, joined by a bridge.</summary>
        static StructureGraph RandomWorld()
        {
            var b = new StructureGraphBuilder();
            foreach (var (region, ox) in new[] { (Red, 0), (Blue, 10) })
                for (int x = 0; x < 6; x++)
                for (int y = 0; y < 6; y++)
                for (int z = 0; z < 6; z++)
                    Cube(b, ox + x, y, z, region, anchor: y == 0 && (x == 2 || x == 3) && (z == 2 || z == 3));
            for (int x = 6; x < 10; x++)
            for (int z = 2; z < 4; z++)
                Cube(b, x, 5, z, Bridge);
            return b.Build();
        }

        [TestCase(1), TestCase(7), TestCase(42), TestCase(2024)]
        public void Incremental_MatchesFullRecompute_AfterRandomDestruction(int seed)
        {
            var g = RandomWorld();
            var rng = new Random(seed);

            for (int round = 0; round < 60; round++)
            {
                int removals = rng.Next(1, 8);
                for (int k = 0; k < removals; k++) g.Destroy(rng.Next(g.NodeCount));
                g.Resolve();

                var supported = g.ComputeSupportFull();
                for (int i = 0; i < g.NodeCount; i++)
                    Assert.AreEqual(supported[i], g.IsIntact(i),
                        $"seed {seed}, round {round}, node {i}: intact={g.IsIntact(i)} but supported={supported[i]}");
            }
        }

        [Test]
        public void SameDestructionSequence_GivesIdenticalResults()
        {
            string Run()
            {
                var g = RandomWorld();
                var rng = new Random(99);
                var log = new System.Text.StringBuilder();
                for (int round = 0; round < 40; round++)
                {
                    for (int k = 0; k < 5; k++) g.Destroy(rng.Next(g.NodeCount));
                    var r = g.Resolve();
                    log.Append(string.Join(",", r.Destroyed)).Append('|');
                    foreach (var c in r.Detached) log.Append('[').Append(string.Join(",", c)).Append(']');
                    log.Append(';');
                }
                return log.ToString();
            }

            Assert.AreEqual(Run(), Run());
        }

        [Test]
        public void SmallHole_VisitsFewNodes()
        {
            var g = RandomWorld();
            g.Destroy(5 * 36 + 3 * 6 + 0);   // red island, top layer (x 5, y 3, z 0): far from nothing special
            var r = g.Resolve();

            Assert.AreEqual(0, r.Detached.Count);
            Assert.Less(r.NodesVisited, 108, "The search should stop at the anchors quickly, not explore the island (216 nodes).");
            TestContext.WriteLine($"Visited {r.NodesVisited} nodes.");
        }

        [Test]
        public void Builder_RejectsOverlappingPieces()
        {
            var b = new StructureGraphBuilder();
            Cube(b, 0, 0, 0);
            b.AddStructural(0, 1, 0, 1, 1, 1, 100, Red, false);   // overlaps the upper half of the cube
            Assert.Throws<InvalidOperationException>(() => b.Build());
        }
    }
}
