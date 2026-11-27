using System.Linq;
using NUnit.Framework;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>Spawn platforms of the red tower lab: layout, independence from the structural graph, collision matrix.</summary>
    public class RedTowerSpawnerTests
    {
        const string LabScene = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
        static readonly Vector3 Offset = new(-20f, 0f, -20f);

        Scene scene;
        bool openedByTest;
        SpawnPlatform[] platforms;
        StructureScan scan;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(LabScene);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(LabScene, OpenSceneMode.Additive);
            var spawners = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "RedTower_Spawners");
            Assert.IsNotNull(spawners, "RedTower_Spawners root not found in the lab scene.");
            platforms = spawners.GetComponentsInChildren<SpawnPlatform>(true);
            var map = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);
            scan = StructureSceneScanner.Scan(map, BlockMaterialTable.CreateDefault());
        }

        [TearDown]
        public void TearDown()
        {
            if (openedByTest && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        [Test]
        public void TwentyEightPlatforms_FourPerLevel_Symmetric()
        {
            Assert.AreEqual(28, platforms.Length);
            float[] surface = { 0.5f, 5f, 9.5f, 14f, 18.5f, 24f, 29.5f };
            for (int level = 1; level <= 7; level++)
            {
                var four = platforms.Where(p => p.Level == level).Select(p => p.transform.position - Offset).ToArray();
                Assert.AreEqual(4, four.Length, $"level {level}");
                // Symmetric about the tower axes (x = 20, z = 20), same height, resting on the level surface.
                float cx = four.Average(v => v.x), cz = four.Average(v => v.z);
                Assert.AreEqual(20f, cx, 0.01f, $"level {level} centred in x");
                Assert.AreEqual(20f, cz, 0.01f, $"level {level} centred in z");
                var dx = four.Select(v => Mathf.Abs(v.x - 20f)).Distinct(new Approx()).Count();
                var dz = four.Select(v => Mathf.Abs(v.z - 20f)).Distinct(new Approx()).Count();
                Assert.AreEqual(1, dx, $"level {level}: same distance to both side walls");
                Assert.AreEqual(1, dz, $"level {level}: same distance to front and back walls");
                foreach (var v in four) Assert.AreEqual(surface[level - 1] + 0.2f, v.y, 0.01f, $"level {level} resting height");
            }
            Assert.IsTrue(platforms.All(p => p.Team == Team.Red));
        }

        [Test]
        public void Platforms_AreOutsideTheStructuralGraph()
        {
            Assert.IsFalse(scan.Pieces.Any(r => r.Transform.GetComponentInParent<SpawnPlatform>() != null), "No platform may be a graph node.");
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.RedIsland], "Anchors unchanged.");
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            int generator = LayerMask.NameToLayer("Generator");
            Assert.IsTrue(platforms.All(p => p.gameObject.layer == generator), "Generator layer: never damaged by explosions.");
            Assert.IsTrue(platforms.All(p => p.GetComponent<Rigidbody>() != null && !p.GetComponent<Rigidbody>().isKinematic));
        }

        [Test]
        public void CollisionMatrix_GeneratorCollidesWithEverythingItNeeds()
        {
            int gen = LayerMask.NameToLayer("Generator");
            foreach (var other in new[] { "Player", "Environment", "Debris", "Projectile", "Block", "Generator" })
                Assert.IsFalse(Physics.GetIgnoreLayerCollision(gen, LayerMask.NameToLayer(other)), $"Generator <-> {other} must collide.");
        }

        sealed class Approx : System.Collections.Generic.IEqualityComparer<float>
        {
            public bool Equals(float a, float b) => Mathf.Abs(a - b) < 0.01f;
            public int GetHashCode(float v) => Mathf.RoundToInt(v * 10f);
        }
    }
}
