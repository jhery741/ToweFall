using Towerfall.Menu;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.NetGame
{
    /// <summary>
    /// RED LOCAL panel of the main menu (2026-12-13): matches found on the local network (room, host, players n/8, already
    /// playing or full), UNIRSE on each, CREAR PARTIDA (a LAN host: no Relay, no Unity services), CONECTAR POR IP for
    /// networks that block the search, and the connection state / errors in plain words. When the connection is made it
    /// goes to the same waiting room as an Internet match. Searching runs only while this panel is open.
    /// </summary>
    public sealed class LanLobbyPanel : MonoBehaviour
    {
        [SerializeField] MainMenuController menu;
        [SerializeField] MatchLobbyPanel lobby;
        [SerializeField] Button createButton;
        [SerializeField] Button refreshButton;
        [SerializeField] InputField ipInput;
        [SerializeField] Button connectButton;
        [SerializeField] Button backButton;
        [SerializeField] Text status;
        [SerializeField] Text empty;
        [SerializeField] GameObject[] rows = new GameObject[0];
        [SerializeField] Text[] rowNames = new Text[0];
        [SerializeField] Text[] rowInfos = new Text[0];
        [SerializeField] Button[] rowJoin = new Button[0];
        [SerializeField] Text yourIp;

        public const string IpPref = "tf_lan_last_ip";
        NetSessionService service; LanDiscovery discovery;
        readonly string[] rowKeys = new string[8];
        bool leaving; string notice = ""; float noticeUntil, nextIpCheck;
        LanDiscovery.Room[] shown = new LanDiscovery.Room[0];

        public Button CreateButton => createButton;
        public Button ConnectButton => connectButton;
        public Button BackButton => backButton;
        public Button RefreshButton => refreshButton;
        public InputField IpInput => ipInput;
        public Text Status => status;
        public int RowsShown { get; private set; }
        public LanDiscovery Discovery => discovery;
        public Button JoinButton(int row) => rowJoin[row];

        void Awake()
        {
            menu.Changed += OnPanel;
            createButton.onClick.AddListener(Create);
            refreshButton.onClick.AddListener(Refresh);
            connectButton.onClick.AddListener(ConnectByIp);
            backButton.onClick.AddListener(Back);
            for (int i = 0; i < rowJoin.Length; i++) { int k = i; rowJoin[i].onClick.AddListener(() => JoinRow(k)); }
            ipInput.characterLimit = 21;
            ipInput.onValidateInput += (text, index, c) => char.IsDigit(c) || c == '.' || c == ':' ? c : '\0';
            ipInput.text = PlayerPrefs.GetString(IpPref, "");
        }

        void OnDestroy() { if (menu != null) menu.Changed -= OnPanel; if (discovery != null) discovery.StopSearch(); }

        void OnPanel(MainMenuController.Panel panel)
        {
            if (panel == MainMenuController.Panel.Lan)
            {
                Ensure();
                if (discovery != null) discovery.StartSearch();
                notice = "";
            }
            else if (discovery != null) discovery.StopSearch();
        }

        void Ensure()
        {
            if (service == null) service = lobby.EnsureSession();
            if (service != null && discovery == null && !service.TryGetComponent(out discovery)) discovery = service.gameObject.AddComponent<LanDiscovery>();
        }

        void Create()
        {
            Ensure();
            if (service == null || service.Busy || Listening) return;
            MatchLobbyPanel.HostLanNext = true;
            menu.Show(MainMenuController.Panel.Host);
        }

        void Refresh()
        {
            Ensure();
            if (discovery == null) return;
            discovery.StopSearch(); discovery.StartSearch();
            notice = "Buscando de nuevo..."; noticeUntil = Time.unscaledTime + 1.5f;
        }

        void JoinRow(int i)
        {
            if (i >= shown.Length) return;
            var r = shown[i];
            Join(r.Address, r.GamePort);
        }

        void ConnectByIp()
        {
            Ensure();
            if (service == null) return;
            if (!LanDiscovery.TryParseAddress(ipInput.text, NetSessionService.LanPort, out string ip, out ushort port, out string error))
            { notice = error; noticeUntil = Time.unscaledTime + 6f; return; }
            PlayerPrefs.SetString(IpPref, ipInput.text.Trim());
            Join(ip, port);
        }

        void Join(string ip, ushort port)
        {
            Ensure();
            if (service == null || service.Busy || Listening) return;
            notice = "";
            service.JoinLan(ip, port);
        }

        static bool Listening => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        void Back()
        {
            if (Listening && service != null && !leaving) _ = LeaveThenBack();
            else menu.Show(MainMenuController.Panel.Play);
        }

        async System.Threading.Tasks.Task LeaveThenBack()
        {
            leaving = true;
            try { await service.Leave(); } finally { leaving = false; }
            if (this != null) menu.Show(MainMenuController.Panel.Play);
        }

        void Update()
        {
            if (menu.Current != MainMenuController.Panel.Lan) return;
            Ensure();
            var nm = NetworkManager.Singleton;
            bool listening = nm != null && nm.IsListening;
            // connected to the host: to the waiting room (same one as Internet matches)
            if (listening && nm.IsConnectedClient && NetLobbyState.Instance != null) { menu.Show(MainMenuController.Panel.Lobby); return; }
            bool busy = listening || leaving || (service != null && service.Busy);
            createButton.interactable = !busy;
            connectButton.interactable = !busy;
            ipInput.interactable = !busy;
            refreshButton.interactable = !busy;
            // the list
            var rooms = discovery != null ? discovery.Rooms : null;
            int n = rooms != null ? Mathf.Min(rooms.Count, rows.Length) : 0;
            if (shown.Length != n) shown = new LanDiscovery.Room[n];
            for (int i = 0; i < rows.Length; i++)
            {
                bool on = i < n;
                if (rows[i].activeSelf != on) rows[i].SetActive(on);
                if (!on) continue;
                var r = rooms[i]; shown[i] = r;
                string state = r.Full ? "  <color=#FF7A7A>LLENA</color>" : r.InMatch ? "  <color=#FFC83D>EN PARTIDA</color>" : "";
                string name = r.RoomName + state, info = $"Anfitrión: {r.HostName}   ·   {r.Players}/{r.MaxPlayers} jugadores   ·   {r.Address}";
                if (rowNames[i].text != name) rowNames[i].text = name;
                if (rowInfos[i].text != info) rowInfos[i].text = info;
                rowJoin[i].interactable = !busy && !r.Full;
            }
            RowsShown = n;
            if (empty != null)
            {
                bool showEmpty = n == 0;
                if (empty.gameObject.activeSelf != showEmpty) empty.gameObject.SetActive(showEmpty);
                if (showEmpty) empty.text = discovery != null && !string.IsNullOrEmpty(discovery.LastError) ? discovery.LastError
                                          : "Buscando partidas en tu red local...\n(si no aparece la de tu amigo, escribe su IP a la derecha)";
            }
            if (yourIp != null && Time.unscaledTime >= nextIpCheck)   // the network cards are read every 2 s, not every frame
            {
                nextIpCheck = Time.unscaledTime + 2f;
                var ips = LanDiscovery.LocalAddresses();
                string t = ips.Count > 0 ? "Tu IP en esta red: " + ips[0] : "Sin red local detectada";
                if (yourIp.text != t) yourIp.text = t;
            }
            // state and errors
            string s;
            if (Time.unscaledTime < noticeUntil || (notice.Length > 0 && !listening && (service == null || string.IsNullOrEmpty(service.LastError)))) s = notice;
            else if (service != null && !string.IsNullOrEmpty(service.LastError)) s = "<color=#ff9a8a>" + service.LastError + "</color>";
            else if (listening) s = service != null ? service.Status : "Conectando...";
            else s = n > 0 ? $"{n} {(n == 1 ? "partida encontrada" : "partidas encontradas")}. Pulsa UNIRSE o crea la tuya." : "";
            if (status.text != s) status.text = s;
        }
    }
}
