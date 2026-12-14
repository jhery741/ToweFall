using System.IO;
using System.Linq;
using System.Text;
using Towerfall.Menu;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Command-line automation to test the online flow with several copies of the build on one PC. Inactive (and not
    /// even created) without arguments, so a normal player never notices it. It drives the REAL main menu: it presses
    /// CREAR PARTIDA / types the code and presses CONECTAR / presses INICIAR PARTIDA, like a person would.
    ///   -tfhost                 create a match from the menu
    ///   -tfcodefile PATH        host: write the Relay code to PATH
    ///   -tfjoinfile PATH        join with the code read from PATH (waits until the file exists)
    ///   -tfjoin CODE            join with CODE
    ///   -tfjoindelay SECONDS    wait before joining (late join tests)
    ///   -tfstartat N            host: press INICIAR PARTIDA once N players are connected
    ///   -tfbot                  move the own player with a virtual keyboard (square, jumps)
    ///   -tfshoot SECONDS        fire the bazooka every SECONDS through NetCombat (other player / a block)
    ///   -tfleave SECONDS        leave the match from the HUD path after SECONDS (and quit)
    ///   -tfstatus SECONDS       write a [TFSTAT] line every SECONDS (default 3)
    ///   -tfmaxtime SECONDS      quit after SECONDS (default 900)
    ///   -tfname NAME            waiting room: type NAME in TU NOMBRE (as a person would) and confirm it
    ///   -tfready SECONDS        waiting room: press READY SECONDS after this player appears in the room
    ///   -tfunready SECONDS      waiting room: press READY again (cancel) at SECONDS after appearing in the room
    ///   -tfprestart             host: once the -tfstartat players (at least 2) are in the room but not all READY, call StartMatch (must be refused)
    ///   -tftryfull              waiting room: once both teams have 2 players, ask for the other team (must be refused)
    ///   -tfrejoin SECONDS       waiting room: SECONDS after appearing, leave the room (SALIR) and join again with the code
    ///   -tfroomshots "A,B"      waiting room: screenshots A, B seconds after appearing in the room (with -tfshotdir)
    ///   -tfmatchshots "A,B"     screenshots at A, B seconds of MATCH time (roulette calendar), with -tfshotdir
    ///   -tfleavem SECONDS       leave the match at SECONDS of match time and quit (late join / reconnection tests)
    ///   -tfwheelat / -tfwheelleave SECONDS (match time): stand in front of the roulette / go back to the tower
    ///   -tfcannonat S [-tfcannonevery E] [-tfcannonn N]  (match time) from S, every E s (default 30), N times (default 3):
    ///                           walk into a cannon of the own team (front and back in turn), aim at the enemy front
    ///                           terrace with the power that reaches it, fire 2 s later; the landing is logged
    ///   -tfcannonbreak S        host, match time S: explosions under red front-right (cannon 0) until it loses its support
    ///   (with -tfready: READY is pressed again after a team change or a rejoin, as a person would)
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class NetGameAutoTest : MonoBehaviour
    {
        string codeFile, joinCode, joinFile, teamArg, loseTeam;
        float teamAt = -1f, loseAt = -1f, killAt = -1f, nextKill;
        bool lost;
        float swordAt = -1f, nextSword; int swordLeft; bool swordMate;
        string boomTeam; float boomAt = -1f;
        float bombAt = -1f, nextBomb; int bombLeft; bool bombEnemy;
        float domAt = -1f, domLeaveAt = -1f;
        // per player: times its Animator ENTERED the sword "Attack" state on this machine (the animation really played)
        readonly System.Collections.Generic.Dictionary<ulong, int> attackStates = new();
        readonly System.Collections.Generic.Dictionary<ulong, bool> inAttack = new();
        bool host, bot, hostPressed, joinPressed, wroteCode, statusDue, lanHost; string lanJoin;
        string nameArg; float readyAfter = -1f, unreadyAfter = -1f, roomSince = -1f, readyOrig = -1f, rejoinAfter = -1f, readyAgainAt = -1f; bool preStart, tryFull, nameTyped;
        Towerfall.Gameplay.Team? lastTeam; bool wasReady;
        readonly System.Collections.Generic.List<float> roomShots = new();
        readonly System.Collections.Generic.List<float> matchShots = new();
        float leaveAtMatch = -1f; bool abilityOn;
        float cannonAt = -1f, cannonEvery = 30f, cannonFireAt = -1f, cannonBreakAt = -1f, cannonEnterAt = -1f; int cannonLeft, cannonShot, cannonTarget = -1;
        static float MatchSeconds => NetAbilityRoulette.Instance != null && NetAbilityRoulette.Instance.IsSpawned ? NetAbilityRoulette.Instance.Elapsed : -1f;
        int startAt = -1, startAtOrig = -1, shotCount;
        float shootEvery = -1f, nextShot, leaveAt = -1f, statusEvery = 3f, maxTime = 900f, nextStatus, botPhase, joinDelay;
        Keyboard botKeyboard;
        System.Random rnd;

        static string Arg(string[] a, string name) { int i = System.Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static float F(string s, float d) => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            if (!a.Any(x => x.StartsWith("-tf"))) return;
            // Only in builds of the real game (main menu first). MP_NetTest builds have their own NetAutoTest with the same arguments.
            if (UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath("Assets/_Towerfall/Scenes/MainMenu.unity") < 0) return;
            var go = new GameObject("NetGameAutoTest");
            DontDestroyOnLoad(go);
            go.AddComponent<NetGameAutoTest>();
        }

        void Awake()
        {
            var a = System.Environment.GetCommandLineArgs();
            host = a.Contains("-tfhost"); bot = a.Contains("-tfbot");
            teamArg = Arg(a, "-tfteam"); teamAt = F(Arg(a, "-tfteamat"), 0f);   // waiting room: red|blue, after N s
            // host, victory test: at -tfloseat s the team -tfloseteam loses every spawn platform (they fall out of the
            // world, as after a collapse); from -tfkillat s its living players are hit by explosions until all are dead.
            // sword test: from -tfswordat s (or -tfswordmate s: a TEAM-MATE as target) this player takes the sword out, stands
            // 1 m in front of the nearest enemy (team-mate) facing it and attacks -tfswordn times (default 4), one every 2 s.
            swordAt = F(Arg(a, "-tfswordat"), -1f);
            if (swordAt < 0f && (swordAt = F(Arg(a, "-tfswordmate"), -1f)) >= 0f) swordMate = true;
            swordLeft = int.TryParse(Arg(a, "-tfswordn"), out int sn) ? sn : 4;
            // bomb test: from -tfbombat s this player drops -tfbombn bombs (default 2), one every 5 s; with -tfbombenemy it first
            // stands inside the ENEMY tower (its slot point), otherwise where it is (its own tower).
            bombAt = F(Arg(a, "-tfbombat"), -1f); bombLeft = int.TryParse(Arg(a, "-tfbombn"), out int bn) ? bn : 2; bombEnemy = a.Contains("-tfbombenemy");
            // roulette view (2026-12-09, the domination point is gone): at -tfwheelat s OF MATCH this player stands on the
            // bridge 7 m in front of the roulette, facing it; at -tfwheelleave s it goes back to its tower's slot point
            domAt = F(Arg(a, "-tfwheelat"), -1f); domLeaveAt = F(Arg(a, "-tfwheelleave"), -1f);
            boomTeam = Arg(a, "-tfboomteam"); boomAt = F(Arg(a, "-tfboomat"), -1f);   // host: one explosion on each living player of that team
            loseTeam = Arg(a, "-tfloseteam"); loseAt = F(Arg(a, "-tfloseat"), -1f); killAt = F(Arg(a, "-tfkillat"), -1f);
            nameArg = Arg(a, "-tfname"); readyAfter = F(Arg(a, "-tfready"), -1f); unreadyAfter = F(Arg(a, "-tfunready"), -1f);
            var rs = Arg(a, "-tfroomshots");
            if (rs != null) foreach (var x in rs.Split(',')) if (float.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) roomShots.Add(v);
            var ms = Arg(a, "-tfmatchshots");
            if (ms != null) foreach (var x in ms.Split(',')) if (float.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) matchShots.Add(v);
            leaveAtMatch = F(Arg(a, "-tfleavem"), -1f);
            rematches = (int)F(Arg(a, "-tfrematch"), 0f);
            pauseAt = F(Arg(a, "-tfpauseat"), -1f);
            cannonAt = F(Arg(a, "-tfcannonat"), -1f); cannonEvery = F(Arg(a, "-tfcannonevery"), 30f); cannonLeft = int.TryParse(Arg(a, "-tfcannonn"), out int cn) ? cn : 3;
            cannonBreakAt = F(Arg(a, "-tfcannonbreak"), -1f);
            preStart = a.Contains("-tfprestart"); tryFull = a.Contains("-tftryfull"); readyOrig = readyAfter; rejoinAfter = F(Arg(a, "-tfrejoin"), -1f);
            codeFile = Arg(a, "-tfcodefile"); joinCode = Arg(a, "-tfjoin"); joinFile = Arg(a, "-tfjoinfile");
            // 2026-12-13, LAN: -tflan (host: a LAN match, no Relay); -tflanjoin auto|IP[:port] (client: the first match found
            // by the LAN search, or that address typed in CONECTAR POR IP)
            lanHost = a.Contains("-tflan"); lanJoin = Arg(a, "-tflanjoin");
            if (int.TryParse(Arg(a, "-tfstartat"), out int n)) startAt = n;
            startAtOrig = startAt;
            leaveAt = F(Arg(a, "-tfleave"), -1f); statusEvery = F(Arg(a, "-tfstatus"), 3f); maxTime = F(Arg(a, "-tfmaxtime"), 900f);
            shootEvery = F(Arg(a, "-tfshoot"), -1f); joinDelay = F(Arg(a, "-tfjoindelay"), 0f);
            // match extras: -tfevents "meteors@40,supply@70" (host forces events), -tftimeup T (host: 5 s left at T),
            // -tfhookat S [-tfhookn N] (hook every 6 s), -tfmineat S [-tfminen N] (mine every 9 s), -tfguardat S (guard up with the sword)
            eventPlan = Arg(a, "-tfevents"); timeUpAt = F(Arg(a, "-tftimeup"), -1f);
            hudCards = Arg(a, "-tfhudcards"); noCap = Has(a, "-tfnocap"); oldHud = Has(a, "-tfoldhud");
            perf = Has(a, "-tfperf"); ablate = Has(a, "-tfablate");   // 2026-12-13: [TFPERF] every 5 s in the match (frame times, GC, network objects)
            // -tfplace "x,y,z,yaw": once the own player exists, put it there (the same view in every performance run)
            var placeArg = Arg(a, "-tfplace");
            if (placeArg != null)
            {
                var v = placeArg.Split(',');
                if (v.Length == 4 && float.TryParse(v[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float px)
                    && float.TryParse(v[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float py)
                    && float.TryParse(v[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pz)
                    && float.TryParse(v[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pyaw))
                { placeAt = new Vector3(px, py, pz); placeYaw = pyaw; placePending = true; }
            }   // 2026-12-12: HUD redesign checks
            if (Has(a, "-tfmute")) Towerfall.Audio.Sfx.Muted = true;                                      // 2026-12-13: audio cost comparison
            stressAt = F(Arg(a, "-tfstress"), -1f);
            hookAt = F(Arg(a, "-tfhookat"), -1f); hookLeft = int.TryParse(Arg(a, "-tfhookn"), out int hn) ? hn : 4;
            mineAt = F(Arg(a, "-tfmineat"), -1f); mineLeft = int.TryParse(Arg(a, "-tfminen"), out int mn) ? mn : 2;
            guardAt = F(Arg(a, "-tfguardat"), -1f);
            // -tfslamat S: ground slam (sword) every 11 s, 3 times; -tfshots "60,95" + -tfshotdir DIR: screenshots at those seconds
            slamAt = F(Arg(a, "-tfslamat"), -1f); shotDir = Arg(a, "-tfshotdir");
            grabAt = F(Arg(a, "-tfgrabcrate"), -1f);
            healAt = F(Arg(a, "-tfhealall"), -1f);
            bombNearAt = F(Arg(a, "-tfbombnear"), -1f);
            pushTestAt = F(Arg(a, "-tfpushtest"), -1f);   // host: rocket vs bomb push measurement (separate and simultaneous)
            if (pushTestAt >= 0f) NetHealth.LogPushes = true;   // host: one of its bombs next to every other player (2.5 / 3 / 3.5 m)   // host: grants Recuperacion to every living player at that second
            frontCam = a.Contains("-tffrontcam"); frontCamUntil = F(Arg(a, "-tffrontcamuntil"), -1f);   // front camera until that second (then the player's own view)   // screenshots from a camera in front (3/4) of the local player
            swordOutAt = F(Arg(a, "-tfswordout"), -1f); guardEnd = F(Arg(a, "-tfguardend"), -1f);   // sword out (no attack) / guard down   // from S: walk (teleport) onto the first landed supply crate
            // 2026-12-13: menu screenshots: -tfmenushots "A,B" (seconds since start) and -tfmenupanels "Play@4,Credits@8" (with -tfshotdir)
            var menuShotsArg = Arg(a, "-tfmenushots");
            if (menuShotsArg != null) foreach (var x in menuShotsArg.Split(',')) if (float.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float menuAt)) menuShots.Add(menuAt);
            var panelsArg = Arg(a, "-tfmenupanels");
            if (panelsArg != null) foreach (var x in panelsArg.Split(','))
            {
                var kv = x.Split('@');
                if (kv.Length == 2 && System.Enum.TryParse(kv[0], out MainMenuController.Panel mp) && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mt)) menuPanels.Add((mp, mt));
            }
            var shotsArg = Arg(a, "-tfshots");
            if (shotsArg != null) foreach (var x in shotsArg.Split(',')) if (float.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float st)) shots.Add(st);
            Application.runInBackground = true;
            if (!Application.isEditor) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = Application.isBatchMode ? 30 : 60; }
            if (noCap) Application.targetFrameRate = -1;                 // measure the real frame rate (HUD cost)
            // -tfres 1600x900: this run only, windowed (the player's saved options are not touched)
            // -tfquality N: graphics preset for this run only (0 Baja, 1 Media, 2 Alta; the player's saved options are not touched)
            if (int.TryParse(Arg(a, "-tfquality"), out int ql) && ql >= 0 && ql < QualitySettings.names.Length)
            { QualitySettings.SetQualityLevel(ql, true); Debug.Log($"[TFSTAT] prueba: calidad {QualitySettings.names[ql]}"); }
            var res = Arg(a, "-tfres");
            if (res != null && res.Split('x') is { Length: 2 } wh && int.TryParse(wh[0], out int rw) && int.TryParse(wh[1], out int rh))
            { Screen.SetResolution(rw, rh, FullScreenMode.Windowed); Debug.Log($"[TFSTAT] prueba: resolucion {rw}x{rh}"); }
            Debug.Log($"[TFSTAT] autotest host={host} join={joinCode ?? joinFile} bot={bot} startAt={startAt} leave={leaveAt} batch={Application.isBatchMode}");
        }

        // 2026-12-13, -tfrematch N: after a finished match brings everybody back to the menu, play N more matches the same way
        // (host creates again, clients join again, the timed test steps are shifted by the time since the first creation)
        string lastJoinCode; float pauseAt = -1f, pauseCloseAt = -1f;
        int rematches; bool wasInGameOver; float firstPressAt = -1f; int matchNumber = 1;
        void RematchStep(float t, MainMenuController menu)
        {
            var flow = NetGameFlow.Instance;
            var ms = NetMatchState.Instance;
            bool inGame = flow != null && flow.InGame;
            if (inGame && ms != null && ms.IsSpawned && ms.IsOver) wasInGameOver = true;
            if (!wasInGameOver || inGame || menu == null || rematches <= 0) return;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;   // still leaving
            wasInGameOver = false; rematches--; matchNumber++;
            float shift = t - firstPressAt;
            if (loseAt >= 0f) loseAt += shift; if (killAt >= 0f) killAt += shift;
            lost = false; nextKill = 0f;
            hostPressed = false; joinPressed = false; wroteCode = false; startAt = startAtOrig; readyAfter = readyOrig;
            joinDelay = t + (host ? 1f : 6f);
            firstPressAt = t;
            Debug.Log($"[TFSTAT] revancha: de vuelta en el menu, empezando la partida numero {matchNumber}");
        }

        static MainMenuController Menu => FindAnyObjectByType<MainMenuController>();
        static MatchLobbyPanel Lobby => FindAnyObjectByType<MatchLobbyPanel>();

        readonly System.Collections.Generic.List<float> menuShots = new();
        readonly System.Collections.Generic.List<(MainMenuController.Panel panel, float at)> menuPanels = new();

        void MenuShots(float t, MainMenuController menu)
        {
            for (int i = menuPanels.Count - 1; i >= 0; i--)
                if (t >= menuPanels[i].at) { menu.Show(menuPanels[i].panel); Debug.Log($"[TFSTAT] menu: panel {menuPanels[i].panel}"); menuPanels.RemoveAt(i); }
            for (int i = menuShots.Count - 1; i >= 0; i--)
                if (t >= menuShots[i])
                {
                    string file = Path.Combine(shotDir, $"menu_{menuShots[i] * 10f:0000}.png");
                    ScreenCapture.CaptureScreenshot(file);
                    Debug.Log($"[TFSTAT] captura de menu {file} (panel {menu.Current})");
                    menuShots.RemoveAt(i);
                }
        }

        void Update()
        {
            float t = Time.realtimeSinceStartup;
            var nm = NetworkManager.Singleton;
            var menu = Menu; var lobby = Lobby;
            if (menu != null && shotDir != null) MenuShots(t, menu);
            RematchStep(t, menu);
            // -tfpauseat S: open the PAUSA menu at S (realtime) for 4 s (screenshots)
            if (pauseAt >= 0f && t >= pauseAt && ArcadeHud.Instance != null && ArcadeHud.Instance.Pause != null && NetGameFlow.Instance != null && NetGameFlow.Instance.InGame)
            { pauseAt = -1f; pauseCloseAt = t + 4f; ArcadeHud.Instance.Pause.SetOpen(true); Debug.Log("[TFSTAT] prueba: menu de pausa abierto"); }
            if (pauseCloseAt >= 0f && t >= pauseCloseAt && ArcadeHud.Instance != null && ArcadeHud.Instance.Pause != null)
            { pauseCloseAt = -1f; ArcadeHud.Instance.Pause.SetOpen(false); Debug.Log("[TFSTAT] prueba: menu de pausa cerrado"); }
            if (host && !hostPressed && menu != null && lobby != null && t >= joinDelay)
            {
                hostPressed = true; if (firstPressAt < 0f || matchNumber > 1) firstPressAt = t;
                if (lanHost)
                {
                    MatchLobbyPanel.HostLanNext = true;
                    if (ushort.TryParse(Arg(System.Environment.GetCommandLineArgs(), "-tflanport"), out ushort lp)) MatchLobbyPanel.HostLanPortNext = lp;   // several matches on one PC
                    Debug.Log($"[TFSTAT] LAN: creando partida en red local (puerto {MatchLobbyPanel.HostLanPortNext})");
                }
                menu.Show(MainMenuController.Panel.Play); menu.CreateButton.onClick.Invoke();
            }
            if (!host && !joinPressed && lanJoin != null && menu != null && lobby != null && t > joinDelay)
            {
                var lanPanel = FindAnyObjectByType<LanLobbyPanel>();
                if (lanPanel == null) { }
                else if (menu.Current != MainMenuController.Panel.Lan) { menu.Show(MainMenuController.Panel.Play); menu.LanButton.onClick.Invoke(); }
                else if (lanJoin == "auto")
                {
                    if (lanPanel.RowsShown > 0 && lanPanel.JoinButton(0).interactable)
                    { joinPressed = true; Debug.Log($"[TFSTAT] LAN: busqueda con {lanPanel.RowsShown} partida(s); uniendose a la primera"); lanPanel.JoinButton(0).onClick.Invoke(); }
                }
                else { joinPressed = true; lanPanel.IpInput.text = lanJoin; Debug.Log($"[TFSTAT] LAN: conectando por IP a {lanJoin}"); lanPanel.ConnectButton.onClick.Invoke(); }
            }
            if (!host && !joinPressed && lanJoin == null && menu != null && lobby != null && t > joinDelay)
            {
                string code = joinCode;
                if (code == null && joinFile != null && File.Exists(joinFile)) code = File.ReadAllText(joinFile).Trim();
                if (!string.IsNullOrEmpty(code) && code != lastJoinCode)     // a rematch waits for the host's NEW code
                {
                    joinPressed = true; lastJoinCode = code;
                    menu.Show(MainMenuController.Panel.Play); menu.JoinButton.onClick.Invoke();
                    lobby.CodeInput.text = code;
                    lobby.ConnectButton.onClick.Invoke();
                }
            }
            var service = NetSessionService.Instance;
            if (host && !wroteCode && codeFile != null && service != null && service.Code.Length > 0) { File.WriteAllText(codeFile, service.Code); wroteCode = true; }
            if (host && startAt > 0 && nm != null && nm.IsServer && nm.ConnectedClientsIds.Count >= startAt && lobby != null && lobby.StartButton.interactable)
            { Debug.Log($"[TFSTAT] pulsando INICIAR PARTIDA con {nm.ConnectedClientsIds.Count} jugadores"); lobby.StartButton.onClick.Invoke(); startAt = -1; }
            if (teamArg != null && t >= teamAt && menu != null && menu.Current == MainMenuController.Panel.Lobby && NetLobbyState.Instance != null && nm != null
                && NetLobbyState.Instance.TryGetEntry(nm.LocalClientId, out _))
            {
                var wanted = teamArg == "blue" ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red;
                Debug.Log($"[TFSTAT] sala: pidiendo equipo {wanted}");
                lobby.ChooseTeam(wanted);
                teamArg = null;
            }
            RoomStep(t, nm, menu, lobby);
            if (host && loseTeam != null && nm != null && nm.IsServer && NetGameFlow.Instance != null && NetGameFlow.Instance.InGame) LoseTeamStep(t);
            if (host && boomTeam != null && boomAt >= 0f && t >= boomAt && NetGameFlow.Instance != null && NetGameFlow.Instance.InGame)
            {
                boomAt = -1f;
                var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
                var team = boomTeam == "blue" ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red;
                foreach (var hp in FindObjectsByType<NetHealth>())
                {
                    var pid = hp.GetComponent<PlayerIdentity>();
                    if (ex == null || pid == null || pid.Team != team || hp.Dead.Value) continue;
                    Debug.Log($"[TFSTAT] prueba: explosion sobre el jugador {pid.PlayerId} ({pid.Team})");
                    ex.Detonate(hp.transform.position + Vector3.up * 0.9f);
                }
            }
            ExtrasStep(t);
            float mt = MatchSeconds;
            if (domAt >= 0f && mt >= domAt) { if (WheelMove(true)) domAt = -1f; }
            if (domLeaveAt >= 0f && mt >= domLeaveAt) { if (WheelMove(false)) domLeaveAt = -1f; }
            for (int i = matchShots.Count - 1; i >= 0; i--)
                if (mt >= 0f && mt >= matchShots[i] && shotDir != null)
                {
                    string file = System.IO.Path.Combine(shotDir, $"m_{matchShots[i] * 10f:00000}.png");
                    ScreenCapture.CaptureScreenshot(file);
                    var rlx = NetAbilityRoulette.Instance;
                    Debug.Log($"[TFSTAT] captura de partida {file} (segundo {mt:0.0}, ruleta {rlx.Round.Value} {rlx.Phase} {PowerupCatalog.Name(rlx.Current)})");
                    matchShots.RemoveAt(i);
                }
            // every machine: when the roulette's ability turns on / off for the local player (match seconds), to measure the minute
            var rlo = NetAbilityRoulette.Instance; var meO = PlayerRegistry.Local != null ? PlayerRegistry.Local.GetComponent<NetPowerups>() : null;
            if (rlo != null && rlo.IsSpawned && meO != null && meO.IsSpawned && rlo.Round.Value > 0 && PowerupCatalog.IsTimed(rlo.Current))
            {
                bool on = meO.IsActive(rlo.Current);
                if (on != abilityOn) { abilityOn = on; Debug.Log($"[TFSTAT] habilidad local {(on ? "ON" : "OFF")}: ronda {rlo.Round.Value} {PowerupCatalog.Name(rlo.Current)} segundo {mt:0.00}"); }
            }
            CannonStep(mt);
            if (leaveAtMatch >= 0f && mt >= leaveAtMatch) { leaveAtMatch = -1f; Debug.Log($"[TFSTAT] saliendo de la partida en el segundo {mt:0.0} (prueba de reconexion)"); _ = LeaveAndQuit(); }
            if (bombAt >= 0f && t >= bombAt && t >= nextBomb && bombLeft > 0) BombStep(t);
            if (swordAt >= 0f && t >= swordAt && t >= nextSword && swordLeft > 0) SwordStep(t);
            foreach (var p in PlayerRegistry.Players)
            {
                if (p == null || !p.isActiveAndEnabled) continue;
                var an = p.GetComponentInChildren<Animator>();
                bool now = an != null && an.isActiveAndEnabled && an.runtimeAnimatorController != null && an.GetCurrentAnimatorStateInfo(0).IsName("Attack");
                inAttack.TryGetValue(p.PlayerId, out bool was);
                if (now && !was) { attackStates.TryGetValue(p.PlayerId, out int n); attackStates[p.PlayerId] = n + 1; }
                inAttack[p.PlayerId] = now;
            }
            if (perf) PerfSample(t);
            if (bot) MoveBot();
            if (shootEvery > 0f && t >= nextShot) { nextShot = t + shootEvery; Shoot(); }
            if (t >= nextStatus) { nextStatus = t + statusEvery; statusDue = true; }
            if (leaveAt > 0f && t >= leaveAt) { leaveAt = -1f; Debug.Log("[TFSTAT] saliendo de la partida (prueba de desconexion limpia)"); _ = LeaveAndQuit(); }
            if (t >= maxTime) { maxTime = float.MaxValue; Debug.Log("[TFSTAT] tiempo maximo alcanzado"); _ = LeaveAndQuit(); }
        }

        /// <summary>Waiting room automation: name, READY (and cancel), premature start, full team (2026-12-06).</summary>
        void RoomStep(float t, NetworkManager nm, MainMenuController menu, MatchLobbyPanel lobby)
        {
            var room = NetLobbyState.Instance;
            bool inRoom = nm != null && menu != null && lobby != null && menu.Current == MainMenuController.Panel.Lobby && room != null && room.IsSpawned
                          && room.TryGetEntry(nm.LocalClientId, out _);
            if (!inRoom) { roomSince = -1f; lastTeam = null; return; }
            if (roomSince < 0f) { roomSince = t; Debug.Log($"[TFSTAT] sala: dentro como cliente {nm.LocalClientId}"); }
            room.TryGetEntry(nm.LocalClientId, out var mine);
            // a team change sets READY back to NOT READY (host rule): seen here, then READY again 3 s later
            if (lastTeam.HasValue && lastTeam.Value != mine.Team)
            {
                Debug.Log($"[TFSTAT] sala: cambio de equipo {lastTeam.Value} -> {mine.Team}, estado ahora {(mine.Ready ? "LISTO (ERROR)" : "NO LISTO (correcto)")} (antes {(wasReady ? "LISTO" : "NO LISTO")})");
                if (readyOrig >= 0f && !mine.Ready) readyAgainAt = t + 3f;
            }
            lastTeam = mine.Team; wasReady = mine.Ready;
            for (int i = roomShots.Count - 1; i >= 0; i--)
                if (t - roomSince >= roomShots[i] && shotDir != null)
                {
                    string file = System.IO.Path.Combine(shotDir, $"sala_{roomShots[i] * 10f:0000}.png");
                    ScreenCapture.CaptureScreenshot(file);
                    Debug.Log($"[TFSTAT] captura de sala {file} ({room.Entries.Count} jugadores, {room.CountReady()} listos)");
                    roomShots.RemoveAt(i);
                }
            if (readyAgainAt >= 0f && t >= readyAgainAt && !mine.Ready && lobby.ReadyButton.interactable)
            { readyAgainAt = -1f; Debug.Log("[TFSTAT] sala: pulsando READY otra vez"); lobby.ReadyButton.onClick.Invoke(); }
            if (rejoinAfter >= 0f && t - roomSince >= rejoinAfter)
            {
                rejoinAfter = -1f;
                Debug.Log($"[TFSTAT] sala: saliendo de la sala (estaba {(mine.Ready ? "LISTO" : "NO LISTO")}, cliente {nm.LocalClientId}) para volver a entrar");
                lobby.LobbyBackButton.onClick.Invoke();
                joinPressed = false; lastJoinCode = null; joinDelay = t + 4f;            // join again with the same code a few seconds later
                readyAfter = readyOrig;
                return;
            }
            if (nameArg != null && !nameTyped && lobby.NameInput != null)
            {
                nameTyped = true;
                lobby.NameInput.text = nameArg;                   // typed in the field (its validation filters characters)
                lobby.CommitName();
                Debug.Log($"[TFSTAT] sala: nombre escrito '{nameArg}' -> campo '{lobby.NameInput.text}'");
            }
            if (readyAfter >= 0f && t - roomSince >= readyAfter && !mine.Ready && lobby.ReadyButton != null && lobby.ReadyButton.interactable)
            { readyAfter = -1f; Debug.Log("[TFSTAT] sala: pulsando READY"); lobby.ReadyButton.onClick.Invoke(); }
            if (unreadyAfter >= 0f && t - roomSince >= unreadyAfter && mine.Ready && lobby.ReadyButton != null)
            { unreadyAfter = -1f; Debug.Log("[TFSTAT] sala: cancelando READY"); lobby.ReadyButton.onClick.Invoke(); }
            int need = Mathf.Max(2, startAt > 0 ? startAt : 4);
            if (preStart && host && nm.IsServer && nm.ConnectedClientsIds.Count >= need && room.Entries.Count >= need && room.CountReady() < room.Entries.Count)
            {
                preStart = false;
                bool started = NetGameFlow.Instance != null && NetGameFlow.Instance.StartMatch();
                Debug.Log($"[TFSTAT] sala: inicio prematuro ({room.CountReady()}/{room.Entries.Count} listos, boton {(lobby.StartButton.interactable ? "activo" : "desactivado")}) -> {(started ? "INICIADA (ERROR)" : "rechazado")}");
            }
            if (tryFull && room.CountTeam(Towerfall.Gameplay.Team.Red) == 2 && room.CountTeam(Towerfall.Gameplay.Team.Blue) == 2)
            {
                tryFull = false;
                var other = mine.Team == Towerfall.Gameplay.Team.Red ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red;
                Debug.Log($"[TFSTAT] sala: pidiendo el equipo lleno {other} (boton {(other == Towerfall.Gameplay.Team.Red ? lobby.RedButton : lobby.BlueButton).interactable})");
                room.RequestTeam(other);
            }
        }

        /// <summary>Cannon automation (2026-12-12): enter, aim at the enemy front terrace, fire; host: break cannon 0.</summary>
        void CannonStep(float mt)
        {
            var sys = NetCannonSystem.Instance; var me = PlayerRegistry.Local;
            if (sys == null || !sys.Ready || me == null || mt < 0f) return;
            var user = me.GetComponent<NetCannonUser>(); var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            if (cannonBreakAt >= 0f && mt >= cannonBreakAt && NetworkManager.Singleton.IsServer)
            {
                var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
                if (ex != null && !sys.State(0).Disabled)
                {
                    var f = CannonRules.Spots[0].Feet;
                    foreach (var o in new[] { new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f) })
                        ex.Detonate(f + o - Vector3.up * 0.4f, 1f, null, 1.8f, 5000f);
                    Debug.Log($"[TFSTAT] canon: explosiones bajo el canon 0 en el segundo {mt:0.0}");
                }
                cannonBreakAt = -1f;
            }
            if (user == null || pc == null || cannonLeft <= 0 || cannonAt < 0f || mt < cannonAt) return;
            var h = me.GetComponent<NetHealth>();
            if (h != null && h.Dead.Value) return;
            int base0 = me.Team == Towerfall.Gameplay.Team.Red ? 0 : 4;
            if (cannonTarget < 0)
            {
                // players of a team use different cannons; every shot the next one (front, back, front, ...)
                int k = ((int)me.PlayerId / 2 + cannonShot * 2 + cannonShot / 2) % 4;
                for (int tries = 0; tries < 4 && (sys.State(base0 + k).Disabled || sys.State(base0 + k).Occupant != NetCannonSystem.NoOccupant); tries++) k = (k + 1) % 4;
                cannonTarget = base0 + k;
                ((Towerfall.Spawners.IRespawnTarget)pc).OnSpawnGranted(sys.ExitOf(cannonTarget), Quaternion.Euler(0f, CannonRules.Spots[cannonTarget].RestYaw, 0f), null);
                cannonEnterAt = mt + 1f;                       // the host sees the new position a moment later, as when walking up
                cannonFireAt = -1f;
                Debug.Log($"[TFSTAT] canon: junto al canon {cannonTarget} en el segundo {mt:0.0}");
                return;
            }
            if (cannonEnterAt >= 0f && mt >= cannonEnterAt) { cannonEnterAt = -1f; user.RequestEnter(cannonTarget); }
            if (user.SeatedIn == cannonTarget && cannonFireAt < 0f)
            {
                var spot = CannonRules.Spots[cannonTarget]; Vector3 sf = sys.FeetOf(cannonTarget);
                Vector3 target = me.Team == Towerfall.Gameplay.Team.Red ? new Vector3(sf.x * 0.5f, 29.6f, -128f) : new Vector3(sf.x * 0.5f, 29.6f, -18f);
                Vector3 flat = new Vector3(target.x - sf.x, 0f, target.z - sf.z);
                float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, elev = spot.Front ? 38f : 66f;
                // power that lands on the target (level ground formula, then checked by the preview)
                float v = Mathf.Sqrt(flat.magnitude * pc.Gravity / Mathf.Sin(2f * elev * Mathf.Deg2Rad));
                user.SetAim(yaw, elev, Mathf.InverseLerp(CannonRules.MinSpeed, CannonRules.MaxSpeed, v));
                cannonFireAt = mt + 2f;
            }
            if (cannonFireAt >= 0f && mt >= cannonFireAt && user.SeatedIn == cannonTarget)
            {
                Debug.Log($"[TFSTAT] canon: disparo desde {cannonTarget} (rumbo {user.AimYaw:0.0}, elevacion {user.AimElevation:0.0}, potencia {user.Power * 100f:0} %), la vista previa termina en {user.PreviewEnd:F1} ({(user.PreviewLands ? "suelo" : user.PreviewOverVoid ? "vacio" : "obstaculo")})");
                user.Fire();
                cannonFireAt = -1f; cannonTarget = -1; cannonShot++; cannonLeft--;
                cannonAt = mt + cannonEvery;
            }
            else if (cannonTarget >= 0 && user.SeatedIn < 0 && mt > cannonAt + 6f) { Debug.Log($"[TFSTAT] canon: no pude entrar en {cannonTarget} ({user.LastRefusal})"); cannonTarget = -1; cannonAt = mt + 5f; }
        }

        int framesSinceStatus; float statusWindowStart;
        void LateUpdate()
        {
            FrontCamera();
            framesSinceStatus++;
            if (!statusDue) return;
            statusDue = false;
            float now = Time.realtimeSinceStartup;
            fpsShown = framesSinceStatus / Mathf.Max(0.001f, now - statusWindowStart);
            framesSinceStatus = 0; statusWindowStart = now;
            Debug.Log(StatusLine(now) + $" | pies: accion {feetMinAction:0.00} (caderas {hipsMinAction:0.00}, {actionFrames} frames) normal {feetMinNormal:0.00}");
            feetMinAction = feetMinNormal = hipsMinAction = 99f; actionFrames = 0;
        }
        float fpsShown;

        void OnDestroy() { if (botKeyboard != null) InputSystem.RemoveDevice(botKeyboard); if (gcAlloc.Valid) gcAlloc.Dispose(); }

        async System.Threading.Tasks.Task LeaveAndQuit()
        {
            var s = NetSessionService.Instance;
            try { if (s != null) await s.Leave(); } catch (System.Exception e) { Debug.Log("[TFSTAT] leave: " + e.Message); }
            Debug.Log("[TFSTAT] fin");
            Application.Quit();
        }

        void MoveBot()
        {
            if (PlayerRegistry.Local == null) return;
            if (botKeyboard == null) botKeyboard = InputSystem.AddDevice<Keyboard>("BotKeyboard");
            botPhase += Time.deltaTime;
            int side = (int)(botPhase / 0.6f) % 4;
            Key k = side switch { 0 => Key.W, 1 => Key.D, 2 => Key.S, _ => Key.A };
            bool jump = (botPhase % 3f) < Time.deltaTime * 1.5f;
            botKeyboard.MakeCurrent();
            InputSystem.QueueStateEvent(botKeyboard, jump ? new KeyboardState(k, Key.Space) : new KeyboardState(k));
        }

        void Shoot()
        {
            var me = PlayerRegistry.Local;
            if (me == null) return;
            var combat = me.GetComponent<NetCombat>();
            if (combat == null) return;
            rnd ??= new System.Random(1000 + (int)me.PlayerId);
            Vector3 target;
            var others = PlayerRegistry.Players.Where(p => p != null && p != me && p.isActiveAndEnabled).ToList();
            int kind = shotCount++ % 3;   // 0 a player, 1 a block near me (own structure), 2 a block of the enemy structure
            if (kind == 0 && others.Count > 0) target = others[rnd.Next(others.Count)].transform.position + Vector3.up * 0.9f;
            else
            {
                var auth = FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
                var pieces = auth != null && auth.Scan != null ? auth.Scan.Pieces : null;
                if (pieces == null || pieces.Length == 0) return;
                byte enemyRegion = me.Team == Towerfall.Gameplay.Team.Red ? Towerfall.Destruction.StructureRegion.BlueIsland : Towerfall.Destruction.StructureRegion.RedIsland;
                var near = pieces.Where(p => !p.Leaf && !p.Anchor && p.Transform != null && p.Transform.gameObject.activeInHierarchy)
                                 .Where(p => kind == 2
                                     ? p.Region == enemyRegion && Vector3.Distance(p.Bounds.center, me.transform.position) < 125f && p.Bounds.center.y < me.transform.position.y + 20f
                                     : Vector3.Distance(p.Bounds.center, me.transform.position) is > 6f and < 35f).ToList();
                if (near.Count == 0) return;
                target = near[rnd.Next(near.Count)].Bounds.center;
            }
            combat.BotFireAt(target);
        }

        bool WheelMove(bool enter)
        {
            var me = PlayerRegistry.Local; var rl = NetAbilityRoulette.Instance;
            if (me == null || rl == null || rl.View == null || NetGameFlow.Instance == null || !NetGameFlow.Instance.InGame) return false;
            var h = me.GetComponent<NetHealth>(); if (h != null && h.Dead.Value) return false;
            var v = rl.View.transform;
            // in front of the wheel, on its own tower's side, a little to the side per player (players do not overlap)
            float side = ((int)me.PlayerId % 4 - 1.5f) * 1.2f, along = me.Team == Towerfall.Gameplay.Team.Red ? 7f : -7f;
            Vector3 feet = v.position + v.right * side + v.forward * along + Vector3.up * 0.1f;
            if (!enter) { int slot = me.Team == Towerfall.Gameplay.Team.Red ? 0 : 1; feet = NetGameFlow.SlotSpawns[slot].feet; }
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            ((Towerfall.Spawners.IRespawnTarget)pc).OnSpawnGranted(feet, Quaternion.LookRotation(enter ? -(v.forward * along).normalized : Vector3.forward), null);
            Debug.Log($"[TFSTAT] ruleta: {(enter ? "delante de" : "lejos de")} la ruleta ({feet:F1})");
            return true;
        }

        void BombStep(float t)
        {
            var me = PlayerRegistry.Local;
            if (me == null || NetGameFlow.Instance == null || !NetGameFlow.Instance.InGame) return;
            nextBomb = t + 5f;
            var h = me.GetComponent<NetHealth>();
            if (h != null && h.Dead.Value) return;
            var thrower = me.GetComponent<NetBombThrower>();
            if (thrower == null) return;
            if (bombEnemy)
            {
                int slot = me.Team == Towerfall.Gameplay.Team.Red ? 1 : 0;                   // a slot point of the other team
                var pose = NetGameFlow.SlotSpawns[slot];
                var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
                ((Towerfall.Spawners.IRespawnTarget)pc).OnSpawnGranted(pose.feet, Quaternion.Euler(0f, pose.yaw, 0f), null);
            }
            bool ok = thrower.TryDrop();
            bombLeft--;
            Debug.Log($"[TFSTAT] bomba: {(ok ? "pedida" : "NO pedida")} en {me.transform.position:F1} ({(bombEnemy ? "torre enemiga" : "torre propia")}); quedan {bombLeft}");
        }

        void SwordStep(float t)
        {
            var me = PlayerRegistry.Local;
            if (me == null || NetGameFlow.Instance == null || !NetGameFlow.Instance.InGame) return;
            nextSword = t + 2f;
            var h = me.GetComponent<NetHealth>();
            if (h != null && h.Dead.Value) return;
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            if (loadout == null) return;
            if (!loadout.SwordEquipped) { loadout.SetSwordEquipped(true); Debug.Log("[TFSTAT] espada: sacada"); nextSword = t + 1f; return; }
            var target = PlayerRegistry.Players.Where(p => p != null && p != me && p.isActiveAndEnabled && (p.Team == me.Team) == swordMate)
                                               .Where(p => p.GetComponent<NetHealth>() is NetHealth th && !th.Dead.Value)
                                               .OrderBy(p => (p.transform.position - me.transform.position).sqrMagnitude).FirstOrDefault();
            if (target == null) return;
            Vector3 tp = target.transform.position, dir = target.transform.forward; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            Vector3 feet = tp + dir.normalized * 1.0f;                                        // 1 m in front of the target
            var rot = Quaternion.LookRotation(new Vector3(tp.x - feet.x, 0f, tp.z - feet.z));
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            ((Towerfall.Spawners.IRespawnTarget)pc).OnSpawnGranted(feet, rot, null);
            bool ok = loadout.TryAttack();
            swordLeft--;
            Debug.Log($"[TFSTAT] espada: ataque {(ok ? "iniciado" : "NO iniciado")} contra el jugador {target.PlayerId} ({target.Team}, {(swordMate ? "companero" : "enemigo")}) a {Vector3.Distance(feet, tp):0.0} m; quedan {swordLeft}");
        }

        Towerfall.Gameplay.Team LoseTeam => loseTeam == "blue" ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red;

        void LoseTeamStep(float t)
        {
            if (!lost && loseAt >= 0f && t >= loseAt)
            {
                lost = true;
                int n = 0;
                foreach (var p in FindObjectsByType<Towerfall.Spawners.SpawnPlatform>())
                    if (p.Team == LoseTeam) { var rb = p.Body; rb.position = new Vector3(rb.position.x, p.KillY - 50f, rb.position.z); p.transform.position = rb.position; n++; }
                Debug.Log($"[TFSTAT] prueba: el equipo {LoseTeam} pierde sus {n} spawners (caen fuera del mundo)");
            }
            if (killAt < 0f || t < killAt || t < nextKill) return;
            if (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) return;
            nextKill = t + 2f;
            var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            foreach (var h in FindObjectsByType<NetHealth>())
            {
                var id = h.GetComponent<PlayerIdentity>();
                if (ex == null || id == null || id.Team != LoseTeam || h.Dead.Value) continue;
                Debug.Log($"[TFSTAT] prueba: explosion sobre el jugador {id.PlayerId} ({id.Team})");
                ex.Detonate(h.transform.position + Vector3.up * 0.9f);
            }
        }

        bool frontCam; Camera front; float frontCamUntil = -1f;
        // feet of the local knight relative to the player's feet (visual sinking check): min while a jump / land clip
        // plays on the TF_Legs layer, and min with no action clip; reset at every status line
        float feetMinAction = 99f, feetMinNormal = 99f, hipsMinAction = 99f; int actionFrames;
        void MeasureFeet()
        {
            var me = PlayerRegistry.Local;
            if (me == null) return;
            var fx = me.GetComponent<NetPlayerAnimFx>();
            Animator an = null;
            foreach (var a in me.GetComponentsInChildren<Animator>()) if (a.isHuman && a.GetComponentInParent<Camera>() == null) { an = a; break; }
            if (an == null || fx == null) return;
            var lf = an.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = an.GetBoneTransform(HumanBodyBones.RightFoot); var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            if (lf == null || rf == null) return;
            float y0 = me.transform.position.y;
            float feet = Mathf.Min(lf.position.y, rf.position.y) - y0;
            if (fx.LegsState != "Empty") { feetMinAction = Mathf.Min(feetMinAction, feet); hipsMinAction = Mathf.Min(hipsMinAction, hips.position.y - y0); actionFrames++; }
            else feetMinNormal = Mathf.Min(feetMinNormal, feet);
        }

        void FrontCamera()
        {
            MeasureFeet();
            if (frontCam && frontCamUntil > 0f && Time.realtimeSinceStartup > frontCamUntil) { frontCam = false; if (front != null) front.enabled = false; Debug.Log("[TFSTAT] camara frontal desactivada"); }
            if (!frontCam) return;
            var me = PlayerRegistry.Local;
            if (me == null || NetGameFlow.Instance == null || !NetGameFlow.Instance.InGame) { if (front != null) front.enabled = false; return; }
            if (front == null) { front = new GameObject("AutoTest_FrontCam").AddComponent<Camera>(); front.depth = 100; front.fieldOfView = 45f; front.nearClipPlane = 0.05f; }
            front.enabled = true;
            Vector3 chest = me.transform.position + Vector3.up * 1.1f;
            front.transform.position = chest + me.transform.forward * 3.0f + me.transform.right * 1.6f + Vector3.up * 0.3f;
            front.transform.LookAt(chest);
        }
        float healAt = -1f, bombNearAt = -1f, pushTestAt = -1f;
        int pushStep; float pushStepAt; bool pushHooked;
        readonly System.Collections.Generic.List<(float at, string label, System.Collections.Generic.List<(NetHealth h, Vector3 p)> snap)> pushWatch = new();

        // host: a rocket explosion exactly as NetCombat does it (shooter = the host's player root)
        static void RocketAt(Vector3 p) { var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>(); var me = PlayerRegistry.Local; if (ex != null && me != null) ex.Detonate(p, 1f, me.transform.root); }

        // host: one of its bombs at p (kinematic: it stays there), exploding after the fuse
        static void BombAt(Vector3 p)
        {
            var me = PlayerRegistry.Local; var thr = me != null ? me.GetComponent<NetBombThrower>() : null;
            if (thr == null) return;
            var go = Instantiate(thr.BombPrefab, p, Quaternion.identity);
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            var b = go.GetComponent<NetBomb>();
            b.Arm(me.transform, NetworkManager.Singleton.LocalClientId, Vector3.zero);
            b.Body.isKinematic = true;
        }

        static NetHealth Player(ulong clientId)
        {
            foreach (var h in FindObjectsByType<NetHealth>()) if (h.OwnerClientId == clientId) return h;
            return null;
        }

        void PushTestStep(float t)
        {
            if (!pushHooked)
            {
                pushHooked = true;
                var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
                // every host explosion: snapshot of the client players, displacement logged 1 s later
                if (ex != null) ex.Exploded += e =>
                {
                    Vector3 c = e.Center; float r = e.Radius;
                    var snap = new System.Collections.Generic.List<(NetHealth, Vector3)>();
                    foreach (var h in FindObjectsByType<NetHealth>())
                        if (h.OwnerClientId != NetworkManager.Singleton.LocalClientId && (h.transform.position - c).magnitude < r + 1.5f) snap.Add((h, h.transform.position));
                    pushWatch.Add((Time.time + 1f, $"{e.Push} en {c:F1}", snap));
                };
                NetBomb.HostExploded += b =>
                {
                    if (pushStep != 99) return;                        // phase 3: a rocket in the SAME frame as the bomb
                    pushStep = 100;
                    var j2 = Player(1);
                    Debug.Log("[TFSTAT] prueba empuje: fase 3, cohete en el mismo frame que la bomba");
                    if (j2 != null) RocketAt(j2.transform.position + Vector3.up * 0.9f + Vector3.left * 3f);
                };
            }
            for (int i = pushWatch.Count - 1; i >= 0; i--)
            {
                if (Time.time < pushWatch[i].at) continue;
                foreach (var (h, p) in pushWatch[i].snap)
                {
                    Vector3 d = h.transform.position - p; d.y = 0f;
                    Debug.Log($"[TFSTAT] prueba empuje: {pushWatch[i].label}: jugador {h.OwnerClientId + 1} desplazado {d.magnitude:0.00} m en 1 s (muerto {h.Dead.Value})");
                }
                pushWatch.RemoveAt(i);
            }
            if (t < pushStepAt) return;
            float[] ds = { 2.5f, 3f, 3.5f };
            switch (pushStep)
            {
                case 0: case 1: case 2:                                // phase 1: rockets beside J2, J3, J4 (1.5 s apart)
                {
                    var h = Player((ulong)(pushStep + 1));
                    if (h != null) { Debug.Log($"[TFSTAT] prueba empuje: fase 1, cohete a {ds[pushStep]} m del jugador {pushStep + 2}"); RocketAt(h.transform.position + Vector3.up * 0.9f + Vector3.right * ds[pushStep]); }
                    pushStep++; pushStepAt = t + (pushStep == 3 ? 4f : 1.5f); break;
                }
                case 3: case 4: case 5:                                // phase 2: bombs beside J2, J3, J4 (they explode 3 s later)
                {
                    int k = pushStep - 3; var h = Player((ulong)(k + 1));
                    if (h != null) { Debug.Log($"[TFSTAT] prueba empuje: fase 2, bomba a {ds[k]} m del jugador {k + 2}"); BombAt(h.transform.position + Vector3.up * 0.9f + Vector3.right * ds[k]); }
                    pushStep++; pushStepAt = t + (pushStep == 6 ? 8f : 1.5f); break;
                }
                case 6:                                                // phase 3: a bomb beside J3; its explosion triggers a rocket beside J2
                {
                    var h = Player(2);
                    if (h != null) { Debug.Log("[TFSTAT] prueba empuje: fase 3, bomba a 3 m del jugador 3 + cohete a 3 m del jugador 2 en el mismo frame"); BombAt(h.transform.position + Vector3.up * 0.9f + Vector3.right * 3f); }
                    pushStep = 99; pushStepAt = float.MaxValue; break;
                }
            }
        }
        float grabAt = -1f, nextGrab; int cratesGrabbed; float swordOutAt = -1f, guardEnd = -1f;
        float slamAt = -1f, nextSlam; int slamLeft = 3; string shotDir; readonly System.Collections.Generic.List<float> shots = new();
        string eventPlan; float timeUpAt = -1f, hookAt = -1f, mineAt = -1f, guardAt = -1f, nextHook, nextMine; int hookLeft, mineLeft;

        void ExtrasStep(float t)
        {
            var flow = NetGameFlow.Instance;
            if (flow == null || !flow.InGame) return;
            var nm = NetworkManager.Singleton;
            var director = NetMatchDirector.Instance;
            HudChecks(t);
            if (nm != null && nm.IsServer && director != null && director.IsSpawned)
            {
                if (!string.IsNullOrEmpty(eventPlan))
                {
                    var keep = new System.Collections.Generic.List<string>();
                    foreach (var item in eventPlan.Split(','))
                    {
                        var parts = item.Split('@');
                        if (parts.Length != 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float at)) continue;
                        if (t < at) { keep.Add(item); continue; }
                        var e = parts[0] switch { "meteors" => MatchEvent.Meteors, "quake" => MatchEvent.Earthquake, "wind" => MatchEvent.Wind, "supply" => MatchEvent.Supplies, _ => MatchEvent.None };
                        Debug.Log($"[TFSTAT] prueba: evento forzado {e}");
                        director.Announce(e);
                    }
                    eventPlan = string.Join(",", keep);
                }
                if (pushTestAt >= 0f && t >= pushTestAt) PushTestStep(t);
                if (bombNearAt >= 0f && t >= bombNearAt)
                {
                    bombNearAt = -1f;
                    var mine = PlayerRegistry.Local; var thr = mine != null ? mine.GetComponent<NetBombThrower>() : null;
                    float[] ds = { 2.5f, 3f, 3.5f }; int k = 0;
                    foreach (var h in FindObjectsByType<NetHealth>())
                    {
                        if (thr == null || h.gameObject == mine.gameObject || h.Dead.Value) continue;
                        float d = ds[k++ % ds.Length];
                        Vector3 at = h.transform.position + Vector3.right * d + Vector3.up * 0.9f;   // at chest height, beside the player
                        var go = Instantiate(thr.BombPrefab, at, Quaternion.identity);
                        go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
                        var b = go.GetComponent<NetBomb>();
                        b.Arm(mine.transform, nm.LocalClientId, Vector3.zero);
                        b.Body.isKinematic = true;                          // stays where it was put: a clean distance
                        Debug.Log($"[TFSTAT] prueba: bomba del jugador {nm.LocalClientId + 1} a {d:0.0} m del jugador {h.OwnerClientId + 1}");
                    }
                }
                if (healAt >= 0f && t >= healAt)
                {
                    healAt = -1f;
                    foreach (var pw in FindObjectsByType<NetPowerups>())
                    {
                        var hh = pw.GetComponent<NetHealth>();
                        if (hh != null && !hh.Dead.Value) hh.ServerApplyDamage(60f, "prueba");   // hurt first, then heal
                        float before = hh != null ? hh.Health.Value : -1f;
                        bool ok = pw.ServerGrant(Powerup.Heal);
                        Debug.Log($"[TFSTAT] prueba: recuperacion al jugador {pw.OwnerClientId + 1}: {before:0} -> {(hh != null ? hh.Health.Value : -1f):0} (max {(hh != null ? hh.MaxHealth : -1f):0}, concedida {ok})");
                    }
                }
                if (timeUpAt >= 0f && t >= timeUpAt) { timeUpAt = -1f; Debug.Log("[TFSTAT] prueba: quedan 5 s de partida"); director.ServerSetTimeLeft(5f); }
            }
            for (int i = shots.Count - 1; i >= 0; i--)
                if (t >= shots[i] && shotDir != null)
                {
                    string file = System.IO.Path.Combine(shotDir, $"shot_{shots[i] * 10f:0000}.png");
                    ScreenCapture.CaptureScreenshot(file);
                    Debug.Log($"[TFSTAT] captura {file}");
                    shots.RemoveAt(i);
                }
            var me = PlayerRegistry.Local;
            var ab = me != null ? me.GetComponent<NetPlayerAbilities>() : null;
            if (ab == null || !ab.IsSpawned) return;
            if (grabAt >= 0f && t >= grabAt && t >= nextGrab && director != null && director.IsSpawned)
            {
                nextGrab = t + 3f;
                foreach (var e in director.Entities)
                {
                    if (e.Kind != WorldEntity.Crate || director.Now < e.Time) continue;
                    var cc = me.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    me.transform.position = e.Pos + Vector3.up * 0.1f;
                    if (cc != null) cc.enabled = true;
                    cratesGrabbed++;
                    Debug.Log($"[TFSTAT] prueba: voy a la caja {e.Id} en {e.Pos:F1}");
                    break;
                }
            }
            if (slamAt >= 0f && t >= slamAt && t >= nextSlam && slamLeft > 0)
            {
                var lo = me.GetComponent<NetSword>()?.Loadout;
                if (lo != null && !lo.SwordEquipped) { lo.SetSwordEquipped(true); nextSlam = t + 1.5f; }
                else if (ab.RequestSlam()) { slamLeft--; nextSlam = t + 11f; Debug.Log("[TFSTAT] prueba: golpe sismico pedido"); }
                else nextSlam = t + 1f;
            }
            if (hookAt >= 0f && t >= hookAt && t >= nextHook && hookLeft > 0 && !ab.Hooking.Value)
            {
                nextHook = t + 6f;
                Vector3 chest = me.transform.position + Vector3.up * 1.3f;
                for (int k = 0; k < 12; k++)
                {
                    float ang = (me.transform.eulerAngles.y + 30f * k) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(ang), 0.25f, Mathf.Cos(ang)).normalized;
                    if (Physics.Raycast(chest, dir, out var hit, 25f, LayerMask.GetMask("Block", "Environment", "Default"), QueryTriggerInteraction.Ignore) && hit.distance > 4f)
                    {
                        hookLeft--;
                        Debug.Log($"[TFSTAT] prueba: gancho a {hit.point:F1} ({hit.distance:0.0} m)");
                        ab.StartHookAt(hit.point);
                        break;
                    }
                }
            }
            if (mineAt >= 0f && t >= mineAt && t >= nextMine && mineLeft > 0)
            {
                nextMine = t + 9f;
                if (ab.RequestMine()) { mineLeft--; Debug.Log("[TFSTAT] prueba: mina pedida"); }
            }
            if (swordOutAt >= 0f && t >= swordOutAt)
            {
                var lo2 = me.GetComponent<NetSword>()?.Loadout;
                if (lo2 != null && !lo2.SwordEquipped) { lo2.SetSwordEquipped(true); Debug.Log("[TFSTAT] prueba: espada fuera"); }
                swordOutAt = -1f;
            }
            if (guardEnd >= 0f && t >= guardEnd) { guardAt = -1f; guardEnd = -1f; ab.ForceGuard = false; Debug.Log("[TFSTAT] prueba: guardia abajo"); }
            if (guardAt >= 0f && t >= guardAt)
            {
                var loadout = me.GetComponent<NetSword>()?.Loadout;
                if (loadout != null && !loadout.SwordEquipped) loadout.SetSwordEquipped(true);
                ab.ForceGuard = true;
            }
        }

        // ------------------------------------------------------------------ 2026-12-13: performance measurement (-tfperf)
        bool perf, ablate, placePending; int ablateStep = -1; string ablateName = "ninguno"; Vector3 placeAt; float placeYaw; float perfNext = -1f; int perfGc0; long monoLast;
        readonly System.Collections.Generic.List<float> frameMs = new(1024);
        Unity.Profiling.ProfilerRecorder gcAlloc, mainThread;
        long gcAllocSum; int gcAllocFrames;

        void PerfSample(float t)
        {
            var flow = NetGameFlow.Instance;
            if (flow == null || !flow.InGame) { perfNext = -1f; return; }
            var local = PlayerRegistry.Local;
            if (placePending && local != null)
            {
                placePending = false;
                ((Towerfall.Spawners.IRespawnTarget)local.GetComponent<Towerfall.Player.PrototypePlayerController>()).OnSpawnGranted(placeAt, Quaternion.Euler(0f, placeYaw, 0f), null);
                Debug.Log($"[TFPERF] jugador colocado en {placeAt} mirando {placeYaw} (misma vista en cada medicion)");
            }
            // managed allocations: growth of the mono heap between frames (a collection makes it drop: not counted)
            long mono = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            if (monoLast > 0 && mono > monoLast) { gcAllocSum += mono - monoLast; }
            monoLast = mono;
            if (!gcAlloc.Valid) gcAlloc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            if (perfNext < 0f) { perfNext = t + 5f; frameMs.Clear(); perfGc0 = System.GC.CollectionCount(0); gcAllocSum = 0; gcAllocFrames = 0; return; }
            frameMs.Add(Time.unscaledDeltaTime * 1000f);
            gcAllocFrames++;
            if (t < perfNext) return;
            perfNext = t + 5f;
            frameMs.Sort();
            float sum = 0f; foreach (var f in frameMs) sum += f;
            float avg = sum / Mathf.Max(1, frameMs.Count), p95 = frameMs[Mathf.Clamp((int)(frameMs.Count * 0.95f), 0, frameMs.Count - 1)], worst = frameMs[frameMs.Count - 1];
            var nm = NetworkManager.Singleton;
            int objs = nm != null && nm.SpawnManager != null ? nm.SpawnManager.SpawnedObjectsList.Count : -1;
            if (ablate) AblateNext();
            Debug.Log($"[TFPERF] t={t:0} sin={lastAblate} fps={1000f / Mathf.Max(0.01f, avg):0.0} ms={avg:0.00} p95={p95:0.00} peor={worst:0.0} gcKBporFrame={(gcAllocFrames > 0 ? gcAllocSum / (float)gcAllocFrames / 1024f : -1f):0.00} gcRecolecciones={System.GC.CollectionCount(0) - perfGc0} netObjs={objs} jugadores={NetMatchHud.Players()}");
            frameMs.Clear(); perfGc0 = System.GC.CollectionCount(0); gcAllocSum = 0; gcAllocFrames = 0;
        }

        // -tfablate (measurement only): every 5 s window switches ONE system off on this machine and the previous one back
        // on, so each [TFPERF] line shows what the match costs without it (nothing is left off at the end)
        string lastAblate = "-";
        static readonly string[] AblateOrder = { "ninguno", "MatchOverlay", "NetMatchHud", "ArcadeHud", "CannonHud", "NetPlayerAudio", "NetPlayerAnimFx", "NetPlayerState", "ninguno2" };
        readonly System.Collections.Generic.List<Behaviour> ablated = new();
        void AblateNext()
        {
            lastAblate = ablateName;
            foreach (var b in ablated) if (b != null) b.enabled = true;
            ablated.Clear();
            ablateStep = (ablateStep + 1) % AblateOrder.Length;
            ablateName = AblateOrder[ablateStep];
            foreach (var b in FindObjectsByType<Behaviour>())
                if (b != null && b.enabled && b.GetType().Name == ablateName) { b.enabled = false; ablated.Add(b); }
        }

        static System.Collections.Generic.List<LobbyEntry> EntriesOf(NetLobbyState room)
        { var l = new System.Collections.Generic.List<LobbyEntry>(); foreach (var e in room.Entries) l.Add(e); return l; }

        string StatusLine(float t)
        {
            var nm = NetworkManager.Singleton; var service = NetSessionService.Instance;
            var sb = new StringBuilder($"[TFSTAT] t={t:0} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} fps={fpsShown:0.0} memMB={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576} gcMB={System.GC.GetTotalMemory(false) / 1048576} ");
            if (nm == null || !nm.IsListening) sb.Append("role=none ");
            else sb.Append($"role={(nm.IsHost ? "host" : "client")} clientId={nm.LocalClientId} connected={nm.IsConnectedClient || nm.IsServer} ");
            if (service != null) sb.Append($"code={service.Code} status=\"{service.Status}\"" + (string.IsNullOrEmpty(service.LastError) ? "" : $" error=\"{service.LastError}\""));
            sb.Append($" players={NetMatchHud.Players()}/{NetSessionService.MaxPlayers} authority={GameAuthority.Current}");
            var flow = NetGameFlow.Instance;
            if (flow != null) sb.Append($" ingame={flow.InGame} prepared={flow.ScenePrepared} spawned={flow.PlayersSpawned}");
            var room = NetLobbyState.Instance;
            if (room != null) sb.Append(" sala=[" + string.Join(",", EntriesOf(room).Select(e => $"J{e.PlayerId}:{(e.Team == Towerfall.Gameplay.Team.Red ? "R" : "A")}{e.Slot}:'{e.DisplayName}':{(e.Ready ? "LISTO" : "NOLISTO")}")) + $"] enPartida={room.InMatch.Value}");
            if (flow != null && nm != null && nm.IsServer) sb.Append($" inicio=\"{flow.StartBlocker() ?? "permitido"}\" iniciosRechazados={flow.StartsRefused}");
            var lp = Lobby; if (lp != null && lp.StartButton != null) sb.Append($" botonIniciar={lp.StartButton.interactable}");
            var mm = Menu; if (mm != null) sb.Append($" panel={mm.Current}" + (mm.Current == MainMenuController.Panel.Play && mm.PlayStatus != null && mm.PlayStatus.text.Length > 0 ? $" aviso=\"{mm.PlayStatus.text}\"" : ""));
            int ctrl = FindObjectsByType<Towerfall.Player.PrototypePlayerController>().Length;
            int cams = FindObjectsByType<Camera>().Count(c => c.isActiveAndEnabled);
            int ears = FindObjectsByType<AudioListener>().Count(l => l.isActiveAndEnabled);
            sb.Append($" jugadoresEnEscena={ctrl} camaras={cams} oidos={ears} |");
            foreach (var p in PlayerRegistry.Players.Where(p => p != null && p.isActiveAndEnabled).OrderBy(p => p.PlayerId))
            {
                var h = p.GetComponent<NetHealth>(); var drv = p.GetComponentInChildren<Towerfall.Player.Visual.PlayerVisualDriver>(); var c = p.GetComponent<NetCombat>(); var st = p.GetComponent<NetPlayerState>();
                sb.Append($" [id {p.PlayerId} {p.Team} {(p.IsLocal ? "LOCAL" : "remoto")} pos {p.transform.position.x:0.0},{p.transform.position.y:0.0},{p.transform.position.z:0.0} yaw {p.transform.eulerAngles.y:0}");
                if (h != null) sb.Append($" hp {h.Health.Value:0} muerto {h.Dead.Value} muertes {h.Deaths.Value} golpes {h.HitsTaken.Value} denegados {h.RespawnsDenied}"
                                         + $" oculto {h.BodyHidden} visibles {p.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled)} collider {(p.GetComponent<CharacterController>() is CharacterController pcc && pcc.enabled ? "si" : "no")}");
                if (drv != null && drv.Animator != null) sb.Append($" anim {(drv.Animator.GetCurrentAnimatorStateInfo(0).IsName("Run") ? "Run" : drv.Animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") ? "Idle" : "otro")} vel {drv.Current.horizontalSpeed:0.0} Speed {drv.Animator.GetFloat("Speed"):0.0}");
                if (st != null && !p.IsLocal) sb.Append($" estados {st.Received}");
                if (c != null) sb.Append($" tiros pedidos {c.ShotsRequested} aceptados {c.ShotsAccepted} rechazados {c.ShotsRejected} visuales {c.VisualShots}");
                var sw = p.GetComponent<NetSword>();
                if (sw != null && sw.Loadout != null) sb.Append($" espada {(sw.SwordOut.Value ? "fuera" : "guardada")} vista {(sw.Loadout.SwordEquipped ? "si" : "no")} ataquesVistos {sw.Loadout.AttacksPlayed} animAtaque {(attackStates.TryGetValue(p.PlayerId, out int an2) ? an2 : 0)} aceptados {sw.AttacksAccepted} golpes {sw.Hits} companerosNoDanados {sw.TeammatesSpared}");
                sb.Append("]");
            }
            var ds = NetDestructionSync.Instance; var au = FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            if (ds != null) sb.Append($" | destruccion: mapa ok {ds.MapMatches} hashMapa {ds.MapHash.Value:X8} lotes {ds.BatchesApplied} piezas {ds.NodesApplied} hash {ds.DestroyedHash:X8}");
            if (au != null && au.Graph != null)
            {
                int ir = 0, ib = 0, ip = 0;
                for (int i = 0; i < au.Scan.Pieces.Length; i++)
                {
                    if (!au.Graph.IsIntact(i)) continue;
                    byte rg = au.Scan.Pieces[i].Region;
                    if (rg == Towerfall.Destruction.StructureRegion.RedIsland) ir++; else if (rg == Towerfall.Destruction.StructureRegion.BlueIsland) ib++; else ip++;
                }
                sb.Append($" intactas {au.Graph.IntactCount} (rojo {ir} azul {ib} puente {ip}) destruidas {au.TotalDestroyed} secciones {au.TotalSections} protegidas {au.ProtectedHits}");
            }
            var ms = NetMatchState.Instance;
            if (ms != null && ms.IsSpawned)
                sb.Append($" | partida: spawners rojo {ms.RedSpawners.Value} azul {ms.BlueSpawners.Value} resultado {ms.Result} anuncios {ms.ResultAnnouncements}" +
                          (ms.IsOver ? $" anuncio=\"{NetMatchHud.ResultTitle(ms.Result)} {NetMatchHud.ResultLine(ms.Result)}\"" : "") +
                          $" partidaN {matchNumber}" +
                          (Towerfall.Audio.MusicPlayer.Instance != null ? $" musica {Towerfall.Audio.MusicPlayer.Instance.CurrentTrack} vol {Towerfall.Audio.MusicPlayer.Instance.Current.volume:0.00}" : " musica -") +
                          (ArcadeHud.Instance != null ? $" cinematica {(ArcadeHud.Instance.Cinematic.Active ? "EN CURSO" : ArcadeHud.Instance.Cinematic.Done ? "hecha" : "-")} efectosCine {ArcadeHud.Instance.Cinematic.EffectsShown} resultadosVisibles {(ArcadeHud.Instance.Results != null && ArcadeHud.Instance.Results.Visible)}" : ""));
            var cs = NetCannonSystem.Instance;
            if (cs != null && cs.Ready)
            {
                sb.Append(" canones [" + string.Join(",", Enumerable.Range(0, CannonRules.Count).Select(i => { var st = cs.State(i); return $"{i}:{(st.Occupant == NetCannonSystem.NoOccupant ? "-" : $"J{st.Occupant + 1}")}{(st.Disabled ? "X" : "")}d{st.Shots}y{st.Yaw / 10}e{st.Elevation / 10}"; })) + "]");
                if (cs.IsServer) sb.Append($" canonHost entradas {cs.Entries} rechazos {cs.Refusals} disparos {cs.ShotsFired} expulsiones {cs.Ejections} soporte0 {cs.SupportIntact(0)}/{cs.SupportTilesFound(0)}");
                var cu = PlayerRegistry.Local != null ? PlayerRegistry.Local.GetComponent<NetCannonUser>() : null;
                if (cu != null) sb.Append($" miCanon {cu.SeatedIn} lanzamientos {cu.Launches}");
                sb.Append(" |");
            }
            var rl = NetAbilityRoulette.Instance;
            if (rl != null && rl.IsSpawned)
            {
                var meP = PlayerRegistry.Local != null ? PlayerRegistry.Local.GetComponent<NetPowerups>() : null;
                sb.Append($" ruleta: seg {rl.Elapsed:0.0} fase {rl.Phase} ronda {rl.Round.Value} resultado {PowerupCatalog.Name(rl.Current)} gira {rl.SpinStart.Value - rl.MatchStart.Value:0.0} activa {rl.ActiveStart - rl.MatchStart.Value:0.0}-{rl.ActiveEnd - rl.MatchStart.Value:0.0} quedan {rl.ActiveLeft:0.0} proxima {rl.NextIn:0.0} rot {rl.Rotation:0.0} cancelada {rl.Cancelled.Value} vistas [{string.Join(",", rl.Seen)}]"
                          + (rl.IsServer ? $" elecciones {rl.Selections} omitidas {rl.Skipped} concesiones {rl.GrantsGiven} retiradas {rl.ClearedAtEnd}" : "")
                          + (meP != null && rl.Round.Value > 0 ? $" miHabilidad {PowerupCatalog.Name(rl.Current)} {meP.Remaining(rl.Current):0.0}s" : "")
                          + $" vista {(rl.View != null ? "si" : "no")} banderas {GameObject.FindObjectsByType<Transform>().Count(x => x.name.StartsWith("PF_DominationPoint"))} |");
            }
            foreach (var pp in PlayerRegistry.Players.Where(p => p != null).OrderBy(p => p.PlayerId))
            {
                var pw = pp.GetComponent<NetPowerups>();
                if (pw == null) continue;
                var act = Enumerable.Range(0, PowerupCatalog.TimedCount).Select(i => (Powerup)i).Where(pw.IsActive).Select(x => $"{x}:{pw.Remaining(x):0.0}");
                sb.Append($" mejoras J{pp.PlayerId} [{string.Join(",", act)}] concedidas {pw.GrantCount.Value}");
            }
            sb.Append(" |");
            sb.Append($" bombas: detonadasHost {NetBomb.HostDetonations} efectos {NetBomb.EffectsShown} soltadas {PlayerRegistry.Players.Where(p => p != null).Select(p => p.GetComponent<NetBombThrower>()).Where(b => b != null).Sum(b => b.Dropped)} vivas {FindObjectsByType<NetBomb>().Length} |");
            sb.Append($" rechazadosFin {PlayerRegistry.Players.Where(p => p != null).Select(p => p.GetComponent<NetCombat>()).Where(c => c != null).Sum(c => c.RejectedMatchOver)}");
            var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            if (ex != null) sb.Append($" detonaciones {ex.Detonations}");
            var dr = NetMatchDirector.Instance;
            if (dr != null && dr.IsSpawned)
            {
                sb.Append($" | extras: tiempo {dr.TimeLeft:0} evento {dr.CurrentEvent} enCurso {dr.EventRunning} eventos {dr.EventsStarted} viento {dr.Wind.Value.magnitude:0.0}"
                          + $" sacudidasTerremoto {dr.QuakeShoves} avisos {dr.MarkersShown}"
                          + $" meteoros {dr.MeteorsLaunched}/{dr.MeteorsSeen} minas {dr.MinesPlaced}/{dr.MinesExploded} cajas {dr.CratesSpawned}/{dr.CratesPicked} entidades {dr.Entities.Count} feed {dr.FeedLines}"
                          + $" fin {(ms != null ? ms.EndReason.Value : 0)} stats [" + string.Join(",", Enumerable.Range(0, dr.Stats.Count).Select(i => dr.Stats[i]).Select(x => $"J{x.ClientId + 1}:{x.Kills}/{x.Deaths}/{x.Damage}/{x.Pickups}")) + "]"
                          + $" mvp={(dr.HasMvp ? $"J{dr.Mvp.Value + 1}:'{NetMatchDirector.PlayerName(dr.Mvp.Value)}'" : "-")} etiquetas {MatchOverlay.NameTagsDrawn}");
            }
            foreach (var pp in PlayerRegistry.Players.Where(p => p != null).OrderBy(p => p.PlayerId))
            {
                var ab = pp.GetComponent<NetPlayerAbilities>(); var fx = pp.GetComponent<NetPlayerAnimFx>(); var pc = pp.GetComponent<Towerfall.Player.PrototypePlayerController>();
                if (ab == null) continue;
                var skin = pp.GetComponent<TeamSkin>();
                if (skin != null)
                {
                    var body = pp.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(x => x.sharedMesh == skin.BlueMesh || x.sharedMesh == skin.RedMesh);
                    sb.Append($" diseno J{pp.PlayerId}: {pp.Team} nombre '{NetMatchDirector.PlayerName(pp.OwnerClientId())}' malla {(body == null ? "-" : body.sharedMesh == skin.BlueMesh ? "AZUL" : "ROJA")} mat {(body != null && body.sharedMaterial != null ? body.sharedMaterial.name : "-")} cuerpos {skin.BodiesFound};");
                }
                sb.Append($" hab J{pp.PlayerId}: gancho {ab.HooksFired} enganchado {ab.Hooking.Value} guardia {ab.Blocking.Value} bloqueos {ab.BlocksMade.Value} minasPedidas {ab.MinesRequested} sismicos {ab.SlamsRequested}/{ab.SlamsAccepted}/{ab.SlamsSeen} cancelados {ab.SlamsCancelled} impactos {ab.SlamHits} empujes {ab.WavePushes}"
                          + (fx != null ? $" sacudidas {fx.FlinchesShown} lanzamientos {fx.ThrowsShown} capasTripo {fx.HasTripoLayers} vel {fx.MoveSpeed:0.0} guardiaClip {fx.GuardState} clips [{string.Join(",", fx.StatesEntered.OrderBy(k => k.Key).Select(k => $"{k.Key.Replace("TF_", "")}x{k.Value}"))}]" : "") + (pc != null ? $" vientoLocal {pc.WindVelocity.magnitude:0.0}" : "") + ";");
            }
            return sb.ToString();
        }
    
        // ------------------------------------------------------------------ 2026-12-12: HUD redesign checks (visual only)
        string hudCards; bool noCap, oldHud; float stressAt = -1f, nextSfxLog;
        static bool Has(string[] a, string flag) => System.Array.IndexOf(a, flag) >= 0;
        /// <summary>-tfhudcards "MegaBomb@20,Drunk@26": shows that reward card (picture only, no ability given); -tfoldhud: the old HUD.</summary>
        void HudChecks(float t)
        {
            if (Time.unscaledTime >= nextSfxLog)
            {
                nextSfxLog = Time.unscaledTime + 10f;
                Debug.Log($"[TFSFX] voces {Towerfall.Audio.Sfx.ActiveVoices} bucles {Towerfall.Audio.Sfx.ActiveLoops} omitidos {Towerfall.Audio.Sfx.Skipped} duplicados {Towerfall.Audio.Sfx.Duplicates} | {Towerfall.Audio.Sfx.Summary()}");
            }
            if (stressAt >= 0f && t >= stressAt && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                stressAt = -1f;
                var ex = FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
                if (ex != null)
                {
                    var kinds = new[] { Towerfall.Combat.PushKind.Rocket, Towerfall.Combat.PushKind.Bomb, Towerfall.Combat.PushKind.Mine, Towerfall.Combat.PushKind.Meteor };
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 40; i++)
                        ex.Detonate(new Vector3(Random.Range(-4f, 4f), 23.6f, -73f + Random.Range(-14f, 14f)), 1f, null, 3.5f, 0f, kinds[i % 4]);
                    Debug.Log($"[TFSTAT] prueba: 40 explosiones en un fotograma ({sw.Elapsed.TotalMilliseconds:0.0} ms), voces {Towerfall.Audio.Sfx.ActiveVoices}, omitidos {Towerfall.Audio.Sfx.Skipped}");
                }
            }
            var hud = ArcadeHud.Instance;
            if (oldHud && hud != null && hud.enabled) { hud.ForceOff(); Debug.Log("[TFSTAT] prueba: HUD anterior"); }
            if (string.IsNullOrEmpty(hudCards) || hud == null) return;
            var keep = new System.Collections.Generic.List<string>();
            foreach (var item in hudCards.Split(','))
            {
                var parts = item.Split('@');
                if (parts.Length != 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float at)) continue;
                if (t < at) { keep.Add(item); continue; }
                if (System.Enum.TryParse(parts[0], out Powerup p)) { hud.Card.Show(p, true); Debug.Log($"[TFSTAT] prueba: tarjeta {p}"); }
            }
            hudCards = string.Join(",", keep);
        }
}
}
