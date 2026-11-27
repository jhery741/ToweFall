using System.Collections.Generic;
using Towerfall.Gameplay;

namespace Towerfall.Spawners
{
    /// <summary>
    /// Respawn requests waiting for a platform: one independent FIFO line per team. Pure bookkeeping
    /// (no Unity API). A player is in at most one line, once. Joining again keeps the place already
    /// held; EnqueueFront puts a player back at the head (its reservation was invalidated before it
    /// could be placed, so it must not lose its turn).
    /// </summary>
    public sealed class RespawnQueue
    {
        readonly Dictionary<Team, List<ulong>> lines = new();
        readonly Dictionary<ulong, Team> teamOf = new();

        public static readonly Team[] Teams = (Team[])System.Enum.GetValues(typeof(Team));

        List<ulong> Line(Team team)
        {
            if (!lines.TryGetValue(team, out var l)) lines[team] = l = new List<ulong>();
            return l;
        }

        /// <summary>Joins the end of the team's line. False if already queued (the place is kept).</summary>
        public bool Enqueue(ulong player, Team team)
        {
            if (player == 0 || teamOf.ContainsKey(player)) return false;
            teamOf[player] = team;
            Line(team).Add(player);
            return true;
        }

        /// <summary>Puts the player at the head of its team's line (moving it there if already queued).</summary>
        public void EnqueueFront(ulong player, Team team)
        {
            if (player == 0) return;
            Remove(player);
            teamOf[player] = team;
            Line(team).Insert(0, player);
        }

        /// <summary>Leaves the line (cancelled, served, or gone). False if it was not queued.</summary>
        public bool Remove(ulong player)
        {
            if (!teamOf.TryGetValue(player, out var team)) return false;
            teamOf.Remove(player);
            Line(team).Remove(player);
            return true;
        }

        public bool Contains(ulong player) => teamOf.ContainsKey(player);

        public int Count(Team team) => lines.TryGetValue(team, out var l) ? l.Count : 0;

        public int TotalCount => teamOf.Count;

        /// <summary>Position in its line (0 = next to be served), or -1.</summary>
        public int PositionOf(ulong player) =>
            teamOf.TryGetValue(player, out var team) ? Line(team).IndexOf(player) : -1;

        public bool TryPeek(Team team, out ulong player)
        {
            player = 0;
            if (!lines.TryGetValue(team, out var l) || l.Count == 0) return false;
            player = l[0];
            return true;
        }
    }
}
