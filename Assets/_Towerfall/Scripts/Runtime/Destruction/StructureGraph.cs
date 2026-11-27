using System;
using System.Collections.Generic;

namespace Towerfall.Destruction
{
    /// <summary>Support regions. Islands carry their own anchors; the bridge has none.</summary>
    public static class StructureRegion
    {
        public const byte RedIsland = 0;
        public const byte BlueIsland = 1;
        public const byte Bridge = 2;
    }

    public enum NodeState : byte { Intact = 0, Destroyed = 1, Detached = 2 }

    /// <summary>Outcome of one integrity pass. Node ids are deterministic graph indices.</summary>
    public sealed class DestructionResult
    {
        /// <summary>Pieces destroyed (by damage, or decorations that lost their support).</summary>
        public readonly List<int> Destroyed = new();
        /// <summary>Connected sections that lost their support. Each array is sorted.</summary>
        public readonly List<int[]> Detached = new();
        public int NodesVisited;
        public bool IsEmpty => Destroyed.Count == 0 && Detached.Count == 0;
    }

    /// <summary>
    /// Structural connectivity of the map, independent of Unity scene objects.
    ///
    /// Structural nodes live on a 1 x 0.5 x 1 cell grid and are neighbours when they
    /// share a face. Leaf nodes (decorations) hang from structural nodes but never carry
    /// support. A structural node is supported when an allowed path links it to an
    /// intact anchor of its island. The bridge receives support from either tower, but
    /// towers are never supported through the bridge.
    ///
    /// Resolve() is incremental: it only searches from the neighbours of removed nodes,
    /// with a best-first search towards the anchors that stops at the first anchor (or
    /// at a node already proven supported in this pass). Only sections that really lost
    /// their support are explored completely.
    /// </summary>
    public sealed class StructureGraph
    {
        // ---- node data
        readonly float[] hp;
        readonly float[] maxHp;
        readonly NodeState[] state;
        readonly bool[] anchor;
        readonly bool[] leaf;
        readonly byte[] region;
        readonly int[] heuristic;          // cells to the nearest anchor of the region (0 for bridge/leaves)
        readonly int[] adjStart, adj;      // CSR adjacency (symmetric)

        // ---- pass scratch (no allocations per pass besides results)
        readonly int[] supportMark;        // == passId -> proven supported in this pass
        readonly int[] searchMark;         // == searchId -> visited by the current search
        int passId, searchId;
        readonly List<int> pending = new();
        readonly HashSet<int> pendingSet = new();
        readonly MinHeap heap;
        readonly List<int> visited = new();
        readonly Queue<int> queue = new();

        public int NodeCount => state.Length;
        public int IntactCount { get; private set; }
        public bool HasPending => pending.Count > 0;

        internal StructureGraph(float[] maxHp, bool[] anchor, bool[] leaf, byte[] region, int[] heuristic,
                                int[] adjStart, int[] adj)
        {
            int n = maxHp.Length;
            this.maxHp = maxHp;
            hp = (float[])maxHp.Clone();
            state = new NodeState[n];
            this.anchor = anchor;
            this.leaf = leaf;
            this.region = region;
            this.heuristic = heuristic;
            this.adjStart = adjStart;
            this.adj = adj;
            supportMark = new int[n];
            searchMark = new int[n];
            heap = new MinHeap(Math.Max(16, n));
            IntactCount = n;
        }

        // ------------------------------------------------------------- queries

        public NodeState State(int i) => state[i];
        public bool IsIntact(int i) => state[i] == NodeState.Intact;
        public bool IsAnchor(int i) => anchor[i];
        public bool IsLeaf(int i) => leaf[i];
        public byte Region(int i) => region[i];
        public float Hp(int i) => hp[i];
        public float MaxHp(int i) => maxHp[i];

        public ReadOnlySpan<int> Neighbors(int i) => new(adj, adjStart[i], adjStart[i + 1] - adjStart[i]);

        public int CountIntactAnchors(byte r)
        {
            int c = 0;
            for (int i = 0; i < state.Length; i++)
                if (anchor[i] && region[i] == r && state[i] == NodeState.Intact) c++;
            return c;
        }

        // ------------------------------------------------------------- damage

        /// <summary>Applies damage. Returns true if the node was destroyed by this call.</summary>
        public bool Damage(int i, float amount)
        {
            if (state[i] != NodeState.Intact || amount <= 0f || pendingSet.Contains(i)) return false;
            hp[i] -= amount;
            if (hp[i] > 0f) return false;
            hp[i] = 0f;
            pending.Add(i);
            pendingSet.Add(i);
            return true;
        }

        /// <summary>Destroys a node regardless of its health (resolved on the next pass).</summary>
        public void Destroy(int i)
        {
            if (state[i] != NodeState.Intact || pendingSet.Contains(i)) return;
            hp[i] = 0f;
            pending.Add(i);
            pendingSet.Add(i);
        }

