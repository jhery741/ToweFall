using System;
using System.Collections.Generic;
using Towerfall.Combat;
using Towerfall.Destruction;
using UnityEngine;

namespace Towerfall.Spawners
{
    /// <summary>
    /// Physical behaviour of the spawn platforms (no spawning logic here):
    /// - explosions push them: an impulse applied at the point of the platform closest to the blast,
    ///   so they slide and spin; strength falls off linearly to zero at the blast radius;
    /// - when the structure changes (DestructionAuthority.Resolved) every platform is woken up, so a
    ///   sleeping body never stays floating where a floor used to be.
    /// The same settings are used for both teams.
    ///
    /// Each component only handles the platforms of ITS OWN registry (the platforms under the
    /// registry's object - the same set SpawnRegistry collects). With one system per team (red and
    /// blue roots) every explosion is seen by both systems, but each platform is pushed by exactly one
    /// of them, and at most once per explosion.
    ///
    /// Runtime guard: a registry can be handled by ONE active system. OnEnable reserves the registry
    /// before subscribing to anything; if another system already owns it, this one logs an error,
    /// does not subscribe and disables itself. OnDisable/OnDestroy release the registry only if this
    /// component had reserved it.
    /// </summary>
    public sealed class SpawnPlatformPhysics : MonoBehaviour
    {
        [SerializeField] ExplosionSystem explosions;
        [SerializeField] DestructionAuthority authority;
        [SerializeField] SpawnRegistry registry;

        [Tooltip("Velocity change (m/s) given to a platform hit at the centre of a blast (scaled by the explosion's impulse scale).")]
        [SerializeField] float maxVelocityChange = 7f;           // tuned: SpawnerPhysicsPlayTests.Sweep_ImpulseAndMass
        [Tooltip("Upward share of the push direction (0 = purely radial).")]
        [SerializeField, Range(0f, 1f)] float upwardBias = 0.25f;  // tuned (0.35+ flips them on direct hits)
        [Tooltip("Where the push is applied: 0 = centre of mass (no spin), 1 = point closest to the blast (most spin).")]
        [SerializeField, Range(0f, 1f)] float spin = 0.2f;        // tuned

        public float MaxVelocityChange { get => maxVelocityChange; set => maxVelocityChange = value; }
        public float UpwardBias { get => upwardBias; set => upwardBias = value; }
        public float Spin { get => spin; set => spin = value; }
        public int PushesApplied { get; private set; }
        public SpawnRegistry Registry => registry;

        /// <summary>Raised for every push actually applied: platform and impulse (N*s).</summary>
        public event Action<SpawnPlatform, Vector3> Pushed;

        readonly Collider[] overlap = new Collider[32];
        readonly HashSet<SpawnPlatform> pushedThisBlast = new();
        int generatorMask;
        bool claimed;

        /// <summary>True while this component owns its registry (and is therefore allowed to push).</summary>
        public bool IsRegistryOwner => claimed;

        void Awake()
        {
            generatorMask = LayerMask.GetMask("Generator");
            if (registry == null) registry = GetComponent<SpawnRegistry>();
            if (registry == null)
                Debug.LogWarning($"[Towerfall] {name}: SpawnPlatformPhysics has no SpawnRegistry; it will not push any platform.");
        }

        /// <summary>Whether this system handles the platform (it belongs to this system's registry).</summary>
        public bool Manages(SpawnPlatform platform) =>
            registry != null && platform != null && platform.transform.IsChildOf(registry.transform);

        /// <summary>How many of the given systems handle the platform (must be exactly 1).</summary>
        public static int ManagerCount(SpawnPlatform platform, IEnumerable<SpawnPlatformPhysics> systems)
        {
            int c = 0;
            foreach (var s in systems)
                if (s != null && s.Manages(platform)) c++;
            return c;
        }

        void Start()
        {
            if (!claimed) return;
            foreach (var p in registry.All) p.Authority = authority;
        }

        void OnEnable()
        {
            claimed = false;
            if (registry == null) return;   // already warned in Awake: nothing to handle
            // Reserve the registry BEFORE subscribing to anything.
            if (!registry.TryClaim(this))
            {
                var current = registry.Owner;
                Debug.LogError($"[Towerfall] {name}: SpawnRegistry '{registry.name}' is already handled by " +
                               $"SpawnPlatformPhysics on '{(current != null ? current.name : "?")}'. This SpawnPlatformPhysics " +
                               "is rejected and disabled; it will not push any platform.", this);
                enabled = false;          // OnDisable runs, but releases nothing: this component never claimed
                return;
            }
            claimed = true;
            if (explosions != null) explosions.Detonated += OnDetonated;
            if (authority != null) authority.Resolved += OnResolved;
        }

        void OnDisable()
        {
            if (!claimed) return;          // a rejected component never subscribed and owns nothing
            if (explosions != null) explosions.Detonated -= OnDetonated;
            if (authority != null) authority.Resolved -= OnResolved;
            registry.Release(this);
            claimed = false;
        }

        void OnDetonated(Vector3 center, float radius, float impulseScale)
        {
            if (!claimed) return;
            int n = Physics.OverlapSphereNonAlloc(center, radius, overlap, generatorMask, QueryTriggerInteraction.Ignore);
            pushedThisBlast.Clear();
            for (int i = 0; i < n; i++)
            {
                var platform = overlap[i].GetComponentInParent<SpawnPlatform>();
                if (platform == null || platform.State == SpawnState.Lost) continue;
                if (!Manages(platform)) continue;                 // another team's (or another system's) platform
                if (!pushedThisBlast.Add(platform)) continue;     // one push per platform and explosion
                var rb = platform.Body;
                Vector3 contact = overlap[i].ClosestPoint(center);
                float d = Vector3.Distance(center, contact);
                float falloff = 1f - d / radius;
                if (falloff <= 0f) continue;

                Vector3 dir = rb.worldCenterOfMass - center;
                dir.y = Mathf.Max(dir.y, 0f);
                dir = dir.sqrMagnitude < 1e-4f ? Vector3.up : dir.normalized;
                dir = (dir * (1f - upwardBias) + Vector3.up * upwardBias).normalized;

                Vector3 at = Vector3.Lerp(rb.worldCenterOfMass, contact, spin);
                Vector3 impulse = dir * (rb.mass * maxVelocityChange * falloff * impulseScale);
                rb.AddForceAtPosition(impulse, at, ForceMode.Impulse);
                platform.Disturb();
                PushesApplied++;
                Pushed?.Invoke(platform, impulse);
            }
        }

        void OnResolved(DestructionResult result)
        {
            if (!claimed || result.IsEmpty) return;
            // Only wake them: a platform whose support is gone will start falling (and become
            // unavailable through its own checks); the others stay available.
            foreach (var p in registry.All)
                if (p.State != SpawnState.Lost && p.isActiveAndEnabled) p.Body.WakeUp();
        }
    }
}
