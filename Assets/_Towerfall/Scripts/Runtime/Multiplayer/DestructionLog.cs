using System;
using System.Collections.Generic;
using Towerfall.Destruction;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>
    /// Records the destruction decided on this machine and replays destruction decided elsewhere, by node id,
    /// using only the public API of the existing destruction system (nothing in it is modified).
    ///
    /// Why node ids are enough: StructureSceneScanner sorts the pieces by region and name, so every machine that loads
    /// the same map gets the same node ids, and the structural graph is deterministic: replaying the same directly
    /// destroyed nodes in the same order reproduces the same lost-support sections. Only <see cref="DestructionResult.Destroyed"/>
    /// has to travel; detached sections are recomputed on each machine. <see cref="MapFingerprint"/> lets two machines
    /// check that they loaded the same map before trusting the ids.
    ///
    /// Host (authority): <see cref="Destroyed"/> grows with every resolve (event <see cref="Recorded"/> per batch);
    /// it is also the full state for a player joining late. Client: <see cref="ApplyRemote"/> destroys the received
    /// nodes; the graph resolves them in the next LateUpdate and StructureView presents them as usual.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DestructionLog : MonoBehaviour
    {
        [SerializeField] DestructionAuthority authority;

        readonly List<int> destroyed = new();
        public IReadOnlyList<int> Destroyed => destroyed;
        public event Action<int[]> Recorded;
        public DestructionAuthority Authority => authority;

        void Awake() { if (authority == null) authority = FindFirstObjectByType<DestructionAuthority>(); }
        void OnEnable() { if (authority != null) authority.Resolved += OnResolved; }
        void OnDisable() { if (authority != null) authority.Resolved -= OnResolved; }

        void OnResolved(DestructionResult result)
        {
            if (result.Destroyed.Count == 0) return;
            var batch = result.Destroyed.ToArray();
            destroyed.AddRange(batch);
            Recorded?.Invoke(batch);
        }

        /// <summary>Destroys nodes decided by the authority (ignores ids out of range or already gone).</summary>
        public int ApplyRemote(IReadOnlyList<int> nodes)
        {
            var g = authority != null ? authority.Graph : null;
            if (g == null) return 0;
            int n = 0;
            foreach (int id in nodes) if (id >= 0 && id < g.NodeCount && g.IsIntact(id)) { authority.DestroyNode(id); n++; }
            return n;
        }

        /// <summary>FNV-1a hash of the ordered stable ids of the scanned map (same value on every machine with the same map).</summary>
        public static uint MapFingerprint(StructureScan scan)
        {
            uint h = 2166136261;
            if (scan?.Pieces == null) return h;
            foreach (var p in scan.Pieces)
            {
                foreach (char c in p.StableId) { h ^= c; h *= 16777619; }
                h ^= '|'; h *= 16777619;
            }
            return h;
        }

        /// <summary>Stable ids ("region:name") of nodes, for logs and diagnostics.</summary>
        public static string[] StableIds(StructureScan scan, IReadOnlyList<int> nodes)
        {
            var r = new string[nodes.Count];
            for (int i = 0; i < r.Length; i++) r[i] = scan.Pieces[nodes[i]].StableId;
            return r;
        }
    }
}
