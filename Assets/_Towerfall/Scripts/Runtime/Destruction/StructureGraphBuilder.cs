using System;
using System.Collections.Generic;

namespace Towerfall.Destruction
{
    /// <summary>
    /// Builds a <see cref="StructureGraph"/>. Node indices are assigned in insertion order,
    /// so callers must add nodes in a deterministic order.
    ///
    /// Structural nodes are boxes on a 1 x 0.5 x 1 cell grid (y is expressed in half units).
    /// Leaf nodes are free boxes (world units) attached to every structural node they touch.
    /// </summary>
    public sealed class StructureGraphBuilder
    {
        public const float LeafContactTolerance = 0.06f;

        struct Node
        {
            public int X, YHalf, Z, SizeX, SizeYHalf, SizeZ;   // structural cells
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;   // world bounds
            public float MaxHp;
            public byte Region;
            public bool Anchor, Leaf;
        }

        readonly List<Node> nodes = new();
        readonly List<(int a, int b)> extraLinks = new();

        public int Count => nodes.Count;

        /// <summary>
        /// Explicit structural connection between two structural nodes that do not share a face
        /// (e.g. consecutive stair steps, which only touch along an edge). A link only lets the
        /// two pieces share support; it never creates support on its own.
        /// </summary>
        public void AddLink(int a, int b)
        {
            if (a < 0 || b < 0 || a >= nodes.Count || b >= nodes.Count || a == b)
                throw new ArgumentOutOfRangeException(nameof(a), "Invalid node index for a link.");
            if (nodes[a].Leaf || nodes[b].Leaf)
                throw new ArgumentException("Links can only join structural nodes.");
            extraLinks.Add((a, b));
        }

        public int AddStructural(int x, int yHalf, int z, int sizeX, int sizeYHalf, int sizeZ,
                                 float maxHp, byte region, bool anchor)
        {
            if (sizeX <= 0 || sizeYHalf <= 0 || sizeZ <= 0) throw new ArgumentException("Structural node needs a positive size.");
            nodes.Add(new Node
            {
                X = x, YHalf = yHalf, Z = z, SizeX = sizeX, SizeYHalf = sizeYHalf, SizeZ = sizeZ,
                MinX = x, MinY = yHalf * 0.5f, MinZ = z,
                MaxX = x + sizeX, MaxY = (yHalf + sizeYHalf) * 0.5f, MaxZ = z + sizeZ,
                MaxHp = maxHp, Region = region, Anchor = anchor
            });
            return nodes.Count - 1;
        }

        public int AddLeaf(float minX, float minY, float minZ, float maxX, float maxY, float maxZ, float maxHp, byte region)
        {
            nodes.Add(new Node
            {
                MinX = minX, MinY = minY, MinZ = minZ, MaxX = maxX, MaxY = maxY, MaxZ = maxZ,
                MaxHp = maxHp, Region = region, Leaf = true
            });
            return nodes.Count - 1;
        }

