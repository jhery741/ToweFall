using System;
using System.Collections.Generic;
using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Vector icons of the power-ups, drawn by code (no image files): each icon is a set of shapes (circles, rounded
    /// segments, polygons) described in a 0..1 square and rasterised once with anti-aliasing (signed distance) into a
    /// 96 x 96 texture, white shapes with a dark outline on a transparent background, tinted by the HUD.
    ///   fast bazooka: rocket with fins and a trail; fast bombs: round bomb with a fuse and a spark; shield: heater shield
    ///   with a cross band; speed: double chevron; bigger blast: eight-point burst; heal: cross.
    /// </summary>
    public static class PowerupIcons
    {
        const int Size = 96;
        static readonly Dictionary<Powerup, Texture2D> cache = new();

        public static Color Tint(Powerup p) => p switch
        {
            Powerup.FastBazooka => new Color(1f, 0.62f, 0.25f),
            Powerup.FastBombs => new Color(1f, 0.42f, 0.32f),
            Powerup.Shield => new Color(0.45f, 0.75f, 1f),
            Powerup.Speed => new Color(0.5f, 1f, 0.55f),
            Powerup.BigBlast => new Color(1f, 0.85f, 0.3f),
            Powerup.SuperJump => new Color(0.75f, 0.55f, 1f),
            Powerup.Heal => new Color(1f, 0.4f, 0.55f),
            Powerup.MegaBomb => new Color(1f, 0.2f, 0.1f),
            Powerup.SwordUltimate => new Color(1f, 0.95f, 0.55f),
            Powerup.BazookaBombs => new Color(0.95f, 0.5f, 0.1f),
            Powerup.BombTrail => new Color(0.8f, 0.3f, 0.2f),
            Powerup.InfiniteMines => new Color(0.35f, 0.9f, 0.85f),
            Powerup.Drunk => new Color(0.6f, 0.85f, 0.25f),
            Powerup.Inverted => new Color(0.65f, 0.6f, 0.65f),
            Powerup.MegaJump => new Color(0.95f, 0.45f, 1f),
            _ => Color.white,
        };

        public static Texture2D Get(Powerup p)
        {
            if (cache.TryGetValue(p, out var t) && t != null) return t;
            t = Rasterize(Shapes(p));
            t.name = "PowerupIcon_" + p;
            cache[p] = t;
            return t;
        }

        // ------------------------------------------------------------------ shapes (signed distance, < 0 = inside)

        delegate float Sdf(Vector2 q);

        static Sdf Circle(float x, float y, float r) => q => (q - new Vector2(x, y)).magnitude - r;

        static Sdf Segment(float ax, float ay, float bx, float by, float r) => q =>
        {
            Vector2 a = new(ax, ay), b = new(bx, by), pa = q - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        };

        static Sdf Polygon(params float[] xy)
        {
            var v = new Vector2[xy.Length / 2];
            for (int i = 0; i < v.Length; i++) v[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return q =>
            {
                float d = (q - v[0]).sqrMagnitude, s = 1f;
                for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
                {
                    Vector2 e = v[j] - v[i], w = q - v[i];
                    Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                    d = Mathf.Min(d, b.sqrMagnitude);
                    bool c1 = q.y >= v[i].y, c2 = q.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                    if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
                }
                return s * Mathf.Sqrt(d);
            };
        }

        static Sdf Star(float cx, float cy, float rOut, float rIn, int points)
        {
            var xy = new float[points * 4];
            for (int i = 0; i < points * 2; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / points, r = i % 2 == 0 ? rOut : rIn;
                xy[2 * i] = cx + Mathf.Cos(a) * r; xy[2 * i + 1] = cy + Mathf.Sin(a) * r;
            }
            return Polygon(xy);
        }

        static Sdf Union(params Sdf[] parts) => q => { float d = float.MaxValue; foreach (var p in parts) d = Mathf.Min(d, p(q)); return d; };
        static Sdf Subtract(Sdf a, Sdf b) => q => Mathf.Max(a(q), -b(q));

        static Sdf Shapes(Powerup p) => p switch
        {
            // rocket pointing up-right: body, nose, two fins, two trail dashes
            Powerup.FastBazooka => Union(
                Segment(0.36f, 0.36f, 0.66f, 0.66f, 0.085f),
                Polygon(0.62f, 0.74f, 0.83f, 0.83f, 0.74f, 0.62f),
                Polygon(0.30f, 0.42f, 0.20f, 0.42f, 0.36f, 0.30f), Polygon(0.42f, 0.30f, 0.42f, 0.20f, 0.30f, 0.36f),
                Segment(0.12f, 0.24f, 0.22f, 0.34f, 0.025f), Segment(0.24f, 0.12f, 0.34f, 0.22f, 0.025f)),
            // bomb: body, cap, curved fuse (two segments) and a spark
            Powerup.FastBombs => Union(
                Circle(0.44f, 0.40f, 0.27f),
                Segment(0.56f, 0.62f, 0.64f, 0.70f, 0.06f),
                Segment(0.66f, 0.72f, 0.72f, 0.82f, 0.02f), Segment(0.72f, 0.82f, 0.80f, 0.85f, 0.02f),
                Star(0.84f, 0.86f, 0.09f, 0.035f, 5)),
            // heater shield with a hollow cross band
            Powerup.Shield => Subtract(
                Polygon(0.20f, 0.84f, 0.80f, 0.84f, 0.80f, 0.50f, 0.50f, 0.12f, 0.20f, 0.50f),
                Union(Segment(0.50f, 0.22f, 0.50f, 0.76f, 0.035f), Segment(0.28f, 0.58f, 0.72f, 0.58f, 0.035f))),
            // double chevron pointing right
            Powerup.Speed => Union(
                Segment(0.18f, 0.76f, 0.44f, 0.50f, 0.07f), Segment(0.44f, 0.50f, 0.18f, 0.24f, 0.07f),
                Segment(0.48f, 0.76f, 0.74f, 0.50f, 0.07f), Segment(0.74f, 0.50f, 0.48f, 0.24f, 0.07f)),
            // eight-point burst with a hollow core
            Powerup.BigBlast => Subtract(Star(0.5f, 0.5f, 0.42f, 0.2f, 8), Circle(0.5f, 0.5f, 0.09f)),
            // cross
            Powerup.SuperJump => Union(Polygon(0.5f, 0.9f, 0.2f, 0.55f, 0.8f, 0.55f), Segment(0.5f, 0.55f, 0.5f, 0.2f, 0.1f), Segment(0.25f, 0.12f, 0.75f, 0.12f, 0.06f)),
            Powerup.Heal => Union(Segment(0.5f, 0.2f, 0.5f, 0.8f, 0.11f), Segment(0.2f, 0.5f, 0.8f, 0.5f, 0.11f)),
            // 2026-12-12: the new roulette abilities (simple readable shapes)
            Powerup.MegaBomb => Union(Circle(0.45f, 0.42f, 0.3f), Segment(0.62f, 0.66f, 0.78f, 0.84f, 0.06f), Star(0.82f, 0.86f, 0.12f, 0.05f, 6)),
            Powerup.SwordUltimate => Union(Segment(0.5f, 0.88f, 0.5f, 0.3f, 0.07f), Segment(0.3f, 0.3f, 0.7f, 0.3f, 0.06f), Segment(0.5f, 0.3f, 0.5f, 0.12f, 0.05f), Subtract(Circle(0.5f, 0.5f, 0.46f), Circle(0.5f, 0.5f, 0.4f))),
            Powerup.BazookaBombs => Union(Segment(0.12f, 0.35f, 0.55f, 0.35f, 0.1f), Circle(0.75f, 0.62f, 0.17f)),
            Powerup.BombTrail => Union(Circle(0.2f, 0.3f, 0.1f), Circle(0.45f, 0.45f, 0.12f), Circle(0.74f, 0.62f, 0.15f)),
            Powerup.InfiniteMines => Union(Subtract(Circle(0.33f, 0.5f, 0.2f), Circle(0.33f, 0.5f, 0.1f)), Subtract(Circle(0.67f, 0.5f, 0.2f), Circle(0.67f, 0.5f, 0.1f))),
            Powerup.Drunk => Union(Subtract(Circle(0.5f, 0.5f, 0.42f), Circle(0.5f, 0.5f, 0.32f)), Subtract(Circle(0.5f, 0.5f, 0.24f), Circle(0.5f, 0.5f, 0.15f)), Circle(0.5f, 0.5f, 0.06f)),
            Powerup.Inverted => Union(Segment(0.2f, 0.35f, 0.8f, 0.35f, 0.07f), Polygon(0.8f, 0.2f, 0.95f, 0.35f, 0.8f, 0.5f), Segment(0.2f, 0.65f, 0.8f, 0.65f, 0.07f), Polygon(0.2f, 0.5f, 0.05f, 0.65f, 0.2f, 0.8f)),
            Powerup.MegaJump => Union(Polygon(0.5f, 0.95f, 0.22f, 0.66f, 0.78f, 0.66f), Polygon(0.5f, 0.68f, 0.22f, 0.4f, 0.78f, 0.4f), Segment(0.5f, 0.42f, 0.5f, 0.16f, 0.09f), Segment(0.25f, 0.08f, 0.75f, 0.08f, 0.05f)),
            _ => Circle(0.5f, 0.5f, 0.3f),
        };

        static Texture2D Rasterize(Sdf shape)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var px = new Color32[Size * Size];
            float aa = 1.2f / Size, outline = 3.5f / Size;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var q = new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size);
                float d = shape(q);
                float fill = Mathf.Clamp01(0.5f - d / aa);                       // white body
                float edge = Mathf.Clamp01(0.5f - (d - outline) / aa);           // dark outline around it
                float a = Mathf.Max(fill, edge * 0.85f);
                float lum = a > 0f ? Mathf.Lerp(0.08f, 1f, fill / Mathf.Max(a, 1e-4f)) : 0f;
                byte l = (byte)(lum * 255f);
                px[y * Size + x] = new Color32(l, l, l, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Tests: fraction of opaque pixels of an icon (a real, non-empty shape).</summary>
        public static float Coverage(Powerup p)
        {
            var t = Get(p); int n = 0;
            foreach (var c in t.GetPixels32()) if (c.a > 128) n++;
            return n / (float)(Size * Size);
        }
    }
}
