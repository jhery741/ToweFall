using System;
using Towerfall.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Final-delivery extras (2026-12-05):
    ///   Art/NetFx: M_NetFx_Glow (URP Unlit), M_NetFx_Additive (URP Particles/Unlit, additive), M_NetFx_Lit (URP Lit);
    ///   PF_NetMatch: NetMatchDirector (timer, events, mines, crates, stats, feed) + NetFxLibrary (those materials);
    ///   PF_NetPlayer: NetPlayerAbilities (hook, mines, guard) + NetPlayerAnimFx (procedural poses and effects).
    /// Idempotent: existing materials / components are kept and only re-linked.
    /// </summary>
    public static class NetMatchExtrasBuilder
    {
        const string ArtDir = "Assets/_Towerfall/Art/NetFx";

        [MenuItem("Towerfall/Build Match Extras")]
        public static void BuildFromMenu() => Debug.Log(Build());

        static Shader Find(string name) => Shader.Find(name) ?? throw new InvalidOperationException(name + " missing");

        static Material Get(string name, Func<Material> create)
        {
            string path = $"{ArtDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = create(); m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        public static string Build()
        {
            if (!AssetDatabase.IsValidFolder(ArtDir)) AssetDatabase.CreateFolder("Assets/_Towerfall/Art", "NetFx");
            var glow = Get("M_NetFx_Glow", () =>
            {
                var m = new Material(Find("Universal Render Pipeline/Unlit"));
                m.SetColor("_BaseColor", Color.white);
                m.enableInstancing = true;
                return m;
            });
            var additive = Get("M_NetFx_Additive", () =>
            {
                var m = new Material(Find("Universal Render Pipeline/Particles/Unlit"));
                m.SetFloat("_Surface", 1f);                       // transparent
                m.SetFloat("_Blend", 2f);                         // additive
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.EnableKeyword("_BLENDMODE_ADD");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetColor("_BaseColor", Color.white);
                return m;
            });
            var lit = Get("M_NetFx_Lit", () =>
            {
                var m = new Material(Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.25f); m.SetFloat("_Metallic", 0f);
                m.enableInstancing = true;
                return m;
            });

            var match = PrefabUtility.LoadPrefabContents(NetGameAssetsBuilder.MatchPath);
            try
            {
                var director = match.GetComponent<NetMatchDirector>() ?? match.AddComponent<NetMatchDirector>();
                // 2026-12-05 tuning (the prefab keeps serialized values, so code defaults alone do not change them)
                var dso = new SerializedObject(director);
                dso.FindProperty("meteorCount").intValue = 18;
                dso.FindProperty("windSpeed").floatValue = 9.1f;                              // 2026-12-06: +40 %
                dso.FindProperty("quakeShoveSpeed").vector2Value = new Vector2(3.5f, 6.3f);   // 2026-12-06: +40 %
                dso.FindProperty("quakeShoveUp").vector2Value = new Vector2(0.84f, 2.52f);
                dso.ApplyModifiedPropertiesWithoutUndo();
                var lib = match.GetComponent<NetFxLibrary>() ?? match.AddComponent<NetFxLibrary>();
                lib.glow = glow; lib.additive = additive; lib.lit = lit;
                PrefabUtility.SaveAsPrefabAsset(match, NetGameAssetsBuilder.MatchPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(match); }

            var player = PrefabUtility.LoadPrefabContents(NetGameAssetsBuilder.NetPlayerPrefab);
            try
            {
                if (player.GetComponent<NetPlayerAbilities>() == null) player.AddComponent<NetPlayerAbilities>();
                if (player.GetComponent<NetPlayerAnimFx>() == null) player.AddComponent<NetPlayerAnimFx>();
                PrefabUtility.SaveAsPrefabAsset(player, NetGameAssetsBuilder.NetPlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            AssetDatabase.SaveAssets();
            return "Match extras built: materials in " + ArtDir + "; NetMatchDirector + NetFxLibrary on PF_NetMatch; NetPlayerAbilities + NetPlayerAnimFx on PF_NetPlayer|";
        }
    }
}
