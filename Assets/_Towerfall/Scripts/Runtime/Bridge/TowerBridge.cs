using System;
using System.Collections.Generic;
using Towerfall.Destruction;
using UnityEngine;

namespace Towerfall.Bridge
{
    public enum BridgeState : byte
    {
        /// <summary>Both ends rest on connected structural floor: kinematic, horizontal, walkable.</summary>
        Supported = 0,
        /// <summary>Only the red end is supported: dynamic, hinged at the red end.</summary>
        HangingFromRed = 1,
        /// <summary>Only the blue end is supported: dynamic, hinged at the blue end.</summary>
        HangingFromBlue = 2,
        /// <summary>No end supported: falls as one body.</summary>
        Falling = 3,
        /// <summary>Crossed killY: removed.</summary>
        Gone = 4,
    }

    /// <summary>
    /// Central bridge: one indestructible slab, one Rigidbody, never part of the structural graph
    /// (it lives outside Towerfall_Map and on the Environment layer, which explosions never damage).
    ///
    /// Each end rests on the structural floor of its tower. An end is supported when at least
    /// <see cref="minSupportedFraction"/> of its bearing footprint lies on pieces that are both intact
    /// AND connected to their island's anchors (StructureGraph.ComputeSupportFull): a detached section
    /// that still exists physically never counts, and side pieces (walls beside the door, lintel,
    /// cornice) are not part of the footprint, so losing them changes nothing.
    ///
    /// Physics (2026-12-12, user): kinematic while at least ONE end is supported: it stays still, held by the
    /// remaining tower (the HangingFrom* states keep their names but no longer swing; before, a hinge let it hang
    /// "like a rope"). When both are lost it falls; below killY it is deactivated. Support is never regained.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TowerBridge : MonoBehaviour
    {
        [Serializable]
        public sealed class End
        {
            public string Name = "End";
            [Tooltip("StructureRegion of the tower this end rests on (0 red, 1 blue).")]
            public byte Region;
            [Tooltip("World AABB of the end's bearing footprint (y = underside of the end).")]
            public Vector3 FootprintMin, FootprintMax;
            [Tooltip("World point on the hinge axis (underside of the slab at the facade).")]
            public Vector3 Pivot;

            [NonSerialized] public readonly List<(int node, float area)> Supports = new();
            [NonSerialized] public float SupportedFraction;
            [NonSerialized] public bool Supported;

            public float FootprintArea => (FootprintMax.x - FootprintMin.x) * (FootprintMax.z - FootprintMin.z);
        }

        [SerializeField] DestructionAuthority authority;
        [SerializeField] End red = new() { Name = "Red", Region = StructureRegion.RedIsland };
        [SerializeField] End blue = new() { Name = "Blue", Region = StructureRegion.BlueIsland };
        [Tooltip("Share of an end's footprint that must rest on connected structure for the end to hold.")]
        [SerializeField, Range(0.05f, 1f)] float minSupportedFraction = 0.3f;
        [SerializeField] float killY = -40f;
        [Tooltip("Tower pieces closer than this to the hinge are ignored by the bridge's colliders (no jitter at the pivot).")]
        [SerializeField] float hingeClearance = 3f;
        [Tooltip("Island terrains. Ignored by the bridge's colliders only once both supports are lost, so it falls into the void instead of landing across the islands.")]
        [SerializeField] Transform[] islands = Array.Empty<Transform>();

        public BridgeState State { get; private set; } = BridgeState.Supported;
        public End Red => red;
        public End Blue => blue;
        public float MinSupportedFraction => minSupportedFraction;
        public float KillY => killY;
        public ConfigurableJoint Hinge { get; private set; }
        /// <summary>True once free fall has switched off the contacts with the island terrains.</summary>
        public bool IgnoresIslands { get; private set; }
        public IReadOnlyList<Transform> Islands => islands;
        public double LastEvaluationMs { get; private set; }
        public event Action<TowerBridge, BridgeState> StateChanged;

        Rigidbody body;
        Collider[] own;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            own = GetComponentsInChildren<Collider>(true);
        }

        void OnEnable()
        {
            if (authority != null) authority.Resolved += OnResolved;
        }

        void OnDisable()
        {
            if (authority != null) authority.Resolved -= OnResolved;
        }

        void Start()
        {
            if (authority == null || authority.Scan == null)
            {
                Debug.LogError($"[Towerfall] {name}: TowerBridge needs the DestructionAuthority of the scene.", this);
                enabled = false;
                return;
            }
            FindSupports(authority.Scan, red);
            FindSupports(authority.Scan, blue);
            Evaluate();
        }

        void OnResolved(DestructionResult result)
        {
            if (State == BridgeState.Falling || State == BridgeState.Gone || result.IsEmpty) return;
            Evaluate();
        }

