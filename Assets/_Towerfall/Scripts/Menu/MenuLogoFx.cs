using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// The TOWERFALL logo (2026-12-13): enters with a punch (scale and fade) the first time the menu opens, then floats
    /// gently; its glow breathes and a light line sweeps under it every few seconds. Looks only.
    /// </summary>
    public sealed class MenuLogoFx : MonoBehaviour
    {
        [SerializeField] RectTransform logo;
        [SerializeField] CanvasGroup group;
        [SerializeField] Graphic glow;
        [SerializeField] RectTransform sweep;        // light line moved along the underline
        [SerializeField] float floatAmplitude = 5f, floatPeriod = 6f, sweepEvery = 5f;

        Vector2 basePos; float t, glowBase = 1f; bool introDone;

        void Awake()
        {
            if (logo != null) basePos = logo.anchoredPosition;
            if (glow != null) glowBase = glow.color.a;
        }

        void OnEnable() { if (!introDone) t = 0f; }

        void Update()
        {
            if (MenuIntro.Playing) { t = 0f; if (group != null) group.alpha = 0f; return; }   // the logo enters after the studio intro
            t += Time.unscaledDeltaTime;
            float intro = Mathf.Clamp01(t / 0.7f);
            if (intro >= 1f) introDone = true;
            float back = introDone ? 1f : EaseOutBack(intro);
            if (logo != null)
            {
                float s = Mathf.LerpUnclamped(1.25f, 1f, back);
                logo.localScale = new Vector3(s, s, 1f);
                logo.anchoredPosition = basePos + Vector2.up * (Mathf.Sin(t * Mathf.PI * 2f / floatPeriod) * floatAmplitude);
            }
            if (group != null) group.alpha = Mathf.Clamp01(intro * 1.6f);
            if (glow != null) { var c = glow.color; c.a = glowBase * (0.65f + 0.35f * Mathf.Sin(t * 1.3f)) * Mathf.Clamp01(intro); glow.color = c; }
            if (sweep != null)
            {
                var parent = (RectTransform)sweep.parent;
                float cycle = (t % sweepEvery) / 1.1f;          // the first 1.1 s of each cycle
                bool on = cycle < 1f && introDone;
                if (sweep.gameObject.activeSelf != on) sweep.gameObject.SetActive(on);
                if (on) sweep.anchoredPosition = new Vector2(Mathf.Lerp(-parent.rect.width * 0.5f, parent.rect.width * 0.5f, cycle), sweep.anchoredPosition.y);
            }
        }

        static float EaseOutBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f); }
    }
}
