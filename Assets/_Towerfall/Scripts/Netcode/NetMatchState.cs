using System.Collections.Generic;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Spawners;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>Result of the match (synchronised value of <see cref="NetMatchState.Winner"/>).</summary>
    public enum MatchResult { None = -1, RedWins = 0, BlueWins = 1, Draw = 2 }

    /// <summary>
    /// Elimination rules, pure (EditMode-testable). A team is eliminated when it has no spawn platform left (none that
    /// still exists: <see cref="SpawnRegistry.CountNotLost"/>) AND none of its players is alive. Losing every platform
    /// alone only stops its respawns. Only teams that had players in the match can be eliminated; with
    /// <paramref name="requireBothTeams"/> (real matches) nothing is decided unless both teams had players.
    /// </summary>
    public static class MatchRules
    {
        public static bool Eliminated(bool hadPlayers, int spawnersLeft, int alive) => hadPlayers && spawnersLeft == 0 && alive == 0;

        public static MatchResult Evaluate(bool redHad, int redSpawners, int redAlive, bool blueHad, int blueSpawners, int blueAlive, bool requireBothTeams = true)
        {
            if (requireBothTeams && !(redHad && blueHad)) return MatchResult.None;
            bool redOut = Eliminated(redHad, redSpawners, redAlive), blueOut = Eliminated(blueHad, blueSpawners, blueAlive);
            if (redOut && blueOut) return MatchResult.Draw;
            if (redOut) return MatchResult.BlueWins;
            if (blueOut) return MatchResult.RedWins;
            return MatchResult.None;
        }
    }

    /// <summary>
    /// Match state shared by everyone (in-match NetworkObject, PF_NetMatch / MP_NetTest). Only the host writes it.
    ///  - Started: the host pressed Start (MP_NetTest lobby).
    ///  - RedSpawners / BlueSpawners: spawn platforms of each team that still exist (not lost: a platform pushed, tilted
    ///    or lying in a crater still counts; only one that fell out of the world, below killY, is gone). -1 = the map has
    ///    no spawn platforms for that team (respawn then uses the fallback points, as before).
    ///  - Winner: decided once by the host when a team is eliminated (<see cref="MatchRules"/>), never changed after:
    ///    every machine shows the same announcement from this single value. Once set, the match is over: no respawns
    ///    (NetHealth) and no shots (NetCombat).
    /// </summary>
    public sealed class NetMatchState : NetworkBehaviour
    {
        public static NetMatchState Instance { get; private set; }

        /// <summary>Real matches need players in both teams to decide a result; single-process Editor tests turn it off.</summary>
        public static bool RequireBothTeams = true;

        public readonly NetworkVariable<bool> Started = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> RedSpawners = new(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> BlueSpawners = new(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> Winner = new((int)MatchResult.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Why the match ended: 0 = a team was eliminated, 1 = time limit (tie-break), 2 = the other team left.</summary>
        public readonly NetworkVariable<byte> EndReason = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Host only: ends the match now with this result (time limit, forfeit). Ignored once over.</summary>
        public bool ServerDeclare(MatchResult result, byte reason)
        {
            if (!IsServer || !IsSpawned || IsOver || result == MatchResult.None) return false;
            EndReason.Value = reason;
            Winner.Value = (int)result;
            Debug.Log($"[TFNET] fin de partida declarado: {result} (motivo {reason})");
            return true;
        }

        /// <summary>Times this machine saw the result appear (the announcement is shown once per machine).</summary>
        public int ResultAnnouncements { get; private set; }
        public static event System.Action<MatchResult> Ended;

        readonly HashSet<Team> teamsWithPlayers = new();
        float nextCheck;

        void Awake() => Instance = this;
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            Winner.OnValueChanged += OnWinner;
            if ((MatchResult)Winner.Value != MatchResult.None) OnWinner((int)MatchResult.None, Winner.Value);   // late joiner
        }

        public override void OnNetworkDespawn() => Winner.OnValueChanged -= OnWinner;

        public bool IsStarted => IsSpawned && Started.Value;
        public MatchResult Result => IsSpawned ? (MatchResult)Winner.Value : MatchResult.None;
        public bool IsOver => Result != MatchResult.None;

        /// <summary>Spawn platforms left for a team (-1: the map has none for it).</summary>
        public int SpawnersOf(Team team) => team == Team.Red ? RedSpawners.Value : BlueSpawners.Value;

        /// <summary>Can players of this team respawn? Not after the match ended, nor once its platforms are all gone.</summary>
        public bool CanRespawn(Team team) => !IsOver && SpawnersOf(team) != 0;

        /// <summary>Host only.</summary>
        public void StartMatch()
        {
            if (!IsServer || Started.Value) return;
            Started.Value = true;
            Debug.Log($"[TFNET] partida iniciada con {NetworkManager.ConnectedClientsIds.Count} jugadores");
        }

        // ------------------------------------------------------------------ host: spawners, elimination, result

        void Update()
        {
            if (!IsSpawned || !IsServer || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.2f;
            int red = CountSpawners(Team.Red), blue = CountSpawners(Team.Blue);
            if (RedSpawners.Value != red) { if (red == 0) Debug.Log("[TFNET] el equipo ROJO ha perdido todos sus spawners: sin reapariciones"); RedSpawners.Value = red; }
            if (BlueSpawners.Value != blue) { if (blue == 0) Debug.Log("[TFNET] el equipo AZUL ha perdido todos sus spawners: sin reapariciones"); BlueSpawners.Value = blue; }
            if (IsOver) return;

            int redAlive = 0, blueAlive = 0;
            foreach (var h in FindObjectsByType<NetHealth>(FindObjectsSortMode.None))
            {
                if (!h.IsSpawned) continue;
                var id = h.GetComponent<PlayerIdentity>();
                if (id == null) continue;
                teamsWithPlayers.Add(id.Team);
                if (h.Dead.Value) continue;
                if (id.Team == Team.Red) redAlive++; else blueAlive++;
            }
            var result = MatchRules.Evaluate(teamsWithPlayers.Contains(Team.Red), red, redAlive,
                                             teamsWithPlayers.Contains(Team.Blue), blue, blueAlive, RequireBothTeams);
            if (result == MatchResult.None) return;
            Winner.Value = (int)result;                                  // set once: IsOver guards every later check
            Debug.Log($"[TFNET] fin de partida: {result} (spawners rojo {red}, azul {blue}; vivos rojo {redAlive}, azul {blueAlive})");
        }

        /// <summary>Platforms of a team that still exist, summed over the scene's registries; -1 when the map has none for it.</summary>
        public static int CountSpawners(Team team)
        {
            int total = 0; bool any = false;
            foreach (var reg in FindObjectsByType<SpawnRegistry>(FindObjectsSortMode.None))
            {
                foreach (var p in reg.All) if (p != null && p.Team == team) { any = true; break; }
                total += reg.CountNotLost(team);
            }
            return any ? total : -1;
        }

        void OnWinner(int previous, int current)
        {
            if ((MatchResult)current == MatchResult.None || (MatchResult)previous != MatchResult.None) return;
            ResultAnnouncements++;
            Debug.Log($"[TFNET] resultado recibido: {(MatchResult)current}");
            Ended?.Invoke((MatchResult)current);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { RequireBothTeams = true; Ended = null; }
    }
}
