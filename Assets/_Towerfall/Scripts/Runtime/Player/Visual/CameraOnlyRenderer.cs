using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Draws the renderers of this object (and its children) only for one camera, e.g. the provisional first-person
    /// Bazooka_Model, which belongs to the player's camera and must not float next to the helmet when the character
    /// is seen from any other camera. It is not a camera switch: it only hides the renderers while other cameras
    /// render (URP beginCameraRendering), and restores them when disabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CameraOnlyRenderer : MonoBehaviour
    {
        [Tooltip("The only camera that draws these renderers (the player's first-person camera).")]
        [SerializeField] Camera visibleTo;

        Renderer[] renderers;

        public Camera VisibleTo => visibleTo;

        void OnEnable()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (renderers != null) foreach (var r in renderers) if (r != null) r.forceRenderingOff = false;
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            bool show = visibleTo != null && cam == visibleTo;
            foreach (var r in renderers) if (r != null) r.forceRenderingOff = !show;
        }
    }
}
