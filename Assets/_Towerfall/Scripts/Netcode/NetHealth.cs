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
    /// the scene's RespawnService if there is one (through a host-side IRespawnTarget), otherwise the player's slot point.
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
        ExplosionSystem explosions; RespawnService respawnService; HostRespawnTarget hostTarget;
        float respawnAt = -1f; bool fellReported;

        public float MaxHealth => maxHealth;
        public int RespawnsGranted { get; private set; }

        public override void OnNetworkSpawn()
        {
            controller = GetComponent<PrototypePlayerController>(); cc = GetComponent<CharacterController>();
            identity = GetComponent<PlayerIdentity>(); link = GetComponent<NetPlayerLink>();
            if (IsServer)
            {
                Health.Value = maxHealth; Dead.Value = false;
                explosions = FindAnyObjectByType<ExplosionSystem>();
                if (explosions != null) explosions.Detonated += OnDetonated;
                respawnService = FindAnyObjectByType<RespawnService>();
            }
            if (IsOwner && controller != null) controller.FellBelowKillY += OnFell;
        }

        public override void OnNetworkDespawn()
        {
            if (explosions != null) explosions.Detonated -= OnDetonated;
            if (IsOwner && controller != null) controller.FellBelowKillY -= OnFell;
            if (IsServer && respawnService != null && identity != null) respawnService.CancelRequest(identity.PlayerId);
            respawnAt = -1f;
        }

        // ----------------------------------------------------------------- host: damage and death

        void OnDetonated(Vector3 center, float radius, float impulseScale)
        {
            if (!IsServer || Dead.Value || cc == null) return;
            float d = Vector3.Distance(center, cc.ClosestPoint(center));
            float damage = explosionDamage * (1f - d / radius);
            if (damage <= 0f) return;
            HitsTaken.Value++;
            Health.Value = Mathf.Max(0f, Health.Value - damage);

            // knockback for a player simulated on a client (same formula as ExplosionSystem)
            if (OwnerClientId != NetworkManager.ServerClientId && controller != null && explosions != null)
            {
                Vector3 dir = controller.CenterOfMass - center; float dc = dir.magnitude;
                float force = explosions.MaxKnockback * (1f - dc / radius);
                if (force > 0f) KnockbackRpc((dc < 0.01f ? Vector3.up : dir / dc) * force);
            }
            if (Health.Value <= 0f) Die("explosion");
        }

        void Die(string cause)
        {
            if (!IsServer || Dead.Value) return;
            Health.Value = 0f; Dead.Value = true; Deaths.Value++;
            respawnAt = Time.time + respawnDelay;
            Debug.Log($"[TFNET] jugador {OwnerClientId + 1} muere ({cause}); respawn en {respawnDelay:0} s");
            DiedRpc();
        }

        void Update()
        {
            if (!IsServer || respawnAt < 0f || Time.time < respawnAt) return;
            respawnAt = -1f;
            if (respawnService != null)
            {
                hostTarget ??= new HostRespawnTarget(this);
                respawnService.RequestRespawn(hostTarget);         // answers through HostRespawnTarget
                return;
            }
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
        static void ResetStatics() => safeSpots = null;

        void Grant(Vector3 feet, Quaternion rotation)
        {
            if (!IsServer || !Dead.Value) return;                  // never two respawns for one death
            Health.Value = maxHealth; Dead.Value = false; RespawnsGranted++;
            Debug.Log($"[TFNET] respawn del jugador {OwnerClientId + 1} en {feet:F1}");
            SpawnRpc(feet, rotation);
        }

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
            public void OnNoSpawnsLeft() => Debug.Log($"[TFNET] jugador {h.OwnerClientId + 1}: su equipo no tiene plataformas");
        }
    }
}
