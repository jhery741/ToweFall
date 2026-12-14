using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Player;
using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// The player of TwinTowers_Definitivo in Play Mode, driven through its real controller with a virtual
    /// keyboard: safe spawn, Idle / Run on the knight (PF_PlayerVisual, AC_PlayerVisual, PlayerVisualDriver),
    /// no root motion, first / third person body visibility, a remote copy animated from network-style
    /// snapshots (existing PlayerStateSampler path), crossing the bridge, and an on-foot route from the spawn
    /// up the stairs to the bridge.
    /// </summary>
    public class TwinTowersDefinitivoPlayerPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Definitivo.unity";
        const string Log = "Logs/TwinTowersDefinitivoPlayer.txt";
        static readonly int SpeedHash = Animator.StringToHash("Speed"), MovingHash = Animator.StringToHash("Moving");

        PrototypePlayerController player;
        CharacterController cc;
        PlayerVisualDriver driver;
        Animator animator;
        Transform visual;
        Keyboard kb;

        IEnumerator Load()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            TestInputIsolation.Begin();
            InputSystem.actions?.FindActionMap("Player", false)?.Enable();   // only the virtual keyboard below drives it
            foreach (var d in InputSystem.devices.Where(d => d is Mouse || (d is Keyboard && d.name != "TT_TestKeyboard")).ToArray()) InputSystem.DisableDevice(d);
            kb = InputSystem.AddDevice<Keyboard>("TT_TestKeyboard");
            player = Object.FindAnyObjectByType<PrototypePlayerController>();
            Assert.IsNotNull(player);
            cc = player.GetComponent<CharacterController>();
            visual = player.transform.Find("PF_PlayerVisual");
            Assert.IsNotNull(visual, "PF_PlayerVisual child");
            driver = visual.GetComponent<PlayerVisualDriver>();
            animator = driver.Animator;
            yield return Wait(0.5f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (kb != null) { InputSystem.RemoveDevice(kb); kb = null; }
            foreach (var d in InputSystem.devices.ToArray()) if (!d.enabled) InputSystem.EnableDevice(d);
            TestInputIsolation.End();
            yield return null;
        }

        static IEnumerator Wait(float s) { float t0 = Time.time; while (Time.time - t0 < s) yield return null; }

        void Keys(params Key[] keys) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(keys)); }

        static void Report(string text) { Directory.CreateDirectory("Logs"); File.AppendAllText(Log, text + "\n"); TestContext.WriteLine(text); }

        bool InState(string name) => animator.GetCurrentAnimatorStateInfo(0).IsName(name) && !animator.IsInTransition(0);

        static float H(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        void Teleport(Vector3 feet)
        {
            cc.enabled = false;
            player.transform.position = feet;
            cc.enabled = true;
        }

        // ------------------------------------------------------------------ spawn, idle

        [UnityTest]
        public IEnumerator Spawn_IsSafe_Grounded_Idle()
        {
            yield return Load();
            var p0 = player.transform.position;
            yield return Wait(1.5f);
            var p1 = player.transform.position;
            Report($"Spawn {p0:F3} -> after 1.5 s {p1:F3}; grounded {player.IsGrounded}; state Idle {InState("Idle")}; Speed {animator.GetFloat(SpeedHash):0.000}; visual local {visual.localPosition:F4}");
            Assert.AreEqual(0f, p0.x, 0.01f); Assert.AreEqual(-15f, p0.z, 0.01f);
            Assert.IsTrue(player.IsGrounded, "standing on the floor-1 slab");
            Assert.Less(Vector3.Distance(p0, p1), 0.06f, "no fall, no push out of blocks");
            Assert.AreEqual(0.5f + 0.05f, p1.y, 0.06f, "feet on the slab top (0.5) + skin");
            Assert.IsTrue(InState("Idle"), "Idle while still");
            Assert.Less(animator.GetFloat(SpeedHash), 0.1f);
            Assert.IsFalse(animator.GetBool(MovingHash));
            Assert.AreEqual(Vector3.zero, visual.localPosition, "the model stays on the player");
        }

        // ------------------------------------------------------------------ walk, sprint, stop

        [UnityTest]
        public IEnumerator WalkAndSprint_Run_SpeedIsRealHorizontalSpeed_NoRootMotion_ThenIdle()
        {
            yield return Load();
            float maxVisualOffset = 0f, maxSpeedError = 0f, walk = 0f, sprint = 0f;
            bool ranWalking = false, ranSprinting = false;
            float t0 = Time.time;
            while (Time.time - t0 < 1.5f)
            {
                Keys(Key.W); yield return null;
                float h = H(player.Velocity);
                if (Time.time - t0 > 0.5f) { maxSpeedError = Mathf.Max(maxSpeedError, Mathf.Abs(animator.GetFloat(SpeedHash) - driver.Current.horizontalSpeed)); walk = Mathf.Max(walk, h); }
                if (InState("Run")) ranWalking = true;
                maxVisualOffset = Mathf.Max(maxVisualOffset, visual.localPosition.magnitude);
            }
            float driverVsController = Mathf.Abs(driver.Current.horizontalSpeed - H(player.Velocity));
            t0 = Time.time;
            while (Time.time - t0 < 1.0f)
            {
                Keys(Key.W, Key.LeftShift); yield return null;
                if (Time.time - t0 > 0.4f) sprint = Mathf.Max(sprint, H(player.Velocity));
                if (InState("Run")) ranSprinting = true;
                maxVisualOffset = Mathf.Max(maxVisualOffset, visual.localPosition.magnitude);
            }
            float mult = animator.GetFloat(Animator.StringToHash("RunSpeedMultiplier"));
            Keys(); yield return null;
            yield return Wait(1.0f);
            var stopped = player.transform.position;
            yield return Wait(1.0f);
            float drift = H(player.transform.position - stopped);
            Report($"Walk {walk:0.00} m/s (Run {ranWalking}), sprint {sprint:0.00} m/s (Run {ranSprinting}, clip x{mult:0.00}); |Speed - driver| max {maxSpeedError:0.0000}, |driver - controller| {driverVsController:0.0000}; " +
                   $"after release: Idle {InState("Idle")}, Speed {animator.GetFloat(SpeedHash):0.000}, drift {drift:0.0000} m; model offset max {maxVisualOffset:0.0000} m, root motion {animator.applyRootMotion}");
            Assert.AreEqual(6f, walk, 0.3f, "walk speed of the controller");
            Assert.AreEqual(9f, sprint, 0.4f, "sprint speed of the controller");
            Assert.IsTrue(ranWalking && ranSprinting, "Run while moving");
            Assert.Less(maxSpeedError, 1e-3f, "Animator 'Speed' = driver's horizontal speed");
            Assert.Less(driverVsController, 0.05f, "driver's horizontal speed = CharacterController velocity");
            Assert.IsTrue(InState("Idle"), "Idle again when stopped");
            Assert.Less(drift, 0.01f, "no displacement while Idle (no root motion)");
            Assert.IsFalse(animator.applyRootMotion);
            Assert.Less(maxVisualOffset, 1e-4f, "the model never slides off the player");
        }

        // ------------------------------------------------------------------ first / third person

        [UnityTest]
        public IEnumerator FirstPerson_HidesOnlyFromOwnCamera_ThirdPersonShowsBody()
        {
            yield return Load();
            var mode = visual.GetComponent<PlayerCameraMode>();
            var hider = visual.GetComponent<FirstPersonBodyHider>();
            var cam = player.GetComponentInChildren<Camera>();
            var body = hider.Body;
            Assert.Greater(body.Length, 0);
            var spectatorGo = new GameObject("Spectator");
            var spectator = spectatorGo.AddComponent<Camera>();
            spectator.enabled = false;
            spectatorGo.transform.position = player.transform.position + new Vector3(0f, 1.5f, 5f);
            spectatorGo.transform.LookAt(player.transform.position + Vector3.up);
            var rt = new RenderTexture(256, 256, 24);
            ShadowCastingMode ModeFor(Camera c) { c.targetTexture = rt; c.Render(); return body[0].shadowCastingMode; }
            try
            {
                Assert.AreEqual(PlayerCameraMode.Mode.ThirdPerson, mode.Current, "starts in third person (as in TwinTowers_Lab)");
                var tpOwn = ModeFor(cam);
                mode.Set(PlayerCameraMode.Mode.FirstPerson);
                yield return null;
                var camTarget = cam.targetTexture;
                var fpOwn = ModeFor(cam);
                var fpSpectator = ModeFor(spectator);
                bool rendererOn = body.All(r => r.enabled && !r.forceRenderingOff);
                mode.Set(PlayerCameraMode.Mode.ThirdPerson);
                yield return null;
                var tpAgain = ModeFor(cam);
                Report($"Body shadow mode: third person own camera {tpOwn}; first person own camera {fpOwn}, other camera {fpSpectator}; back to third person {tpAgain}; renderers on for others {rendererOn}");
                Assert.AreEqual(ShadowCastingMode.On, tpOwn, "third person: body visible");
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, fpOwn, "first person: own camera sees only the shadow");
                Assert.AreEqual(ShadowCastingMode.On, fpSpectator, "other cameras see the full model");
                Assert.IsTrue(rendererOn);
                Assert.AreEqual(ShadowCastingMode.On, tpAgain);
            }
            finally { cam.targetTexture = null; Object.Destroy(spectatorGo); rt.Release(); Object.Destroy(rt); }
        }

        // ------------------------------------------------------------------ remote player

        [UnityTest]
        public IEnumerator RemotePlayer_ShowsModel_IdleAndRunFromSnapshots_NoDuplicates()
        {
            yield return Load();
            // Same set-up as the project's local two-player test (no network): identity + local control + sampler,
            // a copy of the player as the remote one.
            var a = player.gameObject;
            var idA = a.GetComponent<PlayerIdentity>(); if (idA == null) idA = a.AddComponent<PlayerIdentity>();
            if (a.GetComponent<LocalPlayerControl>() == null) a.AddComponent<LocalPlayerControl>();
            if (a.GetComponent<PlayerStateSampler>() == null) a.AddComponent<PlayerStateSampler>();
            idA.Team = Team.Red;
            var b = Object.Instantiate(a, a.transform.position + new Vector3(3f, 0f, 0f), a.transform.rotation);
            b.name = "Prototype_Player B";
            var idB = b.GetComponent<PlayerIdentity>();
            idB.Team = Team.Blue;
            idB.SetControl(PlayerControl.Remote);
            idA.SetControl(PlayerControl.Local);
            yield return null; yield return null;
            var sampler = b.GetComponent<PlayerStateSampler>();
            var driverB = b.GetComponentInChildren<PlayerVisualDriver>();
            var animB = driverB.Animator;
            int players = Object.FindObjectsByType<PrototypePlayerController>(FindObjectsSortMode.None).Length;
            int listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.enabled);
            int cameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled && c.GetComponentInParent<PrototypePlayerController>() != null);
            Assert.AreEqual(2, players, "the local player and one remote copy, no duplicates");
            Assert.AreEqual(1, PlayerRegistry.LocalCount);
            Assert.AreEqual(1, listeners, "one audio listener");
            Assert.AreEqual(1, cameras, "one player camera");
            Assert.IsFalse(b.GetComponent<PrototypePlayerController>().enabled, "the remote copy is not driven by the keyboard");

            Vector3 pos = b.transform.position;
            IEnumerator Feed(Vector3 velocity, float seconds)
            {
                float t0 = Time.time;
                while (Time.time - t0 < seconds)
                {
                    pos += velocity * Time.deltaTime;
                    sampler.Push(new PlayerStateSnapshot { position = pos, yaw = 0f, velocity = velocity, grounded = true, presence = PlayerPresence.Active });
                    yield return null;
                }
            }
            yield return Feed(Vector3.zero, 0.6f);
            bool idle0 = animB.GetCurrentAnimatorStateInfo(0).IsName("Idle");
            yield return Feed(new Vector3(0f, 0f, 6f), 1.0f);
            bool run = animB.GetCurrentAnimatorStateInfo(0).IsName("Run");
            float speedB = animB.GetFloat(SpeedHash);
            yield return Feed(Vector3.zero, 1.0f);
            bool idle1 = animB.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !animB.IsInTransition(0);
            // The local player's own camera in first person still shows the remote knight in full.
            var mode = visual.GetComponent<PlayerCameraMode>();
            mode.Set(PlayerCameraMode.Mode.FirstPerson);
            yield return null;
            var cam = player.GetComponentInChildren<Camera>();
            var rt = new RenderTexture(128, 128, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            var bodyB = b.GetComponentInChildren<FirstPersonBodyHider>(true).Body;
            var ownBody = visual.GetComponent<FirstPersonBodyHider>().Body;
            var remoteMode = bodyB[0].shadowCastingMode; var ownMode = ownBody[0].shadowCastingMode;
            rt.Release(); Object.Destroy(rt);
            Report($"Remote copy: {sampler.RemoteUpdates} snapshots; Idle {idle0} -> Run {run} (Speed {speedB:0.00}) -> Idle {idle1}; through the local first-person camera: remote body {remoteMode}, own body {ownMode}; players {players}, listeners {listeners}");
            Assert.IsTrue(idle0, "remote Idle with zero velocity");
            Assert.IsTrue(run, "remote Run with the velocity of the snapshots");
            Assert.AreEqual(6f, speedB, 0.01f, "remote Speed = snapshot horizontal speed");
            Assert.IsTrue(idle1, "remote back to Idle");
            Assert.AreEqual(ShadowCastingMode.On, remoteMode, "the remote knight is fully visible to the local player");
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, ownMode, "the local body is hidden from its own first-person camera");
            Object.Destroy(b);
        }

        // ------------------------------------------------------------------ bridge

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator Player_RunsAcrossTheBridge_WithTheKnightAnimating()
        {
            yield return Load();
            // Red floor-6 room, in front of the bridge door; facing +Z (spawn yaw), walking backwards (S) towards -Z.
            Teleport(new Vector3(0f, 24.05f, -16f));
            yield return Wait(0.3f);
            float t0 = Time.time, minY = 99f; int runFrames = 0, frames = 0; float maxOffset = 0f;
            while (Time.time - t0 < 30f && player.transform.position.z > -128f)
            {
                Keys(Key.S); yield return null;
                if (Time.time - t0 > 0.5f) { frames++; if (InState("Run")) runFrames++; }
                minY = Mathf.Min(minY, player.transform.position.y);
                maxOffset = Mathf.Max(maxOffset, visual.localPosition.magnitude);
            }
            Keys(); yield return null;
            var pos = player.transform.position;
            Report($"Bridge: red room z -16 -> z {pos.z:0.0} in {Time.time - t0:0.0} s, lowest y {minY:0.00}, Run in {100f * runFrames / Mathf.Max(1, frames):0}% of frames, model offset max {maxOffset:0.0000}");
            Assert.Less(pos.z, -127.9f, "reached the blue room across 100 + 4 + 4 units");
            Assert.Greater(minY, 23.9f, "never dropped: no step and no gap");
            Assert.Greater(runFrames, frames * 0.95f, "Run while crossing");
            Assert.Less(maxOffset, 1e-4f);
        }

        // ------------------------------------------------------------------ route

        /// <summary>
        /// On-foot route from the spawn to the bridge deck with the player's capsule (radius 0.4, height 1.8,
        /// step 0.55, slope 50): breadth-first search on a 0.5 grid with real physics queries (ground ray +
        /// capsule overlap). Proves the stairs of floors 1-5, the floor-6 door and the bridge are walkable.
        /// </summary>
        [UnityTest]
        [Timeout(300000)]
        public IEnumerator Route_FromSpawn_UpTheStairs_ToTheBridge()
        {
            yield return Load();
            var start = player.transform.position - new Vector3(0f, 0.05f, 0f);
            player.gameObject.SetActive(false);
            Physics.SyncTransforms();
            const float step = 0.5f, r = 0.4f, h = 1.8f, maxUp = 0.55f, maxDown = 1.0f;
            int mask = ~0;
            float minNormalY = Mathf.Cos(50f * Mathf.Deg2Rad);
            var seen = new HashSet<(int, int, int)>();
            var queue = new Queue<Vector3>();
            (int, int, int) Key3(Vector3 p) => (Mathf.RoundToInt(p.x / step), Mathf.RoundToInt(p.z / step), Mathf.RoundToInt(p.y * 4f));
            queue.Enqueue(start); seen.Add(Key3(start));
            float bestY = start.y; Vector3 reached = Vector3.zero; bool found = false; int nodes = 0;
            var dirs = new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1), new Vector2(1, 1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(-1, -1) };
            while (queue.Count > 0 && !found && nodes < 400000)
            {
                var p = queue.Dequeue(); nodes++;
                foreach (var d in dirs)
                {
                    var q = new Vector3(p.x + d.x * step, p.y, p.z + d.y * step);
                    if (q.x < -20f || q.x > 20f || q.z < -40f || q.z > 22f) continue;
                    if (!Physics.Raycast(new Vector3(q.x, p.y + maxUp + 0.05f, q.z), Vector3.down, out var hit, maxUp + maxDown + 0.05f, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < minNormalY) continue;
                    var feet = new Vector3(q.x, hit.point.y, q.z);
                    if (seen.Contains(Key3(feet))) continue;
                    var bottom = feet + Vector3.up * (0.05f + r);
                    var top = feet + Vector3.up * (0.05f + h - r);
                    if (Physics.CheckCapsule(bottom, top, r - 0.01f, mask, QueryTriggerInteraction.Ignore)) continue;
                    seen.Add(Key3(feet));
                    bestY = Mathf.Max(bestY, feet.y);
                    if (feet.z < -30f && Mathf.Abs(feet.y - 24f) < 0.05f) { found = true; reached = feet; break; }
                    queue.Enqueue(feet);
                }
                if (nodes % 4000 == 0) yield return null;
            }
            player.gameObject.SetActive(true);
            Report($"Route: {nodes} positions explored, highest floor reached y {bestY:0.0}; bridge deck reached {found} at {reached:F1}");
            Assert.IsTrue(found, "the spawn is connected on foot to the bridge deck (stairs, floor-6 door)");
        }
    }
}
