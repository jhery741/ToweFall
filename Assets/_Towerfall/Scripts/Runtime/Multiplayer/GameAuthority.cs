using System;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>
    /// Single switch telling gameplay code whether this machine decides the outcome of the match
    /// (destruction, damage, respawn, platform and bridge physics).
    ///
    /// Today the game is offline, so this machine is always the authority and nothing changes. When the network
    /// layer is added, the host will keep <see cref="HasAuthority"/> = true and the clients will set it to false; the
    /// host-only systems will then check it (or be enabled / disabled from it) instead of each one inventing its own flag.
    /// No network identifier or package is involved here.
    /// </summary>
    public static class GameAuthority
    {
        public enum Mode : byte { Offline = 0, Host = 1, Client = 2 }

        public static Mode Current { get; private set; } = Mode.Offline;

        /// <summary>True when this machine runs the authoritative simulation (offline or host).</summary>
        public static bool HasAuthority => Current != Mode.Client;

        public static event Action<Mode> Changed;

        public static void Set(Mode mode)
        {
            if (mode == Current) return;
            Current = mode;
            Changed?.Invoke(mode);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Current = Mode.Offline; Changed = null; }
    }
}
