using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    /// Local respawn on the red tower spawn platforms (RedTower_Lab.unity) and the original respawn
    /// of Destruction_Prototype.unity (no RespawnService).
    /// </summary>
    public class RespawnPlayTests
    {
        const string Lab = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
        const string Prototype = "Assets/_Towerfall/Scenes/Destruction_Prototype.unity";
        const string Log = "Logs/Respawn.txt";

        PrototypePlayerController player;
        RespawnService service;
        SpawnRegistry registry;
        DestructionAuthority authority;

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            TestInputIsolation.End();
        }

        IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            player = Object.FindAnyObjectByType<PrototypePlayerController>();
            service = Object.FindAnyObjectByType<RespawnService>();
            registry = Object.FindAnyObjectByType<SpawnRegistry>();
            authority = Object.FindAnyObjectByType<DestructionAuthority>();
            Assert.IsNotNull(player);
            TestInputIsolation.Begin();   // the real keyboard/mouse must not move the player during the test
        }

        IEnumerator LoadLab()
        {
            yield return Load(Lab);
            Assert.IsNotNull(service);
            yield return WaitGame(2f);   // every platform settles and becomes available
            Assert.AreEqual(28, registry.Count(Team.Red, SpawnState.Available));
        }

        static IEnumerator WaitGame(float seconds)
        {
            float t0 = Time.time;
            while (Time.time - t0 < seconds) yield return null;
        }

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Log, text + "\n");
            TestContext.WriteLine(text);
        }

        /// <summary>
        /// The player falls out of the map: it crosses killY and its own Update respawns it. Returns in
        /// the very frame the respawn is handled (placement is the last thing that Update does), so the
        /// checks that follow see the placement itself, before any later frame can move the player.
        /// </summary>
        IEnumerator Fall()
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = new Vector3(60f, -45f, 0f);
            cc.enabled = true;
            yield return WaitForRespawnHandled(player);
        }

        /// <summary>Waits until the player's Update has handled the fall (placed, waiting or out of spawns).</summary>
        static IEnumerator WaitForRespawnHandled(PrototypePlayerController p)
        {
            for (int frames = 0; frames < 5; frames++)
            {
                yield return null;
                if (p.transform.position.y >= -40f || p.State != PrototypePlayerController.LifeState.Active) yield break;
            }
            Assert.Fail("The player's Update never handled the fall.");
        }

        static void Teleport(SpawnPlatform p, Vector3 position, Quaternion rotation)
        {
            var rb = p.Body;
            rb.position = position;
            rb.rotation = rotation;
            p.transform.SetPositionAndRotation(position, rotation);
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            p.Disturb();
            Physics.SyncTransforms();
        }

        /// <summary>Drops platforms into the void: they are lost when they cross killY (real path).</summary>
        static IEnumerator LoseAll(IEnumerable<SpawnPlatform> platforms)
        {
            int k = 0;
            foreach (var p in platforms) Teleport(p, new Vector3(100f + 4f * k++, -60f, 0f), Quaternion.identity);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        void AssertStandingOn(SpawnPlatform p, string context)
        {
            Assert.IsNotNull(p, context);
            Assert.AreEqual(Team.Red, p.Team);
            var expected = RespawnService.StandPoint(p);
            Assert.Less(Vector3.Distance(player.transform.position, expected), 0.1f, $"{context}: placed on the platform top");
            Assert.IsTrue(service.HasRoomForPlayer(player.transform.position, player.gameObject, p), $"{context}: nothing overlaps the player");
            var toCentre = new Vector3(-player.transform.position.x, 0f, -player.transform.position.z).normalized;   // tower centre = world origin
            Assert.Greater(Vector3.Dot(player.transform.forward, toCentre), 0.99f, $"{context}: facing the tower centre");
        }

        // ------------------------------------------------------------------------- basics

        [UnityTest]
        public IEnumerator Fall_RespawnsOnAnAvailablePlatform_OnTop_FacingTheCentre()
        {
            yield return LoadLab();
            yield return Fall();
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State);
            var p = player.LastSpawnPlatform;
            Assert.AreEqual(SpawnState.Available, p.State);
            AssertStandingOn(p, "first respawn");
            Report($"Respawn: {p.name} (random), player at {player.transform.position}");
            yield return WaitGame(1f);
            Assert.Less(Vector3.Distance(player.transform.position, RespawnService.StandPoint(p)), 0.15f, "It stays standing on it.");
        }

        [UnityTest]
        public IEnumerator Selection_IsRandom_NeverTwiceInARow_AndReachesEveryFloor()
        {
            // 2026-12-13 (user's request): the respawn platform is random among the available ones (it used to be the
            // least recently used, always starting with the first in order: the bottom floor)
            yield return LoadLab();
            var used = new List<SpawnPlatform>();
            for (int i = 0; i < 29; i++)
            {
                yield return Fall();
                used.Add(player.LastSpawnPlatform);
                AssertStandingOn(player.LastSpawnPlatform, $"respawn {i}");
                if (i > 0) Assert.AreNotSame(used[i - 1], used[i], $"respawn {i}: not twice in a row on the same platform");
            }
            int distinct = used.Distinct().Count(), floors = used.Select(p => p.Level).Distinct().Count();
            int allFloors = registry.All.Select(p => p.Level).Distinct().Count();
            Report($"Selection: 29 respawns, {distinct} distinct platforms, floors {string.Join(",", used.Select(p => p.Level))}");
            Assert.GreaterOrEqual(distinct, 12, "spread over many platforms (about 18 expected of 28)");
            Assert.GreaterOrEqual(floors, Mathf.Min(allFloors, 4), "on several floors, not always the bottom one");
        }

        // ------------------------------------------------------------------- invalid ones

        [UnityTest]
        public IEnumerator NeverOnALost_MovingOrOverturnedPlatform()
        {
            yield return LoadLab();
            var all = registry.All.ToList();
            var moving = all.Single(p => p.Level == 1 && p.Corner == 1);
            var overturned = all.Single(p => p.Level == 2 && p.Corner == 1);
            var good = all.Single(p => p.Level == 3 && p.Corner == 3);
            yield return LoseAll(all.Where(p => p != moving && p != overturned && p != good));

            Teleport(overturned, overturned.transform.position + Vector3.up * 0.25f, Quaternion.Euler(180f, 0f, 0f));
            yield return WaitGame(2f);
            for (int i = 0; i < 6; i++)
            {
                moving.Body.AddForce(new Vector3(0f, 0f, 2.5f) * moving.Body.mass, ForceMode.Impulse);
                moving.Disturb();
                yield return new WaitForFixedUpdate();
                yield return Fall();
                Assert.AreSame(good, player.LastSpawnPlatform, $"respawn {i}: only the valid platform may be used");
                Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State);
            }
            Assert.AreEqual(SpawnState.Unavailable, overturned.State);
            Assert.AreEqual(25, registry.Count(Team.Red, SpawnState.Lost));
        }

        // ------------------------------------------------------------- progressive loss

        [UnityTest]
        public IEnumerator ProgressiveLoss_DownToOne_AlwaysRespawnsOnAPlatformLeft()
        {
            yield return LoadLab();
            var remaining = registry.All.ToList();
            for (int lost = 0; lost < 27; lost++)
            {
                var victim = remaining[0];
                remaining.RemoveAt(0);
                yield return LoseAll(new[] { victim });
                Assert.AreEqual(SpawnState.Lost, victim.State);
                Assert.AreEqual(28 - lost - 1, registry.CountNotLost(Team.Red));
                yield return Fall();
                Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State, $"after losing {lost + 1}");
                CollectionAssert.Contains(remaining, player.LastSpawnPlatform);
                AssertStandingOn(player.LastSpawnPlatform, $"after losing {lost + 1}");
            }
            // Only one left: every respawn uses it.
            for (int i = 0; i < 3; i++)
            {
                yield return Fall();
                Assert.AreSame(remaining[0], player.LastSpawnPlatform);
            }
            Report($"Progressive loss: 27 lost one by one, last one {remaining[0].name} used 3 more times");
        }

        // ---------------------------------------------------------------------- waiting

        [UnityTest]
        public IEnumerator AllTemporarilyUnavailable_PlayerWaits_ThenRespawnsWhenOneSettles()
        {
            yield return LoadLab();
            bool outOfSpawns = false;
            service.TeamOutOfSpawns += _ => outOfSpawns = true;
            var last = registry.All.Single(p => p.Level == 1 && p.Corner == 0);
            yield return LoseAll(registry.All.Where(p => p != last));

            last.Body.AddForce(new Vector3(0f, 0.5f, 3f) * last.Body.mass, ForceMode.Impulse);
            last.Disturb();
            yield return new WaitForFixedUpdate();
            yield return Fall();
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, player.State, "No platform usable right now: wait.");
            var waitingAt = player.transform.position;
            float t0 = Time.time;
            while (Time.time - t0 < 5f && player.State != PrototypePlayerController.LifeState.Active) yield return null;
            Report($"Waiting: respawned after {Time.time - t0:0.00} s on {player.LastSpawnPlatform?.name}");
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State);
            Assert.AreSame(last, player.LastSpawnPlatform);
            AssertStandingOn(last, "after waiting");
            Assert.IsFalse(outOfSpawns, "The team is not out of spawns while a platform is recoverable.");
            Assert.AreNotEqual(waitingAt, player.transform.position);
        }

        [UnityTest]
        public IEnumerator NoRoomForThePlayer_Waits_UntilThePlatformIsClear()
        {
            yield return LoadLab();
            var last = registry.All.Single(p => p.Level == 4 && p.Corner == 2);
            yield return LoseAll(registry.All.Where(p => p != last));
            yield return WaitGame(1f);

            // Another "player" (capsule on the Player layer) stands on the only platform.
            var other = new GameObject("Other_Player") { layer = LayerMask.NameToLayer("Player") };
            var cap = other.AddComponent<CapsuleCollider>();
            cap.height = 1.8f; cap.radius = 0.4f; cap.center = new Vector3(0f, 0.9f, 0f);
            other.transform.position = RespawnService.StandPoint(last);
            Physics.SyncTransforms();
            Assert.AreEqual(SpawnState.Available, last.State, "The platform itself is fine.");

            yield return Fall();
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, player.State, "Occupied: no room for the player.");
            yield return WaitGame(1f);
            Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, player.State);

            Object.Destroy(other);
            // Checked in the frame the retry places the player (at most 0.6 s: retried every 0.25 s).
            float t0 = Time.time;
            while (Time.time - t0 < 0.6f && player.State != PrototypePlayerController.LifeState.Active) yield return null;
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State, "Retried every 0.25 s.");
            AssertStandingOn(last, "after the platform was cleared");
        }

        // -------------------------------------------------------------------- none left

        [UnityTest]
        public IEnumerator AllLost_NoRespawn_ControlDisabled_EventRaised()
        {
            yield return LoadLab();
            int teamEvents = 0, playerEvents = 0;
            service.TeamOutOfSpawns += t => { if (t == Team.Red) teamEvents++; };
            player.RespawnImpossible += _ => playerEvents++;
            yield return LoseAll(registry.All);
            Assert.AreEqual(1, teamEvents, "Raised once, when the last platform was lost.");

            yield return Fall();
            Assert.AreEqual(PrototypePlayerController.LifeState.NoSpawnsLeft, player.State);
            Assert.AreEqual(1, playerEvents);
            var fallenAt = player.transform.position;
            player.Respawn();                         // ignored
            yield return WaitGame(1f);
            Assert.AreEqual(fallenAt, player.transform.position, "Kept where it fell, without control.");
            Assert.AreEqual(1, playerEvents, "The event is raised once.");
        }

        // --------------------------------------------------------------- stacked platforms

        [UnityTest]
        public IEnumerator StackedOnADirectlySupportedPlatform_UpperUsable_LowerBlocked_PlayerSpawnsOnTop()
        {
            yield return LoadLab();
            var upper = registry.All.Single(p => p.Level == 2 && p.Corner == 0);
            var lower = registry.All.Single(p => p.Level == 1 && p.Corner == 0);
            Teleport(upper, lower.transform.position + Vector3.up * 0.42f, Quaternion.identity);   // aligned on top
            yield return WaitGame(2.5f);
            Report($"Controlled stack: upper {upper.State} (stacked {upper.IsStacked}, support {upper.SupportHits()}), lower {lower.State} (room {lower.HasRoomAbove()})");
            Assert.IsTrue(upper.IsStacked);
            Assert.AreEqual(SpawnState.Available, upper.State, "Verified indirect support: usable.");
            Assert.AreEqual(SpawnState.Unavailable, lower.State, "No room above the lower one.");

            yield return LoseAll(registry.All.Where(p => p != upper && p != lower));
            yield return Fall();
            Assert.AreSame(upper, player.LastSpawnPlatform);
            AssertStandingOn(upper, "on the stacked platform");
        }

        [UnityTest]
        public IEnumerator FloorDestroyed_PlatformFallsOntoTheOneBelow_AndFollowsTheRules()
        {
            yield return LoadLab();
            var upper = registry.All.Single(p => p.Level == 2 && p.Corner == 0);
            var lower = registry.All.Single(p => p.Level == 1 && p.Corner == 0);
            var scan = authority.Scan;
            var pb = new Bounds(upper.transform.position, new Vector3(2.4f, 0.4f, 2.4f));
            var under = Enumerable.Range(0, scan.Pieces.Length).Where(i =>
            {
                var b = scan.Pieces[i].Bounds;
                return !scan.Pieces[i].Leaf && Mathf.Abs(b.max.y - (pb.min.y - 0.002f)) < 0.02f &&
                       b.min.x < pb.max.x && b.max.x > pb.min.x && b.min.z < pb.max.z && b.max.z > pb.min.z;
            }).ToArray();
            float y0 = upper.transform.position.y;
            foreach (int i in under) authority.DestroyNode(i);
            yield return WaitGame(5f);   // fall + debris cubes gone (~4 s)

            Report($"Real stack: upper {upper.transform.position} tilt {upper.Tilt:0} (stacked {upper.IsStacked}, support {upper.SupportHits()}, {upper.State}), " +
                   $"lower {lower.transform.position} ({lower.State}, room {lower.HasRoomAbove()})");
            Assert.Greater(y0 - upper.transform.position.y, 3f, "It fell (no floating).");
            Assert.AreNotEqual(SpawnState.Lost, upper.State);
            // Where it lands varies (cosmetic debris hits it while falling); whatever the outcome, the rules hold:
            if (upper.State == SpawnState.Available)
            {
                Assert.IsTrue(upper.IsValidNow(), "Available only while valid.");
                Assert.GreaterOrEqual(upper.SupportHits(), 3);
                Assert.LessOrEqual(upper.Tilt, 25f);
            }
            bool upperOnLower = upper.transform.position.y > lower.transform.position.y + 0.3f &&
                                Vector2.Distance(new Vector2(upper.transform.position.x, upper.transform.position.z),
                                                 new Vector2(lower.transform.position.x, lower.transform.position.z)) < 1.2f;
            if (upperOnLower) Assert.AreEqual(SpawnState.Unavailable, lower.State, "A platform with another on top has no room for a player.");

            // Respawn never picks an invalid one.
            yield return LoseAll(registry.All.Where(p => p != upper && p != lower));
            yield return Fall();
            if (player.State == PrototypePlayerController.LifeState.Active) AssertStandingOn(player.LastSpawnPlatform, "after the floor collapse");
            else Assert.AreEqual(PrototypePlayerController.LifeState.WaitingForSpawn, player.State, "No usable platform: waiting.");
        }

        [UnityTest]
        public IEnumerator Stacks_OnAnOverturnedPlatform_OrThreeHigh_AreNotUsable()
        {
            yield return LoadLab();
            var all = registry.All.ToList();
            // Open floor 1 area (local x 20, z 20 = world origin): no structure around.
            var a = all.Single(p => p.Level == 1 && p.Corner == 3);
            var b = all.Single(p => p.Level == 2 && p.Corner == 3);
            Teleport(a, new Vector3(0f, 0.75f, 0f), Quaternion.Euler(180f, 0f, 0f));   // overturned base
            Teleport(b, new Vector3(0f, 1.2f, 0f), Quaternion.identity);
            yield return WaitGame(2.5f);
            Assert.AreEqual(SpawnState.Unavailable, b.State, $"On an overturned platform (support {b.SupportHits()}).");
            Assert.IsFalse(b.IsStacked);

            // Three high, on the flat floor 6 hall (local 20, 20 is free there too).
            var c1 = all.Single(p => p.Level == 6 && p.Corner == 0);
            var c2 = all.Single(p => p.Level == 6 && p.Corner == 1);
            var c3 = all.Single(p => p.Level == 6 && p.Corner == 2);
            Teleport(c1, new Vector3(0f, 24.2f, 0f), Quaternion.identity);
            Teleport(c2, new Vector3(0f, 24.62f, 0f), Quaternion.identity);
            Teleport(c3, new Vector3(0f, 25.04f, 0f), Quaternion.identity);
            yield return WaitGame(3f);
            Report($"Three high: bottom {c1.State} (room {c1.HasRoomAbove()}), middle {c2.State} (stacked {c2.IsStacked}, room {c2.HasRoomAbove()}), " +
                   $"top {c3.State} (support {c3.SupportHits()})");
            Assert.AreEqual(SpawnState.Unavailable, c3.State, "A platform on a stacked platform is never supported.");
            Assert.Less(c3.SupportHits(), 3);
            Assert.AreEqual(SpawnState.Unavailable, c2.State, "Middle: no room above.");
            Assert.AreEqual(SpawnState.Unavailable, c1.State, "Bottom: no room above.");
        }

        // ---------------------------------------------------------------- compatibility

        [UnityTest]
        public IEnumerator DestructionPrototype_WithoutRespawnService_UsesTheStartPoint()
        {
            yield return Load(Prototype);
            Assert.IsNull(player.RespawnService);
            Assert.IsNull(service);
            var start = player.transform.position;
            yield return Fall();
            Assert.Less(Vector3.Distance(player.transform.position, start), 0.05f, "Original respawn at the start point.");
            Assert.AreEqual(PrototypePlayerController.LifeState.Active, player.State);
        }
    }
}
