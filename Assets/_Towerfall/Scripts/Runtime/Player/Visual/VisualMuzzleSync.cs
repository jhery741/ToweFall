using UnityEngine;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Puts the gameplay Muzzle (the origin Bazooka.cs uses for rockets) on the muzzle of the bazooka the character
    /// holds (<see cref="BazookaHoldPose.VisualMuzzle"/>). Bazooka.cs is not touched: it still aims with the camera
    /// ray, still checks for walls between the camera and the Muzzle, and still fires from muzzle.position.
    ///
    /// Timing: it runs after BazookaHoldPose (order 200 &gt; 0) in LateUpdate, when the visual pose of this frame is
    /// final. The Muzzle keeps its parent (PlayerCamera), so in the next frame it moves together with the player
    /// before Bazooka reads it; the only age is the visual pose of the previous frame (unavoidable: the Animator
    /// evaluates after every Update, so the pose of the current frame does not exist yet when Bazooka fires).
    ///
    /// Without a visual (component disabled, pose missing or not applied) the Muzzle goes back to its original local
    /// position, so the gameplay never depends on the visual to work.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class VisualMuzzleSync : MonoBehaviour
    {
        [SerializeField] BazookaHoldPose pose;
        [Tooltip("Gameplay Muzzle used by Bazooka.cs (child of PlayerCamera).")]
        [SerializeField] Transform muzzle;

        Vector3 originalLocal;
        bool saved, synced;

        /// <summary>True when the Muzzle was placed on the visual muzzle in the last LateUpdate.</summary>
        public bool Synced => synced;

        void OnEnable()
        {
            if (muzzle != null && !saved) { originalLocal = muzzle.localPosition; saved = true; }
        }

        void OnDisable() => Restore();

        void LateUpdate()
        {
            if (muzzle == null) return;
            if (pose != null && pose.isActiveAndEnabled && pose.AppliedThisFrame)
            {
                muzzle.position = pose.VisualMuzzle;
                synced = true;
            }
            else Restore();
        }

        void Restore()
        {
            if (saved && muzzle != null) muzzle.localPosition = originalLocal;
            synced = false;
        }
    }
}