        // ------------------------------------------------------------ resolve

        /// <summary>Applies queued destructions and detaches every section that lost its support.</summary>
        public DestructionResult Resolve()
        {
            var result = new DestructionResult();
            if (pending.Count == 0) return result;

            passId++;
            pending.Sort();                                  // deterministic order
            var islandFrontier = new List<int>();
            var bridgeFrontier = new List<int>();
            var leafCheck = new List<int>();

            foreach (int d in pending)
            {
                state[d] = NodeState.Destroyed;
                IntactCount--;
                result.Destroyed.Add(d);
            }
            foreach (int d in pending)
                CollectFrontier(d, islandFrontier, bridgeFrontier, leafCheck);
            pending.Clear();
            pendingSet.Clear();

            // Phase 1: island regions (towers, generators, platforms, terrain).
            SortUnique(islandFrontier);
            foreach (int f in islandFrontier)
            {
                if (state[f] != NodeState.Intact || supportMark[f] == passId) continue;
                bool supported = SearchIsland(f);
                result.NodesVisited += visited.Count;
                if (supported) MarkVisitedSupported();
                else Detach(visited, result, bridgeFrontier, leafCheck);
            }

            // Phase 2: bridge. Every intact island node is now known to be supported.
            SortUnique(bridgeFrontier);
            foreach (int f in bridgeFrontier)
            {
                if (state[f] != NodeState.Intact || supportMark[f] == passId) continue;
                bool supported = SearchBridge(f);
                result.NodesVisited += visited.Count;
                if (supported) MarkVisitedSupported();
                else Detach(visited, result, null, leafCheck);
            }

            // Decorations whose every support was destroyed break.
            SortUnique(leafCheck);
            foreach (int l in leafCheck)
            {
                if (state[l] != NodeState.Intact || HasIntactStructuralNeighbor(l)) continue;
                state[l] = NodeState.Destroyed;
                IntactCount--;
                result.Destroyed.Add(l);
            }
            return result;
        }

        void CollectFrontier(int removed, List<int> islandFrontier, List<int> bridgeFrontier, List<int> leafCheck)
        {
            for (int k = adjStart[removed]; k < adjStart[removed + 1]; k++)
            {
                int n = adj[k];
                if (state[n] != NodeState.Intact || pendingSet.Contains(n)) continue;
                if (leaf[n]) leafCheck.Add(n);
                else if (leaf[removed]) continue;                 // a decoration never supports anything
                else if (region[n] == StructureRegion.Bridge) bridgeFrontier.Add(n);
                else if (region[removed] != StructureRegion.Bridge) islandFrontier.Add(n);
                // island nodes next to a removed bridge piece never relied on it
            }
        }

        /// <summary>Best-first search inside one island region. Fills <see cref="visited"/>.</summary>
        bool SearchIsland(int start)
        {
            searchId++;
            visited.Clear();
            heap.Clear();
            byte r = region[start];
            searchMark[start] = searchId;
            visited.Add(start);
            heap.Push(heuristic[start], start);

            while (heap.Count > 0)
            {
                int u = heap.Pop();
                if (anchor[u] || supportMark[u] == passId) return true;
                for (int k = adjStart[u]; k < adjStart[u + 1]; k++)
                {
                    int v = adj[k];
                    if (searchMark[v] == searchId || state[v] != NodeState.Intact || leaf[v] || region[v] != r) continue;
                    searchMark[v] = searchId;
                    visited.Add(v);
                    heap.Push(heuristic[v], v);
                }
            }
            return false;
        }

        /// <summary>Breadth-first search inside the bridge: supported when it touches an intact island node.</summary>
        bool SearchBridge(int start)
        {
            searchId++;
            visited.Clear();
            queue.Clear();
            searchMark[start] = searchId;
            visited.Add(start);
            queue.Enqueue(start);
            bool supported = false;

            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                if (supportMark[u] == passId) supported = true;
                for (int k = adjStart[u]; k < adjStart[u + 1]; k++)
                {
                    int v = adj[k];
                    if (state[v] != NodeState.Intact || leaf[v]) continue;
                    if (region[v] != StructureRegion.Bridge) { supported = true; continue; }
                    if (searchMark[v] == searchId) continue;
                    searchMark[v] = searchId;
                    visited.Add(v);
                    queue.Enqueue(v);
                }
                if (supported) return true;
            }
            return false;
        }

        void MarkVisitedSupported()
        {
            foreach (int v in visited) supportMark[v] = passId;
        }

