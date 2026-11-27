using System.Linq;
using NUnit.Framework;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>TwinTowers_Lab.unity: two independent islands/towers, the blue one = red turned 180 degrees.</summary>
    public class TwinTowersStructureTests
    {
        const string Lab = "Assets/_Towerfall/Scenes/TwinTowers_Lab.unity";
        const float Eps = 0.02f;

        Scene scene;
        bool openedByTest;
        StructureScan scan;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(Lab);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(Lab, OpenSceneMode.Additive);
            var map = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);
            scan = StructureSceneScanner.Scan(map, BlockMaterialTable.CreateDefault());
        }

        [TearDown]
        public void TearDown()
        {
            if (openedByTest && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        int[] Nodes(System.Func<PieceRecord, bool> f) => Enumerable.Range(0, scan.Pieces.Length).Where(i => f(scan.Pieces[i])).ToArray();

        static bool Under(PieceRecord p, string g)
        {
            for (var t = p.Transform; t != null; t = t.parent) if (t.name == g) return true;
            return false;
        }

        [Test]
        public void TwoRegions_ScanCleanly_SameSize_TwentyAnchorsEach()
        {
            CollectionAssert.AreEqual(new[] { "Group 'Central_Bridge' not found." }, scan.Warnings, "No bridge yet; nothing else.");
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.RedIsland]);
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.BlueIsland]);
            Assert.AreEqual(Nodes(p => p.Region == StructureRegion.RedIsland).Length, Nodes(p => p.Region == StructureRegion.BlueIsland).Length);
        }

        [Test]
        public void Blue_IsRed_Rotated180Degrees_FacadesFifthyApart_SameHeight()
        {
            var blue = scan.Pieces.Where(p => p.Region == StructureRegion.BlueIsland).ToDictionary(p => p.Name);
            foreach (var r in scan.Pieces.Where(p => p.Region == StructureRegion.RedIsland))
            {
                string name = r.Name.StartsWith("B_RoofBlockRed_") ? "B_RoofBlock_" + r.Name.Substring(15) : r.Name;
                Assert.IsTrue(blue.TryGetValue(name, out var b), $"{r.Name} has no blue counterpart");
                var expected = new Vector3(-r.Bounds.center.x, r.Bounds.center.y, -90f - r.Bounds.center.z);
                Assert.Less(Vector3.Distance(expected, b.Bounds.center), Eps, name);
                Assert.Less(Vector3.Distance(r.Bounds.size, b.Bounds.size), Eps, name);
            }
            Assert.IsFalse(blue.Keys.Any(n => n.Contains("Red")), "Neutral kind names in the blue tower.");

            float redFacade = scan.Pieces.Where(p => Under(p, "Red_Tower") && Under(p, "Floor_1") && p.Transform.parent.name == "Walls").Min(p => p.Bounds.min.z);
            float blueFacade = scan.Pieces.Where(p => Under(p, "Blue_Tower") && Under(p, "Floor_1") && p.Transform.parent.name == "Walls").Max(p => p.Bounds.max.z);
            Assert.AreEqual(50f, redFacade - blueFacade, Eps, "main facades 50 apart");
            Assert.AreEqual(scan.Pieces.Where(p => Under(p, "Red_Tower")).Max(p => p.Bounds.max.y),
                            scan.Pieces.Where(p => Under(p, "Blue_Tower")).Max(p => p.Bounds.max.y), Eps, "same height");
        }

        [Test]
        public void DestroyingTheRedAnchors_DropsOnlyTheRedIsland()
        {
            foreach (int i in Nodes(p => p.Anchor && p.Region == StructureRegion.RedIsland)) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.RedIsland).All(i => !scan.Graph.IsIntact(i)));
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.BlueIsland).All(scan.Graph.IsIntact), "The blue tower is untouched.");
        }

        [Test]
        public void DestroyingTheBlueAnchors_DropsOnlyTheBlueIsland()
        {
            foreach (int i in Nodes(p => p.Anchor && p.Region == StructureRegion.BlueIsland)) scan.Graph.Destroy(i);
            scan.Graph.Resolve();
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.BlueIsland).All(i => !scan.Graph.IsIntact(i)));
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.RedIsland).All(scan.Graph.IsIntact), "The red tower is untouched.");
        }

        [Test]
        public void CuttingBlueFloor4Supports_DropsBlueUpperFloors_RedUntouched()
        {
            var cut = Nodes(p => !p.Leaf && Under(p, "Blue_Tower") && Under(p, "Floor_4") &&
                                 (p.Transform.parent.name == "Walls" || p.Transform.parent.name == "Columns"));
            foreach (int i in cut) scan.Graph.Destroy(i);
            var r = scan.Graph.Resolve();
            Assert.AreEqual(1, r.Detached.Count);
            Assert.IsTrue(r.Detached[0].All(i => scan.Pieces[i].Region == StructureRegion.BlueIsland));
            Assert.IsTrue(Nodes(p => p.Region == StructureRegion.RedIsland).All(scan.Graph.IsIntact));
        }

        [Test]
        public void EverySpawner_IsHandledByExactlyOnePhysicsSystem_OfItsOwnTeam()
        {
            var systems = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpawnPlatformPhysics>(true)).ToArray();
            Assert.AreEqual(2, systems.Length, "one physics system per team");
            var platforms = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpawnPlatform>(true)).ToArray();
            Assert.AreEqual(56, platforms.Length);
            foreach (var p in platforms)
            {
                Assert.AreEqual(1, SpawnPlatformPhysics.ManagerCount(p, systems), $"{p.name} must be handled by exactly one system");
                var owner = systems.Single(s => s.Manages(p));
                Assert.AreEqual(p.Team == Team.Red ? "Red_Spawners" : "Blue_Spawners", owner.gameObject.name, $"{p.name} handled by its own team's system");
            }
        }

        [Test]
        public void SpawnRegistryOwnership_IsRuntimeOnly_NeverSerialized()
        {
            var registries = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpawnRegistry>(true)).ToArray();
            Assert.AreEqual(2, registries.Length);
            foreach (var r in registries)
            {
                Assert.IsNull(r.Owner, $"{r.name}: no owner in edit mode (reserved only by an enabled system in play)");
                var it = new SerializedObject(r).GetIterator();
                bool enter = true;
                while (it.Next(enter))   // every serialized property, hidden ones included
                {
                    enter = false;
                    Assert.IsFalse(it.name.ToLowerInvariant().Contains("owner"), $"{r.name}: ownership must never be saved ({it.name})");
                }
            }
        }

        [Test]
        public void ManagerCount_DetectsAPlatformHandledByTwoSystems()
        {
            var root = new GameObject("Tmp_Registry");
            var a = new GameObject("Tmp_SystemA");
            var b = new GameObject("Tmp_SystemB");
            try
            {
                var registry = root.AddComponent<SpawnRegistry>();
                var platform = new GameObject("Tmp_Platform").AddComponent<SpawnPlatform>();
                platform.transform.SetParent(root.transform);
                foreach (var go in new[] { a, b })
                {
                    var so = new SerializedObject(go.AddComponent<SpawnPlatformPhysics>());
                    so.FindProperty("registry").objectReferenceValue = registry;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                var systems = new[] { a.GetComponent<SpawnPlatformPhysics>(), b.GetComponent<SpawnPlatformPhysics>() };
                Assert.AreEqual(2, SpawnPlatformPhysics.ManagerCount(platform, systems), "two systems on the same registry must be detected");
                Assert.AreEqual(1, SpawnPlatformPhysics.ManagerCount(platform, systems.Take(1)));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void SpawnPlatforms_28PerTeam_UnderSeparateRoots_OutsideTheGraph()
        {
            SpawnPlatform[] Of(string root) => scene.GetRootGameObjects().First(g => g.name == root).GetComponentsInChildren<SpawnPlatform>(true);
            var red = Of("Red_Spawners");
            var blue = Of("Blue_Spawners");
            Assert.AreEqual(28, red.Length);
            Assert.AreEqual(28, blue.Length);
            Assert.IsTrue(red.All(p => p.Team == Team.Red));
            Assert.IsTrue(blue.All(p => p.Team == Team.Blue));
            Assert.AreNotSame(scene.GetRootGameObjects().First(g => g.name == "Red_Spawners").GetComponent<SpawnRegistry>(),
                              scene.GetRootGameObjects().First(g => g.name == "Blue_Spawners").GetComponent<SpawnRegistry>());
            Assert.IsFalse(scan.Pieces.Any(p => p.Transform.GetComponentInParent<SpawnPlatform>() != null));
            foreach (var b in blue) Assert.Less(b.transform.position.z, -45f, $"{b.name} belongs to the blue side");
            foreach (var r in red) Assert.Greater(r.transform.position.z, -45f, $"{r.name} belongs to the red side");
        }
    }
}
