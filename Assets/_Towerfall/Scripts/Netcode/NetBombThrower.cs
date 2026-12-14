using Towerfall.Multiplayer;
using Towerfall.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Drops a bomb (G). The owner only asks; the host checks (alive, match not over, cooldown), creates the bomb in front
    /// of the player as the host sees it, gives it a moderate velocity and remembers who dropped it (NetBomb.Arm). The
    /// bomb itself (physics, fuse, explosion) lives on the host; see NetBomb.
    /// </summary>
    public sealed class NetBombThrower : NetworkBehaviour
    {
        [SerializeField] GameObject bombPrefab;              // PF_NetBomb (registered network prefab)
        [Tooltip("Seconds between two bombs of the same player.")]
        [SerializeField] float cooldown = 4f;
        [Tooltip("Where the bomb appears: this far in front of the player, at this height (m).")]
        [SerializeField] float forwardOffset = 0.8f, height = 1.1f;
        [Tooltip("Old drop velocity (kept for reference; the throw below is used).")]
        [SerializeField] float forwardSpeed = 2.5f, upSpeed = 1.0f;
        [Header("Hand throw (2026-12-05): matches the TF_Throw animation")]
        [Tooltip("Seconds from the start of the throw animation to the moment the hand releases the bomb (TF_Throw = pitch_baseball frames 26-52; release at source frame 41).")]
        [SerializeField] float releaseDelay = ReleaseDelay;
        [Tooltip("Velocity at the release: forward and upward (m/s): a hand throw, not a shot.")]
        [SerializeField] float throwForward = 5.5f, throwUp = 3.0f;
        [Tooltip("Share of the thrower's own horizontal velocity the bomb keeps.")]
        [SerializeField] float inheritVelocity = 0.5f;
        public const float ReleaseDelay = 0.62f;
        [SerializeField] Key key = Key.G;
        PrototypePlayerController lockedBy;

        NetHealth health; PlayerIdentity identity;
        float lastDrop = float.NegativeInfinity;

        public float Cooldown => cooldown;
        /// <summary>Temporary factor on the time between bombs (1 = normal; 0.5 = twice as fast). Set by power-ups only.</summary>
        public float CooldownMultiplier { get; set; } = 1f;
        public GameObject BombPrefab => bombPrefab;
        public int Requested { get; private set; }   // owner
        public int Dropped { get; private set; }     // host
        public int Rejected { get; private set; }    // host
        public NetBomb LastBomb { get; private set; } // host
        /// <summary>Bombs thrown (host-written): every machine plays the throwing arm swing when it grows.</summary>
        public readonly NetworkVariable<int> Thrown = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Owner: seconds until the next bomb (HUD; the host decides).</summary>
        public float CooldownLeft => Mathf.Max(0f, lastRequest + cooldown * CooldownMultiplier - Time.time);
        float lastRequest = float.NegativeInfinity;

        public override void OnNetworkSpawn() { health = GetComponent<NetHealth>(); identity = GetComponent<PlayerIdentity>(); lastPos = transform.position; }

        float releaseAt = -1f; Vector3 lastPos, bodyVelocity;
        public int Released { get; private set; }       // host: bombs that left the hand
        public int Cancelled { get; private set; }      // host: throws interrupted by death / end of the match

        bool Alive => health == null || !health.Dead.Value;
        static bool MatchOver => (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) || NetMatchDirector.CountdownActive;   // 2026-12-14: + start countdown

        void Update()
        {
            if (IsSpawned && IsServer)
            {
                // host: the thrower's velocity as seen here (the owner simulates its movement) and the pending release
                float dt = Mathf.Max(Time.deltaTime, 1e-4f);
                Vector3 v = (transform.position - lastPos) / dt; lastPos = transform.position;
                bodyVelocity = Vector3.Lerp(bodyVelocity, new Vector3(v.x, 0f, v.z), 1f - Mathf.Exp(-dt * 10f));
                if (releaseAt >= 0f && Time.time >= releaseAt) { releaseAt = -1f; Release(); }
            }
            if (!IsSpawned || !IsOwner) return;
            if (identity != null && !identity.IsLocal) return;     // a remote-controlled player never reads this keyboard
            var kb = Keyboard.current;
            if (lockedBy == null) lockedBy = GetComponent<PrototypePlayerController>();
            if (lockedBy != null && lockedBy.ControlLocked) return;   // not inside a cannon or flying from one (2026-12-12)
            if (kb != null && kb[key].wasPressedThisFrame) TryDrop();
        }

        /// <summary>Owner: asks the host for a bomb (the same path as the key). False when it cannot even be asked.</summary>
        public bool TryDrop()
        {
            if (!IsSpawned || !IsOwner || !Alive || MatchOver) return false;
            Requested++;
            if (CooldownLeft <= 0f) lastRequest = Time.time;
            if (IsServer) ServerDrop(); else DropRpc();
            return true;
        }

        [Rpc(SendTo.Server)]
        void DropRpc() => ServerDrop();

        void ServerDrop()
        {
            if (!Alive || MatchOver || bombPrefab == null || releaseAt >= 0f || Time.time - lastDrop < cooldown * CooldownMultiplier) { Rejected++; return; }
            // accepted: the throw animation starts now on every machine (Thrown), the bomb leaves the hand at the release
            lastDrop = Time.time; Thrown.Value++;
            releaseAt = Time.time + releaseDelay;
        }

        /// <summary>Host: the hand lets the bomb go (releaseDelay after the throw started).</summary>
        void Release()
        {
            if (!Alive || MatchOver || bombPrefab == null) { Cancelled++; return; }
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 chest = transform.position + Vector3.up * height;
            // where the throwing hand is now (the host animates every player); a sane spot in front of the chest otherwise
            Vector3 want = chest + fwd * forwardOffset;
            var hand = ThrowingHand();
            if (hand != null)
            {
                Vector3 h = hand.position;
                if ((h - chest).sqrMagnitude < 1.2f * 1.2f) want = h + fwd * 0.25f;    // a little ahead of the palm
            }
            // never inside the thrower's own body: at least 0.6 m in front of its centre
            Vector3 flat = want - transform.position; flat.y = 0f;
            float aheadNow = Vector3.Dot(flat, fwd);
            if (aheadNow < 0.6f) want += fwd * (0.6f - aheadNow);
            // never inside a wall: from the chest toward that spot, stop short of anything in between
            Vector3 dir = want - chest; float dist = dir.magnitude;
            Vector3 at = want;
            if (dist > 1e-3f && Physics.SphereCast(chest, 0.26f, dir / dist, out var hit, dist, ~LayerMask.GetMask("Player", "Projectile", "Trigger"), QueryTriggerInteraction.Ignore))
                at = chest + dir / dist * Mathf.Max(0f, hit.distance - 0.05f);
            Vector3 velocity = fwd * throwForward + Vector3.up * throwUp + bodyVelocity * inheritVelocity;
            var bomb = SpawnBomb(at, velocity);
            Dropped++; Released++; LastBomb = bomb;
            Debug.Log($"[TFNET] bomba: el jugador {OwnerClientId + 1} lanza una bomba desde {at:F1} a {velocity.magnitude:0.0} m/s");
        }

        /// <summary>Host: a normal bomb of this player (same prefab, fuse, damage rules), never hitting its own thrower.</summary>
        NetBomb SpawnBomb(Vector3 at, Vector3 velocity)
        {
            var go = Instantiate(bombPrefab, at, Quaternion.identity);
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            var bomb = go.GetComponent<NetBomb>();
            // the bomb leaves the hand without hitting its own thrower (it still hits everybody else)
            var mine = GetComponent<CharacterController>();
            if (mine != null) foreach (var c in go.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, mine, true);
            bomb.Arm(transform, OwnerClientId, velocity);
            return bomb;
        }

        // ---------------------------------------------------------------- 2026-12-12: roulette bombs (trail, bazooka)

        readonly System.Collections.Generic.List<NetBomb> extraBombs = new();
        public int TrailBombs { get; private set; }      // host
        public int BazookaBombs { get; private set; }    // host
        float trailWalked; Vector3 trailLast; bool trailOn;

        int ExtraAlive()
        {
            extraBombs.RemoveAll(b => b == null || b.Exploded);
            return extraBombs.Count;
        }

        /// <summary>Host: an extra bomb from a roulette ability (bomb trail, bazooka of bombs). False at the safety cap.</summary>
        public bool ServerExtraBomb(Vector3 at, Vector3 velocity, bool fromBazooka)
        {
            if (!IsServer || bombPrefab == null || !Alive || MatchOver || ExtraAlive() >= PowerupCatalog.ExtraBombsLimit) return false;
            extraBombs.Add(SpawnBomb(at, velocity));
            if (fromBazooka) BazookaBombs++; else TrailBombs++;
            return true;
        }

        /// <summary>Host, every physics step: the bomb trail drops one bomb every BombTrailSpacing metres walked.</summary>
        void ServerTrailStep()
        {
            var pw = powerups != null ? powerups : powerups = GetComponent<NetPowerups>();
            bool on = pw != null && pw.IsActive(Powerup.BombTrail) && Alive && !MatchOver;
            Vector3 here = transform.position;
            if (!on) { trailOn = false; return; }
            if (!trailOn) { trailOn = true; trailWalked = 0f; trailLast = here; return; }
            Vector3 d = here - trailLast; d.y = 0f;
            if (d.magnitude > 6f) { trailLast = here; return; }               // teleport / respawn: not walked
            trailWalked += d.magnitude; trailLast = here;
            if (trailWalked < PowerupCatalog.BombTrailSpacing) return;
            trailWalked = 0f;
            Vector3 back = -transform.forward; back.y = 0f;
            ServerExtraBomb(here + Vector3.up * 0.5f + back.normalized * 0.7f, Vector3.up * 1.5f, false);
        }
        NetPowerups powerups;

        void FixedUpdate() { if (IsServer && IsSpawned) ServerTrailStep(); }

        Transform throwingHand; float nextHandSearch;
        Transform ThrowingHand()
        {
            if (throwingHand != null || Time.time < nextHandSearch) return throwingHand;
            nextHandSearch = Time.time + 1f;
            foreach (var a in GetComponentsInChildren<Animator>())
            {
                if (!a.isHuman || a.avatar == null || a.GetComponentInParent<Camera>() != null) continue;   // the body, not first-person copies
                throwingHand = a.GetBoneTransform(HumanBodyBones.RightHand);
                if (throwingHand != null) break;
            }
            return throwingHand;
        }
    }
}
