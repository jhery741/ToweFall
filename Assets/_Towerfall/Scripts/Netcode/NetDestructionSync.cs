using System.Collections.Generic;
using Towerfall.Destruction;
using Towerfall.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Destruction in network play (in-scene NetworkObject), reusing DestructionAuthority, StructureGraph, StructureView,
    /// DebrisPool and DestructionLog without changing them.
    ///
    /// Host: only it applies explosion damage (ExplosionSystem checks GameAuthority). Every resolve of its graph is one
    /// batch of directly destroyed node ids (DestructionLog.Recorded); batches are numbered and sent to the clients as
    /// 16-bit ids (a 24-explosion burst is a few hundred bytes). A client that joins late receives the whole history.
    /// Client: never computes damage; it applies the batches in order, ONE per frame (DestructionLog.ApplyRemote ->
    /// DestroyNode; DestructionAuthority resolves them in the same LateUpdate). The graph is deterministic (sorted ids,
    /// integer search), so the same batches give the same destroyed and detached nodes and the same sections, and
    /// StructureView presents them as usual: one Rigidbody per section with its pieces' colliders, pooled debris.
    /// The sections' physics after detaching runs on each machine and is NOT synchronised yet (next sub-stage).
    /// <see cref="MapHash"/> lets each client check that it loaded the same map as the host.
    /// </summary>
    public sealed class NetDestructionSync : NetworkBehaviour
    {
        public static NetDestructionSync Instance { get; private set; }

        public readonly NetworkVariable<uint> MapHash = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        [SerializeField] DestructionLog log;
        [Tooltip("Ids per message when sending the history to a late player.")]
        [SerializeField] int historyChunk = 1500;

        readonly List<ushort[]> batches = new();                 // host: every batch so far (late joiners)
        readonly Dictionary<int, ushort[]> received = new();     // client: batches waiting for their turn
        int nextToApply;
        uint appliedHash = 2166136261;

        public bool MapMatches { get; private set; } = true;
        public int BatchesSent => batches.Count;
        public int BatchesApplied { get; private set; }
        public int NodesApplied { get; private set; }
        /// <summary>FNV hash of every node id destroyed by explosions, in batch order (equal on all machines when in sync).</summary>
        public uint DestroyedHash => appliedHash;

        void Awake() { Instance = this; if (log == null) log = FindAnyObjectByType<DestructionLog>(); }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        DestructionAuthority Authority => log != null ? log.Authority : null;

        public override void OnNetworkSpawn()
        {
            var scan = Authority != null ? Authority.Scan : null;
            uint mine = scan != null ? DestructionLog.MapFingerprint(scan) : 0;
            if (IsServer)
            {
                MapHash.Value = mine;
                if (log != null) log.Recorded += OnRecorded;
                NetworkManager.OnClientConnectedCallback += SendHistory;
            }
            else
            {
                MapMatches = MapHash.Value == 0 || MapHash.Value == mine;
                if (!MapMatches) Debug.LogError($"[TFNET] El mapa de este cliente no coincide con el del anfitrion ({mine:X8} != {MapHash.Value:X8}): la destruccion no puede sincronizarse.");
            }
        }

        public override void OnNetworkDespawn()
        {
            if (log != null) log.Recorded -= OnRecorded;
            if (NetworkManager != null) NetworkManager.OnClientConnectedCallback -= SendHistory;
        }

        // ----------------------------------------------------------------- host

        void OnRecorded(int[] nodes)
        {
            if (!IsServer) return;
            var ids = new ushort[nodes.Length];
            for (int i = 0; i < nodes.Length; i++) ids[i] = (ushort)nodes[i];
            batches.Add(ids);
            Mix(ids); BatchesApplied++; NodesApplied += ids.Length;
            BatchRpc(batches.Count - 1, ids, RpcTarget.NotServer);
        }

        void SendHistory(ulong clientId)
        {
            if (!IsServer || clientId == NetworkManager.ServerClientId || batches.Count == 0) return;
            var target = RpcTarget.Single(clientId, RpcTargetUse.Persistent);
            for (int i = 0; i < batches.Count; i++)
            {
                var b = batches[i];
                if (b.Length <= historyChunk) BatchRpc(i, b, target);
                else Debug.LogWarning($"[TFNET] lote {i} demasiado grande para el historial ({b.Length} ids)");
            }
            Debug.Log($"[TFNET] historial de destruccion enviado al cliente {clientId}: {batches.Count} lotes");
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void BatchRpc(int index, ushort[] ids, RpcParams rpcParams)
        {
            if (IsServer || index < nextToApply) return;          // already applied (history and live can overlap)
            received[index] = ids;
        }

        // ----------------------------------------------------------------- client

        void Update()
        {
            if (IsServer || !IsSpawned || !MapMatches || log == null) return;
            if (!received.TryGetValue(nextToApply, out var ids)) return;
            received.Remove(nextToApply);
            nextToApply++;
            var nodes = new int[ids.Length];
            for (int i = 0; i < ids.Length; i++) nodes[i] = ids[i];
            log.ApplyRemote(nodes);                                // one batch per frame: same resolve grouping as the host
            Mix(ids); BatchesApplied++; NodesApplied += ids.Length;
        }

        void Mix(ushort[] ids)
        {
            foreach (var id in ids) { appliedHash ^= id; appliedHash *= 16777619; }
            appliedHash ^= 0xFFFF; appliedHash *= 16777619;
        }
    }
}
