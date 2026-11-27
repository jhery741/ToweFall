using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Towerfall.Destruction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Towerfall > Verify Red Tower Lab: checks the generated lab scene against the approved
    /// design (block sizes, floors, clear heights, overhang, total height, stairs and head room,
    /// window attachment, structural graph) and writes Logs/RedTowerReport.txt.
    /// </summary>
    public static class RedTowerVerifier
    {
        const float Eps = 0.02f;
        public const string ReportPath = "Logs/RedTowerReport.txt";

        [MenuItem("Towerfall/Verify Red Tower Lab")]
        public static void RunFromMenu()
        {
            bool ok = Run();
            EditorUtility.DisplayDialog("Towerfall", ok ? "All red tower checks passed." : "Some red tower checks failed (see Logs/RedTowerReport.txt).", "OK");
        }

        public static bool Run()
        {
            var scene = SceneManager.GetSceneByPath(RedTowerLabBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(RedTowerLabBuilder.ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().First(g => g.name == StructureSceneScanner.MapRootName);

            var sb = new StringBuilder();
            int failed = 0;
            void Check(string label, bool ok, string detail)
            {
                if (!ok) failed++;
                sb.AppendLine($"[{(ok ? "OK" : "FAIL")}] {label}: {detail}");
            }

            var table = AssetDatabase.LoadAssetAtPath<BlockMaterialTable>("Assets/_Towerfall/Data/Destruction/BlockMaterials.asset");
            var scan = StructureSceneScanner.Scan(root, table);
            var off = RedTowerLabBuilder.Offset;
            var p = scan.Pieces;
            bool Under(PieceRecord r, string g) { for (var t = r.Transform; t != null; t = t.parent) if (t.name == g) return true; return false; }
            Bounds Local(PieceRecord r) => new(r.Bounds.center - off, r.Bounds.size);
            Bounds Enc(IEnumerable<PieceRecord> rs)
            {
                var list = rs.ToList();
                if (list.Count == 0) return default;
                var b = Local(list[0]);
                foreach (var r in list.Skip(1)) b.Encapsulate(Local(r));
                return b;
            }
            bool Near(float a, float b) => Mathf.Abs(a - b) < Eps;
            bool NearV(Vector3 a, Vector3 b) => Near(a.x, b.x) && Near(a.y, b.y) && Near(a.z, b.z);

            // ---------------------------------------------------------------- graph
            var warnings = scan.Warnings.Where(w => !w.StartsWith("Group '")).ToList();
            Check("Scan warnings", warnings.Count == 0, warnings.Count == 0 ? "none (missing blue/bridge groups are expected in the lab)" : string.Join(" | ", warnings.Take(5)));
            Check("Supported at start", scan.UnsupportedAtStart == 0, $"{scan.UnsupportedAtStart} pieces without a path to an anchor");
            Check("Anchors", scan.AnchorCount[StructureRegion.RedIsland] == 20, $"{scan.AnchorCount[StructureRegion.RedIsland]} (expected 20)");
            int structural = p.Count(r => !r.Leaf), leaves = p.Count(r => r.Leaf);
            var towerPieces = p.Where(r => Under(r, "Red_Tower") || Under(r, "Red_Generator")).ToArray();
            sb.AppendLine($"       graph: {scan.Graph.NodeCount} nodes ({structural} structural, {leaves} decorations), tower {towerPieces.Length}, built in {scan.BuildMilliseconds:0.0} ms, stair links {scan.StairLinks}");

            // ----------------------------------------------------------- block sizes
            void Sizes(string label, Func<PieceRecord, bool> sel, params Vector3[] allowed)
            {
                var set = p.Where(sel).ToArray();
                int bad = set.Count(r => !allowed.Any(a => NearV(r.Bounds.size, a)));
                Check($"Block size {label}", set.Length > 0 && bad == 0, $"{set.Length} pieces, {bad} with another size (allowed {string.Join(" / ", allowed.Select(a => $"{a.x}x{a.y}x{a.z}"))})");
            }
            Sizes("wall 1x2x2", r => r.Kind is "WallA" or "WallB" or "WallC", new Vector3(2, 2, 1), new Vector3(1, 2, 2));
            Sizes("floor 2x0.5x2", r => r.Kind is "FloorA" or "FloorB", new Vector3(2, 0.5f, 2));
            Sizes("wall complement 1x1x2", r => r.Kind == "WallHalf", new Vector3(2, 1, 1), new Vector3(1, 1, 2));
            Sizes("stair step 1x0.5x4", r => r.Kind == "StairStep", new Vector3(1, 0.5f, 4));
            Sizes("column 2x2x2 / 2x1x2", r => r.Kind is "Column" or "ColumnHalf", new Vector3(2, 2, 2), new Vector3(2, 1, 2));
            int perColl = towerPieces.Count(r => !r.Leaf && r.Colliders.Length != 1);
            int rigid = towerPieces.Count(r => r.Transform.GetComponentInChildren<Rigidbody>() != null);
            Check("One collider per block, no Rigidbody on intact blocks", perColl == 0 && rigid == 0, $"{perColl} blocks without exactly one collider, {rigid} rigidbodies");

            // ---------------------------------------------------------------- floors
            float prevTop = 0f;
            for (int f = 1; f <= RedTowerLayout.Floors; f++)
            {
                var slab = Enc(p.Where(r => !r.Leaf && Under(r, $"Floor_{f}") && r.Transform.parent.name == "Floor"));
                float size = RedTowerLayout.FootSize(f), min = RedTowerLayout.FootMin(f);
                bool ok = Near(slab.min.y, RedTowerLayout.SlabBottom(f)) && Near(slab.size.y, 0.5f)
                          && Near(slab.size.x, size) && Near(slab.size.z, size) && Near(slab.min.x, min) && Near(slab.min.z, min);
                Check($"Floor {f} slab", ok, $"y {slab.min.y:0.##}..{slab.max.y:0.##}, {slab.size.x:0.#} x {slab.size.z:0.#} from {slab.min.x:0.#} (expected {size} x {size} from {min}, 0.5 thick)");

                float ceiling = f < 6 ? RedTowerLayout.SlabBottom(f + 1) : RedTowerLayout.RoofSlabBottom;
                float clear = ceiling - slab.max.y;
                Check($"Floor {f} clear height", Near(clear, RedTowerLayout.Clear(f)), $"{clear:0.##} (expected {RedTowerLayout.Clear(f)}; player 1.8 -> x{clear / 1.8f:0.00})");

                var walls = Enc(p.Where(r => !r.Leaf && Under(r, $"Floor_{f}") && r.Transform.parent.name == "Walls"));
                Check($"Floor {f} walls", Near(walls.min.y, slab.max.y) && Near(walls.max.y, ceiling) && Near(walls.size.x, size) && Near(walls.size.z, size),
                      $"y {walls.min.y:0.##}..{walls.max.y:0.##}, footprint {walls.size.x:0.#} x {walls.size.z:0.#}");
                if (f > 1) Check($"Floor {f} stacked on floor {f - 1}", Near(slab.min.y, prevTop), $"slab bottom {slab.min.y:0.##}, walls below end at {prevTop:0.##}");
                prevTop = ceiling;
            }
            var lower = Enc(p.Where(r => Under(r, "Floor_4") && r.Transform.parent.name == "Walls"));
            var upper = Enc(p.Where(r => Under(r, "Floor_5") && r.Transform.parent.name == "Walls"));
            Check("Centred floors, 3-unit overhang", NearV(new Vector3(lower.center.x, 0, lower.center.z), new Vector3(upper.center.x, 0, upper.center.z))
                  && Near(lower.min.x - upper.min.x, 3f) && Near(upper.max.z - lower.max.z, 3f),
                  $"centres {lower.center.x:0.#},{lower.center.z:0.#} / {upper.center.x:0.#},{upper.center.z:0.#}; overhang {lower.min.x - upper.min.x:0.#}");

            // ------------------------------------------------------------ total height
            var tower = Enc(towerPieces.Where(r => !r.Leaf));
            var flag = Enc(p.Where(r => r.Kind == "Flag"));
            Check("Roof tip height", Near(tower.max.y, RedTowerLayout.RoofTop), $"{tower.max.y:0.##} (expected {RedTowerLayout.RoofTop})");
            float flagTop = RedTowerLayout.RoofTop + RedTowerParts.Sizes["Flag"].y;
            Check("Flag", Mathf.Abs(flag.max.y - flagTop) < 0.1f && flag.size.x > 8.5f && p.Count(r => r.Kind == "Flag") == 1,
                  $"top {flag.max.y:0.##} (expected {flagTop:0.##}), {flag.size.x:0.#} x {flag.size.y:0.#}");
            Check("Lower floors without windows", !p.Any(r => r.Kind is "Glass" or "StainedGlass" or "Arch" && (Under(r, "Floor_1") || Under(r, "Floor_2") || Under(r, "Floor_3") || Under(r, "Floor_4"))), "floors 1-4 closed");

            // ---------------------------------------------------------------- stairs
            var structuralLocal = p.Where(r => !r.Leaf).Select(Local).ToArray();
            foreach (var fl in RedTowerLayout.Flights)
            {
                var steps = p.Where(r => r.Kind == "StairStep" && r.Name.Contains($"_f{fl.From}_") && r.Name.EndsWith($"_z{fl.Z0}"))
                             .OrderBy(r => r.Bounds.min.y).ToArray();
                float floorTop = RedTowerLayout.FloorTop(fl.From), next = RedTowerLayout.FloorTop(fl.From + 1);
                var sbs = steps.Select(Local).ToArray();
                bool rises = sbs.Length == fl.Steps && Near(sbs[0].min.y, floorTop)
                             && Enumerable.Range(1, sbs.Length - 1).All(k => Near(sbs[k].max.y - sbs[k - 1].max.y, 0.5f))
                             && Near(next - sbs[^1].max.y, 0.5f);
                // Head room above every step and on the arrival edge: lowest structural bottom over the step.
                float minHead = float.MaxValue;
                foreach (var s in sbs)
                {
                    float above = structuralLocal.Where(b => b.min.y >= s.max.y - Eps && b.min.x < s.max.x - Eps && b.max.x > s.min.x + Eps
                                                             && b.min.z < s.max.z - Eps && b.max.z > s.min.z + Eps)
                                                 .Select(b => b.min.y).DefaultIfEmpty(99f).Min();
                    minHead = Mathf.Min(minHead, above - s.max.y);
                }
                bool wide = sbs.All(b => Near(b.size.z, RedTowerLayout.StairWidth));
                Check($"Stairs {fl.From}->{fl.From + 1} ({(fl.Dir > 0 ? "+x" : "-x")}, z {fl.Z0})", rises && wide && minHead >= 2.2f - Eps,
                      $"{sbs.Length} steps of 0.5 x {RedTowerLayout.StairWidth} wide (step offset 0.55), {floorTop:0.##} -> {next:0.##}, min head room {minHead:0.##} (>= 2.2)");
            }
            for (int f = 1; f <= 5; f++)
                Check($"Floor {f}: two stairs up", RedTowerLayout.Flights.Count(x => x.From == f) == 2, "opposite corners");
            Check("Stair flights linked", scan.StairLinks == RedTowerLayout.Flights.Sum(f => f.Steps - 1), $"{scan.StairLinks} links");

            // ------------------------------------------------------------ roof access
            {
                var ladders = p.Where(r => r.Kind == "Ladder").ToArray();
                Check("Roof access: two ladders", ladders.Length == RedTowerLayout.Accesses.Length, $"{ladders.Length} ladders");
                foreach (var a in RedTowerLayout.Accesses)
                {
                    var ladder = ladders.FirstOrDefault(r => Near(Local(r).min.z, a.HatchZ0) && Near(Local(r).min.x, a.LadderMinX));
                    bool found = ladder != null;
                    var lb = found ? Local(ladder) : default;
                    var nb = found ? scan.Graph.Neighbors(Array.IndexOf(p, ladder)).ToArray().Where(n => !p[n].Leaf).Select(n => p[n]).ToArray()
                                   : Array.Empty<PieceRecord>();
                    bool onFloor = nb.Any(r => Under(r, "Floor_6") && r.Transform.parent.name == "Floor");
                    bool onRoof = nb.Any(r => Under(r, "Roof"));
                    bool onColumn = nb.Any(r => r.Kind is "Column" or "ColumnHalf");
                    bool hatchOpen = !structuralLocal.Any(b => b.min.y >= RedTowerLayout.RoofSlabBottom - Eps && b.min.y < RedTowerLayout.RoofSlabBottom + 0.5f - Eps
                                                             && b.min.x < a.HatchX1 - Eps && b.max.x > a.HatchX0 + Eps
                                                             && b.min.z < a.HatchZ1 - Eps && b.max.z > a.HatchZ0 + Eps);
                    Check($"Roof ladder at x {a.HatchX0}..{a.HatchX1}", found && Near(lb.min.y, RedTowerLayout.FloorTop(6)) && Near(lb.max.y, RedTowerLayout.RoofSlabBottom + 0.5f)
                          && ladder.Colliders.Length == RedTowerLayout.LadderRungs && onFloor && onRoof && onColumn && hatchOpen,
                          $"y {lb.min.y:0.##}..{lb.max.y:0.##}, held by floor {onFloor} / column {onColumn} / roof {onRoof}, hatch open {hatchOpen}");
                }
                Check("Generator removed", !p.Any(r => r.Kind is "Crystal" or "Pedestal"), "floor 6 centre is free (crystal replaced by the access column)");
            }

            // --------------------------------------------------------------- spawners
            {
                var spRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RedTowerSpawners.RootName);
                var platforms = spRoot != null ? spRoot.GetComponentsInChildren<Towerfall.Spawners.SpawnPlatform>(true) : Array.Empty<Towerfall.Spawners.SpawnPlatform>();
                Check("Spawners: 28 (4 per level, 7 levels)", platforms.Length == 28 &&
                      Enumerable.Range(1, RedTowerSpawners.Levels).All(l => platforms.Count(x => x.Level == l) == 4),
                      $"{platforms.Length} platforms under scene root '{RedTowerSpawners.RootName}' (outside Towerfall_Map)");
                int misplaced = 0, overlaps = 0, unsupported = 0, noRoom = 0;
                var solid = p.Where(r => !r.Leaf).Select(Local).ToArray();
                foreach (var sp in platforms)
                {
                    var c = sp.transform.position - off;
                    if (!NearV(c, RedTowerSpawners.LocalCenter(sp.Level, sp.Corner)) || sp.Team != Towerfall.Gameplay.Team.Red) misplaced++;
                    var half = RedTowerSpawners.PlatformSize * 0.5f;
                    var pb = new Bounds(c, RedTowerSpawners.PlatformSize);
                    float baseY = c.y - half.y;
                    // No structural piece may intersect the platform volume.
                    if (solid.Any(b => b.min.x < pb.max.x - Eps && b.max.x > pb.min.x + Eps && b.min.z < pb.max.z - Eps && b.max.z > pb.min.z + Eps
                                            && b.min.y < pb.max.y - Eps && b.max.y > pb.min.y + 0.01f)) overlaps++;
                    // The whole footprint rests on intact slab tops (no hole under any corner).
                    bool Supported(float x, float z) => solid.Any(b => Mathf.Abs(b.max.y - (baseY - 0.002f)) < 0.01f
                                                        && x > b.min.x && x < b.max.x && z > b.min.z && z < b.max.z);
                    if (!(Supported(c.x, c.z) && Supported(pb.min.x + 0.1f, pb.min.z + 0.1f) && Supported(pb.max.x - 0.1f, pb.min.z + 0.1f)
                          && Supported(pb.min.x + 0.1f, pb.max.z - 0.1f) && Supported(pb.max.x - 0.1f, pb.max.z - 0.1f))) unsupported++;
                    // Room for a player above (2.2 high), no structure in that column.
                    float top = pb.max.y;
                    if (solid.Any(b => b.min.y < top + 2.2f && b.max.y > top + Eps && b.min.x < c.x + 0.6f && b.max.x > c.x - 0.6f
                                            && b.min.z < c.z + 0.6f && b.max.z > c.z - 0.6f)) noRoom++;
                }
                Check("Spawners placed symmetrically on their floor", misplaced == 0 && unsupported == 0,
                      $"{misplaced} off the layout, {unsupported} not fully resting on intact slab tops");
                Check("Spawners clear of the structure", overlaps == 0 && noRoom == 0,
                      $"{overlaps} intersecting walls/stairs/columns, {noRoom} without 2.2 of head room");
                var service = spRoot != null ? spRoot.GetComponent<Towerfall.Spawners.RespawnService>() : null;
                var player = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<Towerfall.Player.PrototypePlayerController>(true)).FirstOrDefault(c => c != null);
                var member = player != null ? player.GetComponent<Towerfall.Gameplay.TeamMember>() : null;
                Check("Respawn wired", service != null && service.Registry != null && player != null && player.RespawnService == service
                      && member != null && member.Team == Towerfall.Gameplay.Team.Red,
                      "player (team Red) -> RespawnService -> SpawnRegistry");
                var systems = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Towerfall.Spawners.SpawnPlatformPhysics>(true)).ToArray();
                int notOnce = platforms.Count(x => Towerfall.Spawners.SpawnPlatformPhysics.ManagerCount(x, systems) != 1);
                Check("Each spawner handled by exactly one physics system", notOnce == 0,
                      $"{systems.Length} system(s); {notOnce} platforms handled by 0 or 2+ systems");
                bool inGraph = p.Any(r => r.Transform.GetComponentInParent<Towerfall.Spawners.SpawnPlatform>() != null);
                Check("Spawners outside the structural graph", !inGraph && platforms.All(x => x.gameObject.layer == LayerMask.NameToLayer("Generator")),
                      "not scanned, not anchors, Generator layer (never damaged)");
            }

            // ---------------------------------------------------------------- doors
            var f1Front = structuralLocal.Where(b => b.min.z < 0.5f && b.max.z > 0.5f && b.min.y >= 0.5f - Eps && b.max.y <= 4.5f + Eps).ToArray();
            bool doorOpen = !f1Front.Any(b => b.min.x < 22f - Eps && b.max.x > 18f + Eps);
            Check("Entrance 4 x 4", doorOpen && f1Front.Length > 0, "front wall open x 18..22, y 0.5..4.5");

            // ----------------------------------------------------- windows attachment
            var index = new Dictionary<PieceRecord, int>();
            for (int i = 0; i < p.Length; i++) index[p[i]] = i;
            var glass = p.Where(r => r.Kind is "Glass" or "StainedGlass").ToArray();
            int badGlass = glass.Count(g =>
            {
                var nb = scan.Graph.Neighbors(index[g]).ToArray().Where(n => !p[n].Leaf).ToArray();
                return nb.Length < 3 || nb.Any(n => !p[n].Kind.StartsWith("Wall"));
            });
            Check("Glass held by walls only", glass.Length == 48 && badGlass == 0, $"{glass.Length} panes ({glass.Count(g => g.Kind == "StainedGlass")} stained), {badGlass} not held by >= 3 wall pieces only");
            var orphans = p.Where(r => r.Leaf).Count(r => !scan.Graph.Neighbors(index[r]).ToArray().Any(n => !p[n].Leaf));
            Check("Every decoration hangs from a structural piece", orphans == 0, $"{orphans} decorations without support");

            // ------------------------------------------------------------- summary
            int lights = root.GetComponentsInChildren<Light>(true).Count(l => l.type == LightType.Point);
            sb.AppendLine($"       point lights: {lights}");
            foreach (var g in new[] { "Floor", "Walls", "Columns", "Windows", "Balconies", "Stairs", "Trim", "Decor" })
                sb.AppendLine($"       {g,-10} {p.Count(r => Under(r, "Red_Tower") && r.Transform.parent.name == g),5}");
            foreach (var g in new[] { "Roof", "Flag", "Red_Terrain" })
                sb.AppendLine($"       {g,-10} {p.Count(r => Under(r, g)),5}");

            string header = $"Red tower lab verification - {DateTime.Now:yyyy-MM-dd HH:mm:ss} - {(failed == 0 ? "ALL OK" : failed + " FAILED")}";
            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, header + "\n" + sb);
            if (failed == 0) Debug.Log("[Towerfall] " + header + "\n" + sb);
            else Debug.LogError("[Towerfall] " + header + "\n" + sb);
            return failed == 0;
        }
    }
}
