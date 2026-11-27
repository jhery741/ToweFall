using UnityEngine;
using UnityEngine.Rendering;

// TEST ONLY (CharacterFit_PlayerTest). Hides the whole body of the local knight for the first-person camera only.
// While PlayerCamera renders, every body renderer is drawn as shadow only (or not at all, see castShadowInFirstPerson);
// while any other camera renders (spectators, Scene view, other players' cameras) the body is drawn as usual.
// Nothing is disabled: GameObjects, Animator, bones, pose E and its IK keep running, so the bazooka keeps its
// position and both hands keep holding it even though they are not drawn. The bazooka (another renderer) and the
// crosshair (UI) are not touched. No mesh is read or cut, so it works the same in a build.
public class FirstPersonBodyHider : MonoBehaviour
{
    [Tooltip("Body renderers of the local knight (the SkinnedMeshRenderer of the Tripo model). The bazooka is NOT listed.")]
    public Renderer[] body;
    [Tooltip("The camera that must not draw the body (PlayerCamera).")]
    public Camera firstPersonCamera;
    [Tooltip("Keep the body's shadow on the ground in first person (the body itself is never drawn).")]
    public bool castShadowInFirstPerson = true;

    ShadowCastingMode[] original;
    public bool HiddenForLastCamera { get; private set; }

    void OnEnable()
    {
        original = new ShadowCastingMode[body != null ? body.Length : 0];
        for (int i = 0; i < original.Length; i++) if (body[i] != null) original[i] = body[i].shadowCastingMode;
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        Restore();
    }

    void Restore()
    {
        if (body == null || original == null) return;
        for (int i = 0; i < body.Length; i++) if (body[i] != null) { body[i].shadowCastingMode = original[i]; body[i].forceRenderingOff = false; }
    }

    void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        bool fp = firstPersonCamera != null && cam == firstPersonCamera;
        HiddenForLastCamera = fp;
        for (int i = 0; i < body.Length; i++)
        {
            var r = body[i]; if (r == null) continue;
            if (fp)
            {
                if (castShadowInFirstPerson && original[i] != ShadowCastingMode.Off) { r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; r.forceRenderingOff = false; }
                else r.forceRenderingOff = true;
            }
            else { r.shadowCastingMode = original[i]; r.forceRenderingOff = false; }
        }
    }
}
