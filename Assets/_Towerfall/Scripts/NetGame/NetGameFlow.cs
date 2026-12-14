using System.Collections.Generic;
using System.Linq;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Online match flow on top of the existing network layer (NetSessionService, PF_NetPlayer, NetPlayerLink,
    /// NetCombat, NetHealth, NetDestructionSync), none of which is modified. Lives on the persistent session object
    /// (PF_NetSession: NetworkManager + UnityTransport + NetSessionService + this), created by the main menu.
    ///
    /// Lobby: the host creates the Relay session in the main menu; clients join there (or later, during the match).
    /// Match: the host loads TwinTowers_Definitivo for everyone through Netcode's scene management (one load per
    /// machine, the same map asset for all). Players are NOT created at connection (the NetworkManager has no player
    /// prefab): the host creates each player's PF_NetPlayer only once that client has finished loading the map
    /// (load event completed, or synchronisation completed for a late joiner), at its slot's spawn point, so nobody
    /// appears before the scene is ready, in the menu, or twice.
    ///
    /// The map scene is not modified on disk; when it loads in a network session it is adapted at runtime on every
    /// machine: its offline lab player is switched off, four spawn points (two per tower, inside, on floor 1) are
    /// added (first spawn, and NetHealth's fallback). The map's two per-team RespawnServices stay: NetHealth picks the one
    /// of each player's team for respawns.
    /// When the session ends, every machine returns to the main menu.
    /// </summary>
    public sealed class NetGameFlow : MonoBehaviour
    {
        public const string GameScene = "TwinTowers_Definitivo";
        public const string MenuScene = "MainMenu";

        /// <summary>
        /// Feet position and yaw of the four slots (slot % 2 = team: 0, 2 red; 1, 3 blue). Inside each tower on the
        /// floor-1 slab, either side of the offline lab spawn (0, 0.55, -15); blue = red turned 180 degrees about the
        /// midpoint (0, *, -73) of TwinTowers_Definitivo. Checked by the tests (capsule clear, floor under the feet).
        /// </summary>
        public static readonly (Vector3 feet, float yaw)[] SlotSpawns =
        {
            (new Vector3(-2.5f, 0.55f, -15f), 0f),     // slot 0, red
            (new Vector3(2.5f, 0.55f, -131f), 180f),   // slot 1, blue
            (new Vector3(2.5f, 0.55f, -15f), 0f),      // slot 2, red
            (new Vector3(-2.5f, 0.55f, -131f), 180f),  // slot 3, blue
            // 2026-12-13: 8 players (fallback points only: the first appearance is on a random platform of the team)
            (new Vector3(-7.5f, 0.55f, -15f), 0f),     // slot 4, red
            (new Vector3(7.5f, 0.55f, -131f), 180f),   // slot 5, blue
            (new Vector3(7.5f, 0.55f, -15f), 0f),      // slot 6, red
            (new Vector3(-7.5f, 0.55f, -131f), 180f),  // slot 7, blue
        };

        [SerializeField] GameObject playerPrefab;   // PF_NetPlayer
        [SerializeField] GameObject matchPrefab;    // PF_NetMatch (NetMatchState + NetDestructionSync + DestructionLog)
        [SerializeField] GameObject lobbyPrefab;    // PF_NetLobby (NetLobbyState)

        public static NetGameFlow Instance { get; private set; }
        /// <summary>Host: first appearances placed on a spawn platform (the rest: the slot's ground point).</summary>
        public int FirstSpawnsOnPlatforms { get; private set; }

        /// <summary>
        /// The real start rule (2026-12-09): 2 to 4 players, both teams with players and at most 2 each, all READY (LobbyRules.StartBlocker). Only the
        /// single-process Editor tests switch it off; they then use <see cref="MinPlayersToStart"/>.
        /// </summary>
        public static bool RequireFullTeams = true;
        /// <summary>Test-only rule when <see cref="RequireFullTeams"/> is off: players needed to start.</summary>
        public static int MinPlayersToStart = LobbyRules.MinPlayersToStart;

        /// <summary>Host: why the match cannot start now, null when it can (the same check the button and StartMatch use).</summary>
        public string StartBlocker()
        {
            if (nm == null || !nm.IsServer) return "Solo el anfitrion inicia la partida.";
            if (InGame || starting) return "La partida ya se esta iniciando.";
            int players = nm.ConnectedClientsIds.Count;
            if (!RequireFullTeams)
                return LobbyRules.CanStart(players, MinPlayersToStart) ? null : $"Hacen falta al menos {MinPlayersToStart} jugadores.";
            var lobby = NetLobbyState.Instance;
            if (lobby == null || !lobby.IsSpawned) return "La sala no esta lista.";
            return lobby.StartBlocker(players);
        }

        /// <summary>True from the moment the host starts loading the map until the session ends (no second start).</summary>
        public bool Starting => starting;
        bool starting;
        public int StartsRefused { get; private set; }

        /// <summary>Why the last session ended (shown by the menu when it comes back). Cleared when read.</summary>
        public static string EndMessage { get; set; } = "";

        public bool InGame => ActiveSceneName == GameScene;

        // Name of the active scene, kept up to date by the scene manager's event: reading Scene.name creates a new string
        // every time, and InGame is asked several times per frame (HUD, cameras).
        static string activeSceneName;
        static string ActiveSceneName => activeSceneName ??= SceneManager.GetActiveScene().name;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void TrackActiveScene()
        {
            activeSceneName = null;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        static void OnActiveSceneChanged(Scene previous, Scene next) => activeSceneName = next.name;
        public int PlayersSpawned { get; private set; }
        public int PlayersRefused { get; private set; }
        public bool ScenePrepared { get; private set; }

        NetworkManager nm;
        NetSessionService service;
        Camera lobbyCamera;
        AudioListener lobbyListener;
        bool sceneEventsHooked, returningToMenu;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            nm = GetComponent<NetworkManager>();
            service = GetComponent<NetSessionService>();
            lobbyListener = gameObject.AddComponent<AudioListener>();
            lobbyListener.enabled = false;
            SceneManager.sceneLoaded += OnUnitySceneLoaded;
            // Subscribed here, not in Start: a session can be started in the same frame the object is created.
            nm.OnServerStarted += OnServerStarted;
            nm.OnClientStarted += HookSceneEvents;
            nm.OnClientStarted += KeepRunningInBackground;
            nm.OnServerStopped += OnStopped;
            nm.OnClientStopped += OnStopped;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnUnitySceneLoaded;
            if (nm != null)
            {
                nm.OnServerStarted -= OnServerStarted;
                nm.OnClientStarted -= HookSceneEvents;
                nm.OnClientStarted -= KeepRunningInBackground;
                nm.OnServerStopped -= OnStopped;
                nm.OnClientStopped -= OnStopped;
            }
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ session start / end

        void OnServerStarted()
        {
            HookSceneEvents();
            if (lobbyPrefab != null && NetLobbyState.Instance == null)
            {
                var lobby = Instantiate(lobbyPrefab);
                DontDestroyOnLoad(lobby);
                lobby.GetComponent<NetworkObject>().Spawn(destroyWithScene: false);   // survives the map load
            }
            Debug.Log("[TFNET] sesion iniciada (anfitrion), sala en el menu principal");
        }

        void HookSceneEvents()
        {
            if (sceneEventsHooked || nm.SceneManager == null) return;
            sceneEventsHooked = true;
            nm.SceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
            nm.SceneManager.OnSynchronizeComplete += OnSynchronizeComplete;
            nm.SceneManager.OnSceneEvent += TrackMapLoad;
        }

        // 2026-12-13 (found by the 4-player LAN test): a player who leaves / loses the connection while the map is loading
        // stayed in the map, offline, when the load finished. The map load of this machine is followed, and a session that
        // ended during it sends the player back to the menu as soon as the map has loaded.
        bool mapLoading, backToMenuAfterLoad;
        void TrackMapLoad(SceneEvent e)
        {
            if (nm == null || e.ClientId != nm.LocalClientId || e.SceneName != GameScene) return;
            if (e.SceneEventType == SceneEventType.Load) mapLoading = true;
            else if (e.SceneEventType == SceneEventType.LoadComplete) mapLoading = false;
        }

        /// <summary>
        /// While a network session runs the game must not pause when its window loses focus (Alt+Tab, another window):
        /// a paused host freezes the match for everyone and a paused client stops sending and receiving. Restored when
        /// the session ends, so offline play keeps the project setting. (Host and client both raise OnClientStarted.)
        /// </summary>
        void KeepRunningInBackground()
        {
            if (!runInBackgroundForced) { runInBackgroundBefore = Application.runInBackground; runInBackgroundForced = true; }
            Application.runInBackground = true;
        }

        bool runInBackgroundForced, runInBackgroundBefore;

        void OnStopped(bool wasHost)
        {
            if (runInBackgroundForced) { Application.runInBackground = runInBackgroundBefore; runInBackgroundForced = false; }
            if (nm.SceneManager != null && sceneEventsHooked)
            {
                nm.SceneManager.OnLoadEventCompleted -= OnLoadEventCompleted;
                nm.SceneManager.OnSynchronizeComplete -= OnSynchronizeComplete;
            }
            if (nm.SceneManager != null) nm.SceneManager.OnSceneEvent -= TrackMapLoad;
            sceneEventsHooked = false;
            starting = false;
            if (mapLoading && SceneManager.GetActiveScene().name == MenuScene) { backToMenuAfterLoad = true; Debug.Log("[TFNET] sesion terminada durante la carga del mapa: se volvera al menu al terminar"); }
            mapLoading = false;
            PlayersSpawned = 0;
            Towerfall.Combat.ExplosionSystem.ProtectOwnStructure = false;   // offline play is unchanged
            if (!wasHost && string.IsNullOrEmpty(EndMessage) && !service.LeftOnPurpose)
            {
                bool inRoom = SceneManager.GetActiveScene().name == MenuScene;
                bool hostClosed = string.IsNullOrEmpty(service.LastError) || service.LastError.Contains("host shutting down") || service.LastError == NetSessionService.HostClosedMessage;
                EndMessage = !hostClosed ? service.LastError : inRoom ? "El anfitrion ha cerrado la sala." : "El anfitrion ha cerrado la partida.";
            }
            if (SceneManager.GetActiveScene().name != MenuScene && !returningToMenu)   // host: server and client stop events both arrive
            {
                returningToMenu = true;
                Debug.Log("[TFNET] sesion terminada: vuelta al menu principal");
                SceneManager.LoadScene(MenuScene);
            }
        }

        // ------------------------------------------------------------------ host: match

        /// <summary>Host: loads the match map on every machine. Players are created as each one finishes loading.</summary>
        public bool StartMatch()
        {
            if (nm == null || !nm.IsServer || nm.SceneManager == null) return false;
            // the host decides: whatever the buttons of any machine showed, the rule is checked here, once
            string blocker = StartBlocker();
            if (blocker != null)
            {
                StartsRefused++;
                Debug.Log($"[TFNET] inicio rechazado: {blocker}");
                return false;
            }
            starting = true;                                                   // a second call (double click, race) is refused
            if (NetLobbyState.Instance != null) NetLobbyState.Instance.ServerLock();   // no team / name / READY change any more
            var status = nm.SceneManager.LoadScene(GameScene, LoadSceneMode.Single);
            Debug.Log($"[TFNET] iniciar partida: cargando {GameScene} para {nm.ConnectedClientsIds.Count} jugadores ({status})");
            if (status != SceneEventProgressStatus.Started)
            {
                starting = false;
                if (NetLobbyState.Instance != null && NetLobbyState.Instance.IsSpawned) NetLobbyState.Instance.InMatch.Value = false;
                return false;
            }
            return true;
        }

        void OnLoadEventCompleted(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
        {
            if (!nm.IsServer || sceneName != GameScene) return;
            if (NetLobbyState.Instance != null) NetLobbyState.Instance.InMatch.Value = true;
            if (matchPrefab != null && FindAnyObjectByType<NetDestructionSync>() == null)
                Instantiate(matchPrefab).GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            foreach (var id in completed) SpawnPlayer(id);
            foreach (var id in timedOut) Debug.LogWarning($"[TFNET] el cliente {id} no termino de cargar el mapa a tiempo; aparecera al sincronizarse");
        }

        void OnSynchronizeComplete(ulong clientId)
        {
            if (nm.IsServer && InGame) SpawnPlayer(clientId);   // late joiner: the map is loaded on its machine now
        }

        void SpawnPlayer(ulong clientId)
        {
            if (!nm.IsServer || !InGame || playerPrefab == null) return;
            if (!nm.ConnectedClients.TryGetValue(clientId, out var client)) return;
            if (client.PlayerObject != null) return;                           // never twice
            int slot = service.TryGetSlot(clientId, out int s) ? s : (int)(clientId % NetSessionService.MaxPlayers);
            var (feet, yaw) = SlotSpawns[((slot % SlotSpawns.Length) + SlotSpawns.Length) % SlotSpawns.Length];
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            // 2026-12-13 (user's request): the first appearance is on a RANDOM spawn platform of the player's team (any floor),
            // as the respawns are; the slot's ground point stays as the fallback (no platform of the team ready / free)
            var team = Towerfall.Netcode.NetPlayerLink.TeamOf(slot);
            var platforms = Towerfall.Netcode.NetHealth.ServiceFor(team);
            if (platforms != null && platforms.TryGetSpawn(team, null, out var onPlatform, out var facing, out var platform, requireSettled: false)
                    == Towerfall.Spawners.RespawnResult.Spawned)
            { feet = onPlatform; rotation = facing; FirstSpawnsOnPlatforms++; Debug.Log($"[TFNET] primera aparicion en la plataforma {platform.name}"); }
            var player = Instantiate(playerPrefab, feet, rotation);
            player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
            PlayersSpawned++;
            Debug.Log($"[TFNET] jugador del cliente {clientId} creado en el hueco {slot} ({feet:F1})");
            // the match clock (time limit, random events) starts with the first player in the map; StartMatch is idempotent
            var match = NetMatchState.Instance;
            if (match != null && match.IsSpawned) match.StartMatch();
        }

        // ------------------------------------------------------------------ map scene adaptation (every machine)

        void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ScenePrepared = false;
            if (scene.name == MenuScene) returningToMenu = false;
            if (scene.name == GameScene && backToMenuAfterLoad && (nm == null || !nm.IsListening))
            {
                backToMenuAfterLoad = false; returningToMenu = true;
                if (string.IsNullOrEmpty(EndMessage)) EndMessage = service != null && service.LeftOnPurpose ? "" : "Se perdio la conexion mientras se cargaba la partida.";
                Debug.Log("[TFNET] el mapa termino de cargar sin sesion: vuelta al menu principal");
                SceneManager.LoadScene(MenuScene);
                return;
            }
            backToMenuAfterLoad = false;
            if (scene.name != GameScene || nm == null || !nm.IsListening) return;
            PrepareScene(scene);
        }

        /// <summary>Runtime only, nothing saved: offline player off, spawn points added.</summary>
        void PrepareScene(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            foreach (var pc in roots.SelectMany(r => r.GetComponentsInChildren<Towerfall.Player.PrototypePlayerController>(true)))
                if (pc.GetComponent<NetworkObject>() == null) pc.gameObject.SetActive(false);              // the lab player
            var pointsGo = new GameObject("NetSpawnPoints (partida online)");
            SceneManager.MoveGameObjectToScene(pointsGo, scene);
            var points = new Transform[SlotSpawns.Length];
            for (int i = 0; i < SlotSpawns.Length; i++)
            {
                var p = new GameObject($"Spawn_{i}").transform;
                p.SetParent(pointsGo.transform, false);
                p.SetPositionAndRotation(SlotSpawns[i].feet, Quaternion.Euler(0f, SlotSpawns[i].yaw, 0f));
                points[i] = p;
            }
            pointsGo.AddComponent<NetSpawnPoints>().Points = points;
            lobbyCamera = roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).FirstOrDefault(c => c.name == "Overview Camera");
            ScenePrepared = true;
            Towerfall.Combat.ExplosionSystem.ProtectOwnStructure = true;   // online: a team's explosions spare its own structure
            // the destruction lab's debug panel (stats, F1 panel, F5 reload) is not part of an online match: switched off
            // here only (the component stays; the labs and offline play keep it)
            foreach (var dbg in roots.SelectMany(r => r.GetComponentsInChildren<Towerfall.Diagnostics.DestructionDebugHUD>(true))) dbg.enabled = false;
            Debug.Log($"[TFNET] mapa preparado para la partida online: jugador local de laboratorio desactivado, {points.Length} puntos de aparicion, estructura propia protegida");
        }

        void Update()
        {
            // Until this machine's own player exists, the map's overview camera shows the match (one camera, one listener).
            bool waiting = InGame && nm != null && nm.IsListening && PlayerRegistry.Local == null;
            if (lobbyCamera != null && lobbyCamera.enabled != waiting) lobbyCamera.enabled = waiting;
            if (lobbyListener.enabled != (waiting && lobbyCamera != null)) lobbyListener.enabled = waiting && lobbyCamera != null;
        }
    }
}
