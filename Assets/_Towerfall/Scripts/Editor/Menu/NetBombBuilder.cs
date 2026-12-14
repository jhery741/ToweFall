using System;
using System.Linq;
using Towerfall.Netcode;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Bomb assets (new files only, plus two small links): M_Bomb + PM_Bomb (Art/Bomb), PF_NetBomb (Prefabs/Net,
    /// registered in NetPrefabs_Game) and the NetBombThrower on PF_NetPlayer (pointing at PF_NetBomb).
    /// PF_NetBomb: sphere r = 0.25 m on the Default layer, Rigidbody (5 kg, continuous collision, interpolation),
    /// bouncy physics material, NetworkObject + NetworkTransform (host authority) + NetworkRigidbody + NetBomb.
    /// </summary>
    public static class NetBombBuilder
    {
        const string ArtDir = "Assets/_Towerfall/Art/Bomb";
        const string MaterialPath = ArtDir + "/M_Bomb.mat";
        const string PhysicsPath = ArtDir + "/PM_Bomb.physicMaterial";
        public const string BombPath = NetGameAssetsBuilder.PrefabDir + "/PF_NetBomb.prefab";
        const float Radius = 0.25f;

        [MenuItem("Towerfall/Build Net Bomb")]
        public static void BuildFromMenu() => Debug.Log(Build());

        public static string Build()
        {
            if (!AssetDatabase.IsValidFolder(ArtDir)) AssetDatabase.CreateFolder("Assets/_Towerfall/Art", "Bomb");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP Lit shader missing"));
                mat.SetColor("_BaseColor", new Color(0.07f, 0.07f, 0.08f));
                mat.SetFloat("_Metallic", 0.35f); mat.SetFloat("_Smoothness", 0.55f);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsPath);
            if (pm == null)
            {
                pm = new PhysicsMaterial("PM_Bomb")
                {
                    bounciness = 0.45f, dynamicFriction = 0.45f, staticFriction = 0.55f,
                    bounceCombine = PhysicsMaterialCombine.Maximum, frictionCombine = PhysicsMaterialCombine.Average,
                };
                AssetDatabase.CreateAsset(pm, PhysicsPath);
            }

            var go = new GameObject("PF_NetBomb") { layer = 0 };
            go.AddComponent<NetworkObject>();
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 5f; rb.linearDamping = 0.05f; rb.angularDamping = 0.25f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var col = go.AddComponent<SphereCollider>(); col.radius = Radius; col.sharedMaterial = pm;
            go.AddComponent<NetworkTransform>();
            go.AddComponent<NetworkRigidbody>();
            go.AddComponent<NetBomb>();
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "Body";
            UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = Vector3.one * Radius * 2f;
            body.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, BombPath);
            UnityEngine.Object.DestroyImmediate(go);

            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(NetGameAssetsBuilder.ListPath) ?? throw new InvalidOperationException("Missing " + NetGameAssetsBuilder.ListPath);
            if (!list.PrefabList.Any(x => x.Prefab == prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);

            var root = PrefabUtility.LoadPrefabContents(NetGameAssetsBuilder.NetPlayerPrefab);
            try
            {
                var thrower = root.GetComponent<NetBombThrower>() ?? root.AddComponent<NetBombThrower>();
                var so = new SerializedObject(thrower); so.FindProperty("bombPrefab").objectReferenceValue = prefab; so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, NetGameAssetsBuilder.NetPlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            return $"PF_NetBomb built ({BombPath}), in the network prefab list ({list.PrefabList.Count} prefabs), NetBombThrower on PF_NetPlayer|";
        }
    }
}
