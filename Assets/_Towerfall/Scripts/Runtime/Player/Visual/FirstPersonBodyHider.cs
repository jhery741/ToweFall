using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Hides the body of the local character for the first-person camera only. While that camera renders, the body
    /// renderers are drawn as shadow only (or not at all); while any other camera renders (spectators, Scene view,
    /// other players' cameras) they are drawn as usual. Nothing is disabled: GameObjects, Animator, bones, pose E and
    /// its IK keep running, so the bazooka keeps its place and both hands keep holding it even when not drawn. The held
    /// bazooka and the crosshair are separate renderers and are not touched. No mesh is read or cut (build-safe).
    /// Enabled by <see cref="PlayerCameraMode"/> in first person only; disabling it restores the renderers.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FirstPersonBodyHider : MonoBehaviour
    {
        [Tooltip("Body renderers of the local character (the knight's SkinnedMeshRenderer). Never the bazooka.")]
        [SerializeField] Renderer[] body;
        [Tooltip("The camera that must not draw the body (the player's camera).")]
        [SerializeField] Camera firstPersonCamera;
        [Tooltip("Keep the body's shadow in first person (the body itself is never drawn).")]
        [SerializeField] bool castShadowInFirstPerson = true;

        ShadowCastingMode[] original;

        public Camera FirstPersonCamera { get => firstPersonCamera; set => firstPersonCamera = value; }
        public Renderer[] Body => body;

        void OnEnable()
        {
            if (body == null) body = new Renderer[0];
            original = new ShadowCastingMode[body.Length];
            for (int i = 0; i < body.Length; i++) if (body[i] != null) original[i] = body[i].shadowCastingMode;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (original == null) return;
            for (int i = 0; i < body.Length; i++) if (body[i] != null) { body[i].shadowCastingMode = original[i]; body[i].forceRenderingOff = false; }
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            bool fp = firstPersonCamera != null && cam == firstPersonCamera;
            for (int i = 0; i < body.Length; i++)
            {
                var r = body[i]; if (r == null) continue;
                if (!fp) { r.shadowCastingMode = original[i]; r.forceRenderingOff = false; }
                else if (castShadowInFirstPerson && original[i] != ShadowCastingMode.Off) { r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; r.forceRenderingOff = false; }
                else r.forceRenderingOff = true;
            }
        }
    }
}
