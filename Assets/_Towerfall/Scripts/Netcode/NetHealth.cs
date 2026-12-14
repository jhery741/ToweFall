using Towerfall.Combat;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Player;
using Towerfall.Spawners;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Health, death and respawn of a network player, decided only by the host.
    ///
    /// Damage: the host's ExplosionSystem raises Detonated once per explosion (clients never do: ExplosionSystem checks
    /// GameAuthority), and each player's NetHealth on the host takes damage once from it (linear falloff to the radius,
    /// measured to the closest point of its capsule). Knockback for players owned by clients is sent to their owner,
    /// because their movement is simulated on their machine (the host's ExplosionSystem pushes the host's own player).
    /// Death: health 0, or the owner reports a fall below killY (PrototypePlayerController.FellBelowKillY). The owner's
    /// controller is frozen (IRespawnTarget.OnSpawnWaiting), and after <see cref="respawnDelay"/> the host picks a spawn:
    /// the RespawnService of the player's TEAM (the one whose registry holds platforms of that team, through a host-side
    /// IRespawnTarget). Once the team has lost every platform (NetMatchState), or the match is over, the player stays
    /// dead: no respawn. Only a map without platforms for the team uses the fallback: the player's slot point, else the
    /// nearest safe flat surface.
    /// The owner is placed through IRespawnTarget.OnSpawnGranted. One pending respawn per player at most (Dead flag).
    /// Leaving the match cancels the pending request / reservation.
    /// </summary>
    public sealed class NetHealth : NetworkBehaviour
    {
        [SerializeField] float maxHealth = 100f;
        [Tooltip("Damage at the centre of an explosion (falls linearly to 0 at its radius).")]
        [SerializeField] float explosionDamage = 100f;
        [SerializeField] float respawnDelay = 3f;

        public readonly NetworkVariable<float> Health = new(100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> Dead = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> Deaths = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> HitsTaken = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        PrototypePlayerController controller; CharacterController cc; PlayerIdentity identity; NetPlayerLink link;
        ExplosionSystem explosions; HostRespawnTarget hostTarget;
        RespawnService respawnService;   // service of the pending request (to cancel it on despawn)
        float respawnAt = -1f; bool fellReported;

        public float MaxHealth => maxHealth;
        public int RespawnsGranted { get; private set; }

        public override void OnNetworkSpawn()
        {
            controller = GetComponent<PrototypePlayerController>(); cc = GetComponent<CharacterController>();
            if (!TryGetComponent(out NetPlayerAudio _)) gameObject.AddComponent<NetPlayerAudio>();   // 2026-12-13: the player's sounds
            identity = GetComponent<PlayerIdentity>(); link = GetComponent<NetPlayerLink>();
            if (IsServer)
            {
                Health.Value = maxHealth; Dead.Value = false;
                explosions = FindAnyObjectByType<ExplosionSystem>();
                if (explosions != null) explosions.Exploded += OnExploded;
            }
            if (IsOwner && controller != null) controller.FellBelowKillY += OnFell;
            Dead.OnValueChanged += OnDeadChanged;                  // every machine: body shown / hidden from the host's flag
            ApplyDeathPresentation(Dead.Value);                    // late joiner: a player already dead is hidden at once
        }

        public override void OnNetworkDespawn()
        {
            if (explosions != null) explosions.Exploded -= OnExploded;
            if (IsOwner && controller != null) controller.FellBelowKillY -= OnFell;
            Dead.OnValueChanged -= OnDeadChanged;
            ApplyDeathPresentation(false);
            if (IsServer && respawnService != null && identity != null) respawnService.CancelRequest(identity.PlayerId);
            respawnAt = -1f;
        }

        // ----------------------------------------------------------------- host: damage and death

        void OnExploded(ExplosionInfo e)
        {
            Vector3 center = e.Center; float radius = e.Radius;
            if (!IsServer || Dead.Value || cc == null) return;
            float d = Vector3.Distance(center, cc.ClosestPoint(center));
            float damage = explosionDamage * (1f - d / radius);
            if (damage <= 0f) return;                              // outside the blast
            if (ExplosionDamageOverride != null) damage = Mathf.Max(0f, ExplosionDamageOverride(this, damage));
            damage *= DamageMultiplier;                            // shield power-up (1 without it)
            damage *= BlockFactor(center);                         // raised guard facing the blast
            // 2026-12-12 (user): your OWN bazooka rocket does not hurt you (the push stays exactly as it was)
            if (e.Push == PushKind.Rocket && ExplosionSystem.CurrentInstigator != null && ExplosionSystem.CurrentInstigator.root == transform.root)
            { damage = 0f; SelfRocketsIgnored++; }
            ulong cause = AttackerOf(ExplosionSystem.CurrentInstigator);
            if (damage > 0f)
            {
                HitsTaken.Value++;
                NoteAttacker(cause);
                float before = Health.Value;
                Health.Value = Mathf.Max(0f, Health.Value - damage);
                LastExplosionDamage = damage;
                ServerDamaged?.Invoke(this, cause, before - Health.Value);
            }

            // knockback for a player simulated on a client: the push of THIS explosion's kind (same as ExplosionSystem)
            Vector3 offset = controller != null ? controller.CenterOfMass - center : Vector3.zero;
            Vector3 push = controller != null ? ExplosionPush.Velocity(e.Push, offset, radius, e.MaxKnockback) : Vector3.zero;
            if (OwnerClientId != NetworkManager.ServerClientId && controller != null)
            {
                if (push != Vector3.zero) KnockbackRpc(push);
                LastPush = push.magnitude; LastPushDistance = offset.magnitude;
            }
            if (LogPushes && controller != null)   // tests: one line per player caught by any explosion
                Debug.Log($"[TFNET] empuje: {e.Push} (radio {radius:0.0}) jugador {OwnerClientId + 1} a {offset.magnitude:0.00} m: dano {damage:0} (vida {Health.Value:0}), empuje {push.magnitude:0.0} m/s");
            if (Health.Value <= 0f) Die("explosion");
        }

        // ----------------------------------------------------------------- host: who hurt whom (kill credit, stats)

        /// <summary>No attacker (environment, own blast, random events).</summary>
        public const ulong NoAttacker = ulong.MaxValue;
        /// <summary>Host: own bazooka rockets that caught this player without damage (2026-12-12).</summary>
        public int SelfRocketsIgnored { get; private set; }
        /// <summary>Host: damage taken (victim, attacker client id or NoAttacker, health lost).</summary>
        public static event System.Action<NetHealth, ulong, float> ServerDamaged;
        /// <summary>Host: a death (victim, killer client id or NoAttacker, cause).</summary>
        public static event System.Action<NetHealth, ulong, string> ServerDied;
        /// <summary>Seconds an enemy hit stays credited for a later death (a fall after a push counts as a kill).</summary>
        public const float CreditWindow = 8f;

        ulong lastAttacker = NoAttacker; float lastAttackTime = -100f;

        ulong AttackerOf(Transform instigator)
        {
            if (instigator == null) return NoAttacker;
            var no = instigator.GetComponentInParent<NetworkObject>();
            return no == null || no.OwnerClientId == OwnerClientId ? NoAttacker : no.OwnerClientId;
        }

        void NoteAttacker(ulong attacker)
        {
            if (attacker == NoAttacker || attacker == OwnerClientId) return;
            lastAttacker = attacker; lastAttackTime = Time.time;
        }

        /// <summary>Host: the client credited with this player's death now (last enemy hit within the window).</summary>
        public ulong CreditedKiller => Time.time - lastAttackTime <= CreditWindow ? lastAttacker : NoAttacker;

        /// <summary>Damage factor of the sword guard: BlockDamageFactor when the source is in front of a blocking player, else 1.</summary>
        float BlockFactor(Vector3 source)
        {
            if (abilities == null) abilities = GetComponent<NetPlayerAbilities>();
            if (abilities == null || !abilities.Blocking.Value) return 1f;
            Vector3 to = source - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return 1f;
            if (Vector3.Angle(transform.forward, to) > NetPlayerAbilities.BlockHalfAngle) return 1f;
            abilities.ServerBlocked();
            return NetPlayerAbilities.BlockDamageFactor;
        }
        NetPlayerAbilities abilities;

        /// <summary>Host: push this player (the owner simulates its movement; the host's own player is pushed directly).</summary>
        public void ServerKnockback(Vector3 velocityChange)
        {
            if (!IsServer || !IsSpawned || Dead.Value) return;
            if (OwnerClientId == NetworkManager.ServerClientId) { if (controller != null) controller.AddImpulse(velocityChange); }
            else KnockbackRpc(velocityChange);
        }

        /// <summary>
        /// Host only: direct damage from a hit decided by the host (sword). Same health, death and respawn as the
        /// explosions; ignored on a client, on a dead player or for a non-positive amount. Returns true if applied.
        /// </summary>
        public bool ServerApplyDamage(float amount, string cause) => ServerApplyDamage(amount, cause, NoAttacker, null);

        /// <summary>Same, with the attacker (kill credit) and where the hit comes from (a raised guard in front blocks most of it).</summary>
        public bool ServerApplyDamage(float amount, string cause, ulong attacker, Vector3? from)
        {
            if (!IsServer || !IsSpawned || Dead.Value || amount <= 0f) return false;
            amount *= DamageMultiplier;                            // shield power-up (1 without it)
            if (from.HasValue) amount *= BlockFactor(from.Value);
            HitsTaken.Value++;
            NoteAttacker(attacker);
            float before = Health.Value;
            Health.Value = Mathf.Max(0f, Health.Value - amount);
            ServerDamaged?.Invoke(this, attacker == OwnerClientId ? NoAttacker : attacker, before - Health.Value);
            if (Health.Value <= 0f) Die(cause);
            return true;
        }

        /// <summary>
        /// Host, optional: set by the cause of ONE explosion only for the duration of that detonation (the bomb) to change
        /// the health damage of each player inside the blast (player, damage by distance -> damage to apply; 0 = none).
        /// The knockback is not affected. Null (rockets and every other explosion): the damage by distance, as always.
        /// </summary>
        public static System.Func<NetHealth, float, float> ExplosionDamageOverride;

        /// <summary>Host, tests: the last explosion push sent to this (client-owned) player and its distance to the blast.</summary>
        public float LastPush { get; private set; } = -1f;
        /// <summary>Tests: log every explosion push sent by the host (set by the auto test).</summary>
        public static bool LogPushes;
        public float LastPushDistance { get; private set; } = -1f;
        /// <summary>Host, tests: health lost in the last explosion that hit this player.</summary>
        public float LastExplosionDamage { get; private set; } = -1f;

        /// <summary>Host: factor on every damage this player takes (shield power-up: 0.5; 1 without it).</summary>
        public float DamageMultiplier { get; set; } = 1f;

        /// <summary>Host only: restores health (never above the maximum). Ignored when dead. Returns the health gained.</summary>
        public float ServerHeal(float amount)
        {
            if (!IsServer || !IsSpawned || Dead.Value || amount <= 0f) return 0f;
            float before = Health.Value;
            Health.Value = Mathf.Min(maxHealth, Health.Value + amount);
            return Health.Value - before;
        }

        void Die(string cause)
        {
            if (!IsServer || Dead.Value) return;
            Health.Value = 0f; Dead.Value = true; Deaths.Value++;
            respawnAt = Time.time + respawnDelay;
            ulong killer = CreditedKiller;
            lastAttacker = NoAttacker;
            ServerDied?.Invoke(this, killer, cause);
            Debug.Log($"[TFNET] jugador {OwnerClientId + 1} muere ({cause}); respawn en {respawnDelay:0} s");
            DiedRpc();
        }

        void Update()
        {
            if (!IsServer || respawnAt < 0f || Time.time < respawnAt) return;
            respawnAt = -1f;
            var team = identity != null ? identity.Team : Team.Red;
            if (RespawnBlocked(team)) return;
            var service = ServiceFor(team);
            if (service != null)
            {
                respawnService = service;
                hostTarget ??= new HostRespawnTarget(this);
                service.RequestRespawn(hostTarget);                 // answers through HostRespawnTarget (granted now or later; none left -> fallback)
                return;
            }
            FallbackRespawn();
        }

        /// <summary>
        /// Respawn service of a team: the first one whose registry holds platforms of that team that are not lost yet.
        /// Null when the scene has none for the team (e.g. MP_NetTest) or the team lost every platform.
        /// </summary>
        public static RespawnService ServiceFor(Team team)
        {
            foreach (var s in FindObjectsByType<RespawnService>(FindObjectsSortMode.None))
            {
                var reg = s.Registry;
                if (reg != null && reg.CountNotLost(team) > 0) return s;
            }
            return null;
        }

        /// <summary>
        /// No respawn: the match is over, or the team's platforms are all gone (it had some). The player stays dead;
        /// NetMatchState decides the elimination when the team's last player dies.
        /// </summary>
        bool RespawnBlocked(Team team)
        {
            var match = NetMatchState.Instance;
            if (match == null || !match.IsSpawned) return false;
            bool noSpawners = NetMatchState.CountSpawners(team) == 0;
            if (!match.IsOver && !noSpawners) return false;
            RespawnsDenied++;
            Debug.Log($"[TFNET] jugador {OwnerClientId + 1}: sin reaparicion ({(match.IsOver ? "partida terminada" : "su equipo no tiene spawners")})");
            return true;
        }

        public int RespawnsDenied { get; private set; }

        /// <summary>Respawn without a platform: the slot point if it still has ground and room, else the nearest safe flat spot.</summary>
        void FallbackRespawn()
        {
            if (!IsServer || !Dead.Value) return;
            int slot = link != null && link.Slot.Value >= 0 ? link.Slot.Value : (int)OwnerClientId;
            if (TryFindSpawn(slot, out var feet, out var rot)) Grant(feet, rot);
            else { respawnAt = Time.time + 1f; Debug.Log($"[TFNET] jugador {OwnerClientId + 1}: no queda suelo para reaparecer, reintento en 1 s"); }
        }

        // ----------------------------------------------------------------- host: where to respawn

        static System.Collections.Generic.List<Vector3> safeSpots;
        static int GroundMask => LayerMask.GetMask("Block", "Environment", "Default");

        static bool Spawnable(Vector3 feet)
        {
            if (!Physics.Raycast(feet + Vector3.up * 1f, Vector3.down, out var hit, 2.5f, GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.9f) return false;
            Vector3 f = hit.point + Vector3.up * 0.05f;
            return !Physics.CheckCapsule(f + Vector3.up * 0.5f, f + Vector3.up * 1.4f, 0.4f, GroundMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>The slot's point if it still has ground and room; else another spawn point; else the nearest flat spot left.</summary>
        bool TryFindSpawn(int slot, out Vector3 feet, out Quaternion rotation)
        {
            feet = default; rotation = Quaternion.identity;
            for (int k = 0; k < NetSessionService.MaxPlayers; k++)
                if (NetSpawnPoints.TryGet(slot + k, out var pose) && Spawnable(pose.position)) { feet = pose.position; rotation = pose.rotation; return true; }
            if (safeSpots == null) BuildSafeSpots();
            Vector3 from = NetSpawnPoints.TryGet(slot, out var p0) ? p0.position : transform.position;
            float best = float.MaxValue;
            foreach (var s in safeSpots)
            {
                float d = (s - from).sqrMagnitude;
                if (d < best && Spawnable(s)) { best = d; feet = s; }
            }
            return best < float.MaxValue;
        }

        static void BuildSafeSpots()
        {
            safeSpots = new System.Collections.Generic.List<Vector3>();
            var map = GameObject.Find(Towerfall.Destruction.StructureSceneScanner.MapRootName);
            if (map == null) return;
            var rs = map.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            for (float x = b.min.x + 1; x <= b.max.x - 1; x += 1.5f)
            for (float z = b.min.z + 1; z <= b.max.z - 1; z += 1.5f)
                if (Physics.Raycast(new Vector3(x, b.max.y + 5, z), Vector3.down, out var h, b.size.y + 20, GroundMask, QueryTriggerInteraction.Ignore) && h.normal.y > 0.95f)
                    safeSpots.Add(h.point + Vector3.up * 0.05f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { safeSpots = null; ExplosionDamageOverride = null; ServerDamaged = null; ServerDied = null; }

        void Grant(Vector3 feet, Quaternion rotation)
        {
            if (!IsServer || !Dead.Value) return;                  // never two respawns for one death
            if (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) { RespawnsDenied++; return; }   // granted too late
            Health.Value = maxHealth; Dead.Value = false; RespawnsGranted++;
            Debug.Log($"[TFNET] respawn del jugador {OwnerClientId + 1} en {feet:F1}");
            SpawnRpc(feet, rotation);
        }

        // ----------------------------------------------------------------- every machine: death presentation
        // There is no death animation in the project (no clip, no Animator state uses LifeState), so a dead player
        // simply disappears: every renderer of the player (body, weapons, sword rig, first-person view) is switched off
        // and its CharacterController (the player's only collider) too, so the body neither shows nor blocks anybody.
        // It follows the host's Dead flag (NetworkVariable), so all machines show the same thing; cameras and the HUD
        // are not renderers and stay. On respawn exactly the renderers switched off here come back, and the collider.

        readonly System.Collections.Generic.List<Renderer> hiddenRenderers = new();
        bool bodyHidden, colliderWasEnabled; float nextHideCheck;

        /// <summary>True while this player's body is hidden because it is dead.</summary>
        public bool BodyHidden => bodyHidden;

        void OnDeadChanged(bool previous, bool dead) { deathShownLive = true; ApplyDeathPresentation(dead); }

        /// <summary>Seconds the dead body stays visible (falling) before it disappears.</summary>
        public const float DeathFallTime = 1.4f;
        float hideAt; bool deathShownLive;
        /// <summary>0..1 progress of the death fall shown here; -1 when alive or already hidden.</summary>
        public float DeathFallProgress => bodyHidden && hideAt > 0f ? 1f - Mathf.Clamp01((hideAt - Time.unscaledTime) / DeathFallTime) : -1f;

        void ApplyDeathPresentation(bool dead)
        {
            if (dead == bodyHidden) return;
            bodyHidden = dead;
            if (dead)
            {
                if (IsOwner && controller != null) ((IRespawnTarget)controller).OnSpawnWaiting();   // frozen first (as DiedRpc), so it never moves a disabled collider
                // the body first falls (NetPlayerAnimFx) and disappears after DeathFallTime; a late joiner hides it at once
                hideAt = deathShownLive ? Time.unscaledTime + DeathFallTime : 0f;
                if (hideAt <= 0f) HideRenderers();
                if (cc != null) { colliderWasEnabled = cc.enabled; cc.enabled = false; }
            }
            else
            {
                hideAt = 0f;
                foreach (var r in hiddenRenderers) if (r != null) r.enabled = true;
                hiddenRenderers.Clear();
                if (cc != null && colliderWasEnabled) cc.enabled = true;
            }
        }

        void HideRenderers()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
        }

        void LateUpdate()
        {
            // renderers created while dead (e.g. the sword rig of a weapon switch) are hidden too
            if (!bodyHidden) return;
            if (hideAt > 0f) { if (Time.unscaledTime < hideAt) return; hideAt = 0f; HideRenderers(); }
            if (Time.unscaledTime < nextHideCheck) return;
            nextHideCheck = Time.unscaledTime + 0.25f;
            HideRenderers();
            if (cc != null && cc.enabled && !IsOwnerPlacing) cc.enabled = false;
        }

        // the owner's controller re-enables its collider when it is placed at the respawn point (OnSpawnGranted);
        // that may arrive a moment before the Dead flag: keep it then
        bool IsOwnerPlacing => IsOwner && controller != null && controller.State == PrototypePlayerController.LifeState.Active;

        [Rpc(SendTo.Server)]
        void ReportFellRpc() { if (!Dead.Value) Die("caida"); }

        // ----------------------------------------------------------------- owner: apply the host's decisions

        void OnFell(PrototypePlayerController c)
        {
            if (fellReported) return;
            fellReported = true;
            ((IRespawnTarget)c).OnSpawnWaiting();                  // frozen where it is until the host answers
            ReportFellRpc();
        }

        [Rpc(SendTo.Owner)]
        void KnockbackRpc(Vector3 velocityChange) { if (controller != null) controller.AddImpulse(velocityChange); }

        [Rpc(SendTo.Owner)]
        void DiedRpc() { if (controller != null) ((IRespawnTarget)controller).OnSpawnWaiting(); }

        [Rpc(SendTo.Owner)]
        void SpawnRpc(Vector3 feet, Quaternion rotation)
        {
            fellReported = false;
            if (controller != null) ((IRespawnTarget)controller).OnSpawnGranted(feet, rotation, null);
        }

        /// <summary>Host-side stand-in of this player for RespawnService (its callbacks run on the host).</summary>
        sealed class HostRespawnTarget : IRespawnTarget
        {
            readonly NetHealth h;
            public HostRespawnTarget(NetHealth owner) => h = owner;
            public ulong PlayerId => h.identity != null ? h.identity.PlayerId : h.OwnerClientId + 1;
            public Team Team => h.identity != null ? h.identity.Team : Team.Red;
            public Transform Root => h.transform;
            public Vector3 CapsuleCenter => h.cc != null ? h.cc.center : new Vector3(0f, 0.9f, 0f);
            public float CapsuleHeight => h.cc != null ? h.cc.height : 1.8f;
            public float CapsuleRadius => h.cc != null ? h.cc.radius + h.cc.skinWidth : 0.45f;
            public void OnSpawnGranted(Vector3 feet, Quaternion rotation, SpawnPlatform platform) => h.Grant(feet, rotation);
            public void OnSpawnWaiting() { }
            public void OnNoSpawnsLeft()
            {
                if (h.RespawnBlocked(Team)) return;                // the team lost its platforms (or the match ended)
                Debug.Log($"[TFNET] jugador {h.OwnerClientId + 1}: su equipo no tiene plataformas disponibles, reaparicion de respaldo");
                h.FallbackRespawn();
            }
        }
    }
}
