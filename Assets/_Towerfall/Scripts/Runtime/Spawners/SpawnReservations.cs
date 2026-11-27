using System.Collections.Generic;

namespace Towerfall.Spawners
{
    /// <summary>
    /// Who holds which spawn platform. Pure bookkeeping, no Unity API, so it can be unit tested and
    /// later run unchanged on the server. Rules:
    ///   - a platform is held by at most one player;
    ///   - a player holds at most one platform (it must release it before reserving another);
    ///   - every reservation remembers when it was made, for the safety expiry.
    /// Times are passed in by the caller (seconds, any clock).
    /// </summary>
    public sealed class SpawnReservations<TPlatform> where TPlatform : class
    {
        readonly Dictionary<ulong, (TPlatform platform, float since)> byPlayer = new();
        readonly Dictionary<TPlatform, ulong> byPlatform = new();

        public int Count => byPlayer.Count;

        /// <summary>
        /// Reserves <paramref name="platform"/> for <paramref name="player"/>. Fails if another player holds
        /// it, or if this player already holds a different platform. Reserving the platform it already
        /// holds succeeds and keeps the original time.
        /// </summary>
        public bool TryReserve(ulong player, TPlatform platform, float now)
        {
            if (player == 0 || platform == null) return false;
            if (byPlatform.TryGetValue(platform, out ulong holder)) return holder == player;
            if (byPlayer.ContainsKey(player)) return false;
            byPlayer[player] = (platform, now);
            byPlatform[platform] = player;
            return true;
        }

        /// <summary>Frees the player's reservation, if any.</summary>
        public bool Release(ulong player)
        {
            if (!byPlayer.TryGetValue(player, out var r)) return false;
            byPlayer.Remove(player);
            byPlatform.Remove(r.platform);
            return true;
        }

        /// <summary>Frees the reservation on the platform, if any, and reports who held it.</summary>
        public bool ReleasePlatform(TPlatform platform, out ulong player)
        {
            player = 0;
            if (platform == null || !byPlatform.TryGetValue(platform, out player)) return false;
            byPlatform.Remove(platform);
            byPlayer.Remove(player);
            return true;
        }

        public bool TryGetPlatform(ulong player, out TPlatform platform)
        {
            platform = null;
            if (!byPlayer.TryGetValue(player, out var r)) return false;
            platform = r.platform;
            return true;
        }

        public bool TryGetHolder(TPlatform platform, out ulong player)
        {
            player = 0;
            return platform != null && byPlatform.TryGetValue(platform, out player);
        }

        public bool IsReserved(TPlatform platform) => platform != null && byPlatform.ContainsKey(platform);

        /// <summary>True when someone other than <paramref name="player"/> holds the platform.</summary>
        public bool IsReservedByOther(TPlatform platform, ulong player) =>
            platform != null && byPlatform.TryGetValue(platform, out ulong holder) && holder != player;

        /// <summary>Releases every reservation older than <paramref name="maxAge"/>; adds their players to <paramref name="expired"/>.</summary>
        public void ExpireOlderThan(float now, float maxAge, List<ulong> expired)
        {
            foreach (var kv in byPlayer)
                if (now - kv.Value.since > maxAge) expired.Add(kv.Key);
            for (int i = 0; i < expired.Count; i++) Release(expired[i]);
        }

        /// <summary>Players holding a reservation (copied, so the book can change while iterating).</summary>
        public void CopyPlayers(List<ulong> result)
        {
            result.Clear();
            result.AddRange(byPlayer.Keys);
        }
    }
}
