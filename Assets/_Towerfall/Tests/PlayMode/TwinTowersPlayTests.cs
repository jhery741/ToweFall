using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Player;
using Towerfall.Spawners;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// TwinTowers_Lab.unity in Play Mode: each team respawns only on its own platforms, explosions and
    /// collapses on one tower never touch the other, and losing one team's platforms leaves the other working.
    /// </summary>
    public class TwinTowersPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Lab.unity";
        const string Log = "Logs/TwinTowers.txt";

        DestructionAuthority authority;
        StructureScan scan;
        PrototypePlayerController redPlayer, bluePlayer;
        SpawnRegistry redRegistry, blueRegistry;
        RespawnService redService, blueService;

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
            authority = Object.FindAnyObjectByType<DestructionAuthority>();
            scan = authority.Scan;
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var red = roots.First(g => g.name == "Red_Spawners");
            var blue = roots.First(g => g.name == "Blue_Spawners");
            redRegistry = red.GetComponent<SpawnRegistry>();
            blueRegistry = blue.GetComponent<SpawnRegistry>();
            redService = red.GetComponent<RespawnService>();
            blueService = blue.GetComponent<RespawnService>();
            redPlayer = Object.FindAnyObjectByType<PrototypePlayerController>();

            // A local blue test player (no camera, so no second audio listener), on the blue service.
            var go = new GameObject("Blue_Test_Player") { layer = LayerMask.NameToLayer("Player") };
            go.SetActive(false);
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.4f; cc.center = new Vector3(0f, 0.9f, 0f); cc.stepOffset = 0.55f;
            go.AddComponent<TeamMember>().Team = Team.Blue;
            bluePlayer = go.AddComponent<PrototypePlayerController>();
            bluePlayer.RespawnService = blueService;
            go.transform.position = new Vector3(0f, 0.55f, -85f);   // inside the blue entrance
            go.SetActive(true);
            TestInputIsolation.Begin();   // both players read the same actions: no real keyboard/mouse during the test

            float t0 = Time.time;
            while (Time.time - t0 < 2f) yield return null;
            Assert.AreEqual(28, redRegistry.Count(Team.Red, SpawnState.Available));
            Assert.AreEqual(28, blueRegistry.Count(Team.Blue, SpawnState.Available));
        }

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Log, text + "\n");
            TestContext.WriteLine(text);
        }

        static IEnumerator Fall(PrototypePlayerController p)
        {
            var cc = p.GetComponent<CharacterController>();
            cc.enabled = false;
            p.transform.position = new Vector3(200f, -45f, 0f);
            cc.enabled = true;
            // Returns in the frame the respawn is handled, so position checks see the placement itself.
            for (int frames = 0; frames < 5; frames++)
            {
                yield return null;
                if (p.transform.position.y >= -40f || p.State != PrototypePlayerController.LifeState.Active) yield break;
            }
            Assert.Fail("The player's Update never handled the fall.");
        }

        static IEnumerator WaitGame(float s)
        {
            float t0 = Time.time;
            while (Time.time - t0 < s) yield return null;
        }

        [UnityTest]
        public IEnumerator EachTeam_RespawnsOnlyOnItsOwnPlatforms_FacingItsOwnTower()
        {
            yield return Load();
            for (int i = 0; i < 30; i++)
            {
                yield return Fall(redPlayer);
                yield return Fall(bluePlayer);
                Assert.AreEqual(Team.Red, redPlayer.LastSpawnPlatform.Team);
                Assert.IsTrue(redPlayer.LastSpawnPlatform.transform.IsChildOf(redRegistry.transform));
                Assert.AreEqual(Team.Blue, bluePlayer.LastSpawnPlatform.Team);
                Assert.IsTrue(bluePlayer.LastSpawnPlatform.transform.IsChildOf(blueRegistry.transform));
                Assert.Less(Vector3.Distance(bluePlayer.transform.position, RespawnService.StandPoint(bluePlayer.LastSpawnPlatform)), 0.1f);
                var toBlueCentre = new Vector3(0f - bluePlayer.transform.position.x, 0f, -90f - bluePlayer.transform.position.z).normalized;
                Assert.Greater(Vector3.Dot(bluePlayer.transform.forward, toBlueCentre), 0.99f, "blue players face the blue tower centre");
            }
            Report($"30 + 30 respawns: red always on red platforms, blue always on blue platforms (last blue: {bluePlayer.LastSpawnPlatform.name})");
        }

        /// <summary>Every push applied by any spawn physics system, with the system that applied it.</summary>
        System.Collections.Generic.List<(SpawnPlatformPhysics system, SpawnPlatform platform, Vector3 impulse)> RecordPushes()
        {
            var pushes = new System.Collections.Generic.List<(SpawnPlatformPhysics, SpawnPlatform, Vector3)>();
            foreach (var s in Object.FindObjectsByType<SpawnPlatformPhysics>())
            {
                var system = s;
                system.Pushed += (p, j) => pushes.Add((system, p, j));
            }
            return pushes;
        }

        [UnityTest]
        public IEnumerator Explosion_AtTheBlueTower_PushesBlueSpawners_AndNeverTouchesRed()
        {
            yield return Load();
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            var pushes = RecordPushes();
            var target = blueRegistry.All.Single(p => p.Level == 3 && p.Corner == 0);
            var start = target.transform.position;
            explosions.Detonate(start + target.transform.forward * -1.35f);   // beside it, inside the blue tower
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            var v0 = target.Body.linearVelocity;
            // Single impulse expected: 7 m/s * (1 - 0.15 / 3.5) = 6.70 m/s along the push direction.
            Assert.AreEqual(1, pushes.Count(x => x.platform == target), "exactly one push for this explosion");
            Assert.IsTrue(pushes.All(x => x.system.gameObject.name == "Blue_Spawners" && x.platform.Team == Team.Blue), "only the blue system, only blue platforms");
            Assert.AreEqual(6.70f, pushes.Single(x => x.platform == target).impulse.magnitude / target.Body.mass, 0.05f, "impulse of a single push");
            Assert.AreEqual(6.70f, v0.magnitude, 0.8f, $"velocity right after the push: {v0} (a double push gave 13.3)");
            yield return WaitGame(3f);
            var moved = target.transform.position - start;
            int redDamaged = Enumerable.Range(0, scan.Pieces.Length).Count(i => scan.Pieces[i].Region == StructureRegion.RedIsland && !scan.Graph.IsIntact(i));
            int blueDestroyed = Enumerable.Range(0, scan.Pieces.Length).Count(i => scan.Pieces[i].Region == StructureRegion.BlueIsland && !scan.Graph.IsIntact(i));
            Report($"Blast in the blue tower: blue platform moved {new Vector2(moved.x, moved.z).magnitude:0.00}, blue pieces destroyed {blueDestroyed}, red pieces affected {redDamaged}");
            Assert.Greater(new Vector2(moved.x, moved.z).magnitude, 2f, "controlled scenario: 2 to 5 units");
            Assert.Less(new Vector2(moved.x, moved.z).magnitude, 5f, "controlled scenario: 2 to 5 units");
            Assert.AreEqual(0, redDamaged);
            Assert.IsTrue(redRegistry.All.All(p => p.State == SpawnState.Available), "Red platforms unaffected.");
        }

        [UnityTest]
        public IEnumerator MixedTeams_InOneBlast_EachPlatformPushedOnce_ByItsOwnTeamSystemOnly()
        {
            yield return Load();
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            var blueP = blueRegistry.All.Single(p => p.Level == 3 && p.Corner == 0);
            var redP = redRegistry.All.Single(p => p.Level == 1 && p.Corner == 0);
            // Bring a red platform onto the blue floor 3, 0.6 beside the blue one (same height).
            var at = blueP.transform.position + new Vector3(-3f, 0f, 0f);
            redP.Body.position = at; redP.transform.position = at;
            redP.Body.linearVelocity = Vector3.zero; redP.Disturb();
            yield return WaitGame(1.5f);

            var pushes = RecordPushes();
            explosions.Detonate(blueP.transform.position + new Vector3(-1.5f, 0f, 0f));   // between them, 0.3 from each face
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            var pb = pushes.Where(x => x.platform == blueP).ToList();
            var pr = pushes.Where(x => x.platform == redP).ToList();
            Report($"Mixed blast: blue pushed {pb.Count}x by {string.Join(",", pb.Select(x => x.system.name))}, " +
                   $"red pushed {pr.Count}x by {string.Join(",", pr.Select(x => x.system.name))}; v blue {blueP.Body.linearVelocity.magnitude:0.00}, v red {redP.Body.linearVelocity.magnitude:0.00}");
            Assert.AreEqual(1, pb.Count, "blue platform: one push");
            Assert.AreEqual("Blue_Spawners", pb[0].system.gameObject.name, "pushed by the blue system only");
            Assert.AreEqual(1, pr.Count, "red platform: one push");
            Assert.AreEqual("Red_Spawners", pr[0].system.gameObject.name, "pushed by the red system only");
            float expected = 7f * (1f - 0.3f / 3.5f);   // 6.40 m/s, both 0.3 from the blast
            Assert.AreEqual(expected, pb[0].impulse.magnitude / blueP.Body.mass, 0.05f);
            Assert.AreEqual(expected, pr[0].impulse.magnitude / redP.Body.mass, 0.05f);
            Assert.AreEqual(expected, blueP.Body.linearVelocity.magnitude, 0.8f, "single impulse, not doubled");
            Assert.AreEqual(expected, redP.Body.linearVelocity.magnitude, 0.8f, "single impulse, not doubled");
        }

        [UnityTest]
        public IEnumerator RedIslandFalls_BlueTowerAndBlueRespawnKeepWorking()
        {
            yield return Load();
            int noSpawnEvents = 0;
            redPlayer.RespawnImpossible += _ => noSpawnEvents++;
            foreach (int i in Enumerable.Range(0, scan.Pieces.Length).Where(i => scan.Pieces[i].Anchor && scan.Pieces[i].Region == StructureRegion.RedIsland))
                authority.DestroyNode(i);
            float t0 = Time.time;
            while (Time.time - t0 < 8f && redRegistry.CountNotLost(Team.Red) > 0) yield return null;
            Report($"Red island dropped: red platforms not lost {redRegistry.CountNotLost(Team.Red)} after {Time.time - t0:0.0} s, blue available {blueRegistry.Count(Team.Blue, SpawnState.Available)}");

            Assert.AreEqual(0, redRegistry.CountNotLost(Team.Red), "The red platforms fell with their island and crossed killY.");
            Assert.IsTrue(Enumerable.Range(0, scan.Pieces.Length).Where(i => scan.Pieces[i].Region == StructureRegion.BlueIsland).All(scan.Graph.IsIntact));
            yield return WaitGame(1f);
            Assert.AreEqual(28, blueRegistry.Count(Team.Blue, SpawnState.Available));

            yield return Fall(bluePlayer);
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, bluePlayer.State);
            Assert.AreEqual(Team.Blue, bluePlayer.LastSpawnPlatform.Team);
            yield return Fall(redPlayer);
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, redPlayer.State, "Red cannot respawn on blue platforms.");
            Assert.AreEqual(1, noSpawnEvents);
        }

        [UnityTest]
        public IEnumerator AllBluePlatformsLost_RedStillRespawns_BlueCannot()
        {
            yield return Load();
            int k = 0;
            foreach (var p in blueRegistry.All)
            {
                var rb = p.Body;
                var pos = new Vector3(300f + 4f * k++, -60f, 0f);
                rb.position = pos; p.transform.position = pos; rb.linearVelocity = Vector3.zero; p.Disturb();
            }
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(0, blueRegistry.CountNotLost(Team.Blue));
            Assert.AreEqual(28, redRegistry.CountNotLost(Team.Red));

            yield return Fall(bluePlayer);
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, bluePlayer.State);
            yield return Fall(redPlayer);
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, redPlayer.State);
            Assert.AreEqual(Team.Red, redPlayer.LastSpawnPlatform.Team);
        }
    }
}
