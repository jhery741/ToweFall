using System.Collections;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Towerfall.Destruction;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Play Mode checks of real collapses in Destruction_Prototype.unity.
    /// Rule under test: losing structural support never makes a piece disappear; a section is
    /// removed only when it falls below killY (out of the playable area).
    /// </summary>
    public class TowerCollapsePlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/Destruction_Prototype.unity";
        const float LongWait = 32f;      // game seconds: well past any former time-based removal (4 s / 10 s / 20 s)
        const float FastForward = 5f;    // Time.timeScale used while waiting

        DestructionAuthority authority;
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
            Assert.IsNotNull(authority, "DestructionAuthority not found in the test scene.");
            scan = authority.Scan;
            // Keep the player out of the way (it does not collide with sections anyway).
            var player = GameObject.Find("Prototype_Player");
            if (player != null) player.SetActive(false);
        }

        static bool Under(Transform t, string group)
        {
            for (; t != null; t = t.parent) if (t.name == group) return true;
            return false;
        }

        static DetachedChunk BiggestSection() =>
            Object.FindObjectsByType<DetachedChunk>(FindObjectsInactive.Include).OrderByDescending(c => c.transform.childCount).FirstOrDefault();

        static (int renderersOn, int collidersOn) Visible(GameObject section) =>
            (section.GetComponentsInChildren<Renderer>(false).Count(r => r.enabled),
             section.GetComponentsInChildren<Collider>(false).Count(c => c.enabled));

        /// <summary>Watches a section for LongWait game seconds and checks it never loses anything.</summary>
        IEnumerator AssertStaysVisible(DetachedChunk chunk, StringBuilder log)
        {
            var section = chunk.gameObject;
            var rb = section.GetComponent<Rigidbody>();
            var (renderers, colliders) = Visible(section);
            float startY = section.transform.position.y, minY = startY;
            log.AppendLine($"{section.name}: pieces {section.transform.childCount}, renderers {renderers}, colliders {colliders}, start y {startY:0.00}");

            Time.timeScale = FastForward;
            float t0 = Time.time, nextLog = 0f;
            while (Time.time - t0 < LongWait)
            {
                yield return null;
                float t = Time.time - t0;
                Assert.IsTrue(section.activeInHierarchy, $"Section removed at t={t:0.00} s while resting at y={section.transform.position.y:0.00}.\n{log}");
                minY = Mathf.Min(minY, section.transform.position.y);
                if (t >= nextLog)
                {
                    var (r, c) = Visible(section);
                    log.AppendLine($"t={t,5:0.0}s y={section.transform.position.y,6:0.00} speed={rb.linearVelocity.magnitude,5:0.00} renderers={r}/{renderers} colliders={c}/{colliders}");
                    nextLog += 4f;
                }
            }
            Time.timeScale = 1f;

            var (rEnd, cEnd) = Visible(section);
            Assert.AreEqual(renderers, rEnd, "No renderer may be lost.\n" + log);
            Assert.AreEqual(colliders, cEnd, "No collider may be lost.\n" + log);
            Assert.Greater(section.transform.position.y, chunk.KillY, "It rests on the island, above killY.\n" + log);
            Assert.Less(rb.linearVelocity.magnitude, 0.5f, "It should be at rest on the island.\n" + log);
            log.AppendLine($"lowest y {minY:0.00}, final y {section.transform.position.y:0.00}: still visible after {LongWait:0} s");
        }

        // -------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator DetachedSection_RestingOnTheIsland_StaysVisible()
        {
            yield return LoadScene();
            var log = new StringBuilder();

            // Cut every red tower piece touching the island: the tower drops ~1 unit onto the island.
            int cut = 0;
            for (int i = 0; i < scan.Pieces.Length; i++)
            {
                var p = scan.Pieces[i];
                if (!p.Leaf && Under(p.Transform, "Red_Tower") && p.Bounds.min.y < 0.5f) { authority.DestroyNode(i); cut++; }
            }
            var lostSupport = Enumerable.Range(0, scan.Pieces.Length)
                .Where(i => (Under(scan.Pieces[i].Transform, "Red_Tower") || Under(scan.Pieces[i].Transform, "Red_Generator")
                             || Under(scan.Pieces[i].Transform, "Red_Platforms")) && !(!scan.Pieces[i].Leaf && scan.Pieces[i].Bounds.min.y < 0.5f))
                .ToArray();
            yield return null;
            yield return new WaitForFixedUpdate();

            var chunk = BiggestSection();
            Assert.IsNotNull(chunk, "A section should have been created.");
            log.AppendLine($"cut {cut} base pieces -> {authority.TotalSections} section(s), {authority.LastDetachedNodes} pieces lost support");

            // Requirement 1: nothing that only lost support is hidden or left out of the section.
            int hidden = lostSupport.Count(i => authority.Graph.State(i) == NodeState.Detached && !scan.Pieces[i].Transform.gameObject.activeInHierarchy);
            int outside = lostSupport.Count(i => authority.Graph.State(i) == NodeState.Detached && !scan.Pieces[i].Transform.IsChildOf(chunk.transform));
            log.AppendLine($"pieces that lost support but are hidden: {hidden}, outside the section: {outside}");
            Assert.AreEqual(0, hidden, log.ToString());
            Assert.AreEqual(0, outside, log.ToString());

            yield return AssertStaysVisible(chunk, log);
            TestContext.WriteLine(log.ToString());
        }

        [UnityTest]
        public IEnumerator SectionThatFallsAndLandsOnTheIsland_StaysVisibleIndefinitely()
        {
            yield return LoadScene();
            var explosions = Object.FindAnyObjectByType<Towerfall.Combat.ExplosionSystem>();
            Assert.IsNotNull(explosions);
            var log = new StringBuilder();

            var pieceIndex = Enumerable.Range(0, scan.Pieces.Length).ToDictionary(i => scan.Pieces[i].Transform, i => i);
            var upper = scan.Pieces.Where(p => Under(p.Transform, "Red_Tower") && !Under(p.Transform, "Floor_1")).Select(p => p.Transform).ToArray();
            bool UpperDetached() => upper.Any(t => authority.Graph.State(pieceIndex[t]) == NodeState.Detached);

            // Blow up the first floor of the red tower with real explosions, one per frame.
            int shots = 0;
            foreach (float y in new[] { 2f, 3.2f, 1.2f })
            for (float x = -21.5f; x <= -10.5f && !UpperDetached(); x += 2f)
            for (float z = -5.5f; z <= 5.5f && !UpperDetached(); z += 2f)
            {
                explosions.Detonate(new Vector3(x, y, z));
                shots++;
                yield return null;
            }
            yield return null;
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(UpperDetached(), "The upper floors should lose support.");

            int destroyedUpper = upper.Count(t => authority.Graph.State(pieceIndex[t]) == NodeState.Destroyed);
            int hiddenNotDestroyed = upper.Count(t => authority.Graph.State(pieceIndex[t]) != NodeState.Destroyed && !t.gameObject.activeInHierarchy);
            log.AppendLine($"{shots} explosions; upper pieces destroyed by damage {destroyedUpper}, hidden without damage {hiddenNotDestroyed}");
            Assert.AreEqual(0, hiddenNotDestroyed, "Damage and loss of support must stay separate.\n" + log);

            var chunk = BiggestSection();
            Assert.Greater(chunk.transform.childCount, 100, "The upper floors should fall as one big section.\n" + log);
            yield return AssertStaysVisible(chunk, log);
            TestContext.WriteLine(log.ToString());
        }

        [UnityTest]
        public IEnumerator SectionThatFallsIntoTheVoid_DisappearsWhenItCrossesKillY()
        {
            yield return LoadScene();
            var log = new StringBuilder();

            // Destroying the red anchor core drops the whole red island (and its tower) into the void.
            var anchors = Enumerable.Range(0, scan.Pieces.Length).Where(i => scan.Pieces[i].Anchor && scan.Pieces[i].Region == StructureRegion.RedIsland).ToArray();
            foreach (int i in anchors) authority.DestroyNode(i);
            yield return null;
            yield return new WaitForFixedUpdate();

            var chunk = BiggestSection();
            Assert.IsNotNull(chunk);
            var section = chunk.gameObject;
            float killY = chunk.KillY;
            log.AppendLine($"destroyed {anchors.Length} anchors -> {section.name}, killY {killY}");

            float t0 = Time.time, lastY = section.transform.position.y;
            bool wasVisibleNearKillY = false;
            while (Time.time - t0 < 15f)
            {
                yield return null;   // resumes after Update, where DetachedChunk checks killY
                if (!section.activeInHierarchy) break;
                lastY = section.transform.position.y;
                Assert.GreaterOrEqual(lastY, killY, "An active section was found below killY.\n" + log);
                if (lastY < killY + 5f) wasVisibleNearKillY = true;     // still there just above the limit
            }
            float t = Time.time - t0;
            log.AppendLine($"removed after {t:0.00} s, last y seen while active {lastY:0.00}, now y {section.transform.position.y:0.00}");
            TestContext.WriteLine(log.ToString());

            Assert.IsFalse(section.activeInHierarchy, "A section falling into the void must be removed.\n" + log);
            Assert.IsTrue(wasVisibleNearKillY, "It must stay visible until it reaches killY.\n" + log);
            Assert.Less(section.transform.position.y, killY, "It must be removed only after crossing killY.\n" + log);
            Assert.IsTrue(scan.Pieces.Where(p => p.Region == StructureRegion.BlueIsland).All(p => p.Transform.gameObject.activeInHierarchy),
                          "The blue island is untouched.");
        }
    }
}