        void FixedUpdate()
        {
            if (State == BridgeState.Supported || State == BridgeState.Gone) return;
            if (body.worldCenterOfMass.y < killY)
            {
                SetState(BridgeState.Gone);
                gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------- support

        /// <summary>Structural pieces of the end's tower whose top touches the end's underside inside its footprint.</summary>
        public static void FindSupports(StructureScan scan, End end)
        {
            end.Supports.Clear();
            for (int i = 0; i < scan.Pieces.Length; i++)
            {
                var p = scan.Pieces[i];
                if (p.Leaf || p.Region != end.Region) continue;
                var b = p.Bounds;
                if (Mathf.Abs(b.max.y - end.FootprintMin.y) > 0.05f) continue;
                float dx = Mathf.Min(b.max.x, end.FootprintMax.x) - Mathf.Max(b.min.x, end.FootprintMin.x);
                float dz = Mathf.Min(b.max.z, end.FootprintMax.z) - Mathf.Max(b.min.z, end.FootprintMin.z);
                if (dx > 0.01f && dz > 0.01f) end.Supports.Add((i, dx * dz));
            }
        }

        /// <summary>Share of the footprint resting on pieces that are intact and connected to their anchors.</summary>
        public static float SupportedFraction(StructureGraph graph, End end, bool[] connected)
        {
            float area = 0f;
            foreach (var (node, a) in end.Supports)
                if (graph.IsIntact(node) && connected[node]) area += a;
            return area / Mathf.Max(end.FootprintArea, 1e-4f);
        }

        /// <summary>Re-checks both ends against the real connectivity of the graph and applies the state.</summary>
        public void Evaluate()
        {
            if (authority == null || authority.Graph == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var connected = authority.Graph.ComputeSupportFull();   // real connectivity, not just "not destroyed"
            foreach (var end in new[] { red, blue })
            {
                end.SupportedFraction = SupportedFraction(authority.Graph, end, connected);
                end.Supported = end.SupportedFraction >= minSupportedFraction;
            }
            LastEvaluationMs = sw.Elapsed.TotalMilliseconds;

            var next = red.Supported && blue.Supported ? BridgeState.Supported
                     : red.Supported ? BridgeState.HangingFromRed
                     : blue.Supported ? BridgeState.HangingFromBlue
                     : BridgeState.Falling;
            if (next == State) return;
            // Support only ever decreases: never go back to a more supported state.
            if (State != BridgeState.Supported && next == BridgeState.Supported) return;
            Apply(next);
        }

        // ------------------------------------------------------------------- physics

        void Apply(BridgeState next)
        {
            if (Hinge != null) { Destroy(Hinge); Hinge = null; }
            // 2026-12-12 (user): while ONE end still rests on its tower the bridge stays exactly where it is (kinematic,
            // no hinge, no swinging "like a rope"); it only falls when both ends are lost.
            if (next == BridgeState.Supported || next == BridgeState.HangingFromRed || next == BridgeState.HangingFromBlue)
            {
                body.isKinematic = true;
            }
            else
            {
                if (body.isKinematic)
                {
                    body.isKinematic = false;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.WakeUp();
                if (next == BridgeState.HangingFromRed) AddHinge(red);
                else if (next == BridgeState.HangingFromBlue) AddHinge(blue);
                else if (next == BridgeState.Falling) { IgnoreIslands(); Towerfall.Audio.Sfx.Play("bridge_collapse", transform.position); }   // 2026-12-13 audio
            }
            SetState(next);
        }

        void AddHinge(End end)
        {
            var j = gameObject.AddComponent<ConfigurableJoint>();
            j.autoConfigureConnectedAnchor = false;
            j.connectedBody = null;                                    // anchored to the world at the floor edge
            j.anchor = transform.InverseTransformPoint(end.Pivot);
            j.connectedAnchor = end.Pivot;
            j.axis = transform.InverseTransformDirection(Vector3.right); // hinge about world X (across the bridge)
            j.secondaryAxis = transform.InverseTransformDirection(Vector3.up);
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            j.angularXMotion = ConfigurableJointMotion.Free;
            j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
            j.projectionMode = JointProjectionMode.PositionAndRotation;
            j.projectionDistance = 0.05f;
            j.projectionAngle = 1f;
            j.enablePreprocessing = false;
            Hinge = j;

            // No contact between the bridge and the tower pieces right at the hinge (they would fight the joint).
            var scan = authority.Scan;
            for (int i = 0; i < scan.Pieces.Length; i++)
            {
                var p = scan.Pieces[i];
                if (p.Region != end.Region) continue;
                if (p.Bounds.SqrDistance(end.Pivot) > hingeClearance * hingeClearance) continue;
                foreach (var c in p.Colliders)
                    foreach (var o in own)
                        if (c != null && o != null) Physics.IgnoreCollision(o, c, true);
            }
        }

        /// <summary>
        /// Free fall only: the bridge stops touching the island terrains (never the towers), so it
        /// cannot come to rest across the islands as a ground-level path. Per collider pair, the
        /// project's collision matrix is untouched.
        /// </summary>
        void IgnoreIslands()
        {
            if (IgnoresIslands) return;
            foreach (var island in islands)
            {
                if (island == null) continue;
                foreach (var c in island.GetComponentsInChildren<Collider>(true))
                    foreach (var o in own)
                        if (o != null) Physics.IgnoreCollision(o, c, true);
            }
            IgnoresIslands = true;
        }

        void SetState(BridgeState s)
        {
            State = s;
            StateChanged?.Invoke(this, s);
            Debug.Log($"[Towerfall] Bridge: {s} (red support {red.SupportedFraction:P0}, blue support {blue.SupportedFraction:P0})");
        }
    }
}
