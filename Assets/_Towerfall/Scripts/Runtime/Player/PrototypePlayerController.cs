using System;
using Towerfall.Gameplay;
using Towerfall.Spawners;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Player
{
    /// <summary>
    /// Provisional first-person player for destruction tests (not the final controller).
    /// Capsule 1.8 x 0.8, step offset 0.55 (stairs use 0.5 risers), jump 1.2 (fits the 3.5
    /// clear height). Uses the project-wide Input System actions (Player map).
    /// Explosions push it through AddImpulse (rocket jumps); it takes no damage.
    ///
    /// Respawn (below killY): without a RespawnService it returns to its start point (original
    /// behaviour, Destruction_Prototype). With one, it sends a request (IRespawnTarget, identified
    /// by its TeamMember's PlayerId and team) and the service answers: granted -> placed on the
    /// reserved platform; waiting -> frozen in its team's queue until the service places it;
    /// no spawns left -> control disabled, kept where it fell, RespawnImpossible raised.
    /// Disabling the player cancels its request and frees its platform.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PrototypePlayerController : MonoBehaviour, IRespawnTarget
    {
        [SerializeField] Transform cameraPivot;
        [SerializeField] float walkSpeed = 6f;
        [SerializeField] float sprintSpeed = 9f;
        [SerializeField] float jumpHeight = 1.2f;
        [SerializeField] float gravity = 20f;
        [SerializeField] float lookSensitivity = 0.1f;
        [SerializeField] float groundImpulseDamping = 14f;
        [SerializeField] float airImpulseDamping = 2f;
        [SerializeField] float killY = -40f;
        [Tooltip("Optional. Without it the player respawns at its start point (original behaviour).")]
        [SerializeField] RespawnService respawnService;

        public enum LifeState : byte { Active = 0, WaitingForSpawn = 1, NoSpawnsLeft = 2 }

        CharacterController cc;
        InputAction move, look, jump, sprint;
        Vector3 impulse;          // horizontal knockback
        float verticalSpeed, yaw, pitch;
        Vector3 spawnPosition;
        Quaternion spawnRotation;
        TeamMember teamMember;

        public LifeState State { get; private set; } = LifeState.Active;
        public RespawnService RespawnService { get => respawnService; set => respawnService = value; }
        /// <summary>Platform used by the last respawn (null with the original respawn).</summary>
        public SpawnPlatform LastSpawnPlatform { get; private set; }
        /// <summary>Raised once when the team has no platform left: this player cannot respawn.</summary>
        public event Action<PrototypePlayerController> RespawnImpossible;
        /// <summary>
        /// Network play: when someone listens, falling below killY is reported here instead of respawning by itself
        /// (the host decides the respawn). Nobody listening (default): the original behaviour.
        /// </summary>
        public event Action<PrototypePlayerController> FellBelowKillY;

        public Vector3 CenterOfMass => transform.position + Vector3.up * (cc != null ? cc.height * 0.5f : 0.9f);
        public bool IsGrounded => cc != null && cc.isGrounded;
        public Vector3 Velocity => cc != null ? cc.velocity : Vector3.zero;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            teamMember = GetComponent<TeamMember>();
            var actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[Towerfall] No project-wide input actions found (Project Settings > Input System).");
                enabled = false;
                return;
            }
            move = actions.FindAction("Player/Move", false);
            look = actions.FindAction("Player/Look", false);
            jump = actions.FindAction("Player/Jump", false);
            sprint = actions.FindAction("Player/Sprint", false);
            actions.Enable();
        }

        void OnEnable()
        {
            // Disabled while waiting: the request was cancelled, so join the queue again.
            if (State == LifeState.WaitingForSpawn && respawnService != null) Respawn();
        }

        void OnDisable()
        {
            if (respawnService != null && teamMember != null) respawnService.CancelRequest(teamMember.PlayerId);
        }

        void Start()
        {
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            yaw = transform.eulerAngles.y;
            SetCursorLocked(true);
        }

        void Update()
        {
            HandleCursor();
            if (State == LifeState.NoSpawnsLeft) return;                 // control disabled, kept where it fell
            if (State == LifeState.WaitingForSpawn) return;              // frozen in the queue: the service places it
            float dt = Time.deltaTime;

            if (Cursor.lockState == CursorLockMode.Locked && look != null)
            {
                Vector2 d = look.ReadValue<Vector2>() * lookSensitivity;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
            }
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            Vector2 m = move != null ? move.ReadValue<Vector2>() : Vector2.zero;
            bool running = sprint != null && sprint.IsPressed();
            Vector3 wish = Vector3.ClampMagnitude(transform.right * m.x + transform.forward * m.y, 1f)
                           * (running ? sprintSpeed : walkSpeed);

            bool grounded = cc.isGrounded;
            if (grounded && verticalSpeed < 0f) verticalSpeed = -2f;
            if (grounded && jump != null && jump.WasPressedThisFrame())
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
            verticalSpeed -= gravity * dt;

            var flags = cc.Move((wish + impulse) * dt + Vector3.up * (verticalSpeed * dt));
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;

            impulse = Vector3.MoveTowards(impulse, Vector3.zero,
                                          (grounded ? groundImpulseDamping : airImpulseDamping) * dt);

            if (transform.position.y < killY)
            {
                if (FellBelowKillY != null) FellBelowKillY(this);
                else Respawn();
            }
        }

        /// <summary>Knockback from explosions (world units per second).</summary>
        public void AddImpulse(Vector3 velocityChange)
        {
            impulse += new Vector3(velocityChange.x, 0f, velocityChange.z);
            if (velocityChange.y > 0f && verticalSpeed < 0f) verticalSpeed = 0f;
            verticalSpeed += velocityChange.y;
        }

        public void Respawn()
        {
            if (State == LifeState.NoSpawnsLeft) return;
            if (respawnService == null)
            {
                PlaceAt(spawnPosition, spawnRotation);                 // original behaviour
                return;
            }
            if (teamMember == null)
            {
                Debug.LogError("[Towerfall] Player has a RespawnService but no TeamMember: using its start point.");
                PlaceAt(spawnPosition, spawnRotation);
                return;
            }

            respawnService.RequestRespawn(this);   // answers through the IRespawnTarget callbacks below
        }

        // ------------------------------------------------------------ IRespawnTarget

        ulong IRespawnTarget.PlayerId => teamMember != null ? teamMember.PlayerId : 0;
        Team IRespawnTarget.Team => teamMember != null ? teamMember.Team : default;
        Transform IRespawnTarget.Root => transform;
        Vector3 IRespawnTarget.CapsuleCenter => cc.center;
        float IRespawnTarget.CapsuleHeight => cc.height;
        float IRespawnTarget.CapsuleRadius => cc.radius + cc.skinWidth;

        void IRespawnTarget.OnSpawnGranted(Vector3 feet, Quaternion rotation, SpawnPlatform platform)
        {
            LastSpawnPlatform = platform;
            PlaceAt(feet, rotation);
            State = LifeState.Active;
        }

        void IRespawnTarget.OnSpawnWaiting() => State = LifeState.WaitingForSpawn;

        void IRespawnTarget.OnNoSpawnsLeft()
        {
            if (State == LifeState.NoSpawnsLeft) return;
            State = LifeState.NoSpawnsLeft;
            verticalSpeed = 0f;
            impulse = Vector3.zero;
            RespawnImpossible?.Invoke(this);
        }

        void PlaceAt(Vector3 position, Quaternion rotation)
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            cc.enabled = true;
            yaw = rotation.eulerAngles.y;
            pitch = 0f;
            verticalSpeed = 0f;
            impulse = Vector3.zero;
        }

        void HandleCursor()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                SetCursorLocked(true);
        }

        static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
