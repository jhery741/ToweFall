using System.Linq;
using NUnit.Framework;
using Towerfall.Netcode;
using Towerfall.NetGame;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    /// <summary>Network assets of the online match (read only).</summary>
    public class NetGameAssetsTests
    {
        static GameObject Load(string path) { var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); Assert.IsNotNull(go, path); return go; }

        [Test]
        public void Session_HasSceneManagement_Approval_NoPlayerPrefab_GamePrefabs()
        {
            var s = Load("Assets/_Towerfall/Prefabs/Net/PF_NetSession.prefab");
            var nm = s.GetComponent<NetworkManager>();
            Assert.IsNotNull(s.GetComponent<UnityTransport>());
            Assert.IsNotNull(s.GetComponent<NetSessionService>(), "the existing session service (Relay, 4 players)");
            Assert.IsNotNull(s.GetComponent<NetGameFlow>());
            Assert.IsNotNull(s.GetComponent<NetMatchHud>());
            var cfg = nm.NetworkConfig;
            Assert.IsTrue(cfg.EnableSceneManagement, "the host loads the map for everyone");
            Assert.IsTrue(cfg.ConnectionApproval, "host approval (slots, 5th refused)");
            Assert.IsNull(cfg.PlayerPrefab, "players are created by NetGameFlow once the map is loaded");
            var prefabs = cfg.Prefabs.NetworkPrefabsLists.SelectMany(l => l.PrefabList).Select(p => p.Prefab.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "PF_NetPlayer", "PF_NetMatch", "PF_NetLobby", "PF_NetBomb" }, prefabs);
            var flow = new SerializedObject(s.GetComponent<NetGameFlow>());
            Assert.AreEqual("Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab", AssetDatabase.GetAssetPath(flow.FindProperty("playerPrefab").objectReferenceValue), "the existing network player");
            Assert.AreEqual(8, NetSessionService.MaxPlayers, "2026-12-13: 8 players (4 vs 4)");
        }

        [Test]
        public void MatchObject_ReusesTheExistingSyncComponents()
        {
            var m = Load("Assets/_Towerfall/Prefabs/Net/PF_NetMatch.prefab");
            Assert.IsNotNull(m.GetComponent<NetworkObject>());
            Assert.IsNotNull(m.GetComponent<NetMatchState>());
            Assert.IsNotNull(m.GetComponent<Towerfall.Multiplayer.DestructionLog>());
            var sync = m.GetComponent<NetDestructionSync>();
            Assert.IsNotNull(sync);
            Assert.AreSame(m.GetComponent<Towerfall.Multiplayer.DestructionLog>(), new SerializedObject(sync).FindProperty("log").objectReferenceValue);
        }

        [Test]
        public void Spawns_EightDifferentPoints_FourPerTower()
        {
            // 2026-12-13: one fallback point per slot of the 8 players (the first appearance is on a random platform)
            var s = NetGameFlow.SlotSpawns;
            Assert.AreEqual(Towerfall.Netcode.NetSessionService.MaxPlayers, s.Length);
            Assert.AreEqual(8, s.Select(x => x.feet).Distinct().Count());
            Assert.IsTrue(s.Where((x, i) => i % 2 == 0).All(x => x.feet.z > -73f && x.yaw == 0f), "even slots: red tower, facing +Z");
            Assert.IsTrue(s.Where((x, i) => i % 2 == 1).All(x => x.feet.z < -73f && x.yaw == 180f), "odd slots: blue tower, facing -Z");
        }

        [Test]
        public void MainMenu_LobbyPanelWired()
        {
            const string path = "Assets/_Towerfall/Scenes/MainMenu.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var lobby = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MatchLobbyPanel>(true)).Single();
                var so = new SerializedObject(lobby);
                var it = so.GetIterator();
                for (bool enter = true; it.NextVisible(enter); enter = false)
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.name != "m_Script") Assert.IsNotNull(it.objectReferenceValue, it.name);
                Assert.AreEqual("Assets/_Towerfall/Prefabs/Net/PF_NetSession.prefab", AssetDatabase.GetAssetPath(so.FindProperty("sessionPrefab").objectReferenceValue));
                Assert.AreEqual(0, scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<NetworkManager>(true)).Count(), "no NetworkManager in the menu scene (created once, persistent)");
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void MainMenu_WaitingRoom_TwoPlacesPerTeam_Wired_HiddenAtStart()
        {
            const string path = "Assets/_Towerfall/Scenes/MainMenu.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
                var room = all.Single(t => t.name == "Panel_SalaEspera");
                Assert.IsFalse(room.gameObject.activeSelf, "hidden until a session exists");
                Assert.IsNotNull(room.Find("Equipo_Rojo")); Assert.IsNotNull(room.Find("Equipo_Azul"));
                var lobby = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MatchLobbyPanel>(true)).Single();
                var so = new SerializedObject(lobby);
                foreach (var field in new[] { "redNames", "redStates", "blueNames", "blueStates" })
                {
                    var arr = so.FindProperty(field);
                    Assert.AreEqual(4, arr.arraySize, field + " (four places per team)");
                    for (int i = 0; i < 4; i++)
                    {
                        var t = arr.GetArrayElementAtIndex(i).objectReferenceValue as UnityEngine.UI.Text;
                        Assert.IsNotNull(t, $"{field}[{i}]");
                        Assert.AreEqual(field.StartsWith("red") ? "Equipo_Rojo" : "Equipo_Azul", t.transform.parent.parent.name, $"{field}[{i}] in its team column");
                    }
                }
                var ctrl = new SerializedObject(scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Towerfall.Menu.MainMenuController>(true)).Single());
                Assert.AreEqual(room.gameObject, ctrl.FindProperty("lobbyPanel").objectReferenceValue);
                Assert.IsNotNull(ctrl.FindProperty("lobbyBackButton").objectReferenceValue);
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }
    
        [Test]
        public void BlueTeamDesign_TripoKnight_SameSkeleton_WiredInThePlayerPrefab()
        {
            const string red = "Assets/Characters/Knight/tripo_convert_6ef4aafc-3b63-45e4-9aed-58d16625e3e6.fbx";
            const string blue = "Assets/Characters/KnightBlue/tripo_convert_453ef675-604b-4094-9ca6-fa7292fdc16f.fbx";
            var redSmr = Load(red).GetComponentInChildren<SkinnedMeshRenderer>(true);
            var blueSmr = Load(blue).GetComponentInChildren<SkinnedMeshRenderer>(true);
            CollectionAssert.AreEqual(redSmr.bones.Select(b => b.name).ToArray(), blueSmr.bones.Select(b => b.name).ToArray(), "same bones, same order");
            for (int i = 0; i < redSmr.bones.Length; i++)
                Assert.Less(Vector3.Distance(redSmr.bones[i].position, blueSmr.bones[i].position), 0.001f, "same rest pose: " + redSmr.bones[i].name);
            var player = Load("Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab");
            var skin = player.GetComponent<TeamSkin>();
            Assert.IsNotNull(skin, "TeamSkin on the player");
            Assert.AreEqual(red, AssetDatabase.GetAssetPath(skin.RedMesh)); Assert.AreEqual(redSmr.sharedMesh.name, skin.RedMesh.name);
            Assert.AreEqual(blue, AssetDatabase.GetAssetPath(skin.BlueMesh), "the downloaded blue mesh, not a tint of the red one");
            Assert.AreEqual(blueSmr.sharedMesh.name, skin.BlueMesh.name);
            var mats = new SerializedObject(skin).FindProperty("blueMaterials");
            Assert.AreEqual(1, mats.arraySize);
            var mat = (Material)mats.GetArrayElementAtIndex(0).objectReferenceValue;
            Assert.AreEqual("azul_basecolor", mat.GetTexture("_BaseMap").name, "downloaded base colour");
            Assert.AreEqual("azul_normal", mat.GetTexture("_BumpMap").name, "downloaded normal map");
            Assert.AreEqual(1, player.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.sharedMesh == skin.RedMesh), "one knight body, red in the prefab");
            Assert.IsNotNull(Resources.Load<Sprite>(MatchLobbyPanel.PortraitRed), "red portrait");
            Assert.IsNotNull(Resources.Load<Sprite>(MatchLobbyPanel.PortraitBlue), "blue portrait");
        }

        [Test]
        public void MainMenu_WaitingRoom_Name_Ready_Portraits_Wired()
        {
            const string path = "Assets/_Towerfall/Scenes/MainMenu.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var lobby = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MatchLobbyPanel>(true)).Single();
                var so = new SerializedObject(lobby);
                var input = so.FindProperty("nameInput").objectReferenceValue as UnityEngine.UI.InputField;
                Assert.IsNotNull(input, "name field");
                Assert.IsFalse(input.textComponent.supportRichText, "typed text is never rich text");
                var ready = so.FindProperty("readyButton").objectReferenceValue as UnityEngine.UI.Button;
                Assert.IsNotNull(ready, "READY button");
                Assert.AreEqual("Panel_SalaEspera", input.transform.parent.name);
                Assert.AreEqual("Panel_SalaEspera", ready.transform.parent.name);
                foreach (var (field, team) in new[] { ("redPortraits", "Portrait_Red"), ("bluePortraits", "Portrait_Blue") })
                {
                    var arr = so.FindProperty(field);
                    Assert.AreEqual(4, arr.arraySize, field + " (four places per team)");
                    for (int i = 0; i < 4; i++)
                    {
                        var img = arr.GetArrayElementAtIndex(i).objectReferenceValue as UnityEngine.UI.Image;
                        Assert.IsNotNull(img, $"{field}[{i}]");
                        Assert.AreEqual(team, img.sprite != null ? img.sprite.name : "", $"{field}[{i}] shows its team design");
                    }
                }
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void Bomb_Prefab_Physics_Network_Fuse_AndThePlayerCanDropIt()
        {
            var bomb = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Towerfall/Prefabs/Net/PF_NetBomb.prefab");
            Assert.IsNotNull(bomb);
            var rb = bomb.GetComponent<Rigidbody>();
            Assert.IsNotNull(rb); Assert.IsFalse(rb.isKinematic); Assert.IsTrue(rb.useGravity);
            Assert.AreEqual(CollisionDetectionMode.ContinuousDynamic, rb.collisionDetectionMode, "no tunnelling through blocks");
            var col = bomb.GetComponent<SphereCollider>();
            Assert.IsNotNull(col); Assert.IsFalse(col.isTrigger);
            Assert.IsNotNull(col.sharedMaterial); Assert.Greater(col.sharedMaterial.bounciness, 0.2f, "it bounces");
            Assert.IsNotNull(bomb.GetComponent<Unity.Netcode.NetworkObject>());
            Assert.IsNotNull(bomb.GetComponent<Unity.Netcode.Components.NetworkTransform>());
            Assert.IsNotNull(bomb.GetComponent<Unity.Netcode.Components.NetworkRigidbody>());
            var nb = bomb.GetComponent<Towerfall.Netcode.NetBomb>();
            Assert.IsNotNull(nb); Assert.AreEqual(3f, nb.Fuse);
            Assert.IsTrue(bomb.GetComponentsInChildren<Renderer>().Length > 0);
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab");
            var thrower = player.GetComponent<Towerfall.Netcode.NetBombThrower>();
            Assert.IsNotNull(thrower, "the player can drop bombs");
            Assert.AreEqual(bomb, thrower.BombPrefab);
        }
    }
}
