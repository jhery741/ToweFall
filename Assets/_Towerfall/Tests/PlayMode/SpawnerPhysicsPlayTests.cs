using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Physics of the red tower spawn platforms in RedTower_Lab.unity: explosions push them, they
    /// never take damage, availability rules, killY loss, falling floors and detached sections.
    /// </summary>
    public class SpawnerPhysicsPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
        const string Log = "Logs/SpawnerPhysics.txt";
        static readonly Vector3 Offset = new(-20f, 0f, -20f);

        DestructionAuthority authority;
        ExplosionSystem explosions;
        SpawnRegistry registry;
        SpawnPlatformPhysics physics;
        StructureScan scan;

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            authority = Object.FindAnyObjectByType<DestructionAuthority>();
            explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            registry = Object.FindAnyObjectByType<SpawnRegistry>();
            physics = Object.FindAnyObjectByType<SpawnPlatformPhysics>();
            Assert.IsNotNull(authority);
            Assert.IsNotNull(registry);
            Assert.IsNotNull(physics);
            scan = authority.Scan;
            var player = GameObject.Find("Prototype_Player");
            if (player != null) player.SetActive(false);
        }

        SpawnPlatform Platform(int level, int corner) => registry.All.Single(p => p.Level == level && p.Corner == corner);

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Log, text + "\n");
            TestContext.WriteLine(text);
        }

        static IEnumerator WaitGame(float seconds)
        {
            float t0 = Time.time;
            while (Time.time - t0 < seconds) yield return null;
        }

        static void Teleport(SpawnPlatform p, Vector3 position, Quaternion rotation)
        {
            var rb = p.Body;
            rb.position = position;
            rb.rotation = rotation;
            p.transform.SetPositionAndRotation(position, rotation);
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            p.Disturb();
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------------------- setup

        [UnityTest]
        public IEnumerator AllPlatforms_BecomeAvailable_AfterSettling()
        {
            yield return LoadScene();
            yield return WaitGame(2f);
            var notReady = registry.All.Where(p => p.State != SpawnState.Available)
                                   .Select(p => $"{p.name}: {p.State} rest={p.IsAtRest} tilt={p.Tilt:0} support={p.SupportHits()} room={p.HasRoomAbove()}").ToArray();
            Assert.IsEmpty(notReady, string.Join("\n", notReady));
            Assert.AreEqual(28, registry.Count(Team.Red, SpawnState.Available));
        }

        // ---------------------------------------------------------------------- explosions

        [UnityTest]
        public IEnumerator BazookaRocket_PushesAPlatform_AndNeverDamagesIt()
        {
            yield return LoadScene();
            yield return WaitGame(1.5f);
            var pool = Object.FindAnyObjectByType<ProjectilePool>();
            var target = Platform(3, 0);   // floor 3, front-left
            Vector3 start = target.transform.position;
            int nodes = scan.Graph.NodeCount;

            // Rocket fired along -z at the platform's north face (pushes it towards the front wall, 7 units away).
            Vector3 origin = start + new Vector3(0f, 0.15f, 6f);
            Assert.IsTrue(pool.Fire(origin, (start + Vector3.up * 0.1f - origin).normalized, null));
            float t0 = Time.time;
            bool sawUnavailable = false;
            while (Time.time - t0 < 6f)
            {
                yield return null;
                if (target.State == SpawnState.Unavailable) sawUnavailable = true;
                if (Time.time - t0 > 1f && target.State == SpawnState.Available) break;
            }
            var moved = target.transform.position - start;
            Report($"Bazooka on floor 3 platform: moved {new Vector2(moved.x, moved.z).magnitude:0.00} horizontally, {moved.y:0.00} vertically, " +
                   $"tilt {target.Tilt:0} deg, state {target.State}, pushes {physics.PushesApplied}, blocks destroyed {authority.TotalDestroyed}");

            Assert.Greater(physics.PushesApplied, 0, "The explosion must push the platform.");
            Assert.Greater(new Vector2(moved.x, moved.z).magnitude, 1f, "One rocket must move it noticeably.");
            Assert.IsTrue(sawUnavailable, "Unavailable while it moves.");
            Assert.IsTrue(target.gameObject.activeInHierarchy, "Platforms never take damage.");
            Assert.AreEqual(nodes, scan.Graph.NodeCount);
        }

        [UnityTest]
        public IEnumerator DirectBlast_OnThePlatform_DoesNotDestroyIt()
        {
            yield return LoadScene();
            yield return WaitGame(1f);
            var target = Platform(7, 1);
            explosions.Detonate(target.SpawnPoint);
            yield return WaitGame(4f);
            Assert.IsTrue(target.gameObject.activeInHierarchy);
            Assert.AreNotEqual(SpawnState.Lost, target.State);
        }

        // -------------------------------------------------------------------- availability

        [UnityTest]
        public IEnumerator Moving_IsUnavailable_ThenAvailableAfterSettlingForThreeQuartersOfASecond()
        {
            yield return LoadScene();
            yield return WaitGame(1.5f);
            var target = Platform(2, 1);
            Assert.AreEqual(SpawnState.Available, target.State);
            target.Body.AddForce(new Vector3(0f, 1.5f, 4f) * target.Body.mass, ForceMode.Impulse);
            target.Disturb();
            yield return new WaitForFixedUpdate();
            yield return WaitGame(0.3f);
            Assert.AreEqual(SpawnState.Unavailable, target.State, "Unavailable while moving.");

            float restAt = -1f, availableAt = -1f, t0 = Time.time;
            while (Time.time - t0 < 6f && availableAt < 0f)
            {
                yield return new WaitForFixedUpdate();
                if (restAt < 0f && target.IsValidNow()) restAt = Time.time;
                if (!target.IsValidNow()) restAt = -1f;
                if (target.State == SpawnState.Available) availableAt = Time.time;
            }
            Report($"Settle: valid at {restAt - t0:0.00} s, available at {availableAt - t0:0.00} s (delay {availableAt - restAt:0.00} s)");
            Assert.Greater(availableAt, 0f, "It must become available again once stable on the floor.");
            Assert.GreaterOrEqual(availableAt - restAt, 0.75f - 0.25f, "Only after ~0.75 s of continuous stability.");
        }

        [UnityTest]
        public IEnumerator TiltedMoreThan25Degrees_IsUnavailable()
        {
            yield return LoadScene();
            yield return WaitGame(1f);
            var target = Platform(1, 2);
            // Held at 30 degrees (kinematic so it cannot fall back flat): at rest, but too tilted.
            target.Body.isKinematic = true;
            Teleport(target, target.transform.position + Vector3.up * 0.6f, Quaternion.Euler(30f, 0f, 0f));
            yield return WaitGame(1.5f);
            Assert.AreEqual(SpawnState.Unavailable, target.State);

            // Upside down on the floor, dynamic and at rest: still unavailable.
            target.Body.isKinematic = false;
            Teleport(target, target.transform.position + Vector3.up * 0.2f, Quaternion.Euler(180f, 0f, 0f));
            yield return WaitGame(3f);
            Assert.IsTrue(target.IsAtRest, "It rests upside down.");
            Assert.AreEqual(SpawnState.Unavailable, target.State);
        }

        [UnityTest]
        public IEnumerator OnABalcony_OutsideTheMainFloor_ItStaysUsable()
        {
            yield return LoadScene();
            yield return WaitGame(1f);
            var target = Platform(6, 0);
            // Floor 6 front balcony (local x 18..22, z -6..-3 inside the railing, surface 24).
            Teleport(target, new Vector3(20f, 24.25f, -4.5f) + Offset, Quaternion.identity);
            yield return WaitGame(2.5f);
            Assert.AreEqual(SpawnState.Available, target.State,
                            $"rest={target.IsAtRest} tilt={target.Tilt:0} support={target.SupportHits()} room={target.HasRoomAbove()}");
        }

        [UnityTest]
        public IEnumerator FallingIntoTheVoid_IsLostOnlyBelowKillY_AndNeverComesBack()
        {
            yield return LoadScene();
            yield return WaitGame(1f);
            var target = Platform(7, 3);
            Teleport(target, new Vector3(-60f, 20f, 0f), Quaternion.identity);   // far outside the island
            bool unavailableWhileFalling = false, lostAboveKillY = false;
            float t0 = Time.time;
            while (Time.time - t0 < 6f && target.State != SpawnState.Lost)
            {
                yield return new WaitForFixedUpdate();
                if (target.State == SpawnState.Unavailable) unavailableWhileFalling = true;
                if (target.State == SpawnState.Lost && target.transform.position.y >= target.KillY) lostAboveKillY = true;
            }
            Assert.IsTrue(unavailableWhileFalling);
            Assert.AreEqual(SpawnState.Lost, target.State, "Crossing killY loses it.");
            Assert.IsFalse(lostAboveKillY);
            Assert.IsFalse(target.gameObject.activeSelf, "A lost platform is removed.");

            // Even if something brings it back, it stays lost.
            target.gameObject.SetActive(true);
            Teleport(target, Platform(7, 2).transform.position + new Vector3(0f, 0f, 4f), Quaternion.identity);
            yield return WaitGame(2f);
            Assert.AreEqual(SpawnState.Lost, target.State);
            Assert.AreEqual(1, registry.Count(Team.Red, SpawnState.Lost));
        }

        // ---------------------------------------------------------------- structure changes

        [UnityTest]
        public IEnumerator FloorDestroyedUnderIt_ItFalls_InsteadOfFloating()
        {
            yield return LoadScene();
            yield return WaitGame(1.5f);
            var target = Platform(2, 0);
            var pb = new Bounds(target.transform.position, new Vector3(2.4f, 0.4f, 2.4f));
            var under = Enumerable.Range(0, scan.Pieces.Length).Where(i =>
            {
                var b = scan.Pieces[i].Bounds;
                return !scan.Pieces[i].Leaf && Mathf.Abs(b.max.y - (pb.min.y - 0.002f)) < 0.02f &&
                       b.min.x < pb.max.x && b.max.x > pb.min.x && b.min.z < pb.max.z && b.max.z > pb.min.z;
            }).ToArray();
            Assert.Greater(under.Length, 0);
            float y0 = target.transform.position.y;
            foreach (int i in under) authority.DestroyNode(i);
            yield return WaitGame(4f);
            Report($"Floor removed under floor 2 platform ({under.Length} tiles): dropped {y0 - target.transform.position.y:0.00}, state {target.State}");
            Assert.Greater(y0 - target.transform.position.y, 3f, "It must not stay floating.");
            Assert.AreNotEqual(SpawnState.Lost, target.State, "It is still in the tower (floor 1).");
        }

        [UnityTest]
        public IEnumerator DetachedSection_CarriesItsPlatforms_WithoutPassingThroughThem()
        {
            yield return LoadScene();
            yield return WaitGame(1.5f);
            var upper = registry.All.Where(p => p.Level >= 5).ToArray();
            var y0 = upper.Select(p => p.transform.position.y).ToArray();
            // The slab piece right under each platform (its support before the cut).
            var support = upper.Select(p => scan.Pieces.First(r => !r.Leaf &&
                              Mathf.Abs(r.Bounds.max.y - (p.transform.position.y - 0.202f)) < 0.02f &&
                              r.Bounds.Contains(new Vector3(p.transform.position.x, r.Bounds.center.y, p.transform.position.z))).Transform).ToArray();
            var s0 = support.Select(t => t.position.y).ToArray();
            var cut = Enumerable.Range(0, scan.Pieces.Length).Where(i => !scan.Pieces[i].Leaf &&
                          scan.Pieces[i].Transform.parent != null && Under(scan.Pieces[i].Transform, "Floor_4") &&
                          (scan.Pieces[i].Transform.parent.name == "Walls" || scan.Pieces[i].Transform.parent.name == "Columns")).ToArray();
            foreach (int i in cut) authority.DestroyNode(i);
            yield return WaitGame(5f);

            var sb = new StringBuilder();
            int debrisMask = LayerMask.GetMask("Debris");
            int penetrating = 0, apart = 0;
            for (int k = 0; k < upper.Length; k++)
            {
                var p = upper[k];
                bool inside = Physics.CheckBox(p.transform.position, new Vector3(1.1f, 0.12f, 1.1f), p.transform.rotation, debrisMask, QueryTriggerInteraction.Ignore);
                if (inside) penetrating++;
                float platformDrop = y0[k] - p.transform.position.y, slabDrop = s0[k] - support[k].position.y;
                if (Mathf.Abs(platformDrop - slabDrop) > 0.3f) apart++;
                sb.AppendLine($"{p.name}: y {y0[k]:0.00} -> {p.transform.position.y:0.00} (drop {platformDrop:0.00}), its slab dropped {slabDrop:0.00}, inside a section: {inside}");
            }
            Report("Section drop (floor 4 supports cut):\n" + sb);
            Assert.IsTrue(upper.All(p => p.State != SpawnState.Lost));
            Assert.IsTrue(s0.Zip(support, (a, t) => a - t.position.y).All(d => d > 1f), "The upper floors must have come down.\n" + sb);
            Assert.AreEqual(0, apart, "Each platform comes down together with the slab it stood on.\n" + sb);
            Assert.AreEqual(0, penetrating, "Platforms must ride on the falling section, not sink into it.\n" + sb);
        }

        static bool Under(Transform t, string group)
        {
            for (; t != null; t = t.parent) if (t.name == group) return true;
            return false;
        }

        // ------------------------------------------------------------- performance A/B

        /// <summary>
        /// Same cut (floor 4 supports) timed with the spawn platforms active and with them disabled,
        /// alternating, so machine load affects both sides equally. Resolve and section creation are
        /// run exactly as DestructionAuthority does (Graph.Resolve, then StructureView.Apply).
        /// </summary>
        [UnityTest, Explicit("Performance: run on demand")]
        public IEnumerator Perf_SectionCreation_WithAndWithoutPlatforms()
        {
            var sb = new StringBuilder();
            for (int run = 0; run < 4; run++)
            {
                bool withPlatforms = run % 2 == 0;
                yield return LoadScene();
                var root = GameObject.Find("RedTower_Spawners");
                if (!withPlatforms) root.SetActive(false);
                yield return WaitGame(1.5f);
                var view = Object.FindAnyObjectByType<StructureView>();
                var cut = Enumerable.Range(0, scan.Pieces.Length).Where(i => !scan.Pieces[i].Leaf && Under(scan.Pieces[i].Transform, "Floor_4") &&
                              (scan.Pieces[i].Transform.parent.name == "Walls" || scan.Pieces[i].Transform.parent.name == "Columns")).ToArray();
                foreach (int i in cut) scan.Graph.Destroy(i);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = scan.Graph.Resolve();
                double resolve = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                view.Apply(result, scan, Vector3.zero);
                double apply = sw.Elapsed.TotalMilliseconds;
                float worst = 0f, t0 = Time.time;
                while (Time.time - t0 < 2f) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f); }
                sb.AppendLine($"run {run}: platforms {(withPlatforms ? "ON " : "OFF")} | resolve {resolve:0.00} ms | section creation {apply:0.0} ms | worst frame next 2 s {worst:0.0} ms");
            }
            Report("Perf A/B (floor 4 supports cut, 2825 pieces):\n" + sb);
        }

        // ------------------------------------------------------------------ tuning sweep

        /// <summary>
        /// Parameter sweep on an isolated test arena (no blocks around, so explosions damage nothing):
        /// velocity change, upward bias and mass vs blast distance, for a bazooka hit (blast 0.15 off
        /// the side face, at mid height) and a bomb lying on the floor next to it. Writes a table.
        /// </summary>
        [UnityTest, Explicit("Tuning: run on demand")]
        public IEnumerator Sweep_ImpulseAndMass()
        {
            yield return LoadScene();
            var arena = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arena.layer = LayerMask.NameToLayer("Environment");
            arena.transform.position = new Vector3(0f, 199.5f, 400f);
            arena.transform.localScale = new Vector3(80f, 1f, 80f);
            var template = Platform(1, 0).gameObject;
            var sb = new StringBuilder("kind, vmax, upward, spin, mass, dist, moved, rise, tilt, settle_s\n");
            float origV = physics.MaxVelocityChange, origUp = physics.UpwardBias, origSpin = physics.Spin;
            Time.timeScale = 3f;

            var configs = new List<(float vmax, float up, float spin, float mass)>();
            foreach (float v in new[] { 6f, 7f, 8f })
            foreach (float u in new[] { 0.15f, 0.25f })
            foreach (float sp0 in new[] { 0.2f, 0.4f })
                configs.Add((v, u, sp0, 80f));
            foreach (var (vmax, up, spinF, mass) in configs)
            foreach (string kind in new[] { "bazooka", "bomb" })
            foreach (float dist in new[] { 0.15f, 1.5f, 2.5f })
            {
                physics.MaxVelocityChange = vmax;
                physics.UpwardBias = up;
                physics.Spin = spinF;
                var go = Object.Instantiate(template);
                var sp = go.GetComponent<SpawnPlatform>();
                yield return null;
                sp.Body.mass = mass;
                var start = new Vector3(0f, 200.2f, 400f);
                Teleport(sp, start, Quaternion.identity);
                yield return WaitGame(0.3f);
                Vector3 blast = kind == "bazooka" ? start + new Vector3(1.2f + dist, 0f, 0f) : new Vector3(1.2f + dist, 200f, 400f);
                explosions.Detonate(blast);
                float t0 = Time.time, rise = 0f, settle = -1f;
                while (Time.time - t0 < 8f)
                {
                    yield return new WaitForFixedUpdate();
                    rise = Mathf.Max(rise, go.transform.position.y - start.y);
                    if (Time.time - t0 > 0.2f && sp.IsAtRest) { settle = Time.time - t0; break; }
                }
                var moved = go.transform.position - start;
                sb.AppendLine($"{kind}, {vmax}, {up}, {spinF}, {mass}, {dist}, {new Vector2(moved.x, moved.z).magnitude:0.00}, {rise:0.00}, {sp.Tilt:0}, {settle:0.00}");
                Object.Destroy(go);
                yield return null;
            }
            physics.MaxVelocityChange = origV;
            physics.UpwardBias = origUp;
            physics.Spin = origSpin;
            File.WriteAllText("Logs/SpawnerSweep.csv", sb.ToString());
            TestContext.WriteLine(sb.ToString());
        }
    }
}
