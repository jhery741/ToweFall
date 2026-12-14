using System;
using System.Collections.Generic;
using Towerfall.Gameplay;
using Unity.Collections;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>One player in the waiting room: connection id, slot (team = slot % 2), chosen name and READY state.</summary>
    public struct LobbyEntry : INetworkSerializable, IEquatable<LobbyEntry>
    {
        public ulong ClientId;
        public int Slot;
        public bool IsHost;
        /// <summary>Name already cleaned by the host (LobbyRules.SanitizeName); empty = not chosen (shown as "Jugador N").</summary>
        public FixedString64Bytes Name;
        public bool Ready;

        /// <summary>Name to show: the chosen one, or "Jugador N".</summary>
        public string DisplayName => LobbyRules.DisplayName(Name.ToString(), PlayerId);

        public Team Team => LobbyRules.TeamOf(Slot);
        /// <summary>Same identifier as the game (PlayerIdentity id = OwnerClientId + 1).</summary>
        public ulong PlayerId => ClientId + 1;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref ClientId);
            s.SerializeValue(ref Slot);
            s.SerializeValue(ref IsHost);
            s.SerializeValue(ref Name);
            s.SerializeValue(ref Ready);
        }

        public bool Equals(LobbyEntry o) => ClientId == o.ClientId && Slot == o.Slot && IsHost == o.IsHost && Name.Equals(o.Name) && Ready == o.Ready;
    }

    /// <summary>
    /// Shared state of the session, visible to every machine from the moment it connects (spawned by the host when
    /// it starts, survives scene changes): players in the waiting room with their slot / team, number of players and
    /// whether the match map is loaded. The host rebuilds the list from NetSessionService's slots (the single source
    /// of the team assignment); players ask for a team with <see cref="RequestTeam"/>, the host moves them to a free
    /// slot of that team or refuses (team full, or the match already running).
    /// 2026-12-06: each player also has a name (<see cref="SetName"/>, cleaned again by the host) and a READY state
    /// (<see cref="SetReady"/>; a team change sets it back to NOT READY). Both live in the same synchronised list, so
    /// every machine shows the same room; the host alone writes it. Names are copied into PlayerNames on every machine
    /// (feed, summary, name tags). The host starts the match only when <see cref="StartBlocker"/> is null.
    /// </summary>
    public sealed class NetLobbyState : NetworkBehaviour
    {
        public static NetLobbyState Instance { get; private set; }

        public readonly NetworkVariable<int> Players = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> InMatch = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkList<LobbyEntry> Entries;

        /// <summary>On the asking machine: a team request was refused (team, reason).</summary>
        public static event Action<Team, string> TeamRefused;
        public int TeamChanges { get; private set; }   // host
        public int TeamRefusals { get; private set; }  // host
        public int ReadyRefusals { get; private set; } // host
        public int NamesSet { get; private set; }      // host

        // host: what each connected player chose (forgotten when it leaves, so a new connection starts clean)
        readonly Dictionary<ulong, string> names = new();
        readonly HashSet<ulong> ready = new();

        void Awake() => Entries = new NetworkList<LobbyEntry>();

        public override void OnNetworkSpawn()
        {
            Instance = this;
            PlayerNames.Clear();
            Entries.OnListChanged += OnEntriesChanged;
            CopyNames();
        }

        public override void OnNetworkDespawn()
        {
            Entries.OnListChanged -= OnEntriesChanged;
            PlayerNames.Clear();
            names.Clear(); ready.Clear();
            if (Instance == this) Instance = null;
        }

        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void OnEntriesChanged(NetworkListEvent<LobbyEntry> e) => CopyNames();

        /// <summary>Every machine: the names of the room into PlayerNames (kept after a player leaves, for the feed).</summary>
        void CopyNames()
        {
            foreach (var x in Entries) PlayerNames.Set(x.ClientId, x.DisplayName);
        }

        public int CountReady()
        {
            int n = 0;
            foreach (var e in Entries) if (e.Ready) n++;
            return n;
        }

        /// <summary>Why the match cannot start now (null = it can): 2 to 4 players, 1-2 per team, all READY, not started yet.</summary>
        public string StartBlocker(int connected)
        {
            if (InMatch.Value) return "La partida ya ha empezado.";
            return LobbyRules.StartBlocker(connected, CountTeam(Team.Red), CountTeam(Team.Blue), CountReady());
        }

        /// <summary>Host: the match is starting; team, name and READY changes are closed from now on.</summary>
        public void ServerLock() { if (IsServer) InMatch.Value = true; }

        readonly System.Collections.Generic.List<LobbyEntry> desired = new();

        public int CountTeam(Team team)
        {
            int n = 0;
            foreach (var e in Entries) if (e.Team == team) n++;
            return n;
        }

        public bool TryGetEntry(ulong clientId, out LobbyEntry entry)
        {
            foreach (var e in Entries) if (e.ClientId == clientId) { entry = e; return true; }
            entry = default;
            return false;
        }

        // ------------------------------------------------------------------ host: keep the list in sync

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            int n = NetworkManager.ConnectedClientsIds.Count;
            if (Players.Value != n) Players.Value = n;
            var service = NetSessionService.Instance;
            if (service == null) return;
            // Desired list: connected clients that have a slot, by slot, with their name and READY state.
            desired.Clear();                                       // reused: no new list every frame
            var connected = NetworkManager.ConnectedClientsIds;
            foreach (var id in connected)
                if (service.TryGetSlot(id, out int slot))
                    desired.Add(new LobbyEntry
                    {
                        ClientId = id, Slot = slot, IsHost = id == NetworkManager.ServerClientId,
                        Name = names.TryGetValue(id, out var nm) ? new FixedString64Bytes(nm) : default,
                        Ready = ready.Contains(id),
                    });
            // players who left: their choices are forgotten (a player who comes back is a new connection, NOT READY)
            if (names.Count > connected.Count || ready.Count > connected.Count || (names.Count + ready.Count > 0 && Time.frameCount % 30 == 0)) Forget(connected);
            desired.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            bool same = desired.Count == Entries.Count;
            for (int i = 0; same && i < desired.Count; i++) same = desired[i].Equals(Entries[i]);
            if (same) return;
            Entries.Clear();
            foreach (var e in desired) Entries.Add(e);
        }

        readonly List<ulong> gone = new();
        void Forget(IReadOnlyList<ulong> connected)
        {
            gone.Clear();
            foreach (var id in names.Keys) if (!Contains(connected, id)) gone.Add(id);
            foreach (var id in ready) if (!Contains(connected, id) && !gone.Contains(id)) gone.Add(id);
            foreach (var id in gone) { names.Remove(id); ready.Remove(id); Debug.Log($"[TFNET] sala: el cliente {id} ha salido, su nombre y estado se borran"); }
        }

        static bool Contains(IReadOnlyList<ulong> list, ulong id) { for (int i = 0; i < list.Count; i++) if (list[i] == id) return true; return false; }

        // ------------------------------------------------------------------ name and READY

        /// <summary>Any machine: asks the host to use <paramref name="name"/> for the local player (cleaned on both sides).</summary>
        public void SetName(string name)
        {
            if (!IsSpawned) return;
            SetNameRpc(new FixedString64Bytes(LobbyRules.SanitizeName(name)));
        }

        [Rpc(SendTo.Server)]
        void SetNameRpc(FixedString64Bytes name, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (InMatch.Value || NetSessionService.Instance == null || !NetSessionService.Instance.TryGetSlot(sender, out _)) return;
            string clean = LobbyRules.SanitizeName(name.ToString());   // never trust the cleaning done by the client
            if (clean.Length == 0) names.Remove(sender); else names[sender] = clean;
            NamesSet++;
            Debug.Log($"[TFNET] sala: el cliente {sender} se llama '{LobbyRules.DisplayName(clean, sender + 1)}'");
        }

        /// <summary>Any machine: asks the host to mark the local player READY (true) or NOT READY (false).</summary>
        public void SetReady(bool value)
        {
            if (!IsSpawned) return;
            SetReadyRpc(value);
        }

        [Rpc(SendTo.Server)]
        void SetReadyRpc(bool value, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (InMatch.Value || NetSessionService.Instance == null || !NetSessionService.Instance.TryGetSlot(sender, out _)) { ReadyRefusals++; return; }
            if (value ? ready.Add(sender) : ready.Remove(sender))
                Debug.Log($"[TFNET] sala: el cliente {sender} esta {(value ? "LISTO" : "NO LISTO")}");
        }

        // ------------------------------------------------------------------ team choice

        /// <summary>Any machine: asks the host to put the local player in <paramref name="team"/>.</summary>
        public void RequestTeam(Team team)
        {
            if (!IsSpawned) return;
            RequestTeamRpc((int)team);
        }

        [Rpc(SendTo.Server)]
        void RequestTeamRpc(int team, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            var wanted = (Team)team;
            var service = NetSessionService.Instance;
            string refused = null;
            if (InMatch.Value) refused = "La partida ya ha empezado.";
            else if (service == null || !service.TryGetSlot(sender, out int current)) refused = "Jugador no encontrado en la sala.";
            else
            {
                int slot = LobbyRules.SlotForTeam(current, wanted, s => System.Linq.Enumerable.Contains(service.Slots.Values, s));
                if (slot < 0) refused = $"El equipo {(wanted == Team.Red ? "rojo" : "azul")} ya tiene {LobbyRules.PlayersPerTeam} jugadores.";
                else if (slot != current && !service.TrySetSlot(sender, slot)) refused = "Ese puesto acaba de ocuparse.";
                else if (slot != current)
                {
                    TeamChanges++;
                    ready.Remove(sender);                                  // a team change must be confirmed again
                    Debug.Log($"[TFNET] sala: cliente {sender} pasa al equipo {wanted} (vuelve a NO LISTO)");
                }
            }
            if (refused == null) return;
            TeamRefusals++;
            Debug.Log($"[TFNET] sala: cambio de equipo rechazado para el cliente {sender}: {refused}");
            TeamRefusedRpc(team, refused, RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void TeamRefusedRpc(int team, string reason, RpcParams rpcParams) => TeamRefused?.Invoke((Team)team, reason);
    }
}
