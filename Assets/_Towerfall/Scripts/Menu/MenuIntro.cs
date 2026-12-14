using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Menu
{
    /// <summary>
    /// HOT STUDIOS intro (2026-12-13): the first time the main menu opens in a run, the studio's flame and name fade in on
    /// black, hold, and fade out to the menu (about 2.6 s). Any key or click skips it. Returning from a match never shows
    /// it again. Looks only: the menu underneath is already working.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class MenuIntro : MonoBehaviour
    {
        [SerializeField] CanvasGroup content;     // flame and texts (fade in), the whole overlay fades out
        [SerializeField] RectTransform flame;
        public const float Length = 2.6f;

        public static bool Shown { get; private set; }
        public static bool Playing { get; private set; }
        CanvasGroup group; float t;

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            if (Shown) { gameObject.SetActive(false); return; }
            Shown = true; Playing = true; t = 0f;
            group.alpha = 1f; group.blocksRaycasts = true;
            if (content != null) content.alpha = 0f;
        }

        void Update()
        {
            // at most 1/20 s per frame: the first frames of the game can take seconds (start-up) and would skip the intro unseen
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var kb = Keyboard.current; var mouse = Mouse.current;
            bool skip = t > 0.3f && ((kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame));
            if (skip && t < Length - 0.5f) t = Length - 0.5f;
            if (content != null) content.alpha = Mathf.Clamp01(t / 0.45f);
            if (flame != null) { float s = 1f + 0.06f * Mathf.Sin(t * 9f) * Mathf.Exp(-t * 0.8f); flame.localScale = new Vector3(s, s, 1f); }
            group.alpha = 1f - Mathf.Clamp01((t - (Length - 0.5f)) / 0.5f);
            if (t >= Length) Finish();
        }

        void Finish() { Playing = false; gameObject.SetActive(false); }
        void OnDisable() => Playing = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Shown = false; Playing = false; }
    }
}
