using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Small crosshair at the exact centre of the camera the bazooka aims with (Bazooka.cs uses its viewport centre).
    /// Built at run time as a Screen Space - Camera canvas on that camera, so it stays centred in first and third
    /// person (the same camera is moved), whatever the movement, yaw, pitch or animation. No raycaster and
    /// raycastTarget off: it never takes input. It does not shoot, it only draws.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCrosshair : MonoBehaviour
    {
        [Tooltip("The camera the bazooka aims with (the player's camera).")]
        [SerializeField] Camera aimCamera;
        [Tooltip("Pixels at 1080 p: arm length, thickness, gap from the centre, centre dot.")]
        [SerializeField] float armLength = 9f, thickness = 2f, gap = 5f, dot = 3f;
        [SerializeField] Color color = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] Color outline = new Color(0f, 0f, 0f, 0.8f);

        Canvas canvas;
        public Canvas Canvas => canvas;
        public RectTransform Center { get; private set; }
        public Camera AimCamera => aimCamera;

        void Awake()
        {
            if (aimCamera == null) { Debug.LogWarning("[Towerfall] PlayerCrosshair has no aim camera.", this); enabled = false; return; }
            int ui = LayerMask.NameToLayer("UI");
            var go = new GameObject("Crosshair Canvas (runtime)") { layer = ui };
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = aimCamera;
            canvas.planeDistance = aimCamera.nearClipPlane + 0.01f;
            canvas.sortingOrder = 100;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            Center = new GameObject("Center", typeof(RectTransform)).GetComponent<RectTransform>();
            Center.gameObject.layer = ui;
            Center.SetParent(go.transform, false);
            Center.anchorMin = Center.anchorMax = Center.pivot = new Vector2(0.5f, 0.5f);
            Center.anchoredPosition = Vector2.zero; Center.sizeDelta = Vector2.zero;
            float o = gap + armLength * 0.5f;
            Bar("Dot", Vector2.zero, new Vector2(dot, dot));
            Bar("Up", new Vector2(0f, o), new Vector2(thickness, armLength));
            Bar("Down", new Vector2(0f, -o), new Vector2(thickness, armLength));
            Bar("Left", new Vector2(-o, 0f), new Vector2(armLength, thickness));
            Bar("Right", new Vector2(o, 0f), new Vector2(armLength, thickness));
        }

        void Bar(string name, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.gameObject.layer = Center.gameObject.layer;
            rt.SetParent(Center, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>(); img.color = color; img.raycastTarget = false;
            var ol = rt.gameObject.AddComponent<Outline>(); ol.effectColor = outline; ol.effectDistance = new Vector2(1f, -1f);
        }

        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
    }
}
