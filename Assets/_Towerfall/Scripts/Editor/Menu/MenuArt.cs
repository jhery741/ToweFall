using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Procedural art of the main menu (no external images, no fonts, no brands), following the reference
    /// "Menú épico de Towerfall en voxel": block-letter TOWERFALL title (cream/gold plastic blocks, dark
    /// outline, drop shadow), gold crown, red ribbons, dark riveted metal buttons, a red/gold primary button,
    /// line icons (play, gear, scroll, exit, plus, enter, back), a dark panel with a gold frame, and the parts of
    /// sliders, toggles and dropdowns. PNG files under Art/MainMenu/Textures, imported as sprites (9-slice
    /// borders where needed).
    /// </summary>
    public static class MenuArt
    {
        public const string Dir = "Assets/_Towerfall/Art/MainMenu";
        public const string TexDir = Dir + "/Textures";

        public sealed class Set
        {
            public Sprite Title, Crown, Ribbon, ButtonMetal, ButtonRed, Glow, Panel, Header, SliderBack, SliderFill, Knob,
                          ToggleBox, Check, DropArrow, Field, IconPlay, IconGear, IconScroll, IconExit, IconPlus, IconEnter, IconBack;
        }

        internal static Color Hex(int rgb, float a = 1f) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        internal static float Smooth(float d) => Mathf.Clamp01(0.5f - d);   // signed distance (px, negative inside) -> coverage

        internal static void Blend(Color[] px, int w, int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= w || y >= px.Length / w || c.a <= 0f) return;
            var d = px[y * w + x];
            float a = c.a + d.a * (1f - c.a);
            px[y * w + x] = a <= 0f ? Color.clear : new Color((c.r * c.a + d.r * d.a * (1f - c.a)) / a, (c.g * c.a + d.g * d.a * (1f - c.a)) / a, (c.b * c.a + d.b * d.a * (1f - c.a)) / a, a);
        }

        internal static float RoundRect(float x, float y, float x0, float y0, float x1, float y1, float r)
        {
            float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f, hx = (x1 - x0) * 0.5f - r, hy = (y1 - y0) * 0.5f - r;
            float qx = Mathf.Abs(x - cx) - hx, qy = Mathf.Abs(y - cy) - hy;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        // ------------------------------------------------------------------ title

        static readonly string[] Glyph5x7 =
        {
            "T:11111,00100,00100,00100,00100,00100,00100", "O:01110,10001,10001,10001,10001,10001,01110",
            "W:10001,10001,10001,10101,10101,11011,10001", "E:11111,10000,10000,11110,10000,10000,11111",
            "R:11110,10001,10001,11110,10100,10010,10001", "F:11111,10000,10000,11110,10000,10000,10000",
            "A:01110,10001,10001,11111,10001,10001,10001", "L:10000,10000,10000,10000,10000,10000,11111",
        };

        static bool[,] Text(string text)
        {
            int cols = text.Length * 6 - 1;
            var grid = new bool[cols, 7];
            for (int i = 0; i < text.Length; i++)
            {
                var rows = Array.Find(Glyph5x7, g => g[0] == text[i]).Substring(2).Split(',');
                for (int r = 0; r < 7; r++) for (int c = 0; c < 5; c++) if (rows[r][c] == '1') grid[i * 6 + c, 6 - r] = true;
            }
            return grid;
        }

        /// <summary>Blocks: each cell a small plastic brick (bevel light top/left, dark bottom/right), outline, drop shadow.</summary>
        static Color[] Blocks(bool[,] grid, Func<int, int, Color> face, int cell, int outline, int margin, Vector2Int shadow, out int w, out int h)
        {
            int gw = grid.GetLength(0), gh = grid.GetLength(1);
            w = gw * cell + 2 * margin; h = gh * cell + 2 * margin;
            var px = new Color[w * h];
            bool Filled(int x, int y)
            {
                int gx = (x - margin) / cell, gy = (y - margin) / cell;
                return x >= margin && y >= margin && gx < gw && gy < gh && grid[gx, gy];
            }
            bool Near(int x, int y, int r)
            {
                for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++) if (dx * dx + dy * dy <= r * r && Filled(x + dx, y + dy)) return true;
                return false;
            }
            var outlineColor = Hex(0x2A1408);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (Near(x - shadow.x, y - shadow.y, outline)) Blend(px, w, x, y, new Color(0f, 0f, 0f, 0.55f));
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!Filled(x, y)) { if (Near(x, y, outline)) Blend(px, w, x, y, outlineColor); continue; }
                int lx = (x - margin) % cell, ly = (y - margin) % cell;
                var c = face((x - margin) / cell, (y - margin) / cell);
                float k = ly >= cell - 2 || lx <= 1 ? 1.18f : ly <= 1 || lx >= cell - 2 ? 0.72f : 1f;
                if (lx == 0 && !Filled(x - 1, y) || ly == cell - 1 && !Filled(x, y + 1)) k = 1.3f;
                px[y * w + x] = new Color(Mathf.Min(1f, c.r * k), Mathf.Min(1f, c.g * k), Mathf.Min(1f, c.b * k), 1f);
            }
            return px;
        }

        // ------------------------------------------------------------------ build

        public static Set EnsureAll()
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/_Towerfall/Art", "MainMenu");
            if (!AssetDatabase.IsValidFolder(TexDir)) AssetDatabase.CreateFolder(Dir, "Textures");
            var s = new Set();

            // Title: cream stone face fading to gold at the bottom, gold rim, dark outline.
            var title = Text("TOWERFALL");
            Color Face(int gx, int gy) => Color.Lerp(Hex(0xE7A63A), Hex(0xFFF1CF), gy / 6f);
            var tpx = Blocks(title, Face, 14, 6, 14, new Vector2Int(5, -6), out int tw, out int th);
            s.Title = Save("Menu_Title", tpx, tw, th, point: true);

            // Crown (gold, red and blue gems).
            string[] crown =
            {
                "..o......o......o..", ".GGG....GGG....GGG.", "..G......G......G..", ".GGG....GGG....GGG.",
                ".GGGG..GGGGG..GGGG.", ".GGGGGGGGGGGGGGGGG.", ".GGRGGGGGBGGGGGRGG.", ".GGGGGGGGGGGGGGGGG.", "ggggggggggggggggggg",
            };
            var cg = new bool[crown[0].Length, crown.Length];
            for (int r = 0; r < crown.Length; r++) for (int c = 0; c < crown[r].Length; c++) cg[c, crown.Length - 1 - r] = crown[r][c] != '.';
            Color CrownFace(int gx, int gy)
            {
                char ch = crown[crown.Length - 1 - gy][gx];
                return ch switch { 'R' => Hex(0xD3202A), 'B' => Hex(0x2E6BE0), 'o' => Hex(0xFFE9A8), 'g' => Hex(0xB97F1F), _ => Hex(0xF2BE3C) };
            }
            var cpx = Blocks(cg, CrownFace, 10, 4, 8, new Vector2Int(3, -4), out int cw, out int ch2);
            s.Crown = Save("Menu_Crown", cpx, cw, ch2, point: true);

            // Ribbon (left half; the right one is the same sprite mirrored): red band with a swallowtail end.
            {
                const int w = 300, h = 120;
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float t = (float)x / w;
                    float top = h - 14 - 26f * Mathf.Sin(t * Mathf.PI * 0.5f), bottom = 14 + 22f * (1f - t);   // band curving up towards the title
                    float notch = Mathf.Abs(y - (top + bottom) * 0.5f) < 30f - x * 0.6f ? 1f : 0f;          // swallowtail cut
                    bool inside = y > bottom && y < top && notch == 0f;
                    bool edge = inside && (y < bottom + 6 || y > top - 6);
                    if (!inside) continue;
                    var c = Color.Lerp(Hex(0x7E0C12), Hex(0xD7232B), Mathf.InverseLerp(bottom, top, y));
                    if (edge) c = Hex(0x4A060A);
                    if (x < 40 && (x / 8) % 2 == 0 && !edge) c *= 0.92f;
                    c.a = 1f;
                    px[y * w + x] = c;
                }
                s.Ribbon = Save("Menu_Ribbon", px, w, h, point: false);
            }

            // Buttons (512 x 128, 9-slice).
            s.ButtonMetal = Save("Menu_Button_Metal", Plate(512, 128, Hex(0x5A5A66), Hex(0x2C2C35), Hex(0x15151B), Hex(0x9A9AA8), Hex(0xB8B8C4)), 512, 128, border: new Vector4(48, 40, 48, 40));
            s.ButtonRed = Save("Menu_Button_Red", Plate(512, 128, Hex(0xE3342F), Hex(0x8A1015), Hex(0x5A3A08), Hex(0xF6C85A), Hex(0xFFE08A)), 512, 128, border: new Vector4(48, 40, 48, 40));
            s.Glow = Save("Menu_Glow", Glow(256, 96), 256, 96, border: new Vector4(80, 40, 80, 40));
            s.Panel = Save("Menu_Panel", PanelTex(256), 256, 256, border: new Vector4(64, 64, 64, 64));
            s.Header = Save("Menu_Header", Plate(512, 96, Hex(0xC8282C), Hex(0x7A0E14), Hex(0x4A2A06), Hex(0xE9B850), Hex(0xFFE08A)), 512, 96, border: new Vector4(48, 34, 48, 34));
            s.Field = Save("Menu_Field", Plate(128, 64, Hex(0x3C3C46), Hex(0x24242C), Hex(0x111116), Hex(0x7E7E8C), Hex(0x9A9AA8), rivets: false), 128, 64, border: new Vector4(20, 20, 20, 20));
            s.SliderBack = Save("Menu_SliderBack", Bar(128, 32, Hex(0x1A1A20), Hex(0x6A6A78)), 128, 32, border: new Vector4(14, 14, 14, 14));
            s.SliderFill = Save("Menu_SliderFill", Bar(128, 32, Hex(0xC8282C), Hex(0xF6C85A)), 128, 32, border: new Vector4(14, 14, 14, 14));
            s.Knob = Save("Menu_Knob", Disc(64, Hex(0xF6C85A), Hex(0x8A5A10)), 64, 64);
            s.ToggleBox = Save("Menu_ToggleBox", Plate(64, 64, Hex(0x3C3C46), Hex(0x24242C), Hex(0x111116), Hex(0xE9B850), Hex(0xFFE08A), rivets: false), 64, 64, border: new Vector4(16, 16, 16, 16));
            s.Check = Save("Menu_Check", Icon(64, (x, y) => Seg(x, y, 14, 32, 27, 18, 6f) < 0 || Seg(x, y, 27, 18, 50, 46, 6f) < 0 ? -1f : 1f, Hex(0xFFE08A)), 64, 64);
            s.DropArrow = Save("Menu_DropArrow", Icon(64, (x, y) => Tri(x, y, 16, 42, 48, 42, 32, 20), Hex(0xFFE08A)), 64, 64);
            Color cream = Hex(0xFFF1CF), steel = Hex(0xD9D9E2);
            s.IconPlay = Save("Menu_Icon_Play", Icon(64, (x, y) => Tri(x, y, 16, 8, 16, 56, 54, 32), cream), 64, 64);
            s.IconGear = Save("Menu_Icon_Gear", Icon(64, Gear, steel), 64, 64);
            s.IconScroll = Save("Menu_Icon_Scroll", Icon(64, Scroll, steel), 64, 64);
            s.IconExit = Save("Menu_Icon_Exit", Icon(64, Exit, steel), 64, 64);
            s.IconPlus = Save("Menu_Icon_Plus", Icon(64, (x, y) => Mathf.Min(RoundRect(x, y, 27, 10, 37, 54, 3), RoundRect(x, y, 10, 27, 54, 37, 3)), steel), 64, 64);
            s.IconEnter = Save("Menu_Icon_Enter", Icon(64, Enter, steel), 64, 64);
            s.IconBack = Save("Menu_Icon_Back", Icon(64, (x, y) => Mathf.Min(Tri(x, y, 8, 32, 30, 52, 30, 12), RoundRect(x, y, 26, 26, 56, 38, 3)), steel), 64, 64);
            AssetDatabase.SaveAssets();
            return s;
        }

        // ------------------------------------------------------------------ shapes

        internal static float Seg(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            var p = new Vector2(x - ax, y - ay); var b = new Vector2(bx - ax, by - ay);
            float t = Mathf.Clamp01(Vector2.Dot(p, b) / b.sqrMagnitude);
            return (p - b * t).magnitude - r;
        }

        internal static float Tri(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
        {
            // signed distance of a triangle (negative inside)
            Vector2 p = new(x, y), a = new(ax, ay), b = new(bx, by), c = new(cx, cy);
            float E(Vector2 u, Vector2 v) { var e = v - u; var w = p - u; return (w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude)).magnitude; }
            float d = Mathf.Min(E(a, b), Mathf.Min(E(b, c), E(c, a)));
            float s1 = Mathf.Sign((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x)), s2 = Mathf.Sign((c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x)), s3 = Mathf.Sign((a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x));
            bool inside = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
            return inside ? -d : d;
        }

        internal static float Gear(float x, float y)
        {
            float dx = x - 32f, dy = y - 32f, r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
            float teeth = Mathf.Clamp(Mathf.Cos(a * 8f) * 3f, -1f, 1f) * 0.5f + 0.5f;
            float outer = r - (19f + 7f * teeth);
            return Mathf.Max(outer, 9f - r);
        }

        internal static float Scroll(float x, float y)
        {
            float body = RoundRect(x, y, 14, 12, 50, 52, 3);
            float holes = Mathf.Min(Mathf.Min(RoundRect(x, y, 20, 38, 44, 41, 1), RoundRect(x, y, 20, 30, 44, 33, 1)), RoundRect(x, y, 20, 22, 38, 25, 1));
            float rolls = Mathf.Min(RoundRect(x, y, 8, 50, 56, 58, 4), RoundRect(x, y, 8, 6, 56, 14, 4));
            return Mathf.Min(Mathf.Max(body, -holes), rolls);
        }

        internal static float Exit(float x, float y)
        {
            float frame = Mathf.Max(RoundRect(x, y, 26, 8, 56, 56, 3), -RoundRect(x, y, 32, 14, 50, 50, 1));
            float arrow = Mathf.Min(Tri(x, y, 6, 32, 22, 46, 22, 18), RoundRect(x, y, 16, 28, 40, 36, 2));
            return Mathf.Min(Mathf.Max(frame, -RoundRect(x, y, 24, 24, 34, 40, 0)), arrow);
        }

        internal static float Enter(float x, float y)
        {
            float frame = Mathf.Max(RoundRect(x, y, 8, 8, 38, 56, 3), -RoundRect(x, y, 14, 14, 32, 50, 1));
            float arrow = Mathf.Min(Tri(x, y, 40, 32, 24, 46, 24, 18), RoundRect(x, y, 22, 28, 58, 36, 2));
            return Mathf.Min(Mathf.Max(frame, -RoundRect(x, y, 30, 24, 40, 40, 0)), arrow);
        }

        /// <summary>Icon: anti-aliased shape with a dark outline and a soft drop shadow.</summary>
        internal static Color[] Icon(int size, Func<float, float, float> sdf, Color color)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = sdf(x + 0.5f, y + 0.5f), ds = sdf(x + 0.5f - 2f, y + 0.5f + 2f);
                Blend(px, size, x, y, new Color(0f, 0f, 0f, 0.5f * Smooth(ds - 2f)));
                Blend(px, size, x, y, new Color(0.08f, 0.06f, 0.05f, Smooth(d - 2.5f)));
                float shade = Mathf.Lerp(0.85f, 1.05f, y / (float)size);
                Blend(px, size, x, y, new Color(Mathf.Min(1, color.r * shade), Mathf.Min(1, color.g * shade), Mathf.Min(1, color.b * shade), Smooth(d)));
            }
            return px;
        }

        /// <summary>Riveted plate: rounded rect, dark outer line, light rim, inner frame, vertical gradient, bevel, corner rivets.</summary>
        static Color[] Plate(int w, int h, Color top, Color bottom, Color dark, Color rim, Color rivet, bool rivets = true)
        {
            var px = new Color[w * h];
            float r = Mathf.Min(16f, h * 0.2f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundRect(x + 0.5f, y + 0.5f, 3, 3, w - 3, h - 3, r);
                if (d > 0.5f) continue;
                Color c;
                if (d > -3f) c = dark;
                else if (d > -7f) c = Color.Lerp(rim * 0.75f, rim, (y / (float)h));
                else if (d > -9f) c = dark;
                else
                {
                    float t = y / (float)h;
                    c = Color.Lerp(bottom, top, t);
                    if (d > -12f) c *= y > h / 2 ? 1.18f : 0.8f;                                    // bevel
                    c *= 1f + 0.03f * (Mathf.PerlinNoise(x * 0.08f, y * 0.3f) - 0.5f);           // moulded texture
                }
                c.a = Smooth(d);
                Blend(px, w, x, y, c);
            }
            if (rivets)
                foreach (var (cx, cy) in new[] { (22f, 21f), (w - 22f, 21f), (22f, h - 21f), (w - 22f, h - 21f) })
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy, d = Mathf.Sqrt(dx * dx + dy * dy) - 6f;
                    if (d > 1f) continue;
                    var c = Color.Lerp(rivet * 0.55f, rivet, Mathf.Clamp01(0.5f + (dy - dx) / 10f));
                    c.a = Smooth(d);
                    Blend(px, w, x, y, c);
                }
            return px;
        }

        static Color[] PanelTex(int size)
        {
            var px = Plate(size, size, Hex(0x231D2C), Hex(0x15121C), Hex(0x0C0A10), Hex(0xC9963A), Hex(0xFFE08A));
            for (int i = 0; i < px.Length; i++) if (px[i].a > 0f && px[i].r < 0.2f) px[i].a *= 0.93f;   // slightly see-through plate
            return px;
        }

        static Color[] Bar(int w, int h, Color fill, Color rim)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundRect(x + 0.5f, y + 0.5f, 2, 6, w - 2, h - 6, 9);
                if (d > 0.5f) continue;
                var c = d > -2.5f ? rim : Color.Lerp(fill * 0.75f, fill * 1.15f, y / (float)h);
                c.a = Smooth(d);
                Blend(px, w, x, y, c);
            }
            return px;
        }

        static Color[] Disc(int size, Color face, Color rim)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f, d = Mathf.Sqrt(dx * dx + dy * dy) - size * 0.42f;
                Blend(px, size, x, y, new Color(0f, 0f, 0f, 0.4f * Smooth(Mathf.Sqrt((dx - 2) * (dx - 2) + (dy + 3) * (dy + 3)) - size * 0.42f)));
                var c = d > -4f ? rim : Color.Lerp(face * 0.85f, face * 1.1f, Mathf.Clamp01(0.5f + (dy - dx) / size));
                c.a = Smooth(d);
                Blend(px, size, x, y, c);
            }
            return px;
        }

        static Color[] Glow(int w, int h)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundRect(x + 0.5f, y + 0.5f, 30, 30, w - 30, h - 30, 12);
                float a = Mathf.Clamp01(1f - Mathf.Max(d, 0f) / 28f);
                px[y * w + x] = new Color(1f, 0.78f, 0.3f, a * a * 0.85f);
            }
            return px;
        }

        // ------------------------------------------------------------------ save

        static Sprite Save(string name, Color[] px, int w, int h, bool point = false, Vector4 border = default)
        {
            string path = $"{TexDir}/{name}.png";
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = border;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.filterMode = point ? FilterMode.Point : FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
