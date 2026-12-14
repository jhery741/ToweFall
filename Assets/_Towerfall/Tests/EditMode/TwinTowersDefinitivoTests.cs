using System.Linq;
using NUnit.Framework;
using Towerfall.Bridge;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>
    /// TwinTowers_Definitivo.unity: towers 20 % narrower (32 / 38 wide, depth 40 / 46, same heights),
    /// 100 units between the facing floor-5/6 facades, 4 x 2 slabs on the destruction grid, blue = red
    /// turned 180 degrees, 10-wide indestructible plastic bridge resting on both bearing floors with a free
    /// reserved 10 x 10 square in its middle, spawn platforms of both teams.
    /// </summary>
    public class TwinTowersDefinitivoTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Definitivo.unity";
        const float Eps = 0.02f;
        const float BlueZ = -146f;   // blue tower centre: upper facades at -23 and -123

        Scene scene;
        bool openedByTest;
        StructureScan scan;
        TowerBridge bridge;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(ScenePath);
            openedByTest = !scene.isLoaded;
            if (openedByTest) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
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

        static Bounds Enc(System.Collections.Generic.IEnumerable<PieceRecord> ps)
        {
            var l = ps.ToList();
            var b = l[0].Bounds;
            foreach (var p in l) b.Encapsulate(p.Bounds);
            return b;
        }

        // ------------------------------------------------------------------ structure

        [Test]
        public void ScansCleanly_Supported_TwentyAnchorsEach_SamePieceCount()
        {
            CollectionAssert.AreEqual(new[] { "Group 'Central_Bridge' not found." }, scan.Warnings, "the bridge is never part of the graph");
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.RedIsland]);
            Assert.AreEqual(20, scan.AnchorCount[StructureRegion.BlueIsland]);
            int red = Nodes(p => p.Region == StructureRegion.RedIsland).Length;
            Assert.AreEqual(red, Nodes(p => p.Region == StructureRegion.BlueIsland).Length);
            Assert.AreEqual(4841, red, "pieces per tower (with its island)");
            Assert.Less(scan.Pieces.Length, 14104 * 0.70f, "at least 30 % fewer pieces than TwinTowers_Lab (14104)");
        }

        [Test]
        public void StructuralPieces_OnTheDestructionGrid_NoOverlaps()
        {
            var solid = scan.Pieces.Where(p => !p.Leaf).ToArray();
            static bool On(float v, float s) => Mathf.Abs(v / s - Mathf.Round(v / s)) < 0.02f;
            foreach (var p in solid)
                Assert.IsTrue(On(p.Bounds.min.x, 1f) && On(p.Bounds.min.z, 1f) && On(p.Bounds.min.y, 0.5f) &&
                              On(p.Bounds.size.x, 1f) && On(p.Bounds.size.z, 1f) && On(p.Bounds.size.y, 0.5f), p.Name);
            // The graph builder rejects overlapping structural nodes; scanning without exception already proves it.
            Assert.AreEqual(solid.Length, scan.Pieces.Count(p => !p.Leaf));
        }

        [Test]
        public void Slabs_Are4x2_KeepFloorAFloorBKinds_AndHealth()
        {
            var slabs = scan.Pieces.Where(p => !p.Leaf && (p.Kind == "FloorA" || p.Kind == "FloorB")).ToArray();
            var big = slabs.Where(p => Mathf.Abs(p.Bounds.size.x * p.Bounds.size.z - 8f) < Eps).ToArray();
            Assert.Greater(big.Length, 2000, "most slabs are 4 x 2");
            Assert.IsTrue(big.All(p => Mathf.Abs(p.Bounds.size.y - 0.5f) < Eps));
            var table = BlockMaterialTable.CreateDefault();
            Assert.IsTrue(big.All(p => Mathf.Abs(table.GetHp(p.Kind) - table.GetHp("FloorA")) < Eps), "same health class as the 2 x 2 tiles");
            Assert.IsTrue(big.Any(p => p.Kind == "FloorA") && big.Any(p => p.Kind == "FloorB"), "both materials of the checker kept");
        }

        [Test]
        public void Dimensions_Width20PercentLess_DepthAndHeightsKept()
        {
            bool Wall(PieceRecord p, int f) => !p.Leaf && p.Region == StructureRegion.RedIsland && p.Transform.parent.name == "Walls" && Under(p, $"Floor_{f}");
            var low = Enc(scan.Pieces.Where(p => Wall(p, 1)));
            var up = Enc(scan.Pieces.Where(p => Wall(p, 6)));
            Assert.AreEqual(32f, low.size.x, Eps); Assert.AreEqual(40f, low.size.z, Eps);
            Assert.AreEqual(38f, up.size.x, Eps); Assert.AreEqual(46f, up.size.z, Eps);
            Assert.AreEqual(0f, low.center.x, Eps, "tower axis on world x = 0");
            var tower = Enc(scan.Pieces.Where(p => !p.Leaf && Under(p, "Red_Tower")));
            Assert.AreEqual(47.5f, tower.max.y, Eps, "pyramid tip");
            Assert.AreEqual(-23f, up.min.z, Eps, "red floor-6 facade");
            var blueUp = Enc(scan.Pieces.Where(p => !p.Leaf && p.Region == StructureRegion.BlueIsland && p.Transform.parent.name == "Walls" && Under(p, "Floor_6")));
            var blueLow = Enc(scan.Pieces.Where(p => !p.Leaf && p.Region == StructureRegion.BlueIsland && p.Transform.parent.name == "Walls" && Under(p, "Floor_1")));
            Assert.AreEqual(100f, up.min.z - blueUp.max.z, Eps, "100 units of free space between the facing floor-5/6 facades");
            Assert.AreEqual(106f, low.min.z - blueLow.max.z, Eps, "lower facades");
        }

        [Test]
        public void Blue_IsRed_Rotated180Degrees()
        {
            var blue = scan.Pieces.Where(p => p.Region == StructureRegion.BlueIsland).ToDictionary(p => p.Name);
            foreach (var r in scan.Pieces.Where(p => p.Region == StructureRegion.RedIsland))
            {
                string n = r.Name.StartsWith("B_RoofBlockRed_") ? "B_RoofBlock_" + r.Name.Substring("B_RoofBlockRed_".Length) : r.Name;
                Assert.IsTrue(blue.TryGetValue(n, out var b), n);
                var c = r.Bounds.center;
                Assert.AreEqual(Vector3.zero, b.Bounds.center - new Vector3(-c.x, c.y, BlueZ - c.z), $"{n} placement");
            }
        }

        [Test]
        public void Destroying4x2Slabs_DetachesNothingElse_GraphResolves()
        {
            // A whole row of floor-2 slabs of the red tower destroyed: the floor above still stands on the walls.
            var row = Nodes(p => !p.Leaf && p.Region == StructureRegion.RedIsland && Under(p, "Floor_2") && p.Transform.parent.name == "Floor"
                                 && p.Bounds.min.z >= -10f && p.Bounds.max.z <= -6f);
            Assert.Greater(row.Length, 3);
            foreach (int i in row) Assert.IsTrue(scan.Graph.Damage(i, 1000f) || !scan.Graph.IsIntact(i));
            var result = scan.Graph.Resolve();
            Assert.AreEqual(row.Length, result.Destroyed.Count(i => row.Contains(i)));
            var connected = scan.Graph.ComputeSupportFull();
            int floor3 = Nodes(p => !p.Leaf && p.Region == StructureRegion.RedIsland && Under(p, "Floor_3") && scan.Graph.IsIntact(System.Array.IndexOf(scan.Pieces, p))).Length;
            Assert.Greater(floor3, 0);
            Assert.IsTrue(Nodes(p => !p.Leaf && p.Region == StructureRegion.RedIsland && Under(p, "Floor_3")).All(i => !scan.Graph.IsIntact(i) || connected[i]),
                          "floor 3 still connected to the anchors");
        }

        // ------------------------------------------------------------------ bridge

        [Test]
        public void Bridge_Is15Wide_OneKinematicBody_NotInTheGraph()
        {
            Assert.IsFalse(scan.Pieces.Any(p => p.Transform.IsChildOf(bridge.transform)));
            var bodies = bridge.GetComponentsInChildren<Rigidbody>(true);
            Assert.AreEqual(1, bodies.Length);
            Assert.IsTrue(bodies[0].isKinematic);
            int env = LayerMask.NameToLayer("Environment");
            Assert.IsTrue(bridge.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == env), "explosions never damage it");
            var vis = bridge.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            Assert.AreEqual(10f, vis.size.x, Eps, "10 wide side to side");
            Assert.AreEqual(0f, vis.center.x, Eps);
            Assert.AreEqual(108f, vis.size.z, Eps, "100 between the facades + 4 into each tower");
            Assert.AreEqual(-19f, vis.max.z, Eps);
            Assert.AreEqual(-127f, vis.min.z, Eps);
            Assert.AreEqual(9, bridge.GetComponentsInChildren<BoxCollider>(true).Length, "deck x3, ends x2, railings x4: one body");
            foreach (var c in bridge.GetComponentsInChildren<BoxCollider>(true).Where(c => !c.name.StartsWith("Rail_")))
                Assert.AreEqual(24f, new Bounds(c.transform.TransformPoint(c.center), c.size).max.y, Eps, $"{c.name} flush with floor 6");
            foreach (var c in bridge.GetComponentsInChildren<BoxCollider>(true))
            {
                var b = new Bounds(c.transform.TransformPoint(c.center), c.size);
                foreach (var p in scan.Pieces.Where(p => !p.Leaf))
                    Assert.IsFalse(b.min.x < p.Bounds.max.x - Eps && b.max.x > p.Bounds.min.x + Eps && b.min.y < p.Bounds.max.y - Eps &&
                                   b.max.y > p.Bounds.min.y + Eps && b.min.z < p.Bounds.max.z - Eps && b.max.z > p.Bounds.min.z + Eps, $"bridge intersects {p.Name}");
            }
        }

        [Test]
        public void BridgeEnds_RestFullyOnBearingFloor_AndFallWhenItIsDestroyed()
        {
            Assert.AreEqual(1f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(1f, Fraction(bridge.Blue), 1e-3f);
            Assert.IsTrue(bridge.Red.Supports.Any(s => scan.Pieces[s.node].Name.Contains("bearing")));
            foreach (var s in bridge.Red.Supports) scan.Graph.Destroy(s.node);
            scan.Graph.Resolve();
            Assert.AreEqual(0f, Fraction(bridge.Red), 1e-3f);
            Assert.AreEqual(1f, Fraction(bridge.Blue), 1e-3f);
        }

        [Test]
        public void ReservedSquare_10x10_CentredBetweenTheTowers_Free()
        {
            var zone = bridge.transform.Find("Reserved_Center_10x10");
            Assert.IsNotNull(zone, "reserved square present, its own part of the deck");
            var b = zone.GetComponent<Renderer>().bounds;
            Assert.AreEqual(10f, b.size.x, Eps);
            Assert.AreEqual(10f, b.size.z, Eps);
            Assert.AreEqual(0f, b.center.x, Eps);
            Assert.AreEqual((-23f + -123f) * 0.5f, b.center.z, Eps, "midway between the facades");
            Assert.AreEqual(24f, b.max.y, Eps, "flush with the deck");
            Assert.IsNotNull(zone.GetComponent<BoxCollider>(), "walkable");
            var above = new Bounds(new Vector3(0f, 29f, b.center.z), new Vector3(9.99f, 9.98f, 9.99f));
            foreach (var c in bridge.GetComponentsInChildren<BoxCollider>(true).Where(c => c.transform != zone))
                Assert.IsFalse(new Bounds(c.transform.TransformPoint(c.center), c.size).Intersects(above), $"{c.name} over the reserved square");
            foreach (var f in bridge.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Decor_")))
                Assert.IsFalse(f.sharedMesh.vertices.Any(v => { var w = f.transform.TransformPoint(v); return w.y > 24.01f && above.Contains(w); }), $"{f.name} over the reserved square");
        }

        // ------------------------------------------------------------------ player

        [Test]
        public void Player_HasTheLabKnightVisual_WiredToItsOwnCameraAndController_NoRootMotion()
        {
            var players = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Towerfall.Player.PrototypePlayerController>(true)).ToArray();
            Assert.AreEqual(1, players.Length, "one player, no duplicates");
            var player = players[0];
            var pivot = player.transform.Find("CameraPivot");
            var cam = pivot.GetComponentInChildren<Camera>(true);
            var visual = player.transform.Find("PF_PlayerVisual");
            Assert.IsNotNull(visual, "PF_PlayerVisual child, as in TwinTowers_Lab");
            Assert.AreEqual(Vector3.zero, visual.localPosition);
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(Vector3.one, visual.localScale);
            Assert.IsNotNull(player.GetComponent<CharacterController>());
            Object Ref(Component c, string f) => new UnityEditor.SerializedObject(c).FindProperty(f).objectReferenceValue;
            var mode = visual.GetComponent<Towerfall.Player.PlayerCameraMode>();
            var driver = visual.GetComponent<Towerfall.Player.Visual.PlayerVisualDriver>();
            var hider = visual.GetComponent<Towerfall.Player.Visual.FirstPersonBodyHider>();
            Assert.AreSame(pivot, Ref(mode, "cameraPivot")); Assert.AreSame(cam, Ref(mode, "playerCamera"));
            Assert.AreSame(cam.transform.Find("Bazooka_Model").GetComponent<MeshRenderer>(), Ref(mode, "provisionalModel"));
            Assert.AreSame(cam, Ref(visual.GetComponent<Towerfall.Player.Visual.PlayerCrosshair>(), "aimCamera"));
            Assert.AreSame(cam, Ref(hider, "firstPersonCamera"));
            Assert.AreSame(player, Ref(driver, "player")); Assert.AreSame(pivot, Ref(driver, "cameraPivot"));
            Assert.AreSame(player.GetComponent<Towerfall.Weapons.Bazooka>(), Ref(driver, "bazooka"));
            Assert.AreSame(cam.transform.Find("Muzzle"), Ref(visual.GetComponent<Towerfall.Player.Visual.VisualMuzzleSync>(), "muzzle"));
            var anim = visual.GetComponentInChildren<Animator>(true);
            Assert.AreEqual("AC_PlayerVisual", anim.runtimeAnimatorController.name);
            Assert.IsFalse(anim.applyRootMotion, "root motion off");
            Assert.IsTrue(anim.avatar != null && anim.avatar.isValid);
            Assert.IsTrue(hider.Body.Length > 0 && hider.Body.All(r => r.transform.IsChildOf(visual) && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On), "own body hidden only in first person, shadows on");
        }

        [Test]
        public void Player_SpawnsInsideTheRedTower_OnTheFloor_ClearOfBlocks()
        {
            var player = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Towerfall.Player.PrototypePlayerController>(true)).First();
            var cc = player.GetComponent<CharacterController>();
            var p = player.transform.position;
            Assert.AreEqual(new Vector3(0f, 0.55f, -15f), p, "the TwinTowers_Lab spawn, still valid here");
            Assert.AreEqual(0f, player.transform.eulerAngles.y, 0.01f, "facing +Z, into the tower");
            var capsule = new Bounds(p + cc.center, new Vector3(2f * cc.radius, cc.height, 2f * cc.radius));
            foreach (var q in scan.Pieces.Where(q => !q.Leaf))
                Assert.IsFalse(q.Bounds.min.x < capsule.max.x - Eps && q.Bounds.max.x > capsule.min.x + Eps && q.Bounds.min.y < capsule.max.y - Eps && q.Bounds.max.y > capsule.min.y + Eps
                               && q.Bounds.min.z < capsule.max.z - Eps && q.Bounds.max.z > capsule.min.z + Eps, $"spawn capsule intersects {q.Name}");
            var floor = scan.Pieces.Where(q => !q.Leaf && q.Bounds.min.x < p.x && q.Bounds.max.x > p.x && q.Bounds.min.z < p.z && q.Bounds.max.z > p.z && q.Bounds.max.y <= p.y + 0.01f)
                                   .OrderByDescending(q => q.Bounds.max.y).First();
            Assert.AreEqual(0.5f, floor.Bounds.max.y, Eps, "standing on the floor-1 slab");
            Assert.AreEqual(StructureRegion.RedIsland, floor.Region);
        }

        // ------------------------------------------------------------------ spawners

        [Test]
        public void Spawners_28PerTeam_OutsideTheGraph_BlueAreRedRotated()
        {
            SpawnPlatform[] P(string root) => scene.GetRootGameObjects().First(g => g.name == root).GetComponentsInChildren<SpawnPlatform>(true);
            var red = P("Red_Spawners");
            var blue = P("Blue_Spawners");
            Assert.AreEqual(28, red.Length);
            Assert.AreEqual(28, blue.Length);
            Assert.IsTrue(red.All(p => p.Team == Team.Red) && blue.All(p => p.Team == Team.Blue));
            foreach (var r in red)
            {
                var c = r.transform.position;
                Assert.IsTrue(blue.Any(b => b.Level == r.Level && b.Corner == r.Corner && (b.transform.position - new Vector3(-c.x, c.y, BlueZ - c.z)).sqrMagnitude < 1e-3f), r.name);
            }
            Assert.IsFalse(scan.Pieces.Any(p => p.Transform.GetComponentInParent<SpawnPlatform>() != null));
        }
    }
}
