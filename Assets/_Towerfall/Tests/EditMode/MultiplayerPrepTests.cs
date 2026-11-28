using NUnit.Framework;
using Towerfall.Destruction;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using UnityEngine;

namespace Towerfall.Tests
{
    /// <summary>Multiplayer preparation (no networking): authority switch, player identity, map fingerprint.</summary>
    public class MultiplayerPrepTests
    {
        GameObject a, b, mapA, mapB;

        [TearDown]
        public void TearDown()
        {
            foreach (var go in new[] { a, b, mapA, mapB }) if (go != null) Object.DestroyImmediate(go);
            GameAuthority.Set(GameAuthority.Mode.Offline);
        }

        [Test]
        public void GameAuthority_OfflineAndHostDecide_ClientDoesNot()
        {
            Assert.AreEqual(GameAuthority.Mode.Offline, GameAuthority.Current);
            Assert.IsTrue(GameAuthority.HasAuthority);
            int changes = 0; System.Action<GameAuthority.Mode> h = _ => changes++;
            GameAuthority.Changed += h;
            try
            {
                GameAuthority.Set(GameAuthority.Mode.Client);
                Assert.IsFalse(GameAuthority.HasAuthority);
                GameAuthority.Set(GameAuthority.Mode.Host);
                Assert.IsTrue(GameAuthority.HasAuthority);
                GameAuthority.Set(GameAuthority.Mode.Host);      // same mode: no event
                Assert.AreEqual(2, changes);
            }
            finally { GameAuthority.Changed -= h; }
        }

        [Test]
        public void PlayerIdentity_UsesTheTeamMemberIdAndTeam()
        {
            a = new GameObject("A"); var ia = a.AddComponent<PlayerIdentity>();
            b = new GameObject("B"); var ib = b.AddComponent<PlayerIdentity>();
            Assert.IsNotNull(a.GetComponent<TeamMember>(), "PlayerIdentity requires a TeamMember");
            Assert.AreNotEqual(0UL, ia.PlayerId);
            Assert.AreNotEqual(ia.PlayerId, ib.PlayerId);
            Assert.AreEqual(a.GetComponent<TeamMember>().PlayerId, ia.PlayerId);
            ia.Team = Team.Red; ib.Team = Team.Blue;
            Assert.AreEqual(Team.Blue, b.GetComponent<TeamMember>().Team);
            a.GetComponent<TeamMember>().AssignPlayerId(1000);       // the future network id goes through TeamMember
            Assert.AreEqual(1000UL, ia.PlayerId);
            StringAssert.Contains("1000", ia.DisplayName);
        }

        [Test]
        public void PlayerIdentity_ControlChangeRaisesOneEvent()
        {
            a = new GameObject("A"); var id = a.AddComponent<PlayerIdentity>();
            int events = 0; id.ControlChanged += _ => events++;
            Assert.IsTrue(id.IsLocal);
            id.SetControl(PlayerControl.Remote);
            id.SetControl(PlayerControl.Remote);
            Assert.IsFalse(id.IsLocal);
            Assert.AreEqual(1, events);
            id.SetControl(PlayerControl.Local);
            Assert.AreEqual(2, events);
        }

        static GameObject BuildMap(string thirdName)
        {
            var root = new GameObject(StructureSceneScanner.MapRootName);
            var island = new GameObject("Red_Island").transform; island.SetParent(root.transform);
            string[] names = { "B_StoneA_0_0_0", "B_StoneA_0_1_0", thirdName };
            for (int i = 0; i < names.Length; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = names[i]; c.transform.SetParent(island);
                c.transform.position = new Vector3(0.5f, 0.5f + i, 0.5f);
            }
            return root;
        }

        [Test]
        public void MapFingerprint_SameMapSameValue_DifferentMapDifferentValue()
        {
            mapA = BuildMap("B_StoneA_0_2_0");
            var scanA = StructureSceneScanner.Scan(mapA, null);
            uint fa = DestructionLog.MapFingerprint(scanA);
            Object.DestroyImmediate(mapA);
            mapB = BuildMap("B_StoneA_0_2_0");
            Assert.AreEqual(fa, DestructionLog.MapFingerprint(StructureSceneScanner.Scan(mapB, null)), "same map, same fingerprint");
            Object.DestroyImmediate(mapB);
            mapB = BuildMap("B_StoneB_0_2_0");
            Assert.AreNotEqual(fa, DestructionLog.MapFingerprint(StructureSceneScanner.Scan(mapB, null)), "another map, another fingerprint");
            Assert.AreEqual(3, scanA.Pieces.Length);
            var ids = DestructionLog.StableIds(scanA, new[] { 0, 2 });
            Assert.AreEqual(scanA.Pieces[0].StableId, ids[0]);
            Assert.AreEqual(scanA.Pieces[2].StableId, ids[1]);
        }
    }
}
