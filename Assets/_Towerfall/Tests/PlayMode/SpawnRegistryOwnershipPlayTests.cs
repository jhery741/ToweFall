using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Spawners;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Runtime guard of TwinTowers_Lab.unity: a SpawnRegistry is handled by a single active
    /// SpawnPlatformPhysics. A second system on the same registry is rejected (error, disabled, no
    /// pushes); the registry is released when its owner is disabled or destroyed.
    /// </summary>
    public class SpawnRegistryOwnershipPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Lab.unity";
        static readonly Regex Rejected = new(@"SpawnRegistry 'Blue_Spawners' is already handled by SpawnPlatformPhysics on '.*'\. This SpawnPlatformPhysics is rejected and disabled");

        SpawnRegistry redRegistry, blueRegistry;
        SpawnPlatformPhysics redPhysics, bluePhysics;
        ExplosionSystem explosions;
        DestructionAuthority authority;

        IEnumerator Load()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var red = roots.First(g => g.name == "Red_Spawners");
            var blue = roots.First(g => g.name == "Blue_Spawners");
            redRegistry = red.GetComponent<SpawnRegistry>();
            blueRegistry = blue.GetComponent<SpawnRegistry>();
            redPhysics = red.GetComponent<SpawnPlatformPhysics>();
            bluePhysics = blue.GetComponent<SpawnPlatformPhysics>();
            explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            authority = Object.FindAnyObjectByType<DestructionAuthority>();
            var player = GameObject.Find("Prototype_Player");
            if (player != null) player.SetActive(false);
            float t0 = Time.time;
            while (Time.time - t0 < 1.5f) yield return null;   // platforms settle
        }

        // ---- log capture: unexpected errors/exceptions already fail a test (Unity Test Framework);
        // warnings are captured here so the tests can also prove that no new warning appears.
        const string KnownWarning = "[Towerfall] Group 'Central_Bridge' not found.";   // no bridge yet
        readonly System.Collections.Generic.List<string> problems = new();

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            if (type == LogType.Warning && message == KnownWarning) return;
            if (type == LogType.Warning && IsExternalEditorWarning(message, stack)) { TestContext.WriteLine($"(ignored external Editor warning) {message}"); return; }
            if (type == LogType.Error && Rejected.IsMatch(message)) return;   // asserted with LogAssert.Expect where it is wanted
            problems.Add($"[{type}] {message}");
        }

        /// <summary>
        /// Warnings the Editor itself logs at random moments, unrelated to the game: the Unity AI Assistant package
        /// (com.unity.ai.assistant, Unity.AI.Toolkit.Accounts) checks its account API in the background and warns when
        /// it is slow ("Account API did not become accessible within 30 seconds..."). Only WARNINGS from that package
        /// are ignored; any error, and any warning from the game or other code, still fails the test.
        /// </summary>
        public static bool IsExternalEditorWarning(string message, string stack) =>
            (stack != null && (stack.Contains("Unity.AI.Toolkit") || stack.Contains("com.unity.ai.assistant")))
            || message.StartsWith("Account API did not become accessible", System.StringComparison.Ordinal);

        [Test]
        public void LogFilter_IgnoresOnlyTheAiAssistantWarning_NotGameWarnings()
        {
            Assert.IsTrue(IsExternalEditorWarning("Account API did not become accessible within 30 seconds. This may be due to network issues or editor focus.", ""));
            Assert.IsTrue(IsExternalEditorWarning("anything", "Unity.AI.Toolkit.Accounts.Services.States.ApiAccessibleState:Enter ()"));
            Assert.IsFalse(IsExternalEditorWarning("[Towerfall] SpawnPlatformPhysics: registry already owned", "Towerfall.Spawners.SpawnPlatformPhysics:OnEnable ()"));
            Assert.IsFalse(IsExternalEditorWarning("[Towerfall] Group 'X' not found.", null));
        }

        [SetUp] public void StartCapture() { problems.Clear(); Application.logMessageReceived += OnLog; }
        [TearDown] public void StopCapture() => Application.logMessageReceived -= OnLog;

        void AssertNoNewWarningsOrErrors() => CollectionAssert.IsEmpty(problems, "unexpected warnings/errors:\n" + string.Join("\n", problems));

        static void SetField(object target, string field, object value) =>
            typeof(SpawnPlatformPhysics).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

        /// <summary>A second SpawnPlatformPhysics wired to the BLUE registry, enabled at once (rejection expected).</summary>
        SpawnPlatformPhysics AddDuplicateOnBlue(bool expectRejection)
        {
            var go = new GameObject("Duplicate_Blue_Physics");
            go.SetActive(false);
            var dup = go.AddComponent<SpawnPlatformPhysics>();
            SetField(dup, "registry", blueRegistry);
            SetField(dup, "explosions", explosions);
            SetField(dup, "authority", authority);
            if (expectRejection) LogAssert.Expect(LogType.Error, Rejected);
            go.SetActive(true);
            return dup;
        }

        /// <summary>Detonates beside the blue floor 3 platform and counts the pushes each system applied to it.</summary>
        IEnumerator BlastAndCount(SpawnPlatformPhysics a, SpawnPlatformPhysics b, System.Action<int, int> result)
        {
            var target = blueRegistry.All.Single(p => p.Level == 3 && p.Corner == 0);
            int na = 0, nb = 0;
            void CountA(SpawnPlatform p, Vector3 _) { if (p == target) na++; }
            void CountB(SpawnPlatform p, Vector3 _) { if (p == target) nb++; }
            if (a != null) a.Pushed += CountA;
            if (b != null) b.Pushed += CountB;
            explosions.Detonate(target.transform.position + target.transform.forward * -1.35f);
            yield return new WaitForFixedUpdate();
            if (a != null) a.Pushed -= CountA;
            if (b != null) b.Pushed -= CountB;
            result(na, nb);
        }

        // ----------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator RedAndBlue_EachOwnTheirRegistry_WithoutErrors()
        {
            yield return Load();
            Assert.AreSame(redPhysics, redRegistry.Owner);
            Assert.AreSame(bluePhysics, blueRegistry.Owner);
            Assert.IsTrue(redPhysics.IsRegistryOwner && redPhysics.enabled);
            Assert.IsTrue(bluePhysics.IsRegistryOwner && bluePhysics.enabled);
            AssertNoNewWarningsOrErrors();
        }

        [UnityTest]
        public IEnumerator SecondSystemOnTheSameRegistry_IsRejected_OwnerPushesOnce_RejectedNever()
        {
            yield return Load();
            var dup = AddDuplicateOnBlue(expectRejection: true);
            Assert.IsFalse(dup.enabled, "the rejected component disables itself");
            Assert.IsFalse(dup.IsRegistryOwner);
            Assert.AreSame(bluePhysics, blueRegistry.Owner, "the original keeps the registry");

            int owner = -1, rejected = -1;
            yield return BlastAndCount(bluePhysics, dup, (a, b) => { owner = a; rejected = b; });
            Assert.AreEqual(1, owner, "the original owner pushes the platform exactly once");
            Assert.AreEqual(0, rejected, "the rejected component pushes nothing");

            // Destroying the rejected component must not free the owner's registry.
            Object.Destroy(dup.gameObject);
            yield return null;
            Assert.AreSame(bluePhysics, blueRegistry.Owner);
            Assert.AreSame(redPhysics, redRegistry.Owner, "red is never affected");
        }

        [UnityTest]
        public IEnumerator DisablingTheOwner_ReleasesTheRegistry_AnotherSystemCanTakeIt()
        {
            yield return Load();
            var dup = AddDuplicateOnBlue(expectRejection: true);
            bluePhysics.enabled = false;
            Assert.IsNull(blueRegistry.Owner, "released on disable");
            Assert.IsFalse(bluePhysics.IsRegistryOwner);

            dup.enabled = true;   // now free: no error expected
            Assert.AreSame(dup, blueRegistry.Owner);
            Assert.IsTrue(dup.IsRegistryOwner);
            yield return null;

            int oldOwner = -1, newOwner = -1;
            yield return BlastAndCount(bluePhysics, dup, (a, b) => { oldOwner = a; newOwner = b; });
            Assert.AreEqual(0, oldOwner, "the disabled system pushes nothing");
            Assert.AreEqual(1, newOwner, "the new owner pushes exactly once");
            AssertNoNewWarningsOrErrors();
        }

        [UnityTest]
        public IEnumerator DestroyingTheOwner_ReleasesTheRegistry_AnotherSystemCanTakeIt()
        {
            yield return Load();
            var dup = AddDuplicateOnBlue(expectRejection: true);
            Object.Destroy(bluePhysics);
            yield return null;
            Assert.IsTrue(blueRegistry.Owner == null, "released on destroy");

            dup.enabled = true;
            Assert.AreSame(dup, blueRegistry.Owner);
            yield return null;
            int pushes = -1;
            yield return BlastAndCount(null, dup, (_, b) => pushes = b);
            Assert.AreEqual(1, pushes);
            AssertNoNewWarningsOrErrors();
        }

        [UnityTest]
        public IEnumerator ReloadingTheScene_NewInstancesOwnTheRegistries_WithoutErrors()
        {
            yield return Load();
            var firstBlue = bluePhysics;
            yield return Load();
            Assert.IsTrue(firstBlue == null, "the previous scene's system was destroyed");
            Assert.AreSame(bluePhysics, blueRegistry.Owner);
            Assert.AreSame(redPhysics, redRegistry.Owner);
            Assert.IsTrue(bluePhysics.IsRegistryOwner && redPhysics.IsRegistryOwner);
            AssertNoNewWarningsOrErrors();
        }
    }
}
