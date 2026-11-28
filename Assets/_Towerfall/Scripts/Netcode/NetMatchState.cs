using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Match state shared by everyone (in-scene NetworkObject). Only the host writes it.
    /// For now just "started": the host presses Start when the players it wants are in; every machine then closes its
    /// lobby panel. Players can already move while waiting (nothing is decided by the match yet).
    /// </summary>
    public sealed class NetMatchState : NetworkBehaviour
    {
        public static NetMatchState Instance { get; private set; }

        public readonly NetworkVariable<bool> Started = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        void Awake() => Instance = this;
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public bool IsStarted => IsSpawned && Started.Value;

        /// <summary>Host only.</summary>
        public void StartMatch()
        {
            if (!IsServer || Started.Value) return;
            Started.Value = true;
            Debug.Log($"[TFNET] partida iniciada con {NetworkManager.ConnectedClientsIds.Count} jugadores");
        }
    }
}
