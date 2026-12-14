using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Towerfall.Multiplayer;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Starts or joins a match and keeps the host in charge of who plays.
    ///
    /// With a code (Unity Relay through Multiplayer Services): the host creates a private session for
    /// <see cref="MaxPlayers"/> players (host included) and gets a short code; clients type the code. Traffic goes through
    /// Unity's relay servers, so it works between different networks. Players sign in anonymously (no credentials
    /// stored) with a per-run profile, so several copies on one PC get different identities.
    /// 2026-12-13, LAN: <see cref="HostLan"/> / <see cref="JoinLan"/> connect directly (IP:port on the local network, Unity
    /// Transport without Relay, no Unity service at all); <see cref="LanDiscovery"/> finds LAN matches (UDP 47777).
    /// Both modes run the same match (same waiting room, map loading, gameplay); a session is either LAN or Internet.
    ///
    /// Host authority: every connection goes through <see cref="Approve"/> on the host: it checks the connection data
    /// (game version, mode LAN / Internet, player id: no duplicates), gives each player a free slot 0..7 in the team
    /// with fewer players (team = slot % 2: 1v1, 2v1, 2v2 ... 4v4) and refuses a 9th player.
    /// </summary>
    public sealed class NetSessionService : MonoBehaviour
    {
        /// <summary>2026-12-13: 8 players (4 vs 4), LAN and Internet. Was 4.</summary>
        public const int MaxPlayers = 8;
        public const string FullReason = "La partida esta llena (8/8).";
        /// <summary>Game port of LAN matches (UDP, Unity Transport).</summary>
        public const ushort LanPort = 7777;
        /// <summary>Sent in every connection request and checked by the host: a different build cannot join.</summary>
        public const string GameVersion = "TF-8P-2026-12-14";   // 2026-12-14: start countdown (new network variable)

        public enum SessionMode { None, Internet, Lan }
        /// <summary>How the current session was created / joined (a session is never both).</summary>
        public SessionMode Mode { get; private set; } = SessionMode.None;
        /// <summary>This copy of the game (new every run): the host refuses the same player twice.</summary>
        public static readonly string PlayerKey = Guid.NewGuid().ToString("N");
        /// <summary>Room name announced on the LAN (the host's player name, or "Partida LAN").</summary>
        public string LanRoomName { get; set; } = "Partida LAN";
        public string LanHostName { get; set; } = "Anfitrion";
        public ushort LanPortInUse { get; private set; }
        public string LanAddress { get; private set; } = "";
        public int Rejected { get; private set; }
        public string LastRejectReason { get; private set; } = "";

        public static NetSessionService Instance { get; private set; }

        public ISession Session { get; private set; }
        /// <summary>A Relay (Multiplayer Services) session exists (never for a LAN match).</summary>
        public bool HasRelaySession => Session != null;
        public string Status { get; private set; } = "Sin conectar";
        public string LastError { get; private set; } = "";
        public bool Busy { get; private set; }
        /// <summary>Internet: the Relay code. LAN: the host's IP on the local network (what the others type).</summary>
        public string Code => Session != null ? Session.Code : Mode == SessionMode.Lan && Net != null && Net.IsServer ? LanAddress : "";
        /// <summary>Host only: slot of every approved client.</summary>
        public IReadOnlyDictionary<ulong, int> Slots => slots;

        readonly Dictionary<ulong, int> slots = new();
        readonly Dictionary<ulong, string> keys = new();   // host: player key of every approved client (no duplicates)
        bool everConnected;
        NetworkManager hooked;

        NetworkManager Net => NetworkManager.Singleton;

        void Awake() => Instance = this;

        void Start() => Hook();

        void Hook()
        {
            var nm = Net;
            if (nm == null || nm == hooked) return;
            hooked = nm;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = Approve;
            nm.OnServerStarted += OnServerStarted;
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.OnClientDisconnectCallback += OnClientDisconnected;
            nm.OnClientStopped += OnStopped;
            if (GetComponent<LanDiscovery>() == null) gameObject.AddComponent<LanDiscovery>();
        }

        /// <summary>
        /// Before starting: the transport for the mode (LAN: direct address, a failed connection is reported in about 10 s
        /// instead of 60) and the connection data checked by the host. 2026-12-13: the packet queue holds 512 packets per
        /// update instead of 128 (8 players: the host sends to 7 clients every tick; with 128 a destruction burst could
        /// overflow it). Tick rate and everything else stay as they were.
        /// </summary>
        void Configure(SessionMode mode)
        {
            Hook();
            Mode = mode; everConnected = false;
            var utp = Net.GetComponent<UnityTransport>();
            if (utp != null && !Net.IsListening)
            {
                if (utp.MaxPacketQueueSize < 512) utp.MaxPacketQueueSize = 512;
                utp.MaxConnectAttempts = mode == SessionMode.Lan ? 10 : 60;
            }
            Net.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(Payload(mode, PlayerKey));
        }

        public static string Payload(SessionMode mode, string key) => $"TF|{GameVersion}|{(mode == SessionMode.Lan ? "LAN" : "NET")}|{key}";

        /// <summary>
        /// The host's check of a connection request (pure, tested): right game version and mode, not already in the
        /// match, room not full. Null when accepted, else the reason shown to the refused player.
        /// </summary>
        public static string CheckJoin(string payload, SessionMode hostMode, ICollection<string> connectedKeys, int connected, out string key)
        {
            key = "";
            var p = (payload ?? "").Split('|');
            if (p.Length != 4 || p[0] != "TF") return "Version del juego no compatible con la del anfitrion.";
            if (p[1] != GameVersion) return $"Version del juego distinta ({p[1]}); el anfitrion tiene {GameVersion}.";
            string mode = hostMode == SessionMode.Lan ? "LAN" : "NET";
            if (p[2] != mode) return hostMode == SessionMode.Lan ? "Esta es una partida de red local: unete desde RED LOCAL." : "Esta es una partida por Internet: unete con su codigo.";
            key = p[3];
            if (key.Length == 0) return "Conexion no valida.";
            if (connectedKeys.Contains(key)) return "Ya estas conectado a esta partida.";
            if (connected >= MaxPlayers) return FullReason;
            return null;
        }

        /// <summary>
        /// Slot for a new player (pure, tested): the first free slot of the team with fewer players (red on a tie),
        /// so the teams fill 1v1, 2v1, 2v2 ... 4v4 (team = slot % 2). -1 when full.
        /// </summary>
        public static int BalancedSlot(ICollection<int> taken, int max = MaxPlayers)
        {
            if (taken.Count >= max) return -1;
            int red = 0, blue = 0;
            foreach (int s in taken) if (s % 2 == 0) red++; else blue++;
            int first = red <= blue ? 0 : 1;
            for (int pass = 0; pass < 2; pass++)
            {
                int parity = pass == 0 ? first : 1 - first;
                for (int s = parity; s < max; s += 2) if (!taken.Contains(s)) return s;
            }
            return -1;
        }

        void OnDestroy()
        {
            if (hooked != null)
            {
                hooked.OnServerStarted -= OnServerStarted;
                hooked.OnClientConnectedCallback -= OnClientConnected;
                hooked.OnClientDisconnectCallback -= OnClientDisconnected;
                hooked.OnClientStopped -= OnStopped;
                if (hooked.ConnectionApprovalCallback == Approve) hooked.ConnectionApprovalCallback = null;
                if (hooked.IsListening) hooked.Shutdown();
            }
            if (Instance == this) Instance = null;
        }

        void OnApplicationQuit()
        {
            // clean exit: tell the others now instead of letting them time out
            try { if (Session != null) _ = Session.LeaveAsync(); } catch (Exception) { }
            if (Net != null && Net.IsListening) Net.Shutdown();
        }

        // ------------------------------------------------------------------ host side

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            ulong id = request.ClientNetworkId;
            string payload = request.Payload != null && request.Payload.Length > 0 ? System.Text.Encoding.UTF8.GetString(request.Payload) : "";
            string reason = CheckJoin(payload, Mode == SessionMode.None ? SessionMode.Internet : Mode, keys.Values, slots.Count, out string key);
            int slot = reason == null ? FreeSlot() : -1;
            if (reason == null && slot < 0) reason = FullReason;
            if (reason != null)
            {
                response.Approved = false;
                response.Reason = reason;
                Rejected++; LastRejectReason = reason;
                Debug.Log($"[TFNET] rechazado cliente {id}: {reason}");
                return;
            }
            slots[id] = slot; keys[id] = key;
            response.Approved = true;
            response.CreatePlayerObject = true;
            if (NetSpawnPoints.TryGet(slot, out var pose)) { response.Position = pose.position; response.Rotation = pose.rotation; }
            Debug.Log($"[TFNET] aprobado cliente {id} -> hueco {slot}");
        }

        int FreeSlot() => BalancedSlot(slots.Values);

        public bool TryGetSlot(ulong clientId, out int slot) => slots.TryGetValue(clientId, out slot);

        /// <summary>
        /// Host only: moves an approved player to another FREE slot (team choice in the waiting room: the team is
        /// slot % 2, so each team has exactly two slots). Refused if the slot is taken or out of range.
        /// </summary>
        public bool TrySetSlot(ulong clientId, int slot)
        {
            if (Net == null || !Net.IsServer || slot < 0 || slot >= MaxPlayers || !slots.TryGetValue(clientId, out int current)) return false;
            if (current == slot) return true;
            if (slots.ContainsValue(slot)) return false;
            slots[clientId] = slot;
            Debug.Log($"[TFNET] cliente {clientId}: hueco {current} -> {slot}");
            return true;
        }

        void OnServerStarted() => GameAuthority.Set(GameAuthority.Mode.Host);

        void OnClientConnected(ulong id)
        {
            if (Net.IsServer) { Status = $"Anfitrion. Jugadores {Net.ConnectedClientsIds.Count}/{MaxPlayers}"; return; }
            if (id == Net.LocalClientId) { GameAuthority.Set(GameAuthority.Mode.Client); Status = "Conectado a la partida"; everConnected = true; }
        }

        void OnClientDisconnected(ulong id)
        {
            if (Net.IsServer)
            {
                slots.Remove(id); keys.Remove(id);
                Status = $"Anfitrion. Jugadores {slots.Count}/{MaxPlayers}";
                Debug.Log($"[TFNET] cliente {id} desconectado");
                return;
            }
            if (LeftOnPurpose) return;   // our own Leave(): not an error
            if (id == Net.LocalClientId || id == NetworkManager.ServerClientId)
            {
                Status = "Desconectado";
                LastError = FriendlyDisconnect(Net.DisconnectReason, everConnected, Mode, lanTarget);
                Debug.Log($"[TFNET] desconectado del anfitrion: {LastError}");
            }
        }

        void OnStopped(bool wasHost)
        {
            slots.Clear(); keys.Clear();
            GameAuthority.Set(GameAuthority.Mode.Offline);
            var disc = GetComponent<LanDiscovery>(); if (disc != null) disc.StopResponder();
            Mode = SessionMode.None;
            if (Session != null && !Busy) { var s = Session; Session = null; _ = SafeLeave(s); }
        }

        static async Task SafeLeave(ISession s) { try { await s.LeaveAsync(); } catch (Exception) { } }

        // ------------------------------------------------------------------ actions

        async Task EnsureSignedIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                Status = "Iniciando servicios de Unity...";
                var options = new InitializationOptions().SetProfile("tf" + Guid.NewGuid().ToString("N").Substring(0, 8));
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                Status = "Iniciando sesion anonima...";
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }

        async Task Run(string what, Func<Task> action)
        {
            if (Busy) return;
            Hook();
            Busy = true; LastError = ""; Status = what + "...";
            try { await action(); }
            catch (Exception e)
            {
                LastError = Friendly(e);
                Status = "Error";
                Debug.LogWarning($"[TFNET] {what} fallo: {e}");
            }
            finally { Busy = false; }
        }

        static string Friendly(Exception e)
        {
            string m = e.Message ?? "";
            if (e is SessionException se)
            {
                if (m.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0) return FullReason;
                if (m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("code", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Codigo no valido o la partida ya no existe. (" + se.Error + ")";
                return "Error de la sesion: " + se.Error + " - " + m;
            }
            if (e is AuthenticationException || e is RequestFailedException) return "No se pudo conectar con los servicios de Unity (revisa Internet): " + m;
            return e.GetType().Name + ": " + m;
        }

        /// <summary>Host with a Relay join code.</summary>
        public Task HostWithCode() => Run("Creando partida", async () =>
        {
            LeftOnPurpose = false;
            Configure(SessionMode.Internet);
            await EnsureSignedIn();
            Status = "Creando partida en Relay...";
            Session = await MultiplayerService.Instance.CreateSessionAsync(
                new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork());
            Status = $"Anfitrion. Jugadores {Math.Max(1, Net.ConnectedClientsIds.Count)}/{MaxPlayers}";
            Debug.Log($"[TFNET] partida creada, codigo {Session.Code}");
        });

        /// <summary>Join with the host's Relay code.</summary>
        public Task JoinWithCode(string code) => Run("Uniendose", async () =>
        {
            LeftOnPurpose = false;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw new ArgumentException("Escribe el codigo del anfitrion.");
            Configure(SessionMode.Internet);
            await EnsureSignedIn();
            Status = "Uniendose a la partida " + code + "...";
            Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            Status = Net.IsConnectedClient ? "Conectado a la partida" : "Conectando con el anfitrion...";
            Debug.Log($"[TFNET] unido a la partida {code}");
        });

        /// <summary>
        /// What the player reads when the connection ends (2026-12-13; pure, tested): the host's own refusal as it is
        /// ("La partida esta llena (8/8).", other version...), and the transport's technical reasons in plain words.
        /// </summary>
        public static string FriendlyDisconnect(string reason, bool everConnected, SessionMode mode, string target)
        {
            reason ??= "";
            bool transport = reason.StartsWith("[Disconnect Event]") || reason.Length == 0;
            if (!transport) return reason.Contains("host shutting down") ? HostClosedMessage : reason;   // the host's refusal / NGO's own message
            if (!everConnected)
                return mode == SessionMode.Lan ? LanUnreachable(target) : "No se pudo conectar con el anfitrion.";
            if (reason.Contains("ClosedByRemote")) return HostClosedMessage;
            if (reason.Contains("Timeout") || reason.Contains("MaxConnectionAttempts")) return "Se perdio la conexion con el anfitrion (no responde).";
            return "Se perdio la conexion con el anfitrion.";
        }

        public const string HostClosedMessage = "El anfitrion ha cerrado la partida.";

        // ------------------------------------------------------------------ LAN (2026-12-13)

        string lanTarget = "";
        static string LanUnreachable(string target) =>
            $"No se pudo conectar con {target}. Comprueba que el anfitrion ha creado la partida en RED LOCAL, que estais en la misma red (Wi-Fi / cable) y que el cortafuegos de Windows permite Towerfall.";

        /// <summary>
        /// LAN host: listens on every network card on <paramref name="port"/> (no Relay, no Unity services) and answers
        /// the LAN searches. False with <see cref="LastError"/> when it cannot (port taken by another match...).
        /// </summary>
        public bool HostLan(ushort port = LanPort)
        {
            if (Busy || (Net != null && Net.IsListening)) return false;
            Configure(SessionMode.Lan);
            LastError = ""; LeftOnPurpose = false;
            Net.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "0.0.0.0");
            bool ok = false;
            try { ok = Net.StartHost(); } catch (Exception e) { Debug.LogWarning("[TFNET] LAN: " + e.Message); }
            if (!ok)
            {
                Mode = SessionMode.None;
                LastError = $"No se pudo crear la partida en red local (puerto {port} ocupado: ¿hay otra partida abierta en este PC?).";
                Status = "Error";
                if (Net.IsListening) Net.Shutdown();
                return false;
            }
            LanPortInUse = port;
            var addrs = LanDiscovery.LocalAddresses();
            LanAddress = addrs.Count > 0 ? addrs[0] : "127.0.0.1";
            var disc = GetComponent<LanDiscovery>();
            disc.Describe = () => (LanRoomName, LanHostName, Net != null && Net.IsListening ? Net.ConnectedClientsIds.Count : 0, MaxPlayers, LanPortInUse,
                                   NetLobbyInMatch != null && NetLobbyInMatch());
            if (!disc.StartResponder()) LastError = disc.LastError + " Los demas pueden unirse escribiendo tu IP.";
            Status = $"Partida LAN en {LanAddress}:{port}";
            Debug.Log($"[TFNET] partida LAN creada en {string.Join(", ", addrs)} puerto {port}");
            return true;
        }

        /// <summary>Set by the waiting room (NetGame): whether the match has started (announced to LAN searches).</summary>
        public static Func<bool> NetLobbyInMatch;

        /// <summary>LAN client: connects directly to the host's IP:port. False with a clear reason when it cannot even try.</summary>
        public bool JoinLan(string address, ushort port = LanPort)
        {
            if (Busy || (Net != null && Net.IsListening)) return false;
            if (!LanDiscovery.TryParseAddress(address, port, out string ip, out port, out string error)) { LastError = error; Status = "Error"; return false; }
            Configure(SessionMode.Lan);
            LastError = ""; LeftOnPurpose = false;
            lanTarget = $"{ip}:{port}";
            Net.GetComponent<UnityTransport>().SetConnectionData(ip, port);
            bool ok = false;
            try { ok = Net.StartClient(); } catch (Exception e) { Debug.LogWarning("[TFNET] LAN: " + e.Message); }
            if (!ok) { Mode = SessionMode.None; LastError = LanUnreachable(lanTarget); Status = "Error"; return false; }
            Status = $"Conectando a {lanTarget}...";
            Debug.Log($"[TFNET] LAN: conectando a {lanTarget}");
            return true;
        }

        /// <summary>Host without Unity services on this PC (tests): a LAN host on <paramref name="port"/>.</summary>
        public void HostDirect(ushort port)
        {
            if (!HostLan(port) && string.IsNullOrEmpty(LastError)) LastError = "No se pudo iniciar el anfitrion";
            if (Net.IsListening) Status = $"Anfitrion directo, puerto {port}";
        }

        /// <summary>Client without Unity services (tests): a LAN client of <paramref name="ip"/>:<paramref name="port"/>.</summary>
        public void JoinDirect(string ip, ushort port) => JoinLan(string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim(), port);

        public Task Leave() => Run("Saliendo", async () =>
        {
            LeftOnPurpose = true;   // the disconnect callbacks arrive after this returns
            var s = Session; Session = null;
            var disc = GetComponent<LanDiscovery>(); if (disc != null) disc.StopResponder();
            if (s != null) await s.LeaveAsync();
            if (Net != null && Net.IsListening) Net.Shutdown();
            Status = "Sin conectar";
        });

        /// <summary>The last session ended by our own Leave() (no error, no "host closed" notice). Cleared by the next host / join.</summary>
        public bool LeftOnPurpose { get; private set; }
    }
}
