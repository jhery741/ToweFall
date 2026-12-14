using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.NetGame
{
    /// <summary>Small factory for the redesigned HUD (2026-12-12): rects, images and TextMeshPro texts that never take input.</summary>
    public static class HudUi
    {
        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;   // UI
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        public static Image Img(Transform parent, string name, Sprite sprite, Color color, Vector2 pos, Vector2 size, Vector2? anchor = null, bool sliced = false)
        {
            var r = Rect(parent, name, anchor ?? new Vector2(0.5f, 0.5f), pos, size);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = false;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            if (sliced) img.pixelsPerUnitMultiplier = 1f;
            return img;
        }

        public static Image Stretch(Image img)
        {
            var r = img.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            return img;
        }

        public static TextMeshProUGUI Txt(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align, Vector2 pos, Vector2 box, string text = "")
        {
            var r = Rect(parent, name, new Vector2(0.5f, 0.5f), pos, box);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.fontSize = size; t.color = color; t.alignment = align; t.text = text;
            t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            return t;
        }

        /// <summary>A shared material of <paramref name="font"/> with a soft dark underlay (readable on any background).</summary>
        public static Material Shadowed(TMP_FontAsset font, Color shadow, float softness = 0.5f, float offset = -0.8f)
        {
            var m = new Material(font.material) { name = font.name + " (HUD shadow)" };
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", shadow);
            m.SetFloat("_UnderlayOffsetX", 0f); m.SetFloat("_UnderlayOffsetY", offset); m.SetFloat("_UnderlayDilate", 0.2f); m.SetFloat("_UnderlaySoftness", softness);
            return m;
        }

        public static Color A(Color c, float a) => new(c.r, c.g, c.b, a);
        public static float EaseOutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; t = Mathf.Clamp01(t); return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f); }
        public static float EaseOut(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }
        public static string Clock(float s) { int x = Mathf.Max(0, Mathf.CeilToInt(s)); return $"{x / 60:00}:{x % 60:00}"; }
    }
}
