using Towerfall.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Physical bomb (PF_NetBomb: sphere, Rigidbody, bouncy physics material, NetworkTransform + NetworkRigidbody).
    ///
    ///  - Physics only on the host: it falls, bounces, rolls and is pushed by other explosions (ExplosionSystem.Detonated);
    ///    the other machines see it move through the NetworkTransform (their Rigidbody is kinematic).
    ///  - It never explodes on contact: only when its fuse ends (<see cref="fuse"/> seconds after it is dropped, counted
    ///    by the host).
    ///  - The explosion is the existing one (ExplosionSystem.Detonate with this bomb's radius and block damage), caused by
    ///    the player who dropped it: blocks of that player's own structure are spared, enemy blocks are destroyed, and the
    ///    destroyed blocks reach every machine through the existing destruction sync. The other machines only play the
    ///    effect (DetonateVisualRpc). One explosion per bomb (<see cref="exploded"/>), then it is despawned.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NetBomb : NetworkBehaviour
    {
        [Tooltip("Seconds from the drop to the explosion.")]
        [SerializeField] float fuse = 3f;
        [Tooltip("Explosion radius (m); a bazooka rocket is 3.5.")]
        [SerializeField] float blastRadius = 4.5f;
        [Tooltip("Damage to the blocks at the centre (falls to 0 at the radius); a rocket does 130.")]
        [SerializeField] float blockDamage = 160f;
        [Tooltip("Push of physical objects (spawn platforms, other bombs) relative to a rocket.")]
        [SerializeField] float impulseScale = 1.5f;
        [Tooltip("Push this bomb receives from another explosion (velocity change at the centre, m/s).")]
        [SerializeField] float pushedBy = 6f;

        /// <summary>Client id of the player who dropped it (protection of that player's structure).</summary>
        public readonly NetworkVariable<ulong> DropperClientId = new(ulong.MaxValue, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public float Fuse => fuse;
        public float BlastRadius => blastRadius;
        public float BlockDamage => blockDamage;
        public float ImpulseScale => impulseScale;
        public Rigidbody Body { get; private set; }
        public Transform Dropper { get; private set; }     // host: the dropper's root (instigator of the explosion)
        /// <summary>Host: team of the dropper, remembered at the drop (players of this team take no damage from it).</summary>
        public Towerfall.Gameplay.Team DropperTeam { get; private set; }
        public bool HasDropperTeam { get; private set; }
        public float DroppedAt { get; private set; } = -1f;
        public bool Exploded => exploded;

        /// <summary>Host: explosions caused by bombs since start-up. Any machine: explosion effects shown.</summary>
        public static int HostDetonations { get; private set; }
        /// <summary>2026-12-13 (audio): server time at which this bomb explodes (its real fuse), so every machine beeps in time.</summary>
        public readonly NetworkVariable<double> FuseEnd = new(0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Any machine: where the countdown recording started (seconds into it, -1 = not yet), at what pitch, and
        /// the local time the bomb's fuse ends (tests: the recording ends with the explosion).</summary>
        public float CountdownOffset { get; private set; } = -1f;
        public float CountdownPitch { get; private set; } = 1f;
        public float CountdownEndsAt { get; private set; } = -1f;
        /// <summary>Host: bombs that exploded with the mega bomb ability (x2).</summary>
        public static int MegaExplosions { get; private set; }
        public static int EffectsShown { get; private set; }
        public static event System.Action<NetBomb> HostExploded;

        bool exploded; float despawnAt = -1f; ExplosionSystem explosions;

        void Awake() => Body = GetComponent<Rigidbody>();

        /// <summary>Host, right after Spawn: who dropped it and its first velocity (moderate: it is dropped, not thrown).</summary>
        public void Arm(Transform dropper, ulong dropperClientId, Vector3 velocity)
        {
            if (!IsServer) return;
            Dropper = dropper; DropperClientId.Value = dropperClientId; DroppedAt = Time.time;
            FuseEnd.Value = NetworkManager.ServerTime.Time + fuse;
            var id = dropper != null ? dropper.GetComponentInParent<Towerfall.Multiplayer.PlayerIdentity>() : null;
            HasDropperTeam = id != null; if (id != null) DropperTeam = id.Team;
            Body.linearVelocity = velocity;
            Body.angularVelocity = Random.insideUnitSphere * 2f;
        }

        public override void OnNetworkSpawn()
        {
            explosions = FindAnyObjectByType<ExplosionSystem>();
            if (IsServer && explosions != null) explosions.Detonated += OnOtherExplosion;
        }

        public override void OnNetworkDespawn()
        {
            if (explosions != null) explosions.Detonated -= OnOtherExplosion;
            countdown?.Stop(0.05f); countdown = null;   // removed before its end (leaving the match): no countdown left behind
        }

        void OnOtherExplosion(Vector3 center, float radius, float scale)
        {
            if (exploded || Body == null || Body.isKinematic) return;
            Vector3 d = Body.worldCenterOfMass - center; float dist = d.magnitude;
            if (dist >= radius || dist < 1e-3f) return;
            Body.AddForce(d / dist * pushedBy * scale * (1f - dist / radius) + Vector3.up * 1.5f, ForceMode.VelocityChange);
        }

        // ---------------------------------------------------------------- 2026-12-13 audio (every machine, nothing decided here)
        bool armedSfx, mega, countdownStarted; Towerfall.Audio.SfxHandle countdown; Vector3 lastPos, lastVel; float lastBounce;
        const float MegaCountdownPitch = 0.85f, CountdownTailSilence = 0.01f;
        void Update()
        {
            if (!IsSpawned || exploded || FuseEnd.Value <= 0d || NetworkManager == null) return;
            double now = NetworkManager.ServerTime.Time;
            float left = (float)(FuseEnd.Value - now);
            Vector3 pos = transform.position;
            if (!armedSfx)
            {
                armedSfx = true; lastPos = pos;
                foreach (var p in FindObjectsByType<NetPowerups>(FindObjectsSortMode.None))
                    if (p.OwnerClientId == DropperClientId.Value && p.IsActive(Powerup.MegaBomb)) mega = true;
                Towerfall.Audio.Sfx.Play("bomb_arm", pos);
            }
            // 2026-12-13 (user's recording): the countdown ends exactly when this bomb explodes. It starts at the point of the
            // recording that leaves the bomb's REAL time left (fuse 3 s: its last 3 s, the accelerating beeps and the final tone).
            // The mega bomb plays it deeper (and so a bit slower, still lined up with its end).
            if (!countdownStarted && left > 0f)
            {
                float pitch = mega ? MegaCountdownPitch : 1f;
                float end = Towerfall.Audio.Sfx.ClipLength("bomb_countdown") - CountdownTailSilence;
                float startAt = end - left * pitch;                               // seconds into the recording
                if (end > 0f && startAt >= 0f)
                {
                    countdownStarted = true;
                    countdown = Towerfall.Audio.Sfx.PlayOnFrom("bomb_countdown", transform, startAt, 1f, pitch);
                    CountdownOffset = startAt; CountdownPitch = pitch; CountdownEndsAt = Time.time + left;
                }
            }
            // bounces: seen from the movement itself (the same on the host and on clients)
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 v = (pos - lastPos) / dt; lastPos = pos;
            bool floor = lastVel.y < -2.5f && v.y > -0.5f, wall = new Vector2(lastVel.x, lastVel.z).magnitude > 3f && Vector2.Dot(new Vector2(lastVel.x, lastVel.z), new Vector2(v.x, v.z)) < 0f;
            if ((floor || wall) && Time.time - lastBounce > 0.12f) { lastBounce = Time.time; Towerfall.Audio.Sfx.Play("bomb_bounce", pos, Mathf.Clamp01(lastVel.magnitude / 10f)); }
            lastVel = v;
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (despawnAt >= 0f) { if (Time.time >= despawnAt) NetworkObject.Despawn(true); return; }
            if (exploded || DroppedAt < 0f || Time.time - DroppedAt < fuse) return;
            Explode();
        }

        void Explode()
        {
            if (exploded) return;                                  // one explosion per bomb
            exploded = true;
            Vector3 at = Body.worldCenterOfMass;
            Body.isKinematic = true;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            HostDetonations++;
            Debug.Log($"[TFNET] bomba del jugador {DropperClientId.Value + 1} explota en {at:F1} ({Time.time - DroppedAt:0.00} s tras soltarla)");
            // Players: the dropper and its team-mates are pushed but take no damage; enemies inside the blast die
            // (lethal, whatever the distance) and are pushed. Only during this detonation; blocks as before.
            NetHealth.ExplosionDamageOverride = BombDamage;
            // 2026-12-12 roulette "Bomba megadestructiva": everything of the dropper's bombs x2 (radius, structure radius,
            // block damage, push)
            var dpw = Dropper != null ? Dropper.GetComponentInParent<NetPowerups>() : null;
            float mega = dpw != null && dpw.IsActive(Powerup.MegaBomb) ? PowerupCatalog.MegaBombFactor : 1f;
            if (mega > 1f) MegaExplosions++;
            float usedRadius = blastRadius * mega;
            // its kind (Bomb) gives it the x3 push; nothing shared is changed
            try { if (explosions != null) { explosions.Detonate(at, impulseScale * mega, Dropper, blastRadius * mega, blockDamage * mega, PushKind.Bomb, StructureRadiusFactor); usedRadius = explosions.LastRadius; } }
            finally { NetHealth.ExplosionDamageOverride = null; }
            if (explosions != null) Debug.Log($"[TFNET] bomba: radio jugadores {explosions.LastRadius:0.0} m, radio estructura {explosions.LastStructureRadius:0.0} m, piezas danadas {explosions.LastStructureHits}");
            LastUsedRadius = usedRadius;
            HostExploded?.Invoke(this);
            DetonateVisualRpc(at, usedRadius);                     // the clients show the radius the host used (bigger blast or not)
            despawnAt = Time.time + 0.5f;                          // the effect message leaves before the despawn
        }

        /// <summary>Health damage of this bomb to one player inside the blast (see Explode).</summary>
        float BombDamage(NetHealth target, float damageByDistance)
        {
            var targetRoot = target.transform;
            bool dropper = Dropper != null && (targetRoot == Dropper || targetRoot.IsChildOf(Dropper));
            var id = target.GetComponent<Towerfall.Multiplayer.PlayerIdentity>();
            bool mate = HasDropperTeam && id != null && id.Team == DropperTeam;
            if (dropper || mate) { SparedPlayers++; return 0f; }
            LethalHits++;
            return target.MaxHealth * DamageFactor;                // 2026-12-06: x2.5 (was the maximum health: 100 -> 250)
        }

        /// <summary>Bomb-only tuning (2026-12-06): enemy damage x2.5, player push x3. Nothing else uses these.</summary>
        public const float DamageFactor = 2.5f, PushFactor = ExplosionPush.BombScale;
        /// <summary>Bombs only: radius of STRUCTURE damage x3 (4.5 -> 13.5 m, 2026-12-09). Player damage / push keep blastRadius.</summary>
        public const float StructureRadiusFactor = 3f;
        public float StructureRadius => blastRadius * StructureRadiusFactor;

        /// <summary>Host: players spared (dropper, team-mates) and enemies killed by bomb blasts since start-up.</summary>
        public static int SparedPlayers { get; private set; }
        public static int LethalHits { get; private set; }

        [Rpc(SendTo.NotServer)]
        void DetonateVisualRpc(Vector3 at, float radius) => PlayRemoteEffect(at, radius);

        /// <summary>
        /// A client's view of this bomb's explosion: effect only, with the radius the host decided (no cause is passed, so
        /// the radius is not computed again here). Public for the tests.
        /// </summary>
        public void PlayRemoteEffect(Vector3 at, float radius)
        {
            ExplosionSystem.EffectKindHint = PushKind.Bomb;
            exploded = true;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            EffectsShown++;
            if (explosions == null) explosions = FindAnyObjectByType<ExplosionSystem>();
            if (explosions != null) explosions.Detonate(at, impulseScale, null, radius, blockDamage);
        }

        /// <summary>Host: radius actually used by this bomb's explosion (bigger blast included).</summary>
        public float LastUsedRadius { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { HostDetonations = 0; EffectsShown = 0; HostExploded = null; SparedPlayers = 0; LethalHits = 0; }
    }
}
