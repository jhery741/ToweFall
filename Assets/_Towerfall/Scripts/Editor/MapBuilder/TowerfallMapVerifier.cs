using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.EditorTools.MapBuilder
{
    /// <summary>
    /// Read-only checks of the generated map: dimensions, floors, stairs, bridge
    /// alignment and red/blue mirror symmetry. Writes Logs/TowerfallMapReport.txt.
    /// </summary>
    public static class TowerfallMapVerifier
    {
        const float Eps = 0.01f;

        [MenuItem("Towerfall/Verify Map")]
        public static void VerifyFromMenu() => Run(true);

        public static bool Run(bool showDialog)
        {
            var sb = new StringBuilder();
            int fails = 0;

            void Check(string label, bool ok, string detail)
            {
                if (!ok) fails++;
                sb.AppendLine($"[{(ok ? "OK" : "FAIL")}] {label}: {detail}");
            }

            var root = SceneManager.GetActiveScene().GetRootGameObjects()
                                   .FirstOrDefault(g => g.name == TowerfallMapBuilder.RootName);
            if (root == null)
            {
                Debug.LogError("[Towerfall] Verify Map: 'Towerfall_Map' not found in the active scene.");
                if (showDialog) EditorUtility.DisplayDialog("Towerfall", "Towerfall_Map not found in the active scene.", "OK");
                return false;
            }
            var map = root.transform;
            sb.AppendLine($"Towerfall map report - scene {SceneManager.GetActiveScene().path}");
            sb.AppendLine();

            // ---------------------------------------------------------- dimensions
            foreach (var team in new[] { "Red", "Blue" })
            {
                float sign = team == "Red" ? -1f : 1f;
                var island = map.Find($"{team}_Island");
                var tower = Pieces(island.Find($"{team}_Tower"), "B_")
                            .Concat(Pieces(island.Find($"{team}_Generator"), "B_"))
                            .Where(t => !t.name.Contains("EntryStep")).ToList();
                var tb = BoundsOf(tower);
                float inner = sign * 10f, outer = sign * 22f;
                Check($"{team} tower bounds", Near(tb.min, new Vector3(Mathf.Min(inner, outer), 0, -6)) &&
                                              Near(tb.max, new Vector3(Mathf.Max(inner, outer), 16, 6)),
                      $"size {Fmt(tb.size)} (expected 12 x 16 x 12), min {Fmt(tb.min)} max {Fmt(tb.max)}");

                var top = Pieces(island.Find($"{team}_Terrain"), "B_")
                          .Where(t => Mathf.Abs(BoundsOf(new[] { t }).max.y) < Eps).ToList();
                var ib = BoundsOf(top);
                Check($"{team} island surface", Mathf.Abs(ib.size.x - 14) < Eps && Mathf.Abs(ib.size.z - 14) < Eps
                                                 && Mathf.Abs(ib.center.x - sign * 16f) < Eps,
                      $"size {ib.size.x:0.##} x {ib.size.z:0.##} (expected 14 x 14), center x {ib.center.x:0.##}");

                for (int n = 1; n <= 4; n++)
                {
                    var floor = Pieces(island.Find($"{team}_Tower/Floor_{n}"), "B_")
                                .Where(t => !t.name.Contains("Step") && !t.name.Contains("PillarCap")).ToList();
                    var fb = BoundsOf(floor);
                    Check($"{team} floor {n} height", Mathf.Abs(fb.min.y - 4 * (n - 1)) < Eps && Mathf.Abs(fb.max.y - 4 * n) < Eps,
                          $"y {fb.min.y:0.##}..{fb.max.y:0.##} (expected {4 * (n - 1)}..{4 * n})");
                }

                var steps = Pieces(island.Find($"{team}_Tower"), "B_StairStep").ToList();
                bool halfHeight = steps.All(s => Mathf.Abs(BoundsOf(new[] { s }).size.y - 0.5f) < Eps);
                Check($"{team} stairs", steps.Count == 48 && halfHeight,
                      $"{steps.Count} steps of 1 x 0.5 x 1 (expected 3 floors x 8 steps x 2 wide = 48)");

                var crystal = Pieces(island.Find($"{team}_Generator"), "P_Crystal").ToList();
                var cb = BoundsOf(crystal);
                Check($"{team} generator crystal", crystal.Count == 1 && cb.max.y <= 16 + Eps && Mathf.Abs(cb.center.x - sign * 16f) < Eps,
                      $"count {crystal.Count}, top y {cb.max.y:0.##}, centre x {cb.center.x:0.##}");

                // ---- interior: cells by local id "x_y_z"
                var cells = Pieces(island.Find($"{team}_Tower"), "B_")
                            .Concat(Pieces(island.Find($"{team}_Generator"), "B_"))
                            .GroupBy(LocalId).ToDictionary(g => g.Key, g => g.First());
                Bounds? Cell(int x, int y, int z) =>
                    cells.TryGetValue($"{x}_{y}_{z}", out var c) ? BoundsOf(new[] { c }) : (Bounds?)null;

                for (int n = 1; n <= 3; n++)
                {
                    var floorSlab = Cell(1, 4 * (n - 1), 6);
                    var ceilingSlab = Cell(1, 4 * n, 6);
                    float floorTop = floorSlab.HasValue ? floorSlab.Value.max.y : -1f;
                    float ceilingBottom = ceilingSlab.HasValue ? ceilingSlab.Value.min.y : -1f;
                    float clear = floorSlab.HasValue && ceilingSlab.HasValue ? ceilingBottom - floorTop : -1f;
                    Check($"{team} floor {n} clear height", Mathf.Abs(clear - 3.5f) < Eps,
                          $"{clear:0.##} (floor {floorTop:0.##} -> ceiling {ceilingBottom:0.##}, expected 3.5)");
                }

                // Stairs: each flight goes from one walking surface to the next (8 x 0.5 = 4).
                for (int n = 1; n <= 3; n++)
                {
                    var flight = BoundsOf(steps.Where(s => s.name.Contains($"_f{n}_")));
                    Check($"{team} stair flight {n}", Mathf.Abs(flight.min.y - (4 * (n - 1) + 1)) < Eps && Mathf.Abs(flight.max.y - (4 * n + 1)) < Eps,
                          $"y {flight.min.y:0.##}..{flight.max.y:0.##} (expected {4 * (n - 1) + 1}..{4 * n + 1})");
                }

                // Head room above every step = distance to the nearest piece above it.
                var solids = Pieces(island.Find($"{team}_Tower"), "B_").Where(t => !t.name.Contains("Step"))
                             .Select(t => BoundsOf(new[] { t })).ToList();
                float minHead = float.MaxValue;
                foreach (var s in steps)
                {
                    var sb2 = BoundsOf(new[] { s });
                    float above = solids.Where(b => Mathf.Abs(b.center.x - sb2.center.x) < Eps && Mathf.Abs(b.center.z - sb2.center.z) < Eps
                                                    && b.min.y >= sb2.max.y - Eps)
                                        .Select(b => b.min.y).DefaultIfEmpty(float.MaxValue).Min();
                    minHead = Mathf.Min(minHead, above - sb2.max.y);
                }
                Check($"{team} stair head room", minHead >= 3f - Eps, $"minimum {minHead:0.##} (expected >= 3.0)");

                // Floor 3 windows: 1-block sill (y 9 solid), opening y 10..12, wall again at 12.
                var windowCells = new[] { (2, 0), (2, 11), (0, 2), (11, 2) };
                bool sillOk = windowCells.All(w => Cell(w.Item1, 9, w.Item2).HasValue && !Cell(w.Item1, 10, w.Item2).HasValue
                                                   && !Cell(w.Item1, 11, w.Item2).HasValue && Cell(w.Item1, 12, w.Item2).HasValue);
                Check($"{team} floor 3 window sill", sillOk, "solid at y 9, open y 10..12 on all four walls (sill 1 above floor 9)");

                // Balcony door: 2 wide x 3 high (y 5..8) on the outer wall.
                bool doorOk = Enumerable.Range(5, 3).All(y => !Cell(0, y, 5).HasValue && !Cell(0, y, 6).HasValue)
                              && Cell(0, 4, 5).HasValue && Cell(0, 8, 5).HasValue;
                Check($"{team} balcony door", doorOk, "open z 5..6, y 5..8 (2 x 3)");

                // Rooftop walking surface at 13 under the pedestal and next to the bridge opening.
                var roofCells = Enumerable.Range(4, 4).SelectMany(x => Enumerable.Range(4, 4).Select(z => Cell(x, 12, z)))
                                .Concat(Enumerable.Range(4, 4).Select(z => Cell(10, 12, z))).ToList();
                bool roofOk = roofCells.All(c => c.HasValue && Mathf.Abs(c.Value.max.y - 13) < Eps);
                Check($"{team} rooftop surface", roofOk, "y 13 under the generator pedestal and at the bridge opening");
            }

            // --------------------------------------------------------------- bridge
            var bridge = BoundsOf(Pieces(map.Find("Central_Bridge"), "B_").ToList());
            Check("Bridge size", Near(bridge.size, new Vector3(20, 1, 4)),
                  $"{Fmt(bridge.size)} (expected 20 x 1 x 4)");
            Check("Bridge touches both towers", Mathf.Abs(bridge.min.x + 10) < Eps && Mathf.Abs(bridge.max.x - 10) < Eps,
                  $"x {bridge.min.x:0.##}..{bridge.max.x:0.##} (tower faces at -10 and 10)");
            var roofSlab = Pieces(map.Find("Red_Island/Red_Tower/Floor_4"), "B_Slab").ToList();
            float roofTop = roofSlab.Count > 0 ? BoundsOf(roofSlab).max.y : -1;
            Check("Bridge level = rooftop floor", Mathf.Abs(bridge.max.y - roofTop) < Eps,
                  $"bridge top {bridge.max.y:0.##}, rooftop slab top {roofTop:0.##}");

            // ------------------------------------------------------------- symmetry
            var red = Pieces(map.Find("Red_Island"), "B_").Concat(Pieces(map.Find("Red_Island"), "P_"))
                      .ToDictionary(t => t.name);
            var blue = Pieces(map.Find("Blue_Island"), "B_").Concat(Pieces(map.Find("Blue_Island"), "P_"))
                       .ToDictionary(t => t.name);
            int missing = 0, misplaced = 0;
            var examples = new List<string>();
            foreach (var kv in red)
            {
                if (!blue.TryGetValue(kv.Key, out var b)) { missing++; continue; }
                var r = kv.Value;
                Vector3 expected = new(-r.position.x, r.position.y, r.position.z);
                float expectedYaw = Mathf.Repeat(-r.eulerAngles.y, 360f);
                bool posOk = Vector3.Distance(b.position, expected) < Eps;
                bool yawOk = Mathf.Abs(Mathf.DeltaAngle(b.eulerAngles.y, expectedYaw)) < 0.1f;
                if (!posOk || !yawOk)
                {
                    misplaced++;
                    if (examples.Count < 5) examples.Add($"{kv.Key}: blue {Fmt(b.position)} expected {Fmt(expected)}");
                }
            }
            int extraBlue = blue.Keys.Count(k => !red.ContainsKey(k));
            Check("Mirror symmetry (red <-> blue)", missing == 0 && misplaced == 0 && extraBlue == 0,
                  $"{red.Count} red pieces, {blue.Count} blue pieces, missing {missing}, misplaced {misplaced}, extra {extraBlue}");
            foreach (var e in examples) sb.AppendLine("       " + e);

            // ---------------------------------------------------------------- stats
            sb.AppendLine();
            var allBlocks = Pieces(map, "B_").ToList();
            var allProps = Pieces(map, "P_").ToList();
            sb.AppendLine($"Blocks: {allBlocks.Count}  Props: {allProps.Count}  Point lights: {root.GetComponentsInChildren<Light>().Count(l => l.type == LightType.Point)}");
            foreach (var g in allBlocks.GroupBy(t => t.name.Split('_')[1]).OrderBy(g => g.Key))
                sb.AppendLine($"  {g.Key,-10} {g.Count()}");
            foreach (var g in allBlocks.Concat(allProps).GroupBy(t => LayerMask.LayerToName(t.gameObject.layer)))
                sb.AppendLine($"  layer {g.Key,-10} {g.Count()}");
            int noCollider = allBlocks.Count(t => t.GetComponent<Collider>() == null);
            Check("Every block has its own collider", noCollider == 0, $"{noCollider} blocks without collider");
            int pointLights = root.GetComponentsInChildren<Light>().Count(l => l.type == LightType.Point);
            Check("Point lights", pointLights == 12, $"{pointLights} (expected 12: 2 crystals + 4 entrance + 6 interior torches)");
            int wrongLayer = allBlocks.Count(t => t.gameObject.layer != LayerMask.NameToLayer("Block")
                                                 && t.gameObject.layer != LayerMask.NameToLayer("Generator"));
            Check("Block layers", wrongLayer == 0, $"{wrongLayer} blocks outside the Block/Generator layers");

            sb.Insert(0, $"RESULT: {(fails == 0 ? "PASS" : $"{fails} FAIL")}\n");
            string report = sb.ToString();
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "TowerfallMapReport.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report);

            if (fails == 0) Debug.Log($"[Towerfall] Map verified: PASS\n{report}");
            else Debug.LogError($"[Towerfall] Map verification: {fails} FAIL\n{report}");
            if (showDialog)
                EditorUtility.DisplayDialog("Towerfall - Verify Map",
                    fails == 0 ? "All checks passed.\n\nReport: Logs/TowerfallMapReport.txt"
                               : $"{fails} check(s) failed.\n\nReport: Logs/TowerfallMapReport.txt", "OK");
            return fails == 0;
        }

        // -------------------------------------------------------------- helpers

        static IEnumerable<Transform> Pieces(Transform parent, string prefix)
        {
            if (parent == null) yield break;
            foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(prefix)) yield return t;
        }

        static Bounds BoundsOf(IEnumerable<Transform> pieces)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var t in pieces)
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>"B_SlabA_1_4_6" -> "1_4_6" (the last three name parts).</summary>
        static string LocalId(Transform t)
        {
            var p = t.name.Split('_');
            return p.Length >= 3 ? $"{p[p.Length - 3]}_{p[p.Length - 2]}_{p[p.Length - 1]}" : t.name;
        }

        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < Eps;
        static string Fmt(Vector3 v) => $"({v.x:0.##}, {v.y:0.##}, {v.z:0.##})";
    }
}
