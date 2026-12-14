using UnityEngine;

namespace Towerfall.Menu
{
    /// <summary>
    /// Entrance of a menu panel (2026-12-13): each time it is shown it fades in from a small offset / scale, and its
    /// items (buttons, cards, rows) follow one after the other. Unscaled time, about a quarter of a second in all; the
    /// panel is fully usable from the first frame (only looks change).
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class MenuPanelFx : MonoBehaviour
    {
        [SerializeField] Vector2 fromOffset = new(-40f, 0f);
        [SerializeField] float fromScale = 1f;
        [SerializeField] float duration = 0.25f;
        [SerializeField] RectTransform[] items = new RectTransform[0];
        [SerializeField] Vector2 itemOffset = new(-36f, 0f);
        [SerializeField] float itemDelay = 0.05f;
        [SerializeField] bool sound;                 // the soft whoosh of large panels

        CanvasGroup group; RectTransform rt; Vector2 basePos; Vector2[] itemBase; CanvasGroup[] itemGroups; float t; bool ready;
        static int frame = -1;

        public bool Animating => t < Total;
        float Total => duration + itemDelay * items.Length + 0.2f;

        void Awake()
        {
            group = GetComponent<CanvasGroup>(); rt = (RectTransform)transform;
            basePos = rt.anchoredPosition;
            itemBase = new Vector2[items.Length]; itemGroups = new CanvasGroup[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                itemBase[i] = items[i].anchoredPosition;
                // (never '??' with Unity objects: a missing component is not C# null)
                itemGroups[i] = items[i].TryGetComponent(out CanvasGroup g) ? g : items[i].gameObject.AddComponent<CanvasGroup>();
            }
            ready = true;
        }

        void OnEnable()
        {
            if (!ready) return;
            t = 0f;
            Apply();
            // one whoosh per frame at most (two panels swapping never stack two sounds), never on the very first frame
            if (sound && Time.frameCount > 2 && frame != Time.frameCount) { frame = Time.frameCount; MenuSfx.Play(MenuSfx.Kind.Panel, 0.8f); }
        }

        void OnDisable()
        {
            if (!ready) return;
            t = Total; Apply();
        }

        void Update()
        {
            if (t >= Total) return;
            t += Time.unscaledDeltaTime;
            Apply();
        }

        void Apply()
        {
            float k = Ease(t / duration);
            group.alpha = k;
            rt.anchoredPosition = basePos + fromOffset * (1f - k);
            float s = Mathf.LerpUnclamped(fromScale, 1f, k);
            rt.localScale = new Vector3(s, s, 1f);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                float ki = Ease((t - 0.06f - itemDelay * i) / duration);
                items[i].anchoredPosition = itemBase[i] + itemOffset * (1f - ki);
                itemGroups[i].alpha = ki;
            }
        }

        static float Ease(float x) { x = Mathf.Clamp01(x); return 1f - (1f - x) * (1f - x) * (1f - x); }
    }
}
