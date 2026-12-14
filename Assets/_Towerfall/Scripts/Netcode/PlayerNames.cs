using System.Collections.Generic;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Display names of the players of the current session, by network client id, on every machine (2026-12-06).
    /// Filled from the synchronised waiting-room list (NetLobbyState) whenever it changes; read by the kill feed, the
    /// scoreboard / summary and the name tags. A name is only a label: the player is still identified by its client id.
    /// Without a name (offline, tests) the old label "Jugador N" (N = client id + 1) is used.
    /// </summary>
    public static class PlayerNames
    {
        static readonly Dictionary<ulong, string> names = new();

        public static int Count => names.Count;

        public static void Set(ulong clientId, string name) => names[clientId] = name;

        public static void Clear() => names.Clear();

        public static bool TryGet(ulong clientId, out string name) => names.TryGetValue(clientId, out name) && !string.IsNullOrEmpty(name);

        /// <summary>Name of a player for display ("Jugador N" when it has none).</summary>
        public static string Get(ulong clientId) => TryGet(clientId, out var n) ? n : $"Jugador {clientId + 1}";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => names.Clear();
    }
}
