using System;
using System.Collections.Generic;
using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>
    /// Every player present on this machine (local and remote), registered by <see cref="PlayerIdentity"/>.
    /// Look-ups by id and team, and the local player. Pure bookkeeping: it does not create, move or network anything.
    /// </summary>
    public static class PlayerRegistry
    {
        static readonly List<PlayerIdentity> players = new();

        public static IReadOnlyList<PlayerIdentity> Players => players;
        public static event Action<PlayerIdentity> Added, Removed, ControlChanged;

        /// <summary>First player controlled by this machine (null if none).</summary>
        public static PlayerIdentity Local
        {
            get { foreach (var p in players) if (p != null && p.IsLocal) return p; return null; }
        }

        public static int LocalCount { get { int n = 0; foreach (var p in players) if (p != null && p.IsLocal) n++; return n; } }

        public static PlayerIdentity Find(ulong playerId)
        {
            foreach (var p in players) if (p != null && p.PlayerId == playerId) return p;
            return null;
        }

        public static int CountTeam(Team team)
        {
            int n = 0; foreach (var p in players) if (p != null && p.Team == team) n++;
            return n;
        }

        public static void GetTeam(Team team, List<PlayerIdentity> result)
        {
            result.Clear();
            foreach (var p in players) if (p != null && p.Team == team) result.Add(p);
        }

        internal static void Register(PlayerIdentity p)
        {
            if (p == null || players.Contains(p)) return;
            var other = Find(p.PlayerId);
            if (other != null) Debug.LogError($"[Towerfall] PlayerRegistry: id {p.PlayerId} of '{p.name}' is already used by '{other.name}'.", p);
            players.Add(p);
            Added?.Invoke(p);
        }

        internal static void Unregister(PlayerIdentity p)
        {
            if (players.Remove(p)) Removed?.Invoke(p);
        }

        internal static void NotifyControlChanged(PlayerIdentity p) => ControlChanged?.Invoke(p);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { players.Clear(); Added = null; Removed = null; ControlChanged = null; }
    }
}
