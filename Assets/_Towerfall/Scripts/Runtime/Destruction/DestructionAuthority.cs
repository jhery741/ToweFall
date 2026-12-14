using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Towerfall.Destruction
{
    /// <summary>
    /// Authoritative destruction simulation. In this prototype it runs locally; in multiplayer it
    /// will run only on the server and broadcast each <see cref="DestructionResult"/> (node ids).
    ///
    /// Damage is applied immediately; the integrity pass runs once per frame (LateUpdate) for
    /// every node destroyed during that frame.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class DestructionAuthority : MonoBehaviour
    {
        [SerializeField] BlockMaterialTable materials;
        [SerializeField] StructureView view;
        [Tooltip("Layers that explosions can damage. Generators are excluded in this prototype.")]
        [SerializeField] LayerMask damageMask;

        public StructureScan Scan { get; private set; }
        public StructureGraph Graph => Scan?.Graph;
        public event Action<DestructionResult> Resolved;

        // ---- stats (HUD)
        public double LastResolveMs { get; private set; }
        public double MaxResolveMs { get; private set; }
        public int LastNodesVisited { get; private set; }
        public int LastDestroyed { get; private set; }
        public int LastDetachedNodes { get; private set; }
        public int TotalDestroyed { get; private set; }
        public int TotalSections { get; private set; }
        public int LastExplosionHits { get; private set; }

        Collider[] overlap = new Collider[1024];   // grows when a big explosion fills it (bombs reach 13.5 m since 2026-12-09)
        /// <summary>Colliders found by the last explosion (tests: big radii are never cut short).</summary>
        public int LastOverlapCount { get; private set; }
        /// <summary>Pieces damaged directly by the last explosion (read only; tests check they are all inside its radius).</summary>
        public System.Collections.Generic.IReadOnlyList<int> LastDamagedNodes => sortedNodes;
        readonly Dictionary<int, float> damageByNode = new();
        readonly List<int> sortedNodes = new();
        Vector3 lastImpact;

        void Awake()
        {
            if (damageMask.value == 0) damageMask = LayerMask.GetMask("Block");
            var root = GameObject.Find(StructureSceneScanner.MapRootName);
            if (root == null)
            {
                Debug.LogError("[Towerfall] DestructionAuthority: 'Towerfall_Map' not found in the scene.");
                enabled = false;
                return;
            }

            Scan = StructureSceneScanner.Scan(root, materials);
            foreach (var w in Scan.Warnings) Debug.LogWarning("[Towerfall] " + w);
            Debug.Log($"[Towerfall] Structure graph: {Scan.Graph.NodeCount} nodes, anchors red {Scan.AnchorCount[0]} / blue {Scan.AnchorCount[1]}, " +
                      $"unsupported at start {Scan.UnsupportedAtStart}, built in {Scan.BuildMilliseconds:0.0} ms");
            if (Scan.UnsupportedAtStart > 0)
                Debug.LogWarning($"[Towerfall] {Scan.UnsupportedAtStart} pieces have no path to an anchor at start.");
        }

        /// <summary>
        /// Damages every destructible piece inside the sphere: damage = maxDamage * (1 - d / radius),
        /// d = distance from the centre to the closest point of the piece. Returns pieces hit.
        /// </summary>
        public int ApplyExplosion(Vector3 center, float radius, float maxDamage) => ApplyExplosion(center, radius, maxDamage, -1);

        /// <summary>
        /// Same explosion, but pieces of <paramref name="protectedRegion"/> (a <see cref="StructureRegion"/> value: the
        /// structure of the shooter's own team) take no damage. -1 = nothing protected. Radius and damage are unchanged.
        /// </summary>
        public int ApplyExplosion(Vector3 center, float radius, float maxDamage, int protectedRegion)
        {
            if (Graph == null || radius <= 0f) return 0;
            lastImpact = center;
            damageByNode.Clear();

            int count = Physics.OverlapSphereNonAlloc(center, radius, overlap, damageMask, QueryTriggerInteraction.Ignore);
            while (count == overlap.Length)                      // full: some colliders may be missing, look again with room
            {
                overlap = new Collider[overlap.Length * 2];
                count = Physics.OverlapSphereNonAlloc(center, radius, overlap, damageMask, QueryTriggerInteraction.Ignore);
            }
            LastOverlapCount = count;
            for (int i = 0; i < count; i++)
            {
                var c = overlap[i];
                if (!Scan.ColliderToNode.TryGetValue(c, out int node) || !Graph.IsIntact(node)) continue;
                if (protectedRegion >= 0 && Scan.Pieces[node].Region == protectedRegion) { ProtectedHits++; continue; }
                float d = Vector3.Distance(center, c.ClosestPoint(center));
                float dmg = maxDamage * (1f - d / radius);
                if (dmg <= 0f) continue;
                if (!damageByNode.TryGetValue(node, out float prev) || dmg > prev) damageByNode[node] = dmg;
            }

            sortedNodes.Clear();
            sortedNodes.AddRange(damageByNode.Keys);
            sortedNodes.Sort();                                  // deterministic application order
            foreach (int node in sortedNodes) Graph.Damage(node, damageByNode[node]);

            LastExplosionHits = sortedNodes.Count;
            return sortedNodes.Count;
        }

        /// <summary>Pieces spared so far because they belong to the shooter's own structure.</summary>
        public int ProtectedHits { get; private set; }

        /// <summary>Destroys one piece directly (debug / future generator logic).</summary>
        public void DestroyNode(int node) => Graph?.Destroy(node);

        void LateUpdate()
        {
            if (Graph == null || !Graph.HasPending) return;

            var watch = Stopwatch.StartNew();
            var result = Graph.Resolve();
            LastResolveMs = watch.Elapsed.TotalMilliseconds;
            MaxResolveMs = Math.Max(MaxResolveMs, LastResolveMs);
            LastNodesVisited = result.NodesVisited;
            LastDestroyed = result.Destroyed.Count;
            LastDetachedNodes = 0;
            foreach (var section in result.Detached) LastDetachedNodes += section.Length;
            TotalDestroyed += result.Destroyed.Count;
            TotalSections += result.Detached.Count;

            if (view != null) view.Apply(result, Scan, lastImpact);
            Resolved?.Invoke(result);
        }

        void OnDrawGizmosSelected()
        {
            if (Scan == null) return;
            Gizmos.color = Color.green;
            for (int i = 0; i < Scan.Pieces.Length; i++)
                if (Scan.Pieces[i].Anchor && Graph.IsIntact(i))
                    Gizmos.DrawWireCube(Scan.Pieces[i].Bounds.center, Scan.Pieces[i].Bounds.size * 1.02f);
        }
    }
}
