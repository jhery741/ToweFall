using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// Feedback of a menu button (2026-12-13 arcade redesign): on hover / keyboard selection it grows a little, slides
    /// sideways, its accent stripe widens, its glow fades in and a light shine sweeps across it once; on press it squashes
    /// (punch). Sounds: a soft tick on hover, and on click the confirm / back / big start sound of its <see cref="kind"/>.
    /// Only looks and sounds: the button's own onClick does the work.
    /// </summary>
    public sealed class MenuButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler,
                                       IPointerDownHandler, IPointerUpHandler
    {
        public enum Kind { Confirm, Back, Play, Silent }

        [SerializeField] CanvasGroup glow;
        [SerializeField] RectTransform shine;        // optional: a light bar swept across on hover (clipped by a RectMask2D)
        [SerializeField] RectTransform accent;       // optional: the stripe on the left edge, wider on hover
        [SerializeField] RectTransform content;      // optional: icon + label, slid sideways on hover
        [SerializeField] Graphic label;              // optional: brighter on hover
        [SerializeField] Kind kind = Kind.Confirm;
        [SerializeField] float hoverScale = 1.04f;
        [SerializeField] float slide = 10f;
        [SerializeField] float speed = 14f;

        bool hovered, selected, pressed; float shineT = 1f, punch; Vector2 contentBase, accentBase; Color labelBase; bool based;
        Button button;

        public Kind SoundKind => kind;
        public bool Highlighted => hovered || selected;

        void Awake()
        {
            button = GetComponent<Button>();
            if (button != null) button.onClick.AddListener(Clicked);
            Base();
        }

        void Base()
        {
            if (based) return;
            based = true;
            if (content != null) contentBase = content.anchoredPosition;
            if (accent != null) accentBase = accent.sizeDelta;
            if (label != null) labelBase = label.color;
        }

        void Clicked()
        {
            punch = 1f;
            MenuSfx.Play(kind switch { Kind.Back => MenuSfx.Kind.Back, Kind.Play => MenuSfx.Kind.Play, Kind.Silent => MenuSfx.Kind.Row, _ => MenuSfx.Kind.Confirm },
                         kind == Kind.Silent ? 0f : 1f);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            hovered = true; shineT = 0f;
            if (button == null || button.interactable) MenuSfx.Play(MenuSfx.Kind.Hover);
        }
        public void OnPointerExit(PointerEventData e) { hovered = false; pressed = false; }
        public void OnSelect(BaseEventData e) { if (!selected) shineT = 0f; selected = true; }
        public void OnDeselect(BaseEventData e) => selected = false;
        public void OnPointerDown(PointerEventData e) => pressed = true;
        public void OnPointerUp(PointerEventData e) => pressed = false;

        void OnDisable()
        {
            hovered = selected = pressed = false; punch = 0f; shineT = 1f;
            transform.localScale = Vector3.one;
            if (glow != null) glow.alpha = 0f;
            Base();
            if (content != null) content.anchoredPosition = contentBase;
            if (accent != null) accent.sizeDelta = accentBase;
            if (label != null) label.color = labelBase;
            if (shine != null) shine.gameObject.SetActive(false);
        }

        void Update()
        {
            bool on = (hovered || selected) && (button == null || button.interactable);
            float dt = Time.unscaledDeltaTime, k = 1f - Mathf.Exp(-speed * dt);
            punch = Mathf.Max(0f, punch - dt * 5f);
            float target = (on ? hoverScale : 1f) * (pressed ? 0.95f : 1f) * (1f - 0.06f * Mathf.Sin(punch * Mathf.PI));
            transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one * target, k * 1.4f);
            if (glow != null) glow.alpha = Mathf.Lerp(glow.alpha, on ? 1f : 0f, k);
            if (content != null) content.anchoredPosition = Vector2.Lerp(content.anchoredPosition, contentBase + Vector2.right * (on ? slide : 0f), k);
            if (accent != null) accent.sizeDelta = Vector2.Lerp(accent.sizeDelta, accentBase + Vector2.right * (on ? accentBase.x * 1.6f : 0f), k);
            if (label != null) label.color = Color.Lerp(label.color, on ? Color.white : labelBase, k);
            if (shine != null)
            {
                bool sweeping = shineT < 1f;
                if (shine.gameObject.activeSelf != sweeping) shine.gameObject.SetActive(sweeping);
                if (sweeping)
                {
                    shineT = Mathf.Min(1f, shineT + dt * 2.2f);
                    var parent = (RectTransform)shine.parent;
                    float w = parent.rect.width + shine.rect.width * 2f;
                    shine.anchoredPosition = new Vector2(-parent.rect.width * 0.5f - shine.rect.width + w * shineT, 0f);
                }
            }
        }
    }
}