        public StructureGraph Build()
        {
            int n = nodes.Count;
            var owner = new Dictionary<long, int>(n * 2);

            // Cell ownership of structural nodes.
            for (int i = 0; i < n; i++)
            {
                var a = nodes[i];
                if (a.Leaf) continue;
                for (int x = a.X; x < a.X + a.SizeX; x++)
                for (int y = a.YHalf; y < a.YHalf + a.SizeYHalf; y++)
                for (int z = a.Z; z < a.Z + a.SizeZ; z++)
                {
                    long key = Key(x, y, z);
                    if (owner.TryGetValue(key, out int other))
                        throw new InvalidOperationException($"Nodes {other} and {i} overlap at cell ({x}, {y * 0.5f}, {z}).");
                    owner[key] = i;
                }
            }

            var neighbors = new List<int>[n];
            for (int i = 0; i < n; i++) neighbors[i] = new List<int>(8);

            void Link(int a, int b)
            {
                if (a == b || neighbors[a].Contains(b)) return;
                neighbors[a].Add(b);
                neighbors[b].Add(a);
            }

            // Face neighbours between structural nodes.
            for (int i = 0; i < n; i++)
            {
                var a = nodes[i];
                if (a.Leaf) continue;
                for (int x = a.X; x < a.X + a.SizeX; x++)
                for (int y = a.YHalf; y < a.YHalf + a.SizeYHalf; y++)
                for (int z = a.Z; z < a.Z + a.SizeZ; z++)
                {
                    if (owner.TryGetValue(Key(x + 1, y, z), out int j)) Link(i, j);
                    if (owner.TryGetValue(Key(x, y + 1, z), out j)) Link(i, j);
                    if (owner.TryGetValue(Key(x, y, z + 1), out j)) Link(i, j);
                }
            }

            // Explicit links (stair flights).
            foreach (var (a, b) in extraLinks) Link(a, b);

            // Leaves: attach to every structural node touching their (slightly grown) bounds.
            const float t = LeafContactTolerance;
            for (int i = 0; i < n; i++)
            {
                var l = nodes[i];
                if (!l.Leaf) continue;
                int x0 = (int)Math.Floor(l.MinX - t), x1 = (int)Math.Floor(l.MaxX + t);
                int y0 = (int)Math.Floor((l.MinY - t) * 2f), y1 = (int)Math.Floor((l.MaxY + t) * 2f);
                int z0 = (int)Math.Floor(l.MinZ - t), z1 = (int)Math.Floor(l.MaxZ + t);
                for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!owner.TryGetValue(Key(x, y, z), out int j)) continue;
                    var s = nodes[j];
                    if (s.MinX <= l.MaxX + t && s.MaxX >= l.MinX - t &&
                        s.MinY <= l.MaxY + t && s.MaxY >= l.MinY - t &&
                        s.MinZ <= l.MaxZ + t && s.MaxZ >= l.MinZ - t)
                        Link(i, j);
                }
            }

            // CSR adjacency, sorted for determinism.
            var adjStart = new int[n + 1];
            for (int i = 0; i < n; i++) adjStart[i + 1] = adjStart[i] + neighbors[i].Count;
            var adj = new int[adjStart[n]];
            for (int i = 0; i < n; i++)
            {
                neighbors[i].Sort();
                neighbors[i].CopyTo(adj, adjStart[i]);
            }

            // Heuristic: Manhattan distance (cells) to the anchor bounding box of the region.
            var heuristic = new int[n];
            var boxes = new Dictionary<byte, (int x0, int x1, int y0, int y1, int z0, int z1)>();
            foreach (var a in nodes)
            {
                if (!a.Anchor) continue;
                if (!boxes.TryGetValue(a.Region, out var b)) b = (a.X, a.X, a.YHalf, a.YHalf, a.Z, a.Z);
                boxes[a.Region] = (Math.Min(b.x0, a.X), Math.Max(b.x1, a.X), Math.Min(b.y0, a.YHalf),
                                   Math.Max(b.y1, a.YHalf), Math.Min(b.z0, a.Z), Math.Max(b.z1, a.Z));
            }
            for (int i = 0; i < n; i++)
            {
                var a = nodes[i];
                if (a.Leaf || !boxes.TryGetValue(a.Region, out var b)) continue;
                heuristic[i] = Gap(a.X, b.x0, b.x1) + Gap(a.YHalf, b.y0, b.y1) + Gap(a.Z, b.z0, b.z1);
            }

            var maxHp = new float[n];
            var anchor = new bool[n];
            var leaf = new bool[n];
            var region = new byte[n];
            for (int i = 0; i < n; i++)
            {
                maxHp[i] = nodes[i].MaxHp;
                anchor[i] = nodes[i].Anchor;
                leaf[i] = nodes[i].Leaf;
                region[i] = nodes[i].Region;
            }
            return new StructureGraph(maxHp, anchor, leaf, region, heuristic, adjStart, adj);
        }

        static int Gap(int v, int lo, int hi) => v < lo ? lo - v : v > hi ? v - hi : 0;

        static long Key(int x, int y, int z) =>
            ((long)(x + 0x8000) << 40) | ((long)(y + 0x8000) << 20) | (long)(z + 0x8000);
    }
}
