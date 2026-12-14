using UnityEngine;

namespace Towerfall.Menu
{
    /// <summary>
    /// Cinematic movement of the menu camera around its built pose (2026-12-13): a slow dolly-in when the menu opens,
    /// then a long, smooth figure-of-eight drift (sideways, a little up and down) with a faint yaw / pitch sway, so the
    /// towers and the knight are always framed. Unscaled time; a few metres and degrees at most.
    /// </summary>
    public sealed class MenuCameraDrift : MonoBehaviour
    {
        [SerializeField] float yawAmplitude = 1.2f, pitchAmplitude = 0.5f, bobAmplitude = 0.25f, period = 24f;
        [SerializeField] float sideAmplitude = 1.6f;                     // metres along the camera's right
        [SerializeField] Vector3 introOffset = new(0f, 1.2f, -7f);       // local offset at start (behind and above)
        [SerializeField] float introTime = 3.2f;

        Vector3 basePosition;
        Quaternion baseRotation;
        float t;

        void Awake()
        {
            basePosition = transform.position;
            baseRotation = transform.rotation;
        }

        void LateUpdate()
        {
            t += Time.unscaledDeltaTime;
            float w = Time.unscaledTime * Mathf.PI * 2f / period;
            float intro = Mathf.Clamp01(t / Mathf.Max(0.01f, introTime));
            intro = 1f - (1f - intro) * (1f - intro) * (1f - intro);       // ease out
            Vector3 drift = baseRotation * new Vector3(Mathf.Sin(w * 0.5f) * sideAmplitude, Mathf.Sin(w * 0.7f) * bobAmplitude, 0f);
            Vector3 dolly = baseRotation * introOffset * (1f - intro);
            transform.SetPositionAndRotation(basePosition + drift + dolly,
                                             baseRotation * Quaternion.Euler(Mathf.Sin(w * 0.5f) * pitchAmplitude, Mathf.Sin(w) * yawAmplitude, 0f));
        }
    }
}
