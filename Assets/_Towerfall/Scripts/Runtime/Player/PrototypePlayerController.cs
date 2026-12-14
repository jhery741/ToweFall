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
        /// <summary>Temporary factor on the walk / sprint speed (1 = normal). Set by power-ups only.</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>Extra factor on walking speed owned by abilities (guard raised: slower). Separate from power-ups.</summary>
        public float MoveMultiplier { get; set; } = 1f;
        /// <summary>Factor on the jump height (power-up "super salto").</summary>
        public float JumpMultiplier { get; set; } = 1f;
        /// <summary>2026-12-12 roulette curse "Controles al reves": the movement keys work the other way round.</summary>
        public bool InvertMove { get; set; }
        /// <summary>2026-12-12 roulette curse "Mareo" (0..1): the view sways and rolls, the steps and the heading wander.</summary>
        public float DrunkAmount { get; set; }
        float drunkTime;
        /// <summary>Constant drift added to the movement (wind event), m/s.</summary>
        public Vector3 WindVelocity { get; set; }
        /// <summary>Share of the wind felt while walking against it (2026-12-06).</summary>
        public const float WindResistedFactor = 0.6f;
        /// <summary>Grappling hook: while true the body moves at <see cref="PullVelocity"/> without gravity.</summary>
        public bool Pulling { get; private set; }
        public Vector3 PullVelocity { get; set; }
        /// <summary>Set when the pull hit a wall / ceiling (the hook then lets go).</summary>
        public bool PullBlocked { get; private set; }
        public Transform CameraPivot => cameraPivot;

        public void BeginPull() { Pulling = true; PullBlocked = false; }

        // ------------------------------------------------------------ launch cannons (2026-12-12)
        // Two extra modes, used only by the cannons; outside them the movement is exactly as before.
        //   Seated: inside a cannon. The view (yaw / pitch, which aim the cannon) still follows the mouse; the body does
        //           not move, fall or jump.
        //   Launched: shot by a cannon. The body follows start + v t + 1/2 g t^2 (the player gravity, the same formula
        //           as the trajectory preview), in sub-steps so a fast body never tunnels; it ends on landing, on hitting
        //           a wall or a ceiling, after MaxFlight seconds, or when an explosion pushes it.

        /// <summary>Inside a cannon: looks around, does not move.</summary>
        public bool Seated { get; private set; }
        /// <summary>Flying after a cannon shot.</summary>
        public bool Launched { get; private set; }
        /// <summary>Seated or flying: abilities and bombs wait (the cannon decides the movement).</summary>
        public bool ControlLocked => Seated || Launched;
        public float Gravity => gravity;
        public float Yaw => yaw;
        /// <summary>View pitch in degrees: positive looks down, negative looks up (-85..85).</summary>
        public float Pitch => pitch;
        /// <summary>How the last flight ended: 0 none, 1 landed, 2 hit a wall or ceiling, 3 time out, 4 pushed, 5 cancelled.</summary>
        public int LastLaunchEnd { get; private set; }
        public event Action<PrototypePlayerController> LaunchEnded;
        const float MaxFlight = 8f, LaunchStep = 0.8f;
        Vector3 launchStart, launchVelocity; float launchTime;

        public void SetLook(float yawDegrees, float pitchDegrees) { yaw = yawDegrees; pitch = Mathf.Clamp(pitchDegrees, -85f, 85f); }

        /// <summary>Puts the player inside a cannon (feet position), facing yawDegrees.</summary>
        public void BeginSeat(Vector3 feet, float yawDegrees, float pitchDegrees)
        {
            Pulling = false; PullVelocity = Vector3.zero;
            if (Launched) EndLaunch(5, false);
            PlaceAt(feet, Quaternion.Euler(0f, yawDegrees, 0f));
            pitch = Mathf.Clamp(pitchDegrees, -85f, 85f);
            Seated = true;
        }

        /// <summary>Leaves the cannon on foot at feet.</summary>
        public void EndSeat(Vector3 feet)
        {
            if (!Seated) return;
            Seated = false;
            float p = pitch;
            PlaceAt(feet, Quaternion.Euler(0f, yaw, 0f));
            pitch = p;
        }

        /// <summary>Starts a cannon flight: capsule centre at centre, initial velocity velocity.</summary>
        public void BeginLaunch(Vector3 centre, Vector3 velocity)
        {
            Seated = false; Pulling = false; PullVelocity = Vector3.zero;
            if (Launched) EndLaunch(5, false);
            float p = pitch;
            PlaceAt(centre - Vector3.up * (cc != null ? cc.height * 0.5f : 0.9f), Quaternion.Euler(0f, yaw, 0f));
            pitch = p;
            launchStart = transform.position; launchVelocity = velocity; launchTime = 0f;
            LastLaunchEnd = 0;
            Launched = true;
        }

        /// <summary>Velocity of the flight now (zero when not flying).</summary>
        public Vector3 LaunchVelocityNow => Launched ? launchVelocity + Vector3.down * gravity * launchTime : Vector3.zero;

        void EndLaunch(int how, bool keepVelocity)
        {
            if (!Launched) return;
            Vector3 v = LaunchVelocityNow;
            Launched = false;
            LastLaunchEnd = how;
            // landing or hitting something stops the run (no sliding tens of metres); a push keeps the speed of the flight
            impulse = keepVelocity ? new Vector3(v.x, 0f, v.z) : Vector3.zero;
            verticalSpeed = keepVelocity ? v.y : Mathf.Min(0f, v.y);
            LaunchEnded?.Invoke(this);
        }

        /// <summary>Ends a flight on purpose (match end and similar); nothing else changes.</summary>
        public void CancelLaunch() => EndLaunch(5, false);

        void UpdateLaunch(float dt)
        {
            launchTime += dt;
            Vector3 target = launchStart + launchVelocity * launchTime + 0.5f * gravity * launchTime * launchTime * Vector3.down;
            Vector3 delta = target - transform.position;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / LaunchStep));
            Vector3 step = delta / steps;
            CollisionFlags flags = CollisionFlags.None;
            for (int i = 0; i < steps && flags == CollisionFlags.None; i++) flags = cc.Move(step);
            bool falling = LaunchVelocityNow.y <= 0f;
            if ((flags & CollisionFlags.Below) != 0 && falling) EndLaunch(1, false);
            else if ((flags & (CollisionFlags.Sides | CollisionFlags.Above)) != 0) EndLaunch(2, false);
            else if (launchTime > MaxFlight) EndLaunch(3, false);
        }

        /// <summary>Ends the pull keeping part of its speed as momentum.</summary>
        public void EndPull(float keep = 0.55f)
        {
            if (!Pulling) return;
            Pulling = false;
            impulse = new Vector3(PullVelocity.x, 0f, PullVelocity.z) * keep;
            verticalSpeed = Mathf.Max(0f, PullVelocity.y * keep);
            PullVelocity = Vector3.zero;
        }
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
            float drunkRoll = 0f, drunkPitch = 0f, drunkTwist = 0f;
            if (DrunkAmount > 0f)
            {
                drunkTime += dt;
                float k = DrunkAmount, t = drunkTime;
                yaw += (Mathf.Sin(t * 0.9f) * 22f + Mathf.Sin(t * 2.3f) * 9f) * k * dt;         // the heading drifts
                drunkRoll = (Mathf.Sin(t * 1.1f) * 11f + Mathf.Sin(t * 2.9f) * 4f) * k;         // the view rolls
                drunkPitch = Mathf.Sin(t * 1.7f) * 5f * k;                                        // and bobs
                drunkTwist = (Mathf.Sin(t * 1.3f) * 38f + Mathf.Sin(t * 3.1f) * 14f) * k;        // the steps go sideways
            }
            else drunkTime = 0f;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch + drunkPitch, 0f, drunkRoll);

            Vector2 m = move != null && !MovementFrozen ? move.ReadValue<Vector2>() : Vector2.zero;
            if (InvertMove) m = -m;
            if (drunkTwist != 0f && m.sqrMagnitude > 1e-4f)
            {
                float a = drunkTwist * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                m = new Vector2(m.x * c - m.y * s, m.x * s + m.y * c);
            }
            bool running = sprint != null && sprint.IsPressed();
            Vector3 wish = Vector3.ClampMagnitude(transform.right * m.x + transform.forward * m.y, 1f)
                           * (running ? sprintSpeed : walkSpeed) * SpeedMultiplier * MoveMultiplier;

            bool grounded = cc.isGrounded;
            if (Seated)
            {
                verticalSpeed = 0f; impulse = Vector3.zero;                // inside a cannon: only the view moves
            }
            else if (Launched)
            {
                UpdateLaunch(dt);
            }
            else if (Pulling)
            {
                // grappling hook: the rope drives the body (no gravity); steering keeps a little control
                verticalSpeed = 0f;
                var pf = cc.Move((PullVelocity + wish * 0.25f) * dt);
                if ((pf & (CollisionFlags.Sides | CollisionFlags.Above)) != 0) PullBlocked = true;
                impulse = Vector3.zero;
            }
            else
            {
            if (grounded && verticalSpeed < 0f) verticalSpeed = -2f;
            if (grounded && jump != null && !MovementFrozen && jump.WasPressedThisFrame())
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight * Mathf.Max(0.1f, JumpMultiplier));
            verticalSpeed -= gravity * dt;

            // wind (event): full push, but a player walking against it feels only part of it, so it can hold its ground
            Vector3 wind = WindVelocity;
            if (wind.sqrMagnitude > 0.01f && Vector3.Dot(wish, wind) < 0f) wind *= WindResistedFactor;
            var flags = cc.Move((wish + impulse + wind) * dt + Vector3.up * (verticalSpeed * dt));
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0f;

            impulse = Vector3.MoveTowards(impulse, Vector3.zero,
                                          (grounded ? groundImpulseDamping : airImpulseDamping) * dt);
            }

            if (transform.position.y < killY)
            {
                if (FellBelowKillY != null) FellBelowKillY(this);
                else Respawn();
            }
        }

        /// <summary>Knockback from explosions (world units per second).</summary>
        public void AddImpulse(Vector3 velocityChange)
        {
            if (Seated) return;                                            // protected inside the cannon
            if (Launched) EndLaunch(4, true);                              // an explosion knocks a flying player off its course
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
            Seated = false; if (Launched) EndLaunch(5, false);
            LastSpawnPlatform = platform;
            PlaceAt(feet, rotation);
            State = LifeState.Active;
        }

        void IRespawnTarget.OnSpawnWaiting() { State = LifeState.WaitingForSpawn; Pulling = false; PullVelocity = Vector3.zero; Seated = false; if (Launched) EndLaunch(5, false); }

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
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked && !CursorLockBlocked)
                SetCursorLocked(true);
        }

        /// <summary>2026-12-13: a menu over the match (PAUSA) is open: a click is for its buttons, never captures the mouse.</summary>
        public static bool CursorLockBlocked;
        /// <summary>2026-12-14: the match start countdown: no walking or jumping (the view still moves).</summary>
        public static bool MovementFrozen;

        static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
