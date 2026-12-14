using System;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Towerfall.NetGame;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Network assets of the online match (new files only; PF_NetPlayer and MP_NetTest are referenced, never changed):
    ///   PF_NetMatch   in-match NetworkObject: NetMatchState + NetDestructionSync + DestructionLog (as in MP_NetTest);
    ///   PF_NetLobby   session NetworkObject: NetLobbyState (players n/4 for everyone, survives the map load);
    ///   NetPrefabs_Game  network prefab list: PF_NetPlayer, PF_NetMatch, PF_NetLobby;
    ///   PF_NetSession persistent session: NetworkManager (scene management, connection approval, tick 30 like
    ///                 MP_NetTest, NO player prefab: NetGameFlow creates the players once the map is loaded),
    ///                 UnityTransport, NetSessionService (Relay codes, 4 players), NetGameFlow, NetMatchHud.
    /// </summary>
    public static class NetGameAssetsBuilder
    {
        public const string PrefabDir = "Assets/_Towerfall/Prefabs/Net";
        public const string DataDir = "Assets/_Towerfall/Data/Net";
        public const string NetPlayerPrefab = "Assets/_Scratch/Multiplayer/Net/PF_NetPlayer.prefab";
        public const string SessionPath = PrefabDir + "/PF_NetSession.prefab";
        public const string MatchPath = PrefabDir + "/PF_NetMatch.prefab";
        public const string LobbyPath = PrefabDir + "/PF_NetLobby.prefab";
        public const string ListPath = DataDir + "/NetPrefabs_Game.asset";

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            Folder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }

        static GameObject Save(GameObject go, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        public static GameObject EnsureAll()
        {
            Folder(PrefabDir);
            Folder(DataDir);
            var netPlayer = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayerPrefab) ?? throw new InvalidOperationException("Missing " + NetPlayerPrefab);

            // In-match object (same components as MP_NetTest's in-scene "NetMatchState" object).
            var match = new GameObject("PF_NetMatch");
            match.AddComponent<NetworkObject>();
            match.AddComponent<NetMatchState>();
            var log = match.AddComponent<DestructionLog>();
            var sync = match.AddComponent<NetDestructionSync>();
            var so = new SerializedObject(sync); so.FindProperty("log").objectReferenceValue = log; so.ApplyModifiedPropertiesWithoutUndo();
            var matchPrefab = Save(match, MatchPath);

            var lobby = new GameObject("PF_NetLobby");
            lobby.AddComponent<NetworkObject>();
            lobby.AddComponent<NetLobbyState>();
            var lobbyPrefab = Save(lobby, LobbyPath);

            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(ListPath);
            if (list == null) { list = ScriptableObject.CreateInstance<NetworkPrefabsList>(); AssetDatabase.CreateAsset(list, ListPath); }
            foreach (var p in new[] { netPlayer, matchPrefab, lobbyPrefab })
                if (!System.Linq.Enumerable.Any(list.PrefabList, x => x.Prefab == p)) list.Add(new NetworkPrefab { Prefab = p });
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();

            var session = new GameObject("PF_NetSession");
            var transport = session.AddComponent<UnityTransport>();
            var nm = session.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                PlayerPrefab = null,
                EnableSceneManagement = true,
                ConnectionApproval = true,
                TickRate = 30,
                ClientConnectionBufferTimeout = 10,
            };
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);
            session.AddComponent<NetSessionService>();
            var flow = session.AddComponent<NetGameFlow>();
            var fso = new SerializedObject(flow);
            fso.FindProperty("playerPrefab").objectReferenceValue = netPlayer;
            fso.FindProperty("matchPrefab").objectReferenceValue = matchPrefab;
            fso.FindProperty("lobbyPrefab").objectReferenceValue = lobbyPrefab;
            fso.ApplyModifiedPropertiesWithoutUndo();
            session.AddComponent<NetMatchHud>();
            var sessionPrefab = Save(session, SessionPath);
            AssetDatabase.SaveAssets();
            return sessionPrefab;
        }
    }
}
