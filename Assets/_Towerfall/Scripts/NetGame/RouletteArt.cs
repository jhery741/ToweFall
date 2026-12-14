using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Picture of the ability roulette, drawn by code once (no image files), shared by the wheel on the bridge and the
    /// HUD: one coloured section per PowerupCatalog entry (its size = its probability, see RouletteRules.Section), white
    /// separators, the power-up icon (PowerupIcons) in each section, a gold rim and hub, transparent outside the circle.
    /// Angles clockwise from the top, as RouletteRules: turned by R degrees clockwise, the section under the top pointer
    /// is RouletteRules.UnderPointer(R).
    /// </summary>
    public static class RouletteArt
    {
        public const int Size = 512;
        static Texture2D wheel;

        public static Color SectionColor(Powerup p, int index)
        {
            Color c = Color.Lerp(PowerupIcons.Tint(p), Color.black, 0.45f);
            return index % 2 == 0 ? c : Color.Lerp(c, Color.white, 0.08f);
        }

        public static Texture2D Wheel
        {
            get
            {
                if (wheel != null) return wheel;
                var px = new Color32[Size * Size];
                float c = (Size - 1) * 0.5f, R = Size * 0.5f - 2f;
                Color rim = new(0.96f, 0.78f, 0.35f), hub = new(0.35f, 0.25f, 0.12f), sep = new(1f, 0.96f, 0.86f);
                var starts = new float[PowerupCatalog.Count];
                for (int i = 0; i < PowerupCatalog.Count; i++) RouletteRules.Section((Powerup)i, out starts[i], out _);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = x - c, dy = y - c, d = Mathf.Sqrt(dx * dx + dy * dy), r = d / R;
                        Color col;
                        if (r > 1f) col = new Color(0f, 0f, 0f, 0f);
                        else if (r > 0.93f) col = Color.Lerp(rim, rim * 0.7f, (r - 0.93f) / 0.07f);
                        else if (r < 0.15f) col = r > 0.12f ? rim : hub;
                        else
                        {
                            float a = Mathf.Repeat(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg, 360f);
                            var p = RouletteRules.UnderPointer(-a);                 // section at angle a
                            col = SectionColor(p, (int)p);
                            foreach (float s in starts)                             // 3 px separators
                            {
                                float da = Mathf.Abs(Mathf.DeltaAngle(a, s)) * Mathf.Deg2Rad * d;
                                if (da < 2.5f) { col = sep; break; }
                            }
                            col.a = 1f;
                        }
                        // soft edge on the outer circle
                        if (r > 1f - 1.5f / R && r <= 1f) col.a = Mathf.Clamp01((1f - r) * R / 1.5f);
                        px[y * Size + x] = col;
                    }
                // icons, upright, at 62 % of the radius in the middle of each section
                for (int i = 0; i < PowerupCatalog.Count; i++)
                {
                    var p = (Powerup)i;
                    RouletteRules.Section(p, out float s, out float w);
                    if (w <= 0f) continue;                                   // removed ability (Super salto, 2026-12-12): no icon
                    float mid = (s + w * 0.5f) * Mathf.Deg2Rad;
                    int iconSize = Mathf.RoundToInt(Mathf.Clamp(w / 72f, 0.62f, 1f) * Size * 0.2f);
                    int cx = Mathf.RoundToInt(c + Mathf.Sin(mid) * R * 0.62f), cy = Mathf.RoundToInt(c + Mathf.Cos(mid) * R * 0.62f);
                    Blit(px, PowerupIcons.Get(p), cx, cy, iconSize);
                }
                wheel = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "RouletteWheel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
                wheel.SetPixels32(px);
                wheel.Apply(true, true);
                return wheel;
            }
        }

        /// <summary>Alpha-blends <paramref name="icon"/> (white shapes, dark outline) centred at (cx, cy), size x size.</summary>
        static void Blit(Color32[] px, Texture2D icon, int cx, int cy, int size)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int tx = cx - size / 2 + x, ty = cy - size / 2 + y;
                    if (tx < 0 || ty < 0 || tx >= Size || ty >= Size) continue;
                    Color s = icon.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size);
                    if (s.a <= 0.003f) continue;
                    Color d = px[ty * Size + tx];
                    px[ty * Size + tx] = new Color(Mathf.Lerp(d.r, s.r, s.a), Mathf.Lerp(d.g, s.g, s.a), Mathf.Lerp(d.b, s.b, s.a), Mathf.Max(d.a, s.a));
                }
        }
    }
}
