using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Finding LAN matches (2026-12-13) without any Unity service: a small UDP question / answer on <see cref="Port"/>.
    ///  - A LAN host <see cref="StartResponder"/>: it listens on UDP 47777 and answers every "is there a Towerfall match?"
    ///    with its room name, host name, players, capacity, game port and whether the match already started.
    ///  - A player looking for matches <see cref="StartSearch"/>: every second it asks on the broadcast address, on the
    ///    broadcast address of every network card (Wi-Fi, Ethernet) and on 127.0.0.1 (same PC), and lists the answers
    ///    (forgotten after <see cref="Expiry"/> s without news).
    /// Only finding: joining is the normal direct connection to the IP:port of the answer, and typing the host's IP by
    /// hand always works too (some routers block broadcast). Sockets are non-blocking and polled once per frame
    /// (no threads); nothing here touches gameplay. Messages carry <see cref="Protocol"/> so other programs or other
    /// versions of the game are ignored.
    /// </summary>
    public sealed class LanDiscovery : MonoBehaviour
    {
        public const int Port = 47777;
        public const string Protocol = "TFLAN2";
        public const float Expiry = 4f, AskEvery = 1f;

        public struct Room
        {
            public string Address; public ushort GamePort; public string RoomName, HostName; public int Players, MaxPlayers; public bool InMatch;
            public float LastSeen;
            public string Key => Address + ":" + GamePort;
            public bool Full => Players >= MaxPlayers;
        }

        public static LanDiscovery Instance { get; private set; }

        /// <summary>What the host answers (set by NetSessionService while a LAN match is hosted).</summary>
        public Func<(string room, string host, int players, int max, ushort port, bool inMatch)> Describe;

        UdpClient responder, searcher;
        float nextAsk;
        readonly Dictionary<string, Room> rooms = new();
        readonly List<Room> sorted = new();
        public bool Responding => responder != null;
        public bool Searching => searcher != null;
        public string LastError { get; private set; } = "";
        public int Answered { get; private set; }
        public int Asked { get; private set; }

        void Awake() => Instance = this;
        void OnDestroy() { StopResponder(); StopSearch(); if (Instance == this) Instance = null; }
        void OnApplicationQuit() { StopResponder(); StopSearch(); }

        // ------------------------------------------------------------------ messages (pure, tested)

        public static string Question() => Protocol + "?";

        public static string Answer(string room, string host, int players, int max, ushort port, bool inMatch) =>
            $"{Protocol}!|{Clean(room)}|{Clean(host)}|{players}|{max}|{port}|{(inMatch ? 1 : 0)}";

        static string Clean(string s) => (s ?? "").Replace("|", " ").Trim();

        /// <summary>Reads an answer (null when it is not a Towerfall answer of this version).</summary>
        public static Room? Parse(string text, string address)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Protocol + "!|")) return null;
            var p = text.Split('|');
            if (p.Length != 7 || !int.TryParse(p[3], out int players) || !int.TryParse(p[4], out int max) || !ushort.TryParse(p[5], out ushort port)) return null;
            return new Room { Address = address, RoomName = p[1], HostName = p[2], Players = players, MaxPlayers = max, GamePort = port, InMatch = p[6] == "1" };
        }

        // ------------------------------------------------------------------ host side

        /// <summary>Starts answering questions (LAN host). False (and <see cref="LastError"/>) if the port cannot be opened.</summary>
        public bool StartResponder()
        {
            if (responder != null) return true;
            try
            {
                var u = new UdpClient();
                u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);   // several hosts on one PC (tests)
                u.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
                u.Client.Blocking = false;
                u.EnableBroadcast = true;
                responder = u; LastError = "";
                Debug.Log($"[TFLAN] respondiendo a busquedas en el puerto UDP {Port}");
                return true;
            }
            catch (Exception e) { LastError = $"No se pudo abrir el puerto de busqueda {Port}: {e.Message}"; Debug.LogWarning("[TFLAN] " + LastError); return false; }
        }

        public void StopResponder()
        {
            if (responder == null) return;
            try { responder.Close(); } catch (Exception) { }
            responder = null;
            Debug.Log("[TFLAN] busqueda desactivada (ya no se anuncia la partida)");
        }

        // ------------------------------------------------------------------ player side

        public void StartSearch()
        {
            if (searcher != null) return;
            try
            {
                var u = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
                u.Client.Blocking = false;
                u.EnableBroadcast = true;
                searcher = u; nextAsk = 0f; LastError = "";
                rooms.Clear();
            }
            catch (Exception e) { LastError = "No se pudo buscar partidas: " + e.Message; Debug.LogWarning("[TFLAN] " + LastError); }
        }

        public void StopSearch()
        {
            if (searcher == null) return;
            try { searcher.Close(); } catch (Exception) { }
            searcher = null;
        }

        /// <summary>Matches found and still answering, by name.</summary>
        public IReadOnlyList<Room> Rooms
        {
            get
            {
                sorted.Clear();
                foreach (var r in rooms.Values) if (Time.unscaledTime - r.LastSeen <= Expiry) sorted.Add(r);
                sorted.Sort((a, b) => string.CompareOrdinal(a.RoomName + a.Key, b.RoomName + b.Key));
                return sorted;
            }
        }

        void Update()
        {
            if (responder != null) PollResponder();
            if (searcher != null) PollSearcher();
        }

        static readonly byte[] buffer = new byte[512];

        void PollResponder()
        {
            for (int guard = 0; guard < 32; guard++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try { if (responder.Available <= 0) return; n = responder.Client.ReceiveFrom(buffer, ref from); }
                catch (Exception) { return; }
                if (Encoding.UTF8.GetString(buffer, 0, n) != Question() || Describe == null) continue;
                var d = Describe();
                var reply = Encoding.UTF8.GetBytes(Answer(d.room, d.host, d.players, d.max, d.port, d.inMatch));
                try { responder.Client.SendTo(reply, from); Answered++; } catch (Exception) { }
            }
        }

        void PollSearcher()
        {
            if (Time.unscaledTime >= nextAsk)
            {
                nextAsk = Time.unscaledTime + AskEvery;
                var q = Encoding.UTF8.GetBytes(Question());
                foreach (var target in Targets())
                {
                    try { searcher.Send(q, q.Length, new IPEndPoint(target, Port)); Asked++; } catch (Exception) { }
                }
            }
            for (int guard = 0; guard < 64; guard++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try { if (searcher.Available <= 0) break; n = searcher.Client.ReceiveFrom(buffer, ref from); }
                catch (Exception) { break; }
                var ip = ((IPEndPoint)from).Address.ToString();
                var room = Parse(Encoding.UTF8.GetString(buffer, 0, n), ip);
                if (room == null) continue;
                var r = room.Value; r.LastSeen = Time.unscaledTime;
                // the same host answering through several cards (and 127.0.0.1 on this PC) is listed once: by its identity,
                // keeping a network address rather than 127.0.0.1 (both work on the host's own PC; only the first for others)
                string id = r.RoomName + "|" + r.HostName + "|" + r.GamePort;
                if (rooms.TryGetValue(id, out var old) && old.Address != "127.0.0.1" && r.Address == "127.0.0.1") r.Address = old.Address;
                rooms[id] = r;
            }
        }

        /// <summary>Where questions go: 255.255.255.255, the broadcast address of every active IPv4 card, and 127.0.0.1.</summary>
        static List<IPAddress> Targets()
        {
            var list = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        var ip = ua.Address.GetAddressBytes(); var mask = ua.IPv4Mask.GetAddressBytes();
                        if (mask.Length != 4 || (mask[0] == 0 && mask[1] == 0)) continue;
                        var b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                        var bc = new IPAddress(b);
                        if (!list.Contains(bc)) list.Add(bc);
                    }
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>IPv4 addresses of this PC on its active networks (shown to the host so others can type one).</summary>
        public static List<string> LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    // virtual adapters (VPN, Hyper-V, VirtualBox) are listed last: the real Wi-Fi / Ethernet first
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) && !ua.Address.ToString().StartsWith("169.254."))
                        {
                            string s = ua.Address.ToString();
                            bool virt = ni.Description.IndexOf("virtual", StringComparison.OrdinalIgnoreCase) >= 0 || ni.Description.IndexOf("vpn", StringComparison.OrdinalIgnoreCase) >= 0
                                        || ni.Description.IndexOf("hyper-v", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (virt) list.Add(s); else list.Insert(0, s);
                        }
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>A typed host address: an IPv4 (optionally ":port"). False with a reason when it is not valid.</summary>
        public static bool TryParseAddress(string text, ushort defaultPort, out string ip, out ushort port, out string error)
        {
            ip = ""; port = defaultPort; error = "";
            text = (text ?? "").Trim();
            if (text.Length == 0) { error = "Escribe la IP del anfitrion (por ejemplo 192.168.1.20)."; return false; }
            int colon = text.LastIndexOf(':');
            if (colon > 0)
            {
                if (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0) { error = "El puerto no es valido."; return false; }
                text = text.Substring(0, colon);
            }
            if (!IPAddress.TryParse(text, out var a) || a.AddressFamily != AddressFamily.InterNetwork || text.Split('.').Length != 4)
            { error = $"'{text}' no es una direccion IP valida (ejemplo: 192.168.1.20)."; return false; }
            ip = a.ToString();
            return true;
        }
    }
}
