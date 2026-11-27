using UnityEngine;
using UnityEngine.UI;

// TEST ONLY (CharacterFit_PlayerTest). Small crosshair at the exact centre of the player's camera, the camera that
// Bazooka.cs uses to aim (ViewportPointToRay(0.5, 0.5)). Built at run time only, so nothing exists in edit mode.
// Canvas in Screen Space - Camera mode on that camera: drawn only by it, always at its centre, regardless of the
// player's movement, yaw, pitch or animations (it is not attached to the bazooka or to the character).
// No GraphicRaycaster and raycastTarget off: it never takes input and never touches the shooting logic.
public class CrosshairTest : MonoBehaviour
{
    [Tooltip("The camera Bazooka.cs aims with (PlayerCamera).")]
    public Camera aimCamera;
    [Tooltip("Size in pixels at 1080 p: arm length, arm thickness, gap from the centre, centre dot.")]
    public float armLength = 9f, thickness = 2f, gap = 5f, dot = 3f;
    public Color color = new Color(1f, 1f, 1f, 0.95f);
    public Color outline = new Color(0f, 0f, 0f, 0.8f);

    Canvas canvas;
    public Canvas Canvas => canvas;
    public RectTransform Center { get; private set; }

    void Awake()
    {
        if (aimCamera == null) { Debug.LogWarning("[CrosshairTest] No aim camera assigned.", this); enabled = false; return; }
        var go = new GameObject("Crosshair Canvas (runtime)") { layer = LayerMask.NameToLayer("UI") };
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = aimCamera;
        canvas.planeDistance = aimCamera.nearClipPlane + 0.01f;   // in front of everything the camera can see
        canvas.sortingOrder = 100;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;                           // scale with the height: same size on any aspect ratio

        var center = new GameObject("Center", typeof(RectTransform)).GetComponent<RectTransform>();
        center.SetParent(go.transform, false);
        center.anchorMin = center.anchorMax = new Vector2(0.5f, 0.5f); center.pivot = new Vector2(0.5f, 0.5f);
        center.anchoredPosition = Vector2.zero; center.sizeDelta = Vector2.zero;
        Center = center;

        Bar("Dot", Vector2.zero, new Vector2(dot, dot));
        float o = gap + armLength * 0.5f;
        Bar("Up", new Vector2(0f, o), new Vector2(thickness, armLength));
        Bar("Down", new Vector2(0f, -o), new Vector2(thickness, armLength));
        Bar("Left", new Vector2(-o, 0f), new Vector2(armLength, thickness));
        Bar("Right", new Vector2(o, 0f), new Vector2(armLength, thickness));
    }

    void Bar(string name, Vector2 pos, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(Center, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color; img.raycastTarget = false;
        var ol = rt.gameObject.AddComponent<Outline>();
        ol.effectColor = outline; ol.effectDistance = new Vector2(1f, -1f);
        rt.gameObject.layer = LayerMask.NameToLayer("UI");
    }
}
