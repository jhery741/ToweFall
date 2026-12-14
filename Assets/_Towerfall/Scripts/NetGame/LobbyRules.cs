using System;
using Towerfall.Gameplay;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Team rules of the waiting room, on top of the existing slot system (NetSessionService slots 0..7 since
    /// 2026-12-13, NetPlayerLink.TeamOf: team = slot % 2). Each team has exactly four slots, so "at most 4 per team" holds
    /// by construction: choosing a team means moving to a free slot of that team. New players go to the team with fewer
    /// players (NetSessionService.BalancedSlot): 2 = 1v1, 3 = 2v1, 4 = 2v2 ... 8 = 4v4.
    /// </summary>
    public static class LobbyRules
    {
        public const int PlayersPerTeam = 4;   // 2026-12-13: 8 players (was 2)
        public const int MinPlayersToStart = 2;
        /// <summary>The host alone may start a practice match (no rivals: it ends by the time limit). 2026-12-05.</summary>
        public const int MinPlayersPractice = 1;

        public static Team TeamOf(int slot) => slot % 2 == 0 ? Team.Red : Team.Blue;

        public static int[] SlotsOf(Team team) => team == Team.Red ? RedSlots : BlueSlots;
        static readonly int[] RedSlots = { 0, 2, 4, 6 }, BlueSlots = { 1, 3, 5, 7 };

        /// <summary>
        /// Slot for a player who wants <paramref name="team"/>: its current slot if already in that team, else the
        /// first free slot of the team, else -1 (team full).
        /// </summary>
        public static int SlotForTeam(int currentSlot, Team team, Func<int, bool> taken)
        {
            if (currentSlot >= 0 && TeamOf(currentSlot) == team) return currentSlot;
            foreach (int s in SlotsOf(team)) if (!taken(s)) return s;
            return -1;
        }

        /// <summary>The host may start with 2 to 8 players.</summary>
        public static bool IsPractice(int connected) => connected == 1;

        public static bool CanStart(int players, int minPlayers = MinPlayersToStart) => players >= minPlayers && players <= MaxPlayersToPlay;

        // ------------------------------------------------------------------ 2026-12-06: names and READY

        /// <summary>Longest player name (characters), so it fits the room rows, the name tags and the summary.</summary>
        public const int MaxNameLength = 16;
        /// <summary>Players needed / allowed to start (2026-12-13: 2 to 8; 2026-12-09: 2 to 4).</summary>
        public const int MinPlayersToPlay = 2, MaxPlayersToPlay = 8;

        /// <summary>
        /// Cleans a name typed by a player (the host applies it again to whatever arrives): letters (accents included),
        /// digits, space and - _ . only (no rich-text tags, control characters or symbols that could break the UI),
        /// spaces collapsed, trimmed, at most <see cref="MaxNameLength"/> characters. Empty when nothing is left.
        /// </summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder(MaxNameLength);
            bool space = false;
            foreach (char c in raw.Normalize(System.Text.NormalizationForm.FormC))
            {
                if (sb.Length >= MaxNameLength) break;
                if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')) continue;
                if (char.IsSurrogate(c)) continue;                               // emoji and other symbols outside the font
                if (space) { if (sb.Length + 1 >= MaxNameLength) break; sb.Append(' '); space = false; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Name used when a player typed none: "Jugador N" (N = the player number of the match, client id + 1).</summary>
        public static string DefaultName(ulong playerId) => $"Jugador {playerId}";

        /// <summary>Name shown for a player: its cleaned name, or the default one.</summary>
        public static string DisplayName(string name, ulong playerId)
        {
            string s = SanitizeName(name);
            return s.Length > 0 ? s : DefaultName(playerId);
        }

        /// <summary>
        /// The host's final check before loading the map: 2 to 8 players connected (2026-12-13), both teams with players,
        /// at most 4 each and balanced (at most one player of difference: 1v1, 2v1, 2v2, 3v2, 3v3, 4v3, 4v4), every
        /// connected player READY.
        /// Returns null when the match may start, else the reason (Spanish, shown in the room).
        /// 2026-12-12: the host alone may start a PRACTICE (no rivals: nobody can win, it ends by time or with F1).
        /// </summary>
        public static string StartBlocker(int connected, int red, int blue, int ready)
        {
            if (connected == 1) return null;                     // the host alone: PRACTICE, no rivals (2026-12-12, to try the game)
            if (connected < MinPlayersToPlay) return $"Hacen falta al menos {MinPlayersToPlay} jugadores ({connected}/{MaxPlayersToPlay} conectados).";
            if (connected > MaxPlayersToPlay) return "Hay demasiados jugadores en la sala.";
            if (red == 0 || blue == 0) return "Los dos equipos necesitan al menos un jugador.";
            if (red > PlayersPerTeam || blue > PlayersPerTeam) return $"Maximo {PlayersPerTeam} jugadores por equipo (rojo {red}, azul {blue}).";
            if (Math.Abs(red - blue) > 1) return $"Equipos desequilibrados (rojo {red}, azul {blue}): como mucho un jugador de diferencia.";
            if (ready < connected) return $"Esperando a que todos esten LISTOS ({ready}/{connected}).";
            return null;
        }
    }
}
