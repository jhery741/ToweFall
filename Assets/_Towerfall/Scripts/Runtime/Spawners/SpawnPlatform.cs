using System;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Spawners
{
    public enum SpawnState : byte
    {
        /// <summary>At rest, upright, on a valid surface, with room above, for at least the settle time.</summary>
        Available = 0,
        /// <summary>Moving, tilted, unsupported or blocked. Temporary.</summary>
        Unavailable = 1,
        /// <summary>Crossed killY. Permanent: a lost platform never becomes available again.</summary>
        Lost = 2,
    }

    /// <summary>
    /// A physical spawn platform (Rigidbody on the Generator layer). It is NOT part of the structural
    /// graph: it never takes damage, never anchors anything and its movement does not affect the
    /// destruction system. It only reports whether it could be used to spawn.
    ///
    /// Availability, re-evaluated a few times per second:
    ///   1. at rest (sleeping, or linear speed &lt; maxSpeed and angular speed &lt; maxAngularSpeed);
    ///   2. upright (tilt &lt;= maxTilt degrees);
    ///   3. supported: at least 3 of 5 short rays from its base (centre + corners) hit a valid
    ///      surface - an INTACT structural piece of the graph, a detached section that is at rest,
    ///      or (verified indirect support) another platform that is itself DIRECTLY supported by the
    ///      structure (3 of 5 rays on structure only), at rest, upright and not lost. A platform
    ///      resting on a platform never supports a third one: the lower platform's own check only
    ///      looks at the structure, so there are no chains and no circular references;
    ///   4. room above for a player capsule (1.8 x 0.4);
    /// all of them continuously for settleTime seconds. Losing any of them makes it Unavailable at
    /// once. Crossing killY makes it Lost for good (deactivated).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class SpawnPlatform : MonoBehaviour
    {
        [SerializeField] Team team;
        [Tooltip("1..6 = tower floor, 7 = roof terrace.")]
        [SerializeField] int level;
        [Tooltip("0..3, corner of the room.")]
        [SerializeField] int corner;

        [Header("Availability")]
        [SerializeField] float settleTime = 0.75f;
        [SerializeField] float maxTilt = 25f;
        [SerializeField] float maxSpeed = 0.15f;
        [SerializeField] float maxAngularSpeed = 0.2f;
        [SerializeField] float checkInterval = 0.2f;
        [SerializeField] float killY = -40f;

        [Header("Geometry (local, platform centred on its pivot)")]
        [SerializeField] Vector3 size = new(2.4f, 0.4f, 2.4f);
        [SerializeField] float supportProbe = 0.15f;      // how far below the base a surface still counts
        [SerializeField] float playerHeight = 1.8f;
        [SerializeField] float playerRadius = 0.4f;

        public Team Team => team;
        public int Level => level;
        public int Corner => corner;
        public SpawnState State { get; private set; } = SpawnState.Unavailable;
        public Rigidbody Body { get; private set; }
        public float KillY => killY;
        public Vector3 Size => size;
        /// <summary>Where a player would stand: centre of the top face.</summary>
        public Vector3 SpawnPoint => transform.position + transform.up * (size.y * 0.5f);

        public event Action<SpawnPlatform, SpawnState> StateChanged;

        /// <summary>Optional: lets the platform check that its support is intact in the structural graph.</summary>
        public DestructionAuthority Authority { get; set; }

        float nextCheck, validSince = -1f;
        readonly RaycastHit[] hits = new RaycastHit[4];
        readonly Collider[] blockers = new Collider[4];
        int supportMask, clearanceMask, debrisLayer;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            supportMask = LayerMask.GetMask("Block", "Debris", "Environment", "Generator");
            clearanceMask = LayerMask.GetMask("Block", "Debris", "Generator");
            debrisLayer = LayerMask.NameToLayer("Debris");
        }

        /// <summary>Editor/builder setup.</summary>
        public void Configure(Team t, int lvl, int cornerIndex)
        {
            team = t;
            level = lvl;
            corner = cornerIndex;
        }

        void FixedUpdate()
        {
            if (State == SpawnState.Lost) return;
            if (transform.position.y < killY)
            {
                SetState(SpawnState.Lost);
                gameObject.SetActive(false);
                return;
            }
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval;

            if (!IsValidNow()) validSince = -1f;
            else if (validSince < 0f) validSince = Time.time;
            SetState(validSince >= 0f && Time.time - validSince >= settleTime ? SpawnState.Available : SpawnState.Unavailable);
        }

        void SetState(SpawnState s)
        {
            if (State == s || State == SpawnState.Lost) return;
            if (s == SpawnState.Lost) Towerfall.Audio.Sfx.Play("spawner_lost", transform.position);   // 2026-12-13 audio
            State = s;
            StateChanged?.Invoke(this, s);
        }

        /// <summary>
        /// The platform was just pushed or moved (explosion impulse, teleport): wakes the body, restarts
        /// the settle timer and takes it out of service AT ONCE. An impulse only shows in the velocity
        /// after the next physics step, so without this the platform would still read Available - and
        /// at rest - until its next check, and could be handed to a respawning player in that window.
        /// It becomes Available again through the usual checks (valid for settleTime seconds).
        /// </summary>
        public void Disturb()
        {
            if (State == SpawnState.Lost) return;
            Body.WakeUp();
            validSince = -1f;
            nextCheck = 0f;
            SetState(SpawnState.Unavailable);
        }

        // ------------------------------------------------------------------ checks

        public bool IsAtRest => Body.IsSleeping() ||
                                (Body.linearVelocity.magnitude < maxSpeed && Body.angularVelocity.magnitude < maxAngularSpeed);

        public float Tilt => Vector3.Angle(transform.up, Vector3.up);

        public bool IsValidNow() => IsAtRest && Tilt <= maxTilt && SupportHits() >= 3 && HasRoomAbove();

        /// <summary>
        /// Can this platform carry another one? Only when it stands on the structure itself (no
        /// platform below it counts here), is at rest, upright and not lost.
        /// </summary>
        public bool IsDirectlySupported =>
            State != SpawnState.Lost && isActiveAndEnabled && IsAtRest && Tilt <= maxTilt && StructureSupportHits() >= 3;

        /// <summary>True when at least one support probe currently rests on another platform.</summary>
        public bool IsStacked { get; private set; }

        /// <summary>Number of the 5 base probes that touch a valid surface (structure or a verified platform).</summary>
        public int SupportHits() => CountSupport(allowPlatforms: true);

        /// <summary>Number of the 5 base probes that touch the structure (platforms ignored).</summary>
        public int StructureSupportHits() => CountSupport(allowPlatforms: false);

        int CountSupport(bool allowPlatforms)
        {
            bool stacked = false;
            float hx = size.x * 0.5f - 0.1f, hz = size.z * 0.5f - 0.1f, by = -size.y * 0.5f + 0.05f;
            int count = 0;
            for (int i = 0; i < 5; i++)
            {
                var local = i == 0 ? new Vector3(0f, by, 0f)
                          : new Vector3((i & 1) == 0 ? -hx : hx, by, i < 3 ? -hz : hz);
                var origin = transform.TransformPoint(local);
                int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 0.05f + supportProbe, supportMask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    var c = hits[k].collider;
                    if (c.attachedRigidbody == Body) continue;                       // never itself
                    var other = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<SpawnPlatform>() : null;
                    if (other != null)
                    {
                        // Verified indirect support: the platform below must stand on the structure itself.
                        if (allowPlatforms && other.IsDirectlySupported) { stacked = true; count++; break; }
                        continue;
                    }
                    if (IsValidSupport(c)) { count++; break; }
                }
            }
            if (allowPlatforms) IsStacked = stacked;
            return count;
        }

        bool IsValidSupport(Collider c)
        {
            // A detached section counts only once it has come to rest (e.g. on the island).
            if (c.gameObject.layer == debrisLayer)
            {
                var rb = c.attachedRigidbody;
                return rb != null && rb.GetComponent<DetachedChunk>() != null &&
                       (rb.IsSleeping() || rb.linearVelocity.magnitude < maxSpeed);
            }
            // Structural pieces must still be intact in the graph (destroyed ones are deactivated anyway).
            var scan = Authority != null ? Authority.Scan : null;
            if (scan != null && scan.ColliderToNode.TryGetValue(c, out int node))
                return scan.Graph.IsIntact(node);
            return c.attachedRigidbody == null;   // any other static surface of the world
        }

        public bool HasRoomAbove()
        {
            var top = SpawnPoint + Vector3.up * 0.05f;
            var p0 = top + Vector3.up * playerRadius;
            var p1 = top + Vector3.up * (playerHeight - playerRadius);
            int n = Physics.OverlapCapsuleNonAlloc(p0, p1, playerRadius, blockers, clearanceMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (blockers[i].attachedRigidbody != Body && BlocksPlayerSpace(blockers[i])) return false;
            return true;
        }

        /// <summary>
        /// Whether a collider takes room a player would need. Cosmetic debris cubes (Debris layer, not part
        /// of a detached section) do not: players never collide with the Debris layer, and they vanish in seconds.
        /// Detached sections (Debris layer, DetachedChunk body) do block.
        /// </summary>
        public static bool BlocksPlayerSpace(Collider c)
        {
            if (c.gameObject.layer != LayerMask.NameToLayer("Debris")) return true;
            var rb = c.attachedRigidbody;
            return rb != null && rb.GetComponent<DetachedChunk>() != null;
        }
    }
}
