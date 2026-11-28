using System;
using System.Collections.Generic;
using Towerfall.Multiplayer;
using Towerfall.Weapons;
using UnityEngine;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// One-way bridge from gameplay to the visual character: it READS the player (velocity, grounded, life state),
    /// the camera pivot (aim pitch) and the bazooka (cooldown, to detect shots) and WRITES only Animator parameters.
    /// Gameplay never depends on it; every source is optional and nothing is driven while it is missing.
    ///
    /// Execution order: it runs after every gameplay script (DefaultExecutionOrder 100), so it reads the values that
    /// PrototypePlayerController and Bazooka produced in this same frame. The Animator evaluates after all Updates,
    /// so a shot fired this frame starts Firing Rifle this frame (no one-frame delay).
    ///
    /// Shots: Bazooka.CooldownLeft restarts (jumps up) when a rocket is fired. The first reading after enabling the
    /// component, or after the bazooka reference changes, only primes the detector, so a cooldown that is already
    /// running never produces a false visual shot. One detection per real shot.
    ///
    /// Idle / Aim: the game has no aim input, so the character takes the aiming stance (Idle Aiming) for
    /// <see cref="aimHoldTime"/> seconds after each shot and relaxes to Rifle Idle afterwards.
    /// Aim pitch is written to the Animator and handed to BazookaHoldPose (the only place where it is applied to
    /// the bones and the bazooka).
    ///
    /// Upper-body shot layer: with a humanoid avatar an empty state in an override layer does not pass the locomotion
    /// through (it writes default muscle values on the masked body parts). So this component keeps that layer at
    /// weight 0 and only fades it in while its Fire state plays (fade in at the shot, fade out before the clip ends).
    /// A parameter is written only if the controller declares it with the expected type.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class PlayerVisualDriver : MonoBehaviour
    {
        /// <summary>What the visual layer sees of the gameplay this frame.</summary>
        public struct Snapshot
        {
            public bool connected;            // a player source is assigned
            public Vector3 velocity;          // world, from the CharacterController
            public float horizontalSpeed;     // m/s
            public bool grounded;
            public PrototypePlayerController.LifeState lifeState;
            public bool moving;               // horizontal speed above the threshold (with hysteresis) and alive
            public bool aiming;               // aiming stance after a recent shot
            public float runMultiplier;       // playback speed of the run clip
            public float aimPitch;            // degrees, + = looking up (from CameraPivot.localRotation)
            public bool firedThisFrame;       // the bazooka cooldown restarted in this frame
            public float cooldownLeft;
        }

        [Tooltip("Animator of the visual character (controller AC_PlayerVisual).")]
        [SerializeField] Animator animator;

        [Header("Gameplay sources (read only, optional)")]
        [SerializeField] PrototypePlayerController player;
        [SerializeField] Transform cameraPivot;
        [SerializeField] Bazooka bazooka;
        [Tooltip("Optional. Receives the aim pitch every frame (it applies it once, in its LateUpdate).")]
        [SerializeField] BazookaHoldPose holdPose;

        [Header("Tuning")]
        [Tooltip("Ground speed of the Rifle Run clip on this character at playback speed 1 (m/s). The clip reports 3.27 m/s for X Bot; measured on the Tripo knight (planted-foot speed): 2.78 m/s.")]
        [SerializeField] float runClipSpeed = 2.78f;
        [Tooltip("Limits of the run playback multiplier (sprint 9 m/s needs 3.24).")]
        [SerializeField] Vector2 runMultiplierRange = new Vector2(0.6f, 3.5f);
        [Tooltip("Smoothing of the run multiplier (1/s). 0 = none.")]
        [SerializeField] float runMultiplierSharpness = 12f;
        [Tooltip("Start moving above this horizontal speed, stop below the second value (m/s).")]
        [SerializeField] Vector2 moveThresholds = new Vector2(0.35f, 0.2f);
        [Tooltip("Seconds the aiming stance is kept after a shot.")]
        [SerializeField] float aimHoldTime = 2.5f;
        [Tooltip("Minimum jump of Bazooka.CooldownLeft between two frames that counts as a shot (s).")]
        [SerializeField] float fireDetectJump = 0.1f;

        [Header("Animator parameters (written only if the controller has them)")]
        [SerializeField] string speedParam = "Speed";
        [SerializeField] string runMultiplierParam = "RunSpeedMultiplier";
        [SerializeField] string movingParam = "Moving";
        [SerializeField] string aimingParam = "Aiming";
        [SerializeField] string groundedParam = "Grounded";
        [SerializeField] string lifeStateParam = "LifeState";
        [SerializeField] string aimPitchParam = "AimPitch";
        [SerializeField] string fireTrigger = "Fire";

        [Header("Upper-body shot layer (weight driven here)")]
        [SerializeField] string fireLayer = "Fire";
        [SerializeField] string fireState = "Fire";
        [Tooltip("Fade in at the shot and fade out of the shot layer (s).")]
        [SerializeField] float fireFadeIn = 0.1f, fireFadeOut = 0.1f;
        [Tooltip("Normalized time of the Fire clip where the fade out starts (Firing Rifle lasts 0.267 s: 0.55 + 0.1 s fade ends at 0.25 s).")]
        [SerializeField] float fireFadeOutStart = 0.55f;

        public Snapshot Current { get; private set; }
        /// <summary>Shots detected since enabled (one per real shot).</summary>
        public int ShotsDetected { get; private set; }
        /// <summary>Time.frameCount of the last detected shot (-1 = none).</summary>
        public int LastShotFrame { get; private set; } = -1;
        /// <summary>Raised once per detected shot (visual effects).</summary>
        public event Action Fired;

        public Animator Animator => animator;
        /// <summary>Current weight of the upper-body shot layer.</summary>
        public float FireLayerWeight => fireWeight;

        readonly Dictionary<int, AnimatorControllerParameterType> available = new();
        RuntimeAnimatorController knownController;
        Bazooka primedFor;
        bool primed, moving;
        float lastCooldown, lastShotTime = float.NegativeInfinity, runMultiplier = 1f;
        int hSpeed, hMult, hMoving, hAiming, hGrounded, hLife, hPitch, hFire, hFireState, fireLayerIndex = -1;
        float fireWeight;
        bool fireActive;

        void OnEnable()
        {
            hSpeed = Animator.StringToHash(speedParam); hMult = Animator.StringToHash(runMultiplierParam);
            hMoving = Animator.StringToHash(movingParam); hAiming = Animator.StringToHash(aimingParam);
            hGrounded = Animator.StringToHash(groundedParam); hLife = Animator.StringToHash(lifeStateParam);
            hPitch = Animator.StringToHash(aimPitchParam); hFire = Animator.StringToHash(fireTrigger); hFireState = Animator.StringToHash(fireState);
            fireWeight = 0f; fireActive = false;
            knownController = null;
            primed = false;               // the first reading only primes the shot detector
            ShotsDetected = 0; LastShotFrame = -1; lastShotTime = float.NegativeInfinity;
            moving = false; runMultiplier = 1f;
        }

        void Update()
        {
            var snap = Read();
            Current = snap;
            if (holdPose != null) holdPose.AimPitch = cameraPivot != null ? snap.aimPitch : 0f;
            if (snap.firedThisFrame) Fired?.Invoke();
            if (!snap.connected || animator == null || !animator.isActiveAndEnabled) return;
            RefreshParameters();
            if (available.Count == 0) return;

            SetFloat(hSpeed, snap.horizontalSpeed);
            SetFloat(hMult, snap.runMultiplier);
            SetBool(hMoving, snap.moving);
            SetBool(hAiming, snap.aiming);
            SetBool(hGrounded, snap.grounded);
            SetInt(hLife, (int)snap.lifeState);
            SetFloat(hPitch, snap.aimPitch);
            if (snap.firedThisFrame && Has(hFire, AnimatorControllerParameterType.Trigger)) animator.SetTrigger(hFire);
            UpdateFireLayer(snap.firedThisFrame);
        }

        // weight of the shot layer: 0 at rest, fades in at a shot, fades out from fireFadeOutStart of the Fire clip
        void UpdateFireLayer(bool shot)
        {
            if (fireLayerIndex < 0) return;
            if (shot) fireActive = true;
            else if (fireActive)
            {
                var cur = animator.GetCurrentAnimatorStateInfo(fireLayerIndex);
                bool entering = animator.IsInTransition(fireLayerIndex) && animator.GetNextAnimatorStateInfo(fireLayerIndex).shortNameHash == hFireState;
                bool playing = cur.shortNameHash == hFireState && cur.normalizedTime < fireFadeOutStart;
                if (!entering && !playing && !(Has(hFire, AnimatorControllerParameterType.Trigger) && animator.GetBool(hFire))) fireActive = false;
            }
            // back in the empty state: any remaining weight would blend towards default muscle values, so drop it
            if (!fireActive && !animator.IsInTransition(fireLayerIndex) && animator.GetCurrentAnimatorStateInfo(fireLayerIndex).shortNameHash != hFireState) fireWeight = 0f;
            float rate = fireActive ? (fireFadeIn > 0f ? 1f / fireFadeIn : float.PositiveInfinity) : (fireFadeOut > 0f ? 1f / fireFadeOut : float.PositiveInfinity);
            fireWeight = Mathf.MoveTowards(fireWeight, fireActive ? 1f : 0f, rate * Time.deltaTime);
            animator.SetLayerWeight(fireLayerIndex, fireWeight);
        }

        PlayerStateSampler remoteSource; bool remoteSearched; int lastRemoteShot = int.MinValue;

        Snapshot Read()
        {
            var s = new Snapshot { connected = player != null };
            // Network play: a player simulated on another machine has its controller switched off; its state arrives
            // through PlayerStateSampler (pushed by the network layer). Offline / local player: unchanged.
            if (!remoteSearched && player != null) { remoteSource = player.GetComponent<PlayerStateSampler>(); remoteSearched = true; }
            if (remoteSource != null && remoteSource.IsRemote && remoteSource.RemoteUpdates > 0) return ReadRemote(s, remoteSource.Current);
            if (player != null)
            {
                s.velocity = player.Velocity;
                s.horizontalSpeed = new Vector2(s.velocity.x, s.velocity.z).magnitude;
                s.grounded = player.IsGrounded;
                s.lifeState = player.State;
            }
            bool alive = s.lifeState == PrototypePlayerController.LifeState.Active;
            moving = alive && (moving ? s.horizontalSpeed > moveThresholds.y : s.horizontalSpeed > moveThresholds.x);
            s.moving = moving;

            float target = runClipSpeed > 0f ? Mathf.Clamp(s.horizontalSpeed / runClipSpeed, runMultiplierRange.x, runMultiplierRange.y) : 1f;
            runMultiplier = runMultiplierSharpness > 0f && moving ? Mathf.Lerp(runMultiplier, target, 1f - Mathf.Exp(-runMultiplierSharpness * Time.deltaTime)) : target;
            s.runMultiplier = runMultiplier;

            if (cameraPivot != null) s.aimPitch = SignedPitchUp(cameraPivot.localRotation);

            if (bazooka != null)
            {
                s.cooldownLeft = bazooka.CooldownLeft;
                if (!primed || primedFor != bazooka) { primed = true; primedFor = bazooka; }   // never a shot on the first reading
                else if (IsShot(lastCooldown, s.cooldownLeft, fireDetectJump))
                {
                    s.firedThisFrame = true;
                    ShotsDetected++; LastShotFrame = Time.frameCount; lastShotTime = Time.time;
                }
                lastCooldown = s.cooldownLeft;
            }
            else primed = false;
            s.aiming = alive && Time.time - lastShotTime < aimHoldTime;
            return s;
        }

        /// <summary>Pitch of a camera pivot in degrees, positive when looking up (the controller uses + = down).</summary>
        Snapshot ReadRemote(Snapshot s, PlayerStateSnapshot r)
        {
            s.velocity = r.velocity;
            s.horizontalSpeed = new Vector2(r.velocity.x, r.velocity.z).magnitude;
            s.grounded = r.grounded;
            s.lifeState = r.presence == PlayerPresence.WaitingForSpawn ? PrototypePlayerController.LifeState.WaitingForSpawn
                        : r.presence == PlayerPresence.NoSpawnsLeft ? PrototypePlayerController.LifeState.NoSpawnsLeft
                        : PrototypePlayerController.LifeState.Active;
            bool alive = s.lifeState == PrototypePlayerController.LifeState.Active;
            moving = alive && (moving ? s.horizontalSpeed > moveThresholds.y : s.horizontalSpeed > moveThresholds.x);
            s.moving = moving;
            float target = runClipSpeed > 0f ? Mathf.Clamp(s.horizontalSpeed / runClipSpeed, runMultiplierRange.x, runMultiplierRange.y) : 1f;
            runMultiplier = runMultiplierSharpness > 0f && moving ? Mathf.Lerp(runMultiplier, target, 1f - Mathf.Exp(-runMultiplierSharpness * Time.deltaTime)) : target;
            s.runMultiplier = runMultiplier;
            s.aimPitch = r.aimPitch;
            if (lastRemoteShot == int.MinValue) lastRemoteShot = r.shotSequence;          // never a shot on the first reading
            else if (r.shotSequence != lastRemoteShot)
            {
                lastRemoteShot = r.shotSequence;
                s.firedThisFrame = true;
                ShotsDetected++; LastShotFrame = Time.frameCount; lastShotTime = Time.time;
            }
            s.aiming = alive && Time.time - lastShotTime < aimHoldTime;
            return s;
        }

        public static float SignedPitchUp(Quaternion localRotation)
        {
            float x = localRotation.eulerAngles.x;
            if (x > 180f) x -= 360f;
            return -x;
        }

        /// <summary>A shot restarts the cooldown: it jumps up between two frames instead of decreasing.</summary>
        public static bool IsShot(float previousCooldown, float currentCooldown, float minJump) => currentCooldown > previousCooldown + minJump;

        void RefreshParameters()
        {
            var ctrl = animator.runtimeAnimatorController;
            if (ctrl == knownController) return;
            knownController = ctrl;
            available.Clear(); fireLayerIndex = -1;
            if (ctrl == null) return;
            foreach (var p in animator.parameters) available[p.nameHash] = p.type;
            fireLayerIndex = string.IsNullOrEmpty(fireLayer) ? -1 : animator.GetLayerIndex(fireLayer);
            if (fireLayerIndex == 0) fireLayerIndex = -1;          // never the base layer
            if (fireLayerIndex > 0) { fireWeight = 0f; animator.SetLayerWeight(fireLayerIndex, 0f); }
        }

        bool Has(int h, AnimatorControllerParameterType type) => available.TryGetValue(h, out var t) && t == type;
        void SetFloat(int h, float v) { if (Has(h, AnimatorControllerParameterType.Float)) animator.SetFloat(h, v); }
        void SetBool(int h, bool v) { if (Has(h, AnimatorControllerParameterType.Bool)) animator.SetBool(h, v); }
        void SetInt(int h, int v) { if (Has(h, AnimatorControllerParameterType.Int)) animator.SetInteger(h, v); }
    }
}
