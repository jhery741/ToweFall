using System.Linq;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Lobby / connection menu of the multiplayer test (IMGUI, right side; the scene's debug HUD uses the left side).
/// Host: create match (Relay code), see the code and n/4 players, start the match. Client: type the code and join.
/// Escape frees the mouse; F1 shows / hides the menu during the match.
/// In a build (not in the Editor) it also applies the light settings for the test: quality "Mobile"
/// (render scale 0.8, 1 shadow cascade, no SSAO) and a 1280x720 window, unless set on the command line.
/// </summary>
[RequireComponent(typeof(NetSessionService))]
public sealed class NetTestMenu : MonoBehaviour
{
    [SerializeField] ushort port = 7777;
    [Tooltip("Camera that shows the scene before the local player exists (switched off afterwards).")]
    [SerializeField] Camera lobbyCamera;
    [SerializeField] bool showDirectOptions = false;

    string code = "", ip = "127.0.0.1";
    bool menuVisible = true, wasStarted;
    NetSessionService service;

    void Awake()
    {
        service = GetComponent<NetSessionService>();
        if (!Application.isEditor) ApplyBuildSettings();
    }

    static void ApplyBuildSettings()
    {
        var names = QualitySettings.names;
        int low = System.Array.IndexOf(names, "Mobile");
        if (low >= 0) QualitySettings.SetQualityLevel(low, true);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = Application.isBatchMode ? 30 : 60;
        Application.runInBackground = true;      // several copies on one PC keep running when not focused
        var args = System.Environment.GetCommandLineArgs();
        if (!Application.isBatchMode && !args.Contains("-screen-width")) Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
    }

    void Update()
    {
        if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame) menuVisible = !menuVisible;
        if (lobbyCamera != null) lobbyCamera.enabled = PlayerRegistry.Local == null;
        bool started = NetMatchState.Instance != null && NetMatchState.Instance.IsStarted;
        if (started && !wasStarted) menuVisible = false;          // the host started: close the lobby on every machine
        wasStarted = started;
    }

    public static int PlayersInMatch()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return 0;
        return nm.IsServer ? nm.ConnectedClientsIds.Count : PlayerRegistry.Players.Count(p => p != null && p.isActiveAndEnabled);
    }

    void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        bool connected = nm != null && nm.IsListening;
        int players = PlayersInMatch();
        bool started = NetMatchState.Instance != null && NetMatchState.Instance.IsStarted;

        if (!menuVisible)
        {
            var mine = PlayerRegistry.Local != null ? PlayerRegistry.Local.GetComponent<NetHealth>() : null;
            string life = mine == null ? "" : mine.Dead.Value ? "   MUERTO - reapareces en 3 s" : $"   Vida {mine.Health.Value:0}";
            GUI.Label(new Rect(Screen.width - 520, 8, 510, 22), $"Codigo {service.Code}   Jugadores {players}/{NetSessionService.MaxPlayers}{life}   (F1 menu, Esc raton, clic dispara)");
            return;
        }

        GUILayout.BeginArea(new Rect(Screen.width - 440, 10, 430, 470), GUI.skin.box);
        GUILayout.Label("<b>TOWERFALL - prueba multijugador (4 jugadores, Relay)</b>", Rich());
        GUILayout.Label("Esc libera el raton para usar este menu. F1 lo oculta.");

        if (!connected)
        {
            GUI.enabled = !service.Busy;
            if (GUILayout.Button("CREAR PARTIDA (anfitrion)", GUILayout.Height(32))) _ = service.HostWithCode();
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Codigo:", GUILayout.Width(55));
            code = GUILayout.TextField(code.ToUpperInvariant(), 12, GUILayout.Width(150));
            if (GUILayout.Button("UNIRSE", GUILayout.Height(24))) _ = service.JoinWithCode(code);
            GUILayout.EndHorizontal();
            if (showDirectOptions)
            {
                GUILayout.Label("Solo pruebas locales (sin Relay):");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Anfitrion IP")) service.HostDirect(port);
                ip = GUILayout.TextField(ip, 40, GUILayout.Width(110));
                if (GUILayout.Button("Cliente IP")) service.JoinDirect(ip, port);
                GUILayout.EndHorizontal();
            }
            GUI.enabled = true;
        }
        else
        {
            if (nm.IsServer)
            {
                GUILayout.Label($"<size=22><b>CODIGO: {service.Code}</b></size>", Rich());
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copiar codigo", GUILayout.Width(120)) && service.Code.Length > 0) GUIUtility.systemCopyBuffer = service.Code;
                GUILayout.Label("Daselo a los otros jugadores.");
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label($"Partida: {(service.Code.Length > 0 ? service.Code : "-")}   ({(nm.IsConnectedClient ? "conectado" : "conectando...")})");

            GUILayout.Label($"<size=18><b>Jugadores: {players}/{NetSessionService.MaxPlayers}</b></size>", Rich());
            foreach (var p in PlayerRegistry.Players.Where(p => p != null && p.isActiveAndEnabled).OrderBy(p => p.PlayerId))
            {
                var h = p.GetComponent<NetHealth>();
                string hp = h != null ? (h.Dead.Value ? "  MUERTO (reaparece en 3 s)" : $"  vida {h.Health.Value:0}") + $"  muertes {h.Deaths.Value}" : "";
                GUILayout.Label($"   {p.DisplayName}  - equipo {(p.Team == Towerfall.Gameplay.Team.Red ? "rojo" : "azul")}{(p.IsLocal ? "  (tu)" : "")}{hp}");
            }

            if (nm.IsServer && !started)
            {
                if (GUILayout.Button(players >= 2 ? "INICIAR PARTIDA" : "INICIAR PARTIDA (esperando jugadores)", GUILayout.Height(28)) && NetMatchState.Instance != null)
                { NetMatchState.Instance.StartMatch(); menuVisible = false; }
            }
            else GUILayout.Label(started ? "Partida iniciada." : "Esperando a que el anfitrion inicie la partida (ya puedes moverte).");

            GUI.enabled = !service.Busy;
            if (GUILayout.Button("Salir de la partida")) _ = service.Leave();
            GUI.enabled = true;
        }

        GUILayout.Space(4);
        GUILayout.Label("Estado: " + service.Status);
        if (!string.IsNullOrEmpty(service.LastError)) GUILayout.Label("<color=#ff8080>Error: " + service.LastError + "</color>", Rich());
        GUILayout.EndArea();

    }

    static GUIStyle rich;
    static GUIStyle Rich() { if (rich == null) rich = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true }; return rich; }
}
