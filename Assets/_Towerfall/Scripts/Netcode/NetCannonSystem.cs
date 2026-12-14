using System;
using System.Collections.Generic;
using Towerfall.Destruction;
using Towerfall.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>State of one cannon, synchronised by the host (angles in tenths of a degree, power in percent).</summary>
    public struct CannonState : INetworkSerializable, IEquatable<CannonState>
    {
        public ulong Occupant;
        public short Yaw, Elevation;
        public byte Power;
        public double CooldownEnd;
        public bool Disabled;
        public int Shots;
        /// <summary>2026-12-12: where the cannon stands now (its slabs' bottom); it moves when it loses its support.</summary>
        public Vector3 Feet;
        /// <summary>Server time at which a falling cannon lands (it cannot be entered before).</summary>
        public double LandAt;
        public int Falls;

        public float YawDegrees => Yaw * 0.1f;
        public float ElevationDegrees => Elevation * 0.1f;
        public float Power01 => Power * 0.01f;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Occupant); s.SerializeValue(ref Yaw); s.SerializeValue(ref Elevation); s.SerializeValue(ref Power);
            s.SerializeValue(ref CooldownEnd); s.SerializeValue(ref Disabled); s.SerializeValue(ref Shots);
            s.SerializeValue(ref Feet); s.SerializeValue(ref LandAt); s.SerializeValue(ref Falls);
        }

        public bool Equals(CannonState o) => Occupant == o.Occupant && Yaw == o.Yaw && Elevation == o.Elevation && Power == o.Power
                                             && CooldownEnd == o.CooldownEnd && Disabled == o.Disabled && Shots == o.Shots
                                             && Feet == o.Feet && LandAt == o.LandAt && Falls == o.Falls;
    }

    /// <summary>
    /// The eight launch cannons (2026-12-12), on PF_NetMatch, host-authoritative. Every machine places the eight views
    /// (CannonRules.Spots) when the match object spawns and draws them from the synchronised list. The host alone:
    /// accepts a player into a cannon (its own team, close enough, alive, cannon free and working, match running; the
    /// first request wins), takes the occupant aim (clamped), validates a shot (occupant, cooldown, alive, running),
    /// computes the launch from its own numbers and orders the occupant's machine to fly (the owner simulates its body
    /// as always), frees the cannon and starts its 5 s reload. It ejects occupants that die, leave or are still inside
    /// when the match ends, and watches the tiles under each cannon (DestructionAuthority graph). 2026-12-12: when they give
    /// way the cannon (with its slabs) FALLS to the next floor below and keeps working there (its occupant is thrown out);
    /// only a cannon that falls into the void is lost for the rest of the match.
    /// </summary>
    public sealed class NetCannonSystem : NetworkBehaviour
    {
        public const ulong NoOccupant = ulong.MaxValue;
        [SerializeField] GameObject viewPrefab;          // PF_Cannon (render + one box collider)

        public NetworkList<CannonState> States;
        public static NetCannonSystem Instance { get; private set; }
        public readonly CannonView[] Views = new CannonView[CannonRules.Count];

        double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;

        // host bookkeeping (tests / auto test)
        public int Entries { get; private set; }
        public int Refusals { get; private set; }
        public int ShotsFired { get; private set; }
        public int Ejections { get; private set; }
        /// <summary>Host: graph nodes of the roof tiles under cannon i (null until the graph exists).</summary>
        public int[] SupportNodes(int i) => support != null ? support[i] : null;
        public int SupportTilesFound(int i) => support != null && support[i] != null ? support[i].Length : -1;
        public int SupportIntact(int i) { if (support == null || support[i] == null || auth == null || auth.Graph == null) return -1; int n = 0; foreach (int node in support[i]) if (auth.Graph.IsIntact(node)) n++; return n; }

        int[][] support; DestructionAuthority auth;
        float nextCheck, nextSupport;

        void Awake() { Instance = this; States = new NetworkList<CannonState>(); }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (IsServer && States.Count == 0)
                for (int i = 0; i < CannonRules.Count; i++)
                    States.Add(new CannonState { Occupant = NoOccupant, Yaw = (short)Mathf.RoundToInt(CannonRules.Spots[i].RestYaw * 10f), Elevation = 300, Power = (byte)Mathf.RoundToInt(CannonRules.DefaultPower * 100f), Feet = CannonRules.Spots[i].Feet });
            PlaceViews();
        }

        public override void OnNetworkDespawn()
        {
            for (int i = 0; i < Views.Length; i++) { if (Views[i] != null) Destroy(Views[i].gameObject); Views[i] = null; }
        }

        void PlaceViews()
        {
            if (viewPrefab == null) return;
            for (int i = 0; i < CannonRules.Count; i++)
            {
                if (Views[i] != null) continue;
                var go = Instantiate(viewPrefab, FeetOf(i), Quaternion.identity);
                go.name = $"Canon_{i}_{CannonRules.Spots[i].Name.Replace(' ', '_')}";
                Views[i] = go.GetComponent<CannonView>();
                if (Views[i] != null) Views[i].Init(i);
            }
        }

        // ------------------------------------------------------------------ queries (any machine)

        public bool Ready => IsSpawned && States != null && States.Count == CannonRules.Count;
        public CannonState State(int i) => States[i];
        /// <summary>Where cannon i stands now (2026-12-12: it can fall to another floor).</summary>
        public Vector3 FeetOf(int i) => Ready && States[i].Feet != Vector3.zero ? States[i].Feet : CannonRules.Spots[i].Feet;
        /// <summary>True while cannon i is falling to its new place.</summary>
        public bool Falling(int i) => Ready && Now < States[i].LandAt;

        /// <summary>
        /// Where the occupant of cannon i is put when it leaves: the approved exit point (beside the slabs, towards the
        /// pyramid) moved with the cannon; if there is no floor there now, on the slabs themselves.
        /// </summary>
        public Vector3 ExitOf(int i)
        {
            var spot = CannonRules.Spots[i];
            Vector3 feet = FeetOf(i), exit = feet + (spot.Exit - spot.Feet);
            if (Physics.Raycast(exit + Vector3.up * 2f, Vector3.down, out var h, 4f, FloorMask, QueryTriggerInteraction.Ignore) && !IsCannon(h.collider))
                return h.point + Vector3.up * 0.05f;
            Vector3 side = (spot.Exit - spot.Feet); side.y = 0f;
            return CannonRules.Mount(feet) + side.normalized * 1.1f + Vector3.up * 0.05f;
        }

        static int FloorMask => ~LayerMask.GetMask("Player", "Projectile", "Trigger", "Debris");
        static bool IsCannon(Collider c) => c != null && c.GetComponentInParent<CannonView>() != null;
        public int Relocations { get; private set; }     // host
        public int LostInVoid { get; private set; }      // host

        /// <summary>Index of the cannon occupied by <paramref name="clientId"/>, -1 if none.</summary>
        public int IndexOf(ulong clientId)
        {
            if (!Ready) return -1;
            for (int i = 0; i < States.Count; i++) if (States[i].Occupant == clientId) return i;
            return -1;
        }

        static bool MatchRunning => NetMatchState.Instance != null && NetMatchState.Instance.IsSpawned && !NetMatchState.Instance.IsOver && !NetMatchDirector.CountdownActive;

        // ------------------------------------------------------------------ requests (any machine -> host)

        public void RequestEnter(int index) { if (IsSpawned) EnterRpc(index); }
        public void RequestExit(int index) { if (IsSpawned) ExitRpc(index); }
        public void SendAim(int index, float yaw, float elevation, float power01) { if (IsSpawned) AimRpc(index, Pack(yaw), PackElevation(elevation), PackPower(power01)); }
        public void RequestFire(int index, float yaw, float elevation, float power01) { if (IsSpawned) FireRpc(index, Pack(yaw), PackElevation(elevation), PackPower(power01)); }

        static short Pack(float yaw) => (short)Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) * 10f);
        static short PackElevation(float e) => (short)Mathf.RoundToInt(CannonRules.ClampElevation(e) * 10f);
        static byte PackPower(float p) => (byte)Mathf.RoundToInt(CannonRules.ClampPower(p) * 100f);

        /// <summary>On the asking machine: the host refused (reason in Spanish).</summary>
        public static event Action<string> Refused;

        bool PlayerOf(ulong clientId, out NetHealth health, out PlayerIdentity identity)
        {
            health = null; identity = null;
            if (NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(clientId, out var c) || c.PlayerObject == null) return false;
            health = c.PlayerObject.GetComponent<NetHealth>(); identity = c.PlayerObject.GetComponent<PlayerIdentity>();
            return health != null && identity != null;
        }

        [Rpc(SendTo.Server)]
        void EnterRpc(int index, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            string why;
            if (index < 0 || index >= CannonRules.Count || !Ready) why = "Ese canon no existe.";
            else if (!PlayerOf(sender, out var health, out var id)) why = "Jugador no encontrado.";
            else
            {
                var s = States[index];
                Vector3 p = id.transform.position, f = FeetOf(index);
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(f.x, f.z));
                if (Mathf.Abs(p.y - f.y) > 3f) d = float.MaxValue;
                why = CannonRules.EnterBlocker(index, id.Team, !health.Dead.Value, MatchRunning, s.Disabled, s.Occupant != NoOccupant, IndexOf(sender) >= 0, d, CannonRules.EnterRangeHost);
                if (why == null && Now < s.LandAt) why = "El canon esta cayendo.";
                if (why == null)
                {
                    s.Occupant = sender;
                    States[index] = s;
                    Entries++;
                    Debug.Log($"[TFNET] canon {index} ({CannonRules.Spots[index].Name}): entra el jugador {sender + 1}");
                    return;
                }
            }
            Refusals++;
            Debug.Log($"[TFNET] canon {index}: entrada rechazada al jugador {sender + 1}: {why}");
            RefusedRpc(why, RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void RefusedRpc(string reason, RpcParams rpcParams) => Refused?.Invoke(reason);

        [Rpc(SendTo.Server)]
        void ExitRpc(int index, RpcParams rpcParams = default)
        {
            if (index < 0 || index >= CannonRules.Count || !Ready) return;
            if (States[index].Occupant != rpcParams.Receive.SenderClientId) return;
            Free(index, "sale");
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        void AimRpc(int index, short yaw, short elevation, byte power, RpcParams rpcParams = default)
        {
            if (index < 0 || index >= CannonRules.Count || !Ready) return;
            var s = States[index];
            if (s.Occupant != rpcParams.Receive.SenderClientId || s.Disabled) return;
            short y = (short)Mathf.Clamp(yaw, 0, 3599), e = (short)Mathf.Clamp(elevation, CannonRules.MinElevation * 10f, CannonRules.MaxElevation * 10f);
            byte pw = (byte)Mathf.Min(power, (byte)100);
            if (s.Yaw == y && s.Elevation == e && s.Power == pw) return;
            s.Yaw = y; s.Elevation = e; s.Power = pw;
            States[index] = s;
        }

        [Rpc(SendTo.Server)]
        void FireRpc(int index, short yaw, short elevation, byte power, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (index < 0 || index >= CannonRules.Count || !Ready) return;
            var s = States[index];
            bool found = PlayerOf(sender, out var health, out var id);
            string why = CannonRules.FireBlocker(s.Occupant == sender && found, found && !health.Dead.Value, MatchRunning, s.Disabled, Now, s.CooldownEnd);
            if (why != null) { Refusals++; RefusedRpc(why, RpcTarget.Single(sender, RpcTargetUse.Temp)); return; }
            // the host's own numbers, clamped: what the client sent is only a wish
            float y = Mathf.Repeat(yaw * 0.1f, 360f), e = CannonRules.ClampElevation(elevation * 0.1f), p = CannonRules.ClampPower(power * 0.01f);
            var spot = CannonRules.Spots[index];
            Vector3 start = CannonRules.LaunchCentre(FeetOf(index), y, e), v = CannonRules.Velocity(y, e, p);
            s.Yaw = Pack(y); s.Elevation = PackElevation(e); s.Power = PackPower(p);
            s.Occupant = NoOccupant; s.CooldownEnd = Now + CannonRules.Cooldown; s.Shots++;
            States[index] = s;
            ShotsFired++;
            var user = id.GetComponent<NetCannonUser>();
            if (user != null) user.Launch(start, v, index);
            Debug.Log($"[TFNET] canon {index} ({spot.Name}): dispara al jugador {sender + 1} (rumbo {y:0.0}, elevacion {e:0.0}, potencia {p * 100f:0} % = {v.magnitude:0.0} m/s) desde {start:F1}");
        }

        void Free(int index, string why)
        {
            var s = States[index];
            if (s.Occupant == NoOccupant) return;
            Debug.Log($"[TFNET] canon {index}: el jugador {s.Occupant + 1} {why}");
            s.Occupant = NoOccupant;
            States[index] = s;
        }

        // ------------------------------------------------------------------ host: ejections and support

        void Update()
        {
            if (!IsSpawned || !IsServer || !Ready || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.1f;
            bool running = MatchRunning;
            for (int i = 0; i < States.Count; i++)
            {
                ulong occ = States[i].Occupant;
                if (occ == NoOccupant) continue;
                if (!PlayerOf(occ, out var h, out _)) { Ejections++; Free(i, "se ha desconectado"); }
                else if (h.Dead.Value) { Ejections++; Free(i, "ha muerto: sale del canon"); }
                else if (!running) { Ejections++; Free(i, "sale: la partida ha terminado"); }
            }
            if (Time.time >= nextSupport) { nextSupport = Time.time + 0.25f; CheckSupport(); }
        }

        /// <summary>Tiles under each cannon (3 x 3 m footprint), found once the destruction graph exists.</summary>
        void FindSupport()
        {
            if (support != null) return;
            auth = FindAnyObjectByType<DestructionAuthority>();
            if (auth == null || auth.Graph == null || auth.Scan == null) return;
            Physics.SyncTransforms();
            support = new int[CannonRules.Count][];
            for (int i = 0; i < CannonRules.Count; i++) FindSupportAt(i);
        }

        readonly List<int> nodeBuffer = new();
        readonly Collider[] supportHits = new Collider[48];
        /// <summary>The intact destructible tiles under cannon i where it stands now (none on indestructible ground).</summary>
        void FindSupportAt(int i)
        {
            nodeBuffer.Clear();
            int n = Physics.OverlapBoxNonAlloc(FeetOf(i) - Vector3.up * 0.25f, new Vector3(CannonRules.SlabHalf, 0.2f, CannonRules.SlabHalf), supportHits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++)
                if (auth.Scan.ColliderToNode.TryGetValue(supportHits[k], out int node) && auth.Graph.IsIntact(node) && !nodeBuffer.Contains(node)) nodeBuffer.Add(node);
            support[i] = nodeBuffer.ToArray();
            Debug.Log($"[TFNET] canon {i} ({CannonRules.Spots[i].Name}): {support[i].Length} baldosas de soporte en {FeetOf(i):F1}");
        }

        void CheckSupport()
        {
            FindSupport();
            if (support == null) return;
            for (int i = 0; i < CannonRules.Count; i++)
            {
                var s = States[i];
                if (s.Disabled || Now < s.LandAt) continue;
                int intact = SupportIntact(i), found = support[i] != null ? support[i].Length : -1;
                if (intact < 0 || CannonRules.SupportValid(intact, found)) continue;
                Relocate(i, $"quedan {intact}/{found} baldosas de soporte");
            }
        }

        /// <summary>
        /// Host, 2026-12-12: cannon i lost its support: it falls (with its slabs) to the first floor below and keeps working
        /// there; over the void it is lost. Its occupant is thrown out either way.
        /// </summary>
        void Relocate(int i, string why)
        {
            var s = States[i];
            if (s.Occupant != NoOccupant) Ejections++;
            ulong was = s.Occupant;
            s.Occupant = NoOccupant;
            Vector3 from = FeetOf(i);
            Physics.SyncTransforms();
            Vector3 to = default; bool found = false;
            var hits = Physics.RaycastAll(from + Vector3.up * 0.4f, Vector3.down, CannonRules.MaxFall, FloorMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (IsCannon(h.collider) || h.distance < 0.6f) continue;   // its own slabs / what is giving way under it
                to = h.point; found = to.y > CannonRules.VoidY; break;
            }
            if (!found)
            {
                s.Disabled = true; LostInVoid++;
                States[i] = s;
                Debug.Log($"[TFNET] canon {i} ({CannonRules.Spots[i].Name}) cae al VACIO ({why}){(was != NoOccupant ? $"; el jugador {was + 1} sale despedido" : "")}");
                return;
            }
            s.Feet = to; s.Falls++;
            s.LandAt = Now + CannonRules.FallSeconds(from.y - to.y);
            States[i] = s;
            Relocations++;
            FindSupportAt(i);
            Debug.Log($"[TFNET] canon {i} ({CannonRules.Spots[i].Name}) pierde el apoyo ({why}) y CAE de {from:F1} a {to:F1} ({from.y - to.y:0.0} m): sigue funcionando{(was != NoOccupant ? $"; el jugador {was + 1} sale despedido" : "")}");
        }
    }
}