        void Detach(List<int> component, DestructionResult result, List<int> bridgeFrontier, List<int> leafCheck)
        {
            var nodes = new List<int>(component);
            foreach (int n in component)
            {
                state[n] = NodeState.Detached;
                IntactCount--;
            }

            foreach (int n in component)
            {
                for (int k = adjStart[n]; k < adjStart[n + 1]; k++)
                {
                    int v = adj[k];
                    if (state[v] != NodeState.Intact) continue;
                    if (leaf[v])
                    {
                        // The decoration falls with this section if nothing else holds it.
                        if (!HasIntactStructuralNeighbor(v))
                        {
                            state[v] = NodeState.Detached;
                            IntactCount--;
                            nodes.Add(v);
                        }
                    }
                    else if (bridgeFrontier != null && region[v] == StructureRegion.Bridge)
                    {
                        bridgeFrontier.Add(v);
                    }
                }
            }

            nodes.Sort();
            result.Detached.Add(nodes.ToArray());
        }

        bool HasIntactStructuralNeighbor(int l)
        {
            for (int k = adjStart[l]; k < adjStart[l + 1]; k++)
            {
                int v = adj[k];
                if (!leaf[v] && state[v] == NodeState.Intact) return true;
            }
            return false;
        }

        static void SortUnique(List<int> list)
        {
            if (list.Count < 2) return;
            list.Sort();
            int w = 1;
            for (int i = 1; i < list.Count; i++)
                if (list[i] != list[w - 1]) list[w++] = list[i];
            list.RemoveRange(w, list.Count - w);
        }

        // ------------------------------------------------------- full check

        /// <summary>
        /// Reference (non-incremental) computation: which intact nodes are supported right now.
        /// Used by tests and by the start-up validation, never during play.
        /// </summary>
        public bool[] ComputeSupportFull()
        {
            int n = state.Length;
            var supported = new bool[n];
            var q = new Queue<int>();

            for (int i = 0; i < n; i++)
                if (anchor[i] && state[i] == NodeState.Intact && !leaf[i]) { supported[i] = true; q.Enqueue(i); }

            while (q.Count > 0)               // islands (never through the bridge)
            {
                int u = q.Dequeue();
                for (int k = adjStart[u]; k < adjStart[u + 1]; k++)
                {
                    int v = adj[k];
                    if (supported[v] || state[v] != NodeState.Intact || leaf[v] || region[v] != region[u]) continue;
                    supported[v] = true;
                    q.Enqueue(v);
                }
            }

            for (int i = 0; i < n; i++)       // bridge pieces touching a supported island node
            {
                if (region[i] != StructureRegion.Bridge || leaf[i] || state[i] != NodeState.Intact || supported[i]) continue;
                for (int k = adjStart[i]; k < adjStart[i + 1]; k++)
                {
                    int v = adj[k];
                    if (region[v] != StructureRegion.Bridge && supported[v]) { supported[i] = true; q.Enqueue(i); break; }
                }
            }
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                for (int k = adjStart[u]; k < adjStart[u + 1]; k++)
                {
                    int v = adj[k];
                    if (supported[v] || state[v] != NodeState.Intact || leaf[v] || region[v] != StructureRegion.Bridge) continue;
                    supported[v] = true;
                    q.Enqueue(v);
                }
            }

            for (int i = 0; i < n; i++)       // decorations
            {
                if (!leaf[i] || state[i] != NodeState.Intact) continue;
                for (int k = adjStart[i]; k < adjStart[i + 1]; k++)
                    if (!leaf[adj[k]] && supported[adj[k]]) { supported[i] = true; break; }
            }
            return supported;
        }

        // ------------------------------------------------------------- heap

        sealed class MinHeap
        {
            int[] keys, values;
            public int Count { get; private set; }
            public MinHeap(int capacity) { keys = new int[capacity]; values = new int[capacity]; }
            public void Clear() => Count = 0;

            public void Push(int key, int value)
            {
                if (Count == keys.Length)
                {
                    Array.Resize(ref keys, Count * 2);
                    Array.Resize(ref values, Count * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (Less(keys[p], values[p], key, value)) break;
                    keys[i] = keys[p]; values[i] = values[p];
                    i = p;
                }
                keys[i] = key; values[i] = value;
            }

            public int Pop()
            {
                int top = values[0];
                int lastK = keys[--Count], lastV = values[Count];
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && Less(keys[c + 1], values[c + 1], keys[c], values[c])) c++;
                    if (Less(lastK, lastV, keys[c], values[c])) break;
                    keys[i] = keys[c]; values[i] = values[c];
                    i = c;
                }
                if (Count > 0) { keys[i] = lastK; values[i] = lastV; }
                return top;
            }

            // Ties broken by node index -> deterministic order.
            static bool Less(int k1, int v1, int k2, int v2) => k1 < k2 || (k1 == k2 && v1 < v2);
        }
    }
}
