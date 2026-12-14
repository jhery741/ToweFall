using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Bridge;
using Towerfall.Combat;
using Towerfall.Destruction;
using Towerfall.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Towerfall.Tests.PlayMode
{
    /// <summary>
    /// TwinTowers_Definitivo in Play Mode: the same bridge behaviour as TwinTowers_Lab (support, hinging,
    /// falling, explosions, walking) with the 10-wide plastic bridge (9 colliders, one body) over 100 units
    /// between the towers, plus rockets on the 4 x 2 slabs.
    /// </summary>
    public class TwinTowersDefinitivoPlayTests
    {
        const string ScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Definitivo.unity";
        const string Log = "Logs/TwinTowersDefinitivo.txt";

        DestructionAuthority authority;
        StructureScan scan;
        TowerBridge bridge;
        Rigidbody body;
        Vector3 startPos;
        Quaternion startRot;

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        IEnumerator Load(bool keepPlayer = false)
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only.");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            authority = Object.FindAnyObjectByType<DestructionAuthority>();
            scan = authority.Scan;
            bridge = Object.FindAnyObjectByType<TowerBridge>();
            Assert.IsNotNull(bridge);
            body = bridge.GetComponent<Rigidbody>();
            if (!keepPlayer) { var pl = GameObject.Find("Prototype_Player"); if (pl != null) pl.SetActive(false); }
            yield return WaitGame(1f);
            startPos = bridge.transform.position;
            startRot = bridge.transform.rotation;
        }

        static IEnumerator WaitGame(float s)
        {
            float t0 = Time.time;
            while (Time.time - t0 < s) yield return null;
        }

        static void Report(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(Log, text + "\n");
            TestContext.WriteLine(text);
        }

        void DestroyEnd(TowerBridge.End end) { foreach (var s in end.Supports) authority.DestroyNode(s.node); }

        /// <summary>
        /// Destroys the bearing floor AND every piece of the tower right under the end (x -3..3, the
        /// end's depth, down to the island top): the facade strip under the door is gone, so nothing
        /// of the tower can catch the bridge any more.
        /// </summary>
        int Undermine(TowerBridge.End end)
        {
            int n = 0;
            for (int i = 0; i < scan.Pieces.Length; i++)
            {
                var b = scan.Pieces[i].Bounds;
                if (scan.Pieces[i].Region != end.Region || !scan.Graph.IsIntact(i)) continue;
                if (b.max.y > end.FootprintMin.y + 0.02f || b.min.y < 0f) continue;
                if (b.max.x <= end.FootprintMin.x + 0.02f || b.min.x >= end.FootprintMax.x - 0.02f) continue;
                if (b.max.z <= end.FootprintMin.z + 0.02f || b.min.z >= end.FootprintMax.z - 0.02f) continue;
                authority.DestroyNode(i);
                n++;
            }
            DestroyEnd(end);
            return n;
        }

        /// <summary>
        /// Whether every bridge collider ignores every collider of the island terrains (all = true) or
        /// none of them ignores any (all = false); also checks the towers are never ignored wholesale.
        /// </summary>
        bool IslandContacts(out int ignoredPairs, out int pairs)
        {
            ignoredPairs = pairs = 0;
            var own = bridge.GetComponentsInChildren<Collider>(true);
            foreach (var island in bridge.Islands)
                foreach (var c in island.GetComponentsInChildren<Collider>(true))
                    foreach (var o in own) { pairs++; if (Physics.GetIgnoreCollision(o, c)) ignoredPairs++; }
            return ignoredPairs == 0;
        }

        /// <summary>Pairs (bridge collider, tower collider far from both hinges) whose contact is ignored; island terrains excluded.</summary>
        int IgnoredTowerPairs()
        {
            int n = 0;
            var own = bridge.GetComponentsInChildren<Collider>(true);
            foreach (var p in scan.Pieces)
            {
                if (bridge.Islands.Any(t => p.Transform.IsChildOf(t))) continue;   // terrain pieces are scanned too: not towers
                if (p.Bounds.SqrDistance(bridge.Red.Pivot) < 16f || p.Bounds.SqrDistance(bridge.Blue.Pivot) < 16f) continue;
                foreach (var c in p.Colliders) foreach (var o in own) if (c != null && Physics.GetIgnoreCollision(o, c)) n++;
            }
            return n;
        }

        /// <summary>World height of the centre of an end (its part inside the room).</summary>
        float EndY(string child) => bridge.transform.Find(child).GetComponent<BoxCollider>().bounds.center.y;

        float Pitch => Vector3.Angle(bridge.transform.forward, Vector3.ProjectOnPlane(bridge.transform.forward, Vector3.up).normalized);

        /// <summary>Distance between the hinge point carried by the bridge and its world anchor.</summary>
        float HingeError(TowerBridge.End end)
        {
            var j = bridge.Hinge;
            return j == null ? float.MaxValue : Vector3.Distance(bridge.transform.TransformPoint(j.anchor), end.Pivot);
        }

        // ------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator BothEndsSupported_BridgeIsHorizontalAndStill()
        {
            yield return Load();
            yield return WaitGame(2f);
            Assert.AreEqual(BridgeState.Supported, bridge.State);
            Assert.IsTrue(body.isKinematic);
            Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 1e-3f);
            Assert.Less(Quaternion.Angle(startRot, bridge.transform.rotation), 0.01f);
            Assert.AreEqual(1f, bridge.Red.SupportedFraction, 1e-3f);
            Assert.AreEqual(1f, bridge.Blue.SupportedFraction, 1e-3f);
        }

        [UnityTest]
        public IEnumerator SidePiecesDestroyed_FloorRemains_StillSupported()
        {
            yield return Load();
            var support = bridge.Red.Supports.Select(s => s.node).ToHashSet();
            var side = Enumerable.Range(0, scan.Pieces.Length).Where(i =>
            {
                var p = scan.Pieces[i]; var b = p.Bounds;
                return !p.Leaf && p.Region == StructureRegion.RedIsland && !support.Contains(i) && b.min.y >= 23.5f - 0.02f && b.max.y <= 29.02f &&
                       b.max.z <= -21.9f && b.min.z >= -24.1f && Mathf.Abs(b.center.x) < 7f;
            }).ToArray();
            foreach (int i in side) authority.DestroyNode(i);
            yield return WaitGame(2f);
            Report($"Side pieces destroyed: {side.Length}; bridge {bridge.State}, red support {bridge.Red.SupportedFraction:P0}");
            Assert.Greater(side.Length, 5);
            Assert.AreEqual(BridgeState.Supported, bridge.State);
            Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 1e-3f);
        }

        [UnityTest]
        public IEnumerator RedFloorDestroyed_HeldStillByTheBlueEnd()
        {
            yield return Load();
            float y0 = EndY("End_Red");
            DestroyEnd(bridge.Red);
            yield return null; yield return null;
            Assert.AreEqual(BridgeState.HangingFromBlue, bridge.State);
            Assert.IsTrue(body.isKinematic, "held still by the other end (2026-12-12: no swinging)");
            yield return WaitGame(5f);
            float drop = y0 - EndY("End_Red");
            Report($"Red floor gone: {bridge.State}, pitch {Pitch:0.0} deg, red end dropped {drop:0.00}, hinge error {HingeError(bridge.Blue):0.000}, eval {bridge.LastEvaluationMs:0.00} ms");
            Assert.Less(Pitch, 0.05f, "it does not tilt (2026-12-12)");
            Assert.Less(Mathf.Abs(drop), 0.01f, "the red end stays where it was");
            Assert.Less(Pitch, 15f, "and comes to rest on the floor-5 facade wall still standing under it");
            Assert.IsNull(bridge.Hinge, "no hinge"); Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 0.01f, "it has not moved");
            Assert.IsTrue(bridge.gameObject.activeInHierarchy);
            Assert.AreEqual(BridgeState.HangingFromBlue, bridge.State);
        }

        [UnityTest]
        public IEnumerator BlueFloorDestroyed_HeldStillByTheRedEnd()
        {
            yield return Load();
            float y0 = EndY("End_Blue");
            DestroyEnd(bridge.Blue);
            yield return WaitGame(5f);
            float drop = y0 - EndY("End_Blue");
            Report($"Blue floor gone: {bridge.State}, pitch {Pitch:0.0} deg, blue end dropped {drop:0.00}, hinge error {HingeError(bridge.Red):0.000}");
            Assert.AreEqual(BridgeState.HangingFromRed, bridge.State);
            Assert.Less(Pitch, 0.05f);
            Assert.Less(Mathf.Abs(drop), 0.01f);
            Assert.IsNull(bridge.Hinge, "no hinge"); Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 0.01f, "it has not moved");
        }

        [UnityTest]
        public IEnumerator RedEndUndermined_HeldStillByTheBlueEnd()
        {
            yield return Load();
            int cut = Undermine(bridge.Red);
            yield return WaitGame(6f);
            Report($"Red end undermined ({cut} pieces): {bridge.State}, pitch {Pitch:0} deg, hinge error {HingeError(bridge.Blue):0.000}, centre {body.worldCenterOfMass:F1}");
            Assert.AreEqual(BridgeState.HangingFromBlue, bridge.State);
            Assert.Less(Pitch, 0.05f, "held still: it no longer swings down (2026-12-12)");
            Assert.IsNull(bridge.Hinge, "no hinge"); Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 0.01f, "it has not moved");
            Assert.IsTrue(bridge.gameObject.activeInHierarchy);
            Assert.IsFalse(bridge.IgnoresIslands);
            Assert.IsTrue(IslandContacts(out int ignored, out int pairs), $"normal collisions with the islands kept while one support holds ({ignored}/{pairs} ignored)");
        }

        [UnityTest]
        public IEnumerator OneSupportLeft_NormalCollisionsKept()
        {
            yield return Load();
            Assert.IsTrue(IslandContacts(out _, out int pairs0));
            Assert.Greater(pairs0, 0);
            DestroyEnd(bridge.Red);
            yield return WaitGame(2f);
            Assert.AreEqual(BridgeState.HangingFromBlue, bridge.State);
            bool kept = IslandContacts(out int ignored, out int pairs);
            int towers = IgnoredTowerPairs();
            Report($"One support left: islands {ignored}/{pairs} pairs ignored, tower pairs ignored away from the hinges {towers}, still resting on the red facade wall: pitch {Pitch:0.0} deg");
            Assert.IsTrue(kept, "islands still collide");
            Assert.AreEqual(0, towers, "towers still collide (only the pieces at the hinge are ignored)");
            Assert.Less(Pitch, 15f, "the remaining red wall still catches the bridge: contacts with the towers are on");
        }

        [UnityTest]
        public IEnumerator BlueEndUndermined_HeldStillByTheRedEnd()
        {
            yield return Load();
            int cut = Undermine(bridge.Blue);
            yield return WaitGame(6f);
            Report($"Blue end undermined ({cut} pieces): {bridge.State}, pitch {Pitch:0} deg, hinge error {HingeError(bridge.Red):0.000}, centre {body.worldCenterOfMass:F1}");
            Assert.AreEqual(BridgeState.HangingFromRed, bridge.State);
            Assert.Less(Pitch, 0.05f);
            Assert.IsNull(bridge.Hinge, "no hinge"); Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 0.01f, "it has not moved");
        }

        [UnityTest]
        public IEnumerator RedFloorDetaches_WithTheUpperFloors_IsNotASupport()
        {
            yield return Load();
            bool Under(Transform t, string g) { for (; t != null; t = t.parent) if (t.name == g) return true; return false; }
            var cut = Enumerable.Range(0, scan.Pieces.Length).Where(i => !scan.Pieces[i].Leaf && Under(scan.Pieces[i].Transform, "Red_Tower") &&
                          Under(scan.Pieces[i].Transform, "Floor_4") &&
                          (scan.Pieces[i].Transform.parent.name == "Walls" || scan.Pieces[i].Transform.parent.name == "Columns")).ToArray();
            foreach (int i in cut) authority.DestroyNode(i);
            yield return null; yield return null;
            bool stillExist = bridge.Red.Supports.All(s => scan.Pieces[s.node].Transform.gameObject.activeInHierarchy);
            Report($"Red floors 5-6 detached: supports still exist {stillExist}, states {string.Join(",", bridge.Red.Supports.Select(s => scan.Graph.State(s.node)).Distinct())}, bridge {bridge.State}");
            Assert.IsTrue(stillExist, "the bearing floor still exists physically (falling section)");
            Assert.AreEqual(BridgeState.HangingFromBlue, bridge.State, "a detached floor is not a structural support");
            yield return WaitGame(3f);
            Assert.IsNull(bridge.Hinge, "no hinge"); Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 0.01f, "it has not moved");
        }

        [UnityTest]
        public IEnumerator BothFloorsDestroyed_FallsWhole_AsOneBody()
        {
            yield return Load();
            DestroyEnd(bridge.Red);
            DestroyEnd(bridge.Blue);
            yield return null; yield return null;
            Assert.AreEqual(BridgeState.Falling, bridge.State);
            Assert.IsNull(bridge.Hinge);
            Assert.IsFalse(body.isKinematic);
            yield return WaitGame(4f);
            float drop = startPos.y - bridge.transform.position.y;
            Report($"Both floors gone: {bridge.State}, dropped {drop:0.00}, pitch {Pitch:0.0} deg (resting on the floor-5 facade walls still standing)");
            Assert.Greater(drop, 0.3f, "it drops as a whole");
            Assert.AreEqual(BridgeState.Falling, bridge.State, "never supported again");
            Assert.IsTrue(bridge.IgnoresIslands, "free fall: island contacts off");
            Assert.AreEqual(1, bridge.GetComponentsInChildren<Rigidbody>(true).Length);
            Assert.AreEqual(9, bridge.GetComponentsInChildren<Collider>(true).Count(c => c.enabled), "one body, never split");
        }

        [UnityTest]
        public IEnumerator BothEndsUndermined_FallsWhole_RemovedBelowKillY()
        {
            yield return Load();
            int cut = Undermine(bridge.Red) + Undermine(bridge.Blue);
            yield return null; yield return null;
            Assert.AreEqual(BridgeState.Falling, bridge.State);
            Assert.IsNull(bridge.Hinge);
            Assert.IsTrue(bridge.IgnoresIslands, "free fall: the islands no longer catch it");
            IslandContacts(out int ignored, out int pairs);
            Assert.AreEqual(pairs, ignored, "every bridge/island pair ignored");
            Assert.AreEqual(0, IgnoredTowerPairs(), "the towers are never ignored");
            int colliders = bridge.GetComponentsInChildren<Collider>(true).Count(c => c.enabled);
            // Falls freely through the islands' level (top y 0) down to killY on its own.
            float t0 = Time.time, minY = float.MaxValue, lastY = body.worldCenterOfMass.y;
            bool slowedAtIslands = false;
            while (Time.time - t0 < 10f && bridge.gameObject.activeSelf)
            {
                yield return new WaitForFixedUpdate();
                if (!bridge.gameObject.activeSelf) break;
                float y = body.worldCenterOfMass.y;
                if (y < 2f && y > -4f && body.linearVelocity.y > -5f) slowedAtIslands = true;
                minY = Mathf.Min(minY, y); lastY = y;
            }
            Report($"Both ends undermined ({cut} pieces): removed after {Time.time - t0:0.00} s, lowest centre {minY:0.0}, state {bridge.State}, stopped at the islands: {slowedAtIslands}");
            Assert.AreEqual(9, colliders, "one body, never split");
            Assert.IsFalse(slowedAtIslands, "it does not land on the islands");
            Assert.IsFalse(bridge.gameObject.activeSelf, "removed when it crosses killY");
            Assert.AreEqual(BridgeState.Gone, bridge.State);
            Assert.Less(minY, bridge.KillY + 1f);
        }

        [UnityTest]
        public IEnumerator Explosions_DoNotDamageOrMoveTheBridge_NoFragments()
        {
            yield return Load();
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            var debris = Object.FindAnyObjectByType<DebrisPool>();
            int destroyedBefore = Enumerable.Range(0, scan.Pieces.Length).Count(i => !scan.Graph.IsIntact(i));
            foreach (float z in new[] { -50f, -73f, -96f })   // red span, reserved square, blue span
            {
                explosions.Detonate(new Vector3(0f, 24.3f, z));   // on the deck, far from both towers
                yield return new WaitForFixedUpdate();
            }
            yield return WaitGame(1f);
            int destroyedAfter = Enumerable.Range(0, scan.Pieces.Length).Count(i => !scan.Graph.IsIntact(i));
            Report($"3 blasts on the deck: pieces hit {authority.LastExplosionHits}, destroyed {destroyedAfter - destroyedBefore}, debris {debris.ActiveCount}, bridge moved {Vector3.Distance(startPos, bridge.transform.position):0.0000}");
            Assert.AreEqual(destroyedBefore, destroyedAfter, "nothing destroyed: the bridge is not destructible");
            Assert.AreEqual(0, debris.ActiveCount, "no fragments");
            Assert.AreEqual(BridgeState.Supported, bridge.State);
            Assert.Less(Vector3.Distance(startPos, bridge.transform.position), 1e-3f);
            Assert.AreEqual(9, bridge.GetComponentsInChildren<Collider>(true).Count(c => c.enabled));
        }

        [UnityTest]
        public IEnumerator Player_WalksAcross_FromTheRedRoomToTheBlueRoom()
        {
            yield return Load(keepPlayer: true);
            var player = Object.FindAnyObjectByType<PrototypePlayerController>();
            player.enabled = false;
            var cc = player.GetComponent<CharacterController>();
            Assert.AreEqual(1.8f, cc.height, 1e-4f);
            cc.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(0f, 24.05f, -16f), Quaternion.Euler(0f, 180f, 0f));
            cc.enabled = true;
            float vy = 0f, t0 = Time.time, minY = 99f;
            while (Time.time - t0 < 25f && player.transform.position.z > -128f)
            {
                yield return null;
                float dt = Time.deltaTime;
                vy = cc.isGrounded ? -2f : vy - 20f * dt;
                cc.Move(new Vector3(0f, vy * dt, -6f * dt));
                minY = Mathf.Min(minY, player.transform.position.y);
            }
            var pos = player.transform.position;
            Report($"Walk: from red room z -16 to z {pos.z:0.0} in {Time.time - t0:0.0} s, lowest y {minY:0.00}");
            Assert.Less(pos.z, -127.9f, "reached the blue room (inner face -124)");
            Assert.Greater(minY, 23.9f, "never dropped: no step and no gap");
            Assert.AreEqual(BridgeState.Supported, bridge.State);
        }

        [UnityTest]
        public IEnumerator Rockets_On4x2Slabs_DestroyAndDetach_TowerStillStands()
        {
            yield return Load();
            var explosions = Object.FindAnyObjectByType<ExplosionSystem>();
            var debris = Object.FindAnyObjectByType<DebrisPool>();
            int intact0 = scan.Graph.IntactCount;
            // Floor 2 of the red tower, in the room (centre line and beside it), and a floor-6 slab near the bridge.
            foreach (var p in new[] { new Vector3(0f, 5f, -8f), new Vector3(-6f, 5f, -2f), new Vector3(6f, 5f, 4f), new Vector3(-6f, 24.3f, -14f) })
            {
                explosions.Detonate(p);
                yield return new WaitForFixedUpdate();
            }
            yield return WaitGame(2f);
            int lost = intact0 - scan.Graph.IntactCount;
            var connected = scan.Graph.ComputeSupportFull();
            int floating = Enumerable.Range(0, scan.Pieces.Length).Count(i => scan.Graph.IsIntact(i) && !scan.Graph.IsLeaf(i) && !connected[i]);
            Report($"4 rockets on the slabs: {lost} pieces lost (destroyed + detached), debris {debris.ActiveCount}, intact but unsupported {floating}, bridge {bridge.State}");
            Assert.Greater(lost, 0, "the slabs take damage and break");
            Assert.AreEqual(0, floating, "every intact piece is still connected to its anchors");
            Assert.AreEqual(20, scan.Graph.CountIntactAnchors(StructureRegion.RedIsland));
            Assert.AreEqual(BridgeState.Supported, bridge.State, "the bridge bearing floor is not hit");
        }
    }
}
