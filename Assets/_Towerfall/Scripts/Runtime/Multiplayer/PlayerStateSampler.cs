using Towerfall.Player;
using Towerfall.Weapons;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>Everything other machines need to present a player (what the network will send later).</summary>
    public struct PlayerStateSnapshot
    {
        public Vector3 position;
        public float yaw;              // degrees, body rotation around Y
        public float aimPitch;         // degrees, + = looking up
        public Vector3 velocity;
        public bool grounded;
        public PlayerPresence presence;
        public int shotSequence;       // increases by one per bazooka shot (presentation: muzzle / fire animation)
    }

    /// <summary>
    /// Separation between gameplay and presentation: one place that turns the player's gameplay state into a
    /// <see cref="PlayerStateSnapshot"/>.
    /// Local player: sampled every frame from PrototypePlayerController, CameraPivot and Bazooka (read only), after the
    /// controller moved (order 90) and before the visual driver (order 100).
    /// Remote player: nothing is sampled; the snapshot is pushed with <see cref="Push"/> (later by the network), and
    /// <see cref="ApplyTransform"/> places the body.
    /// No gameplay component is modified and nothing reads this yet except future network code and tests.
    /// </summary>
    [DefaultExecutionOrder(90)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerIdentity))]
    public sealed class PlayerStateSampler : MonoBehaviour
    {
        [SerializeField] Transform cameraPivot;
        [Tooltip("Minimum jump of Bazooka.CooldownLeft between two frames that counts as a shot (s), as PlayerVisualDriver.")]
        [SerializeField] float fireDetectJump = 0.1f;

        PlayerIdentity identity; PrototypePlayerController controller; Bazooka bazooka;
        float lastCooldown; bool primed;

        public PlayerStateSnapshot Current { get; private set; }
        /// <summary>True for a player simulated on another machine (its state comes from <see cref="Push"/>).</summary>
        public bool IsRemote => identity != null && !identity.IsLocal;
        /// <summary>Number of snapshots received with Push (0: no remote data yet).</summary>
        public int RemoteUpdates { get; private set; }

        void Awake()
        {
            if (identity == null) identity = GetComponent<PlayerIdentity>();
            controller = GetComponent<PrototypePlayerController>();
            bazooka = GetComponentInChildren<Bazooka>(true);
            if (cameraPivot == null) { var t = transform.Find("CameraPivot"); if (t != null) cameraPivot = t; }
        }

        void Update()
        {
            if (!identity.IsLocal) return;
            var s = Current;
            s.position = transform.position;
            s.yaw = transform.eulerAngles.y;
            float p = cameraPivot != null ? cameraPivot.localEulerAngles.x : 0f;
            s.aimPitch = -(p > 180f ? p - 360f : p);
            s.velocity = controller != null ? controller.Velocity : Vector3.zero;
            s.grounded = controller != null && controller.IsGrounded;
            s.presence = identity.Presence;
            if (bazooka != null)
            {
                float cd = bazooka.CooldownLeft;
                if (primed && cd - lastCooldown > fireDetectJump) s.shotSequence++;
                lastCooldown = cd; primed = true;
            }
            Current = s;
        }

        /// <summary>A shot made without the Bazooka's input (test bots): counts like a detected shot.</summary>
        public void NotifyLocalShot() { if (identity.IsLocal) { var s = Current; s.shotSequence++; Current = s; } }

        /// <summary>State of a player simulated elsewhere.</summary>
        public void Push(PlayerStateSnapshot snapshot) { if (!identity.IsLocal) { Current = snapshot; RemoteUpdates++; } }

        /// <summary>Places a remote player's body and aim from the current snapshot (no physics, no input).</summary>
        public void ApplyTransform()
        {
            if (identity.IsLocal) return;
            transform.SetPositionAndRotation(Current.position, Quaternion.Euler(0f, Current.yaw, 0f));
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(-Current.aimPitch, 0f, 0f);
        }
    }
}
