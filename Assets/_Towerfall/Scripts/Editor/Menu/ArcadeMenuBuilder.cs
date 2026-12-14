using System;
using System.Collections.Generic;
using System.Linq;
using Towerfall.Menu;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// The redesigned interface of the main menu (2026-12-13, modern arcade, same identity as the in-match HUD): dark
    /// see-through angular panels, red / blue team accents (gold kept for special things), Russo One titles and Rajdhani
    /// texts, animated buttons with sounds, panel transitions, the TOWERFALL logo and the discreet HOT STUDIOS mark.
    /// Every function, field and object name the game and the tests rely on is kept (MainMenuController, MatchLobbyPanel,
    /// OptionsPanel, ControlsPanel wiring; Panel_Main, Panel_Creditos, Logo_TOWERFALL, Panel_SalaEspera...).
    /// <see cref="RebuildUi"/> replaces only the interface (and the ambient particles) of the existing MainMenu scene:
    /// the 3D backdrop, the knight and the lighting stay as they are.
    /// </summary>
    public static class ArcadeMenuBuilder
    {
        const string FontDir = "Assets/_Towerfall/Art/UI/Fonts";
        const string SoundDir = "Assets/_Towerfall/Audio/UI";
        const string SoundsAsset = "Assets/_Towerfall/Resources/MenuSounds.asset";
        const string AmbientMat = MenuArt.Dir + "/Arcade/M_MenuAmbient.mat";

        static Font titleFont, bodyFont, semiFont;
        static ArcadeMenuArt.Set art;

        // palette (the HUD's)
        static readonly Color Bg = new(0.043f, 0.063f, 0.106f), Bg2 = new(0.09f, 0.13f, 0.19f), Red = new(1f, 0.19f, 0.31f), Blue = new(0f, 0.75f, 1f),
                              Gold = new(1f, 0.78f, 0.24f), Lan = new(0.22f, 0.9f, 0.37f), White = new(0.96f, 0.97f, 1f), Grey = new(0.67f, 0.71f, 0.77f);
        static Color A(Color c, float a) => new(c.r, c.g, c.b, a);

        public enum Style { Primary, Secondary, Ghost }

        [MenuItem("Towerfall/Rebuild Main Menu UI (arcade)")]
        public static void RebuildFromMenu() => Debug.Log(RebuildUi());

        /// <summary>Opens MainMenu, replaces its canvas, event system and ambient particles, saves it.</summary>
        public static string RebuildUi()
        {
            var scene = EditorSceneManager.OpenScene(MainMenuBuilder.ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var oldCanvas = roots.FirstOrDefault(g => g.name == "Menu_Canvas");
            var session = oldCanvas != null ? new SerializedObject(oldCanvas.GetComponent<Towerfall.NetGame.MatchLobbyPanel>()).FindProperty("sessionPrefab").objectReferenceValue as GameObject : null;
            session ??= NetGameAssetsBuilder.EnsureAll();
            foreach (var g in roots.Where(g => g.name == "Menu_Canvas" || g.name == "EventSystem")) UnityEngine.Object.DestroyImmediate(g);
            var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            BuildUi(session);
            if (cam != null) Ambient(cam.transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return "main menu interface rebuilt (arcade)|";
        }

        static void Load()
        {
            titleFont = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/RussoOne-Regular.ttf");
            bodyFont = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/Rajdhani-Bold.ttf");
            semiFont = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/Rajdhani-SemiBold.ttf");
            if (titleFont == null || bodyFont == null || semiFont == null) throw new InvalidOperationException("menu fonts missing in " + FontDir);
            art = ArcadeMenuArt.EnsureAll();
            EnsureSounds();
        }

        /// <summary>Resources/MenuSounds with the synthesised interface sounds (2D, decompressed, mono).</summary>
        public static MenuSounds EnsureSounds()
        {
            AudioClip Clip(string n)
            {
                string p = $"{SoundDir}/{n}.wav";
                var imp = (AudioImporter)AssetImporter.GetAtPath(p) ?? throw new InvalidOperationException("missing " + p);
                var s = imp.defaultSampleSettings; s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
                imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            }
            var a = AssetDatabase.LoadAssetAtPath<MenuSounds>(SoundsAsset);
            if (a == null) { a = ScriptableObject.CreateInstance<MenuSounds>(); AssetDatabase.CreateAsset(a, SoundsAsset); }
            a.Hover = Clip("ui_hover"); a.Confirm = Clip("ui_confirm"); a.Back = Clip("ui_back"); a.Panel = Clip("ui_panel"); a.Play = Clip("ui_play");
            a.Victory = Clip("res_victory"); a.Defeat = Clip("res_defeat"); a.Mvp = Clip("res_mvp"); a.Row = Clip("res_row");
            EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
            return a;
        }

        // ================================================================== ambient

        /// <summary>Light warm dust / embers drifting in front of the camera (one cheap additive particle system).</summary>
        internal static void Ambient(Transform cam)
        {
            var old = cam.Find("Menu_Ambient");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var go = new GameObject("Menu_Ambient");
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(0f, 0f, 16f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 10f; main.maxParticles = 160;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.25f, 0.85f), new Color(1f, 0.85f, 0.55f, 0.6f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.playOnAwake = true;
            var em = ps.emission; em.rateOverTime = 14f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(34f, 16f, 10f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.2f); vel.y = new ParticleSystem.MinMaxCurve(0.12f, 0.35f); vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 0.25f; noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.sharedMaterial = AmbientMaterial();
        }

        static Material AmbientMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AmbientMat);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? throw new InvalidOperationException("URP particle shader missing");
                m = new Material(shader) { name = "M_MenuAmbient" };
                AssetDatabase.CreateAsset(m, AmbientMat);
            }
            m.SetTexture("_BaseMap", art.Dot.texture);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);                                   // transparent, additive
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ================================================================== factory

        static RectTransform Node(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static RectTransform At(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size) => Node(name, parent, anchor, anchor, pivot, pos, size);
        static RectTransform Fill(string name, Transform parent, float inset = 0f)
        {
            var rt = Node(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        static Image Img(Component on, Sprite sprite, Color color, bool sliced = false, bool raycast = false)
        {
            var img = on.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = raycast;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            return img;
        }

        static Text Txt(Transform parent, string name, string text, Font font, int size, Color color, TextAnchor align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta, bool shadow = true)
        {
            var rt = Node(name, parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, sizeDelta);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = FontStyle.Normal;
            t.raycastTarget = false; t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            if (shadow) { var s = rt.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0f, 0f, 0f, 0.6f); s.effectDistance = new Vector2(2f, -3f); }
            return t;
        }

        static T Wire<T>(T target, params (string field, UnityEngine.Object value)[] refs) where T : UnityEngine.Object
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs)
            {
                var p = so.FindProperty(field) ?? throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return target;
        }

        static void SetEnum(UnityEngine.Object target, string field, int value) { var so = new SerializedObject(target); so.FindProperty(field).enumValueIndex = value; so.ApplyModifiedPropertiesWithoutUndo(); }
        static void SetFloat(UnityEngine.Object target, string field, float value) { var so = new SerializedObject(target); so.FindProperty(field).floatValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }

        /// <summary>
        /// Angled arcade button. Hierarchy: [name] (layout, animated by its panel) / Glow / Face (Button, MenuButtonFx,
        /// clips the shine) / Frame, Accent, Content (Icon, Text), Shine. Returns the Button (on Face).
        /// </summary>
        static Button ArcadeButton(Transform parent, string name, string text, Sprite icon, Style style, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
                                   int fontSize, MenuButtonFx.Kind kind = MenuButtonFx.Kind.Confirm, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var root = At(name, parent, anchor, pivot, pos, size);
            Color fill = style == Style.Primary ? new Color(0.86f, 0.11f, 0.22f, 0.96f) : style == Style.Secondary ? A(Bg, 0.84f) : A(Bg, 0.7f);
            Color frame = style == Style.Primary ? A(Color.white, 0.55f) : A(Color.white, style == Style.Secondary ? 0.2f : 0.12f);
            Color accentColor = style == Style.Primary ? A(Color.white, 0.95f) : style == Style.Secondary ? Red : Grey;
            Color glowColor = style == Style.Primary ? A(Red, 0.9f) : style == Style.Secondary ? A(Red, 0.6f) : A(Color.white, 0.35f);
            var glow = Fill("Glow", root, -26f);
            Img(glow, art.Glow, glowColor, sliced: true);
            var group = glow.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;
            var face = Fill("Face", root);
            var img = Img(face, art.Btn, fill, sliced: true, raycast: true);
            face.gameObject.AddComponent<RectMask2D>();
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            var cb = button.colors;
            cb.normalColor = Color.white; cb.highlightedColor = Color.white; cb.selectedColor = Color.white;
            cb.pressedColor = new Color(0.82f, 0.82f, 0.86f); cb.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.55f); cb.fadeDuration = 0.08f;
            button.colors = cb;
            Img(Fill("Frame", face), art.BtnFrame, frame, sliced: true);
            var accent = Node("Accent", face, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(10f, -18f));
            Img(accent, art.Slant, accentColor);
            var content = Fill("Content", face);
            float pad = 34f;
            if (icon != null)
            {
                float s = Mathf.Min(size.y * 0.5f, 44f);
                Img(At("Icon", content, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(42f + s * 0.5f, 0f), new Vector2(s, s)), icon, Color.white);
                pad = 42f + s + 18f;
            }
            var label = Txt(content, "Text", text, titleFont, fontSize, style == Style.Ghost ? A(White, 0.85f) : White, align, Vector2.zero, Vector2.one,
                            new Vector2(align == TextAnchor.MiddleCenter ? (icon != null ? pad * 0.5f - 10f : 0f) : pad * 0.5f, 1f),
                            new Vector2(align == TextAnchor.MiddleCenter ? (icon != null ? -pad : -40f) : -pad - 20f, 0f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shine = At("Shine", face, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.y * 1.4f, size.y));
            Img(shine, art.Shine, Color.white);
            shine.gameObject.SetActive(false);
            var fx = face.gameObject.AddComponent<MenuButtonFx>();
            Wire(fx, ("glow", group), ("shine", shine), ("accent", accent), ("content", content), ("label", label));
            SetEnum(fx, "kind", (int)kind);
            return button;
        }

        /// <summary>A big card button (CREAR / UNIRSE): icon, title, description, coloured top line.</summary>
        static Button Card(Transform parent, string name, string title, string description, Sprite icon, Sprite badge, Color accentColor, Vector2 pos, Vector2 size)
        {
            var root = At(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size);
            var glow = Fill("Glow", root, -28f);
            Img(glow, art.Glow, A(accentColor, 0.85f), sliced: true);
            var group = glow.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;
            var face = Fill("Face", root);
            var img = Img(face, art.Panel, A(Bg, 0.88f), sliced: true, raycast: true);
            face.gameObject.AddComponent<RectMask2D>();
            var button = face.gameObject.AddComponent<Button>(); button.targetGraphic = img;
            var cb = button.colors; cb.pressedColor = new Color(0.8f, 0.8f, 0.85f); cb.fadeDuration = 0.08f; button.colors = cb;
            Img(Fill("Frame", face), art.PanelFrame, A(Color.white, 0.18f), sliced: true);
            var accent = Node("Accent", face, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -14f), new Vector2(120f, 6f));
            Img(accent, art.Slant, accentColor);
            var content = Fill("Content", face);
            Img(At("Halo", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -86f), new Vector2(190f, 120f)), art.Glow, A(accentColor, 0.35f), sliced: true);
            Img(At("Icon", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -86f), new Vector2(104f, 104f)), icon, Color.white);
            if (badge != null)
            {
                var b = At("Badge", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(46f, -116f), new Vector2(46f, 46f));
                Img(b, art.Knob, accentColor);
                Img(At("Plus", b, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 30f)), badge, Color.white);
            }
            var label = Txt(content, "Text", title, titleFont, 34, White, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -172f), new Vector2(-30f, 46f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var desc = Txt(content, "Descripcion", description, semiFont, 23, Grey, TextAnchor.UpperCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -224f), new Vector2(-56f, 56f), shadow: false);
            desc.lineSpacing = 0.9f;
            var shine = At("Shine", face, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.y * 0.8f, size.y * 1.2f));
            Img(shine, art.Shine, Color.white); shine.gameObject.SetActive(false);
            var fx = face.gameObject.AddComponent<MenuButtonFx>();
            Wire(fx, ("glow", group), ("shine", shine), ("accent", accent), ("content", content), ("label", label));
            SetFloat(fx, "slide", 0f); SetFloat(fx, "hoverScale", 1.035f);
            return button;
        }

        /// <summary>Header tag: an angled red plate with the panel's name.</summary>
        static RectTransform Header(Transform panel, string text, Vector2 anchor, Vector2 pivot, Vector2 pos, float width = 520f)
        {
            var h = At("Header", panel, anchor, pivot, pos, new Vector2(width, 76f));
            Img(h, art.Btn, new Color(0.86f, 0.11f, 0.22f, 0.96f), sliced: true);
            Img(Fill("Frame", h), art.BtnFrame, A(Color.white, 0.45f), sliced: true);
            var t = Txt(h, "Text", text, titleFont, 40, White, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0f, 1f), Vector2.zero);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return h;
        }

        /// <summary>
        /// Large panel shown in the middle (options, credits, online): a dim veil over the whole screen behind it, the
        /// dark cut-corner card, a thin frame, a red top line, the header tag and its entrance animation.
        /// </summary>
        static RectTransform Modal(Transform root, string name, string header, Vector2 size)
        {
            var p = Node(name, root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), size);
            p.gameObject.AddComponent<CanvasGroup>();
            var dim = Node("Dim", p, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            dim.offsetMin = new Vector2(-4000f, -4000f); dim.offsetMax = new Vector2(4000f, 4000f);
            Img(dim, null, new Color(0.01f, 0.015f, 0.03f, 0.62f), raycast: true);
            Img(Fill("Fondo", p), art.Panel, A(Bg, 0.93f), sliced: true, raycast: true);
            Img(Fill("Marco", p), art.PanelFrame, A(Color.white, 0.14f), sliced: true);
            Img(Node("LineaSuperior", p, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(-120f, 4f)), art.Line, A(Red, 0.9f));
            Header(p, header, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f));
            var fx = p.gameObject.AddComponent<MenuPanelFx>();
            var so = new SerializedObject(fx);
            so.FindProperty("fromOffset").vector2Value = new Vector2(0f, -26f);
            so.FindProperty("fromScale").floatValue = 0.965f;
            so.FindProperty("sound").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            return p;
        }

        static void Items(Component panel, params Component[] items)
        {
            var fx = panel.GetComponent<MenuPanelFx>();
            var so = new SerializedObject(fx);
            var arr = so.FindProperty("items");
            var list = items.Where(i => i != null).Select(i => (RectTransform)i.transform).ToArray();
            arr.arraySize = list.Length;
            for (int i = 0; i < list.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static RectTransform SidePanel(Transform root, string name, Vector2 size)
        {
            var p = Node(name, root, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(90f, 86f), size);
            p.gameObject.AddComponent<CanvasGroup>();
            var fx = p.gameObject.AddComponent<MenuPanelFx>();
            var so = new SerializedObject(fx);
            so.FindProperty("fromOffset").vector2Value = new Vector2(-30f, 0f);
            so.FindProperty("itemOffset").vector2Value = new Vector2(-40f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return p;
        }

        static RectTransform Parent(Button b) => (RectTransform)b.transform.parent;

        // ================================================================== interface

        /// <summary>The whole interface (canvas, event system, controller, lobby, every panel), wired.</summary>
        public static GameObject BuildUi(GameObject sessionPrefab)
        {
            Load();
            var canvasGo = new GameObject("Menu_Canvas", typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.pixelPerfect = false;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = canvasGo.transform;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>();

            // ---------------------------------------------------------------- framing: vignette and a darker left side for the buttons
            var frame = Fill("Ambiente", root);
            Img(Fill("Vineta", frame), art.Vignette, A(Color.white, 0.9f));
            var shade = Node("SombraIzquierda", frame, Vector2.zero, new Vector2(0.62f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            Img(shade, art.LeftShade, A(Color.white, 0.78f));

            // ---------------------------------------------------------------- title (logo) and studio mark
            var title = At("Title", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(84f, -58f), new Vector2(1040f, 260f));
            var titleGroup = title.gameObject.AddComponent<CanvasGroup>();
            var glow = At("Resplandor", title, new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(470f, -84f), new Vector2(1400f, 420f));
            var glowImg = Img(glow, art.Dot, new Color(0.05f, 0.02f, 0.1f, 0.55f));
            var logo = At("Logo_TOWERFALL", title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(1000f, 168f));
            var logoText = Txt(logo, "Texto", "<color=#FF3E58>TOWER</color><color=#2CC6FF>FALL</color>", titleFont, 150, Color.white, TextAnchor.MiddleLeft,
                               Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, shadow: false);
            logoText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shadeFx = logoText.gameObject.AddComponent<UiVerticalShade>();
            var sso = new SerializedObject(shadeFx); sso.FindProperty("top").colorValue = new Color(1f, 1f, 1f); sso.FindProperty("bottom").colorValue = new Color(0.62f, 0.62f, 0.7f); sso.ApplyModifiedPropertiesWithoutUndo();
            var ol = logoText.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0.97f, 0.97f, 1f, 1f); ol.effectDistance = new Vector2(3f, -3f);
            var ol2 = logoText.gameObject.AddComponent<Outline>(); ol2.effectColor = new Color(0.03f, 0.05f, 0.1f, 1f); ol2.effectDistance = new Vector2(6f, -6f);
            var sh = logoText.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0f, 0f, 0f, 0.55f); sh.effectDistance = new Vector2(6f, -12f);
            var underline = At("Subrayado", title, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(6f, -184f), new Vector2(800f, 8f));
            Img(underline, art.Line, A(Color.white, 0.55f));
            underline.gameObject.AddComponent<RectMask2D>();
            var sweep = At("Brillo", underline, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 8f));
            Img(sweep, art.Line, new Color(1f, 0.85f, 0.4f, 1f));
            var tag = Txt(title, "Lema", "MULTIJUGADOR  ·  HASTA 4 CONTRA 4", bodyFont, 30, A(White, 0.85f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(330f, -218f), new Vector2(640f, 40f));
            tag.horizontalOverflow = HorizontalWrapMode.Overflow;
            var logoFx = title.gameObject.AddComponent<MenuLogoFx>();
            Wire(logoFx, ("logo", logo), ("group", titleGroup), ("glow", glowImg), ("sweep", sweep));

            var studio = At("HotStudios", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-56f, 40f), new Vector2(330f, 64f));
            Img(At("Llama", studio, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 2f), new Vector2(60f, 60f)), art.Flame, Color.white);
            var studioText = Txt(studio, "Texto", "HOT STUDIOS", titleFont, 30, A(White, 0.82f), TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, new Vector2(38f, 2f), new Vector2(-76f, 0f));
            studioText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // ---------------------------------------------------------------- main (bottom left, compact: the scene stays visible)
            var main = SidePanel(root, "Panel_Main", new Vector2(540f, 420f));
            var bPlay = ArcadeButton(main, "Button_Jugar", "JUGAR", art.IconPlay, Style.Primary, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(520f, 110f), 58, MenuButtonFx.Kind.Play);
            var bOptions = ArcadeButton(main, "Button_Opciones", "OPCIONES", art.IconGear, Style.Secondary, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -132f), new Vector2(440f, 78f), 36);
            var bCredits = ArcadeButton(main, "Button_Creditos", "CRÉDITOS", art.IconCredits, Style.Secondary, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -224f), new Vector2(440f, 78f), 36);
            var bQuit = ArcadeButton(main, "Button_Salir", "SALIR", art.IconExit, Style.Ghost, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -316f), new Vector2(440f, 78f), 36, MenuButtonFx.Kind.Back);
            Items(main, Parent(bPlay), Parent(bOptions), Parent(bCredits), Parent(bQuit));

            // ---------------------------------------------------------------- play: Internet (create / join) or local network (2026-12-13)
            var play = SidePanel(root, "Panel_Jugar", new Vector2(980f, 480f));
            var playHeader = Header(play, "JUGAR", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), 330f);
            var netLabel = Txt(play, "PorInternet", "POR INTERNET", bodyFont, 26, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(300f, -104f), new Vector2(600f, 32f), shadow: false);
            var lanLabel = Txt(play, "RedLocal", "RED LOCAL", bodyFont, 26, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(680f + 150f, -104f), new Vector2(300f, 32f), shadow: false);
            var bCreate = Card(play, "Button_Crear", "CREAR PARTIDA", "Abre una sala y comparte su código.", art.IconCastle, art.IconPlus, Red, new Vector2(0f, -126f), new Vector2(300f, 262f));
            var bJoin = Card(play, "Button_Unirse", "UNIRSE", "Escribe el código de una sala.", art.IconEnter, null, Blue, new Vector2(320f, -126f), new Vector2(300f, 262f));
            var bLan = Card(play, "Button_RedLocal", "RED LOCAL", "Hasta 8 jugadores en tu red, sin Internet.", art.IconLan, null, Lan, new Vector2(680f, -126f), new Vector2(300f, 262f));
            var bPlayBack = ArcadeButton(play, "Button_Volver", "VOLVER", art.IconBack, Style.Ghost, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -410f), new Vector2(300f, 64f), 30, MenuButtonFx.Kind.Back);
            var status = Txt(play, "Status", "", bodyFont, 26, Gold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(330f + 320f, -442f), new Vector2(640f, 64f));
            Items(play, playHeader, netLabel, Parent(bCreate), Parent(bJoin), lanLabel, Parent(bLan), Parent(bPlayBack));

            // ---------------------------------------------------------------- options (same controls as before, restyled)
            var options = Modal(root, "Panel_Opciones", "OPCIONES", new Vector2(1520f, 820f));
            var col1 = At("Audio_Graficos", options, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f, -96f), new Vector2(640f, 560f));
            var col2 = At("Controles", options, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -96f), new Vector2(680f, 600f));
            Section(col1, "AUDIO Y GRÁFICOS"); Section(col2, "CONTROLES");
            var volume = SliderRow(col1, "Volumen general", -100f, out var volumeValue);
            var music = SliderRow(col1, "Música", -156f, out var musicValue);              // 2026-12-13
            var effects = SliderRow(col1, "Efectos", -212f, out var effectsValue);
            var voices = SliderRow(col1, "Voces", -268f, out var voicesValue);
            var quality = DropdownRow(col1, "Calidad gráfica", -340f);
            var resolution = DropdownRow(col1, "Resolución", -412f);
            var fullscreen = ToggleRow(col1, "Pantalla completa", -484f);
            Txt(col1, "Nota", "Los cambios se aplican y se guardan al momento.", semiFont, 23, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -548f), new Vector2(0f, 40f), shadow: false);
            var sensitivity = SliderRow(col2, "Sensibilidad del ratón", -100f, out var sensitivityValue);
            var rowsDef = new (string label, string action, string part, string path)[]
            {
                ("Avanzar", "Player/Move", "up", "<Keyboard>/w"), ("Retroceder", "Player/Move", "down", "<Keyboard>/s"),
                ("Izquierda", "Player/Move", "left", "<Keyboard>/a"), ("Derecha", "Player/Move", "right", "<Keyboard>/d"),
                ("Saltar", "Player/Jump", "", "<Keyboard>/space"), ("Correr", "Player/Sprint", "", "<Keyboard>/leftShift"),
                ("Disparar", "Player/Attack", "", "<Mouse>/leftButton"),
            };
            var rowObjs = new List<(string action, string part, string path, Button button, Text key)>();
            for (int i = 0; i < rowsDef.Length; i++)
            {
                float y = -166f - i * 52f;
                Txt(col2, "Accion_" + rowsDef[i].label, rowsDef[i].label, bodyFont, 28, White, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, y), new Vector2(300f, 44f), shadow: false);
                var key = At($"Key_{rowsDef[i].label}", col2, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(0f, y), new Vector2(330f, 46f));
                var kimg = Img(key, art.Field, A(Bg2, 0.95f), sliced: true, raycast: true);
                Img(Fill("Marco", key), art.FieldFrame, A(Color.white, 0.16f), sliced: true);
                var b = key.gameObject.AddComponent<Button>(); b.targetGraphic = kimg;
                var kcb = b.colors; kcb.highlightedColor = new Color(1.35f, 1.35f, 1.45f); kcb.colorMultiplier = 1.4f; b.colors = kcb;
                var t = Txt(key, "Text", "-", titleFont, 24, White, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, shadow: false);
                rowObjs.Add((rowsDef[i].action, rowsDef[i].part, rowsDef[i].path, b, t));
            }
            Txt(col2, "TeclasFijas", MainMenuBuilder.FixedKeysText, semiFont, 20, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -540f), new Vector2(0f, 48f), shadow: false);
            var hint = Txt(col2, "Aviso", "Pulsa una tecla para cambiarla.", bodyFont, 23, Gold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -588f), new Vector2(0f, 32f), shadow: false);
            var resetAll = ArcadeButton(options, "Button_RestablecerTodo", "RESTABLECER TODO", null, Style.Ghost, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(80f, 44f), new Vector2(380f, 70f), 26, MenuButtonFx.Kind.Confirm, TextAnchor.MiddleCenter);
            var resetKeys = ArcadeButton(options, "Button_RestablecerTeclas", "RESTABLECER TECLAS", null, Style.Ghost, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-70f, 44f), new Vector2(380f, 70f), 26, MenuButtonFx.Kind.Confirm, TextAnchor.MiddleCenter);
            var bOptionsBack = ArcadeButton(options, "Button_Volver", "VOLVER", art.IconBack, Style.Secondary, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-80f, 40f), new Vector2(340f, 78f), 34, MenuButtonFx.Kind.Back);
            var optionsPanel = options.gameObject.AddComponent<OptionsPanel>();
            Wire(optionsPanel, ("volume", volume), ("volumeValue", volumeValue), ("quality", quality), ("resolution", resolution), ("fullscreen", fullscreen),
                 ("sensitivity", sensitivity), ("sensitivityValue", sensitivityValue), ("resetButton", resetAll),
                 ("effects", effects), ("effectsValue", effectsValue), ("voices", voices), ("voicesValue", voicesValue), ("music", music), ("musicValue", musicValue));
            var controls = col2.gameObject.AddComponent<ControlsPanel>();
            var cso = new SerializedObject(controls);
            var list = cso.FindProperty("rows");
            list.arraySize = rowObjs.Count;
            for (int i = 0; i < rowObjs.Count; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("action").stringValue = rowObjs[i].action;
                e.FindPropertyRelative("part").stringValue = rowObjs[i].part;
                e.FindPropertyRelative("defaultPath").stringValue = rowObjs[i].path;
                e.FindPropertyRelative("button").objectReferenceValue = rowObjs[i].button;
                e.FindPropertyRelative("keyLabel").objectReferenceValue = rowObjs[i].key;
            }
            cso.FindProperty("resetButton").objectReferenceValue = resetKeys;
            cso.FindProperty("hint").objectReferenceValue = hint;
            cso.ApplyModifiedPropertiesWithoutUndo();
            Items(options, col1, col2);

            // ---------------------------------------------------------------- credits (2026-12-13: developed by HOT STUDIOS)
            var credits = Modal(root, "Panel_Creditos", "CRÉDITOS", new Vector2(1180f, 840f));
            var gameName = Txt(credits, "Juego", "<color=#FF3E58>TOWER</color><color=#2CC6FF>FALL</color>", titleFont, 76, White, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -112f), new Vector2(0f, 86f));
            var gOl = gameName.gameObject.AddComponent<Outline>(); gOl.effectColor = new Color(0.03f, 0.05f, 0.1f, 1f); gOl.effectDistance = new Vector2(3f, -3f);
            var byLine = Txt(credits, "DesarrolladoPor", "DESARROLLADO POR", bodyFont, 26, Grey, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -170f), new Vector2(0f, 32f), shadow: false);
            var studioBlock = At("HotStudios", credits, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -226f), new Vector2(560f, 96f));
            Img(At("Llama", studioBlock, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(92f, 92f)), art.Flame, Color.white);
            var hot = Txt(studioBlock, "Estudio", "HOT STUDIOS", titleFont, 58, White, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, new Vector2(16f, 6f), new Vector2(-232f, 0f));
            hot.horizontalOverflow = HorizontalWrapMode.Overflow;
            var roles = Txt(credits, "Equipo", "Dirección, diseño del juego, programación, arte, animación, sonido y pruebas:  <color=#FFFFFF>HOT STUDIOS</color>", bodyFont, 24, Grey,
                            TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -294f), new Vector2(-100f, 34f), shadow: false);
            Img(At("Separador", credits, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -330f), new Vector2(820f, 4f)), art.Line, A(Color.white, 0.35f));
            var licTitle = Txt(credits, "Recursos", "RECURSOS EXTERNOS Y LICENCIAS", titleFont, 26, White, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -362f), new Vector2(0f, 34f));
            string[] lic =
            {
                "Modelos 3D de los caballeros y las armas: generados con Tripo AI (tripo3d.ai), según sus condiciones de uso.",
                "Animaciones: Mixamo (Adobe) y Tripo AI, adaptadas al personaje.",
                "Fuentes: Russo One (c) Jovanny Lemonad y Rajdhani (c) Indian Type Foundry, licencia SIL Open Font License 1.1.",
                "Sonido: efectos y voces sintetizados por HOT STUDIOS y grabaciones aportadas por el equipo.",
                "Música de los menús: demostración del órgano Korg M1 y «the_mountain» (Pixabay), aportadas por el equipo.",
                "Hecho con Unity 6 (URP), Netcode for GameObjects y Unity Relay; TextMeshPro.",
            };
            var rows = new List<Component> { gameName, byLine, studioBlock, roles, licTitle };
            for (int k = 0; k < lic.Length; k++)
            {
                var line = Txt(credits, $"Licencia_{k + 1}", lic[k], semiFont, 21, A(Grey, 0.95f), TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -404f - k * 40f), new Vector2(-90f, 36f), shadow: false);
                rows.Add(line);
            }
            var bCreditsBack = ArcadeButton(credits, "Button_Volver", "VOLVER", art.IconBack, Style.Secondary, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(340f, 78f), 34, MenuButtonFx.Kind.Back);
            Items(credits, rows.ToArray());

            // ---------------------------------------------------------------- online: host (while the session is created)
            var host = Modal(root, "Panel_CrearPartida", "CREAR PARTIDA", new Vector2(980f, 460f));
            var ring = At("Cargando", host, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -140f), new Vector2(84f, 84f));
            Img(ring, art.Ring, Red);
            ring.gameObject.AddComponent<MenuSpinner>();
            var hostStatus = Txt(host, "Estado", "Creando la sala...", bodyFont, 32, White, TextAnchor.UpperCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -232f), new Vector2(-140f, 100f));
            var bHostBack = ArcadeButton(host, "Button_Cancelar", "CANCELAR", art.IconBack, Style.Secondary, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(340f, 78f), 34, MenuButtonFx.Kind.Back);

            // ---------------------------------------------------------------- online: join
            var join = Modal(root, "Panel_UnirsePartida", "UNIRSE A PARTIDA", new Vector2(1060f, 600f));
            Txt(join, "Etiqueta", "CÓDIGO DEL ANFITRIÓN", bodyFont, 30, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -104f), new Vector2(-160f, 44f), shadow: false);
            var input = CodeInput(join);
            var bConnect = ArcadeButton(join, "Button_Conectar", "CONECTAR", art.IconEnter, Style.Primary, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f + 560f + 30f, -136f), new Vector2(310f, 110f), 36);
            var joinStatus = Txt(join, "Estado", "", bodyFont, 28, White, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -310f), new Vector2(-160f, 130f));
            var bJoinBack = ArcadeButton(join, "Button_Cancelar", "CANCELAR", art.IconBack, Style.Secondary, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(80f, 38f), new Vector2(340f, 78f), 34, MenuButtonFx.Kind.Back);

            // ---------------------------------------------------------------- local network (2026-12-13)
            var lan = Modal(root, "Panel_RedLocal", "RED LOCAL", new Vector2(1340f, 820f));
            Section(At("Lista", lan, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -84f), new Vector2(760f, 60f)), "PARTIDAS ENCONTRADAS");
            var listBox = At("Partidas", lan, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -162f), new Vector2(760f, 444f));
            Img(listBox, art.Field, A(Bg2, 0.6f), sliced: true);
            var empty = Txt(listBox, "SinPartidas", "Buscando partidas en tu red local...", semiFont, 25, Grey, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-60f, 0f), shadow: false);
            const int lanRows = 6;
            var rowGos = new GameObject[lanRows]; var rowNames = new Text[lanRows]; var rowInfos = new Text[lanRows]; var rowJoin = new Button[lanRows];
            for (int i = 0; i < lanRows; i++)
            {
                var row = At($"Partida_{i + 1}", listBox, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -10f - i * 72f), new Vector2(740f, 64f));
                Img(row, art.Field, A(Bg, 0.92f), sliced: true);
                Img(Fill("Marco", row), art.FieldFrame, A(Lan, 0.4f), sliced: true);
                Img(At("Icono", row, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(36f, 0f), new Vector2(40f, 40f)), art.IconLan, A(White, 0.85f));
                rowNames[i] = Txt(row, "Sala", "Sala", titleFont, 25, White, TextAnchor.LowerLeft, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(-88f, -2f), new Vector2(-280f, 0f));
                rowNames[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                rowInfos[i] = Txt(row, "Info", "", semiFont, 20, Grey, TextAnchor.UpperLeft, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(-88f, 0f), new Vector2(-280f, 0f), shadow: false);
                rowInfos[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                rowJoin[i] = ArcadeButton(row, "Button_Unirse", "UNIRSE", null, Style.Secondary, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(170f, 50f), 24, MenuButtonFx.Kind.Confirm, TextAnchor.MiddleCenter);
                rowGos[i] = row.gameObject;
                row.gameObject.SetActive(false);
            }
            var bRefresh = ArcadeButton(lan, "Button_Buscar", "BUSCAR DE NUEVO", art.IconSearch, Style.Ghost, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -620f), new Vector2(340f, 64f), 26);
            Section(At("Crear", lan, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f, -84f), new Vector2(410f, 60f)), "TU PARTIDA");
            var bLanCreate = ArcadeButton(lan, "Button_CrearLan", "CREAR PARTIDA", art.IconCastle, Style.Primary, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f, -162f), new Vector2(410f, 92f), 32);
            Txt(lan, "CrearAyuda", "Los demás la verán en esta lista o escribiendo tu IP.", semiFont, 22, Grey, TextAnchor.UpperLeft, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f - 205f, -280f), new Vector2(410f, 60f), shadow: false);
            var yourIp = Txt(lan, "TuIP", "", bodyFont, 24, Gold, TextAnchor.MiddleLeft, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f - 205f, -334f), new Vector2(410f, 34f), shadow: false);
            Section(At("PorIP", lan, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f, -380f), new Vector2(410f, 60f)), "CONECTAR POR IP");
            var ipField = Field(lan, "IP_Entrada", new Vector2(0f, 1f), new Vector2(1340f - 70f - 410f, -460f), new Vector2(410f, 76f), 32, TextAnchor.MiddleCenter, "192.168.1.20", 28);
            ((RectTransform)ipField.transform).anchorMin = ((RectTransform)ipField.transform).anchorMax = new Vector2(0f, 1f);
            ipField.textComponent.supportRichText = false; ipField.lineType = InputField.LineType.SingleLine;
            var bIp = ArcadeButton(lan, "Button_ConectarIP", "CONECTAR", art.IconEnter, Style.Secondary, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-70f, -556f), new Vector2(410f, 76f), 30);
            var lanStatus = Txt(lan, "Estado", "", bodyFont, 25, White, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(170f, 70f), new Vector2(-560f, 90f));
            var bLanBack = ArcadeButton(lan, "Button_Volver", "VOLVER", art.IconBack, Style.Secondary, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(70f, 36f), new Vector2(300f, 76f), 32, MenuButtonFx.Kind.Back);
            Items(lan, listBox, Parent(bRefresh), Parent(bLanCreate), ipField, Parent(bIp));

            // ---------------------------------------------------------------- controller and lobby
            var controller = canvasGo.AddComponent<MainMenuController>();
            Wire(controller, ("title", title.gameObject), ("mainPanel", main.gameObject), ("playPanel", play.gameObject), ("optionsPanel", options.gameObject), ("creditsPanel", credits.gameObject),
                 ("playButton", bPlay), ("optionsButton", bOptions), ("creditsButton", bCredits), ("quitButton", bQuit),
                 ("createButton", bCreate), ("joinButton", bJoin), ("playBackButton", bPlayBack), ("playStatus", status),
                 ("optionsBackButton", bOptionsBack), ("creditsBackButton", bCreditsBack), ("controls", controls),
                 ("hostPanel", host.gameObject), ("joinPanel", join.gameObject), ("hostBackButton", bHostBack), ("joinBackButton", bJoinBack),
                 ("lanPanel", lan.gameObject), ("lanButton", bLan), ("lanBackButton", bLanBack));
            var lobby = canvasGo.AddComponent<Towerfall.NetGame.MatchLobbyPanel>();
            Wire(lobby, ("menu", controller), ("sessionPrefab", sessionPrefab), ("hostStatus", hostStatus), ("hostBackButton", bHostBack),
                 ("codeInput", input), ("connectButton", bConnect), ("joinStatus", joinStatus), ("joinBackButton", bJoinBack));
            var lanPanel = canvasGo.AddComponent<Towerfall.NetGame.LanLobbyPanel>();
            Wire(lanPanel, ("menu", controller), ("lobby", lobby), ("createButton", bLanCreate), ("refreshButton", bRefresh), ("ipInput", ipField), ("connectButton", bIp),
                 ("backButton", bLanBack), ("status", lanStatus), ("empty", empty), ("yourIp", yourIp));
            var lso = new SerializedObject(lanPanel);
            foreach (var (field, arr) in new (string, UnityEngine.Object[])[] { ("rows", rowGos), ("rowNames", rowNames), ("rowInfos", rowInfos), ("rowJoin", rowJoin) })
            {
                var prop = lso.FindProperty(field); prop.arraySize = arr.Length;
                for (int i = 0; i < arr.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = arr[i];
            }
            lso.ApplyModifiedPropertiesWithoutUndo();
            var room = BuildRoom(root, controller, lobby);
            BuildIntro(root);
            room.transform.SetSiblingIndex(lan.GetSiblingIndex());
            foreach (var p in new[] { play.gameObject, options.gameObject, credits.gameObject, host.gameObject, join.gameObject, lan.gameObject, room }) p.SetActive(false);
            return canvasGo;
        }

        /// <summary>HOT STUDIOS intro over the whole menu (first opening of a run): black, flame, name, "presenta".</summary>
        static void BuildIntro(Transform root)
        {
            var intro = Fill("Intro_HotStudios", root);
            Img(intro, null, new Color(0.02f, 0.02f, 0.03f, 1f), raycast: true);
            intro.gameObject.AddComponent<CanvasGroup>();
            var content = Fill("Contenido", intro);
            var cg = content.gameObject.AddComponent<CanvasGroup>();
            var flame = At("Llama", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(190f, 190f));
            Img(flame, art.Flame, Color.white);
            var name = Txt(content, "Estudio", "HOT STUDIOS", titleFont, 96, White, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1200f, 120f));
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            Txt(content, "Presenta", "PRESENTA", bodyFont, 30, Grey, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -132f), new Vector2(600f, 40f), shadow: false);
            var fx = intro.gameObject.AddComponent<MenuIntro>();
            Wire(fx, ("content", cg), ("flame", flame));
        }

        static void Section(Transform col, string text)
        {
            Txt(col, "Seccion", text, titleFont, 32, White, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -22f), new Vector2(0f, 44f));
            Img(Node("Linea", col, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(0f, -52f), new Vector2(220f, 4f)), art.Slant, Red);
        }

        // ================================================================== waiting room

        public static GameObject BuildRoom(Transform root, MainMenuController controller, Towerfall.NetGame.MatchLobbyPanel lobby)
        {
            if (art == null) Load();
            var room = Modal(root, "Panel_SalaEspera", "SALA DE ESPERA", new Vector2(1440f, 870f));
            var codeLabel = Txt(room, "EtiquetaCodigo", "CÓDIGO DE SALA", bodyFont, 26, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f + 115f, -130f), new Vector2(230f, 44f), shadow: false);
            var codePlate = At("Codigo", room, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(80f, -186f), new Vector2(380f, 86f));
            Img(codePlate, art.Field, A(Bg2, 0.95f), sliced: true);
            Img(Fill("Marco", codePlate), art.FieldFrame, A(Gold, 0.55f), sliced: true);
            var hostCode = Txt(codePlate, "Codigo_Texto", "-", titleFont, 54, Gold, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0f, 2f), Vector2.zero);
            hostCode.gameObject.name = "Codigo_Texto";
            var bCopy = ArcadeButton(room, "Button_CopiarCodigo", "COPIAR", art.IconCopy, Style.Ghost, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(480f, -186f), new Vector2(240f, 70f), 26);
            var hostPlayers = Txt(room, "Jugadores", "", titleFont, 30, White, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f - 150f, -186f), new Vector2(300f, 44f));
            Img(At("IconoJugadores", room, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-400f, -186f), new Vector2(40f, 40f)), art.IconUsers, A(White, 0.8f));
            const int places = 4;                                                  // 2026-12-13: 8 players, four places per team
            Text[] redNames = new Text[places], redStates = new Text[places], blueNames = new Text[places], blueStates = new Text[places];
            Image[] redPortraits = new Image[places], bluePortraits = new Image[places];
            var portraitRed = AssetDatabase.LoadAssetAtPath<Sprite>(TeamSkinBuilder.PortraitDir + "/Portrait_Red.png");
            var portraitBlue = AssetDatabase.LoadAssetAtPath<Sprite>(TeamSkinBuilder.PortraitDir + "/Portrait_Blue.png");
            Button TeamColumn(string team, Color color, float x, Text[] names, Text[] states, Image[] portraits)
            {
                var col = At("Equipo_" + team, room, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, -230f), new Vector2(620f, 384f));
                var head = Node("Cabecera", col, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 66f));
                Img(head, art.Btn, A(color, 0.92f), sliced: true);
                Img(Fill("Marco", head), art.BtnFrame, A(Color.white, 0.4f), sliced: true);
                Txt(head, "Text", team == "Rojo" ? "EQUIPO ROJO" : "EQUIPO AZUL", titleFont, 34, White, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0f, 1f), Vector2.zero);
                for (int i = 0; i < places; i++)
                {
                    var row = Node($"Puesto_{i + 1}", col, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -74f - i * 60f), new Vector2(0f, 54f));
                    Img(row, art.Field, A(Bg2, 0.92f), sliced: true);
                    Img(Fill("Marco", row), art.FieldFrame, A(color, 0.35f), sliced: true);
                    Img(Node("Acento", row, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(6f, -20f)), art.Slant, color);
                    var face = At("Diseno", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(48f, 48f));
                    portraits[i] = face.gameObject.AddComponent<Image>();
                    portraits[i].sprite = team == "Rojo" ? portraitRed : portraitBlue; portraits[i].preserveAspect = true; portraits[i].raycastTarget = false;
                    names[i] = Txt(row, "Nombre", "Puesto libre", titleFont, 24, White, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0.68f, 1f), new Vector2(46f, 1f), new Vector2(-100f, 0f));
                    names[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                    states[i] = Txt(row, "Estado", "Esperando jugador", bodyFont, 22, Grey, TextAnchor.MiddleRight, new Vector2(0.6f, 0f), new Vector2(1f, 1f), new Vector2(-14f, 0f), new Vector2(-28f, 0f), shadow: false);
                }
                var b = ArcadeButton(col, "Button_Unirse" + team, team == "Rojo" ? "UNIRSE AL ROJO" : "UNIRSE AL AZUL", art.IconEnter, Style.Secondary,
                                     new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -322f), new Vector2(380f, 62f), 26, MenuButtonFx.Kind.Confirm, TextAnchor.MiddleCenter);
                var accent = b.transform.Find("Accent").GetComponent<Image>(); accent.color = color;
                return b;
            }
            var bRed = TeamColumn("Rojo", Red, -330f, redNames, redStates, redPortraits);
            var bBlue = TeamColumn("Azul", Blue, 330f, blueNames, blueStates, bluePortraits);
            Txt(room, "EtiquetaNombre", "TU NOMBRE", bodyFont, 26, Grey, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f + 110f, -655f), new Vector2(220f, 44f), shadow: false);
            var nameField = NameInput(room);
            var bReadyB = ArcadeButton(room, "Button_Ready", "READY", art.Check, Style.Secondary, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(880f, -655f), new Vector2(380f, 76f), 32, MenuButtonFx.Kind.Confirm, TextAnchor.MiddleCenter);
            // the READY button sits directly in the room (tests and MatchLobbyPanel expect it there): move the Face up one level
            var readyRoot = Parent(bReadyB);
            var readyFace = bReadyB.transform;
            readyFace.SetParent(room, false);
            readyFace.name = "Button_Ready";
            var rf = (RectTransform)readyFace;
            rf.anchorMin = rf.anchorMax = readyRoot.anchorMin; rf.pivot = readyRoot.pivot;
            rf.anchoredPosition = readyRoot.anchoredPosition; rf.sizeDelta = readyRoot.sizeDelta;
            var glowR = readyRoot.Find("Glow"); glowR.SetParent(readyFace, false); glowR.SetAsFirstSibling();   // inside: a light highlight
            UnityEngine.Object.DestroyImmediate(readyRoot.gameObject);
            var roomStatus = Txt(room, "Estado", "", bodyFont, 27, White, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 150f), new Vector2(-160f, 44f), shadow: false);
            var bRoomBack = ArcadeButton(room, "Button_Salir", "SALIR", art.IconBack, Style.Secondary, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(80f, 40f), new Vector2(320f, 80f), 34, MenuButtonFx.Kind.Back);
            var bStart = ArcadeButton(room, "Button_IniciarPartida", "INICIAR PARTIDA", art.IconPlay, Style.Primary, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-80f, 36f), new Vector2(520f, 100f), 40, MenuButtonFx.Kind.Play);

            Wire(controller, ("lobbyPanel", room.gameObject), ("lobbyBackButton", bRoomBack));
            Wire(lobby, ("hostCode", hostCode), ("copyButton", bCopy), ("hostPlayers", hostPlayers), ("redButton", bRed), ("blueButton", bBlue),
                 ("startButton", bStart), ("lobbyStatus", roomStatus), ("lobbyBackButton", bRoomBack), ("nameInput", nameField), ("readyButton", bReadyB), ("codeLabel", codeLabel));
            var lso = new SerializedObject(lobby);
            foreach (var (field, imgs) in new[] { ("redPortraits", redPortraits), ("bluePortraits", bluePortraits) })
            {
                var arr = lso.FindProperty(field); arr.arraySize = places;
                for (int i = 0; i < places; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = imgs[i];
            }
            foreach (var (field, texts) in new[] { ("redNames", redNames), ("redStates", redStates), ("blueNames", blueNames), ("blueStates", blueStates) })
            {
                var arr = lso.FindProperty(field); arr.arraySize = places;
                for (int i = 0; i < places; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = texts[i];
            }
            lso.ApplyModifiedPropertiesWithoutUndo();
            Items(room, room.Find("Equipo_Rojo"), room.Find("Equipo_Azul"));
            return room.gameObject;
        }

        // ================================================================== fields and option rows

        static DefaultControls.Resources Res() => new()
        {
            standard = art.Field, background = art.BarBack, inputField = art.Field, knob = art.Knob, checkmark = art.Check, dropdown = art.Arrow, mask = art.Field,
        };

        static InputField Field(Transform parent, string name, Vector2 pivot, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, string placeholder, int phSize)
        {
            var go = DefaultControls.CreateInputField(Res());
            go.name = name;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var bg = go.GetComponent<Image>(); bg.type = Image.Type.Sliced; bg.color = A(Bg2, 0.96f);
            var frame = Fill("Marco", rt); frame.SetAsFirstSibling(); Img(frame, art.FieldFrame, A(Color.white, 0.22f), sliced: true);
            var field = go.GetComponent<InputField>();
            var cb = field.colors; cb.highlightedColor = new Color(1.2f, 1.2f, 1.3f); cb.colorMultiplier = 1.3f; field.colors = cb;
            field.textComponent.font = titleFont; field.textComponent.fontSize = fontSize; field.textComponent.fontStyle = FontStyle.Normal;
            field.textComponent.color = White; field.textComponent.alignment = align;
            var ph = (Text)field.placeholder;
            ph.font = semiFont; ph.fontSize = phSize; ph.fontStyle = FontStyle.Normal; ph.alignment = align; ph.color = A(Grey, 0.8f); ph.text = placeholder;
            field.caretColor = Red; field.customCaretColor = true; field.caretWidth = 3;
            field.selectionColor = A(Red, 0.4f);
            return field;
        }

        /// <summary>Code field: big centred letters (MatchLobbyPanel filters the input to upper case).</summary>
        static InputField CodeInput(Transform parent) =>
            Field(parent, "Codigo_Entrada", new Vector2(0f, 1f), new Vector2(80f, -136f), new Vector2(560f, 110f), 58, TextAnchor.MiddleCenter, "Escribe el código", 34);

        /// <summary>Player name field of the waiting room (MatchLobbyPanel limits and cleans what is typed).</summary>
        static InputField NameInput(Transform parent)
        {
            var f = Field(parent, "Nombre_Entrada", new Vector2(0f, 0.5f), new Vector2(300f, -655f), new Vector2(540f, 76f), 32, TextAnchor.MiddleLeft, "Escribe tu nombre (máx. 16)", 26);
            f.textComponent.supportRichText = false;                      // a typed '<' can never become a tag
            f.lineType = InputField.LineType.SingleLine;
            return f;
        }

        static void RowLabel(Transform col, string label, float y) =>
            Txt(col, "Etiqueta_" + label, label, bodyFont, 29, White, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, y), new Vector2(300f, 50f), shadow: false);

        static Slider SliderRow(Transform col, string label, float y, out Text value)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateSlider(Res());
            go.name = "Slider_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-100f, y); rt.sizeDelta = new Vector2(250f, 22f);
            var slider = go.GetComponent<Slider>();
            var bg = go.transform.Find("Background").GetComponent<Image>(); bg.type = Image.Type.Sliced; bg.color = new Color(0.27f, 0.32f, 0.42f, 0.95f);
            var fill = slider.fillRect.GetComponent<Image>(); fill.sprite = art.BarFill; fill.type = Image.Type.Sliced; fill.color = Red;
            ((RectTransform)slider.handleRect).sizeDelta = new Vector2(36f, 14f);
            slider.handleRect.GetComponent<Image>().color = White;
            value = Txt(col, "Valor_" + label, "", titleFont, 26, White, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, y), new Vector2(90f, 44f), shadow: false);
            return slider;
        }

        static Dropdown DropdownRow(Transform col, string label, float y)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateDropdown(Res());
            go.name = "Dropdown_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, y); rt.sizeDelta = new Vector2(350f, 54f);
            var dd = go.GetComponent<Dropdown>();
            var img = go.GetComponent<Image>(); img.type = Image.Type.Sliced; img.color = A(Bg2, 0.96f);
            var frame = Fill("Marco", rt); frame.SetAsFirstSibling(); Img(frame, art.FieldFrame, A(Color.white, 0.2f), sliced: true);
            foreach (var t in go.GetComponentsInChildren<Text>(true)) { t.font = bodyFont; t.fontSize = 25; t.fontStyle = FontStyle.Normal; t.color = White; }
            dd.captionText.alignment = TextAnchor.MiddleLeft;
            var arrow = go.transform.Find("Arrow").GetComponent<Image>(); arrow.color = White;
            var template = (RectTransform)dd.template;
            template.sizeDelta = new Vector2(0f, 220f);
            var tImg = template.GetComponent<Image>(); tImg.sprite = art.Field; tImg.type = Image.Type.Sliced; tImg.color = new Color(0.07f, 0.09f, 0.14f, 0.98f);
            var item = template.GetComponentInChildren<Toggle>(true);
            ((RectTransform)item.transform).sizeDelta = new Vector2(0f, 40f);
            item.targetGraphic.color = new Color(0.12f, 0.15f, 0.22f, 1f);
            var icb = item.colors; icb.highlightedColor = new Color(1.6f, 0.7f, 0.8f); icb.colorMultiplier = 2f; item.colors = icb;
            ((Image)item.graphic).color = Red;
            item.GetComponentInChildren<Text>(true).color = White;
            return dd;
        }

        static Toggle ToggleRow(Transform col, string label, float y)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateToggle(Res());
            go.name = "Toggle_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-302f, y); rt.sizeDelta = new Vector2(48f, 48f);
            var toggle = go.GetComponent<Toggle>();
            var bg = (RectTransform)go.transform.Find("Background");
            bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.anchoredPosition = Vector2.zero; bg.sizeDelta = Vector2.zero;
            var bgImg = bg.GetComponent<Image>(); bgImg.type = Image.Type.Sliced; bgImg.color = A(Bg2, 0.96f);
            var frame = Fill("Marco", bg); Img(frame, art.FieldFrame, A(Color.white, 0.3f), sliced: true);
            var check = (RectTransform)toggle.graphic.transform;
            check.SetAsLastSibling();
            check.anchorMin = Vector2.zero; check.anchorMax = Vector2.one; check.anchoredPosition = Vector2.zero; check.sizeDelta = new Vector2(-8f, -8f);
            ((Image)toggle.graphic).color = Red;
            var text = go.GetComponentInChildren<Text>(true);
            if (text != null) UnityEngine.Object.DestroyImmediate(text.gameObject);
            return toggle;
        }
    }
}
