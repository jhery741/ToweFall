using Towerfall.Gameplay;
using Towerfall.Menu;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Online part of the main menu, on top of NetSessionService (Relay codes, 4 players, host approval and slots),
    /// NetLobbyState (players and teams, synchronised) and NetGameFlow (map loading, players):
    ///   CREAR PARTIDA  creates the session as host (panel "Host" while it is created), then the waiting room;
    ///   UNIRSE         type the code, CONECTAR (errors in plain words), then the waiting room;
    ///   SALA DE ESPERA code to share (copy), red and blue columns with two places each (player, host / you,
    ///                  connected, or free), UNIRSE AL ROJO / AL AZUL (at most 2 per team, refused by the host
    ///                  otherwise), INICIAR PARTIDA for the host only, SALIR leaves the session.
    ///                  2026-12-06: TU NOMBRE (kept between sessions, cleaned, max 16 characters, "Jugador N" when empty),
    ///                  READY / CANCELAR (LISTO / NO LISTO shown for every player), the team design next to each place,
    ///                  INICIAR PARTIDA enabled with 2 to 4 players (1v1, 2v1, 2v2), all LISTOS (the host checks it again).
    /// Every network call is asynchronous; the panels keep refreshing while calls run. When the session ends (host
    /// closed it, connection lost), the room returns to the play panel with the reason.
    /// </summary>
    public sealed class MatchLobbyPanel : MonoBehaviour
    {
        [SerializeField] MainMenuController menu;
        [SerializeField] GameObject sessionPrefab;     // PF_NetSession
        [Header("Host (creating)")]
        [SerializeField] Text hostStatus;
        [SerializeField] Button hostBackButton;
        [Header("Join")]
        [SerializeField] InputField codeInput;
        [SerializeField] Button connectButton;
        [SerializeField] Text joinStatus;
        [SerializeField] Button joinBackButton;
        [Header("Waiting room")]
        [SerializeField] Text hostCode;
        [SerializeField] Button copyButton;
        [SerializeField] Text hostPlayers;
        [SerializeField] Text[] redNames = new Text[4];       // 2026-12-13: four places per team (8 players)
        [SerializeField] Text[] redStates = new Text[4];
        [SerializeField] Text[] blueNames = new Text[4];
        [SerializeField] Text[] blueStates = new Text[4];
        [SerializeField] Button redButton;
        [SerializeField] Button blueButton;
        [SerializeField] Button startButton;
        [SerializeField] Text lobbyStatus;
        [SerializeField] Button lobbyBackButton;
        [Header("Name, READY, team design (2026-12-06)")]
        [SerializeField] InputField nameInput;
        [SerializeField] Button readyButton;
        [SerializeField] Image[] redPortraits = new Image[4];
        [SerializeField] Image[] bluePortraits = new Image[4];
        [Header("LAN (2026-12-13)")]
        [SerializeField] Text codeLabel;                     // "CODIGO DE SALA" (Internet) / "IP DEL ANFITRION" (LAN)

        /// <summary>Where the typed name is kept between sessions (this computer only; the host gets it by RPC).</summary>
        public const string NamePref = "tf_player_name";
        public const string PortraitRed = "TeamPortraits/Portrait_Red", PortraitBlue = "TeamPortraits/Portrait_Blue";

        public const string CopiedNotice = "Codigo copiado al portapapeles.";
        public const string CopiedIpNotice = "IP copiada al portapapeles.";
        /// <summary>The next CREAR PARTIDA (host panel) creates a LAN match instead of a Relay one (set by the LAN panel).</summary>
        public static bool HostLanNext;
        /// <summary>Game port of that LAN match (default 7777; tests may run several matches on one PC).</summary>
        public static ushort HostLanPortNext = NetSessionService.LanPort;
        /// <summary>Opening CREAR PARTIDA starts the Relay session (tests switch it off to stay offline).</summary>
        public static bool AutoHost = true;

        NetSessionService service;
        bool leaving, wasInRoom;
        float copiedUntil, refusedUntil;
        string joinNotice = "", refusedMessage = "";

        public NetSessionService Service => service;
        public Button StartButton => startButton;
        public Button CopyButton => copyButton;
        public Button ConnectButton => connectButton;
        public Button HostBackButton => hostBackButton;
        public Button JoinBackButton => joinBackButton;
        public Button LobbyBackButton => lobbyBackButton;
        public Button RedButton => redButton;
        public Button BlueButton => blueButton;
        public InputField CodeInput => codeInput;
        public InputField NameInput => nameInput;
        public Button ReadyButton => readyButton;
        public Image Portrait(Team team, int index) => (team == Team.Red ? redPortraits : bluePortraits)[index];
        public Text HostCode => hostCode;
        public Text HostPlayers => hostPlayers;
        public Text HostStatus => hostStatus;
        public Text JoinStatus => joinStatus;
        public Text LobbyStatus => lobbyStatus;
        public Text SlotName(Team team, int index) => (team == Team.Red ? redNames : blueNames)[index];
        public Text SlotState(Team team, int index) => (team == Team.Red ? redStates : blueStates)[index];

        void Awake()
        {
            menu.Changed += OnPanel;
            NetSessionService.NetLobbyInMatch ??= () => NetLobbyState.Instance != null && NetLobbyState.Instance.IsSpawned && NetLobbyState.Instance.InMatch.Value;
            copyButton.onClick.AddListener(Copy);
            startButton.onClick.AddListener(StartMatch);
            hostBackButton.onClick.AddListener(Back);
            connectButton.onClick.AddListener(Connect);
            joinBackButton.onClick.AddListener(Back);
            lobbyBackButton.onClick.AddListener(Back);
            redButton.onClick.AddListener(() => ChooseTeam(Team.Red));
            blueButton.onClick.AddListener(() => ChooseTeam(Team.Blue));
            codeInput.characterLimit = 12;
            codeInput.onValidateInput += (text, index, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            NetLobbyState.TeamRefused += OnTeamRefused;
            if (nameInput != null)
            {
                nameInput.characterLimit = LobbyRules.MaxNameLength;
                nameInput.onValidateInput += (text, index, c) => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' ? c : '\0';
                nameInput.text = LobbyRules.SanitizeName(PlayerPrefs.GetString(NamePref, ""));
                nameInput.onEndEdit.AddListener(_ => CommitName());
            }
            if (readyButton != null) readyButton.onClick.AddListener(ToggleReady);
            var red = Resources.Load<Sprite>(PortraitRed); var blue = Resources.Load<Sprite>(PortraitBlue);
            foreach (var img in redPortraits) if (img != null) img.sprite = red;
            foreach (var img in bluePortraits) if (img != null) img.sprite = blue;
        }

        /// <summary>Cleans the typed name, keeps it on this computer and sends it to the host (empty = "Jugador N").</summary>
        public void CommitName()
        {
            if (nameInput == null) return;
            string clean = LobbyRules.SanitizeName(nameInput.text);
            if (nameInput.text != clean) nameInput.text = clean;
            PlayerPrefs.SetString(NamePref, clean);
            var lobby = NetLobbyState.Instance;
            if (lobby != null && lobby.IsSpawned && !lobby.InMatch.Value) { lobby.SetName(clean); nameSentTo = lobby; nameSentAs = NetworkManager.Singleton.LocalClientId; }
        }

        public void ToggleReady()
        {
            var lobby = NetLobbyState.Instance; var nm = NetworkManager.Singleton;
            if (lobby == null || nm == null || !lobby.TryGetEntry(nm.LocalClientId, out var mine)) return;
            lobby.SetReady(!mine.Ready);
        }

        NetLobbyState nameSentTo; ulong nameSentAs = ulong.MaxValue;

        void Start()
        {
            // Back from a match, or the menu reloaded by the network synchronisation while connected: straight to the room.
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) { EnsureSession(); menu.Show(MainMenuController.Panel.Lobby); }
            else if (!string.IsNullOrEmpty(NetGameFlow.EndMessage)) { menu.ShowPlayMessage(NetGameFlow.EndMessage); NetGameFlow.EndMessage = ""; }
        }

        void OnDestroy()
        {
            if (menu != null) menu.Changed -= OnPanel;
            NetLobbyState.TeamRefused -= OnTeamRefused;
        }

        /// <summary>The persistent session object (NetworkManager + transport + NetSessionService + NetGameFlow).</summary>
        public NetSessionService EnsureSession()
        {
            if (service != null) return service;
            service = NetSessionService.Instance;
            if (service == null && sessionPrefab != null)
            {
                var go = Instantiate(sessionPrefab);
                go.name = sessionPrefab.name;
                DontDestroyOnLoad(go);
                service = go.GetComponent<NetSessionService>();
            }
            return service;
        }

        void OnPanel(MainMenuController.Panel panel)
        {
            if (panel == MainMenuController.Panel.Host)
            {
                EnsureSession();
                var nm = NetworkManager.Singleton;
                if (AutoHost && service != null && !service.Busy && (nm == null || !nm.IsListening))
                {
                    if (HostLanNext)
                    {
                        // 2026-12-13: a LAN match (no Relay): the room is named after the host's player name
                        string n = nameInput != null ? LobbyRules.SanitizeName(nameInput.text) : "";
                        service.LanHostName = n.Length > 0 ? n : "Anfitrion";
                        service.LanRoomName = n.Length > 0 ? "Sala de " + n : "Partida LAN";
                        service.HostLan(HostLanPortNext);
                    }
                    else _ = service.HostWithCode();
                }
                HostLanNext = false;
            }
            if (panel == MainMenuController.Panel.Join && codeInput != null && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening))
            { codeInput.text = ""; joinNotice = ""; }
            wasInRoom = panel == MainMenuController.Panel.Lobby;
        }

        void OnTeamRefused(Team team, string reason) { refusedMessage = reason; refusedUntil = Time.unscaledTime + 3.5f; }

        void Copy()
        {
            if (service == null || string.IsNullOrEmpty(service.Code)) return;
            GUIUtility.systemCopyBuffer = service.Mode == NetSessionService.SessionMode.Lan ? $"{service.Code}" : service.Code;
            copiedUntil = Time.unscaledTime + 2.5f;
        }

        void StartMatch()
        {
            if (NetGameFlow.Instance != null) NetGameFlow.Instance.StartMatch();
        }

        public void ChooseTeam(Team team)
        {
            if (NetLobbyState.Instance != null) NetLobbyState.Instance.RequestTeam(team);
        }

        public void Connect()
        {
            string code = (codeInput.text ?? "").Trim();
            if (code.Length == 0) { joinNotice = "Escribe el codigo que te ha dado el anfitrion."; joinStatus.text = joinNotice; return; }
            joinNotice = "";
            EnsureSession();
            if (service == null || service.Busy) return;
            _ = service.JoinWithCode(code);
        }

        void Back()
        {
            var nm = NetworkManager.Singleton;
            bool connected = service != null && (service.Session != null || (nm != null && nm.IsListening));
            if (connected && !leaving) _ = LeaveThenBack();
            else menu.Show(MainMenuController.Panel.Play);
        }

        async System.Threading.Tasks.Task LeaveThenBack()
        {
            leaving = true;
            try { await service.Leave(); }
            finally { leaving = false; }
            if (this != null) menu.Show(MainMenuController.Panel.Play);
        }

        // ------------------------------------------------------------------ refresh

        void Update()
        {
            var nm = NetworkManager.Singleton;
            bool listening = nm != null && nm.IsListening;
            bool busy = service != null && service.Busy || leaving;
            switch (menu.Current)
            {
                case MainMenuController.Panel.Host:
                    if (listening && nm.IsServer) { menu.Show(MainMenuController.Panel.Lobby); return; }   // session created
                    hostStatus.text = Describe(busy ? null : "");
                    hostBackButton.interactable = !leaving;
                    break;
                case MainMenuController.Panel.Join:
                    if (listening && nm.IsConnectedClient && NetLobbyState.Instance != null) { menu.Show(MainMenuController.Panel.Lobby); return; }
                    connectButton.interactable = !busy && !listening;
                    codeInput.interactable = !busy && !listening;
                    string d = Describe(null);
                    joinStatus.text = string.IsNullOrEmpty(d) ? joinNotice : d;
                    joinBackButton.interactable = !leaving;
                    break;
                case MainMenuController.Panel.Lobby:
                    if (!listening && !busy && wasInRoom)
                    {
                        // The session ended while in the room (host closed it, connection lost).
                        string reason = !string.IsNullOrEmpty(NetGameFlow.EndMessage) ? NetGameFlow.EndMessage
                                      : service != null && !string.IsNullOrEmpty(service.LastError) ? service.LastError : "La sala se ha cerrado.";
                        NetGameFlow.EndMessage = "";
                        if (service != null && service.LeftOnPurpose) menu.Show(MainMenuController.Panel.Play);   // our own exit
                        else menu.ShowPlayMessage(reason);
                        return;
                    }
                    RefreshRoom(nm, busy);
                    break;
            }
        }

        void RefreshRoom(NetworkManager nm, bool busy)
        {
            var lobby = NetLobbyState.Instance;
            bool isHost = nm != null && nm.IsServer;
            string code = service != null ? service.Code : "";
            hostCode.text = code.Length > 0 ? code : "-";
            bool lan = service != null && service.Mode == NetSessionService.SessionMode.Lan;
            if (codeLabel != null) { string label = lan ? "IP DEL ANFITRIÓN" : "CÓDIGO DE SALA"; if (codeLabel.text != label) codeLabel.text = label; }
            if (hostCode.fontSize != (lan ? 36 : 54)) hostCode.fontSize = lan ? 36 : 54;
            copyButton.interactable = code.Length > 0;
            int players = NetMatchHud.Players();
            hostPlayers.text = $"JUGADORES: {players}/{NetSessionService.MaxPlayers}";
            ulong me = nm != null ? nm.LocalClientId : ulong.MaxValue;
            LobbyEntry mine = default; bool haveMine = lobby != null && lobby.TryGetEntry(me, out mine);
            // the name typed before (or on a previous session) goes to the host once per room
            if (haveMine && lobby.IsSpawned && (nameSentTo != lobby || nameSentAs != me) && nameInput != null && !lobby.InMatch.Value)
            { nameSentTo = lobby; nameSentAs = me; string n = LobbyRules.SanitizeName(nameInput.text); if (n.Length > 0) lobby.SetName(n); }
            Fill(Team.Red, redNames, redStates, redPortraits, lobby, me);
            Fill(Team.Blue, blueNames, blueStates, bluePortraits, lobby, me);
            int red = lobby != null ? lobby.CountTeam(Team.Red) : 0, blue = lobby != null ? lobby.CountTeam(Team.Blue) : 0;
            bool open = lobby != null && !lobby.InMatch.Value && haveMine && !busy;
            redButton.interactable = open && mine.Team != Team.Red && red < LobbyRules.PlayersPerTeam;
            blueButton.interactable = open && mine.Team != Team.Blue && blue < LobbyRules.PlayersPerTeam;
            int per = LobbyRules.PlayersPerTeam;
            SetLabel(redButton, mine.Team == Team.Red && haveMine ? $"EN EL ROJO ({red}/{per})" : $"UNIRSE AL ROJO ({red}/{per})");
            SetLabel(blueButton, mine.Team == Team.Blue && haveMine ? $"EN EL AZUL ({blue}/{per})" : $"UNIRSE AL AZUL ({blue}/{per})");
            var startRoot = startButton.transform.parent != null && startButton.transform.parent.GetComponent<RectTransform>() != null && startButton.transform.parent.name.StartsWith("Button_")
                            ? startButton.transform.parent.gameObject : startButton.gameObject;
            if (startRoot.activeSelf != isHost) startRoot.SetActive(isHost);
            string blocker = isHost && NetGameFlow.Instance != null ? NetGameFlow.Instance.StartBlocker() : "";
            bool canStart = isHost && blocker == null;
            startButton.interactable = isHost && !busy && canStart;
            bool practice = isHost && LobbyRules.IsPractice(players);
            SetLabel(startButton, practice ? "PRÁCTICA" : "INICIAR PARTIDA");
            // disabled is also seen: the whole button (plate, icon, text) is dimmed until the host may start
            if (!startRoot.TryGetComponent(out CanvasGroup group)) group = startRoot.AddComponent<CanvasGroup>();   // not "??": Unity fake-null in the Editor
            float alpha = startButton.interactable ? 1f : 0.45f;
            if (!Mathf.Approximately(group.alpha, alpha)) group.alpha = alpha;
            if (nameInput != null) nameInput.interactable = open;
            if (readyButton != null)
            {
                readyButton.interactable = open;
                SetLabel(readyButton, haveMine && mine.Ready ? "LISTO  (CANCELAR)" : "READY");
                var img = readyButton.GetComponent<Image>();
                if (img != null) img.color = haveMine && mine.Ready ? ReadyTint : NotReadyTint;
            }
            int readyCount = lobby != null ? lobby.CountReady() : 0;
            string status;
            if (Time.unscaledTime < copiedUntil) status = lan ? CopiedIpNotice : CopiedNotice;
            else if (Time.unscaledTime < refusedUntil) status = "<color=#ff9a8a>" + refusedMessage + "</color>";
            else if (service != null && !string.IsNullOrEmpty(service.LastError)) status = "<color=#ff9a8a>" + service.LastError + "</color>";
            else if (isHost && practice) status = lan ? "Estás solo: pulsa PRÁCTICA para probar el juego, o espera a los demás (te verán en RED LOCAL o escribiendo tu IP)."
                                                      : "Estás solo: pulsa PRÁCTICA para probar el juego sin rivales, o comparte el código.";
            else if (isHost) status = canStart ? "Todos LISTOS: puedes iniciar la partida." : blocker;
            else if (nm == null || !nm.IsConnectedClient) status = "Conectando...";
            else status = haveMine && mine.Ready ? $"Esperando a que el anfitrion inicie la partida ({readyCount}/{NetMatchHud.Players()} listos)."
                                                 : "Escribe tu nombre, elige equipo y pulsa READY.";
            lobbyStatus.text = status;
            lobbyBackButton.interactable = !leaving;
        }

        static void SetLabel(Button b, string text) { var t = b.GetComponentInChildren<Text>(true); if (t != null && t.text != text) t.text = text; }

        static readonly Color Connected = new(0.55f, 0.95f, 0.55f), Free = new(0.7f, 0.66f, 0.75f), NotReady = new(1f, 0.66f, 0.38f);
        static readonly Color ReadyTint = new(0.55f, 1f, 0.55f), NotReadyTint = Color.white;
        public const string ReadyText = "LISTO", NotReadyText = "NO LISTO";

        static void Fill(Team team, Text[] names, Text[] states, Image[] portraits, NetLobbyState lobby, ulong me)
        {
            var slots = LobbyRules.SlotsOf(team);
            for (int i = 0; i < slots.Length && i < names.Length; i++)
            {
                if (names[i] == null) continue;
                LobbyEntry e = default; bool found = false;
                if (lobby != null) foreach (var x in lobby.Entries) if (x.Slot == slots[i]) { e = x; found = true; break; }
                if (found)
                {
                    names[i].text = $"{e.DisplayName}{(e.IsHost ? "  <size=20>(anfitrion)</size>" : "")}{(e.ClientId == me ? "  <size=20>(tu)</size>" : "")}";
                    states[i].text = e.Ready ? ReadyText : NotReadyText; states[i].color = e.Ready ? Connected : NotReady;
                }
                else
                {
                    names[i].text = "Puesto libre";
                    states[i].text = "Esperando jugador"; states[i].color = Free;
                }
                if (portraits != null && i < portraits.Length && portraits[i] != null)
                    portraits[i].color = found ? Color.white : new Color(1f, 1f, 1f, 0.22f);   // the team's design, faded on a free place
            }
        }

        string Describe(string ok)
        {
            if (service == null) return "";
            if (!string.IsNullOrEmpty(service.LastError)) return "<color=#ff9a8a>" + service.LastError + "</color>";
            if (ok != null && !service.Busy) return ok;
            return service.Status == "Sin conectar" || service.Status == "Error" ? "" : service.Status;
        }
    }
}
