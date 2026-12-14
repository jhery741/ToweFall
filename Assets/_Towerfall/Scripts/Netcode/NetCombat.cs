using Towerfall.Combat;
using Towerfall.Multiplayer;
using Towerfall.Weapons;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Bazooka in network play, reusing Bazooka (input, cooldown, aim), ProjectilePool, Projectile and ExplosionSystem.
    ///
    /// 1. The owner's Bazooka computes the shot as always and hands it to this router (Bazooka.Router).
    /// 2. The owner shows its rocket at once (local pool; on a client the ExplosionSystem only plays the effect) and
    ///    asks the host (RequestFireRpc).
    /// 3. The host validates it (alive, cooldown, muzzle near the player) and fires the real rocket from its pool:
    ///    its Projectile hits, its ExplosionSystem damages blocks and players once (only the host has authority).
    /// 4. The host tells every other client to show the rocket (FireVisualRpc); their rockets only play the effect.
    /// Results (destroyed blocks, health, knockback, death) come from the host through NetDestructionSync / NetHealth.
    /// </summary>
    public sealed class NetCombat : NetworkBehaviour, IBazookaFireRouter
    {
        [Tooltip("Host check: the shot must start this close to the player's chest (m).")]
        [SerializeField] float maxMuzzleDistance = 5f;
        [Tooltip("Host check: fraction of the bazooka cooldown accepted between two shots (network jitter).")]
        [SerializeField] float cooldownTolerance = 0.75f;

        Bazooka bazooka; ProjectilePool pool; ExplosionSystem explosions; NetHealth health; PlayerStateSampler sampler;
        float lastAccepted = float.NegativeInfinity;

        public int ShotsRequested { get; private set; }   // owner
        public int ShotsAccepted { get; private set; }    // host
        public int ShotsRejected { get; private set; }    // host
        public int VisualShots { get; private set; }      // other clients
        public int RejectedDead { get; private set; }
        public int RejectedCooldown { get; private set; }
        public int RejectedDistance { get; private set; }
        public int RejectedMatchOver { get; private set; }

        public override void OnNetworkSpawn()
        {
            bazooka = GetComponentInChildren<Bazooka>(true);
            health = GetComponent<NetHealth>();
            sampler = GetComponent<PlayerStateSampler>();
            pool = FindAnyObjectByType<ProjectilePool>();
            explosions = pool != null ? pool.Explosions : FindAnyObjectByType<ExplosionSystem>();
            if (bazooka != null)
            {
                bazooka.Projectiles = pool;                       // the prefab cannot reference the scene's pool
                if (IsOwner) bazooka.Router = this;
            }
            if (pool == null) Debug.LogWarning("[TFNET] NetCombat: no ProjectilePool in the scene, the bazooka cannot fire.");
        }

        public override void OnNetworkDespawn() { if (bazooka != null && ReferenceEquals(bazooka.Router, this)) bazooka.Router = null; }

        Vector3 Chest => transform.position + Vector3.up * 1.4f;
        bool Alive => health == null || !health.Dead.Value;
        static bool MatchOver => (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) || NetMatchDirector.CountdownActive;   // 2026-12-14: + start countdown   // result decided: no more combat

        // ----------------------------------------------------------------- owner (IBazookaFireRouter)

        /// <summary>2026-12-12 roulette "Bazooka de bombas": the shots are bombs (the host throws them; no local rocket).</summary>
        bool BombShots => TryGetComponent(out NetPowerups pw) && pw.IsActive(Powerup.BazookaBombs);

        public void RouteShot(Bazooka b, Vector3 origin, Vector3 direction)
        {
            if (!Alive || pool == null || MatchOver) return;
            ShotsRequested++;
            if (IsServer) { FireReal(origin, direction); return; }
            if (BombShots) { RequestFireRpc(origin, direction); return; }
            pool.Fire(origin, direction, transform.root);         // immediate rocket for the shooter (effect only on a client)
            RequestFireRpc(origin, direction);
        }

        public void RouteBlocked(Bazooka b, Vector3 point)
        {
            if (!Alive || explosions == null || MatchOver) return;
            ShotsRequested++;
            if (IsServer) { BlockedReal(point); return; }
            explosions.Detonate(point);                             // effect only on a client
            RequestBlockedRpc(point);
        }

        /// <summary>Test bots: same path as a real shot (the bazooka's input is not used).</summary>
        public void BotFireAt(Vector3 target)
        {
            if (!IsOwner || bazooka == null || bazooka.Muzzle == null) return;
            Vector3 origin = bazooka.Muzzle.position, dir = target - origin;
            if (dir.sqrMagnitude < 0.01f) return;
            if (sampler != null) sampler.NotifyLocalShot();
            RouteShot(bazooka, origin, dir);
        }

        // ----------------------------------------------------------------- host

        bool Validate(Vector3 origin)
        {
            float cd = bazooka != null ? bazooka.Cooldown * bazooka.CooldownMultiplier : 0.8f;   // fast-bazooka power-up
            if (!Alive) { RejectedDead++; ShotsRejected++; return false; }
            if (MatchOver) { RejectedMatchOver++; ShotsRejected++; return false; }
            if (Time.time - lastAccepted < cd * cooldownTolerance) { RejectedCooldown++; ShotsRejected++; return false; }
            if (Vector3.Distance(origin, Chest) > maxMuzzleDistance) { RejectedDistance++; ShotsRejected++; return false; }
            lastAccepted = Time.time; ShotsAccepted++;
            return true;
        }

        void FireReal(Vector3 origin, Vector3 direction)
        {
            if (!Validate(origin) || pool == null) return;
            if (BombShots && TryGetComponent(out NetBombThrower thrower))
            {
                Vector3 d = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
                thrower.ServerExtraBomb(origin + d * 0.6f, d * PowerupCatalog.BazookaBombSpeed + Vector3.up * 2f, true);
                return;
            }
            if (pool.Fire(origin, direction, transform.root)) FireVisualRpc(origin, direction);
        }

        void BlockedReal(Vector3 point)
        {
            if (!Validate(point) || explosions == null) return;
            explosions.Detonate(point, 1f, transform.root);       // the shooter (own-structure protection)
            BlockedVisualRpc(point);
        }

        [Rpc(SendTo.Server)]
        void RequestFireRpc(Vector3 origin, Vector3 direction) => FireReal(origin, direction.normalized);

        [Rpc(SendTo.Server)]
        void RequestBlockedRpc(Vector3 point) => BlockedReal(point);

        // ----------------------------------------------------------------- other clients (presentation only)

        [Rpc(SendTo.NotServer)]
        void FireVisualRpc(Vector3 origin, Vector3 direction)
        {
            if (IsOwner || pool == null) return;                  // the shooter already shows its rocket
            VisualShots++;
            pool.Fire(origin, direction, transform.root);
        }

        [Rpc(SendTo.NotServer)]
        void BlockedVisualRpc(Vector3 point)
        {
            if (IsOwner || explosions == null) return;
            explosions.Detonate(point);                             // effect only (client)
        }
    }
}
