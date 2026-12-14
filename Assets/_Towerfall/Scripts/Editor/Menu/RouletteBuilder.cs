using System;
using System.IO;
using System.Linq;
using Towerfall.NetGame;
using Towerfall.Netcode;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Ability roulette (2026-12-09, replaces the domination point / flag):
    ///   Art/Roulette: M_Roulette_Frame (gold frame), M_Roulette_Wheel (unlit, alpha clip: the wheel picture is drawn by
    ///   code, RouletteArt), M_Roulette_Pointer;
    ///   Prefabs/Roulette/PF_AbilityRoulette: base, pole, two-faced wheel (one face towards each tower) and a pointer on
    ///   top; render only (every collider removed), RouletteView;
    ///   PF_NetMatch: NetAbilityRoulette (pointing at the wheel) instead of NetDominationPoint, and the match clock of
    ///   NetMatchDirector at 600 s (the roulette calendar is built on 10 minutes).
    /// Idempotent.
    /// </summary>
    public static class RouletteBuilder
    {
        const string ArtDir = "Assets/_Towerfall/Art/Roulette";
        const string PrefabDir = "Assets/_Towerfall/Prefabs/Roulette";
        public const string ViewPath = PrefabDir + "/PF_AbilityRoulette.prefab";
        const string MatchPath = "Assets/_Towerfall/Prefabs/Net/PF_NetMatch.prefab";
        public const float WheelCentre = 3.7f, WheelRadius = 1.6f;

        [MenuItem("Towerfall/Build Ability Roulette")]
        public static void BuildFromMenu() => Debug.Log(Build());

        static Material Lit(string name, Color color, float metallic, float smooth)
        {
            string path = $"{ArtDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static string Build()
        {
            Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh();
            var frame = Lit("M_Roulette_Frame", new Color(0.78f, 0.58f, 0.24f), 0.6f, 0.55f);
            var pointer = Lit("M_Roulette_Pointer", new Color(0.92f, 0.16f, 0.12f), 0.1f, 0.6f);
            string wheelPath = $"{ArtDir}/M_Roulette_Wheel.mat";
            var wheel = AssetDatabase.LoadAssetAtPath<Material>(wheelPath);
            if (wheel == null) { wheel = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(wheel, wheelPath); }
            wheel.SetColor("_BaseColor", Color.white);
            wheel.SetFloat("_AlphaClip", 1f); wheel.SetFloat("_Cutoff", 0.5f); wheel.EnableKeyword("_ALPHATEST_ON");
            wheel.SetOverrideTag("RenderType", "TransparentCutout"); wheel.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(wheel);

            // ---- the wheel (render only)
            var root = new GameObject("PF_AbilityRoulette");
            try
            {
                GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
                {
                    var go = GameObject.CreatePrimitive(type);
                    go.name = name;
                    UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = scale;
                    go.GetComponent<Renderer>().sharedMaterial = mat;
                    return go;
                }
                Part("Base", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.1f, 0f), Vector3.zero, new Vector3(1.8f, 0.1f, 1.8f), frame);
                Part("Pole", PrimitiveType.Cylinder, root.transform, new Vector3(0f, WheelCentre * 0.5f, 0f), Vector3.zero, new Vector3(0.24f, WheelCentre * 0.5f, 0.24f), frame);
                Part("Rim", PrimitiveType.Cylinder, root.transform, new Vector3(0f, WheelCentre, 0f), new Vector3(90f, 0f, 0f), new Vector3(WheelRadius * 2.12f, 0.07f, WheelRadius * 2.12f), frame);
                var front = new GameObject("Wheel_Front").transform; front.SetParent(root.transform, false); front.localPosition = new Vector3(0f, WheelCentre, -0.085f);
                var back = new GameObject("Wheel_Back").transform; back.SetParent(root.transform, false); back.localPosition = new Vector3(0f, WheelCentre, 0.085f);
                back.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var f1 = Part("Face", PrimitiveType.Quad, front, Vector3.zero, Vector3.zero, Vector3.one * WheelRadius * 2f, wheel);
                var f2 = Part("Face", PrimitiveType.Quad, back, Vector3.zero, Vector3.zero, Vector3.one * WheelRadius * 2f, wheel);
                var tip = Part("Pointer", PrimitiveType.Cube, root.transform, new Vector3(0f, WheelCentre + WheelRadius + 0.12f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.36f, 0.36f, 0.34f), pointer);
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                var view = root.AddComponent<RouletteView>();
                var so = new SerializedObject(view);
                so.FindProperty("frontPivot").objectReferenceValue = front;
                so.FindProperty("backPivot").objectReferenceValue = back;
                var faces = so.FindProperty("faces"); faces.arraySize = 2;
                faces.GetArrayElementAtIndex(0).objectReferenceValue = f1.GetComponent<Renderer>();
                faces.GetArrayElementAtIndex(1).objectReferenceValue = f2.GetComponent<Renderer>();
                so.FindProperty("pointer").objectReferenceValue = tip.GetComponent<Renderer>();
                so.ApplyModifiedPropertiesWithoutUndo();
                if (root.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("the roulette must have no collider");
                PrefabUtility.SaveAsPrefabAsset(root, ViewPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            var viewPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath);

            // ---- the match object: roulette instead of the domination point; 10-minute clock
            string removed = "";
            var match = PrefabUtility.LoadPrefabContents(MatchPath);
            try
            {
                foreach (var mb in match.GetComponents<MonoBehaviour>())
                    if (mb != null && mb.GetType().Name == "NetDominationPoint") { removed = mb.GetType().Name; UnityEngine.Object.DestroyImmediate(mb, true); }
                if (!match.TryGetComponent(out NetAbilityRoulette roulette)) roulette = match.AddComponent<NetAbilityRoulette>();
                var rso = new SerializedObject(roulette);
                rso.FindProperty("viewPrefab").objectReferenceValue = viewPrefab;
                rso.ApplyModifiedPropertiesWithoutUndo();
                var director = match.GetComponent<NetMatchDirector>() ?? throw new InvalidOperationException("NetMatchDirector missing on PF_NetMatch");
                var dso = new SerializedObject(director);
                dso.FindProperty("matchLength").floatValue = RouletteRules.MatchSeconds;
                dso.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(match, MatchPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(match); }
            AssetDatabase.SaveAssets();
            return $"{ViewPath} built (no colliders); PF_NetMatch: removed '{removed}', NetAbilityRoulette added, matchLength {RouletteRules.MatchSeconds:0} s|";
        }
    }
}
