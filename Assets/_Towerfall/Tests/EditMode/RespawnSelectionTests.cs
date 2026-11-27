using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.Player;
using Towerfall.Spawners;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Tests
{
    /// <summary>Deterministic respawn selection (pure rule) and the lab wiring.</summary>
    public class RespawnSelectionTests
    {
        [Test]
        public void LeastRecentlyUsed_PicksTheOldest_TiesGoToTheStableOrder()
        {
            Assert.AreEqual(-1, SpawnSelection.LeastRecentlyUsed(new long[0]), "no candidate");
            Assert.AreEqual(0, SpawnSelection.LeastRecentlyUsed(new long[] { 0, 0, 0 }), "never used: first in order");
            Assert.AreEqual(1, SpawnSelection.LeastRecentlyUsed(new long[] { 5, 2, 9 }));
            Assert.AreEqual(1, SpawnSelection.LeastRecentlyUsed(new long[] { 3, 0, 0, 7 }), "tie -> lowest index");
        }

        [Test]
        public void LeastRecentlyUsed_CyclesThroughEveryCandidate_AndRepeatsTheSameSequence()
        {
            List<int> Run()
            {
                var stamps = new long[5];
                long counter = 0;
                var order = new List<int>();
                for (int i = 0; i < 12; i++)
                {
                    int pick = SpawnSelection.LeastRecentlyUsed(stamps);
                    order.Add(pick);
                    stamps[pick] = ++counter;
                }
                return order;
            }
            var a = Run();
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 0, 1, 2, 3, 4, 0, 1 }, a);
            CollectionAssert.AreEqual(a, Run(), "deterministic");
        }

        [Test]
        public void Lab_PlayerIsRed_AndConnectedToTheRespawnService()
        {
            const string lab = "Assets/_Towerfall/Scenes/RedTower_Lab.unity";
            var scene = SceneManager.GetSceneByPath(lab);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(lab, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var player = roots.Select(g => g.GetComponentInChildren<PrototypePlayerController>(true)).First(c => c != null);
                var service = roots.First(g => g.name == "RedTower_Spawners").GetComponent<RespawnService>();
                Assert.IsNotNull(service);
                Assert.AreSame(service, player.RespawnService);
                Assert.IsNotNull(service.Registry);
                Assert.AreEqual(Team.Red, player.GetComponent<TeamMember>().Team);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
