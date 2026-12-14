using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Towerfall.Netcode;
using Towerfall.NetGame;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using UnityEditor.U2D;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// HUD redesign (2026-12-12): draws every sprite of the new "Modern Arcade" HUD from signed-distance shapes (no external
    /// art, no licences to track), creates the TextMeshPro font assets from the OFL fonts in Art/UI/Fonts, imports the
    /// synthesised sounds and wires everything into Resources/HudSkin. Idempotent. Step 1 (ImportTmp) imports the TMP
    /// essential resources once; step 2 (Build) does the rest.
    /// </summary>
    public static class HudArtBuilder
    {
        const string Root = "Assets/_Towerfall/Art/UI/HUD";
        const string AtlasDir = Root + "/Atlas", WheelDir = Root + "/Wheel", FontDir = "Assets/_Towerfall/Art/UI/Fonts";
        const string AudioDir = "Assets/_Towerfall/Audio/HUD";
        const string SkinPath = "Assets/_Towerfall/Resources/HudSkin.asset";

        public static string ImportTmp()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset") != null) return "TMP essentials already imported|";
            string pkg = null;
            foreach (var d in Directory.GetDirectories("Library/PackageCache", "com.unity.ugui@*"))
            {
                var p = Path.Combine(d, "Package Resources", "TMP Essential Resources.unitypackage");
                if (File.Exists(p)) pkg = p;
            }
            if (pkg == null) return "TMP essentials package not found|";
            AssetDatabase.ImportPackage(pkg, false);
            return "importing " + pkg + "|";
        }

        // ================================================================== painter

        sealed class Px
        {
            public readonly int W, H; public readonly Color[] C;
            public Px(int w, int h) { W = w; H = h; C = new Color[w * h]; }

            void Over(int i, Color col, float a)
            {
                a = Mathf.Clamp01(a * col.a); if (a <= 0f) return;
                var d = C[i]; float oa = a + d.a * (1f - a);
                if (oa <= 0f) return;
                C[i] = new Color((col.r * a + d.r * d.a * (1f - a)) / oa, (col.g * a + d.g * d.a * (1f - a)) / oa, (col.b * a + d.b * d.a * (1f - a)) / oa, oa);
            }

            void Loop(RectInt b, Action<int, Vector2> f)
            {
                int x0 = Mathf.Max(0, b.xMin), x1 = Mathf.Min(W, b.xMax), y0 = Mathf.Max(0, b.yMin), y1 = Mathf.Min(H, b.yMax);
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) f(y * W + x, new Vector2(x + 0.5f, y + 0.5f));
            }
            RectInt All => new(0, 0, W, H);

            public void Fill(Func<Vector2, float> sdf, Func<Vector2, Color> col, RectInt? box = null) =>
                Loop(box ?? All, (i, p) => { float d = sdf(p); if (d < 1f) Over(i, col(p), Mathf.Clamp01(0.5f - d)); });
            public void Fill(Func<Vector2, float> sdf, Color col, RectInt? box = null) => Fill(sdf, _ => col, box);
            public void Stroke(Func<Vector2, float> sdf, float width, Color col, RectInt? box = null) =>
                Loop(box ?? All, (i, p) => { float d = Mathf.Abs(sdf(p)) - width * 0.5f; if (d < 1f) Over(i, col, Mathf.Clamp01(0.5f - d)); });
            /// <summary>Soft light outside the shape (and a little inside), fading over <paramref name="radius"/> px.</summary>
            public void Glow(Func<Vector2, float> sdf, float radius, Color col, float strength = 1f, RectInt? box = null) =>
                Loop(box ?? All, (i, p) => { float d = sdf(p); if (d > -2f && d < radius) { float t = 1f - Mathf.Clamp01(d / radius); Over(i, col, strength * t * t); } });

            public byte[] Png() { var t = new Texture2D(W, H, TextureFormat.RGBA32, false); t.SetPixels(C); t.Apply(); var b = t.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(t); return b; }
        }

        // ================================================================== signed distances (pixels or unit space)

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ring(Vector2 p, Vector2 c, float r, float w) => Mathf.Abs((p - c).magnitude - r) - w;
        static float Seg(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a; float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - r;
        }
        static float Poly(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]), s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-9f, Vector2.Dot(e, e)));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }
        /// <summary>Arc of a ring between two angles (degrees, clockwise from the top), round ends.</summary>
        static float Arc(Vector2 p, Vector2 c, float r, float w, float a0, float a1)
        {
            Vector2 q = p - c; float ang = Mathf.Repeat(Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, 360f);
            float span = Mathf.Repeat(a1 - a0, 360f), rel = Mathf.Repeat(ang - a0, 360f);
            if (rel <= span) return Mathf.Abs(q.magnitude - r) - w;
            Vector2 e0 = c + Dir(a0) * r, e1 = c + Dir(a1) * r;
            return Mathf.Min((p - e0).magnitude, (p - e1).magnitude) - w;
        }
        static Vector2 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(a), Mathf.Cos(a)); }
        static Vector2 V(float x, float y) => new(x, y);
        static Vector2[] P(params float[] xy) { var v = new Vector2[xy.Length / 2]; for (int i = 0; i < v.Length; i++) v[i] = new Vector2(xy[2 * i], xy[2 * i + 1]); return v; }
        static float Min(params float[] d) { float m = float.MaxValue; foreach (var x in d) m = Mathf.Min(m, x); return m; }
        static float Sub(float a, float b) => Mathf.Max(a, -b);
        static Vector2[] Scale(Vector2[] v, Vector2 c, float k) { var o = new Vector2[v.Length]; for (int i = 0; i < v.Length; i++) o[i] = c + (v[i] - c) * k; return o; }

        // ================================================================== icons (unit space, y up)

        delegate float Shape(Vector2 q);

        static Shape Icon(Powerup p) => p switch
        {
            Powerup.Shield => q => { var s = P(0.5f, 0.93f, 0.84f, 0.8f, 0.8f, 0.42f, 0.5f, 0.07f, 0.2f, 0.42f, 0.16f, 0.8f); return Min(Sub(Poly(q, s), Poly(q, Scale(s, V(0.5f, 0.52f), 0.72f))), Seg(q, V(0.5f, 0.28f), V(0.5f, 0.74f), 0.055f), Seg(q, V(0.33f, 0.56f), V(0.67f, 0.56f), 0.055f)); },
            Powerup.FastBazooka => Rocket,
            Powerup.FastBombs => q => Min(Bomb(q, V(0.6f, 0.42f), 0.27f), Seg(q, V(0.06f, 0.5f), V(0.22f, 0.5f), 0.04f), Seg(q, V(0.1f, 0.36f), V(0.24f, 0.36f), 0.035f), Seg(q, V(0.12f, 0.64f), V(0.24f, 0.64f), 0.035f)),
            Powerup.BigBlast => q => Sub(Star(q, V(0.5f, 0.5f), 0.46f, 0.22f, 8, 0f), Circle(q, V(0.5f, 0.5f), 0.1f)),
            Powerup.Speed => q => Min(Chevron(q, 0.22f), Chevron(q, 0.52f)),
            Powerup.Heal => q => Min(Seg(q, V(0.5f, 0.18f), V(0.5f, 0.82f), 0.12f), Seg(q, V(0.18f, 0.5f), V(0.82f, 0.5f), 0.12f)),
            Powerup.InfiniteMines => q => Min(Ring(q, V(0.31f, 0.5f), 0.17f, 0.065f), Ring(q, V(0.69f, 0.5f), 0.17f, 0.065f)),
            Powerup.BazookaBombs => q => Min(Seg(q, V(0.08f, 0.32f), V(0.5f, 0.32f), 0.1f), Seg(q, V(0.18f, 0.2f), V(0.24f, 0.14f), 0.04f), Bomb(q, V(0.72f, 0.6f), 0.2f)),
            Powerup.BombTrail => q => Min(Bomb(q, V(0.2f, 0.22f), 0.12f), Bomb(q, V(0.45f, 0.44f), 0.15f), Bomb(q, V(0.74f, 0.66f), 0.19f)),
            Powerup.MegaJump => q => Min(Chevron90(q, 0.6f), Chevron90(q, 0.36f), Seg(q, V(0.22f, 0.1f), V(0.78f, 0.1f), 0.05f)),
            Powerup.MegaBomb => q => Min(Bomb(q, V(0.46f, 0.42f), 0.33f), Star(q, V(0.82f, 0.84f), 0.15f, 0.05f, 8, 0f)),
            Powerup.SwordUltimate => q => Min(Sword(q), Arc(q, V(0.5f, 0.2f), 0.4f, 0.035f, 300f, 60f)),
            Powerup.Drunk => q => Min(Arc(q, V(0.5f, 0.5f), 0.38f, 0.055f, 40f, 330f), Arc(q, V(0.5f, 0.5f), 0.24f, 0.055f, 220f, 150f), Circle(q, V(0.5f, 0.5f), 0.08f)),
            Powerup.Inverted => q => Min(Seg(q, V(0.18f, 0.66f), V(0.72f, 0.66f), 0.055f), Poly(q, P(0.68f, 0.82f, 0.9f, 0.66f, 0.68f, 0.5f)), Seg(q, V(0.28f, 0.34f), V(0.82f, 0.34f), 0.055f), Poly(q, P(0.32f, 0.5f, 0.1f, 0.34f, 0.32f, 0.18f))),
            Powerup.SuperJump => q => Min(Chevron90(q, 0.5f), Seg(q, V(0.22f, 0.12f), V(0.78f, 0.12f), 0.05f)),
            _ => q => Circle(q, V(0.5f, 0.5f), 0.3f),
        };

        static float Rocket(Vector2 q)
        {
            // a rocket flying up-right with fins and a flame
            Vector2 a = V(0.22f, 0.22f), b = V(0.66f, 0.66f), d = (b - a).normalized, n = V(-d.y, d.x);
            float body = Seg(q, a, b, 0.11f);
            float nose = Poly(q, new[] { b + n * 0.11f, b + d * 0.2f, b - n * 0.11f });
            float fin1 = Poly(q, new[] { a + n * 0.1f, a + n * 0.24f - d * 0.08f, a + d * 0.14f + n * 0.1f });
            float fin2 = Poly(q, new[] { a - n * 0.1f, a - n * 0.24f - d * 0.08f, a + d * 0.14f - n * 0.1f });
            float flame = Poly(q, new[] { a - d * 0.06f + n * 0.06f, a - d * 0.24f, a - d * 0.06f - n * 0.06f });
            return Min(body, nose, fin1, fin2, flame);
        }
        static float Bomb(Vector2 q, Vector2 c, float r)
        {
            Vector2 top = c + V(0.55f, 0.75f) * r;
            return Min(Circle(q, c, r), Seg(q, c + V(0.45f, 0.62f) * r, top, r * 0.16f), Seg(q, top, top + V(0.35f, 0.25f) * r, r * 0.08f), Circle(q, top + V(0.45f, 0.38f) * r, r * 0.13f));
        }
        static float Star(Vector2 q, Vector2 c, float ro, float ri, int n, float rot)
        {
            var v = new Vector2[n * 2];
            for (int i = 0; i < n * 2; i++) v[i] = c + Dir(rot + i * 180f / n) * (i % 2 == 0 ? ro : ri);
            Array.Reverse(v);
            return Poly(q, v);
        }
        static float Chevron(Vector2 q, float x) => Poly(q, P(x, 0.82f, x + 0.16f, 0.82f, x + 0.36f, 0.5f, x + 0.16f, 0.18f, x, 0.18f, x + 0.2f, 0.5f));
        static float Chevron90(Vector2 q, float y) => Poly(q, P(0.18f, y, 0.5f, y + 0.3f, 0.82f, y, 0.82f, y - 0.14f, 0.5f, y + 0.14f, 0.18f, y - 0.14f));
        static float Sword(Vector2 q) => Min(Poly(q, P(0.45f, 0.36f, 0.55f, 0.36f, 0.55f, 0.82f, 0.5f, 0.94f, 0.45f, 0.82f)), Seg(q, V(0.3f, 0.34f), V(0.7f, 0.34f), 0.045f),
                                             Seg(q, V(0.5f, 0.3f), V(0.5f, 0.16f), 0.045f), Circle(q, V(0.5f, 0.11f), 0.055f));

        static float Hook(Vector2 q) => Min(Seg(q, V(0.6f, 0.9f), V(0.6f, 0.4f), 0.05f), Arc(q, V(0.42f, 0.4f), 0.18f, 0.05f, 90f, 270f), Poly(q, P(0.18f, 0.42f, 0.32f, 0.56f, 0.32f, 0.36f)),
                                           Seg(q, V(0.6f, 0.9f), V(0.84f, 0.9f), 0.04f));
        static float Mine(Vector2 q) => Min(Mathf.Max(Circle(q, V(0.5f, 0.3f), 0.3f), 0.3f - q.y), Seg(q, V(0.14f, 0.28f), V(0.86f, 0.28f), 0.06f), Seg(q, V(0.5f, 0.6f), V(0.5f, 0.76f), 0.04f),
                                           Circle(q, V(0.5f, 0.8f), 0.06f), Seg(q, V(0.27f, 0.5f), V(0.18f, 0.6f), 0.03f), Seg(q, V(0.73f, 0.5f), V(0.82f, 0.6f), 0.03f));
        static float Wave(Vector2 q) => Min(Arc(q, V(0.5f, 0.16f), 0.2f, 0.05f, 300f, 60f), Arc(q, V(0.5f, 0.16f), 0.38f, 0.05f, 295f, 65f), Arc(q, V(0.5f, 0.16f), 0.56f, 0.045f, 300f, 60f),
                                           Seg(q, V(0.08f, 0.14f), V(0.92f, 0.14f), 0.04f));
        static float Meteor(Vector2 q)
        {
            // a rock with a wide flame tail towards the top left, and two streaks
            Vector2 c = V(0.62f, 0.36f), far = V(0.1f, 0.92f), d = (far - c).normalized, n = V(-d.y, d.x);
            return Min(Circle(q, c, 0.22f), Poly(q, new[] { c + n * 0.2f, far, c - n * 0.2f }),
                       Seg(q, c + n * 0.3f + d * 0.1f, c + n * 0.3f + d * 0.42f, 0.035f), Seg(q, c - n * 0.3f + d * 0.06f, c - n * 0.3f + d * 0.34f, 0.035f));
        }
        static float Quake(Vector2 q) => Min(Sub(Poly(q, P(0.08f, 0.12f, 0.92f, 0.12f, 0.92f, 0.42f, 0.08f, 0.42f)), Min(Seg(q, V(0.5f, 0.44f), V(0.42f, 0.32f), 0.03f), Seg(q, V(0.42f, 0.32f), V(0.56f, 0.24f), 0.03f), Seg(q, V(0.56f, 0.24f), V(0.48f, 0.1f), 0.03f))),
                                            Seg(q, V(0.18f, 0.6f), V(0.18f, 0.84f), 0.04f), Seg(q, V(0.5f, 0.58f), V(0.5f, 0.9f), 0.04f), Seg(q, V(0.82f, 0.6f), V(0.82f, 0.84f), 0.04f));
        static float Wind(Vector2 q) => Min(Seg(q, V(0.08f, 0.68f), V(0.6f, 0.68f), 0.045f), Arc(q, V(0.62f, 0.78f), 0.1f, 0.045f, 180f, 30f),
                                           Seg(q, V(0.14f, 0.48f), V(0.78f, 0.48f), 0.045f), Arc(q, V(0.78f, 0.6f), 0.12f, 0.045f, 180f, 30f),
                                           Seg(q, V(0.08f, 0.28f), V(0.56f, 0.28f), 0.045f), Arc(q, V(0.58f, 0.18f), 0.1f, 0.045f, 150f, 0f));
        static float Crate(Vector2 q) => Min(Sub(Poly(q, P(0.3f, 0.06f, 0.7f, 0.06f, 0.7f, 0.38f, 0.3f, 0.38f)), Seg(q, V(0.34f, 0.1f), V(0.66f, 0.34f), 0.025f)),
                                            Mathf.Max(Circle(q, V(0.5f, 0.66f), 0.32f), 0.66f - q.y), Seg(q, V(0.2f, 0.64f), V(0.34f, 0.38f), 0.02f), Seg(q, V(0.8f, 0.64f), V(0.66f, 0.38f), 0.02f), Seg(q, V(0.5f, 0.64f), V(0.5f, 0.38f), 0.02f));
        static float Tower(Vector2 q) => Sub(Min(Poly(q, P(0.26f, 0.08f, 0.74f, 0.08f, 0.7f, 0.66f, 0.3f, 0.66f)), Poly(q, P(0.2f, 0.66f, 0.8f, 0.66f, 0.8f, 0.92f, 0.68f, 0.92f, 0.68f, 0.8f, 0.56f, 0.8f, 0.56f, 0.92f, 0.44f, 0.92f, 0.44f, 0.8f, 0.32f, 0.8f, 0.32f, 0.92f, 0.2f, 0.92f))),
                                         Min(Mathf.Max(Circle(q, V(0.5f, 0.3f), 0.1f), 0.3f - q.y), Poly(q, P(0.4f, 0.08f, 0.6f, 0.08f, 0.6f, 0.3f, 0.4f, 0.3f))));
        static float Clock(Vector2 q) => Min(Ring(q, V(0.5f, 0.46f), 0.34f, 0.06f), Seg(q, V(0.5f, 0.46f), V(0.5f, 0.66f), 0.05f), Seg(q, V(0.5f, 0.46f), V(0.64f, 0.38f), 0.05f), Seg(q, V(0.4f, 0.9f), V(0.6f, 0.9f), 0.05f), Seg(q, V(0.5f, 0.9f), V(0.5f, 0.82f), 0.04f));
        static float Warning(Vector2 q) => Min(Sub(Poly(q, P(0.5f, 0.92f, 0.94f, 0.1f, 0.06f, 0.1f)), Poly(q, P(0.5f, 0.74f, 0.79f, 0.2f, 0.21f, 0.2f))), Seg(q, V(0.5f, 0.62f), V(0.5f, 0.4f), 0.05f), Circle(q, V(0.5f, 0.28f), 0.05f));
        static float Health(Vector2 q) => Min(Seg(q, V(0.5f, 0.16f), V(0.5f, 0.84f), 0.13f), Seg(q, V(0.16f, 0.5f), V(0.84f, 0.5f), 0.13f));
        static float Crown(Vector2 q) => Poly(q, P(0.08f, 0.2f, 0.92f, 0.2f, 0.98f, 0.82f, 0.72f, 0.5f, 0.5f, 0.9f, 0.28f, 0.5f, 0.02f, 0.82f));
        static float Arrow(Vector2 q) => Min(Seg(q, V(0.5f, 0.12f), V(0.5f, 0.6f), 0.08f), Poly(q, P(0.5f, 0.92f, 0.82f, 0.56f, 0.18f, 0.56f)));
        static float LetterT(Vector2 q) => Poly(q, P(0.18f, 0.84f, 0.82f, 0.84f, 0.82f, 0.68f, 0.72f, 0.62f, 0.6f, 0.68f, 0.6f, 0.22f, 0.68f, 0.14f, 0.32f, 0.14f, 0.4f, 0.22f, 0.4f, 0.68f, 0.28f, 0.62f, 0.18f, 0.68f));

        /// <summary>Draws a unit-space icon at <paramref name="centre"/> (px), <paramref name="size"/> px, rotated (degrees, clockwise).</summary>
        static void DrawIcon(Px px, Shape s, Vector2 centre, float size, float rotDeg, Color fill, Color outline, float outlineW)
        {
            float rad = -rotDeg * Mathf.Deg2Rad, cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            Func<Vector2, float> sdf = p => { Vector2 d = p - centre; Vector2 l = new(d.x * cs - d.y * sn, d.x * sn + d.y * cs); return s(l / size + V(0.5f, 0.5f)) * size; };
            int half = Mathf.CeilToInt(size * 0.75f + outlineW + 4);
            var box = new RectInt(Mathf.FloorToInt(centre.x) - half, Mathf.FloorToInt(centre.y) - half, half * 2, half * 2);
            if (outlineW > 0f) px.Fill(p => sdf(p) - outlineW, outline, box);
            px.Fill(sdf, fill, box);
        }

        static Sprite IconSprite(string name, Shape s, float scale = 0.84f)
        {
            var px = new Px(128, 128);
            DrawIcon(px, s, V(64, 64), 128 * scale, 0f, Color.white, new Color(0.02f, 0.04f, 0.08f, 0.85f), 3f);
            return Save(px, AtlasDir + "/" + name + ".png", Vector4.zero, false);
        }

        // ================================================================== save / import

        static Sprite Save(Px px, string path, Vector4 border, bool big)
        {
            File.WriteAllBytes(path, px.Png());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear; imp.spriteBorder = border; imp.spritePixelsPerUnit = 100;
            imp.textureCompression = big ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static Texture2D SaveTexture(Px px, string path)
        {
            File.WriteAllBytes(path, px.Png());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = true; imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.CompressedHQ; imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ================================================================== panels

        static Vector2[] CutRect(float x0, float y0, float x1, float y1, float big, float small) =>
            P(x0 + small, y0, x1 - big, y0, x1, y0 + big, x1, y1 - small, x1 - small, y1, x0 + big, y1, x0, y1 - big, x0, y0 + small);
        static Vector2[] HexH(float x0, float y0, float x1, float y1, float tip)
        { float ym = (y0 + y1) * 0.5f; return P(x0 + tip, y0, x1 - tip, y0, x1, ym, x1 - tip, y1, x0 + tip, y1, x0, ym); }

        static Sprite PanelSprite(string name, Vector2[] shape, int w, int h, bool frame, Vector4 border)
        {
            var px = new Px(w, h);
            Func<Vector2, float> sdf = p => Poly(p, shape);
            if (frame)
            {
                px.Glow(sdf, 12f, new Color(1f, 1f, 1f, 0.55f));
                px.Stroke(sdf, 3f, Color.white);
            }
            else px.Fill(sdf, p => Color.Lerp(new Color(0.78f, 0.8f, 0.84f), Color.white, p.y / h));
            return Save(px, AtlasDir + "/" + name + ".png", border, false);
        }

        static Sprite TopTeam(string name, Color c, bool left)
        {
            int w = 440, h = 120; var px = new Px(w, h);
            // slanted panel: the outer edge leans away from the centre
            Vector2[] s = left ? P(56, 14, 424, 14, 404, 106, 16, 106) : P(16, 14, 384, 14, 424, 106, 36, 106);
            Func<Vector2, float> sdf = p => Poly(p, s);
            px.Glow(sdf, 14f, new Color(c.r, c.g, c.b, 0.7f));
            px.Fill(sdf, p => Color.Lerp(new Color(c.r * 0.08f, c.g * 0.08f, c.b * 0.12f + 0.04f, 0.92f), new Color(c.r * 0.28f, c.g * 0.28f, c.b * 0.3f + 0.05f, 0.92f), p.y / h));
            px.Stroke(sdf, 3f, c);
            px.Stroke(p => Poly(p, Scale(s, V(220, 60), 0.94f)), 1.2f, new Color(c.r, c.g, c.b, 0.45f));
            // inner sheen line at the top
            px.Fill(p => Seg(p, V(70, 96), V(370, 96), 1.2f), new Color(1f, 1f, 1f, 0.25f));
            return Save(px, AtlasDir + "/" + name + ".png", Vector4.zero, false);
        }

        static Sprite TopCentre()
        {
            int w = 560, h = 140; var px = new Px(w, h);
            var s = P(20, 128, 540, 128, 470, 24, 90, 24);
            Func<Vector2, float> sdf = p => Poly(p, s);
            px.Glow(sdf, 14f, new Color(0.55f, 0.75f, 1f, 0.45f));
            px.Fill(sdf, p => Color.Lerp(HudStyle.Bg, HudStyle.Bg2, p.y / h) * new Color(1, 1, 1, 0.95f));
            px.Stroke(sdf, 3f, new Color(0.78f, 0.86f, 1f));
            px.Stroke(p => Poly(p, Scale(s, V(280, 76), 0.95f)), 1.2f, new Color(0f, 0.75f, 1f, 0.5f));
            px.Fill(p => Seg(p, V(110, 120), V(450, 120), 1.2f), new Color(1f, 1f, 1f, 0.3f));
            return Save(px, AtlasDir + "/top_centre.png", Vector4.zero, false);
        }

        static Sprite TopTimer()
        {
            int w = 300, h = 80; var px = new Px(w, h);
            var s = P(12, 68, 288, 68, 256, 12, 44, 12);
            Func<Vector2, float> sdf = p => Poly(p, s);
            px.Glow(sdf, 10f, new Color(0f, 0.75f, 1f, 0.45f));
            px.Fill(sdf, p => Color.Lerp(new Color(0.03f, 0.05f, 0.09f, 0.95f), HudStyle.Bg2, p.y / h));
            px.Stroke(sdf, 2.5f, new Color(0.85f, 0.92f, 1f));
            return Save(px, AtlasDir + "/top_timer.png", Vector4.zero, false);
        }

        // ================================================================== the wheel

        const int WS = 1024; const float WC = 512f, ROuter = 440f, RInner = 128f, RRing = 500f;

        static void PaintDisc(Px px)
        {
            var c = V(WC, WC);
            Func<Vector2, float> disc = p => Circle(p, c, ROuter);
            px.Fill(disc, p =>
            {
                Vector2 q = p - c; float ang = Mathf.Repeat(Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, 360f);
                int seg = Mathf.Clamp(Mathf.FloorToInt(ang / HudStyle.SegmentAngle), 0, HudStyle.Segments - 1);
                var col = HudStyle.ColorOf(HudStyle.WheelOrder[seg]);
                float r = q.magnitude / ROuter;
                float within = Mathf.Repeat(ang, HudStyle.SegmentAngle) / HudStyle.SegmentAngle;      // sheen across the segment
                float k = Mathf.Lerp(0.38f, 1.0f, Mathf.SmoothStep(0.25f, 0.95f, r)) * (0.88f + 0.14f * Mathf.Sin(within * Mathf.PI));
                if (r > 0.965f) k *= 0.7f;                                                               // darker rim
                return new Color(col.r * k, col.g * k, col.b * k, 1f);
            });
            // separators
            for (int i = 0; i < HudStyle.Segments; i++)
            {
                Vector2 d = Dir(i * HudStyle.SegmentAngle);
                px.Fill(p => Seg(p, c + d * RInner, c + d * ROuter, 1.6f), new Color(1f, 1f, 1f, 0.75f));
                px.Glow(p => Seg(p, c + d * RInner, c + d * ROuter, 1f), 5f, new Color(0.7f, 0.9f, 1f, 0.35f), 1f, null);
            }
            // icons: "up" pointing outwards, upright when their segment is under the pointer
            for (int i = 0; i < HudStyle.Segments; i++)
            {
                float mid = (i + 0.5f) * HudStyle.SegmentAngle;
                DrawIcon(px, Icon(HudStyle.WheelOrder[i]), c + Dir(mid) * 298f, 112f, mid, Color.white, new Color(0.03f, 0.04f, 0.08f, 0.8f), 5f);
            }
            px.Stroke(disc, 2f, new Color(1f, 1f, 1f, 0.6f));
        }

        static void PaintRing(Px px)
        {
            var c = V(WC, WC);
            Func<Vector2, float> band = p => Mathf.Abs((p - c).magnitude - (ROuter + RRing) * 0.5f) - (RRing - ROuter) * 0.5f;
            px.Glow(p => Circle(p, c, RRing), 22f, new Color(0f, 0.75f, 1f, 0.8f));
            px.Fill(band, p =>
            {
                Vector2 q = p - c; float t = Mathf.InverseLerp(ROuter, RRing, q.magnitude), lit = 0.5f + 0.5f * Mathf.Cos(Mathf.Atan2(q.x, q.y) - 0.6f);
                var steel = Color.Lerp(new Color(0.07f, 0.09f, 0.13f), new Color(0.2f, 0.24f, 0.32f), lit * (1f - Mathf.Abs(t - 0.5f) * 1.4f));
                steel.a = 1f; return steel;
            });
            px.Glow(p => Ring(p, c, ROuter + 4f, 1.5f), 10f, new Color(0.3f, 0.85f, 1f, 0.9f));
            px.Fill(p => Ring(p, c, ROuter + 4f, 1.5f), new Color(0.75f, 0.95f, 1f));
            px.Fill(p => Ring(p, c, RRing - 3f, 1.4f), new Color(0.6f, 0.9f, 1f));
            px.Fill(p => Ring(p, c, (ROuter + RRing) * 0.5f, 0.8f), new Color(0f, 0.75f, 1f, 0.35f));
            for (int i = 0; i < HudStyle.Segments; i++)
            {
                Vector2 d = Dir(i * HudStyle.SegmentAngle), at = c + d * ((ROuter + RRing) * 0.5f);
                px.Glow(p => Circle(p, at, 4f), 10f, new Color(0.4f, 0.9f, 1f, 0.9f), 1f, new RectInt((int)at.x - 20, (int)at.y - 20, 40, 40));
                px.Fill(p => Circle(p, at, 4f), Color.white, new RectInt((int)at.x - 8, (int)at.y - 8, 16, 16));
            }
            // accent arcs on the sides (like the reference: blue on the left, warm on the right)
            px.Glow(p => Arc(p, c, RRing + 6f, 2f, 230f, 310f), 10f, new Color(0f, 0.75f, 1f, 0.9f));
            px.Fill(p => Arc(p, c, RRing + 6f, 2f, 230f, 310f), new Color(0.6f, 0.95f, 1f));
            px.Glow(p => Arc(p, c, RRing + 6f, 2f, 60f, 110f), 10f, new Color(1f, 0.6f, 0.2f, 0.8f));
            px.Fill(p => Arc(p, c, RRing + 6f, 2f, 60f, 110f), new Color(1f, 0.85f, 0.5f));
        }

        static void PaintHub(Px px, Vector2 c, float r)
        {
            px.Glow(p => Circle(p, c, r), 16f, new Color(0f, 0.75f, 1f, 0.8f));
            px.Fill(p => Circle(p, c, r), p => Color.Lerp(new Color(0.12f, 0.2f, 0.42f), new Color(0.03f, 0.05f, 0.12f), (p - c).magnitude / r));
            px.Fill(p => Ring(p, c, r - 6f, 3f), new Color(0.5f, 0.85f, 1f));
            px.Fill(p => Ring(p, c, r * 0.8f, 1.2f), new Color(0f, 0.75f, 1f, 0.5f));
            Shape t = LetterT;
            px.Glow(p => Circle(p, c, r * 0.3f), r * 0.5f, new Color(0f, 0.6f, 1f, 0.6f));
            DrawIcon(px, t, c, r * 1.2f, 0f, Color.white, new Color(0.02f, 0.06f, 0.18f, 1f), 4f);
        }

        static Sprite Pointer()
        {
            int w = 160, h = 170; var px = new Px(w, h);
            var tri = P(24, 150, 136, 150, 80, 22);
            Func<Vector2, float> sdf = p => Poly(p, tri);
            px.Glow(sdf, 18f, new Color(1f, 0.75f, 0.2f, 0.9f));
            px.Fill(sdf, p => Color.Lerp(new Color(1f, 0.55f, 0.05f), HudStyle.Gold, p.y / h));
            px.Stroke(sdf, 3f, new Color(1f, 0.95f, 0.7f));
            px.Fill(p => Poly(p, P(52, 140, 108, 140, 80, 70)), new Color(1f, 1f, 1f, 0.35f));
            return Save(px, WheelDir + "/wheel_pointer.png", Vector4.zero, false);
        }

        static Sprite Highlight()
        {
            var px = new Px(WS, WS); var c = V(WC, WC); float h = HudStyle.SegmentAngle * 0.5f;
            var wedge = new List<Vector2> { c + Dir(-h) * RInner };
            for (int i = 0; i <= 16; i++) wedge.Add(c + Dir(-h + i * h * 2f / 16f) * ROuter);
            wedge.Add(c + Dir(h) * RInner);
            var arr = wedge.ToArray(); Array.Reverse(arr);
            Func<Vector2, float> sdf = p => Poly(p, arr);
            px.Glow(sdf, 16f, new Color(1f, 1f, 1f, 0.8f));
            px.Fill(sdf, p => new Color(1f, 1f, 1f, Mathf.Lerp(0.15f, 0.55f, ((p - c).magnitude - RInner) / (ROuter - RInner))));
            px.Stroke(sdf, 4f, Color.white);
            return Save(px, WheelDir + "/wheel_highlight.png", Vector4.zero, true);
        }

        // ================================================================== fonts, sounds, skin

        const string Charset = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~ÁÉÍÓÚÜÑáéíóúüñ¡¿·°º×→←↑↓";

        static TMP_FontAsset FontAsset(string ttf, string name)
        {
            string path = $"{FontDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) { existing.TryAddCharacters(Charset); EditorUtility.SetDirty(existing); return existing; }
            var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/{ttf}");
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = name;
            AssetDatabase.CreateAsset(fa, path);
            fa.material.name = name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa);
            fa.atlasTextures[0].name = name + " Atlas"; AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.TryAddCharacters(Charset);
            EditorUtility.SetDirty(fa);
            return fa;
        }

        static AudioClip Clip(string name)
        {
            string path = $"{AudioDir}/{name}.wav";
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp != null)
            {
                imp.forceToMono = true;
                var s = imp.defaultSampleSettings; s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f; s.preloadAudioData = true;
                imp.defaultSampleSettings = s; imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset") == null) return "run ImportTmp first|";
            Directory.CreateDirectory(AtlasDir); Directory.CreateDirectory(WheelDir); Directory.CreateDirectory(Path.GetDirectoryName(SkinPath));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var skin = AssetDatabase.LoadAssetAtPath<HudSkin>(SkinPath);
            if (skin == null) { skin = ScriptableObject.CreateInstance<HudSkin>(); AssetDatabase.CreateAsset(skin, SkinPath); }

            skin.Title = FontAsset("RussoOne-Regular.ttf", "RussoOne SDF");
            skin.Body = FontAsset("Rajdhani-Bold.ttf", "Rajdhani-Bold SDF");
            skin.BodySemi = FontAsset("Rajdhani-SemiBold.ttf", "Rajdhani-SemiBold SDF");

            // panels (white, tinted at runtime); 10 px transparent margin for the glow, same geometry for fill and frame
            var cut = CutRect(10, 10, 118, 118, 22, 5);
            skin.PanelFill = PanelSprite("panel_fill", cut, 128, 128, false, new Vector4(34, 34, 34, 34));
            skin.PanelFrame = PanelSprite("panel_frame", cut, 128, 128, true, new Vector4(34, 34, 34, 34));
            var hex = HexH(12, 12, 244, 116, 40);
            skin.HexFill = PanelSprite("hex_fill", hex, 256, 128, false, new Vector4(60, 40, 60, 40));
            skin.HexFrame = PanelSprite("hex_frame", hex, 256, 128, true, new Vector4(60, 40, 60, 40));
            var badge = P(64, 118, 112, 91, 112, 37, 64, 10, 16, 37, 16, 91);
            skin.BadgeFill = PanelSprite("badge_fill", badge, 128, 128, false, Vector4.zero);
            skin.BadgeFrame = PanelSprite("badge_frame", badge, 128, 128, true, Vector4.zero);
            skin.TagFill = PanelSprite("tag_fill", P(4, 4, 124, 4, 108, 44, 20, 44), 128, 48, false, new Vector4(24, 4, 24, 4));
            var bar = P(14, 10, 510, 10, 498, 38, 2, 38);
            skin.BarFill = PanelSprite("bar_fill", bar, 512, 48, false, new Vector4(20, 0, 20, 0));
            skin.BarFrame = PanelSprite("bar_frame", P(12, 8, 516, 8, 500, 40, -4, 40), 520, 48, true, new Vector4(24, 0, 24, 0));

            { var px = new Px(128, 128); px.Fill(p => -10f, p => new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - (p - V(64, 64)).magnitude / 64f), 2.2f))); skin.Glow = Save(px, AtlasDir + "/glow.png", Vector4.zero, false); }
            { var px = new Px(256, 256); px.Fill(p => -10f, p => { float d = Mathf.Abs((p - V(128, 128)).magnitude - 110f); return new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - d / 16f), 2f)); }); skin.GlowRing = Save(px, AtlasDir + "/glow_ring.png", Vector4.zero, false); }
            { var px = new Px(64, 64); px.Glow(p => Star(p, V(32, 32), 30f, 4f, 4, 0f), 6f, Color.white); px.Fill(p => Star(p, V(32, 32), 26f, 3f, 4, 0f), Color.white); skin.Spark = Save(px, AtlasDir + "/spark.png", Vector4.zero, false); }
            { var px = new Px(256, 16); px.Fill(p => -10f, p => new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(p.y - 8f) / 8f), 2f) * Mathf.Clamp01(Mathf.Min(p.x, 256 - p.x) / 60f))); skin.LineGlow = Save(px, AtlasDir + "/line_glow.png", new Vector4(64, 0, 64, 0), false); }

            skin.TopBlue = TopTeam("top_blue", HudStyle.Blue, true);
            skin.TopRed = TopTeam("top_red", HudStyle.Red, false);
            skin.TopCentre = TopCentre();
            skin.TopTimer = TopTimer();

            // icons
            for (int i = 0; i < PowerupCatalog.Count; i++) skin.Abilities[i] = IconSprite("ab_" + ((Powerup)i).ToString().ToLowerInvariant(), Icon((Powerup)i));
            skin.IconBomb = IconSprite("ic_bomb", q => Bomb(q, V(0.46f, 0.42f), 0.3f));
            skin.IconHook = IconSprite("ic_hook", Hook);
            skin.IconMine = IconSprite("ic_mine", Mine);
            skin.IconWave = IconSprite("ic_wave", Wave);
            skin.IconGuard = IconSprite("ic_guard", Icon(Powerup.Shield));
            skin.IconMeteor = IconSprite("ic_meteor", Meteor);
            skin.IconQuake = IconSprite("ic_quake", Quake);
            skin.IconWind = IconSprite("ic_wind", Wind);
            skin.IconCrate = IconSprite("ic_crate", Crate);
            skin.IconTower = IconSprite("ic_tower", Tower);
            skin.IconClock = IconSprite("ic_clock", Clock);
            skin.IconWarning = IconSprite("ic_warning", Warning);
            skin.IconHealth = IconSprite("ic_health", Health);
            skin.IconCrown = IconSprite("ic_crown", Crown);
            skin.IconArrow = IconSprite("ic_arrow", Arrow);

            // the wheel: rotating disc, static ring, hub, pointer, winner highlight; and the bridge wheel (one texture)
            { var px = new Px(WS, WS); PaintDisc(px); skin.WheelDisc = Save(px, WheelDir + "/wheel_disc.png", Vector4.zero, true); }
            { var px = new Px(WS, WS); PaintRing(px); skin.WheelRing = Save(px, WheelDir + "/wheel_ring.png", Vector4.zero, true); }
            { var px = new Px(320, 320); PaintHub(px, V(160, 160), 132f); skin.WheelHub = Save(px, WheelDir + "/wheel_hub.png", Vector4.zero, false); }
            skin.WheelPointer = Pointer();
            skin.WheelHighlight = Highlight();
            { var px = new Px(WS, WS); PaintDisc(px); PaintRing(px); PaintHub(px, V(WC, WC), 132f); skin.WheelBridge = SaveTexture(px, WheelDir + "/wheel_bridge.png"); }

            // sounds
            skin.WheelAppear = Clip("hud_wheel_appear"); skin.WheelTick = Clip("hud_wheel_tick"); skin.WheelSlowdown = Clip("hud_wheel_slowdown");
            skin.RewardCommon = Clip("hud_reward_common"); skin.RewardEpic = Clip("hud_reward_epic"); skin.RewardLegendary = Clip("hud_reward_legendary");
            skin.Curse = Clip("hud_curse"); skin.AbilityEnd = Clip("hud_ability_end");
            skin.AlertMeteor = Clip("hud_alert_meteor"); skin.AlertQuake = Clip("hud_alert_quake"); skin.AlertWind = Clip("hud_alert_wind");
            skin.AlertSupplies = Clip("hud_alert_supplies"); skin.CooldownReady = Clip("hud_cooldown_ready");

            // one sprite atlas for the small HUD sprites (panels, icons, top bar)
            string atlasPath = Root + "/HUD.spriteatlas";
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
            if (atlas == null)
            {
                atlas = new SpriteAtlas();
                atlas.SetPackingSettings(new SpriteAtlasPackingSettings { enableRotation = false, enableTightPacking = false, padding = 4 });
                atlas.SetTextureSettings(new SpriteAtlasTextureSettings { generateMipMaps = false, filterMode = FilterMode.Bilinear, sRGB = true, readable = false });
                AssetDatabase.CreateAsset(atlas, atlasPath);
                atlas.Add(new UnityEngine.Object[] { AssetDatabase.LoadAssetAtPath<DefaultAsset>(AtlasDir) });
            }

            EditorUtility.SetDirty(skin);
            AssetDatabase.SaveAssets();
            int missing = 0;
            foreach (var f in typeof(HudSkin).GetFields()) { var v = f.GetValue(skin); if (v == null || (v is UnityEngine.Object o && o == null)) missing++; }
            return $"HUD art built in {sw.Elapsed.TotalSeconds:0.0} s: {AssetDatabase.FindAssets("t:Sprite", new[] { Root }).Length} sprites, fonts {skin.Title?.name}/{skin.Body?.name}/{skin.BodySemi?.name}, missing fields {missing}, packer {EditorSettings.spritePackerMode}|";
        }
    }
}
