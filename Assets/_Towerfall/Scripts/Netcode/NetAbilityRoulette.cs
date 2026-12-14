using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Ability roulette, the central event of the match (2026-12-09, replaces the domination point / flag). PF_NetMatch,
    /// one per match, host-authoritative.
    ///
    /// Host: follows the calendar of RouletteRules from the match start (NetMatchDirector's timer). At each roulette it
    /// rolls one power-up (PowerupCatalog probabilities) FOR EACH PLAYER (2026-12-12: each player its own ability; Rolls,
    /// keyed by the player's NetworkObjectId) and publishes the round, the start of the spin and each player's wheel
    /// rotation. 3 s later each living player has ITS ability for 60 s (NetPowerups.ServerGrantUntil, same effects and values as always; Heal is instant, given once per player per
    /// round). A player who dies loses it (as always) and gets the rest of the minute when it respawns. The round
    /// counter lives in a network variable and only the host advances it, so a reconnection or a delay never causes a
    /// second roll; a round whose window was missed is skipped, never played late. When the match ends, pending
    /// roulettes are cancelled and an active ability is removed from everyone.
    /// Every machine: places the wheel (viewPrefab, render only: no collider, no Rigidbody) on the bridge's reserved
    /// square, where the flag was; the HUD and the wheel read the same synchronised values, so all four see the same
    /// spin and the same result.
    /// </summary>
    public sealed class NetAbilityRoulette : NetworkBehaviour
    {
        public const string BridgeRootName = "Twin_Bridge";
        public const string ReservedSquareName = "Reserved_Center_10x10";

        [SerializeField] GameObject viewPrefab;          // PF_AbilityRoulette (wheel, render only)
        [SerializeField] float checkInterval = 0.1f;

        public readonly NetworkVariable<double> MatchStart = new(0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<double> SpinStart = new(0d, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> Result = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<float> SpinFrom = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<float> SpinTo = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> Cancelled = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>One roll per player and round (2026-12-12): the ability of that player and its own wheel spin.</summary>
        public struct PlayerRoll : INetworkSerializable, System.IEquatable<PlayerRoll>
        {
            public ulong Player; public int Round; public byte Result; public float From, To;
            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            { s.SerializeValue(ref Player); s.SerializeValue(ref Round); s.SerializeValue(ref Result); s.SerializeValue(ref From); s.SerializeValue(ref To); }
            public bool Equals(PlayerRoll o) => Player == o.Player && Round == o.Round && Result == o.Result && From == o.From && To == o.To;
        }
        public NetworkList<PlayerRoll> Rolls;

        /// <summary>Roulettes started (0..6). Declared last on purpose: it is synchronised after the values of its round.</summary>
        public readonly NetworkVariable<int> Round = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Tests only (single Editor process): a shorter calendar. Null = the real one.</summary>
        public static float[] TestTimes;
        /// <summary>
        /// Tests only (2026-12-13): a seeded random source for the host's rolls, so a test's roulette results are the same
        /// every run. The probabilities are untouched (the same PowerupCatalog.Roll on a uniform value); null = the game's
        /// normal random (always outside the tests).
        /// </summary>
        public static System.Random TestRandom;
        static float Uniform() => TestRandom != null ? (float)TestRandom.NextDouble() : Random.value;
        static float Signed() => TestRandom != null ? (float)(TestRandom.NextDouble() * 2.0 - 1.0) : Random.Range(-1f, 1f);
        public static float TestSpin = -1f, TestAbility = -1f;
        public static float[] Times => TestTimes ?? RouletteRules.SpinTimes;
        public static float Spin => TestSpin > 0f ? TestSpin : RouletteRules.SpinSeconds;
        public static float Ability => TestAbility > 0f ? TestAbility : RouletteRules.AbilitySeconds;

        public static NetAbilityRoulette Instance { get; private set; }
        public GameObject View { get; private set; }

        double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;
        public double ActiveStart => SpinStart.Value + Spin;
        public double ActiveEnd => ActiveStart + Ability;
        /// <summary>Length of ability <paramref name="p"/> in this round: the minute, or its own shorter time (5 / 20 s).</summary>
        public static float LengthOf(Powerup p) => Mathf.Min(Ability, PowerupCatalog.RouletteSeconds(p));
        public double AbilityEnd(Powerup p) => ActiveStart + LengthOf(p);
        /// <summary>Seconds left of THIS player's own ability (0 when none or over).</summary>
        public float MyAbilityLeft => Phase == RouletteRules.Phase.Active ? Mathf.Max(0f, (float)(AbilityEnd(Current) - Now)) : 0f;
        /// <summary>The ability of THIS machine's player in the current round (2026-12-12: each player has its own).</summary>
        public Powerup Current => (Powerup)LocalRoll.Result;
        /// <summary>This machine's player's roll of the current round (falls back to the first roll, then to Result).</summary>
        public PlayerRoll LocalRoll
        {
            get
            {
                var me = Towerfall.Multiplayer.PlayerRegistry.Local;
                ulong id = me != null && me.TryGetComponent(out NetworkObject no) ? no.NetworkObjectId : ulong.MaxValue;
                if (TryRoll(id, out var r)) return r;
                if (Rolls != null) foreach (var x in Rolls) if (x.Round == Round.Value) return x;
                return new PlayerRoll { Player = ulong.MaxValue, Round = Round.Value, Result = Result.Value, From = SpinFrom.Value, To = SpinTo.Value };
            }
        }
        /// <summary>The roll of player <paramref name="playerObjectId"/> (NetworkObjectId) in the current round.</summary>
        public bool TryRoll(ulong playerObjectId, out PlayerRoll roll)
        {
            roll = default;
            if (Rolls == null) return false;
            foreach (var x in Rolls) if (x.Player == playerObjectId && x.Round == Round.Value) { roll = x; return true; }
            return false;
        }
        public Powerup ResultFor(ulong playerObjectId) => TryRoll(playerObjectId, out var r) ? (Powerup)r.Result : (Powerup)Result.Value;
        public RouletteRules.Phase Phase => Cancelled.Value ? RouletteRules.Phase.Finished
            : Round.Value >= Times.Length && Now >= ActiveEnd ? RouletteRules.Phase.Finished
            : RouletteRules.PhaseAt(Now, Round.Value, SpinStart.Value, Spin, Ability);
        /// <summary>Rotation of the wheel now (degrees, clockwise): spinning, or resting on the last result.</summary>
        public float Rotation { get { if (Round.Value <= 0) return 0f; var r = LocalRoll; return RouletteRules.Rotation(Now, SpinStart.Value, r.From, r.To, Spin); } }
        /// <summary>Seconds left of the active ability (0 when none).</summary>
        public float ActiveLeft => Phase == RouletteRules.Phase.Active ? Mathf.Max(0f, (float)(ActiveEnd - Now)) : 0f;
        /// <summary>Seconds until the next roulette (-1 when none is left or the match clock has not started).</summary>
        public float NextIn
        {
            get
            {
                if (MatchStart.Value <= 0d || Cancelled.Value) return -1f;
                int next = Round.Value;
                if (next >= Times.Length) return -1f;
                return Mathf.Max(0f, (float)(MatchStart.Value + Times[next] - Now));
            }
        }
        /// <summary>Seconds of match elapsed (-1 before the clock starts).</summary>
        public float Elapsed => MatchStart.Value > 0d ? (float)(Now - MatchStart.Value) : -1f;

        // host bookkeeping (tests and the auto test read it)
        public int Selections { get; private set; }
        public int Skipped { get; private set; }
        public int GrantsGiven { get; private set; }
        public int ClearedAtEnd { get; private set; }
        /// <summary>Every machine: round / result pairs this machine has seen (same list on all four).</summary>
        public readonly List<string> Seen = new();

        int next;
        float nextCheck, nextList;
        readonly HashSet<ulong> healed = new();
        readonly HashSet<ulong> granted = new();      // players that got this round's ability (2026-12-12)
        readonly List<NetPowerups> players = new();

        void Awake() { Instance = this; Rolls = new NetworkList<PlayerRoll>(); }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            PlaceView();
        }

        public override void OnNetworkDespawn()
        {
            if (View != null) Destroy(View);
            View = null;
        }

        int noted, noteRound; float noteWait;
        /// <summary>Every machine, from Update (all the values of the round are in by then): notes each round once.</summary>
        void NoteRound()
        {
            int now = Round.Value;
            if (now <= 0 || now == noted) return;
            if (noteWait <= 0f || noteRound != now) { noteWait = Time.time; noteRound = now; }
            if (Rolls != null && !TryRoll(LocalRoll.Player, out _) && Time.time - noteWait < 2f) return;   // wait (briefly) for this player's roll
            noted = now;
            string line = $"{now}:{PowerupCatalog.Name(Current)}";
            if (!Seen.Contains(line)) Seen.Add(line);
            Debug.Log($"[TFNET] ruleta {now}/{Times.Length}: {PowerupCatalog.Name(Current)} (gira en el segundo {SpinStart.Value - MatchStart.Value:0.0} de partida, activa de {ActiveStart - MatchStart.Value:0.0} a {ActiveEnd - MatchStart.Value:0.0})");
        }

        /// <summary>The wheel, child of the bridge, on the top of its reserved square (where the flag stood).</summary>
        void PlaceView()
        {
            if (viewPrefab == null || View != null) return;
            var bridge = GameObject.Find(BridgeRootName);
            if (bridge == null) return;
            var square = FindDeep(bridge.transform, ReservedSquareName);
            if (square == null) return;
            var col = square.GetComponent<Collider>();
            var r = square.GetComponent<Renderer>();
            Bounds b = col != null ? col.bounds : r != null ? r.bounds : new Bounds(square.position, Vector3.zero);
            View = Instantiate(viewPrefab, new Vector3(b.center.x, b.max.y, b.center.z), bridge.transform.rotation, bridge.transform);
            View.name = viewPrefab.name + " (partida)";
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }

        // ------------------------------------------------------------------ host

        void Update()
        {
            if (!IsSpawned) return;
            NoteRound();
            if (!IsServer || Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval;
            var director = NetMatchDirector.Instance;
            if (director == null || !director.IsSpawned || director.MatchEnd.Value <= 0d) return;
            if (MatchStart.Value <= 0d) MatchStart.Value = director.MatchEnd.Value - director.MatchLength;   // once
            var match = NetMatchState.Instance;
            if (match != null && match.IsOver) { if (!Cancelled.Value) CancelAll(); return; }
            float elapsed = (float)(Now - MatchStart.Value);
            for (int guard = 0; guard < 8; guard++)
            {
                int due = RouletteRules.Due(elapsed, next, Times, Spin, Ability);
                if (due == -2) { Skipped++; Debug.Log($"[TFNET] ruleta {next + 1}: su ventana ya paso (segundo {elapsed:0.0}), se omite"); next++; continue; }
                if (due >= 0) StartRound(due);
                break;
            }
            if (Phase == RouletteRules.Phase.Active) ApplyToPlayers();
        }

        void StartRound(int i)
        {
            var result = PowerupCatalog.Roll(Uniform());
            float from = Mathf.Repeat(SpinTo.Value, 360f);
            Result.Value = (byte)result;                                   // first roll (kept for old readers / no player)
            SpinFrom.Value = from;
            SpinTo.Value = RouletteRules.SpinTarget(from, result, Signed());
            // 2026-12-12: one roll per player, each with its own wheel spin
            var previous = new Dictionary<ulong, float>();
            foreach (var x in Rolls) previous[x.Player] = x.To;
            Rolls.Clear();
            // 2026-12-13: always in the same order (by network id): with the tests' seeded source every player gets the same
            // roll every run (the order does not change any probability: each roll is independent)
            var players = new List<NetPowerups>();
            foreach (var pw in FindObjectsByType<NetPowerups>(FindObjectsSortMode.None)) if (pw != null && pw.IsSpawned) players.Add(pw);
            players.Sort((a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
            foreach (var pw in players) AddRoll(pw.NetworkObjectId, i + 1, previous.TryGetValue(pw.NetworkObjectId, out float f) ? Mathf.Repeat(f, 360f) : from);
            SpinStart.Value = MatchStart.Value + Times[i];                  // the calendar time, not "now": no drift
            Round.Value = i + 1;                                           // last: the round appears with all its values
            next = i + 1;
            healed.Clear(); granted.Clear();
            Selections++;
            var names = new System.Text.StringBuilder();
            foreach (var x in Rolls) names.Append($" [{x.Player}:{PowerupCatalog.Name((Powerup)x.Result)}]");
            Debug.Log($"[TFNET] ruleta {i + 1}/{Times.Length}: el anfitrion sortea una habilidad para cada jugador:{names}");
        }

        /// <summary>Host: rolls the ability of one player for round <paramref name="round"/>.</summary>
        PlayerRoll AddRoll(ulong player, int round, float from)
        {
            var p = PowerupCatalog.Roll(Uniform());
            var r = new PlayerRoll { Player = player, Round = round, Result = (byte)p, From = from, To = RouletteRules.SpinTarget(from, p, Signed()) };
            Rolls.Add(r);
            return r;
        }

        /// <summary>Every living player has ITS ability until the end of the minute (respawned players get the rest; a player
        /// who joined after the spin gets a roll of its own).</summary>
        void ApplyToPlayers()
        {
            if (Time.time >= nextList)
            {
                nextList = Time.time + 1f;
                players.Clear();
                players.AddRange(FindObjectsByType<NetPowerups>(FindObjectsSortMode.None));
            }
            foreach (var pw in players)
            {
                if (pw == null || !pw.IsSpawned) continue;
                var hp = pw.GetComponent<NetHealth>();
                if (hp != null && hp.Dead.Value) continue;
                // 2026-12-12 (user): ONE grant per player and round: a player who dies loses its ability and waits for the
                // next roulette (a player dead when the ability started gets it when it respawns, for the time left)
                if (granted.Contains(pw.NetworkObjectId)) continue;
                var p = TryRoll(pw.NetworkObjectId, out var roll) ? (Powerup)roll.Result : (Powerup)AddRoll(pw.NetworkObjectId, Round.Value, 0f).Result;
                double end = AbilityEnd(p);                                 // 2026-12-12: some abilities last less than the minute
                if (PowerupCatalog.IsTimed(p)) { if (Now < end && pw.ServerGrantUntil(p, end)) { GrantsGiven++; granted.Add(pw.NetworkObjectId); } else if (Now >= end) granted.Add(pw.NetworkObjectId); }
                else if (healed.Add(pw.NetworkObjectId) && pw.ServerGrant(p)) { GrantsGiven++; granted.Add(pw.NetworkObjectId); }
            }
        }

        /// <summary>The match is over: no more roulettes, and the active ability (if any) ends now for everyone.</summary>
        void CancelAll()
        {
            Cancelled.Value = true;
            if (Round.Value > 0 && Now < ActiveEnd)
                foreach (var pw in FindObjectsByType<NetPowerups>(FindObjectsSortMode.None))
                {
                    if (!pw.IsSpawned) continue;
                    var p = ResultFor(pw.NetworkObjectId);
                    if (PowerupCatalog.IsTimed(p) && pw.EndOf(p) > Now && pw.EndOf(p) <= AbilityEnd(p) + 0.1) { pw.ServerClear(p); ClearedAtEnd++; }
                }
            Debug.Log($"[TFNET] ruleta: partida terminada, ruletas pendientes canceladas ({Times.Length - next} sin jugar), efectos retirados {ClearedAtEnd}");
        }
    }
}
