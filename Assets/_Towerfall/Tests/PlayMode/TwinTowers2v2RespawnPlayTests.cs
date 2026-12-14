using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Combat;
using Towerfall.Gameplay;
using Towerfall.Player;
using Towerfall.Spawners;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// 2v2 respawns in TwinTowers_Lab: four test players (Red 1, Red 2, Blue 1, Blue 2) created at
    /// runtime (the scene's own player is disabled), each team on its own RespawnService. Checks
    /// reservations, the FIFO queue, the spawn pose and the platform protection after a blast.
    /// </summary>
    public class TwinTowers2v2RespawnPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Lab.unity";
        const string Log = "Logs/TwinTowers2v2.txt";

        SpawnRegistry redRegistry, blueRegistry;
        RespawnService redService, blueService;
        PrototypePlayerController red1, red2, blue1, blue2;
        PrototypePlayerController[] all;

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            TestInputIsolation.End();
        }

        IEnumerator Load()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            redRegistry = roots.First(g => g.name == "Red_Spawners").GetComponent<SpawnRegistry>();
            blueRegistry = roots.First(g => g.name == "Blue_Spawners").GetComponent<SpawnRegistry>();
            redService = redRegistry.GetComponent<RespawnService>();
            blueService = blueRegistry.GetComponent<RespawnService>();
            var scenePlayer = Object.FindAnyObjectByType<PrototypePlayerController>();
            if (scenePlayer != null) scenePlayer.gameObject.SetActive(false);

            float t0 = Time.time;
            while (Time.time - t0 < 2f) yield return null;
            Assert.AreEqual(28, redRegistry.Count(Team.Red, SpawnState.Available));
            Assert.AreEqual(28, blueRegistry.Count(Team.Blue, SpawnState.Available));

            // Created inactive below killY: all four ask for a respawn on their very first update.
            red1 = CreatePlayer("Red_1", Team.Red, redService, 0);
            red2 = CreatePlayer("Red_2", Team.Red, redService, 1);
            blue1 = CreatePlayer("Blue_1", Team.Blue, blueService, 2);
            blue2 = CreatePlayer("Blue_2", Team.Blue, blueService, 3);
            all = new[] { red1, red2, blue1, blue2 };
        }

        static PrototypePlayerController CreatePlayer(string name, Team team, RespawnService service, int slot)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Player") };
            go.SetActive(false);
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.4f; cc.center = new Vector3(0f, 0.9f, 0f); cc.stepOffset = 0.55f; cc.skinWidth = 0.05f;
            go.AddComponent<TeamMember>().Team = team;
            var p = go.AddComponent<PrototypePlayerController>();
            p.RespawnService = service;
            go.transform.position = VoidSpot(slot);
            return p;
        }

        static Vector3 VoidSpot(int slot) => new(200f + 4f * slot, -45f, 0f);

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Log, text + "\n");
            TestContext.WriteLine(text);
        }

        static IEnumerator WaitGame(float s)
        {
            float t0 = Time.time;
            while (Time.time - t0 < s) yield return null;
        }

        static ulong Id(PrototypePlayerController p) => p.GetComponent<TeamMember>().PlayerId;

        /// <summary>Sends the players below killY in the same frame; returns in the frame their requests were handled.</summary>
        IEnumerator FallTogether(params PrototypePlayerController[] players)
        {
            for (int i = 0; i < players.Length; i++)
            {
                var cc = players[i].GetComponent<CharacterController>();
                cc.enabled = false;
                players[i].transform.position = VoidSpot(System.Array.IndexOf(all, players[i]));
                cc.enabled = true;
                players[i].gameObject.SetActive(true);
            }
            // Each new controller enables the shared actions in its Awake: isolate the real keyboard after that.
            TestInputIsolation.Begin();
            yield return WaitHandled(players);
        }

        static IEnumerator WaitHandled(params PrototypePlayerController[] players)
        {
            for (int frames = 0; frames < 5; frames++)
            {
                yield return null;
                if (players.All(p => p.transform.position.y >= -40f || p.State != PrototypePlayerController.LifeState.Active)) yield break;
            }
            Assert.Fail("Some player's fall was never handled.");
        }

        static void Teleport(SpawnPlatform p, Vector3 position, bool disturb = true)
        {
            var rb = p.Body;
            rb.position = position;
            rb.rotation = Quaternion.identity;
            p.transform.SetPositionAndRotation(position, Quaternion.identity);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            if (disturb) p.Disturb();
            Physics.SyncTransforms();
        }

        static IEnumerator LoseAll(IEnumerable<SpawnPlatform> platforms)
        {
            int k = 0;
            foreach (var p in platforms) Teleport(p, new Vector3(300f + 4f * k++, -60f, 0f));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        /// <summary>Lifts the platform a little: it falls back, is Unavailable meanwhile, and settles again (~1 s).</summary>
        static void Unsettle(SpawnPlatform p) => Teleport(p, p.transform.position + Vector3.up * 0.3f);

        // ------------------------------------------------------------------ pose checks

        /// <summary>The spawned player stands on its own team's platform, on top of it, and overlaps nothing.</summary>
        void AssertSpawnedCleanly(PrototypePlayerController p, RespawnService service, string context)
        {
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, p.State, context);
            var platform = p.LastSpawnPlatform;
            Assert.IsNotNull(platform, context);
            var member = p.GetComponent<TeamMember>();
            Assert.AreEqual(member.Team, platform.Team, $"{context}: own team's platform");
            Assert.IsTrue(platform.transform.IsChildOf(service.Registry.transform), $"{context}: from its own team's registry");
            Assert.IsTrue(service.TryGetReservation(member.PlayerId, out var reserved) && reserved == platform, $"{context}: the platform is reserved for it");

            // On top of the platform, never inside it: feet above the top face, over the face.
            var local = platform.transform.InverseTransformPoint(p.transform.position);
            var h = platform.Size * 0.5f;
            Assert.AreEqual(h.y + RespawnService.SpawnClearance, local.y, 1e-3f, $"{context}: feet just above the top face");
            Assert.Less(Mathf.Abs(local.x), 0.01f, context);
            Assert.Less(Mathf.Abs(local.z), 0.01f, context);

            // Its real capsule overlaps nothing: no block, wall, bridge, platform, physical section or player.
            var cc = p.GetComponent<CharacterController>();
            var c = p.transform.position + cc.center;
            float half = cc.height * 0.5f - cc.radius;
            var hits = Physics.OverlapCapsule(c - Vector3.up * half, c + Vector3.up * half, cc.radius, ~0, QueryTriggerInteraction.Ignore)
                              .Where(col => !col.transform.IsChildOf(p.transform) && col.attachedRigidbody != platform.Body &&
                                            SpawnPlatform.BlocksPlayerSpace(col))
                              .Select(col => $"{col.name} ({LayerMask.LayerToName(col.gameObject.layer)})").ToArray();
            Assert.IsEmpty(hits, $"{context}: the player's capsule overlaps " + string.Join(", ", hits));
        }

        // ------------------------------------------------------------------------- tests

        [UnityTest]
        public IEnumerator FourPlayers_RequestAtOnce_EachGetsADistinctPlatformOfItsTeam_AndOverlapsNothing()
        {
            yield return Load();
            var used = new HashSet<SpawnPlatform>();
            for (int round = 0; round < 10; round++)
            {
                yield return FallTogether(all);       // round 0: their first update; then all four fall in one frame
                foreach (var p in new[] { red1, red2 }) AssertSpawnedCleanly(p, redService, $"round {round} {p.name}");
                foreach (var p in new[] { blue1, blue2 }) AssertSpawnedCleanly(p, blueService, $"round {round} {p.name}");
                Assert.AreNotSame(red1.LastSpawnPlatform, red2.LastSpawnPlatform, $"round {round}: the two reds on different platforms");
                Assert.AreNotSame(blue1.LastSpawnPlatform, blue2.LastSpawnPlatform, $"round {round}: the two blues on different platforms");
                for (int i = 0; i < all.Length; i++)
                    for (int j = i + 1; j < all.Length; j++)
                    {
                        var a = all[i].transform.position; var b = all[j].transform.position;
                        Assert.Greater(new Vector2(a.x - b.x, a.z - b.z).magnitude, 0.9f, $"round {round}: {all[i].name} and {all[j].name} overlap");
                    }
                foreach (var p in all) used.Add(p.LastSpawnPlatform);
            }
            Report($"4 players x 10 simultaneous rounds: {used.Count} distinct platforms used, never shared, never the other team's, never inside anything");
            // 2026-12-13: random platform (was: least recently used, 40 distinct); spread over many, both teams
            Assert.GreaterOrEqual(used.Count, 16, "random: spread over many platforms (about 25 expected)");
            Assert.IsTrue(used.Any(p => p.Team == Team.Red) && used.Any(p => p.Team == Team.Blue));
        }

        /// <summary>A bare IRespawnTarget that records what the service had reserved when it granted the spawn.</summary>
        sealed class RecordingTarget : IRespawnTarget
        {
            public RespawnService Service;
            public GameObject Go;
            public bool ReservedWhenGranted;
            public SpawnPlatform Granted;
            public ulong PlayerId => 9001;
            public Team Team => Team.Red;
            public Transform Root => Go.transform;
            public Vector3 CapsuleCenter => new(0f, 0.9f, 0f);
            public float CapsuleHeight => 1.8f;
            public float CapsuleRadius => 0.45f;
            public void OnSpawnGranted(Vector3 feet, Quaternion rotation, SpawnPlatform platform)
            {
                ReservedWhenGranted = Service.TryGetReservation(PlayerId, out var r) && r == platform;
                Granted = platform;
                Go.transform.SetPositionAndRotation(feet, rotation);
            }
            public void OnSpawnWaiting() { }
            public void OnNoSpawnsLeft() { }
        }

        [UnityTest]
        public IEnumerator ReservationIsMadeBeforePlacing_AndKeptWhileThePlayerStaysOnThePlatform()
        {
            yield return Load();
            var probe = new RecordingTarget { Service = redService, Go = new GameObject("Recording_Target") };
            Assert.AreEqual(RespawnResult.Spawned, redService.RequestRespawn(probe));
            Assert.IsTrue(probe.ReservedWhenGranted, "the platform was already reserved when the player was placed");
            redService.CancelRequest(probe);
            Assert.IsFalse(redService.IsReserved(probe.Granted), "cancelling frees it");
            Object.Destroy(probe.Go);

            yield return FallTogether(red1);
            var p = red1.LastSpawnPlatform;
            yield return WaitGame(2.5f);                       // well past one second, still standing on it
            Assert.IsTrue(redService.TryGetReservation(Id(red1), out var held) && held == p, "kept while it stays on the platform");
            Assert.IsTrue(redService.IsReserved(p));

            // Walks off: the reservation is released.
            var cc = red1.GetComponent<CharacterController>();
            cc.enabled = false;
            red1.transform.position = p.transform.position + new Vector3(0f, 0.25f, 0f) + (Vector3.zero - p.transform.position).normalized * 4f;
            cc.enabled = true;
            yield return null; yield return null;
            Report($"Leaving {p.name}: reserved {redService.IsReserved(p)}");
            Assert.IsFalse(redService.IsReserved(p), "released once the player left the platform");
        }

        [UnityTest]
        public IEnumerator BlastOnAReservedPlatform_TakesItOutOfServiceAtOnce_AndReleasesTheReservation()
        {
            yield return Load();
            yield return FallTogether(red1);
            var p = red1.LastSpawnPlatform;
            Assert.IsTrue(redService.IsReserved(p));
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            explosions.Detonate(p.transform.position + new Vector3(1.6f, 0.4f, 0f));   // beside the platform
            // Same frame, before any physics step:
            Report($"Blast on {p.name}: state {p.State}, reserved {redService.IsReserved(p)}, at rest {p.IsAtRest}");
            Assert.AreEqual(SpawnState.Unavailable, p.State, "out of service at once (the impulse is not in its velocity yet)");
            Assert.IsFalse(redService.IsReserved(p), "its reservation is released");

            // A player respawning right after never gets it.
            yield return FallTogether(red2);
            Assert.AreNotSame(p, red2.LastSpawnPlatform);
            AssertSpawnedCleanly(red2, redService, "after the blast");
        }

        [UnityTest]
        public IEnumerator ReservedPlatformFallsIntoTheVoid_ItsReservationIsReleased()
        {
            yield return Load();
            yield return FallTogether(red1);
            var p = red1.LastSpawnPlatform;
            Assert.IsTrue(redService.IsReserved(p));
            Teleport(p, new Vector3(300f, -60f, 0f), disturb: false);   // straight below killY, no other notice
            yield return new WaitForFixedUpdate();                        // its own check: crossed killY -> Lost
            Report($"{p.name} fell into the void: {p.State}, reserved {redService.IsReserved(p)}");
            Assert.AreEqual(SpawnState.Lost, p.State);
            Assert.IsFalse(redService.IsReserved(p), "a lost platform holds no reservation");
            Assert.IsFalse(redService.TryGetReservation(Id(red1), out _));
        }

        [UnityTest]
        public IEnumerator NoPlatformAvailable_BothWait_ThenTheyAreServedInArrivalOrder_WithoutStarvation()
        {
            yield return Load();
            var last = redRegistry.All.Single(p => p.Level == 2 && p.Corner == 1);
            yield return LoseAll(redRegistry.All.Where(p => p != last));
            Unsettle(last);
            Assert.AreEqual(SpawnState.Unavailable, last.State);

            yield return FallTogether(red1);                 // first to ask
            yield return FallTogether(red2);                 // one frame later
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, red1.State);
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, red2.State);
            Assert.AreEqual(0, redService.QueuePosition(Id(red1)));
            Assert.AreEqual(1, redService.QueuePosition(Id(red2)));

            float t0 = Time.time;
            while (Time.time - t0 < 5f && red1.State != PrototypePlayerController.LifeState.Active && red2.State != PrototypePlayerController.LifeState.Active) yield return null;
            Report($"Waiting: first served after {Time.time - t0:0.00} s: red1 {red1.State}, red2 {red2.State}");
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, red1.State, "the one waiting longest goes first");
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, red2.State, "the only platform is red 1's now");
            AssertSpawnedCleanly(red1, redService, "first served");

            // They keep falling: each time the platform is freed, the one waiting goes next.
            var order = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                var active = red1.State == PrototypePlayerController.LifeState.Active ? red1 : red2;
                var waiting = active == red1 ? red2 : red1;
                yield return FallTogether(active);           // frees the platform, rejoins the end of the line
                Assert.AreEqual(PrototypePlayerController.LifeState.Active, waiting.State, $"step {i}: {waiting.name} was waiting first");
                Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, active.State);
                AssertSpawnedCleanly(waiting, redService, $"step {i}");
                order.Add(waiting.name);
            }
            Report($"Alternation with one platform: {string.Join(" -> ", order)}");
            CollectionAssert.AreEqual(new[] { "Red_2", "Red_1", "Red_2", "Red_1" }, order, "no one is skipped");
        }

        [UnityTest]
        public IEnumerator APlayerCancels_TheOtherTakesTheFreedPlatform()
        {
            yield return Load();
            var last = redRegistry.All.Single(p => p.Level == 3 && p.Corner == 2);
            yield return LoseAll(redRegistry.All.Where(p => p != last));
            yield return FallTogether(red1);
            Assert.AreSame(last, red1.LastSpawnPlatform);
            yield return FallTogether(red2);
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, red2.State, "its only platform is held by red 1");

            red1.gameObject.SetActive(false);                // red 1 leaves the game: cancels and frees its platform
            Assert.IsFalse(redService.IsReserved(last), "freed at once");
            float t0 = Time.time;
            while (Time.time - t0 < 1f && red2.State != PrototypePlayerController.LifeState.Active) yield return null;
            Report($"Cancel: red 2 served after {Time.time - t0:0.00} s on {red2.LastSpawnPlatform?.name}");
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, red2.State);
            Assert.AreSame(last, red2.LastSpawnPlatform);
            AssertSpawnedCleanly(red2, redService, "after the cancel");

            // A waiting request can be cancelled too: it leaves the line and the next one moves up.
            var blueLast = blueRegistry.All.Single(p => p.Level == 3 && p.Corner == 2);
            yield return LoseAll(blueRegistry.All.Where(p => p != blueLast));
            Unsettle(blueLast);
            yield return FallTogether(blue1);
            yield return FallTogether(blue2);
            Assert.AreEqual(0, blueService.QueuePosition(Id(blue1)));
            Assert.AreEqual(1, blueService.QueuePosition(Id(blue2)));
            blue1.gameObject.SetActive(false);               // cancels while waiting
            Assert.IsFalse(blueService.IsQueued(Id(blue1)));
            Assert.AreEqual(0, blueService.QueuePosition(Id(blue2)), "the next one moves up");
            t0 = Time.time;
            while (Time.time - t0 < 5f && blue2.State != PrototypePlayerController.LifeState.Active) yield return null;
            Report($"Cancel while waiting: blue 2 served after {Time.time - t0:0.00} s on {blue2.LastSpawnPlatform?.name}");
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, blue2.State);
            Assert.AreSame(blueLast, blue2.LastSpawnPlatform);
            AssertSpawnedCleanly(blue2, blueService, "after the waiting cancel");
        }

        [UnityTest]
        public IEnumerator AllRedPlatformsLost_RedPlayersGetNoneLeft_BlueTeamUnaffected()
        {
            yield return Load();
            int redOut = 0, blueOut = 0, red1Events = 0, red2Events = 0;
            redService.TeamOutOfSpawns += t => redOut++;
            blueService.TeamOutOfSpawns += t => blueOut++;
            red1.RespawnImpossible += _ => red1Events++;
            red2.RespawnImpossible += _ => red2Events++;

            // Both reds waiting in the line when the last red platform is lost.
            var last = redRegistry.All.Single(p => p.Level == 1 && p.Corner == 0);
            yield return LoseAll(redRegistry.All.Where(p => p != last));
            Unsettle(last);
            yield return FallTogether(red1, red2);
            Assert.AreEqual(2, redService.QueueCount(Team.Red));
            yield return LoseAll(new[] { last });
            yield return WaitGame(0.5f);

            Report($"Red out of spawns: red1 {red1.State}, red2 {red2.State}, events {redOut}/{red1Events}/{red2Events}; blue out {blueOut}");
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, red1.State);
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, red2.State);
            Assert.AreEqual(1, redOut, "the team event once");
            Assert.AreEqual(1, red1Events); Assert.AreEqual(1, red2Events);
            Assert.AreEqual(0, redService.QueueCount(Team.Red));

            // A later fall of a red player: still NoneLeft, still one event.
            yield return FallTogether(red1);
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, red1.State);
            Assert.AreEqual(1, red1Events);

            // Blue keeps working, both players, on different blue platforms.
            for (int round = 0; round < 3; round++)
            {
                yield return FallTogether(blue1, blue2);
                AssertSpawnedCleanly(blue1, blueService, $"blue round {round}");
                AssertSpawnedCleanly(blue2, blueService, $"blue round {round}");
                Assert.AreNotSame(blue1.LastSpawnPlatform, blue2.LastSpawnPlatform);
            }
            Assert.AreEqual(0, blueOut);
            Assert.AreEqual(28, blueRegistry.CountNotLost(Team.Blue));
        }
    }
}
