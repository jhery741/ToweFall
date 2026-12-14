using System;
using System.Collections.Generic;
using Towerfall.Combat;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Player;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Towerfall.Netcode
{
    /// <summary>Per-player match statistics (host-written, everyone reads).</summary>
    public struct PlayerStat : INetworkSerializable, IEquatable<PlayerStat>
    {
        public ulong ClientId; public byte Team; public int Kills, Deaths, Damage, Pickups;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref ClientId); s.SerializeValue(ref Team); s.SerializeValue(ref Kills);
            s.SerializeValue(ref Deaths); s.SerializeValue(ref Damage); s.SerializeValue(ref Pickups);
        }
        public bool Equals(PlayerStat o) => ClientId == o.ClientId && Team == o.Team && Kills == o.Kills && Deaths == o.Deaths && Damage == o.Damage && Pickups == o.Pickups;
    }

    /// <summary>A host-decided object in the world shown by every machine: mines and supply crates.</summary>
    public struct WorldEntity : INetworkSerializable, IEquatable<WorldEntity>
    {
        public const byte Mine = 1, Crate = 2;
        public ushort Id; public byte Kind; public byte Team; public ulong Owner; public Vector3 Pos; public double Time;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Id); s.SerializeValue(ref Kind); s.SerializeValue(ref Team);
            s.SerializeValue(ref Owner); s.SerializeValue(ref Pos); s.SerializeValue(ref Time);
        }
        public bool Equals(WorldEntity o) => Id == o.Id && Kind == o.Kind && Team == o.Team && Owner == o.Owner && Pos == o.Pos && Time == o.Time;
    }

    public enum MatchEvent : byte { None = 0, Meteors = 1, Earthquake = 2, Wind = 3, Supplies = 4 }

    /// <summary>Pure rules of the match extras (tested in EditMode).</summary>
    public static class MatchExtrasRules
    {
        /// <summary>Time limit reached: more spawn platforms left wins; equal -> more kills; equal -> draw.</summary>
        public static MatchResult TimeUpResult(int redSpawners, int blueSpawners, int redKills, int blueKills)
        {
            int rs = Mathf.Max(0, redSpawners), bs = Mathf.Max(0, blueSpawners);
            if (rs != bs) return rs > bs ? MatchResult.RedWins : MatchResult.BlueWins;
            if (redKills != blueKills) return redKills > blueKills ? MatchResult.RedWins : MatchResult.BlueWins;
            return MatchResult.Draw;
        }

        // ------------------------------------------------------------------ MVP (2026-12-06)

        /// <summary>MVP score, the formula the summary already used: kills x100 + damage dealt - deaths x20.</summary>
        public static int MvpScore(in PlayerStat s) => s.Kills * 100 + s.Damage - s.Deaths * 20;

        /// <summary>
        /// Index of the MVP among the recorded stats, -1 when there are none. Only statistics the match records are used
        /// (kills, deaths, damage to players, supply crates picked). Highest <see cref="MvpScore"/>; ties, in order: more
        /// kills, fewer deaths, more damage, more crates, then the lowest client id (deterministic: same answer on any
        /// machine and in any list order).
        /// </summary>
        public static int PickMvp(IReadOnlyList<PlayerStat> stats)
        {
            int best = -1;
            for (int i = 0; i < stats.Count; i++) if (best < 0 || MvpBetter(stats[i], stats[best])) best = i;
            return best;
        }

        public static bool MvpBetter(in PlayerStat a, in PlayerStat b)
        {
            int sa = MvpScore(a), sb = MvpScore(b);
            if (sa != sb) return sa > sb;
            if (a.Kills != b.Kills) return a.Kills > b.Kills;
            if (a.Deaths != b.Deaths) return a.Deaths < b.Deaths;
            if (a.Damage != b.Damage) return a.Damage > b.Damage;
            if (a.Pickups != b.Pickups) return a.Pickups > b.Pickups;
            return a.ClientId < b.ClientId;
        }

        public static float Duration(MatchEvent e) => e switch
        {
            MatchEvent.Meteors => 11f, MatchEvent.Earthquake => 7f, MatchEvent.Wind => 15f, MatchEvent.Supplies => 2f, _ => 0f,
        };

        /// <summary>Random event for u in [0,1) (weights 30/20/20/30), never the same as the previous one.</summary>
        public static MatchEvent Pick(float u, MatchEvent previous)
        {
            MatchEvent[] all = { MatchEvent.Meteors, MatchEvent.Earthquake, MatchEvent.Wind, MatchEvent.Supplies };
            int[] w = { 30, 20, 20, 30 };
            int total = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] != previous) total += w[i];
            float x = u * total, acc = 0f;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == previous) continue;
                acc += w[i];
                if (x < acc) return all[i];
            }
            return all[all.Length - 1] != previous ? all[all.Length - 1] : all[0];
        }

        /// <summary>
        /// Wind direction across the bridge: perpendicular to its axis, to one side (u &lt; 0.5 = one side, else the
        /// other), with at most 15 % along the axis (<paramref name="along"/> in -1..1). Unit length, horizontal.
        /// </summary>
        public static Vector3 WindAcross(Vector3 bridgeAxis, float u, float along)
        {
            bridgeAxis.y = 0f; bridgeAxis = bridgeAxis.sqrMagnitude > 1e-6f ? bridgeAxis.normalized : Vector3.forward;
            Vector3 side = new Vector3(bridgeAxis.z, 0f, -bridgeAxis.x) * (u < 0.5f ? 1f : -1f);
            return (side + bridgeAxis * Mathf.Clamp(along, -1f, 1f) * 0.15f).normalized;
        }

        public static string Title(MatchEvent e) => e switch
        {
            MatchEvent.Meteors => "LLUVIA DE METEORITOS",
            MatchEvent.Earthquake => "TERREMOTO",
            MatchEvent.Wind => "VENDAVAL",
            MatchEvent.Supplies => "SUMINISTROS EN CAMINO",
            _ => "",
        };

        public static string Hint(MatchEvent e) => e switch
        {
            MatchEvent.Meteors => "¡Mira al cielo! Rocas en llamas caen sobre las torres",
            MatchEvent.Earthquake => "Las torres se agrietan y se derrumban por partes",
            MatchEvent.Wind => "El viento empuja a todos: cuidado con los bordes",
            MatchEvent.Supplies => "Cajas con mejoras caen en paracaídas: tócalas primero",
            _ => "",
        };
    }

    /// <summary>
    /// Match extras, host-authoritative (on PF_NetMatch, next to NetMatchState):
    ///  - time limit (MatchEnd, server time): when it runs out the host ends the match (MatchExtrasRules.TimeUpResult);
    ///  - random events every 50-75 s, announced 5 s ahead: meteors (host Detonate at impact; every machine draws the
    ///    falling rock from MeteorRpc), earthquake (structure damage without effect; camera shake everywhere), wind (every
    ///    owner drifts its own player by Wind), supply crates (WorldEntity; first living player to touch one gets a random
    ///    power-up);
    ///  - mines placed by players (NetPlayerAbilities): enemies within 1.8 m trigger them; any explosion nearby sets them
    ///    off too (chains);
    ///  - statistics (kills with credit for the last enemy hit, deaths, damage, pickups) and the kill feed (FeedRpc).
    /// Clients never decide anything here: they draw entities, meteors and the feed from what the host sends.
    /// </summary>
    public sealed class NetMatchDirector : NetworkBehaviour
    {
        public static NetMatchDirector Instance { get; private set; }

        [Header("Match")]
        [SerializeField] float matchLength = 600f;   // 10 minutes (2026-12-09: was 540; the roulette calendar is built on 10 min)
        [Header("Events")]
        [SerializeField] float firstEventDelay = 40f;
        [SerializeField] Vector2 eventGap = new(50f, 75f);
        [SerializeField] float announceTime = 5f;
        [Header("Meteors")]
        [SerializeField] int meteorCount = 36;            // 2026-12-05: 10 -> 18, spread over the bridge; 2026-12-12: x2 -> 36
        [SerializeField] float meteorRadius = 3.2f, meteorBlockDamage = 150f, meteorFlight = 1.8f;
        [Header("Earthquake")]
        [SerializeField] float quakeInterval = 0.4f, quakeRadius = 1.6f, quakeBlockDamage = 120f;
        [Header("Wind")]
        [SerializeField] float windSpeed = 11.83f;        // 2026-12-05: 5 -> 6.5; 2026-12-06: +40 % -> 9.1; 2026-12-12: +30 % -> 11.83
        [Header("Earthquake: players")]
        [SerializeField] Vector2 quakeShoveEvery = new(0.45f, 0.75f);
        [SerializeField] Vector2 quakeShoveSpeed = new(3.5f, 6.3f);     // 2026-12-06: +40 % (was 2.5-4.5)
        [SerializeField] Vector2 quakeShoveUp = new(0.84f, 2.52f);      // 2026-12-06: +40 % (was 0.6-1.8)
        /// <summary>Camera shake of the earthquake (2026-12-06: +40 %, was 0.16).</summary>
        public const float QuakeCameraShake = 0.224f;
        [Header("Supplies")]
        [SerializeField] int crates = 2;
        [SerializeField] float crateFall = 4f, crateLife = 45f, pickupRadius = 1.7f;
        [Header("Mines")]
        [SerializeField] int minesPerPlayer = 2;
        [SerializeField] float mineArm = 1f, mineTrigger = 1.8f, mineRadius = 2.8f, mineDamage = 85f, mineBlockDamage = 90f, mineLife = 120f;

        public readonly NetworkVariable<double> MatchEnd = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>2026-12-14: end of the start countdown (3, 2, 1, ¡A LUCHAR!), server time; 0 = none yet. Until then nobody
        /// moves, shoots or uses abilities (the host refuses them too); the match clock starts after it.</summary>
        public readonly NetworkVariable<double> CountdownEnd = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Length of the start countdown (s). Tests that are not about it set 0.</summary>
        public static float CountdownSeconds = 4f;
        /// <summary>True while the start countdown runs (same on every machine: network time).</summary>
        public bool InCountdown => IsSpawned && CountdownEnd.Value > 0d && Now < CountdownEnd.Value;
        public float CountdownLeft => InCountdown ? (float)(CountdownEnd.Value - Now) : 0f;
        public static bool CountdownActive => Instance != null && Instance.InCountdown;
        public readonly NetworkVariable<byte> EventKind = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<double> EventStart = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<double> EventEnd = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<Vector3> Wind = new(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkList<PlayerStat> Stats;
        /// <summary>MVP decided by the host when the match ends (client id), <see cref="NoMvp"/> before. 2026-12-06.</summary>
        public readonly NetworkVariable<ulong> Mvp = new(NoMvp, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public const ulong NoMvp = ulong.MaxValue;
        public bool HasMvp => IsSpawned && Mvp.Value != NoMvp;
        public NetworkList<WorldEntity> Entities;

        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;
        public float TimeLeft => MatchEnd.Value <= 0 ? -1f : Mathf.Clamp((float)(MatchEnd.Value - Now), 0f, matchLength);
        public MatchEvent CurrentEvent => (MatchEvent)EventKind.Value;
        public bool EventRunning => EventKind.Value != 0 && Now >= EventStart.Value && Now < EventEnd.Value;
        public float EventCountdown => EventKind.Value != 0 ? Mathf.Max(0f, (float)(EventStart.Value - Now)) : 0f;
        public float MatchLength => matchLength;

        // host counters (tests / auto test)
        public int EventsStarted { get; private set; }
        public int MeteorsLaunched { get; private set; }
        public int MinesPlaced { get; private set; }
        public int MinesExploded { get; private set; }
        public int CratesSpawned { get; private set; }
        public int CratesPicked { get; private set; }
        // every machine
        public int MeteorsSeen { get; private set; }
        public int FeedLines { get; private set; }

        void Awake()
        {
            Instance = this;
            Stats = new NetworkList<PlayerStat>();
            Entities = new NetworkList<WorldEntity>();
        }

        public override void OnDestroy() { if (Instance == this) Instance = null; ClearViews(); base.OnDestroy(); }

        ExplosionSystem explosions;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Feed.Clear();
            ExplosionSystem.EffectShownKind -= OnEffectKind; ExplosionSystem.EffectShownKind += OnEffectKind;   // 2026-12-13 audio
            explosions = FindAnyObjectByType<ExplosionSystem>();
            ExplosionSystem.EffectShown -= OnEffectShown; ExplosionSystem.EffectShown += OnEffectShown;
            if (IsServer)
            {
                NetHealth.ServerDamaged += OnDamaged;
                NetHealth.ServerDied += OnDied;
                if (explosions != null) explosions.Detonated += OnAnyDetonation;
            }
        }

        public override void OnNetworkDespawn()
        {
            ExplosionSystem.EffectShownKind -= OnEffectKind; StopWorldSounds();   // 2026-12-13 audio: nothing keeps playing after the match
            NetHealth.ServerDamaged -= OnDamaged;
            NetHealth.ServerDied -= OnDied;
            if (explosions != null) explosions.Detonated -= OnAnyDetonation;
            ExplosionSystem.EffectShown -= OnEffectShown;
            ClearViews();
            ApplyWindLocally(Vector3.zero);
        }

        // ================================================================= host

        float nextMvpTry;
        float nextEventAt = -1f, eventStartLocal, eventEndLocal, nextQuake, nextHostTick, nextRoster;
        bool eventBegun, timerStarted;
        MatchEvent lastEvent = MatchEvent.None;
        ushort nextId = 1;
        readonly List<(float time, Vector3 target)> meteorPlan = new();
        readonly List<(float time, Vector3 target)> impacts = new();
        readonly Queue<ushort> chainQueue = new();
        readonly Dictionary<ulong, float> damageAcc = new();
        readonly List<NetHealth> players = new();
        Bounds mapBounds; bool boundsReady;

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) HostUpdate();
            ViewUpdate();
        }

        void HostUpdate()
        {
            var match = NetMatchState.Instance;
            if (match == null || !match.IsSpawned) return;
            if (!match.IsStarted)
            {
                // the flow starts it when it creates the players; if that was missed, the first player in the map starts it
                if (Time.time >= nextRoster) { nextRoster = Time.time + 1f; RefreshRoster(); }
                if (players.Count == 0) return;
                match.StartMatch();
            }
            if (!timerStarted)
            {
                timerStarted = true;
                float countdown = Mathf.Max(0f, CountdownSeconds);
                CountdownEnd.Value = Now + countdown;
                MatchEnd.Value = Now + countdown + matchLength;              // the 10 minutes start when the countdown ends
                nextEventAt = Time.time + countdown + firstEventDelay;
                Debug.Log($"[TFNET] director: partida de {matchLength:0} s, primer evento en {firstEventDelay:0} s");
            }
            if (Time.time >= nextRoster) { nextRoster = Time.time + 1f; RefreshRoster(); }

            if (match.IsOver)
            {
                if (EventKind.Value != 0) EndEvent();
                if (Mvp.Value == NoMvp && Time.time >= nextMvpTry) { nextMvpTry = Time.time + 1f; DecideMvp(); }
                return;
            }
            if (Now >= MatchEnd.Value) { TimeUp(match); return; }

            UpdateEvents();
            // impacts, chains and entity checks
            for (int i = impacts.Count - 1; i >= 0; i--)
                if (Time.time >= impacts[i].time) { var t = impacts[i].target; impacts.RemoveAt(i); MeteorImpact(t); }
            while (chainQueue.Count > 0) ExplodeMine(chainQueue.Dequeue());
            if (Time.time >= nextHostTick) { nextHostTick = Time.time + 0.1f; TickEntities(); }
        }

        void RefreshRoster()
        {
            players.Clear();
            foreach (var h in FindObjectsByType<NetHealth>(FindObjectsSortMode.None)) if (h.IsSpawned) players.Add(h);
            foreach (var h in players)
            {
                if (IndexOfStat(h.OwnerClientId) >= 0) continue;
                var id = h.GetComponent<PlayerIdentity>();
                Stats.Add(new PlayerStat { ClientId = h.OwnerClientId, Team = id != null ? (byte)id.Team : (byte)0 });
            }
        }

        /// <summary>Host, once, when the match is over: the MVP from the final stats (same value for every machine).</summary>
        void DecideMvp()
        {
            RefreshRoster();
            var list = new List<PlayerStat>(Stats.Count);
            foreach (var s in Stats) list.Add(s);
            int i = MatchExtrasRules.PickMvp(list);
            if (i < 0) return;
            Mvp.Value = list[i].ClientId;
            Debug.Log($"[TFNET] director: MVP {PlayerName(list[i].ClientId)} (cliente {list[i].ClientId}, equipo {(Team)list[i].Team}, puntos {MatchExtrasRules.MvpScore(list[i])}: bajas {list[i].Kills} muertes {list[i].Deaths} dano {list[i].Damage} cajas {list[i].Pickups})");
        }

        public int IndexOfStat(ulong clientId)
        {
            for (int i = 0; i < Stats.Count; i++) if (Stats[i].ClientId == clientId) return i;
            return -1;
        }

        void Edit(ulong clientId, Func<PlayerStat, PlayerStat> change)
        {
            if (clientId == NetHealth.NoAttacker) return;
            int i = IndexOfStat(clientId);
            if (i < 0) { RefreshRoster(); i = IndexOfStat(clientId); }
            if (i >= 0) Stats[i] = change(Stats[i]);
        }

        void OnDamaged(NetHealth victim, ulong attacker, float amount)
        {
            if (attacker == NetHealth.NoAttacker || amount <= 0f) return;
            HitMarkerRpc(victim.Dead.Value || victim.Health.Value <= 0f, RpcTarget.Single(attacker, RpcTargetUse.Temp));
            damageAcc.TryGetValue(attacker, out float acc);
            acc += amount; damageAcc[attacker] = acc;
            Edit(attacker, s => { s.Damage = Mathf.RoundToInt(acc); return s; });
        }

        void OnDied(NetHealth victim, ulong killer, string cause)
        {
            Edit(victim.OwnerClientId, s => { s.Deaths++; return s; });
            if (killer != NetHealth.NoAttacker) Edit(killer, s => { s.Kills++; return s; });
            byte c = cause == "espada" ? (byte)1 : cause == "caida" ? (byte)2 : (byte)0;
            FeedRpc(killer, victim.OwnerClientId, c);
        }

        void TimeUp(NetMatchState match)
        {
            int redKills = 0, blueKills = 0;
            foreach (var s in Stats) { if (s.Team == (byte)Team.Red) redKills += s.Kills; else blueKills += s.Kills; }
            var result = MatchExtrasRules.TimeUpResult(match.RedSpawners.Value, match.BlueSpawners.Value, redKills, blueKills);
            Debug.Log($"[TFNET] director: tiempo agotado (spawners {match.RedSpawners.Value}/{match.BlueSpawners.Value}, bajas {redKills}/{blueKills}) -> {result}");
            match.ServerDeclare(result, 1);
        }

        /// <summary>Host (tests / auto test): moves the time limit to <paramref name="seconds"/> from now.</summary>
        public void ServerSetTimeLeft(float seconds) { if (IsServer) MatchEnd.Value = Now + seconds; }

        // ---------------------------------------------------------------- events (host)

        /// <summary>Random events on (default). Tests turn them off; Announce still forces one.</summary>
        public static bool EventsEnabled = true;

        void UpdateEvents()
        {
            if (nextEventAt < 0f) return;
            if (!EventsEnabled && EventKind.Value == 0) return;
            if (EventKind.Value == 0)
            {
                if (Time.time >= nextEventAt - announceTime) Announce(MatchExtrasRules.Pick(Random.value, lastEvent));
                return;
            }
            if (!eventBegun && Time.time >= eventStartLocal) BeginEvent();
            if (eventBegun) RunEvent();
            if (Time.time >= eventEndLocal) EndEvent();
        }

        /// <summary>Host: announces an event now (it starts after the announce time). Tests / auto test may force one.</summary>
        public void Announce(MatchEvent e)
        {
            if (!IsServer || e == MatchEvent.None) return;
            if (EventKind.Value != 0) EndEvent();
            float dur = MatchExtrasRules.Duration(e);
            EventKind.Value = (byte)e;
            EventStart.Value = Now + announceTime; EventEnd.Value = EventStart.Value + dur;
            eventStartLocal = Time.time + announceTime; eventEndLocal = eventStartLocal + dur;
            eventBegun = false; lastEvent = e;
            if (nextEventAt < 0f) nextEventAt = Time.time;
            Debug.Log($"[TFNET] director: evento {e} anunciado (empieza en {announceTime:0} s, dura {dur:0} s)");
        }

        void BeginEvent()
        {
            eventBegun = true; EventsStarted++;
            var e = CurrentEvent;
            switch (e)
            {
                case MatchEvent.Meteors:
                    meteorPlan.Clear();
                    float span = MatchExtrasRules.Duration(e) - meteorFlight;
                    // one strip of the bridge per meteor (never all in one place), launched in a random order
                    var slots = new List<int>(); for (int i = 0; i < meteorCount; i++) slots.Add(i);
                    for (int i = slots.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (slots[i], slots[j]) = (slots[j], slots[i]); }
                    for (int i = 0; i < meteorCount; i++)
                        if (TryBridgeTarget(slots[i], meteorCount, out var t) || TryEventTarget(false, out t))
                            meteorPlan.Add((Time.time + span * (i + Random.value * 0.8f) / meteorCount, t));
                    break;
                case MatchEvent.Wind:
                    Wind.Value = MatchExtrasRules.WindAcross(BridgeAxis(), Random.value, Random.Range(-1f, 1f)) * windSpeed;
                    Debug.Log($"[TFNET] viento {Wind.Value.magnitude:0.0} m/s direccion ({Wind.Value.x:0.00}, {Wind.Value.z:0.00}); eje del puente {BridgeAxis()}, componente hacia las torres {Mathf.Abs(Vector3.Dot(Wind.Value.normalized, BridgeAxis())):0.00}");
                    break;
                case MatchEvent.Supplies:
                    for (int i = 0; i < crates; i++) SpawnCrate(i == 0);
                    break;
                case MatchEvent.Earthquake:
                    nextQuake = Time.time;
                    nextShove.Clear();
                    break;
            }
        }

        // ---------------------------------------------------------------- the bridge (wind direction, meteor zones)

        Bounds bridgeBounds; bool bridgeReady, bridgeFound;

        bool EnsureBridge()
        {
            if (bridgeReady) return bridgeFound;
            bridgeReady = true;
            var root = GameObject.Find(NetAbilityRoulette.BridgeRootName);
            var rs = root != null ? root.GetComponentsInChildren<Renderer>() : null;
            if (rs == null || rs.Length == 0) return bridgeFound = false;
            bridgeBounds = rs[0].bounds; foreach (var r in rs) bridgeBounds.Encapsulate(r.bounds);
            return bridgeFound = true;
        }

        /// <summary>Horizontal direction of the bridge (tower to tower); +Z when the bridge cannot be found.</summary>
        Vector3 BridgeAxis()
        {
            if (!EnsureBridge()) return Vector3.forward;
            return bridgeBounds.size.z >= bridgeBounds.size.x ? Vector3.forward : Vector3.right;
        }

        /// <summary>True when a point lies over the bridge (inside its horizontal bounds, a little margin).</summary>
        public bool OnBridge(Vector3 p) => EnsureBridge() && p.x >= bridgeBounds.min.x - 0.5f && p.x <= bridgeBounds.max.x + 0.5f && p.z >= bridgeBounds.min.z - 0.5f && p.z <= bridgeBounds.max.z + 0.5f;

        /// <summary>A walkable point on the bridge deck in strip <paramref name="slot"/> of <paramref name="slots"/> along it.</summary>
        bool TryBridgeTarget(int slot, int slots, out Vector3 point)
        {
            point = default;
            if (!EnsureBridge()) return false;
            Vector3 axis = BridgeAxis(), side = new Vector3(axis.z, 0f, -axis.x);
            float length = Vector3.Dot(bridgeBounds.size, new Vector3(Mathf.Abs(axis.x), 0f, Mathf.Abs(axis.z)));
            float width = Vector3.Dot(bridgeBounds.size, new Vector3(Mathf.Abs(side.x), 0f, Mathf.Abs(side.z)));
            float usable = length * 0.92f;                                         // not on the towers' doorsteps
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float along = (-0.5f + (slot + Random.Range(0.15f, 0.85f)) / slots) * usable;
                float across = Random.Range(-0.5f, 0.5f) * Mathf.Max(0f, width - 1f);
                Vector3 c = bridgeBounds.center + axis * along + side * across;
                if (Physics.Raycast(new Vector3(c.x, bridgeBounds.max.y + 15f, c.z), Vector3.down, out var hit, bridgeBounds.size.y + 30f, GroundMask, QueryTriggerInteraction.Ignore)
                    && hit.normal.y > 0.5f && hit.point.y > bridgeBounds.min.y - 0.5f)
                { point = hit.point; return true; }                               // a deck still there (holes are skipped)
            }
            return false;
        }

        // ---------------------------------------------------------------- earthquake: players lose their footing

        readonly Dictionary<ulong, float> nextShove = new();
        public int QuakeShoves { get; private set; }   // host

        void QuakeShovePlayers()
        {
            foreach (var h in players)
            {
                if (h == null || !h.IsSpawned || h.Dead.Value) continue;
                nextShove.TryGetValue(h.OwnerClientId, out float at);
                if (Time.time < at) continue;
                nextShove[h.OwnerClientId] = Time.time + Random.Range(quakeShoveEvery.x, quakeShoveEvery.y);   // each player its own rhythm
                Vector2 dir = Random.insideUnitCircle.normalized;
                float speed = Random.Range(quakeShoveSpeed.x, quakeShoveSpeed.y);
                h.ServerKnockback(new Vector3(dir.x * speed, Random.Range(quakeShoveUp.x, quakeShoveUp.y), dir.y * speed));
                QuakeShoves++;
            }
        }

        void RunEvent()
        {
            switch (CurrentEvent)
            {
                case MatchEvent.Meteors:
                    for (int i = meteorPlan.Count - 1; i >= 0; i--)
                    {
                        if (Time.time < meteorPlan[i].time) continue;
                        var target = meteorPlan[i].target; meteorPlan.RemoveAt(i);
                        Vector2 h = Random.insideUnitCircle * 0.45f;
                        Vector3 from = target + new Vector3(h.x, 1f, h.y).normalized * 48f;
                        MeteorsLaunched++;
                        Debug.Log($"[TFNET] meteorito {MeteorsLaunched} hacia ({target.x:0.0}, {target.y:0.0}, {target.z:0.0}) en el puente {OnBridge(target)}");
                        MeteorRpc(from, target, meteorFlight);
                        impacts.Add((Time.time + meteorFlight, target));
                    }
                    break;
                case MatchEvent.Earthquake:
                    QuakeShovePlayers();
                    if (Time.time < nextQuake) break;
                    nextQuake = Time.time + quakeInterval;
                    for (int k = 0; k < 2; k++)
                        if (TryEventTarget(false, out var p) && explosions != null)
                            explosions.ApplyStructureDamage(p + Vector3.down * 0.4f, quakeRadius, quakeBlockDamage);
                    break;
            }
        }

        void EndEvent()
        {
            if (CurrentEvent == MatchEvent.Wind) Wind.Value = Vector3.zero;
            meteorPlan.Clear();
            EventKind.Value = 0;
            nextEventAt = Time.time + Random.Range(eventGap.x, eventGap.y);
        }

        void MeteorImpact(Vector3 at)
        {
            if (explosions == null) return;
            // 2026-12-12 (user): a meteor kills with ONE impact (any player inside its blast, whatever the shield or guard)
            NetHealth.ExplosionDamageOverride = MeteorDamage;
            try { explosions.Detonate(at, 1.2f, null, meteorRadius, meteorBlockDamage, PushKind.Meteor); }   // host: blocks, players, push and effect
            finally { NetHealth.ExplosionDamageOverride = null; }
        }

        public int MeteorKillsHits { get; private set; }
        float MeteorDamage(NetHealth target, float byDistance)
        {
            if (byDistance <= 0f) return 0f;
            MeteorKillsHits++;
            return target.MaxHealth * 100f;
        }

        // ---------------------------------------------------------------- places on the map (host)

        static int GroundMask => LayerMask.GetMask("Block", "Environment", "Default");

        void EnsureBounds()
        {
            if (boundsReady) return;
            var map = GameObject.Find(Towerfall.Destruction.StructureSceneScanner.MapRootName);
            Renderer[] rs = map != null ? map.GetComponentsInChildren<Renderer>() : FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            if (rs.Length == 0) { mapBounds = new Bounds(Vector3.zero, new Vector3(40, 20, 160)); boundsReady = true; return; }
            mapBounds = rs[0].bounds; foreach (var r in rs) mapBounds.Encapsulate(r.bounds);
            boundsReady = true;
        }

        /// <summary>A point on a walkable surface: near a random living player (half the time when asked) or anywhere on the map.</summary>
        bool TryEventTarget(bool nearPlayer, out Vector3 point)
        {
            EnsureBounds();
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector3 xz;
                if (nearPlayer && players.Count > 0 && Random.value < 0.85f)
                {
                    var h = players[Random.Range(0, players.Count)];
                    if (h == null || h.Dead.Value) continue;
                    Vector2 o = Random.insideUnitCircle * 7f;
                    xz = h.transform.position + new Vector3(o.x, 0f, o.y);
                }
                else xz = new Vector3(Random.Range(mapBounds.min.x, mapBounds.max.x), 0f, Random.Range(mapBounds.min.z, mapBounds.max.z));
                if (Physics.Raycast(new Vector3(xz.x, mapBounds.max.y + 20f, xz.z), Vector3.down, out var hit, mapBounds.size.y + 60f, GroundMask, QueryTriggerInteraction.Ignore)
                    && hit.normal.y > 0.5f)
                { point = hit.point; return true; }
            }
            point = default; return false;
        }

        // ---------------------------------------------------------------- crates and mines (host)

        void SpawnCrate(bool nearCenter)
        {
            Vector3 at;
            // near the centre of the bridge, around the roulette (2026-12-09: the flag is gone)
            var wheel = NetAbilityRoulette.Instance != null ? NetAbilityRoulette.Instance.View : null;
            bool ok;
            if (nearCenter && wheel != null)
            {
                Vector2 o = Random.insideUnitCircle * 5f;
                Vector3 c = wheel.transform.position + new Vector3(o.x, 0f, o.y);
                ok = Physics.Raycast(c + Vector3.up * 30f, Vector3.down, out var hit, 60f, GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f;
                at = ok ? hit.point : default;
                if (!ok) ok = TryEventTarget(false, out at);
            }
            else ok = TryEventTarget(false, out at);
            if (!ok) return;
            Entities.Add(new WorldEntity { Id = nextId++, Kind = WorldEntity.Crate, Pos = at, Time = Now + crateFall, Owner = NetHealth.NoAttacker });
            CratesSpawned++;
        }

        /// <summary>Host: places a mine at the player's feet (the oldest of its mines disappears beyond the limit).</summary>
        public bool ServerPlaceMine(NetPlayerAbilities owner)
        {
            if (!IsServer || owner == null) return false;
            var match = NetMatchState.Instance;
            if (match != null && match.IsOver) return false;
            if (!Physics.Raycast(owner.transform.position + Vector3.up * 0.5f, Vector3.down, out var hit, 2.5f, GroundMask, QueryTriggerInteraction.Ignore)) return false;
            int mine = 0, oldest = -1;
            for (int i = 0; i < Entities.Count; i++)
                if (Entities[i].Kind == WorldEntity.Mine && Entities[i].Owner == owner.OwnerClientId) { mine++; if (oldest < 0) oldest = i; }
            int limit = owner.InfiniteMines ? PowerupCatalog.InfiniteMinesLimit : minesPerPlayer;   // 2026-12-12 roulette: infinite mines
            if (mine >= limit && oldest >= 0) Entities.RemoveAt(oldest);
            Entities.Add(new WorldEntity { Id = nextId++, Kind = WorldEntity.Mine, Team = owner.TeamByte, Owner = owner.OwnerClientId, Pos = hit.point, Time = Now + mineArm });
            MinesPlaced++;
            Debug.Log($"[TFNET] mina del jugador {owner.OwnerClientId + 1} en {hit.point:F1}");
            return true;
        }

        void TickEntities()
        {
            bool groundCheck = Time.frameCount % 5 == 0;
            for (int i = Entities.Count - 1; i >= 0; i--)
            {
                var e = Entities[i];
                if (e.Kind == WorldEntity.Crate)
                {
                    if (Now > e.Time + crateLife) { Entities.RemoveAt(i); continue; }
                    if (Now < e.Time) continue;                         // still falling
                    if (groundCheck && !Grounded(e.Pos))
                    {
                        if (Physics.Raycast(e.Pos + Vector3.up * 0.2f, Vector3.down, out var hit, 80f, GroundMask, QueryTriggerInteraction.Ignore))
                        { e.Pos = hit.point; e.Time = Now + 0.6f; Entities[i] = e; }
                        else Entities.RemoveAt(i);
                        continue;
                    }
                    var taker = LivingPlayerNear(e.Pos, pickupRadius, null);
                    if (taker != null)
                    {
                        var pw = taker.GetComponent<NetPowerups>();
                        var p = pw != null ? pw.ServerGrantRandom() : Powerup.Heal;
                        Edit(taker.OwnerClientId, s => { s.Pickups++; return s; });
                        CratesPicked++;
                        Entities.RemoveAt(i);
                        PickupRpc(taker.OwnerClientId, (byte)p, e.Pos);
                    }
                }
                else if (e.Kind == WorldEntity.Mine)
                {
                    if (Now > e.Time + mineLife || (groundCheck && !Grounded(e.Pos))) { Entities.RemoveAt(i); continue; }
                    if (Now < e.Time) continue;                         // arming
                    if (LivingPlayerNear(e.Pos, mineTrigger, (Team)e.Team) != null) ExplodeMine(e.Id);
                }
            }
        }

        static bool Grounded(Vector3 p) => Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, 0.9f, GroundMask, QueryTriggerInteraction.Ignore);

        /// <summary>A living player within <paramref name="radius"/> (feet or chest); when <paramref name="enemyOf"/> is set, only its enemies.</summary>
        NetHealth LivingPlayerNear(Vector3 p, float radius, Team? enemyOf)
        {
            float r2 = radius * radius;
            foreach (var h in players)
            {
                if (h == null || !h.IsSpawned || h.Dead.Value) continue;
                if (enemyOf.HasValue) { var id = h.GetComponent<PlayerIdentity>(); if (id != null && id.Team == enemyOf.Value) continue; }
                Vector3 feet = h.transform.position;
                if ((feet - p).sqrMagnitude < r2 || (feet + Vector3.up * 1f - p).sqrMagnitude < r2) return h;
            }
            return null;
        }

        void OnAnyDetonation(Vector3 center, float radius, float impulse)
        {
            for (int i = 0; i < Entities.Count; i++)
            {
                var e = Entities[i];
                if (e.Kind == WorldEntity.Mine && (e.Pos - center).sqrMagnitude < (radius + 0.3f) * (radius + 0.3f) && !chainQueue.Contains(e.Id))
                    chainQueue.Enqueue(e.Id);
            }
        }

        void ExplodeMine(ushort id)
        {
            int i = -1;
            for (int k = 0; k < Entities.Count; k++) if (Entities[k].Id == id) { i = k; break; }
            if (i < 0) return;
            var e = Entities[i];
            Entities.RemoveAt(i);
            MinesExploded++;
            Transform ownerRoot = null;
            foreach (var h in players) if (h != null && h.OwnerClientId == e.Owner) { ownerRoot = h.transform; break; }
            Vector3 at = e.Pos + Vector3.up * 0.3f;
            var team = (Team)e.Team;
            NetHealth.ExplosionDamageOverride = (h, dmg) =>
            {
                var hid = h.GetComponent<PlayerIdentity>();
                return hid != null && hid.Team == team ? 0f : mineDamage;     // the owner's team is spared
            };
            float used = mineRadius;
            try { if (explosions != null) { explosions.Detonate(at, 1.3f, ownerRoot, mineRadius, mineBlockDamage, PushKind.Mine); used = explosions.LastRadius; } }
            finally { NetHealth.ExplosionDamageOverride = null; }
            ExplosionFxRpc(at, used);
            Debug.Log($"[TFNET] mina del jugador {e.Owner + 1} explota en {at:F1}");
        }

        // ================================================================= every machine: messages

        /// <summary>One line of the kill feed / pickups (local, newest last).</summary>
        public struct FeedLine { public string Text; public float Time; }
        public static readonly List<FeedLine> Feed = new();

        /// <summary>The player's chosen name (waiting room), "Jugador N" without one.</summary>
        public static string PlayerName(ulong clientId) => clientId == NetHealth.NoAttacker ? "" : PlayerNames.Get(clientId);

        string Colored(ulong clientId)
        {
            int i = IndexOfStat(clientId);
            string col = i >= 0 && Stats[i].Team == (byte)Team.Blue ? "#6aa8ff" : "#ff6a5a";
            return $"<color={col}>{PlayerName(clientId)}</color>";
        }

        void AddFeed(string text)
        {
            Feed.Add(new FeedLine { Text = text, Time = Time.unscaledTime });
            if (Feed.Count > 6) Feed.RemoveAt(0);
            FeedLines++;
        }

        /// <summary>On the attacker's machine: time of its last hit on an enemy (HUD hit marker) and whether it was lethal.</summary>
        public static float LastHitTime = -10f; public static bool LastHitLethal;
        public static int HitMarkers { get; private set; }

        [Rpc(SendTo.SpecifiedInParams)]
        void HitMarkerRpc(bool lethal, RpcParams p) { LastHitTime = Time.unscaledTime; LastHitLethal = lethal; HitMarkers++; }

        [Rpc(SendTo.Everyone)]
        void FeedRpc(ulong killer, ulong victim, byte cause)
        {
            string how = cause == 1 ? "con la espada" : cause == 2 ? "al vacío" : "con una explosión";
            if (killer == NetHealth.NoAttacker)
                AddFeed(cause == 2 ? $"{Colored(victim)} cae al vacío" : $"{Colored(victim)} ha caido");
            else
                AddFeed(cause == 2 ? $"{Colored(killer)} lanza al vacío a {Colored(victim)}" : $"{Colored(killer)} elimina a {Colored(victim)} {how}");
        }

        [Rpc(SendTo.Everyone)]
        void PickupRpc(ulong clientId, byte powerup, Vector3 at)
        {
            Towerfall.Audio.Sfx.Play("crate_open", at);
            AddFeed($"{Colored(clientId)} abre un suministro: {PowerupCatalog.Name((Powerup)powerup)}");
            NetFx.Burst(at + Vector3.up * 0.6f, PowerupColor((Powerup)powerup), 40, 7f, 0.22f);
        }

        public static Color PowerupColor(Powerup p) => p switch
        {
            Powerup.FastBazooka => new Color(1f, 0.62f, 0.25f), Powerup.FastBombs => new Color(1f, 0.42f, 0.32f),
            Powerup.Shield => new Color(0.45f, 0.75f, 1f), Powerup.Speed => new Color(0.5f, 1f, 0.55f),
            Powerup.BigBlast => new Color(1f, 0.85f, 0.3f), Powerup.SuperJump => new Color(0.75f, 0.55f, 1f),
            _ => new Color(1f, 0.4f, 0.55f),
        };

        [Rpc(SendTo.NotServer)]
        void ExplosionFxRpc(Vector3 at, float radius)
        {
            ExplosionSystem.EffectKindHint = PushKind.Mine;
            if (explosions == null) explosions = FindAnyObjectByType<ExplosionSystem>();
            if (explosions != null) explosions.PlayEffect(at, radius);
        }

        [Rpc(SendTo.Everyone)]
        void MeteorRpc(Vector3 from, Vector3 to, float flight)
        {
            MeteorsSeen++;
            var view = MeteorView();
            meteors.Add(new Meteor { From = from, To = to, Start = Time.time, Flight = flight, View = view, Marker = MarkerView(to), Whistle = view != null ? Towerfall.Audio.Sfx.Loop("meteor_fall", view.transform) : null });
        }

        // ================================================================= every machine: views

        struct Meteor { public Vector3 From, To; public float Start, Flight; public GameObject View, Marker; public Towerfall.Audio.SfxHandle Whistle; }
        readonly Stack<GameObject> markerPool = new();
        public int MarkersShown { get; private set; }

        /// <summary>Warning on the ground where a meteor will land (flat red disc that grows and blinks during the fall).</summary>
        GameObject MarkerView(Vector3 at)
        {
            var lib = NetFx.Lib;
            GameObject go = markerPool.Count > 0 ? markerPool.Pop() : null;
            if (go == null)
            {
                go = new GameObject("MeteorMarker");
                NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.additive : null, new Color(1f, 0.25f, 0.1f, 0.55f), go.transform, Vector3.zero, new Vector3(1f, 0.01f, 1f));
            }
            go.transform.position = at + Vector3.up * 0.06f;
            go.transform.localScale = Vector3.one * 0.5f;
            go.SetActive(true);
            MarkersShown++;
            return go;
        }
        readonly List<Meteor> meteors = new();
        readonly Stack<GameObject> meteorPool = new();
        readonly Dictionary<ushort, GameObject> views = new();
        readonly HashSet<ushort> seen = new();
        readonly List<ushort> toRemove = new();
        ParticleSystem windFx;

        void ViewUpdate()
        {
            // meteors
            for (int i = meteors.Count - 1; i >= 0; i--)
            {
                var m = meteors[i];
                float t = (Time.time - m.Start) / m.Flight;
                if (t >= 1f)
                {
                    if (!IsServer)
                    {
                        if (explosions == null) explosions = FindAnyObjectByType<ExplosionSystem>();
                        ExplosionSystem.EffectKindHint = PushKind.Meteor;
                        if (explosions != null) explosions.PlayEffect(m.To, meteorRadius);
                    }
                    m.Whistle?.Stop(0.05f);
                    if (m.View != null) { m.View.SetActive(false); meteorPool.Push(m.View); }
                    if (m.Marker != null) { m.Marker.SetActive(false); markerPool.Push(m.Marker); }
                    meteors.RemoveAt(i);
                    continue;
                }
                if (m.View != null) m.View.transform.position = Vector3.LerpUnclamped(m.From, m.To, t * t * 0.4f + t * 0.6f);
                if (m.Marker != null)
                {
                    float size = Mathf.Lerp(1f, meteorRadius * 2f, t);                  // grows to the blast size
                    m.Marker.transform.localScale = new Vector3(size, 1f, size);
                    m.Marker.SetActive(Mathf.Repeat(Time.time * (4f + 8f * t), 1f) < 0.65f);   // blinks faster as it comes
                }
            }

            // entities (mines, crates)
            seen.Clear();
            if (Entities != null)
                foreach (var e in Entities)
                {
                    seen.Add(e.Id);
                    if (!views.TryGetValue(e.Id, out var go) || go == null) { views[e.Id] = go = BuildView(e); EntitySoundNew(e, go); }
                    PlaceView(go, e);
                    EntitySoundTick(e, go);
                }
            toRemove.Clear();
            foreach (var kv in views) if (!seen.Contains(kv.Key)) toRemove.Add(kv.Key);
            foreach (var id in toRemove)
            {
                var go = views[id];
                if (go != null) { EntitySoundGone(id, go.transform.position); NetFx.Burst(go.transform.position + Vector3.up * 0.3f, new Color(1f, 0.85f, 0.5f), 16, 4f); Destroy(go); }
                views.Remove(id);
            }

            // events everyone feels
            bool running = EventRunning;
            EventSounds(running);
            if (running && CurrentEvent == MatchEvent.Earthquake) NetFx.Shake(QuakeCameraShake, 0.2f);   // the ground shakes
            ApplyWindLocally(running && CurrentEvent == MatchEvent.Wind ? Wind.Value : Vector3.zero);
        }

        // ================================================================= 2026-12-13: sounds of the world (every machine)

        readonly Dictionary<ushort, Towerfall.Audio.SfxHandle> flutter = new();
        readonly HashSet<ushort> armedHeard = new(), mineIds = new();
        Towerfall.Audio.SfxHandle quakeLoop, windLoop, ambLoop;
        float nextCrack, nextCreak;
        public static int MineFizzles { get; private set; }

        void EntitySoundNew(WorldEntity e, GameObject go)
        {
            double now = Now;
            if (e.Kind == WorldEntity.Mine)
            {
                mineIds.Add(e.Id);
                if (e.Time - now > -0.5) Towerfall.Audio.Sfx.Play("mine_place", e.Pos);     // only a fresh one (not when joining late)
                else armedHeard.Add(e.Id);
            }
            else if (e.Kind == WorldEntity.Crate && e.Time > now) flutter[e.Id] = Towerfall.Audio.Sfx.Loop("crate_flutter", go.transform);
        }

        void EntitySoundTick(WorldEntity e, GameObject go)
        {
            double now = Now;
            if (e.Kind == WorldEntity.Mine && now >= e.Time && armedHeard.Add(e.Id)) Towerfall.Audio.Sfx.Play("mine_arm", e.Pos);
            if (e.Kind == WorldEntity.Crate && now >= e.Time && flutter.TryGetValue(e.Id, out var h))
            {
                h?.Stop(0.1f); flutter.Remove(e.Id);
                Towerfall.Audio.Sfx.Play("crate_land", e.Pos);
            }
        }

        void EntitySoundGone(ushort id, Vector3 at)
        {
            if (flutter.TryGetValue(id, out var h)) { h?.Stop(0f); flutter.Remove(id); }
            armedHeard.Remove(id);
            // a mine that vanishes without its explosion (oldest one replaced, expired): a short electric fizzle
            if (mineIds.Remove(id) && Time.time - lastMineBlast > 0.3f) { MineFizzles++; Towerfall.Audio.Sfx.Play("mine_fizzle", at); }
        }
        float lastMineBlast = -10f;
        void OnEffectKind(Vector3 at, float r, PushKind k) { if (k == PushKind.Mine) lastMineBlast = Time.time; }

        void EventSounds(bool running)
        {
            var e = CurrentEvent;
            // earthquake: a deep rumble that follows the event, cracks around the listener, a gradual end
            bool quake = running && e == MatchEvent.Earthquake;
            if (quake && !(quakeLoop?.Playing ?? false)) quakeLoop = Towerfall.Audio.Sfx.Loop("quake_rumble", null, default, 0.2f, true);
            if (quakeLoop != null && quakeLoop.Playing)
            {
                if (!quake) { quakeLoop.Stop(1.5f); quakeLoop = null; }
                else
                {
                    float t = (float)(Now - EventStart.Value), left = (float)(EventEnd.Value - Now);
                    quakeLoop.SetVolume(Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01(left / 1.2f + 0.2f));
                    if (Time.time >= nextCrack)
                    {
                        nextCrack = Time.time + Random.Range(0.35f, 0.8f);
                        var cam = Camera.main;
                        if (cam != null) Towerfall.Audio.Sfx.Play("quake_crack", cam.transform.position + new Vector3(Random.Range(-18f, 18f), Random.Range(-4f, 6f), Random.Range(-18f, 18f)));
                    }
                }
            }
            // wind: gusts rise and fall, panned to where it blows from
            bool windy = running && e == MatchEvent.Wind;
            if (windy && !(windLoop?.Playing ?? false)) windLoop = Towerfall.Audio.Sfx.Loop("wind_loop", null, default, 0.1f, true);
            if (windLoop != null && windLoop.Playing)
            {
                if (!windy) { windLoop.Stop(2f); windLoop = null; }
                else
                {
                    float t = (float)(Now - EventStart.Value);
                    windLoop.SetVolume(Mathf.Clamp01(t / 2f) * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.3f)));
                    var cam = Camera.main;
                    if (cam != null && Wind.Value.sqrMagnitude > 0.01f) windLoop.SetPan(-Vector3.Dot(Wind.Value.normalized, cam.transform.right) * 0.6f);
                }
            }
            // ambience: a soft outdoor wind and an occasional creak of the forts
            bool inMatch = NetMatchState.Instance == null || !NetMatchState.Instance.IsOver;
            if (inMatch && !(ambLoop?.Playing ?? false)) ambLoop = Towerfall.Audio.Sfx.Loop("amb_wind", null, default, 1f, true);
            if (!inMatch && ambLoop != null) { ambLoop.Stop(2f); ambLoop = null; }
            if (inMatch && Time.time >= nextCreak)
            {
                nextCreak = Time.time + Random.Range(14f, 30f);
                var cam = Camera.main;
                if (cam != null) Towerfall.Audio.Sfx.Play("amb_creak", cam.transform.position + new Vector3(Random.Range(-25f, 25f), Random.Range(-3f, 8f), Random.Range(-25f, 25f)));
            }
        }

        void StopWorldSounds()
        {
            quakeLoop?.Stop(0f); windLoop?.Stop(0f); ambLoop?.Stop(0f); quakeLoop = windLoop = ambLoop = null;
            foreach (var kv in flutter) kv.Value?.Stop(0f);
            flutter.Clear();
            for (int i = 0; i < meteors.Count; i++) meteors[i].Whistle?.Stop(0f);
        }

        void ApplyWindLocally(Vector3 wind)
        {
            var me = PlayerRegistry.Local;
            var pc = me != null ? me.GetComponent<PrototypePlayerController>() : null;
            if (pc != null) pc.WindVelocity = wind;
            // streaks around the local camera
            bool on = wind.sqrMagnitude > 0.01f;
            if (on && windFx == null) windFx = CreateWindFx();
            if (windFx == null) return;
            var cam = Camera.main;
            if (cam != null) windFx.transform.position = cam.transform.position - wind.normalized * 8f;
            if (on) windFx.transform.rotation = Quaternion.LookRotation(wind.normalized);
            var em = windFx.emission; em.enabled = on;
        }

        ParticleSystem CreateWindFx()
        {
            var lib = NetFx.Lib; if (lib == null || lib.additive == null) return null;
            var go = new GameObject("NetFx_Wind");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.startLifetime = 1.2f; main.startSpeed = 18f; main.startSize = 0.06f;
            main.maxParticles = 200; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(1f, 1f, 1f, 0.35f);
            var em = ps.emission; em.rateOverTime = 110f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(18f, 8f, 1f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.additive; r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 6f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        static void OnEffectShown(Vector3 at, float radius)
        {
            ShakeNear(at, radius);
            // embers and dust on top of the explosion mesh effect
            NetFx.Burst(at, new Color(1f, 0.55f, 0.15f), 14 + Mathf.RoundToInt(radius * 5f), 3f + radius * 1.6f, 0.22f);
            NetFx.Burst(at, new Color(0.55f, 0.5f, 0.45f), 10, 2f + radius, 0.4f);
        }

        static void ShakeNear(Vector3 at, float range)
        {
            var cam = Camera.main; if (cam == null) return;
            float d = Vector3.Distance(cam.transform.position, at);
            if (d < range * 4f) NetFx.Shake(0.25f * (1f - d / (range * 4f)) + 0.03f, 0.35f);
        }

        GameObject MeteorView()
        {
            var lib = NetFx.Lib;
            GameObject go = meteorPool.Count > 0 ? meteorPool.Pop() : null;
            if (go == null)
            {
                go = new GameObject("Meteor");
                NetFx.Shape(PrimitiveType.Sphere, lib != null ? lib.glow : null, new Color(1f, 0.45f, 0.1f), go.transform, Vector3.zero, Vector3.one * 1.4f);
                NetFx.Shape(PrimitiveType.Sphere, lib != null ? lib.additive : null, new Color(1f, 0.6f, 0.2f, 0.5f), go.transform, Vector3.zero, Vector3.one * 2.4f);
                NetFx.Trail(go, new Color(1f, 0.5f, 0.15f, 0.9f), 1.6f, 0.6f);
            }
            var tr = go.GetComponent<TrailRenderer>(); if (tr != null) tr.Clear();
            go.SetActive(true);
            return go;
        }

        GameObject BuildView(WorldEntity e)
        {
            var lib = NetFx.Lib;
            var root = new GameObject(e.Kind == WorldEntity.Mine ? $"Mine_{e.Id}" : $"Crate_{e.Id}");
            if (e.Kind == WorldEntity.Mine)
            {
                Color team = e.Team == (byte)Team.Blue ? new Color(0.3f, 0.55f, 1f) : new Color(1f, 0.3f, 0.25f);
                NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.lit : null, new Color(0.18f, 0.18f, 0.2f), root.transform, new Vector3(0, 0.06f, 0), new Vector3(0.6f, 0.06f, 0.6f));
                NetFx.Shape(PrimitiveType.Sphere, lib != null ? lib.glow : null, team, root.transform, new Vector3(0, 0.14f, 0), new Vector3(0.16f, 0.1f, 0.16f)).name = "Light";
            }
            else
            {
                var box = NetFx.Shape(PrimitiveType.Cube, lib != null ? lib.lit : null, new Color(0.55f, 0.38f, 0.2f), root.transform, new Vector3(0, 0.45f, 0), Vector3.one * 0.9f);
                NetFx.Shape(PrimitiveType.Cube, lib != null ? lib.glow : null, new Color(1f, 0.85f, 0.3f), box.transform, Vector3.zero, new Vector3(1.04f, 0.18f, 1.04f));
                var chute = NetFx.Shape(PrimitiveType.Sphere, lib != null ? lib.lit : null, new Color(0.95f, 0.95f, 0.9f), root.transform, new Vector3(0, 3.2f, 0), new Vector3(3f, 1.1f, 3f));
                chute.name = "Chute";
                for (int k = 0; k < 4; k++)                          // strings from the box corners to the canopy rim
                {
                    float sx = k % 2 == 0 ? 1f : -1f, sz = k < 2 ? 1f : -1f;
                    Vector3 a0 = new Vector3(0.42f * sx, 0.9f, 0.42f * sz), a1 = chute.transform.localPosition + new Vector3(1.25f * sx, -0.25f, 1.25f * sz);
                    var str = NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.lit : null, new Color(0.85f, 0.85f, 0.8f), root.transform, Vector3.zero, Vector3.one);
                    str.name = "String";
                    str.transform.localPosition = (a0 + a1) * 0.5f;
                    str.transform.localRotation = Quaternion.FromToRotation(Vector3.up, a1 - a0);
                    str.transform.localScale = new Vector3(0.03f, (a1 - a0).magnitude * 0.5f, 0.03f);
                }
                var beam = NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.additive : null, new Color(1f, 0.85f, 0.3f, 0.35f), root.transform, new Vector3(0, 12f, 0), new Vector3(0.5f, 12f, 0.5f));
                beam.name = "Beam";
            }
            return root;
        }

        void PlaceView(GameObject go, WorldEntity e)
        {
            double now = Now;
            if (e.Kind == WorldEntity.Mine)
            {
                go.transform.position = e.Pos;
                var light = go.transform.Find("Light");
                if (light != null)
                {
                    float rate = now < e.Time ? 2f : 5f;               // faster once armed
                    light.gameObject.SetActive(Mathf.Repeat((float)now * rate, 1f) < 0.5f);
                }
                return;
            }
            float left = (float)(e.Time - now);
            bool falling = left > 0f;
            go.transform.position = e.Pos + Vector3.up * (falling ? left / crateFall * 35f : 0f);
            go.transform.rotation = Quaternion.Euler(0f, (float)now * (falling ? 20f : 40f), 0f);
            foreach (Transform c in go.transform) if (c.name == "Chute" || c.name == "String") c.gameObject.SetActive(falling);
            var beam = go.transform.Find("Beam"); if (beam != null) beam.gameObject.SetActive(!falling);
        }

        void ClearViews()
        {
            foreach (var kv in views) if (kv.Value != null) Destroy(kv.Value);
            views.Clear();
            foreach (var m in meteors) { if (m.View != null) Destroy(m.View); if (m.Marker != null) Destroy(m.Marker); }
            while (markerPool.Count > 0) { var g = markerPool.Pop(); if (g != null) Destroy(g); }
            meteors.Clear();
            while (meteorPool.Count > 0) { var g = meteorPool.Pop(); if (g != null) Destroy(g); }
            if (windFx != null) Destroy(windFx.gameObject);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Feed.Clear(); LastHitTime = -10f; HitMarkers = 0; EventsEnabled = true; }
    }
}
