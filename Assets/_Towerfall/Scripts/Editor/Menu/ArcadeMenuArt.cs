using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using static Towerfall.EditorTools.Menu.MenuArt;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Procedural art of the redesigned menus (2026-12-13, modern arcade, same identity as the in-match HUD): white
    /// shapes tinted in the scene (angled buttons, cut-corner panels and cards, fields, glows, vignette, shine), white
    /// line icons with a soft dark edge, a spinner ring, a soft dot for the ambient particles and the HOT STUDIOS flame.
    /// No external images. PNGs under Art/MainMenu/Arcade, imported as sprites (9-slice borders where noted).
    /// </summary>
    public static class ArcadeMenuArt
    {
        public const string Dir = MenuArt.Dir + "/Arcade";

        public sealed class Set
        {
            public Sprite Btn, BtnFrame, Slant, Shine, Panel, PanelFrame, Field, FieldFrame, Glow, Vignette, LeftShade, Dot, Knob,
                          Check, Arrow, Ring, Flame, BarBack, BarFill, Line,
                          IconPlay, IconGear, IconCredits, IconExit, IconPlus, IconEnter, IconBack, IconCopy, IconCastle, IconUsers, IconLan, IconSearch;
        }

        const float Skew = 22f;   // px the angled buttons lean over their height

        public static Set EnsureAll()
        {
            if (!AssetDatabase.IsValidFolder(MenuArt.Dir)) AssetDatabase.CreateFolder("Assets/_Towerfall/Art", "MainMenu");
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder(MenuArt.Dir, "Arcade");
            var s = new Set();
            Color w = Color.white;
            // angled button (parallelogram with cut tips): fill + 3 px frame; 9-slice keeps the slanted ends
            s.Btn = Save("UI_Btn", Shape(256, 96, (x, y) => Angled(x, y, 256, 96, Skew), w), 256, 96, new Vector4(44, 24, 44, 24));
            s.BtnFrame = Save("UI_BtnFrame", Frame(256, 96, (x, y) => Angled(x, y, 256, 96, Skew), 3f, w), 256, 96, new Vector4(44, 24, 44, 24));
            s.Slant = Save("UI_Slant", Shape(40, 96, (x, y) => Angled(x, y, 40, 96, Skew), w), 40, 96, new Vector4(0, 20, 0, 20));
            s.Shine = Save("UI_Shine", ShineTex(128, 96), 128, 96);
            // cut-corner panel / card (top-left and bottom-right chamfers) and the smaller field
            s.Panel = Save("UI_Panel", Shape(128, 128, (x, y) => Cut(x, y, 128, 128, 30f), w), 128, 128, new Vector4(40, 40, 40, 40));
            s.PanelFrame = Save("UI_PanelFrame", Frame(128, 128, (x, y) => Cut(x, y, 128, 128, 30f), 3f, w), 128, 128, new Vector4(40, 40, 40, 40));
            s.Field = Save("UI_Field", Shape(64, 64, (x, y) => Cut(x, y, 64, 64, 12f), w), 64, 64, new Vector4(18, 18, 18, 18));
            s.FieldFrame = Save("UI_FieldFrame", Frame(64, 64, (x, y) => Cut(x, y, 64, 64, 12f), 2f, w), 64, 64, new Vector4(18, 18, 18, 18));
            s.BarBack = Save("UI_BarBack", Shape(128, 24, (x, y) => Angled(x, y, 128, 24, 8f), w), 128, 24, new Vector4(14, 0, 14, 0));
            s.BarFill = s.BarBack;
            s.Glow = Save("UI_Glow", GlowTex(256, 128), 256, 128, new Vector4(90, 50, 90, 50));
            s.Vignette = Save("UI_Vignette", VignetteTex(256), 256, 256);
            s.LeftShade = Save("UI_LeftShade", ShadeTex(256, 8), 256, 8);
            s.Line = Save("UI_Line", LineTex(256, 16), 256, 16);
            s.Dot = Save("UI_Dot", DotTex(64), 64, 64);
            s.Knob = Save("UI_Knob", Shape(64, 64, (x, y) => Mathf.Abs(x - 32f) + Mathf.Abs(y - 32f) - 24f, w), 64, 64);
            s.Ring = Save("UI_Ring", Shape(128, 128, Ring, w), 128, 128);
            s.Flame = Save("UI_Flame", FlameTex(128), 128, 128);
            s.Check = Save("UI_Check", Icon(64, (x, y) => Seg(x, y, 14, 32, 27, 18, 6f) < 0 || Seg(x, y, 27, 18, 50, 46, 6f) < 0 ? -1f : 1f, w), 64, 64);
            s.Arrow = Save("UI_Arrow", Icon(64, (x, y) => Mathf.Min(Seg(x, y, 16, 40, 32, 24, 5f), Seg(x, y, 32, 24, 48, 40, 5f)), w), 64, 64);
            s.IconPlay = Save("UI_Icon_Play", Icon(96, (x, y) => Tri(x, y, 26, 14, 26, 82, 80, 48), w), 96, 96);
            s.IconGear = Save("UI_Icon_Gear", Icon(64, Gear, w), 64, 64);
            s.IconCredits = Save("UI_Icon_Credits", Icon(64, Star, w), 64, 64);
            s.IconExit = Save("UI_Icon_Exit", Icon(64, Exit, w), 64, 64);
            s.IconPlus = Save("UI_Icon_Plus", Icon(64, (x, y) => Mathf.Min(RoundRect(x, y, 27, 10, 37, 54, 3), RoundRect(x, y, 10, 27, 54, 37, 3)), w), 64, 64);
            s.IconEnter = Save("UI_Icon_Enter", Icon(128, (x, y) => Enter(x * 0.5f, y * 0.5f) * 2f, w), 128, 128);
            s.IconBack = Save("UI_Icon_Back", Icon(64, (x, y) => Mathf.Min(Tri(x, y, 8, 32, 30, 52, 30, 12), RoundRect(x, y, 26, 26, 56, 38, 3)), w), 64, 64);
            s.IconCopy = Save("UI_Icon_Copy", Icon(64, (x, y) => Mathf.Min(Mathf.Max(RoundRect(x, y, 22, 8, 56, 42, 4), -RoundRect(x, y, 28, 14, 50, 36, 2)),
                                                                           Mathf.Max(RoundRect(x, y, 8, 22, 42, 56, 4), -RoundRect(x, y, 14, 28, 36, 50, 2))), w), 64, 64);
            s.IconCastle = Save("UI_Icon_Castle", Icon(128, Castle, w), 128, 128);
            s.IconUsers = Save("UI_Icon_Users", Icon(64, Users, w), 64, 64);
            s.IconLan = Save("UI_Icon_Lan", Icon(128, Lan, w), 128, 128);                       // 2026-12-13: local network
            s.IconSearch = Save("UI_Icon_Search", Icon(64, (x, y) => Mathf.Min(Mathf.Abs(Mathf.Sqrt((x - 27f) * (x - 27f) + (y - 37f) * (y - 37f)) - 14f) - 4f,
                                                                                 Seg(x, y, 37f, 27f, 54f, 10f, 5f)), w), 64, 64);
            AssetDatabase.SaveAssets();
            return s;
        }

        // ------------------------------------------------------------------ shapes (signed distance, px, negative inside)

        /// <summary>Parallelogram leaning right with small cut tips.</summary>
        static float Angled(float x, float y, int w, int h, float skew)
        {
            float t = y / h;                                         // 0 bottom .. 1 top
            float left = 3f + skew * t, right = w - 3f - skew * (1f - t);
            float dx = Mathf.Max(left - x, x - right) * 0.97f;      // horizontal distance through the slanted sides
            float dy = Mathf.Max(3f - y, y - (h - 3f));
            return Mathf.Max(dx, dy);
        }

        /// <summary>Rectangle with chamfered top-left and bottom-right corners.</summary>
        static float Cut(float x, float y, int w, int h, float c)
        {
            float box = Mathf.Max(Mathf.Max(3f - x, x - (w - 3f)), Mathf.Max(3f - y, y - (h - 3f)));
            float tl = ((x - 3f) - (y - (h - 3f)) - c) * -0.7071f;  // top-left corner: x - y > -(h - c)
            float corner1 = -((x - 3f) + ((h - 3f) - y) - c) * 0.7071f;
            float corner2 = -(((w - 3f) - x) + (y - 3f) - c) * 0.7071f;
            _ = tl;
            return Mathf.Max(box, Mathf.Max(corner1, corner2));
        }

        static float Ring(float x, float y)
        {
            float dx = x - 64f, dy = y - 64f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float band = Mathf.Abs(r - 50f) - 7f;
            float a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;          // a gap of 90 degrees
            float gap = (a > 0f && a < 90f) ? 1f : -1f;
            return gap > 0f ? Mathf.Max(band, 4f) : band;
        }

        static float Star(float x, float y)
        {
            float dx = x - 32f, dy = y - 31f, a = Mathf.Atan2(dy, dx) + Mathf.PI / 2f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float k = Mathf.Cos(Mathf.PI / 5f) / Mathf.Cos(Mathf.Repeat(a, 2f * Mathf.PI / 5f) - Mathf.PI / 5f);
            float outer = Mathf.Lerp(12f, 27f, Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 1.6f));
            return (r - outer * 0.9f) * 0.8f + (1f - k) * 0f;
        }

        static float Castle(float x, float y)
        {
            float body = RoundRect(x, y, 30, 12, 98, 78, 3);
            float merlons = Mathf.Min(Mathf.Min(RoundRect(x, y, 30, 70, 44, 92, 2), RoundRect(x, y, 57, 70, 71, 92, 2)), RoundRect(x, y, 84, 70, 98, 92, 2));
            float tower = RoundRect(x, y, 50, 12, 78, 104, 3);
            float tmerl = Mathf.Min(RoundRect(x, y, 50, 98, 58, 116, 2), RoundRect(x, y, 70, 98, 78, 116, 2));
            float door = RoundRect(x, y, 56, 8, 72, 38, 7);
            float window = RoundRect(x, y, 60, 62, 68, 80, 3);
            return Mathf.Max(Mathf.Min(Mathf.Min(body, merlons), Mathf.Min(tower, tmerl)), -Mathf.Min(door, window));
        }

        /// <summary>Local network: a screen (the host) linked to three players.</summary>
        static float Lan(float x, float y)
        {
            float screen = Mathf.Max(RoundRect(x, y, 40, 70, 88, 108, 5), -RoundRect(x, y, 47, 77, 81, 101, 2));
            float stand = RoundRect(x, y, 58, 60, 70, 72, 1);
            float bus = RoundRect(x, y, 22, 44, 106, 52, 2);
            float drop = Mathf.Min(RoundRect(x, y, 60, 48, 68, 62, 1), Mathf.Min(RoundRect(x, y, 22, 26, 30, 50, 1), RoundRect(x, y, 98, 26, 106, 50, 1)));
            float nodes = Mathf.Min(Mathf.Min(RoundRect(x, y, 10, 8, 42, 30, 5), RoundRect(x, y, 48, 8, 80, 30, 5)), RoundRect(x, y, 86, 8, 118, 30, 5));
            float mid = RoundRect(x, y, 60, 26, 68, 48, 1);
            return Mathf.Min(Mathf.Min(Mathf.Min(screen, stand), Mathf.Min(bus, drop)), Mathf.Min(nodes, mid));
        }

        static float Users(float x, float y)
        {
            float head1 = Mathf.Sqrt((x - 24f) * (x - 24f) + (y - 42f) * (y - 42f)) - 9f;
            float body1 = RoundRect(x, y, 8, 8, 40, 30, 10);
            float head2 = Mathf.Sqrt((x - 42f) * (x - 42f) + (y - 44f) * (y - 44f)) - 8f;
            float body2 = RoundRect(x, y, 28, 10, 58, 32, 10);
            return Mathf.Min(Mathf.Min(head1, body1), Mathf.Min(head2, body2));
        }

        static Color[] Shape(int w, int h, Func<float, float, float> sdf, Color color)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = sdf(x + 0.5f, y + 0.5f);
                px[y * w + x] = new Color(color.r, color.g, color.b, color.a * Smooth(d));
            }
            return px;
        }

        static Color[] Frame(int w, int h, Func<float, float, float> sdf, float width, Color color)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = sdf(x + 0.5f, y + 0.5f);
                float a = Smooth(d) * Smooth(-d - width);           // inside the shape, within 'width' of its edge
                px[y * w + x] = new Color(color.r, color.g, color.b, color.a * a);
            }
            return px;
        }

        static Color[] ShineTex(int w, int h)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x - (y - h * 0.5f) * 0.45f) / w;          // slanted band
                float a = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) * 4f);
                px[y * w + x] = new Color(1f, 1f, 1f, a * a * 0.55f);
            }
            return px;
        }

        static Color[] GlowTex(int w, int h)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundRect(x + 0.5f, y + 0.5f, 44, 44, w - 44, h - 44, 10);
                float a = Mathf.Clamp01(1f - Mathf.Max(d, 0f) / 42f);
                px[y * w + x] = new Color(1f, 1f, 1f, a * a * (d < 0f ? 0.1f : 0.9f));   // mostly an outer glow
            }
            return px;
        }

        static Color[] VignetteTex(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                float a = Mathf.Clamp01((r - 0.55f) / 0.85f);
                px[y * n + x] = new Color(0f, 0f, 0f, a * a * 0.85f);
            }
            return px;
        }

        static Color[] ShadeTex(int w, int h)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) { float t = x / (w - 1f); px[y * w + x] = new Color(0f, 0f, 0f, Mathf.Pow(1f - t, 1.6f)); }
            return px;
        }

        static Color[] LineTex(int w, int h)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = Mathf.Abs(x / (w - 1f) * 2f - 1f), v = Mathf.Abs(y / (h - 1f) * 2f - 1f);
                px[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - u * u) * Mathf.Clamp01(1f - v * v * v));
            }
            return px;
        }

        static Color[] DotTex(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * n + x] = new Color(1f, 1f, 1f, a * a);
            }
            return px;
        }

        /// <summary>HOT STUDIOS flame: orange outer flame, yellow inner flame, soft dark edge (the studio's discreet mark).</summary>
        static Color[] FlameTex(int n)
        {
            float Flame(float x, float y, float cx, float by, float r, float hgt)
            {
                float body = Mathf.Sqrt((x - cx) * (x - cx) + (y - (by + r)) * (y - (by + r))) - r;
                float tip = Tri(x, y, cx - r * 0.98f, by + r * 1.05f, cx + r * 0.98f, by + r * 1.05f, cx + r * 0.25f, by + hgt);
                float lick = Tri(x, y, cx - r * 0.95f, by + r * 1.2f, cx - r * 0.1f, by + r * 1.3f, cx - r * 0.75f, by + hgt * 0.72f);
                return Mathf.Min(body, Mathf.Min(tip, lick));
            }
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float outer = Flame(fx, fy, 64f, 10f, 34f, 116f), inner = Flame(fx, fy, 66f, 14f, 18f, 72f);
                Blend(px, n, x, y, new Color(0f, 0f, 0f, 0.45f * Smooth(Flame(fx - 3f, fy + 3f, 64f, 10f, 34f, 116f) - 3f)));
                Blend(px, n, x, y, new Color(Mathf.Lerp(0.85f, 1f, fy / n), Mathf.Lerp(0.18f, 0.42f, fy / n), 0.08f, Smooth(outer)));
                Blend(px, n, x, y, new Color(1f, Mathf.Lerp(0.75f, 0.92f, fy / n), 0.3f, Smooth(inner)));
            }
            return px;
        }

        static Sprite Save(string name, Color[] px, int w, int h, Vector4 border = default)
        {
            string path = $"{Dir}/{name}.png";
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = border; imp.alphaIsTransparency = true; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.wrapMode = TextureWrapMode.Clamp; imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
