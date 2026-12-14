using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Player;
using Towerfall.Spawners;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Towerfall > Verify Twin Towers Definitivo: graph (supported, anchors, stair links, no overlaps,
    /// destruction grid), dimensions (width -20 %, same depth and heights, 100 units between the facing
    /// facades), blue = red turned 180 degrees, counts = generator, toy-plastic TT_ materials on the towers
    /// and original materials on the islands, spawn platforms, roof accesses, the 10-wide indestructible
    /// bridge resting fully on both bearing floors and its free reserved 10 x 10 square.
    /// Writes Logs/TwinTowersDefinitivoReport.txt. Only reads the scene.
    /// </summary>
    public static class TwinTowersDefinitivoVerifier
    {
        const float Eps = 0.02f;
        public const string ReportPath = "Logs/TwinTowersDefinitivoReport.txt";

        [MenuItem("Towerfall/Verify Twin Towers Definitivo")]
        public static void RunFromMenu()
        {
            bool ok = Run();
            EditorUtility.DisplayDialog("Towerfall", ok ? "All checks passed." : "Some checks failed (see Logs/TwinTowersDefinitivoReport.txt).", "OK");
        }

        public static Vector3 RedToBlue(Vector3 p) => new(-p.x, p.y, TowerPlacement.DefinitiveBlueZ - p.z);

        static bool Overlap(Bounds a, Bounds b) =>
            a.min.x < b.max.x - Eps && a.max.x > b.min.x + Eps && a.min.y < b.max.y - Eps && a.max.y > b.min.y + Eps &&
            a.min.z < b.max.z - Eps && a.max.z > b.min.z + Eps;

        public static bool Run()
        {
            var scene = SceneManager.GetSceneByPath(TwinTowersDefinitivoBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(TwinTowersDefinitivoBuilder.ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);
            var spec = TwinTowersDefinitivoBuilder.Spec;

            var sb = new StringBuilder();
            int failed = 0;
            void Check(string label, bool ok, string detail)
            {
                if (!ok) failed++;
                sb.AppendLine($"[{(ok ? "OK" : "FAIL")}] {label}: {detail}");
            }
            bool Near(float a, float b) => Mathf.Abs(a - b) < Eps;
            bool NearV(Vector3 a, Vector3 b) => Near(a.x, b.x) && Near(a.y, b.y) && Near(a.z, b.z);
            bool Under(Transform t, string g) { for (; t != null; t = t.parent) if (t.name == g) return true; return false; }
            Bounds Enc(IEnumerable<PieceRecord> ps) { var l = ps.ToList(); var b = l[0].Bounds; foreach (var p in l) b.Encapsulate(p.Bounds); return b; }

            var table = AssetDatabase.LoadAssetAtPath<BlockMaterialTable>("Assets/_Towerfall/Data/Destruction/BlockMaterials.asset");
            var scan = StructureSceneScanner.Scan(root, table);
            var all = scan.Pieces;
            var red = all.Where(p => p.Region == StructureRegion.RedIsland).ToArray();
            var blue = all.Where(p => p.Region == StructureRegion.BlueIsland).ToArray();

            // ------------------------------------------------------------------ graph
            var warnings = scan.Warnings.Where(w => w != "Group 'Central_Bridge' not found.").ToList();
            Check("Scan warnings", warnings.Count == 0, warnings.Count == 0 ? "only the expected missing bridge group" : string.Join(" | ", warnings.Take(5)));
            Check("Supported at start", scan.UnsupportedAtStart == 0, $"{scan.UnsupportedAtStart} pieces without a path to an anchor");
            Check("Anchors 20 + 20", scan.AnchorCount[0] == 20 && scan.AnchorCount[1] == 20, $"red {scan.AnchorCount[0]}, blue {scan.AnchorCount[1]}");
            int expectedLinks = 2 * spec.Flights.Sum(f => f.Steps - 1);
            Check("Stair flights linked", scan.StairLinks == expectedLinks, $"{scan.StairLinks} links (expected {expectedLinks})");
            var layoutRed = RedTowerLayout.Build(spec, Team.Red, true);
            Check("Pieces = generator", red.Length == layoutRed.Count && blue.Length == layoutRed.Count,
                  $"red {red.Length} ({red.Count(p => !p.Leaf)} structural), blue {blue.Length} ({blue.Count(p => !p.Leaf)} structural), generator {layoutRed.Count}; total {all.Length}; graph {scan.Graph.NodeCount} nodes in {scan.BuildMilliseconds:0} ms");

            // Structural overlaps (the graph builder already refuses overlapping nodes; double check with bounds).
            var solid = all.Where(p => !p.Leaf).ToArray();
            int overlaps = 0;
            var cellsOf = new Dictionary<(int, int, int), List<int>>();
            for (int i = 0; i < solid.Length; i++)
            {
                var b = solid[i].Bounds;
                for (int x = Mathf.FloorToInt(b.min.x / 4f); x <= Mathf.FloorToInt((b.max.x - 0.01f) / 4f); x++)
                for (int y = Mathf.FloorToInt(b.min.y / 4f); y <= Mathf.FloorToInt((b.max.y - 0.01f) / 4f); y++)
                for (int z = Mathf.FloorToInt(b.min.z / 4f); z <= Mathf.FloorToInt((b.max.z - 0.01f) / 4f); z++)
                {
                    if (!cellsOf.TryGetValue((x, y, z), out var l)) cellsOf[(x, y, z)] = l = new List<int>();
                    foreach (int j in l) if (Overlap(solid[j].Bounds, b)) overlaps++;
                    l.Add(i);
                }
            }
            Check("No overlapping structural pieces", overlaps == 0, $"{overlaps} overlapping pairs (cell-counted)");
            static bool OnGrid(float v, float step) => Mathf.Abs(v / step - Mathf.Round(v / step)) < 0.02f;
            int offGrid = solid.Count(p => !OnGrid(p.Bounds.min.x, 1f) || !OnGrid(p.Bounds.min.z, 1f) || !OnGrid(p.Bounds.min.y, 0.5f)
                                           || !OnGrid(p.Bounds.size.x, 1f) || !OnGrid(p.Bounds.size.z, 1f) || !OnGrid(p.Bounds.size.y, 0.5f));
            Check("Destruction grid (1 x 0.5 x 1)", offGrid == 0, $"{offGrid} structural pieces off the grid");
            var index = new Dictionary<PieceRecord, int>();
            for (int i = 0; i < all.Length; i++) index[all[i]] = i;
            int orphans = all.Where(r => r.Leaf).Count(r => !scan.Graph.Neighbors(index[r]).ToArray().Any(n => !all[n].Leaf));
            Check("Every decoration hangs from a structural piece", orphans == 0, $"{orphans} decorations without support");
            int big = solid.Count(p => p.Kind is "FloorA" or "FloorB" && Near(p.Bounds.size.x * p.Bounds.size.z, 8f));
            int small = solid.Count(p => p.Kind is "FloorA" or "FloorB" && Near(p.Bounds.size.x * p.Bounds.size.z, 4f) && p.Bounds.size.y < 0.6f);
            Check("4 x 2 slabs", big > 0, $"{big} slabs 4 x 2, {small} slabs 2 x 2 (fillers + bearing floor), both towers");

            // ------------------------------------------------------------------ blue = red rotated
            var blueByName = blue.ToDictionary(p => p.Name);
            int missing = 0, misplaced = 0;
            foreach (var r in red)
            {
                string bn = r.Name.StartsWith("B_RoofBlockRed_") ? "B_RoofBlock_" + r.Name.Substring("B_RoofBlockRed_".Length) : r.Name;
                if (!blueByName.TryGetValue(bn, out var b)) { missing++; continue; }
                if (!NearV(b.Bounds.center, RedToBlue(r.Bounds.center)) || !NearV(b.Bounds.size, r.Bounds.size)) misplaced++;
            }
            Check($"Blue = red rotated 180 deg about (0, *, {TowerPlacement.DefinitiveBlueZ / 2f})", missing == 0 && misplaced == 0, $"{missing} missing, {misplaced} misplaced");

            // ------------------------------------------------------------------ dimensions
            bool WallOf(PieceRecord p, int f) => !p.Leaf && p.Transform.parent != null && p.Transform.parent.name == "Walls" && Under(p.Transform, $"Floor_{f}");
            var low = Enc(red.Where(p => WallOf(p, 1)));
            var up = Enc(red.Where(p => WallOf(p, 6)));
            Check("Width -20 %, depth kept", Near(low.size.x, 32f) && Near(low.size.z, 40f) && Near(up.size.x, 38f) && Near(up.size.z, 46f) && Near(low.center.x, 0f),
                  $"floors 1-4 {low.size.x:0.##} x {low.size.z:0.##} (was 40 x 40), floors 5-6 {up.size.x:0.##} x {up.size.z:0.##} (was 46 x 46), axis x {low.center.x:0.##}");
            var redTop = Enc(red.Where(p => !p.Leaf && Under(p.Transform, "Red_Tower")));
            var flag = Enc(red.Where(p => p.Kind == "Flag"));
            Check("Heights kept", Near(redTop.max.y, RedTowerLayout.RoofTop) && Mathf.Abs(flag.max.y - 59.02f) < 0.1f,
                  $"pyramid tip {redTop.max.y:0.##} (expected {RedTowerLayout.RoofTop}), flag top {flag.max.y:0.##}");
            var blueUp = Enc(blue.Where(p => WallOf(p, 6)));
            var blueLow = Enc(blue.Where(p => WallOf(p, 1)));
            float gap = TwinTowersDefinitivoBuilder.FacadeGap;
            Check("Facades: 100 free between the facing floor-5/6 facades (lower floors 106)", Near(up.min.z - blueUp.max.z, gap) && Near(low.min.z - blueLow.max.z, gap + 6f),
                  $"floor 6: red z {up.min.z:0.##}, blue z {blueUp.max.z:0.##}; lower: {low.min.z - blueLow.max.z:0.##}");
            var pyr = Enc(red.Where(p => p.Kind is "RoofBlock" or "RoofBlockRed"));
            Check("Pyramid unchanged (24 x 24), hatches beside it", Near(pyr.size.x, 24f) && Near(pyr.size.z, 24f), $"pyramid x {pyr.min.x:0.##}..{pyr.max.x:0.##}, z {pyr.min.z:0.##}..{pyr.max.z:0.##}");

            // roof accesses: ladder volume free of structure, hatch open, no pyramid over it
            var ladders = red.Where(p => p.Kind == "Ladder").ToArray();
            // The ladder bounds reach the roof slab tile at the hatch edge it hangs from (same as the original
            // tower); any other structural piece inside the ladder volume would block the climb.
            int ladderHits = ladders.Sum(l => solid.Count(s => Overlap(s.Bounds, l.Bounds) && !(s.Transform.parent != null && s.Transform.parent.name == "Slab")));
            int hatchCovered = 0;
            foreach (var place in new[] { TwinTowersDefinitivoBuilder.Red, TwinTowersDefinitivoBuilder.Blue })
                foreach (var h in spec.Accesses)
                {
                    var hb = new Bounds(place.ToWorld(new Vector3((h.HatchX0 + h.HatchX1) * 0.5f, RedTowerLayout.RoofSlabBottom + 1.5f, (h.HatchZ0 + h.HatchZ1) * 0.5f)),
                                        new Vector3(h.HatchX1 - h.HatchX0, 3f, h.HatchZ1 - h.HatchZ0));
                    hatchCovered += solid.Count(s => Overlap(s.Bounds, hb));
                }
            Check("Roof accesses: 2 ladders clear of the structure", ladders.Length == 2 && ladderHits == 0 && hatchCovered == 0,
                  $"{ladders.Length} ladders, {ladderHits} structural pieces inside a ladder volume (besides the roof tile it hangs from), {hatchCovered} pieces in the 4 hatches (roof slab to 3 above)");

            // ------------------------------------------------------------------ materials
            static IEnumerable<Material> Mats(PieceRecord p) => p.Transform.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null);
            var towerPieces = all.Where(p => Under(p.Transform, "Red_Tower") || Under(p.Transform, "Blue_Tower")).ToArray();
            var islandPieces = all.Where(p => Under(p.Transform, "Red_Terrain") || Under(p.Transform, "Blue_Terrain")).ToArray();
            int towerOld = towerPieces.Count(p => Mats(p).Any(m => m.name.StartsWith("M_RT_")));
            int islandOther = islandPieces.Count(p => Mats(p).Any(m => !m.name.StartsWith("M_RT_Island")));
            var brickTex = new[] { "T_Wall_A", "T_Wall_B", "T_Wall_C", "T_Wall_D", "T_Wall_Half", "T_Column", "T_Roof", "T_Gold" };
            int towerBrick = towerPieces.Count(p => Mats(p).Any(m => m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null && brickTex.Contains(m.GetTexture("_BaseMap").name)));
            int redOnBlue = blue.Count(p => Mats(p).Any(m => m.name.Contains("_Red_"))), blueOnRed = red.Count(p => Mats(p).Any(m => m.name.Contains("_Blue_")));
            Check("Towers: TT_ materials only; islands: original materials", towerOld == 0 && towerBrick == 0 && islandOther == 0,
                  $"{towerOld} tower pieces with RT_ materials, {towerBrick} with an original brick texture, {islandOther} island pieces with non-island materials");
            var wallPieces = towerPieces.Where(p => !p.Leaf && p.Kind.StartsWith("Wall")).ToArray();
            int plasticWalls = wallPieces.Count(p => Mats(p).Any(m => m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null && m.GetTexture("_BaseMap").name == "T_TT_PlasticAtlas"));
            int quoins = wallPieces.Count(p => Mats(p).Any(m => m.name.Contains("Quoin")));
            Check("Toy plastic bricks on every wall block", plasticWalls == wallPieces.Length && wallPieces.Length > 0 && quoins > 0,
                  $"{plasticWalls}/{wallPieces.Length} wall blocks with the plastic brick atlas; {quoins} corner blocks");
            Check("Team materials", redOnBlue == 0 && blueOnRed == 0, $"{redOnBlue} blue pieces with red materials, {blueOnRed} red pieces with blue materials");

            // ------------------------------------------------------------------ spawners
            SpawnPlatform[] Platforms(string rootName) =>
                scene.GetRootGameObjects().FirstOrDefault(g => g.name == rootName)?.GetComponentsInChildren<SpawnPlatform>(true) ?? Array.Empty<SpawnPlatform>();
            var redSp = Platforms(TwinTowersDefinitivoBuilder.RedSpawnersRoot);
            var blueSp = Platforms(TwinTowersDefinitivoBuilder.BlueSpawnersRoot);
            Check("Spawners 28 + 28, separated by team", redSp.Length == 28 && blueSp.Length == 28 && redSp.All(p => p.Team == Team.Red) && blueSp.All(p => p.Team == Team.Blue),
                  $"red {redSp.Length}, blue {blueSp.Length}");
            int spMismatch = redSp.Count(r => !blueSp.Any(b => b.Level == r.Level && b.Corner == r.Corner && NearV(b.transform.position, RedToBlue(r.transform.position))));
            Check("Blue spawners = red ones rotated", spMismatch == 0, $"{spMismatch} without a rotated counterpart");
            int spOff = 0, spHit = 0, spUnsupported = 0, spNoRoom = 0;
            var solidBounds = solid.Select(s => s.Bounds).ToArray();
            foreach (var sp in redSp.Concat(blueSp))
            {
                var place = sp.Team == Team.Red ? TwinTowersDefinitivoBuilder.Red : TwinTowersDefinitivoBuilder.Blue;
                var c = sp.transform.position;
                if (!NearV(c, place.ToWorld(RedTowerSpawners.LocalCenter(spec, sp.Level, sp.Corner)))) spOff++;
                var pb = new Bounds(c, RedTowerSpawners.PlatformSize);
                float baseY = pb.min.y;
                if (solidBounds.Any(b => b.min.x < pb.max.x - Eps && b.max.x > pb.min.x + Eps && b.min.z < pb.max.z - Eps && b.max.z > pb.min.z + Eps
                                         && b.min.y < pb.max.y - Eps && b.max.y > pb.min.y + 0.01f)) spHit++;
                bool Sup(float x, float z) => solidBounds.Any(b => Mathf.Abs(b.max.y - (baseY - 0.002f)) < 0.01f && x > b.min.x && x < b.max.x && z > b.min.z && z < b.max.z);
                if (!(Sup(c.x, c.z) && Sup(pb.min.x + 0.1f, pb.min.z + 0.1f) && Sup(pb.max.x - 0.1f, pb.min.z + 0.1f) && Sup(pb.min.x + 0.1f, pb.max.z - 0.1f) && Sup(pb.max.x - 0.1f, pb.max.z - 0.1f))) spUnsupported++;
                float top = pb.max.y;
                if (solidBounds.Any(b => b.min.y < top + 2.2f && b.max.y > top + Eps && b.min.x < c.x + 0.6f && b.max.x > c.x - 0.6f && b.min.z < c.z + 0.6f && b.max.z > c.z - 0.6f)) spNoRoom++;
            }
            Check("Spawners on the layout, on intact floor, clear, with head room", spOff == 0 && spHit == 0 && spUnsupported == 0 && spNoRoom == 0,
                  $"{spOff} off the layout, {spHit} intersecting structure, {spUnsupported} not fully on slab tops, {spNoRoom} without 2.2 head room");
            var redSvc = scene.GetRootGameObjects().First(g => g.name == TwinTowersDefinitivoBuilder.RedSpawnersRoot).GetComponent<RespawnService>();
            var player = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<PrototypePlayerController>(true)).First(c => c != null);
            Check("Lab player is red, on the red service", player.RespawnService == redSvc && player.GetComponent<TeamMember>().Team == Team.Red, "");

            // ------------------------------------------------------------------ player + visual character
            {
                var players = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PrototypePlayerController>(true)).ToArray();
                var pivot = player.transform.Find("CameraPivot");
                var cam = pivot != null ? pivot.GetComponentInChildren<Camera>(true) : null;
                var visual = player.transform.Find("PF_PlayerVisual");
                var src = visual != null ? PrefabUtility.GetCorrespondingObjectFromSource(visual.gameObject) : null;
                bool isPrefab = src != null && AssetDatabase.GetAssetPath(src) == TwinTowersDefinitivoBuilder.PlayerVisualPrefab;
                Check("Player: one Prototype_Player with CharacterController, camera and PF_PlayerVisual child", players.Length == 1 && player.GetComponent<CharacterController>() != null
                      && cam != null && visual != null && isPrefab && visual.localPosition == Vector3.zero && visual.localRotation == Quaternion.identity && visual.localScale == Vector3.one,
                      $"{players.Length} players; visual {(visual != null ? visual.name : "missing")} (prefab {isPrefab}) local {visual?.localPosition} {visual?.localEulerAngles} scale {visual?.localScale}");
                if (visual != null && cam != null)
                {
                    UnityEngine.Object Ref(Component c, string field) => new SerializedObject(c).FindProperty(field).objectReferenceValue;
                    var mode = visual.GetComponent<PlayerCameraMode>();
                    var drv = visual.GetComponent<Towerfall.Player.Visual.PlayerVisualDriver>();
                    var hider = visual.GetComponent<Towerfall.Player.Visual.FirstPersonBodyHider>();
                    bool refs = Ref(mode, "cameraPivot") == pivot && Ref(mode, "playerCamera") == cam && Ref(mode, "provisionalModel") == cam.transform.Find("Bazooka_Model").GetComponent<MeshRenderer>()
                                && Ref(visual.GetComponent<Towerfall.Player.Visual.PlayerCrosshair>(), "aimCamera") == cam && Ref(hider, "firstPersonCamera") == cam
                                && Ref(drv, "player") == player && Ref(drv, "bazooka") == player.GetComponent<Towerfall.Weapons.Bazooka>() && Ref(drv, "cameraPivot") == pivot
                                && Ref(visual.GetComponent<Towerfall.Player.Visual.VisualMuzzleSync>(), "muzzle") == cam.transform.Find("Muzzle");
                    int overrides = PrefabUtility.GetPropertyModifications(visual.gameObject).Count(m => m.objectReference != null);
                    Check("Visual wired like TwinTowers_Lab (9 scene references)", refs && overrides == 9, $"references ok {refs}, {overrides} reference overrides");
                    var anim = visual.GetComponentInChildren<Animator>(true);
                    Check("Animator: AC_PlayerVisual, root motion off", anim != null && anim.runtimeAnimatorController != null && anim.runtimeAnimatorController.name == "AC_PlayerVisual"
                          && !anim.applyRootMotion && anim.avatar != null && anim.avatar.isValid,
                          $"controller {anim?.runtimeAnimatorController?.name}, avatar {anim?.avatar?.name}, root motion {anim?.applyRootMotion}, culling {anim?.cullingMode}");
                    var body = hider.Body;
                    Check("Body hidden only from its own camera (FirstPersonBodyHider), shadows on", body != null && body.Length > 0 && body.All(r => r != null && r.transform.IsChildOf(visual)
                          && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On),
                          $"{body?.Length} body renderers ({string.Join(", ", body?.Select(r => r ? r.name + " " + r.shadowCastingMode : "null") ?? new string[0])}), camera {Ref(hider, "firstPersonCamera")?.name}");
                }
                // Spawn: capsule (radius 0.4, height 1.8, skin 0.05) clear of every structural piece, standing on floor, inside the red tower.
                var cc = player.GetComponent<CharacterController>();
                var p0 = player.transform.position;
                var capsule = new Bounds(p0 + cc.center, new Vector3(2f * cc.radius, cc.height, 2f * cc.radius));
                int inside = solid.Count(q => Overlap(q.Bounds, capsule));
                var floorUnder = solid.Where(q => q.Bounds.min.x < p0.x && q.Bounds.max.x > p0.x && q.Bounds.min.z < p0.z && q.Bounds.max.z > p0.z && q.Bounds.max.y <= p0.y + 0.01f)
                                      .OrderByDescending(q => q.Bounds.max.y).FirstOrDefault();
                float gapBelow = floorUnder != null ? p0.y - floorUnder.Bounds.max.y : 99f;
                bool inRed = low.min.x < p0.x && low.max.x > p0.x && low.min.z < p0.z && low.max.z > p0.z;
                Check("Spawn safe: inside the red tower, on the floor-1 slab, clear of blocks", inside == 0 && gapBelow < 0.1f && gapBelow >= 0f && inRed && Near(player.transform.eulerAngles.y, 0f),
                      $"position {p0:F2} facing +Z (yaw {player.transform.eulerAngles.y:0}); {inside} blocks intersecting the capsule; floor {floorUnder?.Name} top {floorUnder?.Bounds.max.y:0.##} ({gapBelow:0.00} below the feet)");
            }
            var systems = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpawnPlatformPhysics>(true)).ToArray();
            int notOnce = redSp.Concat(blueSp).Count(p => SpawnPlatformPhysics.ManagerCount(p, systems) != 1);
            Check("Each spawner handled by exactly one physics system", systems.Length == 2 && notOnce == 0, $"{systems.Length} systems, {notOnce} not handled once");

            // ------------------------------------------------------------------ bridge
            var bridgeGo = scene.GetRootGameObjects().FirstOrDefault(g => g.name == TwinBridgeBuilder.RootName);
            var bridge = bridgeGo != null ? bridgeGo.GetComponent<Towerfall.Bridge.TowerBridge>() : null;
            Check("Bridge present, outside Towerfall_Map", bridge != null, TwinBridgeBuilder.RootName);
            if (bridge != null)
            {
                int env = LayerMask.NameToLayer("Environment");
                var cols = bridgeGo.GetComponentsInChildren<Collider>(true);
                var bodies = bridgeGo.GetComponentsInChildren<Rigidbody>(true);
                bool notInGraph = !all.Any(p => p.Transform.IsChildOf(bridgeGo.transform));
                Check("Bridge indestructible: one body, not in the graph", bodies.Length == 1 && bodies[0].isKinematic && cols.Length == 9 && notInGraph &&
                      bridgeGo.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == env),
                      $"{bodies.Length} Rigidbody (kinematic {bodies.FirstOrDefault()?.isKinematic}, mass {bodies.FirstOrDefault()?.mass:0}), {cols.Length} colliders (deck x3, ends x2, railings x4), not scanned: {notInGraph}");
                float floor6 = RedTowerLayout.FloorTop(6);
                var deckCols = cols.Where(c => !c.name.StartsWith("Rail_")).ToArray();
                Bounds CB(Collider c) => new(c.transform.TransformPoint(((BoxCollider)c).center), ((BoxCollider)c).size);
                var cb = cols.Select(CB).ToArray();
                var db = deckCols.Select(CB).ToArray();
                var vis = bridgeGo.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                var deckAll = db[0]; foreach (var b in db) deckAll.Encapsulate(b);
                float w = TwinTowersDefinitivoBuilder.BridgeWidth;
                Check("Bridge 10 wide, deck flush with floor 6", Near(vis.size.x, w) && Near(vis.center.x, 0f) && db.All(b => Near(b.max.y, floor6)) && Near(deckAll.size.x, w - 2f * TwinBridgeBuilder.SideClearance),
                      $"visible x {vis.min.x:0.##}..{vis.max.x:0.##} ({vis.size.x:0.##}), deck collider {deckAll.size.x:0.##} wide, deck tops {string.Join(", ", db.Select(b => b.max.y.ToString("0.##")).Distinct())}");
                Bounds RB(string n) => bridgeGo.transform.Find(n).GetComponent<Renderer>().bounds;
                var spanR = RB("Span_Red"); var spanB = RB("Span_Blue"); var zone = RB(PlasticBridgeBuilder.ReservedName);
                float spanLen = spanR.max.z - spanB.min.z;
                Check("Bridge length: 100 between the facades + 4 into each tower", Near(spanLen, gap) && Near(spanR.max.z, up.min.z) && Near(spanB.min.z, blueUp.max.z) && Near(vis.size.z, gap + 8f),
                      $"span z {spanB.min.z:0.##}..{spanR.max.z:0.##} ({spanLen:0.##}), total {vis.size.z:0.##} (z {vis.min.z:0.##}..{vis.max.z:0.##})");
                float midZ = (up.min.z + blueUp.max.z) * 0.5f;
                var above = new Bounds(new Vector3(0f, floor6 + 5f, midZ), new Vector3(w - 0.01f, 10f - 0.02f, PlasticBridgeBuilder.ReservedSize - 0.01f));
                int colsAbove = cols.Count(c => c.name != PlasticBridgeBuilder.ReservedName && CB(c).Intersects(above));
                // Decoration meshes are merged: test their vertices above the deck.
                int decoVerts = bridgeGo.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Decor_"))
                    .Sum(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v)).Count(v => v.y > floor6 + 0.01f && above.Contains(v)));
                Check("Reserved 10 x 10 square centred on the bridge, free", Near(zone.size.x, 10f) && Near(zone.size.z, 10f) && Near(zone.center.z, midZ) && Near(zone.center.x, 0f) && Near(zone.max.y, floor6) && colsAbove == 0 && decoVerts == 0,
                      $"square x {zone.min.x:0.##}..{zone.max.x:0.##}, z {zone.min.z:0.##}..{zone.max.z:0.##} (centre {zone.center.z:0.##}, midpoint between the facades {midZ:0.##}), top {zone.max.y:0.##}; {colsAbove} colliders and {decoVerts} decoration vertices above it");
                int hits = solid.Count(p => cb.Any(b => Overlap(b, p.Bounds)));
                Check("Bridge does not intersect the towers", hits == 0, $"{hits} structural pieces intersecting it");
                var connected = scan.Graph.ComputeSupportFull();
                string ends = "";
                bool full = true;
                foreach (var e in new[] { bridge.Red, bridge.Blue })
                {
                    Towerfall.Bridge.TowerBridge.FindSupports(scan, e);
                    float f = Towerfall.Bridge.TowerBridge.SupportedFraction(scan.Graph, e, connected);
                    full &= Near(f, 1f);
                    ends += $"{e.Name}: {e.Supports.Count} pieces, {f:P0}; ";
                }
                Check("Both ends rest fully on connected structural floor (aligned supports, no gaps)", full, ends);
                float redInner = up.min.z + 1f, blueInner = blueUp.max.z - 1f;
                int doorBlock = solid.Count(p => p.Bounds.max.y > floor6 + Eps && p.Bounds.min.y < floor6 + 3f - Eps &&
                                                 p.Bounds.min.x < w * 0.5f - Eps && p.Bounds.max.x > -w * 0.5f + Eps && (Near(p.Bounds.max.z, redInner) || Near(p.Bounds.min.z, blueInner)));
                bool balcony = all.Any(p => p.Transform.parent != null && p.Transform.parent.name == "Balconies" && p.Transform.parent.parent.name == "Floor_6");
                Check("Doors 10 wide x 3 high (= bridge), front balconies removed", doorBlock == 0 && !balcony, $"{doorBlock} pieces in the doorways, floor-6 balcony present: {balcony}");
                var isl = bridge.Islands;
                Check("Bridge knows both island terrains", isl.Count == 2 && isl.All(t => t != null && t.name.EndsWith("_Terrain")), string.Join(", ", isl.Select(t => t == null ? "null" : t.name)));
            }

            string header = $"Twin towers definitivo verification - {DateTime.Now:yyyy-MM-dd HH:mm:ss} - {(failed == 0 ? "ALL OK" : failed + " FAILED")}";
            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, header + "\n" + sb);
            if (failed == 0) Debug.Log("[Towerfall] " + header + "\n" + sb);
            else Debug.LogError("[Towerfall] " + header + "\n" + sb);
            return failed == 0;
        }
    }
}
