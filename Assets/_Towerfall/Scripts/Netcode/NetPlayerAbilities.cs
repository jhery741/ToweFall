using Towerfall.Combat;
using Towerfall.Multiplayer;
using Towerfall.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Netcode
{
    /// <summary>
    /// The player's extra abilities (on PF_NetPlayer):
    ///
    ///   Q  grappling hook   the owner aims through its camera (32 m), the rope pulls the body to the anchor
    ///                       (PrototypePlayerController.BeginPull). Movement is simulated by the owner as always; the
    ///                       rope (Hooking / HookPoint) is synced so every machine draws it and the body pose. It lets go
    ///                       when arriving, after 1.6 s, when the anchor block is destroyed, against a wall, on Q / jump.
    ///   E  mine             asks the host (NetMatchDirector.ServerPlaceMine): max 2 per player, 8 s between mines.
    ///   right mouse  guard  only with the sword out: Blocking (owner-written) makes the host divide the damage coming
    ///                       from the front (NetHealth.BlockFactor) and halves the sword shove; walking is slower.
    ///
    /// Ability input is read only by the local player's owner (as the bomb, NetBombThrower).
    /// </summary>
    public sealed class NetPlayerAbilities : NetworkBehaviour
    {
        public const float BlockHalfAngle = 70f;          // degrees either side of the facing direction
        public const float BlockDamageFactor = 0.25f;     // damage taken through a raised guard

        [Header("Hook (Q)")]
        [SerializeField] float hookRange = 32f;
        [SerializeField] float hookSpeed = 19f;
        [SerializeField] float hookMaxTime = 1.6f;
        [SerializeField] float hookCooldown = 4f;
        [SerializeField] Key hookKey = Key.Q;
        [Header("Mine (E)")]
        [SerializeField] Key mineKey = Key.E;
        [SerializeField] float mineCooldown = 8f;
        [Header("Ground slam (R, sword only)")]
        [SerializeField] Key slamKey = Key.R;
        [SerializeField] float slamCooldown = 9f, slamImpactDelay = 1.75f, slamRadius = 3.2f, slamDamage = 45f, slamBlockDamage = 70f;
        [Header("Guard (right mouse, sword only)")]
        [SerializeField] float guardMoveFactor = 0.55f;

        public readonly NetworkVariable<bool> Hooking = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> HookPoint = new(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> Blocking = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Host: hits stopped by this player's guard (every machine shows a spark when it changes).</summary>
        public readonly NetworkVariable<int> BlocksMade = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        PrototypePlayerController controller; NetHealth health; PlayerIdentity identity; NetSword sword;
        Camera aimCamera;
        float hookStart, lastHookEnd = -100f, lastMineRequest = -100f;

        public float HookRange => hookRange;
        public float HookCooldown => hookCooldown;
        /// <summary>Seconds between mines: 8, or 0.5 with the roulette's infinite mines (2026-12-12).</summary>
        public float MineCooldown => InfiniteMines ? PowerupCatalog.InfiniteMinesCooldown : mineCooldown;
        public bool InfiniteMines => Pw != null && Pw.IsActive(Powerup.InfiniteMines);
        /// <summary>The sword ultimate (roulette): the strong ability (R wave) x4 in everything.</summary>
        public float SlamFactor => Pw != null && Pw.IsActive(Powerup.SwordUltimate) ? PowerupCatalog.SwordUltimateFactor : 1f;
        NetPowerups pwCache; NetPowerups Pw => pwCache != null ? pwCache : pwCache = GetComponent<NetPowerups>();
        public int UltimateSlams { get; private set; }    // host
        /// <summary>Owner: seconds until the hook / a mine can be used again (0 = ready).</summary>
        public float HookCooldownLeft => Hooking.Value ? hookCooldown : Mathf.Max(0f, lastHookEnd + hookCooldown - Time.time);
        public float MineCooldownLeft => Mathf.Max(0f, lastMineRequest + MineCooldown - Time.time);
        /// <summary>Owner: the hook would catch something where the crosshair points (HUD hint).</summary>
        public bool HookTargetInRange { get; private set; }
        public int HooksFired { get; private set; }       // owner
        /// <summary>Auto test: keeps the guard raised (still only with the sword out).</summary>
        public bool ForceGuard { get; set; }
        public int MinesRequested { get; private set; }   // owner

        static int AnchorMask => LayerMask.GetMask("Block", "Environment", "Default");

        public override void OnNetworkSpawn()
        {
            controller = GetComponent<PrototypePlayerController>(); health = GetComponent<NetHealth>();
            identity = GetComponent<PlayerIdentity>(); sword = GetComponent<NetSword>();
        }

        public override void OnNetworkDespawn() { if (IsOwner) StopHook(false); if (controller != null) controller.MoveMultiplier = 1f; }

        bool Alive => health == null || !health.Dead.Value;
        bool LocalOwner => IsSpawned && IsOwner && (identity == null || identity.IsLocal);
        static bool MatchOver => (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) || NetMatchDirector.CountdownActive;   // 2026-12-14: + start countdown

        /// <summary>Host: a hit was stopped by the guard.</summary>
        public void ServerBlocked() { if (IsServer && IsSpawned) BlocksMade.Value++; }

        void Update()
        {
            if (!LocalOwner) return;
            var kb = Keyboard.current; var mouse = Mouse.current;
            bool canAct = Alive && !MatchOver && controller != null && controller.State == PrototypePlayerController.LifeState.Active
                          && !controller.ControlLocked;                                    // not inside a cannon or flying from one (2026-12-12)

            // ---- guard
            bool swordOut = sword != null && sword.SwordOut.Value;
            bool guard = canAct && swordOut && (ForceGuard || (mouse != null && mouse.rightButton.isPressed)) && !Hooking.Value
                         && (sword == null || !sword.Attacking);
            if (Blocking.Value != guard) Blocking.Value = guard;
            if (controller != null) controller.MoveMultiplier = guard ? guardMoveFactor : 1f;

            // ---- hook
            HookTargetInRange = canAct && !Hooking.Value && TryAim(out _);
            if (Hooking.Value) UpdateHook(kb, canAct);
            else if (canAct && kb != null && kb[hookKey].wasPressedThisFrame && HookCooldownLeft <= 0f && !TryHook()) Towerfall.Audio.Sfx.Play2D("hook_fail");   // nothing to hook (2026-12-13 audio)

            // ---- mine
            if (canAct && kb != null && kb[mineKey].wasPressedThisFrame && MineCooldownLeft <= 0f) RequestMine();

            // ---- ground slam
            OwnerChargeCheck();
            if (canAct && swordOut && kb != null && kb[slamKey].wasPressedThisFrame && SlamCooldownLeft <= 0f) RequestSlam();
        }

        // ---------------------------------------------------------------- ground slam (R)

        // 2026-12-12 (user): the slam is a CHARGE that needs the player standing still. Moving (or jumping) during the charge
        // cancels the animation and the attack. When the charge completes the blade hits the ground and launches a SHOCK WAVE
        // that grows on the ground and pushes the enemies it reaches (the old close-range damage is kept inside slamRadius).
        [Header("Slam charge and shock wave (2026-12-12)")]
        [SerializeField] float slamStillSpeed = 0.6f, slamHostDrift = 0.75f, slamCancelCooldown = 1.5f;
        [SerializeField] float waveRadius = 8f, waveSpeed = 16f, wavePushNear = 15f, wavePushFar = 8f, wavePushUp = 6f;

        float lastSlamRequest = -100f, serverLastSlam = -100f, slamImpactAt = -1f;
        Vector3 slamStartPos; bool ownerCharging;
        struct WaveHit { public NetHealth Target; public float At; public Vector3 Push; public float Damage; }
        readonly System.Collections.Generic.List<WaveHit> waveHits = new();
        public float SlamCooldown => slamCooldown;
        public float SlamCooldownLeft => Mathf.Max(0f, lastSlamRequest + slamCooldown - Time.time);
        public float WaveRadius => waveRadius;
        public float WaveSpeed => waveSpeed;
        public int SlamsRequested { get; private set; }   // owner
        public int SlamsAccepted { get; private set; }    // host
        public int SlamHits { get; private set; }         // host: enemies damaged by the blade (inside slamRadius)
        public int WavePushes { get; private set; }       // host: enemies pushed by the wave
        public int SlamsCancelled { get; private set; }   // host
        public int SlamsSeen { get; private set; }        // every machine
        public int SlamCancelsSeen { get; private set; }  // every machine
        /// <summary>Host: a charge is running (accepted, impact not reached yet).</summary>
        public bool ServerCharging => slamImpactAt >= 0f;
        /// <summary>Owner: its charge is running (as told by the host).</summary>
        public bool Charging => ownerCharging;
        /// <summary>Owner: too fast to start the charge (the HUD says "quieto").</summary>
        public bool TooFastForSlam => controller != null && (!controller.IsGrounded || Moving);
        /// <summary>Owner: walking / running / jumping (the charge is cancelled). Ground contact flicker alone does not cancel.</summary>
        bool Moving => controller != null && (Flat(controller.Velocity).magnitude > slamStillSpeed || controller.Velocity.y > 2f);

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Owner: asks the host for the ground slam (same as R). Needs the sword out and the player standing still.</summary>
        public bool RequestSlam()
        {
            if (!LocalOwner || !Alive || MatchOver || sword == null || !sword.SwordOut.Value || ownerCharging) return false;
            if (TooFastForSlam) return false;
            var lo = sword.Loadout; if (lo != null && lo.Busy) return false;
            lastSlamRequest = Time.time; SlamsRequested++;
            if (IsServer) ServerSlam(); else SlamRpc();
            return true;
        }

        [Rpc(SendTo.Server)]
        void SlamRpc() => ServerSlam();

        void ServerSlam()
        {
            if (!Alive || MatchOver || sword == null || !sword.SwordOut.Value || slamImpactAt >= 0f || Time.time - serverLastSlam < slamCooldown * 0.9f) return;
            serverLastSlam = Time.time; SlamsAccepted++;
            slamImpactAt = Time.time + slamImpactDelay;
            slamStartPos = transform.position;
            SlamVisualRpc();
        }

        Towerfall.Audio.SfxHandle slamSfx;
        [Rpc(SendTo.Everyone)]
        void SlamVisualRpc()
        {
            SlamsSeen++;
            slamSfx?.Stop(0f); slamSfx = Towerfall.Audio.Sfx.PlayOn("slam_charge", transform);   // 2026-12-13 audio: energy builds up
            if (IsOwner) ownerCharging = true;
            var lo = sword != null ? sword.Loadout : null;
            if (lo != null) lo.PlaySpecial();
        }

        /// <summary>Owner, every frame of its charge: moving or jumping cancels it.</summary>
        void OwnerChargeCheck()
        {
            if (!ownerCharging || controller == null) return;
            if (!Moving) return;
            ownerCharging = false;
            lastSlamRequest = Time.time - slamCooldown + slamCancelCooldown;   // a cancelled charge only costs a short wait
            if (IsServer) ServerCancelSlam(); else CancelSlamRpc();
        }

        [Rpc(SendTo.Server)]
        void CancelSlamRpc() => ServerCancelSlam();

        void ServerCancelSlam()
        {
            if (slamImpactAt < 0f) return;
            slamImpactAt = -1f; SlamsCancelled++;
            serverLastSlam = Time.time - slamCooldown * 0.9f + slamCancelCooldown * 0.8f;
            SlamCancelVisualRpc();
            Debug.Log($"[TFNET] golpe sismico del jugador {OwnerClientId + 1} cancelado (se ha movido)");
        }

        [Rpc(SendTo.Everyone)]
        void SlamCancelVisualRpc()
        {
            SlamCancelsSeen++;
            slamSfx?.Stop(0.08f); slamSfx = null; Towerfall.Audio.Sfx.Play("slam_cancel", transform.position + Vector3.up);
            if (IsOwner) { ownerCharging = false; lastSlamRequest = Mathf.Min(lastSlamRequest, Time.time - slamCooldown + slamCancelCooldown); }
            var lo = sword != null ? sword.Loadout : null;
            if (lo != null) lo.CancelSpecial();
        }

        void FixedUpdate()
        {
            if (!IsServer) return;
            ServerWaveStep();
            if (slamImpactAt < 0f) return;
            // the host checks the stillness too (a client that does not cancel by itself is still stopped)
            if (!Alive || MatchOver || sword == null || !sword.SwordOut.Value || Flat(transform.position - slamStartPos).magnitude > slamHostDrift
                || Mathf.Abs(transform.position.y - slamStartPos.y) > 0.9f)
            {
                if (Alive && !MatchOver) ServerCancelSlam(); else { slamImpactAt = -1f; SlamCancelVisualRpc(); }
                return;
            }
            if (Time.time < slamImpactAt) return;
            slamImpactAt = -1f;
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 at = transform.position + fwd * 1.3f;
            int queued = 0;
            // 2026-12-12 roulette "Espada definitiva": reach, push, damage and block damage x4 (the ring grows twice as fast)
            float f = SlamFactor; if (f > 1f) UltimateSlams++;
            float wRadius = waveRadius * f, wSpeed = waveSpeed * (f > 1f ? 2f : 1f), dRadius = slamRadius * f, height = 2.5f * (f > 1f ? 2f : 1f);
            foreach (var other in FindObjectsByType<NetHealth>(FindObjectsSortMode.None))
            {
                if (other == health || !other.IsSpawned || other.Dead.Value) continue;
                var oid = other.GetComponent<PlayerIdentity>();
                if (identity != null && oid != null && oid.Team == identity.Team) continue;
                Vector3 d = other.transform.position - at; float dist = Flat(d).magnitude;
                if (dist > wRadius || Mathf.Abs(d.y) > height) continue;
                float k = dist / wRadius;
                Vector3 away = Flat(d); away = away.sqrMagnitude > 0.01f ? away.normalized : fwd;
                waveHits.Add(new WaveHit
                {
                    Target = other, At = Time.time + dist / wSpeed,
                    Push = (away * Mathf.Lerp(wavePushNear, wavePushFar, k) + Vector3.up * wavePushUp) * f,
                    Damage = dist <= dRadius ? slamDamage * f * (1f - 0.5f * dist / dRadius) : 0f,
                });
                queued++;
            }
            var ex = FindAnyObjectByType<ExplosionSystem>();
            if (ex != null) ex.ApplyStructureDamage(at + Vector3.down * 0.3f, 1.8f * f, slamBlockDamage * f);
            SlamImpactRpc(at, wRadius, wSpeed);
            Debug.Log($"[TFNET] golpe sismico del jugador {OwnerClientId + 1} en {at:F1}: onda de {wRadius:0} m (x{f:0}), {queued} enemigos en su alcance");
        }

        /// <summary>Host: the wave reaches each enemy when its ring gets there (distance / speed): damage close, push always.</summary>
        void ServerWaveStep()
        {
            for (int i = waveHits.Count - 1; i >= 0; i--)
            {
                var h = waveHits[i];
                if (Time.time < h.At) continue;
                waveHits.RemoveAt(i);
                if (h.Target == null || !h.Target.IsSpawned || h.Target.Dead.Value || MatchOver) continue;
                if (h.Damage > 0f && h.Target.ServerApplyDamage(h.Damage, "espada", OwnerClientId, transform.position)) SlamHits++;
                if (!h.Target.Dead.Value) { h.Target.ServerKnockback(h.Push); WavePushes++; }
            }
        }

        [Rpc(SendTo.Everyone)]
        void SlamImpactRpc(Vector3 at, float radius, float speed)
        {
            slamSfx?.Stop(0.05f); slamSfx = null;
            Towerfall.Audio.Sfx.Play(radius > waveRadius + 0.1f ? "slam_ultimate" : "slam_release", at);
            if (IsOwner) ownerCharging = false;
            NetFx.Burst(at + Vector3.up * 0.2f, new Color(0.85f, 0.75f, 0.55f), 60, 7f, 0.25f);
            ShockwaveFx.Spawn(at + Vector3.up * 0.12f, radius, speed, radius > waveRadius + 0.1f ? new Color(1f, 0.45f, 0.25f, 1f) : new Color(1f, 0.85f, 0.45f, 1f));
            var cam = Camera.main;
            if (cam != null && Vector3.Distance(cam.transform.position, at) < 14f) NetFx.Shake(0.22f, 0.4f);
        }

        Camera AimCamera()
        {
            if (aimCamera != null && aimCamera.isActiveAndEnabled) return aimCamera;
            aimCamera = controller != null && controller.CameraPivot != null ? controller.CameraPivot.GetComponentInChildren<Camera>() : null;
            if (aimCamera == null || !aimCamera.isActiveAndEnabled) aimCamera = Camera.main;
            return aimCamera;
        }

        Vector3 Chest => transform.position + Vector3.up * 1.3f;

        /// <summary>Where the hook would catch: the crosshair ray, within range of the chest.</summary>
        bool TryAim(out Vector3 point)
        {
            point = default;
            var cam = AimCamera(); if (cam == null) return false;
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            // start the ray past the player's own body (third-person camera behind it)
            float skip = Vector3.Dot(Chest - ray.origin, ray.direction);
            ray.origin += ray.direction * Mathf.Max(0f, skip - 0.5f);
            if (!Physics.Raycast(ray, out var hit, hookRange + 4f, AnchorMask, QueryTriggerInteraction.Ignore)) return false;
            if ((hit.point - Chest).sqrMagnitude > hookRange * hookRange || hit.collider.transform.IsChildOf(transform)) return false;
            point = hit.point;
            return true;
        }

        /// <summary>Owner: fires the hook (same as Q). False when nothing is in range.</summary>
        public bool TryHook()
        {
            if (!LocalOwner || Hooking.Value || !TryAim(out var p)) return false;
            return StartHookAt(p);
        }

        /// <summary>Owner: hooks onto a given point (tests / bots).</summary>
        public bool StartHookAt(Vector3 p)
        {
            if (!IsOwner || controller == null || !Alive) return false;
            HookPoint.Value = p; Hooking.Value = true;
            hookStart = Time.time; HooksFired++;
            controller.BeginPull();
            return true;
        }

        void UpdateHook(Keyboard kb, bool canAct)
        {
            Vector3 to = HookPoint.Value - Chest;
            float dist = to.magnitude;
            bool anchorGone = Time.frameCount % 6 == 0 && !Physics.CheckSphere(HookPoint.Value, 0.3f, AnchorMask, QueryTriggerInteraction.Ignore);
            bool jumpOff = kb != null && (kb.spaceKey.wasPressedThisFrame || kb[hookKey].wasPressedThisFrame);
            if (!canAct || dist < 1.6f || Time.time - hookStart > hookMaxTime || anchorGone || controller.PullBlocked || jumpOff)
            {
                StopHook(jumpOff || dist < 1.6f);
                return;
            }
            // accelerate in the first moments, then full speed toward the anchor
            float speed = hookSpeed * Mathf.Clamp01(0.35f + (Time.time - hookStart) * 3f);
            controller.PullVelocity = to / dist * speed;
        }

        void StopHook(bool boost)
        {
            if (controller != null && controller.Pulling)
            {
                if (boost) controller.PullVelocity += Vector3.up * 6f;   // a little hop when letting go on purpose / arriving
                controller.EndPull();
            }
            if (IsOwner && IsSpawned && Hooking.Value) Hooking.Value = false;
            lastHookEnd = Time.time;
        }

        // ---------------------------------------------------------------- mines

        /// <summary>Owner: asks the host for a mine at the feet (same as E).</summary>
        public bool RequestMine()
        {
            if (!LocalOwner || !Alive || MatchOver) return false;
            lastMineRequest = Time.time; MinesRequested++;
            if (IsServer) ServerMine(); else MineRpc();
            return true;
        }

        [Rpc(SendTo.Server)]
        void MineRpc() => ServerMine();

        float serverLastMine = -100f;

        void ServerMine()
        {
            if (!Alive || MatchOver || Time.time - serverLastMine < MineCooldown * 0.9f) return;
            var director = NetMatchDirector.Instance;
            if (director == null) return;
            if (director.ServerPlaceMine(this)) serverLastMine = Time.time;
        }

        /// <summary>Team of this player as a byte (0 red, 1 blue).</summary>
        public byte TeamByte => identity != null ? (byte)identity.Team : (byte)0;
    }
}
