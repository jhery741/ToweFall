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
    /// Towerfall > Verify Twin Towers Lab: both towers, the blue one being exactly the red one turned
    /// 180 degrees about (0, *, -45); the red one identical to RedTower_Lab; main facades 50 apart;
    /// same heights; 20 + 20 anchors; 28 + 28 spawn platforms kept apart by team; no red material on
    /// the blue tower (and vice versa). Writes Logs/TwinTowersReport.txt. Only reads scenes.
    /// </summary>
    public static class TwinTowersVerifier
    {
        const float Eps = 0.02f;
        public const string ReportPath = "Logs/TwinTowersReport.txt";

        [MenuItem("Towerfall/Verify Twin Towers Lab")]
        public static void RunFromMenu()
        {
            bool ok = Run();
            EditorUtility.DisplayDialog("Towerfall", ok ? "All twin towers checks passed." : "Some twin towers checks failed (see Logs/TwinTowersReport.txt).", "OK");
        }

        /// <summary>Red world position -> where the same piece is in the blue tower.</summary>
        public static Vector3 RedToBlue(Vector3 p) => new(-p.x, p.y, -90f - p.z);

        public static string BlueName(string redName) =>
            redName.StartsWith("B_RoofBlockRed_") ? "B_RoofBlock_" + redName.Substring("B_RoofBlockRed_".Length) : redName;

        public static bool Run()
        {
            var scene = SceneManager.GetSceneByPath(TwinTowersLabBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(TwinTowersLabBuilder.ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);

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

            var table = AssetDatabase.LoadAssetAtPath<BlockMaterialTable>("Assets/_Towerfall/Data/Destruction/BlockMaterials.asset");
            var scan = StructureSceneScanner.Scan(root, table);
            var red = scan.Pieces.Where(p => p.Region == StructureRegion.RedIsland).ToArray();
            var blue = scan.Pieces.Where(p => p.Region == StructureRegion.BlueIsland).ToArray();

            // ------------------------------------------------------------------ graph
            var warnings = scan.Warnings.Where(w => w != "Group 'Central_Bridge' not found.").ToList();
            Check("Scan warnings", warnings.Count == 0, warnings.Count == 0 ? "only the expected missing bridge group" : string.Join(" | ", warnings.Take(5)));
            Check("Supported at start", scan.UnsupportedAtStart == 0, $"{scan.UnsupportedAtStart} unsupported");
            Check("Anchors 20 + 20", scan.AnchorCount[0] == 20 && scan.AnchorCount[1] == 20, $"red {scan.AnchorCount[0]}, blue {scan.AnchorCount[1]}");
            Check("Same number of pieces", red.Length == blue.Length && red.Count(p => !p.Leaf) == blue.Count(p => !p.Leaf),
                  $"red {red.Length} ({red.Count(p => !p.Leaf)} structural), blue {blue.Length} ({blue.Count(p => !p.Leaf)} structural); graph {scan.Graph.NodeCount} nodes built in {scan.BuildMilliseconds:0} ms");

            // ------------------------------------------------- blue = red turned 180 degrees
            var blueByName = blue.ToDictionary(p => p.Name);
            int missing = 0, misplaced = 0, kindMismatch = 0;
            foreach (var r in red)
            {
                if (!blueByName.TryGetValue(BlueName(r.Name), out var b)) { missing++; continue; }
                if (!NearV(b.Bounds.center, RedToBlue(r.Bounds.center)) || !NearV(b.Bounds.size, r.Bounds.size) || b.Leaf != r.Leaf) misplaced++;
                if (!Near(table.GetHp(b.Kind), table.GetHp(r.Kind)) || !Near(table.GetDensity(b.Kind), table.GetDensity(r.Kind)) || b.Anchor != r.Anchor) kindMismatch++;
            }
            Check("Blue = red rotated 180 deg about (0, *, -45)", missing == 0 && misplaced == 0,
                  $"{missing} red pieces without a blue counterpart, {misplaced} misplaced");
            Check("Same health/density/anchors piece by piece", kindMismatch == 0, $"{kindMismatch} mismatches");
            int redNames = blue.Count(p => p.Name.Contains("Red") || p.Transform.GetComponentsInParent<Transform>().Any(t => t.name.StartsWith("Red_")));
            Check("Blue names and groups are neutral/blue", redNames == 0, $"{redNames} blue pieces with 'Red' in their name or hierarchy");

            // ------------------------------------------------- red identical to RedTower_Lab
            {
                var labScene = SceneManager.GetSceneByPath(RedTowerLabBuilder.ScenePath);
                bool opened = !labScene.isLoaded;
                if (opened) labScene = EditorSceneManager.OpenScene(RedTowerLabBuilder.ScenePath, OpenSceneMode.Additive);
                var labRoot = labScene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);
                var lab = StructureSceneScanner.Scan(labRoot, table).Pieces.ToDictionary(p => p.Name);
                // The only allowed differences are the bridge end of floor 6 (door, bearing floor, no balcony).
                var plain = RedTowerLayout.Build(Team.Red, false).Select(x => x.Name).ToHashSet();
                var withEnd = RedTowerLayout.Build(Team.Red, true).Select(x => x.Name).ToHashSet();
                var removed = plain.Except(withEnd).ToHashSet();
                var added = withEnd.Except(plain).ToHashSet();
                int diff = red.Count(r => !added.Contains(r.Name) &&
                                          (!lab.TryGetValue(r.Name, out var l) || !NearV(l.Bounds.center, r.Bounds.center) || !NearV(l.Bounds.size, r.Bounds.size)));
                bool sameSets = lab.Keys.Where(k => !removed.Contains(k)).ToHashSet().SetEquals(red.Select(r => r.Name).Where(n => !added.Contains(n)));
                Check("Red tower = RedTower_Lab except the bridge end", diff == 0 && sameSets && red.Count(r => added.Contains(r.Name)) == added.Count,
                      $"{diff} differences; bridge end: {removed.Count} pieces removed (balcony, door, floor tiles), {added.Count} bearing pieces added");
                if (opened) EditorSceneManager.CloseScene(labScene, true);
            }

            // ------------------------------------------------- facades, heights
            Bounds Enc(IEnumerable<PieceRecord> ps) { var l = ps.ToList(); var b = l[0].Bounds; foreach (var p in l) b.Encapsulate(p.Bounds); return b; }
            bool LowerWall(PieceRecord p) => !p.Leaf && p.Transform.parent != null && p.Transform.parent.name == "Walls" &&
                                             (Under(p.Transform, "Floor_1") || Under(p.Transform, "Floor_2") || Under(p.Transform, "Floor_3") || Under(p.Transform, "Floor_4"));
            var redWalls = Enc(red.Where(LowerWall));
            var blueWalls = Enc(blue.Where(LowerWall));
            float gap = redWalls.min.z - blueWalls.max.z;
            Check("Main facades face each other 50 apart", Near(gap, 50f) && Near(redWalls.center.x, blueWalls.center.x),
                  $"red facade z {redWalls.min.z:0.##}, blue facade z {blueWalls.max.z:0.##}, gap {gap:0.##}");
            var redTop = Enc(red.Where(p => !p.Leaf && Under(p.Transform, "Red_Tower")));
            var blueTop = Enc(blue.Where(p => !p.Leaf && Under(p.Transform, "Blue_Tower")));
            var redFlag = Enc(red.Where(p => p.Kind == "Flag"));
            var blueFlag = Enc(blue.Where(p => p.Kind == "Flag"));
            Check("Same heights", Near(redTop.max.y, blueTop.max.y) && Near(redFlag.max.y, blueFlag.max.y),
                  $"roof tip {redTop.max.y:0.##} / {blueTop.max.y:0.##}, flag {redFlag.max.y:0.##} / {blueFlag.max.y:0.##}");
            var redIsland = Enc(red.Where(p => Under(p.Transform, "Red_Terrain")));
            var blueIsland = Enc(blue.Where(p => Under(p.Transform, "Blue_Terrain")));
            Check("Empty gap between the islands", redIsland.min.z - blueIsland.max.z > 40f,
                  $"{redIsland.min.z - blueIsland.max.z:0.##} units of void between the island tops (no bridge)");

            // ------------------------------------------------- materials
            static bool Uses(PieceRecord p, string token) =>
                p.Transform.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Any(m => m != null && m.name.Contains(token));
            int redOnBlue = blue.Count(p => Uses(p, "_Red_")), blueOnRed = red.Count(p => Uses(p, "_Blue_"));
            int blueAccents = blue.Count(p => Uses(p, "_Blue_"));
            Check("Team materials", redOnBlue == 0 && blueOnRed == 0 && blueAccents > 0,
                  $"{blueAccents} blue pieces with blue accents, {redOnBlue} blue pieces with red materials, {blueOnRed} red pieces with blue materials");

            // ------------------------------------------------- spawn platforms
            SpawnPlatform[] Platforms(string rootName) =>
                scene.GetRootGameObjects().FirstOrDefault(g => g.name == rootName)?.GetComponentsInChildren<SpawnPlatform>(true) ?? Array.Empty<SpawnPlatform>();
            var redSp = Platforms(TwinTowersLabBuilder.RedSpawnersRoot);
            var blueSp = Platforms(TwinTowersLabBuilder.BlueSpawnersRoot);
            Check("Spawners 28 + 28, separated by team", redSp.Length == 28 && blueSp.Length == 28 &&
                  redSp.All(p => p.Team == Team.Red) && blueSp.All(p => p.Team == Team.Blue),
                  $"red root {redSp.Length} (all red: {redSp.All(p => p.Team == Team.Red)}), blue root {blueSp.Length} (all blue: {blueSp.All(p => p.Team == Team.Blue)})");
            int spMismatch = redSp.Count(r => !blueSp.Any(b => b.Level == r.Level && b.Corner == r.Corner && NearV(b.transform.position, RedToBlue(r.transform.position))));
            Check("Blue spawners = red ones rotated", spMismatch == 0, $"{spMismatch} without a rotated counterpart");
            RespawnService Service(string rootName) => scene.GetRootGameObjects().First(g => g.name == rootName).GetComponent<RespawnService>();
            var redSvc = Service(TwinTowersLabBuilder.RedSpawnersRoot);
            var blueSvc = Service(TwinTowersLabBuilder.BlueSpawnersRoot);
            Vector3 Face(RespawnService s) => new SerializedObject(s).FindProperty("facePoint").vector3Value;
            Check("One registry and respawn service per team", redSvc != null && blueSvc != null && redSvc.Registry != blueSvc.Registry
                  && NearV(Face(redSvc), Vector3.zero) && NearV(Face(blueSvc), new Vector3(0f, 0f, -90f)),
                  $"players face their own tower centre: red {Face(redSvc)}, blue {Face(blueSvc)}");
            var player = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<PrototypePlayerController>(true)).First(c => c != null);
            Check("Lab player is red, on the red service", player.RespawnService == redSvc && player.GetComponent<TeamMember>().Team == Team.Red, "");
            Check("Spawners outside the graph", !scan.Pieces.Any(r => r.Transform.GetComponentInParent<SpawnPlatform>() != null), "");
            var systems = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SpawnPlatformPhysics>(true)).ToArray();
            var notOnce = redSp.Concat(blueSp).Where(p => SpawnPlatformPhysics.ManagerCount(p, systems) != 1).ToArray();
            Check("Each spawner handled by exactly one physics system", systems.Length == 2 && notOnce.Length == 0,
                  $"{systems.Length} systems; {notOnce.Length} platforms handled by 0 or 2+ systems" +
                  (notOnce.Length > 0 ? ": " + string.Join(", ", notOnce.Take(4).Select(p => $"{p.name} x{SpawnPlatformPhysics.ManagerCount(p, systems)}")) : ""));

            // ------------------------------------------------------------------ bridge
            {
                var bridgeGo = scene.GetRootGameObjects().FirstOrDefault(g => g.name == TwinBridgeBuilder.RootName);
                var bridge = bridgeGo != null ? bridgeGo.GetComponent<Towerfall.Bridge.TowerBridge>() : null;
                Check("Bridge present, outside Towerfall_Map", bridge != null, TwinBridgeBuilder.RootName);
                if (bridge != null)
                {
                    int env = LayerMask.NameToLayer("Environment");
                    var cols = bridgeGo.GetComponentsInChildren<Collider>(true);
                    var bodies = bridgeGo.GetComponentsInChildren<Rigidbody>(true);
                    bool notInGraph = !scan.Pieces.Any(p => p.Transform.IsChildOf(bridgeGo.transform));
                    Check("Bridge: one body, not in the graph, never damaged", bodies.Length == 1 && bodies[0].isKinematic && cols.Length == 3 &&
                          bridgeGo.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == env) && notInGraph,
                          $"{bodies.Length} Rigidbody (kinematic {bodies.FirstOrDefault()?.isKinematic}), {cols.Length} colliders, Environment layer, not scanned: {notInGraph}");
                    var isl = bridge.Islands;
                    Check("Bridge knows both island terrains (ignored only in free fall)",
                          isl.Count == 2 && isl.All(t => t != null && t.name.EndsWith("_Terrain") && t.IsChildOf(root.transform)),
                          string.Join(", ", isl.Select(t => t == null ? "null" : t.parent.name + "/" + t.name)));
                    float floor6 = RedTowerLayout.FloorTop(6);
                    var cb = cols.Select(c => new Bounds(c.transform.TransformPoint(((BoxCollider)c).center), ((BoxCollider)c).size)).ToArray();
                    Check("Bridge top flush with floor 6 (no step)", cb.All(b => Near(b.max.y, floor6)), $"tops {string.Join(", ", cb.Select(b => b.max.y.ToString("0.##")))} vs floor {floor6}");
                    var all = cb[0]; foreach (var b in cb) all.Encapsulate(b);
                    // red room inner face -22 -> end at -19 (3 inside); blue inner face -68 -> -71
                    var vis = bridgeGo.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                    Check("Ends enter 3 units into each room", Near(vis.max.z, -19f) && Near(vis.min.z, -71f) && Near(vis.size.x, 6f) &&
                          Near(all.size.x, 6f - 2f * TwinBridgeBuilder.SideClearance) && Near(all.max.z, -19f - TwinBridgeBuilder.SideClearance) &&
                          Near(all.min.z, -71f + TwinBridgeBuilder.SideClearance),
                          $"bridge x {vis.min.x:0.##}..{vis.max.x:0.##}, z {vis.min.z:0.##}..{vis.max.z:0.##} (rooms' inner faces at -22 / -68); collider {all.size.x:0.##} wide, z {all.min.z:0.##}..{all.max.z:0.##} ({TwinBridgeBuilder.SideClearance} clearance at sides and tips)");
                    int overlaps = scan.Pieces.Count(p => !p.Leaf && cb.Any(b => b.min.x < p.Bounds.max.x - Eps && b.max.x > p.Bounds.min.x + Eps &&
                                                                                   b.min.y < p.Bounds.max.y - Eps && b.max.y > p.Bounds.min.y + Eps &&
                                                                                   b.min.z < p.Bounds.max.z - Eps && b.max.z > p.Bounds.min.z + Eps));
                    Check("Bridge does not intersect the towers", overlaps == 0, $"{overlaps} structural pieces intersecting it");
                    var connected = scan.Graph.ComputeSupportFull();
                    string Ends() { var s = ""; foreach (var e in new[] { bridge.Red, bridge.Blue }) { Towerfall.Bridge.TowerBridge.FindSupports(scan, e);
                        s += $"{e.Name}: {e.Supports.Count} pieces, {Towerfall.Bridge.TowerBridge.SupportedFraction(scan.Graph, e, connected):P0}; "; } return s; }
                    string ends = Ends();
                    bool full = new[] { bridge.Red, bridge.Blue }.All(e => Near(Towerfall.Bridge.TowerBridge.SupportedFraction(scan.Graph, e, connected), 1f));
                    Check("Both ends rest fully on connected structural floor", full, ends);
                    int doorBlock = scan.Pieces.Count(p => !p.Leaf && p.Bounds.max.y > floor6 + Eps && p.Bounds.min.y < floor6 + 3f - Eps &&
                                                           Mathf.Abs(p.Bounds.center.x) < 3f && (Near(p.Bounds.max.z, -22f) || Near(p.Bounds.min.z, -68f)));
                    bool balcony = scan.Pieces.Any(p => p.Transform.parent != null && p.Transform.parent.name == "Balconies" && p.Transform.parent.parent.name == "Floor_6");
                    Check("Doors 6 wide x 3 high, front balconies removed", doorBlock == 0 && !balcony, $"{doorBlock} pieces in the doorways, floor-6 balcony present: {balcony}");
                }
            }

            string header = $"Twin towers lab verification - {DateTime.Now:yyyy-MM-dd HH:mm:ss} - {(failed == 0 ? "ALL OK" : failed + " FAILED")}";
            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, header + "\n" + sb);
            if (failed == 0) Debug.Log("[Towerfall] " + header + "\n" + sb);
            else Debug.LogError("[Towerfall] " + header + "\n" + sb);
            return failed == 0;
        }
    }
}
