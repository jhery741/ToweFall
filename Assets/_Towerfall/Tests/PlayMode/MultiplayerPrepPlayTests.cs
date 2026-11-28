using System.Collections;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// Multiplayer preparation (no networking), with two minimal runtime-built players (no scene is loaded):
    /// only the local player reads the keyboard and owns the camera / audio listener; control can move between them.
    /// </summary>
    public class MultiplayerPrepPlayTests
    {
        GameObject ground; PlayerIdentity a, b; Keyboard kb;

        static PlayerIdentity MakePlayer(string name, Vector3 at, Team team)
        {
            var go = new GameObject(name);
            go.transform.position = at;
            var cc = go.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.4f; cc.center = new Vector3(0f, 0.9f, 0f);
            go.AddComponent<TeamMember>().Team = team;
            go.AddComponent<PrototypePlayerController>();
            var pivot = new GameObject("CameraPivot").transform; pivot.SetParent(go.transform, false); pivot.localPosition = new Vector3(0f, 1.45f, 0f);
            var cam = new GameObject("PlayerCamera"); cam.transform.SetParent(pivot, false);
            cam.AddComponent<Camera>(); cam.AddComponent<AudioListener>();
            var id = go.AddComponent<PlayerIdentity>();
            go.AddComponent<LocalPlayerControl>();
            go.AddComponent<PlayerStateSampler>();
            return id;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.localScale = new Vector3(60f, 1f, 60f); ground.transform.position = new Vector3(0f, -0.5f, 0f);
            a = MakePlayer("MP_A", new Vector3(0f, 0.05f, 0f), Team.Red);
            b = MakePlayer("MP_B", new Vector3(4f, 0.05f, 0f), Team.Blue);
            b.SetControl(PlayerControl.Remote);             // before its first Start
            kb = InputSystem.AddDevice<Keyboard>("MP_TestKeyboard");
            yield return null; yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (kb != null) { InputSystem.RemoveDevice(kb); kb = null; }
            foreach (var go in new[] { ground, a ? a.gameObject : null, b ? b.gameObject : null }) if (go != null) Object.Destroy(go);
            yield return null;
        }

        IEnumerator HoldW(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W)); yield return null; }
            kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null;
        }

        static float Horizontal(Vector3 from, Vector3 to) { var d = to - from; d.y = 0f; return d.magnitude; }

        static void AssertOwnsScreen(PlayerIdentity p, bool owns)
        {
            Assert.AreEqual(owns, p.GetComponent<PrototypePlayerController>().enabled, $"{p.name} controller");
            Assert.AreEqual(owns, p.GetComponentInChildren<Camera>(true).enabled, $"{p.name} camera");
            Assert.AreEqual(owns, p.GetComponentInChildren<AudioListener>(true).enabled, $"{p.name} audio listener");
        }

        [UnityTest]
        public IEnumerator OnlyTheLocalPlayerOwnsInputCameraAndListener()
        {
            Assert.AreEqual(1, PlayerRegistry.LocalCount);
            Assert.AreSame(a, PlayerRegistry.Local);
            Assert.AreSame(b, PlayerRegistry.Find(b.PlayerId));
            Assert.AreNotEqual(a.PlayerId, b.PlayerId);
            Assert.AreEqual(1, PlayerRegistry.CountTeam(Team.Red)); Assert.AreEqual(1, PlayerRegistry.CountTeam(Team.Blue));
            AssertOwnsScreen(a, true); AssertOwnsScreen(b, false);
            Assert.AreEqual(PlayerPresence.Active, a.Presence);
            yield return null;
        }

        [UnityTest]
        public IEnumerator KeyboardMovesOnlyTheLocalPlayer()
        {
            Vector3 a0 = a.transform.position, b0 = b.transform.position;
            yield return HoldW(0.6f);
            Assert.Greater(Horizontal(a0, a.transform.position), 1.0f, "local player moves");
            Assert.Less(Horizontal(b0, b.transform.position), 0.01f, "remote player ignores the keyboard");
            Assert.Greater(a.GetComponent<PlayerStateSampler>().Current.position.z, a0.z + 1.0f, "the sampler follows the local player");
        }

        [UnityTest]
        public IEnumerator SwitchingControlMovesKeyboardAndCamera()
        {
            a.SetControl(PlayerControl.Remote); b.SetControl(PlayerControl.Local);
            yield return null;
            Assert.AreEqual(1, PlayerRegistry.LocalCount);
            AssertOwnsScreen(a, false); AssertOwnsScreen(b, true);
            Vector3 a0 = a.transform.position, b0 = b.transform.position;
            yield return HoldW(0.6f);
            Assert.Greater(Horizontal(b0, b.transform.position), 1.0f, "new local player moves");
            Assert.Less(Horizontal(a0, a.transform.position), 0.01f, "old local player no longer reads the keyboard");
            b.SetControl(PlayerControl.Remote); a.SetControl(PlayerControl.Local);
            yield return null;
            AssertOwnsScreen(a, true); AssertOwnsScreen(b, false);
        }
    }
}
