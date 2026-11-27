using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Player
{
    /// <summary>
    /// First / third person for the local player, toggled with V. It moves the player's own camera (the one the
    /// bazooka aims with), so the crosshair at the centre of the screen and the shot stay aligned in both views and
    /// Bazooka.cs / PrototypePlayerController.cs need no change: the controller keeps rotating CameraPivot (yaw on the
    /// player, pitch on the pivot) and this component only sets the camera's position relative to the pivot.
    ///  - First person: pivot at the knight's eye height, camera on the pivot, body hidden for this camera only.
    ///  - Third person: camera behind the right shoulder, orbiting with the pitch, pulled in front of walls.
    /// It also hides the provisional first-person cube (Bazooka_Model) while the real bazooka is shown.
    /// Disabling the component puts everything back as it was (original pivot, camera and cube).
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class PlayerCameraMode : MonoBehaviour
    {
        public enum Mode : byte { ThirdPerson = 0, FirstPerson = 1 }

        [SerializeField] Mode startMode = Mode.ThirdPerson;
        [Tooltip("CameraPivot of the player (pitch is applied to it by the controller).")]
        [SerializeField] Transform cameraPivot;
        [Tooltip("The player's camera (Bazooka aim camera).")]
        [SerializeField] Camera playerCamera;
        [Tooltip("Pivot position on the player in both views: the knight's eye height (approved in CharacterFit).")]
        [SerializeField] Vector3 pivotPosition = new Vector3(0f, 1.45f, -0.10f);
        [Tooltip("Third person: camera position relative to the pivot (x right, y up, z forward).")]
        [SerializeField] Vector3 thirdPersonOffset = new Vector3(0.55f, 0.30f, -2.6f);
        [Tooltip("Third person: the camera is kept this far from walls.")]
        [SerializeField] float collisionRadius = 0.2f;
        [SerializeField] LayerMask collisionMask = ~0;
        [Tooltip("Body hidden for the player's camera in first person.")]
        [SerializeField] FirstPersonBodyHider bodyHider;
        [Tooltip("Provisional first-person cube (Bazooka_Model), hidden while this component runs.")]
        [SerializeField] Renderer provisionalModel;

        public Mode Current { get; private set; }
        public event System.Action<Mode> Changed;

        Vector3 originalPivot, originalCamera; bool saved, provisionalWasEnabled;
        readonly RaycastHit[] hits = new RaycastHit[8];

        void Reset() => collisionMask = LayerMask.GetMask("Default", "Block", "Generator", "Environment");

        void OnEnable()
        {
            if (cameraPivot == null || playerCamera == null) { Debug.LogWarning("[Towerfall] PlayerCameraMode is missing the pivot or the camera.", this); enabled = false; return; }
            originalPivot = cameraPivot.localPosition; originalCamera = playerCamera.transform.localPosition; saved = true;
            if (provisionalModel != null) { provisionalWasEnabled = provisionalModel.enabled; provisionalModel.enabled = false; }
            cameraPivot.localPosition = pivotPosition;
            Set(startMode);
        }

        void OnDisable()
        {
            if (!saved) return;
            cameraPivot.localPosition = originalPivot; playerCamera.transform.localPosition = originalCamera;
            if (provisionalModel != null) provisionalModel.enabled = provisionalWasEnabled;
            if (bodyHider != null) bodyHider.enabled = false;
            saved = false;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame) Toggle();
        }

        public void Toggle() => Set(Current == Mode.FirstPerson ? Mode.ThirdPerson : Mode.FirstPerson);

        public void Set(Mode mode)
        {
            Current = mode;
            if (bodyHider != null) bodyHider.enabled = mode == Mode.FirstPerson;
            PlaceCamera();                       // same frame: no frame with the wrong view
            Changed?.Invoke(mode);
        }

        void LateUpdate() => PlaceCamera();

        void PlaceCamera()
        {
            var cam = playerCamera.transform;
            if (Current == Mode.FirstPerson) { cam.localPosition = Vector3.zero; return; }
            Vector3 from = cameraPivot.position, to = cameraPivot.TransformPoint(thirdPersonOffset), d = to - from;
            float len = d.magnitude, dist = len;
            if (len > 1e-4f)
            {
                int n = Physics.SphereCastNonAlloc(from, collisionRadius, d / len, hits, len, collisionMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (hits[i].distance < dist && !hits[i].collider.transform.IsChildOf(transform.root)) dist = hits[i].distance;
            }
            cam.localPosition = cameraPivot.InverseTransformPoint(from + d * (len > 1e-4f ? Mathf.Max(0f, dist) / len : 0f));
        }
    }
}
