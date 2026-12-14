using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Menu;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Towerfall.NetGame;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.Menu
{
    /// <summary>
    /// Online match in one Editor process, without Unity services (direct transport on localhost; Relay itself is
    /// tested with builds): the real menu creates the session object, the host presses INICIAR PARTIDA, every
    /// system of the existing network layer runs on TwinTowers_Definitivo, and leaving returns to the menu.
    /// </summary>
    public class OnlineMatchPlayTests
    {
        const string Log = "Logs/OnlineMatchTests.txt";
        static void Report(string text) { Directory.CreateDirectory("Logs"); File.AppendAllText(Log, text + "\n"); TestContext.WriteLine(text); }

        static IEnumerator Until(System.Func<bool> condition, float seconds, string what)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - t0 > seconds) Assert.Fail("Timeout: " + what);
                yield return null;
            }
        }

        /// <summary>One Editor process holds a single player: the match tests start alone (the real rule, 2 players,
        /// is checked by <see cref="WaitingRoom_HostAlone_ShowsTheRoom_ChangesTeam_CannotStart_LeavesCleanly"/> and the builds).</summary>
        string savedName;

        [SetUp]
        public void SetUp()
        {
            NetGameFlow.RequireFullTeams = false;      // one Editor process = one player: the match tests start alone
            NetGameFlow.MinPlayersToStart = 1;
            savedName = PlayerPrefs.GetString(MatchLobbyPanel.NamePref, null);   // the tests must not keep this computer's name
            PlayerPrefs.DeleteKey(MatchLobbyPanel.NamePref);
            NetMatchDirector.EventsEnabled = false;   // no random meteor / earthquake in the middle of a long test
            // 2026-12-13: the same for the ability roulette. A test that is not about it never gets a random ability in the
            // middle of its scenario (it used to spin at 15 s: Rastro de bombas, Escudo reforzado or Espada definitiva made
            // cannon / death / sword tests fail now and then). Its first spin is after any test; the roulette tests set their
            // own calendar in their body (after this). Every roll is seeded: the same results every run.
            NetAbilityRoulette.TestTimes = QuietRoulette;
            NetAbilityRoulette.TestRandom = new System.Random(RouletteSeed);
            NetMatchDirector.CountdownSeconds = 0f;   // 2026-12-14: the start countdown only in its own test
        }

        /// <summary>Roulette calendar of the tests that are not about it: first spin at 15 min (no test lasts that long).</summary>
        public static readonly float[] QuietRoulette = { 900f };
        public const int RouletteSeed = 20261213;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            NetGameFlow.MinPlayersToStart = LobbyRules.MinPlayersToStart;
            NetGameFlow.RequireFullTeams = true;
            if (savedName != null) PlayerPrefs.SetString(MatchLobbyPanel.NamePref, savedName); else PlayerPrefs.DeleteKey(MatchLobbyPanel.NamePref);
            NetMatchState.RequireBothTeams = true;
            NetMatchDirector.EventsEnabled = true;
            NetMatchDirector.CountdownSeconds = 4f;
            NetAbilityRoulette.TestTimes = null; NetAbilityRoulette.TestSpin = -1f; NetAbilityRoulette.TestAbility = -1f; NetAbilityRoulette.TestRandom = null;
            UnmuteRealInput();
            var nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening) nm.Shutdown();
                yield return null;
                Object.Destroy(nm.gameObject);
            }
            foreach (var l in Object.FindObjectsByType<NetLobbyState>()) Object.Destroy(l.gameObject);
            NetGameFlow.EndMessage = "";
            MatchLobbyPanel.AutoHost = true;
            yield return null; yield return null;
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator HostFromTheMenu_StartsTheMatch_OnTheDefinitiveMap_ThenLeavesToTheMenu()
        {
            MatchLobbyPanel.AutoHost = false;
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            var menu = Object.FindAnyObjectByType<MainMenuController>();
            var lobby = Object.FindAnyObjectByType<MatchLobbyPanel>();
            menu.Show(MainMenuController.Panel.Play);
            menu.CreateButton.onClick.Invoke();
            Assert.AreEqual(MainMenuController.Panel.Host, menu.Current);
            var service = lobby.EnsureSession();
            Assert.IsNotNull(service, "PF_NetSession created by the menu");
            Assert.IsNull(NetworkManager.Singleton.NetworkConfig.PlayerPrefab, "no automatic player at connection");
            service.HostDirect(7791);
            yield return Until(() => NetworkManager.Singleton.IsServer && NetLobbyState.Instance != null, 10f, "host started");
            yield return Until(() => menu.Current == MainMenuController.Panel.Lobby, 5f, "waiting room shown once the session exists");
            yield return null;
            Assert.AreEqual(GameAuthority.Mode.Host, GameAuthority.Current);
            Assert.AreEqual(0, Object.FindObjectsByType<Towerfall.Player.PrototypePlayerController>().Length, "no player in the menu");
            Assert.IsTrue(lobby.StartButton.interactable, "INICIAR PARTIDA enabled for the host");
            StringAssert.Contains("1/8", lobby.HostPlayers.text);

            lobby.StartButton.onClick.Invoke();
            yield return Until(() => SceneManager.GetActiveScene().name == NetGameFlow.GameScene && PlayerRegistry.Local != null, 60f, "map loaded and own player created");
            yield return new WaitForSeconds(1.5f);

            var players = Object.FindObjectsByType<Towerfall.Player.PrototypePlayerController>();
            var me = PlayerRegistry.Local;
            var expected = NetGameFlow.SlotSpawns[0];
            int cams = Object.FindObjectsByType<Camera>().Count(c => c.isActiveAndEnabled);
            int ears = Object.FindObjectsByType<AudioListener>().Count(l => l.isActiveAndEnabled);
            var sync = NetDestructionSync.Instance;
            Report($"Match: scene {SceneManager.GetActiveScene().name}; players active {players.Length}; local {me.name} at {me.transform.position:F2} (slot 0 {expected.feet}), team {me.Team}; cameras {cams}, listeners {ears}; respawn services {Object.FindObjectsByType<Towerfall.Spawners.RespawnService>().Length}; map hash {sync?.MapHash.Value:X8}; lobby players {NetLobbyState.Instance?.Players.Value}, in match {NetLobbyState.Instance?.InMatch.Value}");
            Assert.AreEqual(1, players.Length, "only the network player (the lab's offline player is switched off)");
            Assert.IsNotNull(me.GetComponent<NetworkObject>());
            Assert.IsTrue(me.GetComponent<NetworkObject>().IsPlayerObject && me.IsLocal);
            // 2026-12-13 (user's request): the first appearance is on a random spawn platform of the team, any floor
            var under = PlatformUnder(me);
            Report($"First appearance on {(under != null ? under.name + " (floor " + under.Level + ")" : "no platform")}");
            Assert.IsNotNull(under, "on a spawn platform (random), not at the fixed ground point");
            Assert.AreEqual(Towerfall.Gameplay.Team.Red, under.Team, "a platform of its own team");
            Assert.IsTrue(me.GetComponent<CharacterController>().isGrounded, "standing on it");
            Assert.AreEqual(Towerfall.Gameplay.Team.Red, me.Team, "slot 0 = red");
            Assert.AreEqual(1, cams, "one camera");
            Assert.AreEqual(1, ears, "one audio listener");
            Assert.IsNotNull(me.GetComponentInChildren<Towerfall.Player.Visual.PlayerVisualDriver>(), "knight visual");
            Assert.AreEqual(2, Object.FindObjectsByType<Towerfall.Spawners.RespawnService>().Length, "the map's two per-team respawn services stay online");
            Assert.IsNotNull(sync, "destruction sync spawned");
            Assert.AreNotEqual(0u, sync.MapHash.Value, "map fingerprint published");
            Assert.IsTrue(NetLobbyState.Instance.InMatch.Value);
            Assert.AreEqual(1, NetLobbyState.Instance.Players.Value);

            // Bazooka through the network path (host = authority): a block of the ENEMY (blue) tower is destroyed and
            // recorded. The host is red, and online a team's explosions spare its own structure, so it shoots from
            // inside the blue tower (slot 1 point).
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            int intact0 = auth.Graph.IntactCount;
            var combat = me.GetComponent<NetCombat>();
            Teleport(me, NetGameFlow.SlotSpawns[1].feet);
            yield return new WaitForSeconds(0.5f);
            var target = TargetNear(auth, me, Towerfall.Destruction.StructureRegion.BlueIsland);
            combat.BotFireAt(target);
            yield return Until(() => sync.BatchesSent > 0, 5f, "explosion destroyed blocks and the batch was recorded");
            Report($"Shot: accepted {combat.ShotsAccepted}, batches {sync.BatchesSent}, destroyed {intact0 - auth.Graph.IntactCount} intact pieces lost");
            Assert.AreEqual(1, combat.ShotsAccepted);
            Assert.Less(auth.Graph.IntactCount, intact0);

            // Leave: back to the main menu, session closed.
            yield return service.Leave().AsIEnumerator();
            yield return Until(() => SceneManager.GetActiveScene().name == NetGameFlow.MenuScene && Object.FindAnyObjectByType<MainMenuController>() != null, 30f, "back to the menu");
            yield return null; yield return null;
            Assert.IsFalse(NetworkManager.Singleton.IsListening);
            yield return null; yield return null;
            Assert.AreEqual(0, Towerfall.Audio.Sfx.ActiveLoops, "2026-12-13: no looping sound (wind, rumble, rope, rockets...) left after leaving the match");
            Assert.AreEqual(GameAuthority.Mode.Offline, GameAuthority.Current);
            Assert.AreEqual(0, Object.FindObjectsByType<Towerfall.Player.PrototypePlayerController>().Length);
            Report($"Leave: scene {SceneManager.GetActiveScene().name}, listening {NetworkManager.Singleton.IsListening}, panel {Object.FindAnyObjectByType<MainMenuController>().Current}");
        }

        // ------------------------------------------------------------------ waiting room

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator WaitingRoom_HostAlone_ShowsTheRoom_ChangesTeam_CannotStart_LeavesCleanly()
        {
            NetGameFlow.RequireFullTeams = true;   // the real rule: 4 players, 2 per team, all READY
            MatchLobbyPanel.AutoHost = false;
            bool runInBackground0 = Application.runInBackground;
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            var menu = Object.FindAnyObjectByType<MainMenuController>();
            var lobby = Object.FindAnyObjectByType<MatchLobbyPanel>();
            menu.Show(MainMenuController.Panel.Play);
            menu.CreateButton.onClick.Invoke();
            var service = lobby.EnsureSession();
            service.HostDirect(7795);
            yield return Until(() => menu.Current == MainMenuController.Panel.Lobby && NetLobbyState.Instance != null && NetLobbyState.Instance.Entries.Count == 1, 10f, "room with the host");
            yield return null; yield return null;
            var room = NetLobbyState.Instance;
            Assert.IsTrue(menu.LobbyPanel.activeInHierarchy && !menu.HostPanel.activeSelf, "waiting room panel shown");
            Assert.IsTrue(Application.runInBackground, "online session: the game keeps running when the window loses focus");
            Assert.IsTrue(lobby.HostCode.text.Length > 0);
            StringAssert.Contains("1/8", lobby.HostPlayers.text);
            // Host in the first red place, every other place free.
            StringAssert.Contains("Jugador 1", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);
            StringAssert.Contains("anfitrion", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);
            StringAssert.Contains("(tu)", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);
            Assert.AreEqual(MatchLobbyPanel.NotReadyText, lobby.SlotState(Towerfall.Gameplay.Team.Red, 0).text, "joins NOT READY");
            foreach (var (team, i) in new[] { (Towerfall.Gameplay.Team.Red, 1), (Towerfall.Gameplay.Team.Red, 2), (Towerfall.Gameplay.Team.Red, 3),
                                              (Towerfall.Gameplay.Team.Blue, 0), (Towerfall.Gameplay.Team.Blue, 1), (Towerfall.Gameplay.Team.Blue, 2), (Towerfall.Gameplay.Team.Blue, 3) })
                Assert.AreEqual("Puesto libre", lobby.SlotName(team, i).text, $"{team} {i} free");
            Assert.IsFalse(lobby.RedButton.interactable, "already red");
            Assert.IsTrue(lobby.BlueButton.interactable, "blue has room");
            // One player: cannot start (button and host rule).
            Assert.IsTrue(lobby.StartButton.gameObject.activeInHierarchy, "the host sees INICIAR PARTIDA");
            Assert.IsTrue(lobby.StartButton.interactable, "alone: PRACTICE available");
            StringAssert.Contains("PRÁCTICA", lobby.StartButton.GetComponentInChildren<UnityEngine.UI.Text>(true).text);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(NetGameFlow.MenuScene, SceneManager.GetActiveScene().name, "still in the room");
            StringAssert.Contains("PRÁCTICA", lobby.LobbyStatus.text);

            // Name: typed, cleaned, synchronised, shown; empty -> "Jugador 1".
            lobby.NameInput.text = "  Ana <b>Mar</b>  ";
            lobby.CommitName();
            yield return Until(() => room.TryGetEntry(NetworkManager.ServerClientId, out var e) && e.Name.ToString() == "Ana bMarb", 5f, "name set by the host");
            yield return null;
            StringAssert.StartsWith("Ana bMarb", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);
            Assert.AreEqual("Ana bMarb", PlayerNames.Get(NetworkManager.ServerClientId), "names registry (feed, summary, tags)");
            Assert.AreEqual("Ana bMarb", PlayerPrefs.GetString(MatchLobbyPanel.NamePref), "kept on this computer");
            lobby.NameInput.text = "";
            lobby.CommitName();
            yield return Until(() => room.TryGetEntry(NetworkManager.ServerClientId, out var e) && e.Name.Length == 0, 5f, "name cleared");
            yield return null;
            StringAssert.StartsWith("Jugador 1", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);

            // READY: on, shown, cancel, on again; a team change sets it back to NOT READY.
            Assert.IsTrue(lobby.ReadyButton.interactable);
            lobby.ReadyButton.onClick.Invoke();
            yield return Until(() => room.TryGetEntry(NetworkManager.ServerClientId, out var e) && e.Ready, 5f, "ready");
            yield return null;
            Assert.AreEqual(MatchLobbyPanel.ReadyText, lobby.SlotState(Towerfall.Gameplay.Team.Red, 0).text);
            Assert.AreEqual(1, room.CountReady());
            Assert.IsTrue(lobby.StartButton.interactable, "alone: PRACTICE whatever READY says");
            lobby.ReadyButton.onClick.Invoke();
            yield return Until(() => room.TryGetEntry(NetworkManager.ServerClientId, out var e) && !e.Ready, 5f, "ready cancelled");
            lobby.ReadyButton.onClick.Invoke();
            yield return Until(() => room.CountReady() == 1, 5f, "ready again");
            Report($"Room name/ready: '{lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text}' '{lobby.SlotState(Towerfall.Gameplay.Team.Red, 0).text}', status '{lobby.LobbyStatus.text}', refused starts {NetGameFlow.Instance.StartsRefused}");
            Report($"Room: code {lobby.HostCode.text}, {lobby.HostPlayers.text}, red 1 '{lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text}', start enabled {lobby.StartButton.interactable}, status '{lobby.LobbyStatus.text}'");

            // Team change: the host moves to blue (slot 1), the list and the UI follow; back to red.
            lobby.BlueButton.onClick.Invoke();
            yield return Until(() => room.TryGetEntry(NetworkManager.Singleton.LocalClientId, out var e) && e.Team == Towerfall.Gameplay.Team.Blue, 5f, "host in blue");
            yield return null;
            Assert.IsTrue(service.TryGetSlot(NetworkManager.ServerClientId, out int slot) && slot == 1, "NetSessionService slot follows the team (slot 1 = blue)");
            Assert.IsTrue(room.TryGetEntry(NetworkManager.ServerClientId, out var afterTeam) && !afterTeam.Ready, "team change: NOT READY again");
            Assert.AreEqual(MatchLobbyPanel.NotReadyText, lobby.SlotState(Towerfall.Gameplay.Team.Blue, 0).text);
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, Towerfall.Netcode.NetPlayerLink.TeamOf(slot), "same rule as the match (NetPlayerLink)");
            StringAssert.Contains("Jugador 1", lobby.SlotName(Towerfall.Gameplay.Team.Blue, 0).text);
            Assert.AreEqual("Puesto libre", lobby.SlotName(Towerfall.Gameplay.Team.Red, 0).text);
            Assert.AreEqual(1, room.CountTeam(Towerfall.Gameplay.Team.Blue));
            Assert.AreEqual(0, room.CountTeam(Towerfall.Gameplay.Team.Red));
            Assert.IsTrue(lobby.RedButton.interactable && !lobby.BlueButton.interactable);
            Report($"Team: host -> blue, slot {slot}, blue 1 '{lobby.SlotName(Towerfall.Gameplay.Team.Blue, 0).text}', changes {room.TeamChanges}");
            lobby.RedButton.onClick.Invoke();
            yield return Until(() => room.TryGetEntry(NetworkManager.Singleton.LocalClientId, out var e) && e.Team == Towerfall.Gameplay.Team.Red, 5f, "host back in red");
            Assert.AreEqual(2, room.TeamChanges);

            // Leave the room: menu (play panel), no session, no connection.
            lobby.LobbyBackButton.onClick.Invoke();
            yield return Until(() => menu.Current == MainMenuController.Panel.Play && !NetworkManager.Singleton.IsListening, 15f, "left the room");
            yield return null; yield return null;
            Assert.AreEqual("", service.Code, "no session left (no session code)");
            Assert.AreEqual("", service.LastError, "own exit: no error");
            Assert.IsTrue(service.LeftOnPurpose);
            Assert.AreEqual("", NetGameFlow.EndMessage, "own exit: no 'host closed' notice");
            Assert.IsFalse(NetworkManager.Singleton.IsListening || NetworkManager.Singleton.ShutdownInProgress, "no connection left");
            Assert.AreEqual(GameAuthority.Mode.Offline, GameAuthority.Current);
            Assert.IsNull(NetLobbyState.Instance, "room state gone");
            Assert.AreEqual(runInBackground0, Application.runInBackground, "run-in-background restored after the session");
            Assert.AreEqual(NetGameFlow.MenuScene, SceneManager.GetActiveScene().name);
            Report($"Room leave: panel {menu.Current}, listening {NetworkManager.Singleton.IsListening}, session code '{service.Code}', authority {GameAuthority.Current}");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator WaitingRoom_TheChosenTeam_IsTheTeamInTheMatch()
        {
            MatchLobbyPanel.AutoHost = false;
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            var menu = Object.FindAnyObjectByType<MainMenuController>();
            var lobby = Object.FindAnyObjectByType<MatchLobbyPanel>();
            menu.Show(MainMenuController.Panel.Play);
            menu.CreateButton.onClick.Invoke();
            lobby.EnsureSession().HostDirect(7796);
            yield return Until(() => menu.Current == MainMenuController.Panel.Lobby && NetLobbyState.Instance != null && NetLobbyState.Instance.Entries.Count == 1, 10f, "room with the host");
            lobby.BlueButton.onClick.Invoke();
            yield return Until(() => NetLobbyState.Instance.CountTeam(Towerfall.Gameplay.Team.Blue) == 1, 5f, "host in blue");
            yield return null;
            lobby.StartButton.onClick.Invoke();
            yield return Until(() => SceneManager.GetActiveScene().name == NetGameFlow.GameScene && PlayerRegistry.Local != null, 60f, "map loaded and own player created");
            yield return new WaitForSeconds(1f);
            var me = PlayerRegistry.Local;
            Report($"Match after choosing blue: team {me.Team}, at {me.transform.position:F2} (slot 1 {NetGameFlow.SlotSpawns[1].feet}); team buttons usable {lobby != null}");
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, me.Team, "PlayerIdentity.Team = the team chosen in the room");
            var underBlue = PlatformUnder(me);
            Assert.IsNotNull(underBlue, "starts on a spawn platform");
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, underBlue.Team, "starts in the blue tower");
            // Team changes are closed once the match runs.
            NetLobbyState.Instance.RequestTeam(Towerfall.Gameplay.Team.Red);
            yield return Until(() => NetLobbyState.Instance.TeamRefusals == 1, 5f, "refused in match");
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, me.Team);
        }

        // ------------------------------------------------------------------ helpers (victory / protection)

        static void Teleport(PlayerIdentity me, Vector3 feet)
        {
            var cc = me.GetComponent<CharacterController>();
            cc.enabled = false;
            me.transform.position = feet;
            cc.enabled = true;
        }

        /// <summary>A block of <paramref name="region"/> about 8 m away, in the open (line of sight from the chest).</summary>
        static Vector3 TargetNear(Towerfall.Destruction.DestructionAuthority auth, PlayerIdentity me, byte region)
        {
            Vector3 chest = me.transform.position + Vector3.up * 1.4f;
            return auth.Scan.Pieces.Where(p => !p.Leaf && !p.Anchor && p.Region == region && p.Transform.gameObject.activeInHierarchy && auth.Graph.IsIntact(System.Array.IndexOf(auth.Scan.Pieces, p)))
                       .Select(p => p.Bounds.center)
                       .Where(c => { float d = Vector3.Distance(c, chest); return d > 6f && d < 12f && Mathf.Abs(c.y - chest.y) < 2.5f; })
                       .OrderBy(c => Mathf.Abs(Vector3.Distance(c, chest) - 8f)).First();
        }

        static int IntactIn(Towerfall.Destruction.DestructionAuthority auth, byte region)
        {
            int n = 0;
            for (int i = 0; i < auth.Scan.Pieces.Length; i++) if (auth.Scan.Pieces[i].Region == region && auth.Graph.IsIntact(i)) n++;
            return n;
        }

        // ------------------------------------------------------------------ own structure protection

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator OwnStructure_IsProtected_EnemyStructure_IsDamaged_ThroughTheRealRocket()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            Assert.AreEqual(Towerfall.Gameplay.Team.Red, me.Team);
            Assert.IsTrue(Towerfall.Combat.ExplosionSystem.ProtectOwnStructure, "protection on in the online match");
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var sync = NetDestructionSync.Instance;
            var combat = me.GetComponent<NetCombat>();

            // 1. Red player, red tower block 8 m away: the rocket explodes, nothing of the red structure is destroyed.
            int red0 = IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland), det0 = ex.Detonations, prot0 = auth.ProtectedHits, batches0 = sync.BatchesSent;
            combat.BotFireAt(TargetNear(auth, me, Towerfall.Destruction.StructureRegion.RedIsland));
            yield return Until(() => ex.Detonations > det0, 5f, "own-structure rocket exploded");
            yield return new WaitForSeconds(0.5f);
            int red1 = IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland);
            Report($"Own structure: rocket exploded ({ex.Detonations - det0}), red intact {red0} -> {red1}, pieces spared {auth.ProtectedHits - prot0}, batches {sync.BatchesSent - batches0}");
            Assert.AreEqual(red0, red1, "a red player cannot damage the red structure");
            Assert.Greater(auth.ProtectedHits, prot0, "the explosion did reach red blocks (they were spared)");
            Assert.AreEqual(batches0, sync.BatchesSent, "nothing destroyed, nothing to synchronise");

            // 2. Same player inside the blue tower: a blue block is destroyed and the batch is synchronised.
            Teleport(me, NetGameFlow.SlotSpawns[1].feet);
            yield return new WaitForSeconds(1f);
            int blue0 = IntactIn(auth, Towerfall.Destruction.StructureRegion.BlueIsland); det0 = ex.Detonations;
            combat.BotFireAt(TargetNear(auth, me, Towerfall.Destruction.StructureRegion.BlueIsland));
            yield return Until(() => ex.Detonations > det0, 5f, "enemy-structure rocket exploded");
            yield return Until(() => sync.BatchesSent > batches0, 5f, "destruction batch recorded");
            int blue1 = IntactIn(auth, Towerfall.Destruction.StructureRegion.BlueIsland);
            Report($"Enemy structure: blue intact {blue0} -> {blue1}, batches {sync.BatchesSent - batches0}, red intact still {IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland)}");
            Assert.Less(blue1, blue0, "a red player damages the blue structure");
            Assert.AreEqual(red0, IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland));

            // 3. An explosion with no shooter (or offline) is unchanged: it damages any structure.
            int redBefore = IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland);
            var redBlock = auth.Scan.Pieces.First(p => !p.Leaf && !p.Anchor && p.Region == Towerfall.Destruction.StructureRegion.RedIsland && auth.Graph.IsIntact(System.Array.IndexOf(auth.Scan.Pieces, p))).Bounds.center;
            ex.Detonate(redBlock);
            yield return null; yield return null;
            Assert.Less(IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland), redBefore, "no shooter: no protection");
        }

        // ------------------------------------------------------------------ sword (basic attack)

        /// <summary>A second network player owned by the host (a real PF_NetPlayer: NetHealth, NetSword...), slot = team.</summary>
        static IEnumerator SpawnTarget(int slot, System.Action<PlayerIdentity> done)
        {
            var prefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs.Select(p => p.Prefab).First(p => p != null && p.GetComponent<NetHealth>() != null);
            var go = Object.Instantiate(prefab, NetGameFlow.SlotSpawns[slot].feet + Vector3.right * 6f, Quaternion.identity);
            // Owned by the host, so it first gets the host's player id (OwnerClientId + 1): the registry reports the
            // duplicate. Test only (a real player is owned by its own client); it then gets an id of its own.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("PlayerRegistry: id 1 .* is already used"));
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            yield return null;
            var id = go.GetComponent<PlayerIdentity>();
            id.TeamMember.AssignPlayerId(9);
            id.SetControl(PlayerControl.Remote);                  // no input, no camera: a target
            go.GetComponent<NetPlayerLink>().Slot.Value = slot;
            yield return null; yield return null;
            done(id);
        }

        static void Place(PlayerIdentity p, Vector3 feet, Vector3 lookAt)
        {
            var rot = Quaternion.LookRotation(new Vector3(lookAt.x - feet.x, 0f, lookAt.z - feet.z));
            var pc = p.GetComponent<Towerfall.Player.PrototypePlayerController>();
            if (p.IsLocal) ((Towerfall.Spawners.IRespawnTarget)pc).OnSpawnGranted(feet, rot, null);
            else { var cc = p.GetComponent<CharacterController>(); cc.enabled = false; p.transform.SetPositionAndRotation(feet, rot); cc.enabled = true; }
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Sword_BasicAttack_PlaysOnce_DamagesEnemyOnce_SparesTeammate_WorksAfterRespawn()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var mySword = me.GetComponent<NetSword>();
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            var animator = ((Component)loadout).GetComponentInParent<PlayerIdentity>().GetComponentInChildren<Animator>();
            Assert.IsNotNull(mySword, "NetSword on the network player");
            Assert.IsNotNull(loadout, "the player's sword loadout");

            // 1. Take the sword out, put it away, take it out (synchronised flag follows).
            loadout.SetSwordEquipped(true); yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(loadout.SwordEquipped && mySword.SwordOut.Value, "sword out");
            loadout.SetSwordEquipped(false); yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(loadout.SwordEquipped || mySword.SwordOut.Value, "sword put away");
            Assert.IsFalse(loadout.TryAttack(), "no sword attack with the sword put away");
            loadout.SetSwordEquipped(true); yield return new WaitForSeconds(0.8f);

            // An enemy (blue) 1 m in front, facing each other.
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, enemy.Team);
            var enemyHealth = enemy.GetComponent<NetHealth>();
            Vector3 here = me.transform.position;
            Place(enemy, here + me.transform.forward * 1.0f, here);
            Place(me, here, here + me.transform.forward);
            yield return new WaitForSeconds(0.3f);

            // 2-4. One attack: plays once (spam ignored), the enemy loses health ONCE although both slashes pass through it.
            float hp0 = enemyHealth.Health.Value; int hits0 = enemyHealth.HitsTaken.Value, played0 = loadout.AttacksPlayed;
            Assert.IsTrue(loadout.TryAttack(), "attack starts");
            for (int i = 0; i < 5; i++) Assert.IsFalse(loadout.TryAttack(), "no simultaneous attacks");
            bool sawAttackState = false;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime) { if (animator.GetCurrentAnimatorStateInfo(0).IsName("Attack")) sawAttackState = true; yield return null; }
            Report($"Sword hit: played {loadout.AttacksPlayed - played0}, Attack state seen {sawAttackState}, enemy hp {hp0:0} -> {enemyHealth.Health.Value:0}, hits taken +{enemyHealth.HitsTaken.Value - hits0}, accepted {mySword.AttacksAccepted}, sword hits {mySword.Hits}, back in Idle {animator.GetCurrentAnimatorStateInfo(0).IsName("Idle")}");
            Assert.AreEqual(1, loadout.AttacksPlayed - played0, "one attack played");
            Assert.IsTrue(sawAttackState, "the attack animation played");
            Assert.AreEqual(hp0 - mySword.Damage, enemyHealth.Health.Value, 0.01f, "the enemy lost the sword damage");
            Assert.AreEqual(1, enemyHealth.HitsTaken.Value - hits0, "hit once per attack");
            Assert.IsFalse(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack"), "not stuck in the attack pose");

            // 5. Same target as a TEAM-MATE (red slot 2): no damage.
            enemy.GetComponent<NetPlayerLink>().Slot.Value = 2;
            yield return null; yield return null;
            Assert.AreEqual(me.Team, enemy.Team);
            float hpMate = enemyHealth.Health.Value; int spared0 = mySword.TeammatesSpared;
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(loadout.TryAttack(), "second attack after the cooldown");
            yield return new WaitForSeconds(1.6f);
            Report($"Sword teammate: hp {hpMate:0} -> {enemyHealth.Health.Value:0}, spared {mySword.TeammatesSpared - spared0}");
            Assert.AreEqual(hpMate, enemyHealth.Health.Value, "a team-mate takes no damage");
            Assert.AreEqual(1, mySword.TeammatesSpared - spared0);

            // Enemy again; a target out of reach (3 m) is not hit.
            enemy.GetComponent<NetPlayerLink>().Slot.Value = 1;
            yield return null; yield return null;
            Place(enemy, here + me.transform.forward * 3f, here);
            float hpFar = enemyHealth.Health.Value;
            Assert.IsTrue(loadout.TryAttack());
            yield return new WaitForSeconds(1.6f);
            Assert.AreEqual(hpFar, enemyHealth.Health.Value, "out of reach: no damage");

            // 8. After my own death and respawn the sword still works and still damages.
            var myHealth = me.GetComponent<NetHealth>();
            int granted = myHealth.RespawnsGranted;
            var cc = me.GetComponent<CharacterController>();
            cc.enabled = false; me.transform.position = new Vector3(here.x, -60f, here.z); cc.enabled = true;
            yield return Until(() => myHealth.Dead.Value, 10f, "death by fall");
            Assert.IsFalse(loadout.TryAttack(), "no attack while dead");
            yield return Until(() => !myHealth.Dead.Value && myHealth.RespawnsGranted > granted, 15f, "respawned");
            yield return new WaitForSeconds(0.5f);
            Vector3 after = me.transform.position;
            Place(enemy, after + me.transform.forward * 0.9f, after);
            yield return new WaitForSeconds(0.3f);
            float hpAfter = enemyHealth.Health.Value;
            Assert.IsTrue(loadout.SwordEquipped, "still holding the sword after respawning");
            Assert.IsTrue(loadout.TryAttack(), "attack after respawning");
            yield return new WaitForSeconds(1.6f);
            Report($"Sword after respawn: hp {hpAfter:0} -> {enemyHealth.Health.Value:0}");
            Assert.AreEqual(hpAfter - mySword.Damage, enemyHealth.Health.Value, 0.01f, "damage after respawning");
        }

        // ------------------------------------------------------------------ 2026-12-12: walking attack, slam charge + shock wave

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Sword_WalkingAttack_LegsKeepStepping_Slam_ChargeStill_MoveCancels_WavePushesFarEnemy()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var ab = me.GetComponent<NetPlayerAbilities>();
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            var animator = ((Component)loadout).GetComponentInParent<PlayerIdentity>().GetComponentInChildren<Animator>();
            loadout.SetSwordEquipped(true); yield return new WaitForSeconds(0.8f);
            Vector3 here = me.transform.position, fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd);

            // 1. Attack standing, then walk during the swing: the swing moves to the upper-body layer, the legs walk.
            Assert.IsTrue(loadout.TryAttack(), "attack starts standing");
            yield return new WaitForSeconds(0.15f);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack"), "standing: full-body attack");
            bool upperSeen = false, legsWalked = false;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                pc.AddImpulse(side * 40f * Time.deltaTime);   // keep walking sideways (stays on the roof)
                if (animator.GetCurrentAnimatorStateInfo(1).IsName("Attack") && animator.GetLayerWeight(1) > 0.9f) upperSeen = true;
                var b = animator.GetCurrentAnimatorStateInfo(0); var nb = animator.GetNextAnimatorStateInfo(0);
                if (b.IsName("Run") || (animator.IsInTransition(0) && nb.IsName("Run"))) legsWalked = true;
                yield return null;
            }
            Report($"Walking attack: upper-body swing {upperSeen}, legs in Run {legsWalked}");
            Assert.IsTrue(upperSeen, "the swing continues on the upper-body layer");
            Assert.IsTrue(legsWalked, "the legs walk during the attack");
            yield return new WaitForSeconds(1.5f);

            // 2. Moving: the charge cannot start.
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            int req0 = ab.SlamsRequested;
            pc.AddImpulse(side * 6f); yield return null; yield return null;
            Assert.IsTrue(ab.TooFastForSlam, "moving: too fast");
            Assert.IsFalse(ab.RequestSlam(), "no charge while moving");
            Assert.AreEqual(req0, ab.SlamsRequested);
            yield return new WaitForSeconds(1f);

            // 3. Standing still: the charge starts; moving cancels it (animation and attack), no wave.
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            var eh = enemy.GetComponent<NetHealth>();
            Place(enemy, here + fwd * 7f, here);          // beyond the old slam radius (3.2 m), inside the wave (8 m from the blade)
            yield return new WaitForSeconds(0.4f);
            int cancel0 = ab.SlamsCancelled, push0 = ab.WavePushes;
            Assert.IsTrue(ab.RequestSlam(), "charge starts standing still");
            yield return Until(() => ab.Charging, 2f, "charge running");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Special") || animator.GetNextAnimatorStateInfo(0).IsName("Special"), "charge animation");
            pc.AddImpulse(side * 6f);
            yield return Until(() => ab.SlamsCancelled > cancel0, 2f, "moving cancels the charge");
            yield return new WaitForSeconds(0.3f);
            bool stillSpecial = animator.GetCurrentAnimatorStateInfo(0).IsName("Special") && !animator.IsInTransition(0);
            yield return new WaitForSeconds(2f);
            Report($"Slam cancel: cancelled {ab.SlamsCancelled - cancel0}, still in Special {stillSpecial}, pushes {ab.WavePushes - push0}, cooldown left {ab.SlamCooldownLeft:0.0}");
            Assert.IsFalse(stillSpecial, "the animation stops");
            Assert.AreEqual(push0, ab.WavePushes, "a cancelled charge launches no wave");
            Assert.IsFalse(ab.Charging);

            // 4. Full charge standing still: the wave reaches the enemy at 7 m and pushes it away (no damage that far).
            Place(me, here, here + fwd); Place(enemy, here + fwd * 7f, here);
            yield return new WaitForSeconds(0.6f);
            yield return Until(() => ab.SlamCooldownLeft <= 0f, 4f, "short wait after a cancel");
            float hp0 = eh.Health.Value;
            // the test target is host-owned but not locally driven: its controller collects the push without moving
            var impulseField = typeof(Towerfall.Player.PrototypePlayerController).GetField("impulse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var epc = enemy.GetComponent<Towerfall.Player.PrototypePlayerController>();
            Vector3 imp0 = (Vector3)impulseField.GetValue(epc);
            Assert.IsTrue(ab.RequestSlam(), "second charge");
            yield return Until(() => ab.WavePushes > push0, 4f, "the wave pushes the enemy");
            bool ring = Object.FindAnyObjectByType<ShockwaveFx>() != null;
            yield return new WaitForSeconds(0.4f);
            Vector3 moved = (Vector3)impulseField.GetValue(epc) - imp0; moved.y = 0f;
            Report($"Slam wave: enemy at 7 m got a push of {moved.magnitude:0.0} m/s (away {Vector3.Dot(moved, fwd):0.0}), hp {hp0:0} -> {eh.Health.Value:0}, cancelled {ab.SlamsCancelled - cancel0}");
            Assert.Greater(Vector3.Dot(moved, fwd), 7f, "pushed away from the slam");
            Assert.AreEqual(hp0, eh.Health.Value, 0.01f, "far from the blade: push only");
            Assert.AreEqual(1, ab.SlamsCancelled - cancel0, "the full charge was not cancelled");
            Assert.IsTrue(ring, "the wave ring is visible");
            yield return new WaitForSeconds(1f);
            Assert.IsNull(Object.FindAnyObjectByType<ShockwaveFx>(), "the ring removes itself");
        }

        // ------------------------------------------------------------------ 2026-12-12: own bazooka rocket, faster sword

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Bazooka_OwnRocket_NoDamage_ButStillPushes_EnemyRocketStillHurts_SwordAttack50PercentFaster()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local; var hp = me.GetComponent<NetHealth>();
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            Vector3 here = me.transform.position;
            Place(enemy, here + Vector3.right * 20f, here);
            yield return new WaitForSeconds(0.5f);

            // own rocket at my feet: no damage, the push is unchanged
            float h0 = hp.Health.Value; int self0 = hp.SelfRocketsIgnored; Vector3 p0 = me.transform.position;
            ex.Detonate(here + Vector3.up * 0.3f, 1f, me.transform.root);
            yield return new WaitForSeconds(0.5f);
            float moved = Vector3.Distance(new Vector3(p0.x, 0f, p0.z), new Vector3(me.transform.position.x, 0f, me.transform.position.z)) + Mathf.Abs(me.transform.position.y - p0.y);
            Report($"Own rocket: hp {h0:0} -> {hp.Health.Value:0}, ignored +{hp.SelfRocketsIgnored - self0}, moved {moved:0.0} m");
            Assert.AreEqual(h0, hp.Health.Value, 0.01f, "own rocket: no damage");
            Assert.AreEqual(1, hp.SelfRocketsIgnored - self0);
            Assert.Greater(moved, 0.3f, "own rocket: still pushed (rocket jump)");
            yield return new WaitForSeconds(1.5f);

            // an enemy's rocket still hurts me; a rocket with no shooter too
            Place(me, here, here + Vector3.forward); yield return new WaitForSeconds(0.5f);
            float h1 = hp.Health.Value;
            ex.Detonate(me.transform.position + Vector3.right * 1.8f + Vector3.up * 0.3f, 1f, enemy.transform.root);   // close, not lethal
            yield return new WaitForSeconds(0.3f);
            Report($"Enemy rocket: hp {h1:0} -> {hp.Health.Value:0}");
            Assert.Less(hp.Health.Value, h1 - 1f, "enemy rocket: damage as before");
            Assert.IsFalse(hp.Dead.Value, "(test) still alive for the sword part");
            yield return new WaitForSeconds(1.5f);

            // sword: Attack state 50 % faster on both layers, cooldown divided by 1.5
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            Assert.AreEqual(1.5f, Towerfall.Combat.MeleeTiming.AttackSpeed);
            Assert.AreEqual(1.35f / 1.5f, loadout.AttackCooldown, 1e-3f, "cooldown 0.9 s");
            var animator = ((Component)loadout).GetComponentInParent<PlayerIdentity>().GetComponentInChildren<Animator>();
            loadout.SetSwordEquipped(true); yield return new WaitForSeconds(0.8f);
            float t0 = Time.time;
            Assert.IsTrue(loadout.TryAttack());
            yield return Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Attack"), 1f, "attack plays");
            var st = animator.GetCurrentAnimatorStateInfo(0);
            yield return Until(() => !loadout.Busy, 3f, "attack over");
            float took = Time.time - t0;
            Report($"Sword attack: state speed {st.speed:0.00}, length {st.length:0.00} s, busy for {took:0.00} s");
            Assert.AreEqual(1.5f, st.speed, 1e-3f, "animation 50 % faster");
            Assert.Less(took, 1.05f, "the whole attack is shorter (was about 1.4 s)");
        }

        // ------------------------------------------------------------------ 2026-12-12: the new roulette abilities

        static int Mines(ulong owner) { var d = NetMatchDirector.Instance; int n = 0; foreach (var e in d.Entities) if (e.Kind == WorldEntity.Mine && e.Owner == owner) n++; return n; }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator NewAbilities_MegaJumpCursesMinesTrailBazookaBombsMegaBombSwordUltimate_Work_AndEnd()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var pw = me.GetComponent<NetPowerups>(); var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var ab = me.GetComponent<NetPlayerAbilities>(); var thrower = me.GetComponent<NetBombThrower>(); var combat = me.GetComponent<NetCombat>();
            double Now() => NetworkManager.Singleton.ServerTime.Time;
            Vector3 here = me.transform.position, fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();

            // mega mega jump x4, curses
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.MegaJump, Now() + 3)); yield return null; yield return null;
            Assert.AreEqual(8f, pc.JumpMultiplier, 1e-3f, "mega mega jump: x8 height");
            pw.ServerClear(Powerup.MegaJump); yield return null; yield return null;
            Assert.AreEqual(1f, pc.JumpMultiplier, 1e-3f, "back to normal");
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.Inverted, Now() + 3)); yield return null; yield return null;
            Assert.IsTrue(pc.InvertMove, "reversed controls");
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.Drunk, Now() + 3));
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(pc.DrunkAmount, 0.5f, "dizzy");
            float roll = Mathf.Abs(Mathf.DeltaAngle(0f, pc.CameraPivot.localEulerAngles.z));
            yield return Until(() => !pw.IsActive(Powerup.Drunk) && !pw.IsActive(Powerup.Inverted), 5f, "curses end");
            yield return new WaitForSeconds(1.5f);
            Report($"Curses: inverted then off {pc.InvertMove}, dizzy roll seen {roll:0.0} deg, after {pc.DrunkAmount:0.00}");
            Assert.IsFalse(pc.InvertMove); Assert.AreEqual(0f, pc.DrunkAmount, 1e-3f, "the dizziness wears off");

            // infinite mines: 6 mines in a row, no 2-limit, 0.5 s apart
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.InfiniteMines, Now() + 20)); yield return null; yield return null;
            Assert.AreEqual(0.5f, ab.MineCooldown, 1e-3f);
            int m0 = Mines(me.GetComponent<NetworkObject>().OwnerClientId);
            for (int i = 0; i < 6; i++)
            {
                Place(me, here + fwd * (i * 0.0f) + Vector3.Cross(Vector3.up, fwd) * (i - 2.5f) * 0.6f, here + fwd * 5f);
                yield return new WaitForSeconds(0.15f);
                Assert.IsTrue(ab.RequestMine(), $"mine {i}");
                yield return new WaitForSeconds(0.5f);
            }
            int mines = Mines(me.GetComponent<NetworkObject>().OwnerClientId);
            Report($"Infinite mines: {m0} -> {mines}");
            Assert.GreaterOrEqual(mines, 6, "more than 2 mines");
            pw.ServerClear(Powerup.InfiniteMines); yield return null; yield return null;
            Assert.AreEqual(8f, ab.MineCooldown, 1e-3f, "normal cooldown again");
            // clear the mines (enemy players never come here; they are the host's own anyway)
            var dir = NetMatchDirector.Instance;
            for (int i = dir.Entities.Count - 1; i >= 0; i--) if (dir.Entities[i].Kind == WorldEntity.Mine) dir.Entities.RemoveAt(i);

            // bomb trail: walking drops bombs (1 every 2 m), standing still does not
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.5f);
            int t0 = thrower.TrailBombs;
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.BombTrail, Now() + 20));
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(t0, thrower.TrailBombs, "standing still: no bombs");
            // a controlled walk back and forth in 0.4 m steps (an impulse push adds up: it once threw the player off the roof)
            for (int k = 1; k <= 12; k++) { Place(me, here + fwd * (k * 0.4f), here + fwd * 10f); yield return new WaitForFixedUpdate(); yield return null; }
            for (int k = 11; k >= 0; k--) { Place(me, here + fwd * (k * 0.4f), here + fwd * 10f); yield return new WaitForFixedUpdate(); yield return null; }
            int trail = thrower.TrailBombs - t0;
            Report($"Bomb trail: {trail} bombs while walking");
            Assert.GreaterOrEqual(trail, 1, "walking drops bombs");
            pw.ServerClear(Powerup.BombTrail);
            yield return new WaitForSeconds(4f);                                    // the trail bombs explode (spared: own team)

            // bazooka of bombs: a shot throws a bomb, no rocket
            yield return Until(() => !me.GetComponent<NetHealth>().Dead.Value, 15f, "(test) alive");
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.BazookaBombs, Now() + 5)); yield return null; yield return null;
            int bb0 = thrower.BazookaBombs, acc0 = combat.ShotsAccepted;
            combat.BotFireAt(me.transform.position + fwd * 15f + Vector3.up * 1.2f);
            yield return new WaitForSeconds(0.3f);
            Report($"Bazooka of bombs: bombs +{thrower.BazookaBombs - bb0}, shots accepted +{combat.ShotsAccepted - acc0}");
            Assert.AreEqual(1, thrower.BazookaBombs - bb0, "the shot is a bomb");
            pw.ServerClear(Powerup.BazookaBombs);
            yield return new WaitForSeconds(4f);

            // mega bomb: a normal bomb of mine explodes with x2 radius
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.MegaBomb, Now() + 20)); yield return null; yield return null;
            int mega0 = NetBomb.MegaExplosions;
            Assert.IsTrue(thrower.TryDrop(), "bomb");
            yield return Until(() => NetBomb.MegaExplosions > mega0, 6f, "mega bomb explodes");
            var lb = thrower.LastBomb;
            Report($"Mega bomb: player radius {(lb != null ? lb.LastUsedRadius : -1f):0.0} m (normal {(lb != null ? lb.BlastRadius : -1f):0.0})");
            Assert.AreEqual(lb.BlastRadius * 2f, lb.LastUsedRadius, 0.05f, "x2 radius");
            pw.ServerClear(Powerup.MegaBomb);
            yield return new WaitForSeconds(1f);

            // sword ultimate: the wave reaches an enemy at 20 m (normal wave: 8 m) and pushes it x4
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            loadout.SetSwordEquipped(true);
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            Place(me, here, here + fwd); Place(enemy, here + fwd * 20f, here);
            yield return new WaitForSeconds(1f);
            var impulseField = typeof(Towerfall.Player.PrototypePlayerController).GetField("impulse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var epc = enemy.GetComponent<Towerfall.Player.PrototypePlayerController>();
            Vector3 imp0 = (Vector3)impulseField.GetValue(epc);
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.SwordUltimate, Now() + 20)); yield return null; yield return null;
            Assert.AreEqual(4f, ab.SlamFactor, 1e-3f);
            int push0 = ab.WavePushes, ult0 = ab.UltimateSlams;
            yield return Until(() => ab.SlamCooldownLeft <= 0f, 10f, "slam ready");
            Assert.IsTrue(ab.RequestSlam(), "ultimate slam");
            yield return Until(() => ab.WavePushes > push0, 5f, "the x4 wave reaches 20 m");
            Vector3 got = (Vector3)impulseField.GetValue(epc) - imp0; got.y = 0f;
            Report($"Sword ultimate: enemy at 20 m pushed {got.magnitude:0.0} m/s, ultimate slams +{ab.UltimateSlams - ult0}");
            Assert.AreEqual(1, ab.UltimateSlams - ult0);
            Assert.Greater(Vector3.Dot(got, fwd), 20f, "pushed hard (x4)");
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Meteor_KillsWithOneImpact_EvenShielded_And_PlayerCannotWalkThroughStructurePieces()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local; var hp = me.GetComponent<NetHealth>(); var pw = me.GetComponent<NetPowerups>();
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            Vector3 here = me.transform.position, fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();

            // a piece of a destroyed structure (Debris layer) in front: walking into it stops the player
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.layer = LayerMask.NameToLayer("Debris");
            piece.transform.localScale = new Vector3(3f, 3f, 0.6f);
            piece.transform.SetPositionAndRotation(here + fwd * 2f + Vector3.up * 1.5f, Quaternion.LookRotation(fwd));
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
            for (float t = 0f; t < 1.2f; t += Time.deltaTime) { pc.AddImpulse(fwd * 25f * Time.deltaTime); yield return null; }
            float ahead = Vector3.Dot(me.transform.position - here, fwd);
            Report($"Structure piece: walked {ahead:0.00} m towards a piece 2 m ahead (its face at 1.7 m)");
            Assert.Less(ahead, 1.75f, "the player is stopped by the piece, does not pass through it");
            Object.Destroy(piece);
            yield return new WaitForSeconds(0.5f);

            // 2026-12-12: explosions break loose structure pieces, and a rocket stops on them (does not pass through)
            var view2 = Object.FindAnyObjectByType<Towerfall.Destruction.StructureView>();
            GameObject Loose(Vector3 at)
            {
                var sec = new GameObject("TestSection") { layer = LayerMask.NameToLayer("Debris") };
                sec.transform.position = at;
                var rb = sec.AddComponent<Rigidbody>(); rb.isKinematic = true;
                var pieceGo = GameObject.CreatePrimitive(PrimitiveType.Cube); pieceGo.layer = sec.layer;
                pieceGo.transform.SetParent(sec.transform, false); pieceGo.transform.localScale = new Vector3(2f, 2f, 2f);
                sec.AddComponent<Towerfall.Destruction.DetachedChunk>().Init(view2, -40f);
                return pieceGo;
            }
            Physics.SyncTransforms();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var p1 = Loose(here + fwd * 6f + Vector3.up * 3f); Physics.SyncTransforms();
            int lb0 = view2.LoosePiecesBroken;
            ex.Detonate(p1.transform.position + Vector3.up * 0.5f, 1f, null, 3f, 50f);
            yield return null;
            Assert.IsFalse(p1.activeSelf, "an explosion breaks a loose piece");
            Assert.AreEqual(1, view2.LoosePiecesBroken - lb0);
            Assert.IsFalse(p1.transform.parent.gameObject.activeSelf, "a section without pieces ends");
            var p2 = Loose(here + fwd * 10f + Vector3.up * 1.4f); Physics.SyncTransforms();
            var pool = Object.FindAnyObjectByType<Towerfall.Combat.ProjectilePool>();
            int det0 = ex.Detonations;
            pool.Fire(here + Vector3.up * 1.4f + fwd * 1.5f, fwd, me.transform.root);
            yield return Until(() => !p2.activeSelf, 3f, "the rocket hits the loose piece and breaks it");
            Report($"Loose pieces: broken {view2.LoosePiecesBroken - lb0}, rocket explosions +{ex.Detonations - det0}");
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(0, LayerMask.NameToLayer("Debris")), "bombs (Default) bounce on loose pieces");

            // a meteor kills with one impact, even with the shield on
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            pw.ServerGrantUntil(Powerup.Shield, NetworkManager.Singleton.ServerTime.Time + 20);
            yield return null; yield return null;
            var dir = NetMatchDirector.Instance;
            yield return Until(() => !hp.Dead.Value, 15f, "(test) alive before the meteor");
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.6f);
            pw.ServerGrantUntil(Powerup.Shield, NetworkManager.Singleton.ServerTime.Time + 20); yield return null; yield return null;
            int mk0 = dir.MeteorKillsHits;
            var impact = typeof(NetMatchDirector).GetMethod("MeteorImpact", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            impact.Invoke(dir, new object[] { me.transform.position + fwd * 1.5f });
            yield return null; yield return null;
            Report($"Meteor: dead {hp.Dead.Value}, hits {dir.MeteorKillsHits}");
            Assert.IsTrue(hp.Dead.Value, "one meteor impact kills (even shielded)");
            Assert.AreEqual(1, dir.MeteorKillsHits - mk0, "killed by the meteor itself");
        }

        // ------------------------------------------------------------------ 2026-12-12: redesigned HUD

        static Rect CanvasRect(Canvas canvas, RectTransform rt)
        {
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            Vector2 a = canvas.transform.InverseTransformPoint(c[0]), b = canvas.transform.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator ArcadeHud_Shown_NoInput_NoOverlaps_CardsForEveryAbility_RealDurations_DeathClearsTheAbility()
        {
            MuteRealInput();
            yield return HostMatch();
            yield return Until(() => ArcadeHud.Showing, 5f, "new HUD on screen");
            var hud = ArcadeHud.Instance;
            // never takes input
            Assert.IsNull(hud.Canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>(), "no raycaster: it cannot block the controls");
            Assert.IsFalse(hud.Canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).Any(g => g.raycastTarget), "no graphic catches the mouse");
            // layout: the pieces that can be on screen together never overlap (the canvas is scaled from 1920x1080 by its
            // height: every 16:9 resolution, 1920x1080 / 1600x900 / 1366x768 / 1280x720, gives this same layout)
            Canvas.ForceUpdateCanvases();
            var cv = hud.Canvas;
            var parts = new (string n, Rect r)[]
            {
                ("top", CanvasRect(cv, hud.Top.Root)), ("alert", CanvasRect(cv, hud.Alert.Root)), ("wheel", CanvasRect(cv, hud.Wheel.Root)),
                ("card", CanvasRect(cv, hud.Card.Root)), ("abilities", CanvasRect(cv, hud.Abilities.Root)), ("vitals", CanvasRect(cv, hud.Vitals.Root)),
            };
            var screen = ((RectTransform)cv.transform).rect;
            foreach (var (n, r) in parts)
                Assert.IsTrue(r.xMin >= screen.xMin - 0.5f && r.xMax <= screen.xMax + 0.5f && r.yMin >= screen.yMin - 0.5f && r.yMax <= screen.yMax + 0.5f, $"{n} inside the screen ({r} in {screen})");
            for (int i = 1; i < parts.Length; i++)
                for (int j = i + 1; j < parts.Length; j++)
                    Assert.IsFalse(parts[i].r.Overlaps(parts[j].r), $"{parts[i].n} overlaps {parts[j].n}: {parts[i].r} / {parts[j].r}");
            Assert.IsFalse(parts[0].r.Overlaps(parts[1].r), "top bar / event alert");
            Report($"HUD layout (canvas {screen.width:0}x{screen.height:0}): " + string.Join(", ", parts.Select(p => $"{p.n} {p.r.xMin:0},{p.r.yMin:0}-{p.r.xMax:0},{p.r.yMax:0}")));

            // a card for every ability: icon, name and description fit, the duration is the real one
            var seenIcons = new System.Collections.Generic.HashSet<Sprite>();
            foreach (var p in HudStyle.WheelOrder)
            {
                hud.Card.Show(p, true);
                yield return null;
                var texts = hud.Card.Root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
                var name = texts.First(t => t.name == "Name"); var desc = texts.First(t => t.name == "Desc");
                name.ForceMeshUpdate(); desc.ForceMeshUpdate();
                Assert.LessOrEqual(name.textBounds.size.x, name.rectTransform.rect.width + 1f, $"{p}: name fits");
                Assert.LessOrEqual(desc.textBounds.size.x, desc.rectTransform.rect.width + 1f, $"{p}: description fits ({desc.text})");
                string want = PowerupCatalog.IsTimed(p) ? $"{NetAbilityRoulette.LengthOf(p):0} s" : "Instant";
                StringAssert.Contains(want, hud.Card.ShownDuration, $"{p}: real duration");
                var icon = hud.Card.Root.GetComponentsInChildren<UnityEngine.UI.Image>(true).First(i => i.name == "Icon").sprite;
                Assert.IsNotNull(icon); Assert.IsTrue(seenIcons.Add(icon), $"{p}: its own icon");
            }
            Assert.AreEqual(14, seenIcons.Count);
            hud.Card.Hide();

            // the active-ability panel follows the real time left; dying removes it at once
            var me = PlayerRegistry.Local; var pw = me.GetComponent<NetPowerups>(); var hp = me.GetComponent<NetHealth>();
            Assert.IsTrue(pw.ServerGrantUntil(Powerup.Shield, NetworkManager.Singleton.ServerTime.Time + 12));
            yield return new WaitForSeconds(0.5f);
            Assert.Contains(Powerup.Shield, hud.Abilities.Showing);
            var timeText = hud.Abilities.Root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true).First(t => t.name == "Time" && t.gameObject.activeInHierarchy);
            Assert.AreEqual($"{Mathf.CeilToInt(pw.Remaining(Powerup.Shield))} s", timeText.text, "seconds = the real time left");
            hp.ServerApplyDamage(10000f, "prueba");
            yield return null; yield return null;
            Report($"HUD death: dead {hp.Dead.Value}, rows {hud.Abilities.VisibleRows}, health '{hud.Vitals.HealthText}'");
            Assert.AreEqual(0, hud.Abilities.VisibleRows, "lost on death: the panel goes at once");
            Assert.AreEqual("ELIMINADO", hud.Vitals.HealthText);
            yield return Until(() => !hp.Dead.Value, 15f, "respawned");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual("100 / 100", hud.Vitals.HealthText);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator ArcadeHud_Wheel_StopsOnTheHostsResult_CardMatches_OneSoundEach_AlertOncePerEvent()
        {
            MuteRealInput();
            NetAbilityRoulette.TestTimes = new[] { 14f, 24f, 34f }; NetAbilityRoulette.TestSpin = 3f; NetAbilityRoulette.TestAbility = 5f;
            yield return HostMatch();
            yield return Until(() => ArcadeHud.Showing, 5f, "new HUD on screen");
            var hud = ArcadeHud.Instance; var rl = NetAbilityRoulette.Instance;
            int Sound(string n) => hud.SoundCounts.TryGetValue(n, out int k) ? k : 0;
            int Rewards() => Sound("hud_reward_common") + Sound("hud_reward_epic") + Sound("hud_reward_legendary") + Sound("hud_curse");
            for (int round = 1; round <= 3; round++)
            {
                int appear0 = Sound("hud_wheel_appear"), reward0 = Rewards(), cards0 = hud.Card.Cards, ticks0 = hud.Wheel.Ticks;
                yield return Until(() => rl.Round.Value == round, 20f, $"roulette {round}");
                yield return Until(() => hud.Wheel.ShownRound == round && hud.Wheel.StoppedOn.HasValue, 8f, "the wheel stops");
                yield return new WaitForSeconds(0.3f);
                var host = rl.Current;
                Report($"HUD wheel {round}: host chose {host}, wheel stopped on {hud.Wheel.StoppedOn}, card {hud.Card.Shown}, ticks {hud.Wheel.Ticks - ticks0}, appear +{Sound("hud_wheel_appear") - appear0}, reward sounds +{Rewards() - reward0}");
                Assert.AreEqual(host, hud.Wheel.StoppedOn.Value, "the drawn wheel stops on the host's result");
                Assert.AreEqual(host, HudStyle.UnderPointer(hud.Wheel.DiscRotation), "and stays there");
                Assert.AreEqual(host, hud.Card.Shown, "the card shows the same ability");
                Assert.AreEqual(1, hud.Card.Cards - cards0, "one card");
                Assert.AreEqual(1, Sound("hud_wheel_appear") - appear0, "one appear sound");
                Assert.AreEqual(1, Rewards() - reward0, "one reward sound");
                Assert.Greater(hud.Wheel.Ticks - ticks0, 3, "ticks while spinning");
                yield return new WaitForSeconds(0.6f);
                Assert.AreEqual(1, Rewards() - reward0, "still one (no repeat)");
            }
            // an event alert: shown once, one sound
            int alerts0 = hud.Alert.Alerts, meteor0 = Sound("hud_alert_meteor");
            NetMatchDirector.Instance.Announce(MatchEvent.Meteors);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(MatchEvent.Meteors, hud.Alert.Showing);
            Assert.AreEqual(1, hud.Alert.Alerts - alerts0); Assert.AreEqual(1, Sound("hud_alert_meteor") - meteor0, "one alarm");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1, Sound("hud_alert_meteor") - meteor0, "no repeat");
            Report($"HUD sounds: {string.Join(", ", hud.SoundCounts.Select(kv => kv.Key + " " + kv.Value))}");
        }

        // ------------------------------------------------------------------ 2026-12-13: game audio

        // 2026-12-13 (user: "a veces el sonido del lanzamiento de la bomba o bazuca desaparece" / "el misil no llega a la
        // parte de atras de la otra torre")
        [UnityTest]
        [Timeout(200000)]
        public IEnumerator FarFromTheMapCentre_ShotAndBombThrow_AreHeard_TheRocketReachesTheBackOfTheOtherTower()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local; var combat = me.GetComponent<NetCombat>(); var thrower = me.GetComponent<NetBombThrower>();
            // 1. in the BLUE tower (more than 130 m from the map centre, where the switched-off waiting-room ear stays)
            var blue = NetGameFlow.SlotSpawns[1];
            Place(me, blue.feet, blue.feet + Vector3.forward); yield return new WaitForSeconds(1f);
            var ear = Towerfall.Audio.SfxRunner.Ear;
            Assert.IsNotNull(ear, "an ear");
            Assert.IsTrue(ear.GetComponent<AudioListener>().isActiveAndEnabled, "the ear that really hears (enabled)");
            Assert.Less(Vector3.Distance(ear.position, me.transform.position), 20f, "the player's camera, not the map centre");
            int skipped0 = Towerfall.Audio.Sfx.Skipped;
            for (int i = 0; i < 4; i++)
            {
                int f0 = Snd("bazooka_fire");
                combat.BotFireAt(me.transform.position + Vector3.forward * 15f + Vector3.up * 1.2f);
                yield return new WaitForSeconds(0.9f);
                Assert.AreEqual(f0 + 1, Snd("bazooka_fire"), $"shot {i + 1}: its sound plays");
            }
            int t0 = Snd("bomb_throw");
            Assert.IsTrue(thrower.TryDrop());
            yield return Until(() => Snd("bomb_throw") > t0, 3f, "bomb throw heard");
            Report($"Far from the centre: ear at {ear.position:F0} (player {me.transform.position:F0}), 4 shots heard, bomb throw heard, skipped +{Towerfall.Audio.Sfx.Skipped - skipped0}");
            yield return new WaitForSeconds(3.5f);

            // 2. range: a shot from the red tower over everything (y 70, the structures end at 59) flies far enough to
            //    reach the farthest corner of the blue structure (196 m from the farthest red platform)
            // the real rocket of the match (its pool: speed, lifetime) launched over everything from above the red tower
            var pool = Object.FindAnyObjectByType<Towerfall.Combat.ProjectilePool>();
            var rockets = pool.GetComponentsInChildren<Towerfall.Combat.Projectile>(true);
            Assert.IsTrue(pool.Fire(new Vector3(0f, 80f, 20f), Vector3.back, me.transform.root));
            yield return null;
            var flying = rockets.FirstOrDefault(r => r.gameObject.activeSelf);
            Assert.IsNotNull(flying, "a rocket in the air");
            Vector3 start = flying.transform.position; float far = 0f, t = Time.time;
            while (flying.gameObject.activeSelf && Time.time - t < 10f) { far = Mathf.Max(far, Vector3.Distance(start, flying.transform.position)); yield return null; }
            Report($"Rocket range: flew {far:0} m in {Time.time - t:0.0} s (farthest blue corner 196 m)");
            Assert.Greater(far, 205f, "it reaches the back of the other tower (196 m), with margin");
        }

        // 2026-12-13: the redesigned results screen (victory / defeat, MVP, summary), combat HUD hidden
        IEnumerator ResultsScreen(Towerfall.Netcode.MatchResult declared, string expectedTitle, bool victory)
        {
            MuteRealInput();
            yield return HostMatch();
            var hud = ArcadeHud.Instance;
            var dir = NetMatchDirector.Instance;
            Assert.IsNotNull(hud); Assert.IsNotNull(hud.Results);
            yield return Until(() => dir.IndexOfStat(NetworkManager.Singleton.LocalClientId) >= 0, 10f, "own stats row");
            Towerfall.Menu.MenuSfx.Played.Clear();
            Assert.IsTrue(hud.Top.Root.gameObject.activeSelf && hud.Vitals.Root.gameObject.activeSelf, "combat HUD during the match");
            Assert.IsTrue(NetMatchState.Instance.ServerDeclare(declared, 1));
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(ArcadeHud.ResultsShowing, "the end of the match is on screen");
            // 2026-12-13: first the losing tower's cinematic (about 5 s), then the results
            Assert.IsTrue(hud.Cinematic.Active, "the losing tower's cinematic plays first");
            Assert.IsFalse(hud.Results.Visible, "results after the cinematic");
            yield return Until(() => hud.Cinematic.Done && !hud.Cinematic.Active, 8f, "cinematic over");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(hud.Results.Visible, "the new results screen");
            Assert.AreEqual(expectedTitle, hud.Results.TitleText);
            Assert.IsFalse(hud.Top.Root.gameObject.activeSelf || hud.Abilities.Root.gameObject.activeSelf || hud.Vitals.Root.gameObject.activeSelf, "combat HUD hidden: nothing over the results");
            yield return new WaitForSecondsRealtime(3.2f);
            int n = dir.Stats.Count;
            Assert.AreEqual(Mathf.Min(n, HudResults.MaxRows), hud.Results.RowsShown, "one row per player");
            Assert.AreEqual(hud.Results.RowsShown, hud.Results.RowsRevealed, "every row revealed one after the other");
            Assert.GreaterOrEqual(hud.Results.LocalRow, 0, "the local player's row stands out");
            if (dir.HasMvp) { Assert.IsTrue(hud.Results.MvpShown, "MVP presented"); Assert.GreaterOrEqual(hud.Results.MvpRow, 0, "MVP row stands out"); Assert.AreEqual(dir.Mvp.Value, hud.Results.MvpClientId); }
            int Snd(Towerfall.Menu.MenuSfx.Kind k) => Towerfall.Menu.MenuSfx.Played.TryGetValue(k, out int v) ? v : 0;
            Assert.AreEqual(victory ? 1 : 0, Snd(Towerfall.Menu.MenuSfx.Kind.Victory), "victory sound once");
            Assert.AreEqual(victory ? 0 : 1, Snd(Towerfall.Menu.MenuSfx.Kind.Defeat), "defeat sound once");
            Assert.AreEqual(hud.Results.RowsShown, Snd(Towerfall.Menu.MenuSfx.Kind.Row), "one tick per row");
            Assert.AreEqual(dir.HasMvp ? 1 : 0, Snd(Towerfall.Menu.MenuSfx.Kind.Mvp));
            Report($"Results screen: '{hud.Results.TitleText}', rows {hud.Results.RowsShown} (local {hud.Results.LocalRow}, MVP {hud.Results.MvpRow}), MVP shown {hud.Results.MvpShown}, confetti {hud.Results.ConfettiCount}, sounds {string.Join(", ", Towerfall.Menu.MenuSfx.Played.Select(kv => kv.Key + " " + kv.Value))}");
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator ResultsScreen_Victory_Confetti_Mvp_Table_CombatHudHidden() => ResultsScreen(Towerfall.Netcode.MatchResult.RedWins, "VICTORIA", true);

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator ResultsScreen_Defeat_OwnAnimationAndSound_Table() => ResultsScreen(Towerfall.Netcode.MatchResult.BlueWins, "DERROTA", false);

        // 2026-12-14: the start countdown: "¿LISTOS?", 3, 2, 1, "¡A LUCHAR!" on network time; until it ends the player cannot
        // walk, jump, shoot or throw (the host refuses too), and the 10-minute clock starts after it
        [UnityTest]
        [Timeout(200000)]
        public IEnumerator StartCountdown_NoMovingOrShootingUntilALuchar_ClockStartsAfterIt()
        {
            NetMatchDirector.CountdownSeconds = 22f;         // long enough to still be in "¿LISTOS?" once the map is ready
            MuteRealInput();
            yield return HostMatch();
            var d = NetMatchDirector.Instance; var hud = ArcadeHud.Instance; var me = PlayerRegistry.Local;
            Assert.IsTrue(d.InCountdown, "still counting down");
            Assert.AreEqual(d.MatchLength, (float)(d.MatchEnd.Value - d.CountdownEnd.Value), 1e-3f, "the 10 minutes start after the countdown");
            Assert.AreEqual(d.MatchLength, d.TimeLeft, 1e-3f, "the clock shows 10:00 meanwhile");
            Assert.IsTrue(hud.Countdown.Visible, "countdown on screen");
            Assert.Greater(d.CountdownLeft, 3.2f, "still before the numbers"); Assert.AreEqual("¿LISTOS?", hud.Countdown.Text);
            int tick0 = SoundCount("cd_tick"), go0 = SoundCount("cd_go");
            Assert.IsTrue(Towerfall.Player.PrototypePlayerController.MovementFrozen, "the player waits");
            var thrower = me.GetComponent<NetBombThrower>();
            Assert.IsFalse(thrower.TryDrop(), "no bomb during the countdown");
            var combat = me.GetComponent<NetCombat>();
            int rejected = combat.RejectedMatchOver;
            var texts = new System.Collections.Generic.HashSet<string>();
            while (d.InCountdown) { texts.Add(hud.Countdown.Text); yield return null; }
            texts.Add(hud.Countdown.Text);
            yield return null; yield return null;
            Report($"Countdown: texts [{string.Join(", ", texts)}], numbers {hud.Countdown.NumbersShown}, go {hud.Countdown.GoShown}, sounds tick {SoundCount("cd_tick")} go {SoundCount("cd_go")}");
            foreach (var t in new[] { "3", "2", "1", "¡A LUCHAR!" }) Assert.IsTrue(texts.Contains(t) || hud.Countdown.Text == t, "shown: " + t);
            Assert.AreEqual(3, hud.Countdown.NumbersShown, "3, 2, 1 once each");
            Assert.IsTrue(hud.Countdown.GoShown, "¡A LUCHAR!");
            Assert.AreEqual(3, SoundCount("cd_tick") - tick0, "one beep per number"); Assert.AreEqual(1, SoundCount("cd_go") - go0, "one fanfare");
            Assert.IsFalse(Towerfall.Player.PrototypePlayerController.MovementFrozen, "free to move");
            Assert.IsTrue(thrower.TryDrop(), "bombs allowed now");
            Assert.Less(d.TimeLeft, d.MatchLength, "the clock runs");
            Assert.AreEqual(rejected, combat.RejectedMatchOver);
            yield return new WaitForSecondsRealtime(1.6f);
            Assert.IsFalse(hud.Countdown.Visible, "gone after ¡A LUCHAR!");
        }

        /// <summary>Waits (at most 0.5 s real time) until a timed ability is active on this player; instant ones: one frame.</summary>
        static IEnumerator WaitGranted(NetPowerups pw, Powerup p)
        {
            float until = Time.realtimeSinceStartup + 0.5f;
            yield return null;
            while (PowerupCatalog.IsTimed(p) && !pw.IsActive(p) && Time.realtimeSinceStartup < until) yield return null;
            yield return null;
        }

        static int SoundCount(string clip) => ArcadeHud.Instance != null && ArcadeHud.Instance.SoundCounts.TryGetValue(clip, out int n) ? n : 0;

        // 2026-12-13 (final mission): the end-of-match cinematic is visual and local only: it changes no result, no stats, no
        // blocks, detonates nothing, gives the camera and the controls back, and a draw has none
        [UnityTest]
        [Timeout(200000)]
        public IEnumerator EndCinematic_VisualOnly_NoStatsNoBlocksNoDetonations_CameraBack()
        {
            MuteRealInput();
            yield return HostMatch();
            var hud = ArcadeHud.Instance; var dir = NetMatchDirector.Instance;
            yield return Until(() => dir.IndexOfStat(NetworkManager.Singleton.LocalClientId) >= 0, 10f, "own stats row");
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            var me = PlayerRegistry.Local;
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var playerCam = me.GetComponentsInChildren<Camera>().First(c => c.isActiveAndEnabled);
            string Stats() { var sb = new System.Text.StringBuilder(); for (int i = 0; i < dir.Stats.Count; i++) { var r = dir.Stats[i]; sb.Append($"{r.ClientId}:{r.Kills}/{r.Deaths}/{r.Damage}/{r.Pickups};"); } return sb.ToString(); }
            int detonations = ex.Detonations, destroyed = auth != null ? auth.TotalDestroyed : 0; string stats = Stats();
            Assert.IsTrue(NetMatchState.Instance.ServerDeclare(Towerfall.Netcode.MatchResult.RedWins, 1));
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsTrue(hud.Cinematic.Active, "playing");
            Assert.IsNotNull(hud.Cinematic.Camera); Assert.IsTrue(hud.Cinematic.Camera.enabled);
            Assert.IsFalse(playerCam.enabled, "the player's camera waits"); Assert.IsFalse(pc.enabled, "no movement during the cinematic");
            yield return Until(() => !hud.Cinematic.Active, 8f, "cinematic over");
            Report($"Cinematic: {hud.Cinematic.EffectsShown} explosion effects; detonations {detonations}->{ex.Detonations}, blocks {destroyed}->{(auth != null ? auth.TotalDestroyed : 0)}, stats '{stats}' -> '{Stats()}'");
            Assert.Greater(hud.Cinematic.EffectsShown, 6, "explosions on the losing tower");
            Assert.AreEqual(detonations, ex.Detonations, "nothing detonated (effects only)");
            if (auth != null) Assert.AreEqual(destroyed, auth.TotalDestroyed, "no block destroyed");
            Assert.AreEqual(stats, Stats(), "no stats changed (kills, deaths, damage, pickups)");
            Assert.AreEqual(Towerfall.Netcode.MatchResult.RedWins, NetMatchState.Instance.Result, "the result is the declared one");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(hud.Results.Visible, "then the results");
            // the results are shown over the ruined tower (its camera stays, turning slowly), not over the knight's own body
            Assert.IsTrue(hud.Cinematic.Holding, "the tower view stays behind the results");
            Assert.IsFalse(playerCam.enabled, "not the first-person view behind the results");
            // leaving the match (the HUD resets the cinematic): the player's camera and controls come back, the camera goes
            hud.Cinematic.Reset();
            yield return null;   // Object.Destroy takes effect at the end of the frame
            Assert.IsTrue(playerCam.enabled, "player camera back"); Assert.IsTrue(pc.enabled, "controller back");
            Assert.IsNull(GameObject.Find("TF_Cinematica_Final"), "cinematic camera removed");
            Assert.IsNull(GameObject.Find("TF_Cinematica_Escombros"), "debris removed");
        }

        // 2026-12-13: LAN (no Relay): create from RED LOCAL, the room shows the IP, the search finds the match, bad input explained
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator Lan_CreateFromTheMenu_RoomShowsIp_SearchFindsIt_BadAddressExplained()
        {
            MuteRealInput();
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            var menu = Object.FindAnyObjectByType<MainMenuController>();
            var lobby = Object.FindAnyObjectByType<MatchLobbyPanel>();
            var lan = Object.FindAnyObjectByType<LanLobbyPanel>();
            Assert.IsNotNull(lan, "RED LOCAL panel");
            menu.Show(MainMenuController.Panel.Play);
            menu.LanButton.onClick.Invoke(); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Lan, menu.Current, "the RED LOCAL card opens the LAN panel");
            lan.IpInput.text = "192.168.1"; lan.ConnectButton.onClick.Invoke();   // (the field only accepts digits, dots and colon)
            yield return Until(() => lan.Status.text.Contains("no es una direccion IP"), 2f, "the panel explains the address");
            StringAssert.Contains("no es una direccion IP", lan.Status.text, "a typed address that is not an IP: plain message, no connection attempt");
            Assert.IsFalse(NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening);
            MatchLobbyPanel.AutoHost = true;
            try
            {
                lan.CreateButton.onClick.Invoke();
                yield return Until(() => menu.Current == MainMenuController.Panel.Lobby, 10f, "LAN host: waiting room");
                var service = lobby.Service;
                Assert.AreEqual(NetSessionService.SessionMode.Lan, service.Mode, "a LAN session");
                Assert.IsFalse(service.HasRelaySession, "no Relay / Multiplayer Services session for a LAN match");
                yield return new WaitForSeconds(0.3f);
                Assert.AreEqual(service.LanAddress, lobby.HostCode.text, "the room shows the host's IP to type");
                StringAssert.Contains("1/8", lobby.HostPlayers.text);
                var searcherGo = new GameObject("LAN searcher (test)");
                var finder = searcherGo.AddComponent<Towerfall.Netcode.LanDiscovery>();
                finder.StartSearch();
                yield return Until(() => finder.Rooms.Count > 0, 6f, "the search finds the LAN match");
                var room = finder.Rooms[0];
                Report($"LAN: host {service.LanAddress}:{service.LanPortInUse}, found '{room.RoomName}' by {room.HostName} at {room.Address}:{room.GamePort}, {room.Players}/{room.MaxPlayers}, asked {finder.Asked}");
                Assert.AreEqual(NetSessionService.LanPort, room.GamePort);
                Assert.AreEqual(1, room.Players); Assert.AreEqual(8, room.MaxPlayers); Assert.IsFalse(room.InMatch);
                Object.Destroy(searcherGo);
                // 2026-12-13: leaving leaves nothing behind (no connection, no LAN announcement, no search, no mode)
                var disc = service.GetComponent<Towerfall.Netcode.LanDiscovery>();
                Assert.IsTrue(disc.Responding, "the host answers LAN searches while the room is open");
                lobby.LobbyBackButton.onClick.Invoke();
                yield return Until(() => menu.Current == MainMenuController.Panel.Play && !NetworkManager.Singleton.IsListening, 10f, "back to the play panel, session closed");
                Assert.IsFalse(disc.Responding, "no LAN announcement after leaving");
                Assert.IsFalse(disc.Searching, "no LAN search outside the LAN panel");
                Assert.AreEqual(NetSessionService.SessionMode.None, service.Mode, "no session mode left");
                Assert.IsFalse(service.HasRelaySession);
                Assert.AreEqual(0, service.Slots.Count, "no slot left");
            }
            finally { MatchLobbyPanel.AutoHost = false; }
        }

        /// <summary>The spawn platform the player stands on (null: none).</summary>
        static Towerfall.Spawners.SpawnPlatform PlatformUnder(PlayerIdentity me)
        {
            foreach (var p in Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>())
                if (Towerfall.Spawners.RespawnService.IsOnPlatform(me.transform.position, p, 0.5f)) return p;
            return null;
        }

        static int Snd(string id) => Towerfall.Audio.Sfx.Played.TryGetValue(id, out int n) ? n : 0;

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator Audio_Weapons_Bomb_Countdown_EndsWithTheBlast_Mine_Sword_Hook_Steps_Quake_LoopsCleanUp_Stress()
        {
            MuteRealInput();
            yield return HostMatch();
            var me = PlayerRegistry.Local; var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var ab = me.GetComponent<NetPlayerAbilities>(); var thrower = me.GetComponent<NetBombThrower>(); var combat = me.GetComponent<NetCombat>();
            var hp = me.GetComponent<NetHealth>(); var pa = me.GetComponent<NetPlayerAudio>();
            Assert.IsNotNull(Towerfall.Audio.SfxBank.Instance, "sound bank in Resources");
            Assert.IsNotNull(pa, "the player has its sound component");
            Vector3 here = me.transform.position, fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            yield return new WaitForSeconds(0.5f);

            // bazooka: shot + flying loop + impact + explosion, once each
            int f0 = Snd("bazooka_fire"), fl0 = Snd("rocket_fly"), ex0 = Snd("exp_rocket"), hit0 = Snd("rocket_hit_block") + Snd("rocket_hit_player");
            combat.BotFireAt(me.transform.position + fwd * 12f + Vector3.up * 1.2f);
            yield return new WaitForSeconds(1.5f);
            Report($"Audio bazooka: fire +{Snd("bazooka_fire") - f0}, fly +{Snd("rocket_fly") - fl0}, hit +{Snd("rocket_hit_block") + Snd("rocket_hit_player") - hit0}, explosion +{Snd("exp_rocket") - ex0}");
            Assert.AreEqual(1, Snd("bazooka_fire") - f0); Assert.AreEqual(1, Snd("rocket_fly") - fl0);
            Assert.AreEqual(1, Snd("exp_rocket") - ex0, "one explosion sound"); Assert.AreEqual(1, Snd("rocket_hit_block") + Snd("rocket_hit_player") - hit0);

            // bomb: throw, arm, the countdown lined up with the REAL time left, explosion
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.5f);
            int th0 = Snd("bomb_throw"), eb0 = Snd("exp_bomb"), cd0 = Snd("bomb_countdown");
            Assert.IsTrue(thrower.TryDrop());
            yield return Until(() => thrower.LastBomb != null && thrower.LastBomb.FuseEnd.Value > 0, 3f, "bomb out");
            var bomb = thrower.LastBomb;
            yield return Until(() => Snd("exp_bomb") > eb0, 6f, "bomb explodes");
            // 2026-12-13: the user's countdown recording, started so that it ENDS with the explosion (real time left)
            float boomAt = Time.time;
            float clip = Towerfall.Audio.Sfx.ClipLength("bomb_countdown");
            float predictedEnd = bomb.CountdownEndsAt;
            Report($"Audio bomb: throw +{Snd("bomb_throw") - th0}, countdown +{Snd("bomb_countdown") - cd0} from {bomb.CountdownOffset:0.00} s of {clip:0.00} s, ends {predictedEnd:0.00} vs explosion {boomAt:0.00}, explosion +{Snd("exp_bomb") - eb0}");
            Assert.AreEqual(1, Snd("bomb_throw") - th0);
            Assert.AreEqual(1, Snd("bomb_countdown") - cd0, "the countdown, once");
            Assert.Greater(bomb.CountdownOffset, 0.5f, "fuse 3 s: the END of the recording (accelerating beeps and final tone)");
            Assert.AreEqual(clip - 0.01f - bomb.CountdownOffset, 3f, 0.25f, "3 s of the recording are played");
            Assert.AreEqual(boomAt, predictedEnd, 0.2f, "the recording ends with the explosion");
            Assert.AreEqual(1, Snd("exp_bomb") - eb0, "one explosion");

            // mine: placed (mechanical + beep), then armed
            int mp0 = Snd("mine_place"), ma0 = Snd("mine_arm");
            Place(me, here + side * 2f, here + fwd); yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(ab.RequestMine());
            yield return new WaitForSeconds(1.6f);
            Report($"Audio mine: place +{Snd("mine_place") - mp0}, arm +{Snd("mine_arm") - ma0}");
            Assert.AreEqual(1, Snd("mine_place") - mp0); Assert.AreEqual(1, Snd("mine_arm") - ma0);
            var dir = NetMatchDirector.Instance;
            for (int i = dir.Entities.Count - 1; i >= 0; i--) if (dir.Entities[i].Kind == WorldEntity.Mine) dir.Entities.RemoveAt(i);
            yield return null; yield return null;

            // sword: out, swing
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            int es0 = Snd("equip_sword"), sw0 = Snd("sword_swing");
            Place(me, here, here + fwd); loadout.SetSwordEquipped(true);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(loadout.TryAttack());
            yield return new WaitForSeconds(0.3f);
            Report($"Audio sword: equip +{Snd("equip_sword") - es0}, swing +{Snd("sword_swing") - sw0}");
            Assert.AreEqual(1, Snd("equip_sword") - es0); Assert.AreEqual(1, Snd("sword_swing") - sw0);
            loadout.SetSwordEquipped(false);
            yield return new WaitForSeconds(1.2f);

            // footsteps: none standing still, some when walking
            int st0 = pa.Steps;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(st0, pa.Steps, "no steps standing still");
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) { pc.AddImpulse(side * 25f * Time.deltaTime); yield return null; }
            yield return new WaitForSeconds(0.5f);
            Report($"Audio steps: {pa.Steps - st0} while walking");
            Assert.Greater(pa.Steps - st0, 1, "steps while walking");

            // hook: fire + attach + rope loop, and the loop stops on death
            Place(me, here, here + fwd); yield return new WaitForSeconds(0.5f);
            int hf0 = Snd("hook_fire"), hr0 = Snd("hook_reel");
            Assert.IsTrue(Physics.Raycast(me.transform.position + fwd * 4f + Vector3.up * 2f, Vector3.down, out var floorHit, 6f), "a floor to hook onto");
            Assert.IsTrue(ab.StartHookAt(floorHit.point));
            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(1, Snd("hook_fire") - hf0); Assert.AreEqual(1, Snd("hook_reel") - hr0);
            Assert.IsTrue(pa.AnyLoop, "the rope sounds");
            hp.ServerApplyDamage(10000f, "prueba");
            yield return new WaitForSeconds(0.4f);
            Report($"Audio hook: fire +{Snd("hook_fire") - hf0}, reel +{Snd("hook_reel") - hr0}, loop after death {pa.AnyLoop}");
            Assert.IsFalse(pa.AnyLoop, "no rope sound after dying");
            int stDead = pa.Steps;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(stDead, pa.Steps, "no steps while dead");
            yield return Until(() => !hp.Dead.Value, 15f, "respawned");
            yield return new WaitForSeconds(0.5f);

            // earthquake: a rumble that lasts the event and ends with it
            int q0 = Snd("quake_rumble"), c0 = Snd("quake_crack"), loops0 = Towerfall.Audio.Sfx.ActiveLoops;
            dir.Announce(MatchEvent.Earthquake);
            yield return Until(() => dir.EventRunning, 8f, "quake running");
            yield return new WaitForSeconds(2f);
            int loopsDuring = Towerfall.Audio.Sfx.ActiveLoops;
            yield return Until(() => !dir.EventRunning, 10f, "quake over");
            yield return new WaitForSeconds(2.2f);
            Report($"Audio quake: rumble +{Snd("quake_rumble") - q0}, cracks +{Snd("quake_crack") - c0}, loops {loops0} -> {loopsDuring} -> {Towerfall.Audio.Sfx.ActiveLoops}");
            Assert.AreEqual(1, Snd("quake_rumble") - q0); Assert.Greater(Snd("quake_crack") - c0, 2);
            Assert.AreEqual(loops0 + 1, loopsDuring, "the rumble during the quake");
            Assert.AreEqual(loops0, Towerfall.Audio.Sfx.ActiveLoops, "and gone after it");

            // stress: 40 explosions in one frame: bounded voices, no error
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            int skipped0 = Towerfall.Audio.Sfx.Skipped, exAll0 = Snd("exp_rocket") + Snd("exp_bomb") + Snd("exp_mine") + Snd("exp_meteor");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var kinds = new[] { Towerfall.Combat.PushKind.Rocket, Towerfall.Combat.PushKind.Bomb, Towerfall.Combat.PushKind.Mine, Towerfall.Combat.PushKind.Meteor };
            for (int i = 0; i < 40; i++) ex.Detonate(me.transform.position + fwd * 30f + side * Random.Range(-8f, 8f) + Vector3.up * 10f, 1f, null, 3f, 0f, kinds[i % 4]);
            double ms = sw.Elapsed.TotalMilliseconds;
            yield return null;
            int played = Snd("exp_rocket") + Snd("exp_bomb") + Snd("exp_mine") + Snd("exp_meteor") - exAll0;
            Report($"Audio stress: 40 explosions in {ms:0.0} ms, explosion sounds started {played}, skipped +{Towerfall.Audio.Sfx.Skipped - skipped0}, voices now {Towerfall.Audio.Sfx.ActiveVoices}, duplicates {Towerfall.Audio.Sfx.Duplicates}");
            Assert.LessOrEqual(Towerfall.Audio.Sfx.ActiveVoices, 40, "the pool never grows");
            Assert.LessOrEqual(played, 16, "bounded by the voice limits");
            Assert.AreEqual(0, Towerfall.Audio.Sfx.Duplicates, "nothing played twice");
            // HUD sounds still there
            Assert.IsNotNull(HudSkin.Instance.RewardCommon);
        }

        // ------------------------------------------------------------------ death presentation

        static int VisibleRenderers(PlayerIdentity p) => p.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled);
        static bool ColliderOn(PlayerIdentity p) => p.GetComponent<CharacterController>().enabled;

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Death_HidesBodyAndCollider_UntilRespawn_SwordExplosionAndFall()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var myHealth = me.GetComponent<NetHealth>();
            var loadout = me.GetComponentInChildren<Towerfall.Combat.IMeleeLoadout>(true);
            var mySword = me.GetComponent<NetSword>();
            loadout.SetSwordEquipped(true);
            yield return new WaitForSeconds(0.8f);
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            var eh = enemy.GetComponent<NetHealth>();
            yield return new WaitForSeconds(0.5f);
            int enemyVisible0 = VisibleRenderers(enemy), myVisible0 = VisibleRenderers(me);
            Assert.Greater(enemyVisible0, 0); Assert.Greater(myVisible0, 0);
            Assert.IsTrue(ColliderOn(enemy) && ColliderOn(me));

            // 1. Death by sword: three attacks; the body disappears at once, the collider too.
            Vector3 here = me.transform.position;
            for (int i = 0; i < 3 && !eh.Dead.Value; i++)
            {
                Place(enemy, here + me.transform.forward * 1.0f, here);
                yield return new WaitForSeconds(0.1f);
                Assert.IsTrue(loadout.TryAttack(), $"attack {i + 1}");
                for (float t = 0f; t < 1.45f && !eh.Dead.Value; t += Time.deltaTime) yield return null;   // stop at the death
            }
            Assert.IsTrue(eh.Dead.Value, "killed by the sword");
            yield return null;
            // 2026-12-05: the body first falls (NetHealth.DeathFallTime, visible, collider already off), then disappears
            Assert.IsFalse(ColliderOn(enemy), "the falling body does not block");
            Assert.Greater(VisibleRenderers(enemy), 0, "the body is still seen falling");
            yield return new WaitForSeconds(NetHealth.DeathFallTime + 0.1f);
            Report($"Death by sword: dead {eh.Dead.Value}, hidden {eh.BodyHidden}, visible renderers {enemyVisible0} -> {VisibleRenderers(enemy)}, collider {ColliderOn(enemy)}");
            Assert.IsTrue(eh.BodyHidden);
            Assert.AreEqual(0, VisibleRenderers(enemy), "the whole body is hidden");
            Assert.IsFalse(ColliderOn(enemy), "the dead body does not block");
            // a dead player is not a target: one more attack (as soon as the cooldown allows) does nothing
            int hits = eh.HitsTaken.Value;
            while (!loadout.TryAttack()) yield return null;
            yield return new WaitForSeconds(0.85f);                   // past both impact windows
            Assert.AreEqual(hits, eh.HitsTaken.Value, "no damage to a dead player");
            if (eh.Dead.Value) Assert.AreEqual(0, VisibleRenderers(enemy), "still hidden while waiting for the respawn");
            // respawn: body and collider back, the same renderers, full health
            yield return Until(() => !eh.Dead.Value, 10f, "enemy respawned");
            yield return null;
            Report($"Respawn: hidden {eh.BodyHidden}, visible renderers {VisibleRenderers(enemy)} (before death {enemyVisible0}), collider {ColliderOn(enemy)}, hp {eh.Health.Value:0}");
            Assert.IsFalse(eh.BodyHidden);
            Assert.AreEqual(enemyVisible0, VisibleRenderers(enemy), "exactly the same renderers back (no duplicate, none missing)");
            Assert.IsTrue(ColliderOn(enemy));
            Assert.AreEqual(eh.MaxHealth, eh.Health.Value);

            // 2. Death by explosion (no shooter): hidden, then restored.
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            ex.Detonate(enemy.transform.position + Vector3.up * 0.9f);
            yield return null; yield return null;
            Assert.IsTrue(eh.Dead.Value, "killed by the explosion");
            yield return new WaitForSeconds(NetHealth.DeathFallTime + 0.1f);   // after the fall
            Assert.AreEqual(0, VisibleRenderers(enemy));
            Assert.IsFalse(ColliderOn(enemy));
            yield return Until(() => !eh.Dead.Value, 10f, "enemy respawned after the explosion");
            yield return null;
            Assert.AreEqual(enemyVisible0, VisibleRenderers(enemy));
            Assert.IsTrue(ColliderOn(enemy));
            Report($"Death by explosion: hidden then restored, visible {VisibleRenderers(enemy)}");

            // 3. My own death (fall): my body hides, my camera stays; after the respawn I move and attack again.
            var cam = me.GetComponentInChildren<Camera>(true);
            int granted = myHealth.RespawnsGranted;
            var cc = me.GetComponent<CharacterController>();
            cc.enabled = false; me.transform.position = new Vector3(here.x, -60f, here.z); cc.enabled = true;
            yield return Until(() => myHealth.Dead.Value, 10f, "my death by fall");
            yield return new WaitForSeconds(NetHealth.DeathFallTime + 0.1f);   // after the fall
            Report($"My death: hidden {myHealth.BodyHidden}, visible {VisibleRenderers(me)}, collider {ColliderOn(me)}, camera active {cam != null && cam.isActiveAndEnabled}");
            Assert.AreEqual(0, VisibleRenderers(me));
            Assert.IsTrue(cam != null && cam.isActiveAndEnabled, "the camera is not hidden");
            Assert.IsFalse(loadout.TryAttack(), "no attack while dead");
            yield return Until(() => !myHealth.Dead.Value && myHealth.RespawnsGranted > granted, 15f, "I respawned");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(myVisible0, VisibleRenderers(me), "my body is back, same renderers");
            Assert.IsTrue(ColliderOn(me));
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            Assert.AreEqual(Towerfall.Player.PrototypePlayerController.LifeState.Active, pc.State, "I can move again");
            Vector3 after = me.transform.position;
            Place(enemy, after + me.transform.forward * 1.0f, after);
            yield return new WaitForSeconds(0.2f);
            float hp = eh.Health.Value;
            Assert.IsTrue(loadout.TryAttack(), "attack after respawning");
            yield return new WaitForSeconds(1.45f);
            Assert.AreEqual(hp - mySword.Damage, eh.Health.Value, 0.01f, "the sword still damages after respawning");
            Report($"After my respawn: visible {VisibleRenderers(me)}, state {pc.State}, sword hit {hp:0} -> {eh.Health.Value:0}");
        }

        // ------------------------------------------------------------------ bomb

        /// <summary>Follows one bomb until it explodes: physics samples and the time of the explosion.</summary>
        sealed class BombWatch
        {
            public float explodedAfter = -1f, travelled, maxAngular, minY = float.MaxValue, lastY; public int bounces;
        }

        static IEnumerator Watch(NetBomb bomb, BombWatch w, System.Action<float> each = null)
        {
            var rb = bomb.Body; Vector3 start = rb.position; float t0 = bomb.DroppedAt; float prevVy = 0f;
            while (bomb != null && !bomb.Exploded && Time.time - t0 < 5f)
            {
                float vy = rb.linearVelocity.y;
                if (prevVy < -0.5f && vy > 0.2f) w.bounces++;
                prevVy = vy;
                w.maxAngular = Mathf.Max(w.maxAngular, rb.angularVelocity.magnitude);
                w.minY = Mathf.Min(w.minY, rb.position.y);
                w.lastY = rb.position.y;
                w.travelled = Mathf.Max(w.travelled, new Vector2(rb.position.x - start.x, rb.position.z - start.z).magnitude);
                each?.Invoke(Time.time - t0);
                yield return new WaitForFixedUpdate();
            }
            if (bomb != null && bomb.Exploded) w.explodedAfter = Time.time - t0;
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Bomb_Drops_Rolls_ExplodesOnceAfter3s_SparesOwnStructure_DestroysEnemy_AfterRespawnToo()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var thrower = me.GetComponent<NetBombThrower>();
            Assert.IsNotNull(thrower, "NetBombThrower on the network player");
            Assert.IsNotNull(thrower.BombPrefab, "bomb prefab assigned");
            // 2026-12-13: the first appearance is now on a random platform (any floor); this scenario is measured on the
            // floor-1 slab (top 0.5), so the player is put on red's ground slot point first, as it used to start there
            var slot0 = NetGameFlow.SlotSpawns[0];
            Place(me, slot0.feet, slot0.feet + Quaternion.Euler(0f, slot0.yaw, 0f) * Vector3.forward);
            yield return new WaitForSeconds(0.5f);
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var sync = NetDestructionSync.Instance;
            ex.Exploded += e => Report($"explosion: at {e.Center:F1}, radius {e.Radius:0.0}, push {e.Push}, by {(e.Instigator != null ? e.Instigator.name : "nobody")}, t {Time.time:0.00}");

            // 1. In its own (red) tower: drop, physics, no explosion on contact, ONE explosion at 3 s, red structure spared.
            int bombs0 = NetBomb.HostDetonations, det0 = ex.Detonations, prot0 = auth.ProtectedHits, batches0 = sync.BatchesSent;
            int red0 = IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland);
            int released0 = thrower.Released;
            Assert.IsTrue(thrower.TryDrop());
            // 2026-12-05: the throw animation starts now; the bomb leaves the hand at its release (ReleaseDelay)
            Assert.IsNull(thrower.LastBomb, "no bomb before the hand releases it");
            float asked = Time.time;
            yield return Until(() => thrower.Released > released0, 3f, "bomb released by the hand");
            float releasedAfter = Time.time - asked;
            yield return null;
            var bomb = thrower.LastBomb;
            Assert.IsNotNull(bomb, "bomb created");
            Assert.AreEqual(NetBombThrower.ReleaseDelay, releasedAfter, 0.12f, "released at the animation's release moment");
            Assert.IsFalse(bomb.Body.isKinematic, "the host simulates it");
            float v0 = bomb.Body.linearVelocity.magnitude;
            Report($"Bomb throw: released after {releasedAfter:0.00} s, v0 {bomb.Body.linearVelocity}");
            Assert.That(v0, Is.InRange(4f, 9f), "a hand throw: visible but not a shot");
            Assert.Greater(bomb.Body.linearVelocity.y, 0.5f, "thrown upward a little (arc)");
            int rejected0 = thrower.Rejected;
            thrower.TryDrop();
            Assert.AreEqual(rejected0 + 1, thrower.Rejected, "cooldown: no second bomb at once");
            var w = new BombWatch(); bool touched = false;
            yield return Watch(bomb, w, t =>
            {
                if (!touched && t > 1.6f)
                {   // the player walks into it: it must not explode
                    touched = true;
                    var p = bomb.Body.position; var f = me.transform.forward; f.y = 0f; f.Normalize();
                    Place(me, new Vector3(p.x, me.transform.position.y, p.z) - f * 0.62f, p);
                }
            });
            yield return new WaitForSeconds(1f);
            int red1 = IntactIn(auth, Towerfall.Destruction.StructureRegion.RedIsland);
            Report($"Bomb own tower: v0 {v0:0.0} m/s, travelled {w.travelled:0.00} m, bounces {w.bounces}, max angular {w.maxAngular:0.0} rad/s, min y {w.minY:0.00}, last y {w.lastY:0.00}; exploded after {w.explodedAfter:0.00} s; bomb explosions +{NetBomb.HostDetonations - bombs0}, all explosions +{ex.Detonations - det0}; red intact {red0} -> {red1}, spared +{auth.ProtectedHits - prot0}, batches +{sync.BatchesSent - batches0}; bomb gone {bomb == null}");
            Assert.AreEqual(3f, w.explodedAfter, 0.1f, "explodes when the 3 s fuse ends (not on contact)");
            Assert.Greater(w.travelled, 0.3f, "it moves");
            Assert.GreaterOrEqual(w.bounces, 1, "it bounces");
            Assert.Greater(w.maxAngular, 1f, "it rolls");
            Assert.Greater(w.minY, 0.3f, "never through the floor (floor top 0.5)");
            Assert.Less(w.lastY, 1.2f, "lying on the floor, not floating");
            Assert.AreEqual(1, NetBomb.HostDetonations - bombs0, "one explosion");
            Assert.AreEqual(1, ex.Detonations - det0, "one explosion in the explosion system");
            Assert.IsTrue(bomb == null, "despawned after exploding");
            Assert.AreEqual(red0, red1, "own (red) structure spared");
            Assert.Greater(auth.ProtectedHits, prot0, "the blast reached red blocks");

            // 2. Inside the blue tower: an explosion nearby pushes the bomb; then it destroys blue blocks (synchronised).
            Teleport(me, NetGameFlow.SlotSpawns[1].feet);
            yield return new WaitForSeconds(thrower.Cooldown);
            int blue0 = IntactIn(auth, Towerfall.Destruction.StructureRegion.BlueIsland); bombs0 = NetBomb.HostDetonations; batches0 = sync.BatchesSent;
            released0 = thrower.Released;
            Assert.IsTrue(thrower.TryDrop());
            yield return Until(() => thrower.Released > released0, 3f, "second bomb released");
            yield return null;
            bomb = thrower.LastBomb;
            var w2 = new BombWatch(); bool pushed = false; float speedBefore = 0f, speedAfter = 0f;
            yield return Watch(bomb, w2, t =>
            {
                if (!pushed && t > 1.8f)
                {
                    pushed = true; speedBefore = bomb.Body.linearVelocity.magnitude;
                    ex.Detonate(bomb.Body.position + Vector3.right * 2.2f + Vector3.up * 0.3f);   // another explosion 2 m away
                }
                else if (pushed && speedAfter == 0f) speedAfter = bomb.Body.linearVelocity.magnitude;
            });
            yield return Until(() => sync.BatchesSent > batches0, 5f, "destruction recorded");
            yield return new WaitForSeconds(1f);
            int blue1 = IntactIn(auth, Towerfall.Destruction.StructureRegion.BlueIsland);
            Report($"Bomb enemy tower: pushed speed {speedBefore:0.0} -> {speedAfter:0.0} m/s; exploded after {w2.explodedAfter:0.00} s; bomb explosions +{NetBomb.HostDetonations - bombs0}; blue intact {blue0} -> {blue1}; batches +{sync.BatchesSent - batches0}");
            Assert.Greater(speedAfter, speedBefore + 0.5f, "another explosion pushes it");
            Assert.AreEqual(3f, w2.explodedAfter, 0.1f, "still its own fuse");
            Assert.AreEqual(1, NetBomb.HostDetonations - bombs0, "one explosion");
            Assert.Less(blue1, blue0, "enemy structure destroyed");

            // 3. After my death and respawn the bomb still works.
            var myHealth = me.GetComponent<NetHealth>();
            int granted = myHealth.RespawnsGranted;
            Teleport(me, new Vector3(me.transform.position.x, -60f, me.transform.position.z));
            yield return Until(() => myHealth.Dead.Value, 10f, "death by fall");
            Assert.IsFalse(thrower.TryDrop(), "no bomb while dead");
            yield return Until(() => !myHealth.Dead.Value && myHealth.RespawnsGranted > granted, 15f, "respawned");
            yield return new WaitForSeconds(0.5f);
            bombs0 = NetBomb.HostDetonations;
            released0 = thrower.Released;
            Assert.IsTrue(thrower.TryDrop(), "bomb after respawning");
            yield return Until(() => thrower.Released > released0, 3f, "bomb after respawn released");
            yield return null;
            var w3 = new BombWatch();
            yield return Watch(thrower.LastBomb, w3);
            Report($"Bomb after respawn: exploded after {w3.explodedAfter:0.00} s, explosions +{NetBomb.HostDetonations - bombs0}");
            Assert.AreEqual(1, NetBomb.HostDetonations - bombs0);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Bomb_Damage_EnemyDies_DropperAndMateUnhurtButPushed_RocketsUnchanged()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var thrower = me.GetComponent<NetBombThrower>();
            var myHealth = me.GetComponent<NetHealth>();
            PlayerIdentity enemy = null, mate = null;
            yield return SpawnTarget(1, id => enemy = id);
            yield return SpawnTarget(2, id => mate = id);
            Assert.AreEqual(Towerfall.Gameplay.Team.Blue, enemy.Team);
            Assert.AreEqual(Towerfall.Gameplay.Team.Red, mate.Team);
            var eh = enemy.GetComponent<NetHealth>(); var mh = mate.GetComponent<NetHealth>();
            yield return new WaitForSeconds(0.5f);

            int spared0 = NetBomb.SparedPlayers, lethal0 = NetBomb.LethalHits, bombs0 = NetBomb.HostDetonations, deaths0 = eh.Deaths.Value;
            int released0 = thrower.Released;
            Assert.IsTrue(thrower.TryDrop());
            yield return Until(() => thrower.Released > released0, 3f, "bomb released by the hand");
            yield return null;
            var bomb = thrower.LastBomb;
            yield return new WaitForSeconds(2.2f);                       // it has landed and rolled
            Vector3 b = bomb.Body.position; float floorY = me.transform.position.y;
            // the dropper 1.5 m away, a team-mate 1.5 m away, an enemy 3.8 m away (near the 4.5 m edge: the damage by
            // distance would be ~15, the bomb must still kill it)
            Place(me, new Vector3(b.x - 1.5f, floorY, b.z), b);
            Place(mate, new Vector3(b.x, floorY, b.z + 1.5f), b);
            Place(enemy, new Vector3(b.x + 3.8f, floorY, b.z), b);
            yield return null;
            Vector3 myPos0 = me.transform.position;
            float myHp0 = myHealth.Health.Value, mateHp0 = mh.Health.Value; int myHits0 = myHealth.HitsTaken.Value, mateHits0 = mh.HitsTaken.Value;
            yield return Until(() => bomb == null || bomb.Exploded, 3f, "bomb exploded");
            yield return new WaitForSeconds(0.4f);
            float pushed = Vector3.Distance(new Vector3(me.transform.position.x, 0f, me.transform.position.z), new Vector3(myPos0.x, 0f, myPos0.z));
            Report($"Bomb damage: dropper hp {myHp0:0} -> {myHealth.Health.Value:0} (hits +{myHealth.HitsTaken.Value - myHits0}, pushed {pushed:0.00} m, dead {myHealth.Dead.Value}); mate hp {mateHp0:0} -> {mh.Health.Value:0} (hits +{mh.HitsTaken.Value - mateHits0}); enemy dead {eh.Dead.Value} (deaths +{eh.Deaths.Value - deaths0}); spared +{NetBomb.SparedPlayers - spared0}, lethal +{NetBomb.LethalHits - lethal0}, bomb explosions +{NetBomb.HostDetonations - bombs0}");
            Assert.AreEqual(1, NetBomb.HostDetonations - bombs0, "one explosion");
            Assert.IsFalse(myHealth.Dead.Value, "the dropper does not die");
            Assert.AreEqual(myHp0, myHealth.Health.Value, "the dropper takes no damage");
            Assert.AreEqual(myHits0, myHealth.HitsTaken.Value);
            Assert.Greater(pushed, 0.2f, "the dropper is pushed by the blast");
            Assert.AreEqual(mateHp0, mh.Health.Value, "a team-mate takes no damage");
            Assert.AreEqual(mateHits0, mh.HitsTaken.Value);
            Assert.IsTrue(eh.Dead.Value, "the enemy inside the blast dies (lethal)");
            Assert.AreEqual(deaths0 + 1, eh.Deaths.Value);
            Assert.AreEqual(2, NetBomb.SparedPlayers - spared0, "dropper + team-mate spared");
            Assert.AreEqual(1, NetBomb.LethalHits - lethal0);
            Assert.IsNull(NetHealth.ExplosionDamageOverride, "the bomb rule only lasts its own detonation");

            // Rockets / other explosions keep their usual damage by distance, team-mates included.
            yield return new WaitForSeconds(0.5f);
            float mateHp1 = mh.Health.Value;
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            ex.Detonate(mate.transform.position + Vector3.up * 0.9f + Vector3.right * 2f, 1f, me.transform);   // caused by me (red)
            yield return null;
            Report($"Rocket-like explosion next to the team-mate: hp {mateHp1:0} -> {mh.Health.Value:0}");
            Assert.Less(mh.Health.Value, mateHp1, "other explosions: damage by distance as before");
            Assert.Greater(mh.Health.Value, 0f, "not lethal");
        }

        // ------------------------------------------------------------------ ability roulette (2026-12-09: replaces the domination point)

        static void Kill(PlayerIdentity p) => p.GetComponent<NetHealth>().ServerApplyDamage(10000f, "prueba");

        static bool Effect(PlayerIdentity me, Powerup p)
        {
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            return p switch
            {
                Powerup.FastBazooka => me.GetComponentInChildren<Towerfall.Weapons.Bazooka>(true).CooldownMultiplier < 1f,
                Powerup.FastBombs => me.GetComponent<NetBombThrower>().CooldownMultiplier < 1f,
                Powerup.Shield => me.GetComponent<NetHealth>().DamageMultiplier < 1f,
                Powerup.Speed => pc.SpeedMultiplier > 1f,
                Powerup.SuperJump => pc.JumpMultiplier > 1f,
                Powerup.BigBlast => Towerfall.Combat.ExplosionSystem.RadiusMultiplier(me.transform) > 1f,
                Powerup.MegaBomb => me.GetComponent<NetPowerups>().IsActive(Powerup.MegaBomb),
                Powerup.SwordUltimate => me.GetComponent<NetPlayerAbilities>().SlamFactor > 1f,
                Powerup.BazookaBombs => me.GetComponent<NetPowerups>().IsActive(Powerup.BazookaBombs),
                Powerup.BombTrail => me.GetComponent<NetPowerups>().IsActive(Powerup.BombTrail),
                Powerup.InfiniteMines => me.GetComponent<NetPlayerAbilities>().InfiniteMines,
                Powerup.Drunk => pc.DrunkAmount > 0f,
                Powerup.Inverted => pc.InvertMove,
                Powerup.MegaJump => pc.JumpMultiplier >= 4f,
                _ => false,
            };
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Roulette_NoFlag_WheelOnTheBridge_ThreeRounds_OwnAbilityPerPlayer_ExactLength_RespawnGetsTheRest_NoExtraRound()
        {
            // a short calendar for one Editor process: roulettes at 9, 22 and 33 s, spin 1 s, ability 8 s
            NetAbilityRoulette.TestTimes = new[] { 9f, 22f, 33f }; NetAbilityRoulette.TestSpin = 1f; NetAbilityRoulette.TestAbility = 8f;
            float diagReal = Time.realtimeSinceStartup; int diagFrames = Time.frameCount; float diagGame = Time.time;
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var pw = me.GetComponent<NetPowerups>(); var health = me.GetComponent<NetHealth>();
            PlayerIdentity other = null;
            yield return SpawnTarget(1, id => other = id);
            var opw = other.GetComponent<NetPowerups>();
            var rl = NetAbilityRoulette.Instance;
            // diagnostics (2026-12-13): how long the set-up took in real time, game time and frames, against the match clock
            Report($"Roulette set-up: real {Time.realtimeSinceStartup - diagReal:0.0} s, game {Time.time - diagGame:0.0} s, frames {Time.frameCount - diagFrames}, "
                   + $"match clock {(NetworkManager.Singleton.ServerTime.Time - rl.MatchStart.Value):0.0} s, round {rl.Round.Value}, fps now {1f / Mathf.Max(1e-4f, Time.unscaledDeltaTime):0}");
            Assert.IsNotNull(rl, "roulette in the match");
            // the flag is gone, the wheel stands on the bridge where it was, render only
            Assert.IsFalse(Object.FindObjectsByType<Transform>().Any(t => t.name.Contains("DominationPoint")), "no flag");
            Assert.IsNotNull(rl.View, "wheel placed");
            Assert.AreEqual(NetAbilityRoulette.BridgeRootName, rl.View.transform.parent.name, "child of the bridge");
            Assert.AreEqual(0, rl.View.GetComponentsInChildren<Collider>(true).Length, "no collider: never blocks players or shots");
            Assert.AreEqual(0, rl.View.GetComponentsInChildren<Rigidbody>(true).Length);
            Assert.AreEqual(600f, NetMatchDirector.Instance.MatchLength, "10-minute match");
            Assert.Greater(NetMatchDirector.Instance.TimeLeft, 540f, "the main timer runs");
            Assert.AreEqual(0, rl.Round.Value);
            StringAssert.Contains("PRIMERA RULETA", NetMatchHud.RouletteLine(rl));

            for (int round = 1; round <= 3; round++)
            {
                yield return Until(() => rl.Round.Value == round, 20f, $"roulette {round}");
                Assert.AreEqual(RouletteRules.Phase.Spinning, rl.Phase, "spinning");
                Assert.AreEqual(rl.MatchStart.Value + NetAbilityRoulette.TestTimes[round - 1], rl.SpinStart.Value, 1e-3, "spins at its calendar time");
                var p = rl.Current;
                yield return Until(() => rl.TryRoll(other.GetComponent<NetworkObject>().NetworkObjectId, out _), 2f, "the other player has its own roll");
                var op = rl.ResultFor(other.GetComponent<NetworkObject>().NetworkObjectId);
                Assert.AreEqual(p, rl.ResultFor(me.GetComponent<NetworkObject>().NetworkObjectId), "Current = my own roll");
                Assert.AreEqual(2, rl.Rolls.Count, "one roll per player");
                float r0 = rl.Rotation;
                yield return new WaitForSeconds(0.3f);
                Assert.Greater(rl.Rotation, r0, "the wheel turns");
                yield return Until(() => rl.Phase == RouletteRules.Phase.Active, 3f, "ability active");
                Assert.AreEqual(p, RouletteRules.UnderPointer(rl.Rotation), "the wheel stopped on the result");
                // 2026-12-14: the host hands the abilities out in its 0.1 s check, not in the very frame the wheel stops: wait for
                // it (at most 0.5 s) instead of 2 frames (a 50 fps Editor sometimes checked before the host's next 0.1 s step)
                yield return WaitGranted(pw, p);
                if (PowerupCatalog.IsTimed(p))
                {
                    Assert.IsTrue(pw.IsActive(p), $"{p}: I have my ability");
                    if (PowerupCatalog.IsTimed(op)) Assert.IsTrue(opw.IsActive(op), $"{op}: the other has its own ability");
                    if (op != p) Assert.IsFalse(opw.IsActive(p), "the other does not get MY ability");
                    Assert.AreEqual(rl.AbilityEnd(p), pw.EndOf(p), 1e-3, "ends with its time (here the minute is 8 s; 5 s abilities stay 5 s)");
                    Assert.AreEqual(NetAbilityRoulette.LengthOf(p), pw.Remaining(p) + (float)(NetworkManager.Singleton.ServerTime.Time - rl.ActiveStart), 0.15f, "exact length");
                    Assert.IsTrue(Effect(me, p), $"{p}: its effect is on");
                    StringAssert.Contains(PowerupCatalog.Name(p).ToUpperInvariant(), NetMatchHud.RouletteLine(rl));
                    if (round == 1)
                    {
                        // 2026-12-12: dying LOSES the ability until the next roulette (no regrant after respawning)
                        yield return FallAndRespawn(me, health);
                        if (rl.Phase == RouletteRules.Phase.Active && NetworkManager.Singleton.ServerTime.Time < rl.AbilityEnd(p) - 0.6)
                        {
                            yield return new WaitForSeconds(1.5f);
                            Assert.IsFalse(pw.IsActive(p), "lost by dying: not given back after respawning");
                            if (rl.Phase == RouletteRules.Phase.Active) StringAssert.Contains("PERDIDA", NetMatchHud.RouletteLine(rl));
                        }
                    }
                    yield return Until(() => rl.Phase != RouletteRules.Phase.Active, 12f, "minute over");
                    yield return null; yield return null;
                    Assert.IsFalse(pw.IsActive(p) || opw.IsActive(op), $"{p}/{op}: removed for everybody");
                    if (p == Powerup.Drunk) yield return new WaitForSeconds(1.5f);   // the dizziness wears off gradually (by design)
                    Assert.IsFalse(Effect(me, p), $"{p}: its effect is off");
                }
                else
                {
                    Assert.AreEqual(health.MaxHealth, health.Health.Value, 0.01f, "Recuperacion: full health");
                    yield return Until(() => rl.Phase != RouletteRules.Phase.Active, 12f, "minute over");
                }
                Report($"Roulette {round}: me {PowerupCatalog.Name(p)}, other {PowerupCatalog.Name(op)}, spin {rl.SpinStart.Value - rl.MatchStart.Value:0.0} s, active {rl.ActiveStart - rl.MatchStart.Value:0.0}-{rl.ActiveEnd - rl.MatchStart.Value:0.0}, grants {rl.GrantsGiven}, phase now {rl.Phase}, HUD '{NetMatchHud.RouletteLine(rl)}'");
            }
            Assert.AreEqual(RouletteRules.Phase.Finished, rl.Phase);
            yield return new WaitForSeconds(4f);
            Assert.AreEqual(3, rl.Round.Value, "no extra roulette");
            Assert.AreEqual(3, rl.Selections, "exactly one draw per roulette");
            Assert.AreEqual(3, rl.Seen.Count);
            StringAssert.Contains("SIN MÁS RULETAS", NetMatchHud.RouletteLine(rl));
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Roulette_MatchEnds_DuringTheAbility_RemovedForEveryone_PendingRoulettesCancelled()
        {
            NetAbilityRoulette.TestTimes = new[] { 8f, 30f }; NetAbilityRoulette.TestSpin = 1f; NetAbilityRoulette.TestAbility = 60f;
            yield return HostMatch();
            var me = PlayerRegistry.Local; var pw = me.GetComponent<NetPowerups>();
            var rl = NetAbilityRoulette.Instance;
            yield return Until(() => rl.Phase == RouletteRules.Phase.Active, 25f, "ability active");
            var p = rl.Current;
            yield return WaitGranted(pw, p);   // the host's 0.1 s check (see the three-rounds test)
            if (PowerupCatalog.IsTimed(p)) Assert.IsTrue(pw.IsActive(p));
            NetMatchState.Instance.ServerDeclare(MatchResult.RedWins, 0);
            yield return Until(() => rl.Cancelled.Value, 3f, "cancelled at the end");
            yield return null; yield return null;
            Assert.IsFalse(pw.IsActive(p), "the ability ends with the match");
            Assert.AreEqual(RouletteRules.Phase.Finished, rl.Phase);
            Assert.AreEqual(-1f, rl.NextIn, "no roulette left");
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(1, rl.Round.Value, "the pending roulette never starts");
            Assert.AreEqual(1, rl.Selections);
            Report($"Match over during {PowerupCatalog.Name(p)}: cancelled {rl.Cancelled.Value}, removed {rl.ClearedAtEnd}, rounds {rl.Round.Value}");
        }

        // ------------------------------------------------------------------ bombs: structure radius x3 (2026-12-09)

        static (int hits, float farthest, int[] rings, int destroyed, double ms) Blast(Towerfall.Destruction.DestructionAuthority auth, Towerfall.Combat.ExplosionSystem ex,
                                                                                   Vector3 at, float scale, byte region, out float structureRadius, out float playerRadius)
        {
            int before = Enumerable.Range(0, auth.Scan.Pieces.Length).Count(i => auth.Scan.Pieces[i].Region == region && auth.Graph.IsIntact(i));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ex.Detonate(at, 1f, null, 4.5f, 160f, Towerfall.Combat.PushKind.Bomb, scale);
            double ms = sw.Elapsed.TotalMilliseconds;
            structureRadius = ex.LastStructureRadius; playerRadius = ex.LastRadius;
            var rings = new int[3]; float far = 0f;
            foreach (int n in auth.LastDamagedNodes)
            {
                float d = auth.Scan.Pieces[n].Colliders.Min(c => Vector3.Distance(at, c.ClosestPoint(at)));
                far = Mathf.Max(far, d);
                rings[Mathf.Min(2, (int)(d / 4.5f))]++;
            }
            return (auth.LastDamagedNodes.Count, far, rings, before, ms);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Bomb_StructureRadiusX3_OnlyBlocks_PlayersAndOtherExplosionsUnchanged()
        {
            yield return HostMatch();
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var radii = new System.Collections.Generic.List<float>();
            ex.Exploded += e => { radii.Add(e.Radius); Report($"explosion: at {e.Center:F1}, radius {e.Radius:0.0}, push {e.Push}, by {(e.Instigator != null ? e.Instigator.name : "nobody")}, t {Time.time:0.00}"); };
            // the same spot of the two twin towers: inside, floor ~12 m (blue = red turned 180 degrees about z -73)
            Vector3 PieceNear(byte region, Vector3 p) => auth.Scan.Pieces.Where(x => x.Region == region && !x.Anchor).OrderBy(x => (x.Bounds.center - p).sqrMagnitude).First().Bounds.center;
            Vector3 red = PieceNear(Towerfall.Destruction.StructureRegion.RedIsland, new Vector3(0f, 12f, -15f));
            Vector3 blue = new Vector3(-red.x, red.y, -146f - red.z);
            int redIntact0 = Enumerable.Range(0, auth.Scan.Pieces.Length).Count(i => auth.Scan.Pieces[i].Region == 0 && auth.Graph.IsIntact(i));
            int blueIntact0 = Enumerable.Range(0, auth.Scan.Pieces.Length).Count(i => auth.Scan.Pieces[i].Region == 1 && auth.Graph.IsIntact(i));

            var old = Blast(auth, ex, red, 1f, 0, out float oldStruct, out float oldPlayers);       // the bomb as it was
            int oldOverlap = auth.LastOverlapCount;
            yield return new WaitForSeconds(1.5f);
            int redLost = redIntact0 - Enumerable.Range(0, auth.Scan.Pieces.Length).Count(i => auth.Scan.Pieces[i].Region == 0 && auth.Graph.IsIntact(i));
            double oldResolve = auth.LastResolveMs;
            var neu = Blast(auth, ex, blue, NetBomb.StructureRadiusFactor, 1, out float newStruct, out float newPlayers);   // x3
            int newOverlap = auth.LastOverlapCount;
            yield return new WaitForSeconds(1.5f);
            int blueLost = blueIntact0 - Enumerable.Range(0, auth.Scan.Pieces.Length).Count(i => auth.Scan.Pieces[i].Region == 1 && auth.Graph.IsIntact(i));
            Report($"Bomb blocks, same spot of each tower ({red:F1} / {blue:F1}): BEFORE radius {oldStruct:0.0} m -> {old.hits} pieces damaged (0-4.5 m {old.rings[0]}, 4.5-9 {old.rings[1]}, 9-13.5 {old.rings[2]}), farthest {old.farthest:0.00} m, pieces gone {redLost}, colliders {oldOverlap}, {old.ms:0.0} ms + resolve {oldResolve:0.0} ms; "
                 + $"NOW radius {newStruct:0.0} m -> {neu.hits} damaged (0-4.5 m {neu.rings[0]}, 4.5-9 {neu.rings[1]}, 9-13.5 {neu.rings[2]}), farthest {neu.farthest:0.00} m, pieces gone {blueLost}, colliders {newOverlap}, {neu.ms:0.0} ms + resolve {auth.LastResolveMs:0.0} ms (max {auth.MaxResolveMs:0.0})");
            Assert.AreEqual(4.5f, oldStruct, 1e-4f); Assert.AreEqual(13.5f, newStruct, 1e-4f, "structure radius x3");
            Assert.AreEqual(4.5f, oldPlayers, 1e-4f); Assert.AreEqual(4.5f, newPlayers, 1e-4f, "player radius unchanged");
            CollectionAssert.AreEqual(new[] { 4.5f, 4.5f }, radii, "players (damage and push) receive the 4.5 m radius");
            Assert.LessOrEqual(old.farthest, 4.5f + 1e-3f, "before: nothing beyond 4.5 m");
            Assert.LessOrEqual(neu.farthest, 13.5f + 1e-3f, "now: nothing beyond 13.5 m");
            Assert.Greater(neu.rings[1] + neu.rings[2], 0, "now pieces between 4.5 and 13.5 m are reached");
            Assert.AreEqual(0, old.rings[1] + old.rings[2]);
            Assert.Greater(neu.hits, old.hits * 3, "a much bigger zone");

            // the other explosions: structure radius = their own radius (unchanged)
            Vector3 air = new Vector3(0f, 40f, -73f);
            ex.Detonate(air, 1f, null);
            Assert.AreEqual(ex.Radius, ex.LastStructureRadius, 1e-4f, "bazooka unchanged");
            ex.Detonate(air, 1.3f, null, 2.8f, 90f, Towerfall.Combat.PushKind.Mine);
            Assert.AreEqual(2.8f, ex.LastStructureRadius, 1e-4f, "mine unchanged");
            ex.Detonate(air, 1.2f, null, 3.2f, 150f, Towerfall.Combat.PushKind.Meteor);
            Assert.AreEqual(3.2f, ex.LastStructureRadius, 1e-4f, "meteor unchanged");

            // the real bomb passes the factor (dropped in its own tower: own structure protected online, radii still checked)
            var thrower = PlayerRegistry.Local.GetComponent<NetBombThrower>();
            NetBomb exploded = null; System.Action<NetBomb> h = b => exploded = b;
            NetBomb.HostExploded += h;
            try
            {
                Assert.IsTrue(thrower.TryDrop(), "bomb dropped");
                yield return Until(() => exploded != null, 10f, "bomb exploded");
            }
            finally { NetBomb.HostExploded -= h; }
            Assert.AreEqual(13.5f, ex.LastStructureRadius, 1e-4f, "real bomb: structure 13.5 m");
            Assert.AreEqual(4.5f, exploded.LastUsedRadius, 1e-4f, "real bomb: players and effect 4.5 m");
        }

        // ------------------------------------------------------------------ launch cannons (2026-12-12)

        // the real mouse / keyboard must not aim or fire the cannon during these tests (someone may be using the PC)
        static readonly System.Collections.Generic.List<UnityEngine.InputSystem.InputDevice> mutedDevices = new();
        static void MuteRealInput()
        {
            foreach (var d in new UnityEngine.InputSystem.InputDevice[] { UnityEngine.InputSystem.Mouse.current, UnityEngine.InputSystem.Keyboard.current })
                if (d != null && d.enabled) { UnityEngine.InputSystem.InputSystem.DisableDevice(d); mutedDevices.Add(d); }
        }
        static void UnmuteRealInput()
        {
            foreach (var d in mutedDevices) if (d != null && d.added) UnityEngine.InputSystem.InputSystem.EnableDevice(d);
            mutedDevices.Clear();
        }

        static void PutAt(PlayerIdentity me, Vector3 feet, float yaw) =>
            ((Towerfall.Spawners.IRespawnTarget)me.GetComponent<Towerfall.Player.PrototypePlayerController>()).OnSpawnGranted(feet, Quaternion.Euler(0f, yaw, 0f), null);

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Cannons_Eight_Placed_EnterAimFly_LandsWherePredicted_Reload_EnemyRefused_BodyHidden()
        {
            MuteRealInput();
            yield return HostMatch();
            var sys = NetCannonSystem.Instance;
            Assert.IsNotNull(sys, "cannon system in the match");
            yield return Until(() => sys.Ready && sys.SupportTilesFound(0) > 0, 5f, "cannons ready, support found");
            int rb0 = Object.FindObjectsByType<Rigidbody>().Length;
            for (int i = 0; i < CannonRules.Count; i++)
            {
                Assert.IsNotNull(sys.Views[i], $"view {i}");
                Assert.Less(Vector3.Distance(sys.Views[i].transform.position, CannonRules.Spots[i].Feet), 0.01f, $"cannon {i} at its approved spot");
                Assert.AreEqual(6, sys.SupportTilesFound(i), $"cannon {i}: 6 roof tiles under it");
                Assert.IsFalse(sys.State(i).Disabled);
            }
            var me = PlayerRegistry.Local;
            var user = me.GetComponent<NetCannonUser>(); var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            Assert.AreEqual(Towerfall.Gameplay.Team.Red, me.Team);
            // an enemy cannon is refused, whatever the distance
            user.RequestEnter(4);
            yield return Until(() => user.LastRefusalTime > 0f, 3f, "enemy cannon refused");
            StringAssert.Contains("enemigo", user.LastRefusal);
            // too far from an own cannon: refused
            user.RequestEnter(0);
            yield return Until(() => user.LastRefusal.Contains("lejos"), 3f, "too far refused");
            // next to red front-right: enter
            PutAt(me, CannonRules.Spots[0].Exit, 180f);
            yield return null; yield return null;
            Assert.AreEqual(0, user.NearIndex, "the HUD prompt finds it");
            user.RequestEnter(0);
            yield return Until(() => user.SeatedIn == 0 && pc.Seated, 3f, "seated");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(pc.ControlLocked);
            Assert.IsFalse(me.GetComponentInChildren<Towerfall.Weapons.Bazooka>(true).enabled, "the bazooka steps aside");
            Assert.IsTrue(me.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), "body hidden inside the cannon");
            // aim at the bridge and fly: the landing is where the preview said
            user.SetAim(180f, 40f, 0.55f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1800, sys.State(0).Yaw, "aim sent to the host");
            Assert.AreEqual(400, sys.State(0).Elevation);
            Vector3 predicted = user.PreviewEnd; bool lands = user.PreviewLands;
            user.Fire();
            yield return Until(() => pc.Launched, 3f, "launched");
            Assert.AreEqual(-1, sys.IndexOf(NetworkManager.Singleton.LocalClientId), "cannon free after the shot");
            Assert.IsTrue(me.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled), "body visible again in flight");
            yield return Until(() => !pc.Launched, 10f, "flight over");
            float err = Vector3.Distance(user.LastLanding, user.LastPredictedLanding);
            Report($"Cannon 0: preview {predicted:F1} (lands {lands}), predicted at launch {user.LastPredictedLanding:F1}, landed {user.LastLanding:F1} (end {pc.LastLaunchEnd}), error {err:0.00} m, reload until {sys.State(0).CooldownEnd - NetworkManager.Singleton.ServerTime.Time:0.0} s");
            Assert.Less(err, 1.5f, "lands where predicted");
            Assert.Less(Vector3.Distance(predicted, user.LastLanding), 1.5f, "where the preview line ended");
            Assert.AreEqual(1, pc.LastLaunchEnd, "a real landing");
            Assert.IsTrue(me.GetComponentInChildren<Towerfall.Weapons.Bazooka>(true).enabled, "bazooka back");
            // reload: right away the same cannon refuses to fire
            PutAt(me, CannonRules.Spots[0].Exit, 180f);
            yield return null;
            user.RequestEnter(0);
            yield return Until(() => user.SeatedIn == 0, 3f, "seated again");
            float t0 = Time.realtimeSinceStartup;
            user.Fire();
            yield return Until(() => user.LastRefusal.Contains("recargando"), 3f, "reloading");
            yield return Until(() => NetworkManager.Singleton.ServerTime.Time >= sys.State(0).CooldownEnd, 8f, "reload over");
            user.Fire();
            yield return Until(() => pc.Launched, 3f, "fires after the reload");
            yield return Until(() => !pc.Launched, 10f, "second flight over");
            // a low shot clips the parapet in front with the feet: the preview (whole capsule) must say so too
            yield return Until(() => NetworkManager.Singleton.ServerTime.Time >= sys.State(0).CooldownEnd, 8f, "reload over (3)");
            PutAt(me, CannonRules.Spots[0].Exit, 180f); yield return null;
            user.RequestEnter(0);
            yield return Until(() => user.SeatedIn == 0, 3f, "seated (3)");
            user.SetAim(180f, 6f, 0.4f);
            yield return new WaitForSeconds(0.3f);
            Vector3 lowPreview = user.PreviewEnd; bool lowVoid = user.PreviewOverVoid;
            user.Fire();
            yield return Until(() => pc.Launched, 3f, "low shot launched");
            yield return Until(() => !pc.Launched, 10f, "low shot over");
            Report($"Low shot: preview {lowPreview:F1} (void {lowVoid}), flight ended {user.LastLanding:F1} (end {pc.LastLaunchEnd}), error {Vector3.Distance(lowPreview, user.LastLanding):0.00} m");
            // 2026-12-12: on its 1 m of slabs the cannon fires OVER the front parapet even this low (that was the point of
            // the slabs); whatever the shot meets, the preview and the flight must agree
            // over the void the flight ends where it crosses the kill height, falling at ~50 m/s: only the horizontal point
            // is meaningful there (a frame changes the height by a metre)
            Vector3 eP = lowPreview, eF = user.LastLanding; if (lowVoid) { eP.y = 0f; eF.y = 0f; }
            Assert.Less(Vector3.Distance(eP, eF), 1.5f, "low shot: preview = flight");
            {
                var rbs = Object.FindObjectsByType<Rigidbody>();
                string extra = string.Join(", ", rbs.Select(r => r.name).GroupBy(x => System.Text.RegularExpressions.Regex.Replace(x, "[0-9]+", "#")).Select(g => $"{g.Key} x{g.Count()}"));
                Report($"Rigidbodies after the flights: {rbs.Length} (before {rb0}): {extra}");
                Assert.AreEqual(rb0, rbs.Length, "no physics body created: " + extra);
            }
            Assert.AreEqual(3, sys.ShotsFired);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Cannons_SupportLost_FallsToTheFloorBelow_KeepsWorking_OccupantOut_DeathAndMatchEndEject()
        {
            MuteRealInput();
            yield return HostMatch();
            var sys = NetCannonSystem.Instance;
            yield return Until(() => sys.Ready && sys.SupportTilesFound(1) > 0, 5f, "support found");
            var me = PlayerRegistry.Local;
            var user = me.GetComponent<NetCannonUser>(); var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            int rb0 = Object.FindObjectsByType<Rigidbody>().Length;
            // inside red front-left; three of its six tiles go: still working
            PutAt(me, CannonRules.Spots[1].Exit, 180f); yield return null;
            user.RequestEnter(1);
            yield return Until(() => user.SeatedIn == 1, 3f, "seated in 1");
            var nodes = sys.SupportNodes(1);
            for (int k = 0; k < 3; k++) auth.DestroyNode(nodes[k]);
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(sys.State(1).Disabled, "3 of 6 tiles left: still usable");
            Assert.AreEqual(1, user.SeatedIn);
            // a fourth tile: the support gives way, the occupant is thrown out and the cannon (with its slabs) FALLS to the
            // floor below, where it keeps working (2026-12-12)
            Vector3 top = sys.FeetOf(1); int rel0 = sys.Relocations;
            auth.DestroyNode(nodes[3]);
            yield return Until(() => sys.Relocations > rel0, 2f, "the cannon falls");
            yield return Until(() => user.SeatedIn < 0 && !pc.Seated, 2f, "occupant out");
            var view = sys.Views[1];
            Assert.IsFalse(sys.State(1).Disabled, "not lost: it fell onto a floor");
            Vector3 below = sys.FeetOf(1);
            Assert.Less(below.y, top.y - 0.5f, "lower than before");
            yield return Until(() => !sys.Falling(1) && !view.Dropping, 6f, "landed");
            Assert.AreEqual(below.y, view.transform.position.y, 0.01f, "the view stands where the host put it");
            Assert.IsFalse(view.Wrecked); Assert.IsTrue(view.GetComponent<Collider>().enabled, "still solid");
            Report($"Cannon 1 support lost -> fell from {top:F1} to {below:F1} ({top.y - below.y:0.0} m); support there {sys.SupportIntact(1)}/{sys.SupportTilesFound(1)}; rigidbodies {Object.FindObjectsByType<Rigidbody>().Length} (before {rb0})");
            Assert.IsTrue(sys.Views.All(v => v.GetComponentsInChildren<Rigidbody>(true).Length == 0), "no Rigidbody on any cannon");
            // it works at its new place: enter, fire, fly
            PutAt(me, sys.ExitOf(1), 180f); yield return new WaitForSeconds(0.3f);
            user.RequestEnter(1);
            yield return Until(() => user.SeatedIn == 1, 3f, "seated in the fallen cannon");
            Assert.AreEqual(CannonRules.Mount(below).y + 0.05f, me.transform.position.y, 0.1f, "seated on its slabs");
            yield return Until(() => NetworkManager.Singleton.ServerTime.Time >= sys.State(1).CooldownEnd, 8f, "reloaded");
            int shots0 = sys.ShotsFired;
            user.SetAim(180f, 60f, 0.2f); yield return new WaitForSeconds(0.3f);
            user.Fire();
            yield return Until(() => sys.ShotsFired > shots0, 3f, "the fallen cannon fires");
            yield return Until(() => !pc.Launched, 10f, "flight over");
            yield return new WaitForSeconds(0.5f);
            // death inside: out
            PutAt(me, CannonRules.Spots[0].Exit, 180f); yield return null;
            user.RequestEnter(0);
            yield return Until(() => user.SeatedIn == 0, 3f, "seated in 0");
            me.GetComponent<NetHealth>().ServerApplyDamage(10000f, "prueba");
            yield return Until(() => sys.IndexOf(NetworkManager.Singleton.LocalClientId) < 0, 3f, "dead: out of the cannon");
            yield return Until(() => !me.GetComponent<NetHealth>().Dead.Value, 15f, "respawned");
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(pc.Seated || pc.Launched);
            // match over: out
            PutAt(me, CannonRules.Spots[2].Exit, 0f); yield return null;
            user.RequestEnter(2);
            yield return Until(() => user.SeatedIn == 2, 3f, "seated in 2");
            NetMatchState.Instance.ServerDeclare(MatchResult.BlueWins, 0);
            yield return Until(() => sys.IndexOf(NetworkManager.Singleton.LocalClientId) < 0 && user.SeatedIn < 0, 3f, "match over: out");
            Assert.Greater(sys.Ejections, 1);
        }

        // ------------------------------------------------------------------ power-ups

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Powerups_Effects_Coexist_Restart_Heal_ClearedOnDeath_IndependentRolls()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var pw = me.GetComponent<NetPowerups>();
            var health = me.GetComponent<NetHealth>();
            var bazooka = me.GetComponentInChildren<Towerfall.Weapons.Bazooka>(true);
            var thrower = me.GetComponent<NetBombThrower>();
            var pc = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            var combat = me.GetComponent<NetCombat>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            PlayerIdentity enemy = null;
            yield return SpawnTarget(1, id => enemy = id);
            var eh = enemy.GetComponent<NetHealth>(); var epw = enemy.GetComponent<NetPowerups>();
            Assert.AreEqual(1f, bazooka.CooldownMultiplier); Assert.AreEqual(1f, thrower.CooldownMultiplier);
            Assert.AreEqual(1f, pc.SpeedMultiplier); Assert.AreEqual(1f, health.DamageMultiplier);
            Assert.AreEqual(1f, Towerfall.Combat.ExplosionSystem.RadiusMultiplier(me.transform));

            // fast bazooka: two shots 0.45 s apart are accepted by the host (normally 0.8 s, 0.6 with tolerance)
            Assert.IsTrue(pw.ServerGrant(Powerup.FastBazooka));
            yield return null;
            Assert.AreEqual(0.5f, bazooka.CooldownMultiplier);
            int shots0 = combat.ShotsAccepted;
            combat.BotFireAt(me.transform.position + me.transform.forward * 12f + Vector3.up);
            yield return new WaitForSeconds(0.45f);
            combat.BotFireAt(me.transform.position + me.transform.forward * 12f + Vector3.up);
            yield return null;
            Assert.AreEqual(shots0 + 2, combat.ShotsAccepted, "double fire rate");
            // fast bombs: a second bomb after 2.1 s (normally 4 s)
            Assert.IsTrue(pw.ServerGrant(Powerup.FastBombs));
            yield return null;
            Assert.AreEqual(0.5f, thrower.CooldownMultiplier);
            int dropped0 = thrower.Dropped;
            thrower.TryDrop(); yield return new WaitForSeconds(2.1f); thrower.TryDrop();
            yield return Until(() => thrower.Dropped >= dropped0 + 2, 2f, "both bombs released");   // 2026-12-05: released by the hand
            Assert.AreEqual(dropped0 + 2, thrower.Dropped, "double drop rate");
            // speed + shield coexist with the others
            Assert.IsTrue(pw.ServerGrant(Powerup.Speed)); Assert.IsTrue(pw.ServerGrant(Powerup.Shield));
            yield return null;
            Assert.AreEqual(1.6f, pc.SpeedMultiplier, 1e-5f);   // 2026-12-12: +60 % Assert.AreEqual(0.5f, health.DamageMultiplier);
            Assert.IsTrue(pw.IsActive(Powerup.FastBazooka) && pw.IsActive(Powerup.FastBombs) && pw.IsActive(Powerup.Speed) && pw.IsActive(Powerup.Shield), "different power-ups coexist");
            // repeating one restarts its time (no stacking)
            yield return new WaitForSeconds(1.5f);
            float before = pw.Remaining(Powerup.Speed);
            Assert.IsTrue(pw.ServerGrant(Powerup.Speed));
            yield return null;
            Report($"Restart: speed left {before:0.0} -> {pw.Remaining(Powerup.Speed):0.0}, factor {pc.SpeedMultiplier}");
            Assert.Greater(pw.Remaining(Powerup.Speed), 6.8f); Assert.AreEqual(1.6f, pc.SpeedMultiplier, 1e-5f, "no stacking");

            // shield on the enemy: explosion, sword and lethal bomb all halved
            Assert.IsTrue(epw.ServerGrant(Powerup.Shield));
            yield return null;
            float e0 = eh.Health.Value;
            ex.Detonate(enemy.transform.position + Vector3.up * 0.9f);   // 100 at the centre without shield
            yield return null;
            Report($"Shield vs explosion: {e0:0} -> {eh.Health.Value:0}");
            Assert.AreEqual(e0 - 50f, eh.Health.Value, 2f, "explosion halved");
            float e1 = eh.Health.Value;
            eh.ServerApplyDamage(35f, "espada");
            Assert.AreEqual(e1 - 17.5f, eh.Health.Value, 0.01f, "sword halved");
            Assert.IsTrue(epw.ServerGrant(Powerup.Heal)); Assert.IsTrue(epw.ServerGrant(Powerup.Heal)); Assert.IsTrue(epw.ServerGrant(Powerup.Heal));
            Assert.AreEqual(eh.MaxHealth, eh.Health.Value, "heal never above the maximum");
            Assert.IsTrue(epw.IsActive(Powerup.Shield), "heal is instant and takes no slot");
            NetHealth.ExplosionDamageOverride = (h, d) => h.MaxHealth;    // what a bomb does to an enemy
            ex.Detonate(enemy.transform.position + Vector3.up * 0.9f);
            NetHealth.ExplosionDamageOverride = null;
            yield return null;
            Report($"Shield vs lethal bomb: {eh.MaxHealth:0} -> {eh.Health.Value:0}");
            Assert.AreEqual(eh.MaxHealth * 0.5f, eh.Health.Value, 0.01f, "the lethal bomb is halved too: survives");
            // heal (2026-12-05): back to full health, never above the maximum
            float hp = eh.Health.Value;
            Assert.Less(hp, eh.MaxHealth, "hurt before healing");
            epw.ServerGrant(Powerup.Heal);
            Assert.AreEqual(eh.MaxHealth, eh.Health.Value, 0.01f, "full health");
            epw.ServerGrant(Powerup.Heal);
            Assert.AreEqual(eh.MaxHealth, eh.Health.Value, 0.01f, "never above the maximum");

            // bigger blast: an enemy 4.1 m away is out of a rocket's 3.5 m, inside 3.5 x 1.3 = 4.55 m
            var feet = me.transform.position + me.transform.forward * 20f; feet.y = me.transform.position.y;
            Place(enemy, feet, me.transform.position);
            yield return new WaitForSeconds(0.3f);
            var cc = enemy.GetComponent<CharacterController>();
            // explosion centre 4.1 m from the enemy's body (its capsule's closest point), level with its chest
            Vector3 centerFar = enemy.transform.position + Vector3.up * 0.9f + Vector3.right * (4.1f + cc.radius);
            float h0 = eh.Health.Value;
            ex.Detonate(centerFar, 1f, me.transform);
            yield return null;
            Assert.AreEqual(h0, eh.Health.Value, 0.01f, "normal rocket radius: out of reach");
            Assert.IsTrue(pw.ServerGrant(Powerup.BigBlast));
            yield return null;
            Assert.AreEqual(1.3f, Towerfall.Combat.ExplosionSystem.RadiusMultiplier(me.transform), 1e-5f);
            ex.Detonate(centerFar, 1f, me.transform);
            yield return null;
            Report($"Bigger blast: enemy 4.1 m away {h0:0} -> {eh.Health.Value:0}");
            Assert.Less(eh.Health.Value, h0, "bigger radius reaches it");

            // independent rolls: two players, many rewards -> sometimes the same, sometimes different
            int same = 0, diff = 0;
            for (int i = 0; i < 40; i++) { var a = pw.ServerGrantRandom(); var b = epw.ServerGrantRandom(); if (a == b) same++; else diff++; }
            Report($"Independent rolls: same {same}, different {diff}");
            Assert.Greater(same, 0); Assert.Greater(diff, 0);

            // death clears every power-up; after the respawn the player starts without any
            int granted = health.RespawnsGranted;
            cc = me.GetComponent<CharacterController>();
            cc.enabled = false; me.transform.position = new Vector3(me.transform.position.x, -60f, me.transform.position.z); cc.enabled = true;
            yield return Until(() => health.Dead.Value, 10f, "death by fall");
            yield return null; yield return null;
            bool anyAfterDeath = Enumerable.Range(0, PowerupCatalog.TimedCount).Any(i => pw.IsActive((Powerup)i));
            Assert.IsFalse(anyAfterDeath, "death clears every power-up");
            yield return Until(() => !health.Dead.Value && health.RespawnsGranted > granted, 15f, "respawned");
            yield return null;
            Report($"After death/respawn: any active {Enumerable.Range(0, PowerupCatalog.TimedCount).Any(i => pw.IsActive((Powerup)i))}, factors bazooka {bazooka.CooldownMultiplier} bombs {thrower.CooldownMultiplier} speed {pc.SpeedMultiplier} damage {health.DamageMultiplier} blast {Towerfall.Combat.ExplosionSystem.RadiusMultiplier(me.transform)}");
            Assert.AreEqual(1f, bazooka.CooldownMultiplier); Assert.AreEqual(1f, thrower.CooldownMultiplier);
            Assert.AreEqual(1f, pc.SpeedMultiplier); Assert.AreEqual(1f, health.DamageMultiplier);
            Assert.AreEqual(1f, Towerfall.Combat.ExplosionSystem.RadiusMultiplier(me.transform));
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator BigBlast_VisualRadius_HostAndClientPaths_RocketsAndBombs_ExpiredIsNormal()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var pw = me.GetComponent<NetPowerups>();
            var thrower = me.GetComponent<NetBombThrower>();
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var auth = Object.FindAnyObjectByType<Towerfall.Destruction.DestructionAuthority>();
            Vector3 c = me.transform.position + me.transform.forward * 6f + Vector3.up;
            // normal rocket: 3.5 on the host
            ex.Detonate(c, 1f, me.transform);
            float rocketNormal = ex.LastRadius;
            Assert.IsTrue(pw.ServerGrant(Powerup.BigBlast));
            yield return null;
            ex.Detonate(c, 1f, me.transform);
            float rocketBig = ex.LastRadius;
            // client path of the rocket: the shooter's rocket explodes locally on every client with the shooter as cause
            int intact0 = auth.Graph.IntactCount;
            Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Client);
            ex.Detonate(c, 1f, me.transform);
            float rocketClient = ex.LastRadius;
            Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Host);
            Assert.AreEqual(intact0, auth.Graph.IntactCount, "client path: effect only, no damage");
            // bomb dropped with the power-up active: explodes 3 s later, still within the 5 s -> bigger; the host sends it
            int releasedR = thrower.Released;
            Assert.IsTrue(thrower.TryDrop());
            yield return Until(() => thrower.Released > releasedR, 3f, "bomb released");   // 2026-12-05: released by the hand
            yield return null;
            var bomb = thrower.LastBomb;
            yield return Until(() => bomb == null || bomb.Exploded, 4f, "bomb exploded");
            float bombHost = bomb != null ? bomb.LastUsedRadius : -1f;
            // client path of the bomb: the radius received from the host, not recomputed
            var ghost = Object.Instantiate(thrower.BombPrefab);
            int fx0 = NetBomb.EffectsShown;
            Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Client);
            ghost.GetComponent<NetBomb>().PlayRemoteEffect(c, bombHost);
            float bombClient = ex.LastRadius;
            Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Host);
            Object.Destroy(ghost);
            Report($"Visual radius: rocket normal {rocketNormal:0.00}, big {rocketBig:0.00}, client {rocketClient:0.00}; bomb host {bombHost:0.00}, client {bombClient:0.00} (effects +{NetBomb.EffectsShown - fx0})");
            Assert.AreEqual(3.5f, rocketNormal, 0.01f);
            Assert.AreEqual(3.5f * 1.3f, rocketBig, 0.01f);
            Assert.AreEqual(rocketBig, rocketClient, 0.01f, "clients show the rocket's bigger radius");
            Assert.AreEqual(4.5f * 1.3f, bombHost, 0.01f, "bomb: bigger (power-up active when it exploded)");
            Assert.AreEqual(bombHost, bombClient, 0.01f, "clients show the radius the host used");
            Assert.AreEqual(1, NetBomb.EffectsShown - fx0, "one effect, no duplicate");
            // power-up over before the explosion: normal radius (bomb dropped 1 s before the end of the power-up)
            yield return Until(() => pw.Remaining(Powerup.BigBlast) < 1f, 6f, "power-up about to end");
            yield return new WaitForSeconds(Mathf.Max(0f, thrower.Cooldown - 3.5f));
            int releasedL = thrower.Released;
            Assert.IsTrue(thrower.TryDrop(), "second bomb");
            yield return Until(() => thrower.Released > releasedL, 3f, "second bomb released");
            yield return null;
            bomb = thrower.LastBomb;
            yield return Until(() => bomb == null || bomb.Exploded, 4f, "second bomb exploded");
            float bombLate = bomb != null ? bomb.LastUsedRadius : -1f;
            ex.Detonate(c, 1f, me.transform);
            float rocketLate = ex.LastRadius;
            Report($"Power-up over at the explosion: bomb {bombLate:0.00}, rocket {rocketLate:0.00}, still active {pw.IsActive(Powerup.BigBlast)}");
            Assert.IsFalse(pw.IsActive(Powerup.BigBlast));
            Assert.AreEqual(4.5f, bombLate, 0.01f, "dropped with the power-up, exploded after it ended: normal");
            Assert.AreEqual(3.5f, rocketLate, 0.01f);
        }

        /// <summary>Distance from the centre to the effect's tips at its biggest (the mesh's half extents x its scale).</summary>
        static IEnumerator PeakTip(Towerfall.Combat.ExplosionFx fx, System.Action<float> done)
        {
            float best = 0f, start = Time.time;
            while (Time.time - start < 0.35f)
            {
                foreach (var m in fx.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!m.gameObject.activeInHierarchy) continue;
                    var sc = m.transform.localScale; var e = fx.MeshHalfExtents;
                    best = Mathf.Max(best, Mathf.Max(sc.x * e.x, Mathf.Max(sc.y * e.y, sc.z * e.z)));
                }
                yield return null;
            }
            done(best);
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator ExplosionEffect_ReachesTheRealRadius_RocketsAndBombs_NormalAndBigger_HostAndClient_DebugPanelOffOnline()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var ex = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            var fx = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionFx>();
            var dbg = Object.FindObjectsByType<Towerfall.Diagnostics.DestructionDebugHUD>(FindObjectsInactive.Include);
            Report($"Debug panel online: {dbg.Length} found, enabled {string.Join(",", dbg.Select(d => d.enabled))}");
            Assert.Greater(dbg.Length, 0, "the lab panel exists in the map");
            Assert.IsTrue(dbg.All(d => !d.enabled), "hidden during the online match");
            Vector3 c = me.transform.position + me.transform.forward * 30f + Vector3.up * 8f;   // in the air, nobody near
            var results = new System.Collections.Generic.List<string>();
            foreach (var (name, r, client) in new[] { ("rocket", 3.5f, false), ("rocket+30%", 4.55f, false), ("bomb", 4.5f, false), ("bomb+30%", 5.85f, false), ("rocket+30% client", 4.55f, true), ("bomb+30% client", 5.85f, true) })
            {
                if (client) Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Client);
                ex.Detonate(c, 1f, null, r, 0f);
                if (client) Towerfall.Multiplayer.GameAuthority.Set(Towerfall.Multiplayer.GameAuthority.Mode.Host);
                float tip = 0f;
                yield return PeakTip(fx, v => tip = v);
                results.Add($"{name}: radius {r:0.00}, effect tip {tip:0.00}");
                Assert.AreEqual(r, tip, r * 0.02f, $"{name}: the effect reaches the explosion radius");
                yield return new WaitForSeconds(0.2f);
            }
            Report("Effect size: " + string.Join("; ", results));
        }

        [UnityTest]
        public IEnumerator DebugPanel_StillOnOffline()
        {
            SceneManager.LoadScene(NetGameFlow.GameScene);
            yield return null; yield return null;
            var dbg = Object.FindObjectsByType<Towerfall.Diagnostics.DestructionDebugHUD>(FindObjectsInactive.Include);
            Report($"Debug panel offline: {dbg.Length} found, enabled {string.Join(",", dbg.Select(d => d.enabled))}");
            Assert.Greater(dbg.Length, 0);
            Assert.IsTrue(dbg.All(d => d.enabled), "the lab panel works as before offline");
        }

        // ------------------------------------------------------------------ spawners, elimination, victory

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator TeamWithoutSpawners_KeepsFighting_LastDeath_Eliminates_OtherTeamWins_Once()
        {
            yield return HostMatch();
            NetMatchState.RequireBothTeams = false;   // one Editor process = one player (red); the builds test 2 teams
            var me = PlayerRegistry.Local;
            var health = me.GetComponent<NetHealth>();
            var combat = me.GetComponent<NetCombat>();
            var match = NetMatchState.Instance;
            yield return Until(() => match.RedSpawners.Value > 0 && match.BlueSpawners.Value > 0, 5f, "spawners counted");
            int red0 = match.RedSpawners.Value, blue0 = match.BlueSpawners.Value;
            Assert.IsTrue(match.CanRespawn(Towerfall.Gameplay.Team.Red) && match.CanRespawn(Towerfall.Gameplay.Team.Blue), "both teams start able to respawn");
            Assert.AreEqual(MatchResult.None, match.Result);

            // A pushed spawner still counts: shove a red platform hard (it slides / tips / falls into a crater), it stays.
            var reds = Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>().Where(p => p.Team == Towerfall.Gameplay.Team.Red).ToArray();
            var pushed = reds[0];
            Vector3 from = pushed.transform.position;
            pushed.Disturb();
            pushed.Body.AddForce(new Vector3(6f, 4f, 3f), ForceMode.VelocityChange);
            pushed.Body.AddTorque(new Vector3(5f, 0f, 5f), ForceMode.VelocityChange);
            yield return new WaitForSeconds(3f);
            Report($"Pushed spawner: {pushed.name} moved {Vector3.Distance(from, pushed.transform.position):0.0} m, tilt {pushed.Tilt:0}, state {pushed.State}; red spawners {red0} -> {match.RedSpawners.Value}");
            Assert.Greater(Vector3.Distance(from, pushed.transform.position), 0.5f, "it did move");
            Assert.AreNotEqual(Towerfall.Spawners.SpawnState.Lost, pushed.State);
            Assert.AreEqual(red0, match.RedSpawners.Value, "a displaced spawner still counts");

            // The red team loses every spawner (they fall out of the world).
            foreach (var p in reds) { var rb = p.Body; rb.position = new Vector3(rb.position.x, -200f, rb.position.z); p.transform.position = rb.position; }
            yield return Until(() => match.RedSpawners.Value == 0, 10f, "red spawners gone");
            Assert.AreEqual(blue0, match.BlueSpawners.Value);
            Assert.IsFalse(match.CanRespawn(Towerfall.Gameplay.Team.Red));
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(health.Dead.Value, "living players are not killed");
            Assert.AreEqual(MatchResult.None, match.Result, "losing every spawner is not losing the match");

            // ... and keeps fighting: a shot is accepted.
            int shots0 = combat.ShotsAccepted;
            combat.BotFireAt(me.transform.position + me.transform.forward * 10f + Vector3.up * 1.4f);
            yield return null;
            Assert.AreEqual(shots0 + 1, combat.ShotsAccepted, "a player of a team without spawners can still fire");

            // The last red player dies (falls): no respawn, red eliminated, blue wins.
            Teleport(me, new Vector3(me.transform.position.x, -60f, me.transform.position.z));
            yield return Until(() => health.Dead.Value, 10f, "death by fall");
            yield return Until(() => match.IsOver, 5f, "result decided");
            yield return new WaitForSeconds(5f);   // past the respawn delay
            Report($"Elimination: result {match.Result}, announcements {match.ResultAnnouncements}, dead {health.Dead.Value}, respawns denied {health.RespawnsDenied}, granted {health.RespawnsGranted}; HUD '{NetMatchHud.ResultTitle(match.Result)} {NetMatchHud.ResultLine(match.Result)}'");
            Assert.AreEqual(MatchResult.BlueWins, match.Result, "the other team wins");
            Assert.IsTrue(health.Dead.Value, "no respawn for a team without spawners");
            Assert.GreaterOrEqual(health.RespawnsDenied, 1);
            Assert.AreEqual("¡GANA EL EQUIPO AZUL!", NetMatchHud.ResultLine(match.Result));
            Assert.AreEqual(1, match.ResultAnnouncements, "announced once");

            // Match over: no more combat, the result never changes, still announced once; the session stays open.
            NetMatchState.RequireBothTeams = true;
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(MatchResult.BlueWins, match.Result);
            Assert.AreEqual(1, match.ResultAnnouncements);
            Assert.IsTrue(NetworkManager.Singleton.IsListening, "no automatic restart or shutdown");
            Assert.AreEqual(NetGameFlow.GameScene, SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator MatchOver_NoRespawn_NoShots()
        {
            yield return HostMatch();
            NetMatchState.RequireBothTeams = false;
            var me = PlayerRegistry.Local;
            var health = me.GetComponent<NetHealth>();
            var combat = me.GetComponent<NetCombat>();
            var match = NetMatchState.Instance;
            // Blue (no players) loses its spawners: nothing happens (a team without players is never eliminated).
            foreach (var p in Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>().Where(p => p.Team == Towerfall.Gameplay.Team.Blue))
            { var rb = p.Body; rb.position = new Vector3(rb.position.x, -200f, rb.position.z); p.transform.position = rb.position; }
            yield return Until(() => match.BlueSpawners.Value == 0, 10f, "blue spawners gone");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(MatchResult.None, match.Result, "a team that never had players is not eliminated");
            // Red (with its spawners) dies: it respawns as usual (the team keeps spawners).
            int granted = health.RespawnsGranted;
            Teleport(me, new Vector3(me.transform.position.x, -60f, me.transform.position.z));
            yield return Until(() => health.Dead.Value, 10f, "death by fall");
            yield return Until(() => !health.Dead.Value && health.RespawnsGranted > granted, 15f, "a team with spawners keeps respawning");
            Assert.AreEqual(MatchResult.None, match.Result);
            // Now red loses its spawners too and dies: red eliminated -> blue "wins" (test without the both-teams rule).
            foreach (var p in Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>().Where(p => p.Team == Towerfall.Gameplay.Team.Red))
            { var rb = p.Body; rb.position = new Vector3(rb.position.x, -200f, rb.position.z); p.transform.position = rb.position; }
            yield return Until(() => match.RedSpawners.Value == 0, 10f, "red spawners gone");
            yield return new WaitForSeconds(1f);
            Teleport(me, new Vector3(me.transform.position.x, -60f, me.transform.position.z));
            yield return Until(() => match.IsOver, 15f, "match over");
            int shots0 = combat.ShotsAccepted, det0 = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>().Detonations;
            combat.BotFireAt(me.transform.position + Vector3.forward * 10f);
            yield return new WaitForSeconds(6f);
            Report($"Match over: result {match.Result}, shots accepted after end {combat.ShotsAccepted - shots0}, dead {health.Dead.Value}, denied {health.RespawnsDenied}");
            Assert.AreEqual(shots0, combat.ShotsAccepted, "no shots after the end");
            Assert.IsTrue(health.Dead.Value, "no respawn after the end");
            NetMatchState.RequireBothTeams = true;
        }

        // ------------------------------------------------------------------ respawn by team

        /// <summary>Host alone (direct transport): menu -> match, returns its own player (slot 0, red).</summary>
        static IEnumerator HostMatch()
        {
            // 2026-12-13: the PC's real mouse / keyboard never reach a scripted match (a click while the suite runs fired
            // rockets: extra explosions in the bomb tests). TearDown gives them back.
            MuteRealInput();
            MatchLobbyPanel.AutoHost = false;
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            var menu = Object.FindAnyObjectByType<MainMenuController>();
            var lobby = Object.FindAnyObjectByType<MatchLobbyPanel>();
            menu.Show(MainMenuController.Panel.Play);
            menu.CreateButton.onClick.Invoke();
            lobby.EnsureSession().HostDirect(7794);
            yield return Until(() => NetworkManager.Singleton.IsServer && NetLobbyState.Instance != null, 10f, "host started");
            lobby.StartButton.onClick.Invoke();
            yield return Until(() => SceneManager.GetActiveScene().name == NetGameFlow.GameScene && PlayerRegistry.Local != null, 60f, "map loaded and own player created");
            yield return new WaitForSeconds(4f);   // platforms settle (Available)
            // 2026-12-13: the match now starts on a RANDOM platform of the team (any floor; checked by its own test). These
            // scenarios were written on the ground-floor slab, so the player is put on its ground slot point first.
            var me = PlayerRegistry.Local; var slot = NetGameFlow.SlotSpawns[0];
            Place(me, slot.feet, slot.feet + Quaternion.Euler(0f, slot.yaw, 0f) * Vector3.forward);
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>Kills the player the real way (falls below killY), returns once the host has granted the respawn.</summary>
        static IEnumerator FallAndRespawn(PlayerIdentity me, NetHealth health)
        {
            int before = health.RespawnsGranted;
            var cc = me.GetComponent<CharacterController>();
            cc.enabled = false;
            me.transform.position = new Vector3(me.transform.position.x, -60f, me.transform.position.z);
            cc.enabled = true;
            yield return Until(() => health.Dead.Value, 10f, "death by fall reported");
            yield return Until(() => health.RespawnsGranted > before && !health.Dead.Value, 15f, "respawn granted");
            yield return new WaitForSeconds(0.5f);
        }

        static Towerfall.Spawners.SpawnPlatform PlatformUnder(Vector3 feet) =>
            Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>()
                  .Where(p => Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), new Vector2(feet.x, feet.z)) < 1.3f
                              && feet.y > p.transform.position.y && feet.y - p.transform.position.y < 1.5f)
                  .OrderBy(p => (p.transform.position - feet).sqrMagnitude).FirstOrDefault();

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator RedPlayer_RespawnsOnARedPlatform_ServicesChosenByTeam()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var health = me.GetComponent<NetHealth>();
            var red = NetHealth.ServiceFor(Towerfall.Gameplay.Team.Red);
            var blue = NetHealth.ServiceFor(Towerfall.Gameplay.Team.Blue);
            Assert.IsNotNull(red); Assert.IsNotNull(blue);
            Assert.AreNotSame(red, blue, "one service per team");
            Assert.IsTrue(red.Registry.All.All(p => p.Team == Towerfall.Gameplay.Team.Red), "red service: only red platforms");
            Assert.IsTrue(blue.Registry.All.All(p => p.Team == Towerfall.Gameplay.Team.Blue), "blue service: only blue platforms");
            for (int round = 0; round < 2; round++)
            {
                yield return FallAndRespawn(me, health);
                var feet = me.transform.position;
                var platform = PlatformUnder(feet);
                Report($"Respawn {round + 1}: {me.Team} player at {feet:F2} on platform {(platform != null ? platform.name + " (" + platform.Team + ")" : "none")}; deaths {health.Deaths.Value}, respawns {health.RespawnsGranted}");
                Assert.IsNotNull(platform, "respawned on a spawn platform");
                Assert.AreEqual(Towerfall.Gameplay.Team.Red, platform.Team, "a platform of its own team");
                Assert.Greater(feet.z, -73f, "in the red tower");
            }
        }

        [UnityTest]
        [Timeout(240000)]
        // Victory/defeat rules (2026-11-29): a team that lost every spawner no longer respawns (it used to fall back to
        // its slot point). The fallback is kept only for maps without spawn platforms for the team.
        public IEnumerator EveryRedPlatformLost_NoRespawn_PlayerStaysDead()
        {
            yield return HostMatch();
            var me = PlayerRegistry.Local;
            var health = me.GetComponent<NetHealth>();
            // Lose every red platform the way the game does: below killY (deactivated, Lost for good).
            foreach (var p in Object.FindObjectsByType<Towerfall.Spawners.SpawnPlatform>().Where(p => p.Team == Towerfall.Gameplay.Team.Red))
            {
                var rb = p.GetComponent<Rigidbody>();
                rb.position = new Vector3(rb.position.x, -200f, rb.position.z);
                p.transform.position = rb.position;
            }
            yield return Until(() => NetHealth.ServiceFor(Towerfall.Gameplay.Team.Red) == null, 15f, "red platforms lost");
            Assert.IsNotNull(NetHealth.ServiceFor(Towerfall.Gameplay.Team.Blue), "the blue team keeps its platforms");
            int granted = health.RespawnsGranted;
            var cc = me.GetComponent<CharacterController>();
            cc.enabled = false; me.transform.position = new Vector3(me.transform.position.x, -60f, me.transform.position.z); cc.enabled = true;
            yield return Until(() => health.Dead.Value, 10f, "death by fall reported");
            yield return new WaitForSeconds(7f);   // more than twice the respawn delay
            Report($"No spawners: red platforms lost -> dead {health.Dead.Value}, respawns granted {health.RespawnsGranted - granted}, denied {health.RespawnsDenied}");
            Assert.IsTrue(health.Dead.Value, "no respawn once the team has no spawner");
            Assert.AreEqual(granted, health.RespawnsGranted);
            Assert.GreaterOrEqual(health.RespawnsDenied, 1);
        }

        [UnityTest]
        public IEnumerator SlotSpawnPoints_AreSafe_InsideEachTeamsTower_AllDifferent()
        {
            SceneManager.LoadScene(NetGameFlow.GameScene);
            yield return null; yield return null;
            Physics.SyncTransforms();
            var lab = Object.FindAnyObjectByType<Towerfall.Player.PrototypePlayerController>();
            if (lab != null) lab.gameObject.SetActive(false);
            Physics.SyncTransforms();
            var spawns = NetGameFlow.SlotSpawns;
            for (int i = 0; i < spawns.Length; i++)
            {
                var f = spawns[i].feet;
                bool ground = Physics.Raycast(f + Vector3.up * 0.5f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = Physics.CheckCapsule(f + Vector3.up * 0.45f, f + Vector3.up * 1.45f, 0.39f, ~0, QueryTriggerInteraction.Ignore);
                bool redSide = f.z > -73f;
                Report($"Slot {i}: {f} yaw {spawns[i].yaw}, ground {(ground ? hit.point.y.ToString("0.00") + " " + hit.collider.name : "none")}, blocked {blocked}, tower {(redSide ? "red" : "blue")}");
                Assert.IsTrue(ground && Mathf.Abs(hit.point.y - 0.5f) < 0.06f, $"slot {i} on the floor-1 slab");
                Assert.IsFalse(blocked, $"slot {i} clear of blocks");
                Assert.AreEqual(i % 2 == 0, redSide, $"slot {i} in its team's tower");
                for (int j = 0; j < i; j++) Assert.Greater(Vector3.Distance(spawns[j].feet, f), 2f, "different points");
            }
        }
    }

    static class TaskExtensions
    {
        public static IEnumerator AsIEnumerator(this System.Threading.Tasks.Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) throw task.Exception;
        }
    }
}
