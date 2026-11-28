using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Connects a network-spawned player to the multiplayer preparation layer, without touching the player's own scripts.
    ///
    /// The host decides: it gives the player a slot 0..3 when it approves the connection (NetSessionService) and
    /// stores it in <see cref="Slot"/>, which every machine receives with the spawn. From the slot: team (0 and 2 red,
    /// 1 and 3 blue: 2 vs 2), name ("Jugador 1".."Jugador 4") and spawn point (the host spawns the player there).
    /// Id = OwnerClientId + 1 (TeamMember rejects 0 and the host is client 0); unique for the whole match.
    /// Control is Local only on the machine that owns the player: LocalPlayerControl then switches input, camera and
    /// audio listener off for the others, and the NetworkTransform (owner authority) sends position and yaw.
    /// PlayerIdentity starts disabled in the prefab and is enabled here, once id and team are final.
    /// </summary>
    [RequireComponent(typeof(PlayerIdentity))]
    public sealed class NetPlayerLink : NetworkBehaviour
    {
        /// <summary>Slot 0..3 given by the host (-1 until it is known).</summary>
        public readonly NetworkVariable<int> Slot = new(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        PlayerIdentity identity;
        public PlayerIdentity Identity => identity != null ? identity : identity = GetComponent<PlayerIdentity>();

        public static Team TeamOf(int slot) => slot % 2 == 0 ? Team.Red : Team.Blue;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                int slot = NetSessionService.Instance != null && NetSessionService.Instance.TryGetSlot(OwnerClientId, out int s) ? s : (int)(OwnerClientId % NetSessionService.MaxPlayers);
                Slot.Value = slot;
            }
            Slot.OnValueChanged += OnSlotChanged;

            var id = Identity;
            id.TeamMember.AssignPlayerId(OwnerClientId + 1);
            Apply(Slot.Value);
            id.SetControl(IsOwner ? PlayerControl.Local : PlayerControl.Remote);
            id.SetRemotePresence(PlayerPresence.Active);
            id.enabled = true;
            Debug.Log($"[TFNET] jugador aparecido: cliente {OwnerClientId}, id {id.PlayerId}, hueco {Slot.Value}, {id.Team}, {(IsOwner ? "local" : "remoto")}, pos {transform.position:F1}");
        }

        public override void OnNetworkDespawn()
        {
            Slot.OnValueChanged -= OnSlotChanged;
            if (Identity != null) { Identity.SetRemotePresence(PlayerPresence.Left); Identity.enabled = false; }
        }

        void OnSlotChanged(int previous, int current) => Apply(current);

        void Apply(int slot)
        {
            var id = Identity;
            if (slot < 0) { id.SetDisplayName($"Jugador ? (cliente {OwnerClientId})"); return; }
            id.Team = TeamOf(slot);
            id.SetDisplayName($"Jugador {slot + 1}{(OwnerClientId == NetworkManager.ServerClientId ? " (anfitrion)" : "")}");
            gameObject.name = $"NetPlayer {slot + 1} {(IsOwner ? "(local)" : "(remoto)")}";
        }
    }
}
