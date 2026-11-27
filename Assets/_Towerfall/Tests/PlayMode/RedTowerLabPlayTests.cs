using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Towerfall.Combat;
using Towerfall.Destruction;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Play Mode checks of the red test tower (RedTower_Lab.unity) with the existing destruction
    /// systems, plus timing of large detachments (written to Logs/RedTowerPerf.txt).
    /// </summary>
    public class RedTowerLabPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
        const string PerfLog = "Logs/RedTowerPerf.txt";

        DestructionAuthority authority;
        StructureView view;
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
            view = Object.FindAnyObjectByType<StructureView>();
            Assert.IsNotNull(authority, "DestructionAuthority not found in the lab scene.");
            Assert.IsNotNull(view);
            scan = authority.Scan;
            Assert.AreEqual(0, scan.UnsupportedAtStart);
            player = GameObject.Find("Prototype_Player");
            if (player != null) player.SetActive(false);
        }

        GameObject player;   // kept: GameObject.Find does not return inactive objects

        static bool Under(Transform t, string group)
        {
            for (; t != null; t = t.parent) if (t.name == group) return true;
            return false;
        }

        static bool In(PieceRecord p, int floor, string sub) => Under(p.Transform, $"Floor_{floor}") && p.Transform.parent.name == sub;

        int[] Nodes(System.Func<PieceRecord, bool> predicate) =>
            Enumerable.Range(0, scan.Pieces.Length).Where(i => predicate(scan.Pieces[i])).ToArray();

        static DetachedChunk BiggestSection() =>
            Object.FindObjectsByType<DetachedChunk>(FindObjectsInactive.Include).OrderByDescending(c => c.transform.childCount).FirstOrDefault();

        static (int renderers, int colliders) Visible(GameObject go) =>
            (go.GetComponentsInChildren<Renderer>(false).Count(r => r.enabled), go.GetComponentsInChildren<Collider>(false).Count(c => c.enabled));

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(PerfLog, text + "\n");
            TestContext.WriteLine(text);
            Debug.Log("[Towerfall] " + text);
        }

        /// <summary>
        /// Destroys the given supports and runs the same pipeline as DestructionAuthority.LateUpdate
        /// (Graph.Resolve, then StructureView.Apply), timing each stage separately. Then measures the
        /// frames that follow while the section falls and settles.
        /// </summary>
        IEnumerator CutAndMeasure(string label, int[] cut, StringBuilder log)
        {
            // Baseline frame time.
            var frames = new List<float>();
            for (int i = 0; i < 30; i++) { yield return null; frames.Add(Time.unscaledDeltaTime * 1000f); }
            float baseline = frames.Average();

            foreach (int i in cut) scan.Graph.Destroy(i);
            var sw = Stopwatch.StartNew();
            var result = scan.Graph.Resolve();
            double resolveMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            view.Apply(result, scan, Vector3.zero);
            double applyMs = sw.Elapsed.TotalMilliseconds;
            int detached = result.Detached.Sum(d => d.Length);
            int colliders = result.Detached.Sum(d => d.Sum(id => scan.Pieces[id].Colliders.Length));

            // Frames while the section falls and settles (physics of one compound body).
            frames.Clear();
            float t0 = Time.time;
            while (Time.time - t0 < 3f)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
            }
            var sorted = frames.OrderBy(f => f).ToArray();
            string line = $"{label}: cut {cut.Length} supports -> {result.Detached.Count} section(s), {detached} pieces, {colliders} colliders in one body | " +
                          $"Resolve {resolveMs:0.00} ms (visited {result.NodesVisited}), section creation {applyMs:0.00} ms | " +
                          $"frames next 3 s: avg {frames.Average():0.0} ms, p95 {sorted[(int)(sorted.Length * 0.95f)]:0.0} ms, max {sorted[^1]:0.0} ms (baseline {baseline:0.0} ms)";
            log.AppendLine(line);
            Report(line);
        }

        IEnumerator AssertStaysVisible(DetachedChunk chunk, float seconds, StringBuilder log)
        {
            var section = chunk.gameObject;
            var rb = section.GetComponent<Rigidbody>();
            var (renderers, colliders) = Visible(section);
            Time.timeScale = 4f;
            float t0 = Time.time;
            while (Time.time - t0 < seconds)
            {
                yield return null;
                Assert.IsTrue(section.activeInHierarchy, $"Section removed at y={section.transform.position.y:0.00} while resting.\n{log}");
            }
            Time.timeScale = 1f;
            var (rEnd, cEnd) = Visible(section);
            Assert.AreEqual(renderers, rEnd, "No renderer may be lost.\n" + log);
            Assert.AreEqual(colliders, cEnd, "No collider may be lost.\n" + log);
            Assert.Greater(section.transform.position.y, chunk.KillY);
            Assert.Less(rb.linearVelocity.magnitude, 0.5f, "The section should be at rest.\n" + log);
            log.AppendLine($"{section.name}: {renderers} renderers / {colliders} colliders kept for {seconds:0} s, at rest at y {section.transform.position.y:0.00}");
        }

        // -------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator RocketOnAWall_DestroysBlocksIndividually_AndSpawnsDebris()
        {
            yield return LoadScene();
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            var debris = Object.FindAnyObjectByType<DebrisPool>();
            Assert.IsNotNull(explosions);

            // Where a rocket explodes on the floor 2 front wall (outer face at world z -20): projectiles
            // detonate at the centre of their 0.15-radius cast sphere, i.e. 0.15 off the surface.
            var sw = Stopwatch.StartNew();
            explosions.Detonate(new Vector3(-3f, 7f, -20.15f));
            int hits = authority.LastExplosionHits;
            yield return null;
            double ms = sw.Elapsed.TotalMilliseconds;

            Assert.Greater(authority.LastDestroyed, 0, "The rocket must destroy wall blocks.");
            Assert.AreEqual(0, authority.LastDetachedNodes, "A single hole must not detach anything.");
            Assert.Greater(debris.ActiveCount, 0, "Destroyed blocks spawn debris.");
            var destroyed = Nodes(p => true).Where(i => scan.Graph.State(i) == NodeState.Destroyed).ToArray();
            Assert.IsTrue(destroyed.All(i => !scan.Pieces[i].Transform.gameObject.activeSelf), "Destroyed blocks are hidden.");
            Report($"Rocket on a wall: {hits} pieces hit, {authority.LastDestroyed} destroyed, resolve {authority.LastResolveMs:0.00} ms, frame {ms:0.0} ms, debris {debris.ActiveCount}");
        }

        [UnityTest]
        public IEnumerator UpperFloorsCollapse_OntoFloor4_StayVisible_WithTheirGlass()
        {
            yield return LoadScene();
            var log = new StringBuilder();
            var cut = Nodes(p => !p.Leaf && (In(p, 4, "Walls") || In(p, 4, "Columns")));
            var glass = Nodes(p => p.Kind is "Glass" or "StainedGlass" or "Arch").Select(i => scan.Pieces[i].Transform).ToArray();

            yield return CutAndMeasure("Upper floors (5-6 + roof)", cut, log);

            var chunk = BiggestSection();
            Assert.IsNotNull(chunk);
            Assert.IsTrue(glass.All(t => t.IsChildOf(chunk.transform) && t.gameObject.activeInHierarchy),
                          "Every pane and arch falls inside the section, visible.");
            yield return AssertStaysVisible(chunk, 12f, log);
            TestContext.WriteLine(log.ToString());
        }

        [UnityTest]
        public IEnumerator WholeTowerCollapse_FromTheGroundFloor_IsMeasured_AndStaysVisible()
        {
            yield return LoadScene();
            var log = new StringBuilder();
            var cut = Nodes(p => !p.Leaf && (In(p, 1, "Walls") || In(p, 1, "Columns")));
            var lostSupport = Nodes(p => !p.Leaf && Under(p.Transform, "Red_Tower") && !Under(p.Transform, "Floor_1"));

            yield return CutAndMeasure("Whole tower above floor 1", cut, log);

            var chunk = BiggestSection();
            Assert.IsNotNull(chunk);
            int hidden = lostSupport.Count(i => !scan.Pieces[i].Transform.gameObject.activeInHierarchy);
            Assert.AreEqual(0, hidden, "Pieces that only lost support must stay visible.\n" + log);
            yield return AssertStaysVisible(chunk, 12f, log);
            TestContext.WriteLine(log.ToString());
        }

        [UnityTest]
        public IEnumerator Player_ClimbsTheLadder_FromFloor6_ToTheRoof()
        {
            yield return LoadScene();
            // The real player (CharacterController 1.8 / 0.4 / step 0.55), driven directly: its input
            // script is switched off and the capsule walks +x at the normal speed (6) with gravity.
            Assert.IsNotNull(player, "Prototype_Player not found in the lab scene.");
            player.GetComponent<Towerfall.Player.PrototypePlayerController>().enabled = false;
            player.SetActive(true);
            var cc = player.GetComponent<CharacterController>();
            Assert.AreEqual(1.8f, cc.height, 1e-4f);
            Assert.AreEqual(0.4f, cc.radius, 1e-4f);
            Assert.AreEqual(0.55f, cc.stepOffset, 1e-4f);

            // Ladder 1 rises +x from local x 31.5 (z 21..23); ladder 2 rises -x from local x 8.5 (z 17..19).
            yield return Climb(cc, new Vector3(10.5f, 24.05f, 2f), +1f, 18.5f, "ladder 1 (+x)");
            yield return Climb(cc, new Vector3(-10.5f, 24.05f, -2f), -1f, -18.5f, "ladder 2 (-x)");
        }

        IEnumerator Climb(CharacterController cc, Vector3 start, float dir, float endX, string label)
        {
            var player = cc.gameObject;
            cc.enabled = false;
            player.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, dir > 0 ? 90f : -90f, 0f));
            cc.enabled = true;
            float vy = 0f, t0 = Time.time;
            while (Time.time - t0 < 3f)
            {
                yield return null;
                float dt = Time.deltaTime;
                vy = cc.isGrounded ? -2f : vy - 20f * dt;
                cc.Move(new Vector3(dir * 6f * dt, vy * dt, 0f));
                if ((player.transform.position.x - endX) * dir > 0f) break;   // on the roof past the hatch
            }
            var pos = player.transform.position;
            Report($"Ladder climb, {label}: reached x {pos.x + 20f:0.0} (local), y {pos.y:0.00} in {Time.time - t0:0.00} s");
            Assert.Greater((pos.x - (endX - dir)) * dir, 0f, $"{label}: the player must get past the hatch edge.");
            Assert.AreEqual(29.5f, pos.y, 0.15f, $"{label}: the player must stand on the roof surface (29.5).");
        }

        [UnityTest]
        public IEnumerator AnchorCoreDestroyed_EverythingFallsIntoTheVoid_AndIsRemovedBelowKillY()
        {
            yield return LoadScene();
            var anchors = Nodes(p => p.Anchor);
            Assert.AreEqual(20, anchors.Length);
            foreach (int i in anchors) scan.Graph.Destroy(i);
            var sw = Stopwatch.StartNew();
            var result = scan.Graph.Resolve();
            double resolveMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            view.Apply(result, scan, Vector3.zero);
            double applyMs = sw.Elapsed.TotalMilliseconds;
            Assert.AreEqual(1, result.Detached.Count, "Ground and tower fall as one section.");
            Report($"Whole lab (anchor core destroyed): {result.Detached[0].Length} pieces in one body | Resolve {resolveMs:0.00} ms, section creation {applyMs:0.00} ms");

            var chunk = BiggestSection();
            var section = chunk.gameObject;
            float t0 = Time.time, worst = 0f;
            bool wasNearKillY = false;
            while (Time.time - t0 < 10f)
            {
                yield return null;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f);
                if (!section.activeInHierarchy) break;
                Assert.GreaterOrEqual(section.transform.position.y, chunk.KillY, "An active section was found below killY.");
                if (section.transform.position.y < chunk.KillY + 5f) wasNearKillY = true;
            }
            Report($"Whole lab fall: removed after {Time.time - t0:0.00} s, worst frame while falling {worst:0.0} ms");
            Assert.IsFalse(section.activeInHierarchy, "A section falling into the void is removed.");
            Assert.IsTrue(wasNearKillY, "It stays visible until it reaches killY.");
            Assert.Less(section.transform.position.y, chunk.KillY, "Removed only after crossing killY.");
        }
    }
}
