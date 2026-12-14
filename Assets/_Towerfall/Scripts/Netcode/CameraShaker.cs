using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>Adds the shared shake offset to the camera it sits on, after everything else moved it (late order).</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CameraShaker : MonoBehaviour
    {
        Vector3 applied, written;
        void LateUpdate()
        {
            // remove last frame's offset only if nobody placed the camera since (a camera script may reset it each frame)
            if (transform.localPosition == written) transform.localPosition -= applied;
            applied = NetFx.ShakeOffset();
            transform.localPosition += applied;
            written = transform.localPosition;
        }
        void OnDisable() { if (transform.localPosition == written) transform.localPosition -= applied; applied = Vector3.zero; }
    }
}
