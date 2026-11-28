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
    /// Direct (same PC / LAN, no Unity services): kept for local tests only.
    ///
    /// Host authority: every connection goes through <see cref="Approve"/> on the host, which gives each player a free
    /// slot 0..3 (spawn point and team come from the slot) and refuses a 5th player even if it got past the session.
    /// </summary>
    public sealed class NetSessionService : MonoBehaviour
    {
        public const int MaxPlayers = 4;
        public const string FullReason = "La partida esta llena (4/4).";

        public static NetSessionService Instance { get; private set; }

        public ISession Session { get; private set; }
        public string Status { get; private set; } = "Sin conectar";
        public string LastError { get; private set; } = "";
        public bool Busy { get; private set; }
        public string Code => Session != null ? Session.Code : "";
        /// <summary>Host only: slot of every approved client.</summary>
        public IReadOnlyDictionary<ulong, int> Slots => slots;

        readonly Dictionary<ulong, int> slots = new();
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
            int slot = FreeSlot();
            if (slot < 0)
            {
                response.Approved = false;
                response.Reason = FullReason;
                Debug.Log($"[TFNET] rechazado cliente {id}: {FullReason}");
                return;
            }
            slots[id] = slot;
            response.Approved = true;
            response.CreatePlayerObject = true;
            if (NetSpawnPoints.TryGet(slot, out var pose)) { response.Position = pose.position; response.Rotation = pose.rotation; }
            Debug.Log($"[TFNET] aprobado cliente {id} -> hueco {slot}");
        }

        int FreeSlot()
        {
            if (slots.Count >= MaxPlayers) return -1;
            for (int s = 0; s < MaxPlayers; s++) if (!slots.ContainsValue(s)) return s;
            return -1;
        }

        public bool TryGetSlot(ulong clientId, out int slot) => slots.TryGetValue(clientId, out slot);

        void OnServerStarted() => GameAuthority.Set(GameAuthority.Mode.Host);

        void OnClientConnected(ulong id)
        {
            if (Net.IsServer) { Status = $"Anfitrion. Jugadores {Net.ConnectedClientsIds.Count}/{MaxPlayers}"; return; }
            if (id == Net.LocalClientId) { GameAuthority.Set(GameAuthority.Mode.Client); Status = "Conectado a la partida"; }
        }

        void OnClientDisconnected(ulong id)
        {
            if (Net.IsServer)
            {
                slots.Remove(id);
                Status = $"Anfitrion. Jugadores {slots.Count}/{MaxPlayers}";
                Debug.Log($"[TFNET] cliente {id} desconectado");
                return;
            }
            if (id == Net.LocalClientId || id == NetworkManager.ServerClientId)
            {
                string reason = Net.DisconnectReason;
                Status = "Desconectado";
                LastError = string.IsNullOrEmpty(reason) ? "Se perdio la conexion con el anfitrion." : reason;
                Debug.Log($"[TFNET] desconectado del anfitrion: {LastError}");
            }
        }

        void OnStopped(bool wasHost)
        {
            slots.Clear();
            GameAuthority.Set(GameAuthority.Mode.Offline);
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
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw new ArgumentException("Escribe el codigo del anfitrion.");
            await EnsureSignedIn();
            Status = "Uniendose a la partida " + code + "...";
            Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            Status = Net.IsConnectedClient ? "Conectado a la partida" : "Conectando con el anfitrion...";
            Debug.Log($"[TFNET] unido a la partida {code}");
        });

        /// <summary>Host without Unity services (same PC / LAN tests only).</summary>
        public void HostDirect(ushort port)
        {
            Hook();
            Net.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "0.0.0.0");
            LastError = "";
            Status = Net.StartHost() ? $"Anfitrion directo, puerto {port}" : "No se pudo iniciar el anfitrion";
        }

        /// <summary>Client without Unity services (same PC / LAN tests only).</summary>
        public void JoinDirect(string ip, ushort port)
        {
            Hook();
            Net.GetComponent<UnityTransport>().SetConnectionData(string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim(), port);
            LastError = "";
            Status = Net.StartClient() ? $"Conectando a {ip}:{port}" : "No se pudo iniciar el cliente";
        }

        public Task Leave() => Run("Saliendo", async () =>
        {
            var s = Session; Session = null;
            if (s != null) await s.LeaveAsync();
            if (Net != null && Net.IsListening) Net.Shutdown();
            Status = "Sin conectar";
        });
    }
}
