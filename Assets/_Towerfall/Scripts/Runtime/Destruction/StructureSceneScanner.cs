using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Towerfall.Destruction
{
    /// <summary>One scene piece mapped to a graph node (same index).</summary>
    public sealed class PieceRecord
    {
        public Transform Transform;
        public string Name;          // e.g. "B_SlabA_1_4_6" (unique within its region)
        public string Kind;          // e.g. "SlabA"
        public byte Region;
        public bool Leaf;
        public bool Anchor;
        public Bounds Bounds;
        public float Mass;
        public Renderer Renderer;
        public Collider[] Colliders;

        /// <summary>Stable id shared by every machine: region + piece name.</summary>
        public string StableId => $"{Region}:{Name}";
    }

    public sealed class StructureScan
    {
        public StructureGraph Graph;
        public PieceRecord[] Pieces;
        public Dictionary<Collider, int> ColliderToNode;
        public int[] AnchorCount = new int[2];
        public int UnsupportedAtStart;
        public int StairLinks;
        public double BuildMilliseconds;
        public readonly List<string> Warnings = new();
    }

    /// <summary>
    /// Reads the generated map (Towerfall_Map) and builds its structural graph. Node ids are
    /// assigned by sorting pieces by region and name, so every client gets the same ids.
    /// Works in edit mode (tests) and play mode.
    /// </summary>
    public static class StructureSceneScanner
    {
        public const string MapRootName = "Towerfall_Map";
        static readonly (string group, byte region)[] Regions =
        {
            ("Red_Island", StructureRegion.RedIsland),
            ("Blue_Island", StructureRegion.BlueIsland),
            ("Central_Bridge", StructureRegion.Bridge),
        };

        // Island anchor core: 2 x 2 rock column under the tower, local x/z 5..6, y -4..-8.
        public const int AnchorMin = 5, AnchorMax = 6, AnchorTop = -4, AnchorBottom = -8;

        public static StructureScan Scan(GameObject mapRoot, BlockMaterialTable table)
        {
            if (mapRoot == null) throw new ArgumentNullException(nameof(mapRoot));
            if (table == null) table = BlockMaterialTable.CreateDefault();

            var watch = Stopwatch.StartNew();
            var scan = new StructureScan();
            var records = new List<PieceRecord>(4096);

            foreach (var (group, region) in Regions)
            {
                var root = mapRoot.transform.Find(group);
                if (root == null) { scan.Warnings.Add($"Group '{group}' not found."); continue; }

                foreach (var t in root.GetComponentsInChildren<Transform>(false))
                {
                    bool block = t.name.StartsWith("B_", StringComparison.Ordinal);
                    if (!block && !t.name.StartsWith("P_", StringComparison.Ordinal)) continue;

                    var renderers = t.GetComponentsInChildren<Renderer>(false);
                    if (renderers.Length == 0) { scan.Warnings.Add($"{t.name}: no renderer, skipped."); continue; }
                    var bounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

                    var parts = t.name.Split('_');
                    string kind = parts.Length > 1 ? parts[1] : t.name;
                    bool anchor = block && region != StructureRegion.Bridge && kind == "Rock"
                                  && t.parent != null && t.parent.name.EndsWith("_Terrain", StringComparison.Ordinal)
                                  && IsAnchorCell(parts);

                    records.Add(new PieceRecord
                    {
                        Transform = t, Name = t.name, Kind = kind, Region = region,
                        Leaf = !block, Anchor = anchor, Bounds = bounds,
                        Mass = Mathf.Max(0.05f, bounds.size.x * bounds.size.y * bounds.size.z) * table.GetDensity(kind),
                        Renderer = renderers[0],
                        Colliders = t.GetComponentsInChildren<Collider>(false),
                    });
                }
            }

            // Deterministic order: region, then ordinal name.
            records.Sort((a, b) => a.Region != b.Region ? a.Region.CompareTo(b.Region) : string.CompareOrdinal(a.Name, b.Name));
            for (int i = 1; i < records.Count; i++)
                if (records[i].Region == records[i - 1].Region && records[i].Name == records[i - 1].Name)
                    scan.Warnings.Add($"Duplicate piece name {records[i].Name} in region {records[i].Region}.");

            var builder = new StructureGraphBuilder();
            foreach (var r in records)
            {
                var b = r.Bounds;
                float hp = r.Anchor ? table.AnchorHp : table.GetHp(r.Kind);
                if (!r.Leaf && TryCells(b, out int x, out int yh, out int z, out int sx, out int syh, out int sz))
                {
                    builder.AddStructural(x, yh, z, sx, syh, sz, hp, r.Region, r.Anchor);
                }
                else
                {
                    if (!r.Leaf) scan.Warnings.Add($"{r.Name}: not aligned to the 1 x 0.5 x 1 grid, treated as decoration.");
                    r.Leaf = true;
                    r.Anchor = false;
                    builder.AddLeaf(b.min.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z, hp, r.Region);
                }
                if (r.Anchor) scan.AnchorCount[r.Region]++;
            }

            scan.StairLinks = LinkStairFlights(records, builder);
            scan.Graph = builder.Build();
            scan.Pieces = records.ToArray();
            scan.ColliderToNode = new Dictionary<Collider, int>(records.Count);
            for (int i = 0; i < records.Count; i++)
                foreach (var c in records[i].Colliders)
                    scan.ColliderToNode[c] = i;

            var supported = scan.Graph.ComputeSupportFull();
            for (int i = 0; i < supported.Length; i++)
                if (!supported[i]) scan.UnsupportedAtStart++;

            scan.BuildMilliseconds = watch.Elapsed.TotalMilliseconds;
            return scan;
        }

        /// <summary>
        /// Consecutive steps of a flight only touch along an edge, so they are linked explicitly
        /// by their ids: "B_StairStep_f{floor}_k{step}_z{row}" -> k joins k + 1 (same region,
        /// floor and row). The flight then behaves as one rigid piece that still needs a real
        /// support (slab, landing or wall) somewhere along it.
        /// </summary>
        static int LinkStairFlights(List<PieceRecord> records, StructureGraphBuilder builder)
        {
            var steps = new Dictionary<(byte region, int floor, int k, int z), int>();
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r.Leaf || r.Kind != "StairStep") continue;
                var p = r.Name.Split('_');   // B, StairStep, f1, k0, z9
                if (p.Length == 5 && p[2].Length > 1 && p[3].Length > 1 && p[4].Length > 1 &&
                    int.TryParse(p[2].Substring(1), out int f) &&
                    int.TryParse(p[3].Substring(1), out int k) &&
                    int.TryParse(p[4].Substring(1), out int z))
                    steps[(r.Region, f, k, z)] = i;
            }

            int links = 0;
            foreach (var kv in steps)
            {
                var (region, floor, k, z) = kv.Key;
                if (steps.TryGetValue((region, floor, k + 1, z), out int next))
                {
                    builder.AddLink(kv.Value, next);
                    links++;
                }
            }
            return links;
        }

        static bool IsAnchorCell(string[] parts)
        {
            if (parts.Length < 5) return false;
            if (!int.TryParse(parts[parts.Length - 3], out int x) ||
                !int.TryParse(parts[parts.Length - 2], out int y) ||
                !int.TryParse(parts[parts.Length - 1], out int z)) return false;
            return x >= AnchorMin && x <= AnchorMax && z >= AnchorMin && z <= AnchorMax
                   && y <= AnchorTop && y >= AnchorBottom;
        }

        static bool TryCells(Bounds b, out int x, out int yHalf, out int z, out int sx, out int syHalf, out int sz)
        {
            x = Mathf.RoundToInt(b.min.x);
            z = Mathf.RoundToInt(b.min.z);
            yHalf = Mathf.RoundToInt(b.min.y * 2f);
            sx = Mathf.RoundToInt(b.size.x);
            sz = Mathf.RoundToInt(b.size.z);
            syHalf = Mathf.RoundToInt(b.size.y * 2f);
            const float tol = 0.02f;
            return sx > 0 && sz > 0 && syHalf > 0
                   && Mathf.Abs(b.min.x - x) < tol && Mathf.Abs(b.min.z - z) < tol && Mathf.Abs(b.min.y * 2f - yHalf) < tol * 2f
                   && Mathf.Abs(b.size.x - sx) < tol && Mathf.Abs(b.size.z - sz) < tol && Mathf.Abs(b.size.y * 2f - syHalf) < tol * 2f;
        }
    }
}
