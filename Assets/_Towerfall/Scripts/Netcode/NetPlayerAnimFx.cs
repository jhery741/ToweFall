using Towerfall.Multiplayer;
using Towerfall.Player;
using Towerfall.Player.Visual;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Action animations of a network player, on every machine, from synced state only (no extra network traffic).
    ///
    /// Tripo preset clips (TripoKnight_Anims.fbx, humanoid retarget; layers built by TripoAnimationsBuilder):
    ///   layer TF_Legs (legs only, the arms keep holding the weapon): TF_Jump while airborne (no landing clip since 2026-12-12);
    ///   layer TF_Full (whole body): TF_HitHead / TF_HitBody when NetHealth.HitsTaken grows, TF_Death during the death fall
    ///   (NetHealth.DeathFallTime, then the body is hidden), TF_Throw when NetBombThrower.Thrown grows, TF_Hook while
    ///   NetPlayerAbilities.Hooking.
    /// The layers stay at weight 0 when nothing plays (a humanoid override layer is not pass-through). During death, throw
    /// and hook the weapon IK (BazookaHoldPose weights, the great sword grip) steps aside so it does not pull the arms.
    /// Procedural on top (late order 450): the hook arm points at the anchor, the guard raises the sword, the body pops
    /// back on respawn; sparks for respawn, death, blocks and power-ups; the rope.
    /// </summary>
    [DefaultExecutionOrder(450)]
    public sealed class NetPlayerAnimFx : NetworkBehaviour
    {
        NetHealth health; NetPlayerAbilities abilities; NetBombThrower thrower; NetPowerups powerups;
        PrototypePlayerController controller; PlayerIdentity identity;
        Animator anim; Transform visualRoot; RuntimeAnimatorController layersFor;
        Vector3 rootScale = Vector3.one;
        Transform lUpArm, lLoArm, rUpArm, rLoArm, rHand, spineBone;
        BazookaHoldPose hold; float holdRight = 1f, holdLeft = 1f; Behaviour swordGrip;
        LineRenderer rope;

        int legsLayer = -1, fullLayer = -1, guardLayer = -1; bool hasMoveSpeed;
        static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        string guardState = "Empty"; float guardLayerWeight, smoothSpeed; Vector3 lastPos; NetSword sword;
        string legsState = "Empty", fullState = "Empty";
        float legsWeight, fullWeight, airTime, hitTime = -10f, throwTime = -10f, spawnTime = -10f, hookShown, guardWeight, nextFind;
        int seenHits = -1, seenThrows = -1, seenBlocks = -1, seenGrants = -1, hitVariant;
        bool wasDead; float quakeWeight;

        public const float ThrowTime = 1.05f, HitTime = 0.7f, LandTime = 0.4f;
        public const float QuakeSwayRoll = 9.8f, QuakeSwayPitch = 7f;   // earthquake body sway, degrees
        public int FlinchesShown { get; private set; }
        public int ThrowsShown { get; private set; }
        /// <summary>Clip state currently driven on the full-body / legs layer ("Empty" when none) — for tests and probes.</summary>
        public string FullState => fullState;
        public string LegsState => legsState;
        public string GuardState => guardState;
        public float MoveSpeed => smoothSpeed;
        public bool HasTripoLayers => legsLayer >= 0 && fullLayer >= 0;
        /// <summary>How many times each Tripo clip started on this machine for this player (tests: every machine sees them).</summary>
        public readonly System.Collections.Generic.Dictionary<string, int> StatesEntered = new();

        public override void OnNetworkSpawn()
        {
            health = GetComponent<NetHealth>(); abilities = GetComponent<NetPlayerAbilities>();
            thrower = GetComponent<NetBombThrower>(); powerups = GetComponent<NetPowerups>();
            controller = GetComponent<PrototypePlayerController>(); identity = GetComponent<PlayerIdentity>(); sword = GetComponent<NetSword>();
            lastPos = transform.position;
            wasDead = health != null && health.Dead.Value;
            // the local player's camera shakes with nearby blasts and the earthquake
            if (IsOwner && (identity == null || identity.IsLocal) && controller != null && controller.CameraPivot != null)
            {
                var cam = controller.CameraPivot.GetComponentInChildren<Camera>(true);
                if (cam != null && cam.GetComponent<CameraShaker>() == null) cam.gameObject.AddComponent<CameraShaker>();
            }
        }

        public override void OnNetworkDespawn()
        {
            SetIkMode(0);
            if (visualRoot != null) visualRoot.localScale = rootScale;
            if (rope != null) Destroy(rope.gameObject);
        }

        float nextPartsSearch;
        readonly System.Collections.Generic.List<Behaviour> behaviours = new();
        static int groundMask;   // computed once (LayerMask.GetMask builds an array on every call)
        static int GroundMask => groundMask != 0 ? groundMask : (groundMask = ~LayerMask.GetMask("Player", "Projectile", "Trigger"));

        void FindRig()
        {
            if (anim == null && Time.time >= nextFind)
            {
                nextFind = Time.time + 0.5f;
                foreach (var a in GetComponentsInChildren<Animator>(true))
                {
                    if (!a.isHuman || a.avatar == null || a.GetComponentInParent<Camera>() != null) continue;   // not the first-person copies
                    anim = a; break;
                }
                if (anim == null) return;
                visualRoot = anim.transform; rootScale = visualRoot.localScale;
                lUpArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); lLoArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                rUpArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); rLoArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                spineBone = anim.GetBoneTransform(HumanBodyBones.Spine);
            }
            if (anim == null) return;
            // the sword loadout swaps the controller: find the layers again (states restart at Empty)
            if (anim.runtimeAnimatorController != layersFor)
            {
                layersFor = anim.runtimeAnimatorController;
                legsLayer = anim.GetLayerIndex("TF_Legs"); fullLayer = anim.GetLayerIndex("TF_Full"); guardLayer = anim.GetLayerIndex("TF_Guard");
                legsState = fullState = guardState = "Empty"; legsWeight = fullWeight = guardLayerWeight = 0f;
                hasMoveSpeed = false;
                foreach (var prm in anim.parameters) if (prm.nameHash == MoveSpeedHash) hasMoveSpeed = true;
            }
            // 2026-12-13 (measured: about 75 % of the match's garbage with 8 players): these parts were searched EVERY frame
            // while missing (GetComponentsInChildren allocates an array of every component of the player). Now at most twice
            // a second; they are found the same way, at most half a second later.
            if ((hold == null || swordGrip == null) && Time.time >= nextPartsSearch)
            {
                nextPartsSearch = Time.time + 0.5f;
                if (hold == null) { hold = GetComponentInChildren<BazookaHoldPose>(true); if (hold != null) { holdRight = hold.rightWeight; holdLeft = hold.leftWeight; } }
                if (swordGrip == null)
                {
                    GetComponentsInChildren(true, behaviours);
                    foreach (var b in behaviours)
                        if (b != null && b.GetType().Name == "GreatSwordGripTest") { swordGrip = b; break; }
                    behaviours.Clear();
                }
            }
        }

        void Update()
        {
            if (!IsSpawned) return;
            FindRig();
            DetectEvents();
            if (anim == null || !anim.isActiveAndEnabled) return;
            float dt = Time.deltaTime;
            bool dead = health != null && health.Dead.Value;

            // ---- legs: jump / land
            bool grounded = controller != null && controller.isActiveAndEnabled && IsOwner ? controller.IsGrounded
                : Physics.Raycast(transform.position + Vector3.up * 0.25f, Vector3.down, 0.5f, GroundMask, QueryTriggerInteraction.Ignore);
            bool hooking = abilities != null && abilities.Hooking.Value;
            airTime = grounded || hooking || dead ? 0f : airTime + dt;
            bool airborne = airTime > 0.12f;
            // 2026-12-12: no landing clip any more (it spread the legs and did not look fluid): on touching the ground the
            // air pose blends straight back into the normal locomotion (the layer weight fades out in about 0.17 s)
            string legs = dead ? "Empty" : airborne ? "TF_Jump" : "Empty";
            // a sword attack in the air wins over the (whole-body, with the sword) jump layer
            bool swordBusy = sword != null && sword.Loadout != null && sword.Loadout.Busy;
            Drive(legsLayer, ref legsState, ref legsWeight, legs, legs == "Empty" || swordBusy ? 0f : 1f, 0.12f, dt);

            // ---- real horizontal speed (every machine: from the movement it sees) for the sword walk / run blend
            Vector3 d = transform.position - lastPos; d.y = 0f; lastPos = transform.position;
            float sp = dt > 1e-4f ? d.magnitude / dt : 0f;
            smoothSpeed = Mathf.Lerp(smoothSpeed, Mathf.Min(sp, 15f), 1f - Mathf.Exp(-dt * 8f));
            if (hasMoveSpeed)
            {
                anim.SetFloat(MoveSpeedHash, smoothSpeed);
                // remote players: the sword loadout reads Speed from the local CharacterController (0 for a body moved by
                // the network), so the remote swordsman slid in Idle; here Speed comes from the movement seen (after it)
                if (!IsOwner) anim.SetFloat(SpeedHash, smoothSpeed > 1f ? 1f : 0f);
            }

            // ---- guard with the sword: Tripo AI block pose on the upper body
            bool guarding = !dead && abilities != null && abilities.Blocking.Value;
            Drive(guardLayer, ref guardState, ref guardLayerWeight, guarding ? "TF_SwordBlock" : "Empty", guarding && !swordBusy ? 1f : 0f, 0.15f, dt);

            // ---- whole body: death > hook > throw > hit
            string full = "Empty"; float target = 0f;
            float fall = health != null ? health.DeathFallProgress : -1f;
            if (dead) { full = fall >= 0f ? "TF_Death" : fullState == "TF_Death" ? "TF_Death" : "Empty"; target = full == "Empty" ? 0f : 1f; }
            else if (hooking) { full = "TF_Hook"; target = 1f; }
            else if (Time.time - throwTime < ThrowTime) { full = "TF_Throw"; target = 1f; }
            else if (Time.time - hitTime < HitTime) { full = hitVariant % 2 == 0 ? "TF_HitHead" : "TF_HitBody"; target = 0.7f; }
            Drive(fullLayer, ref fullState, ref fullWeight, full, target, full == "TF_Death" ? 0.06f : 0.1f, dt);

            // the weapon IK steps aside while the whole body acts: death releases both arms (and hides the weapon),
            // throw / hook only the right arm (the left hand keeps the bazooka); hits keep the hands on the weapon
            bool acting = fullWeight > 0.3f;
            SetIkMode(acting && fullState == "TF_Death" ? 2 : acting && (fullState == "TF_Throw" || fullState == "TF_Hook") ? 1 : 0);
        }

        /// <summary>Cross-fades a layer to a state once and moves its weight toward the target (instantly to 0 on respawn).</summary>
        void Drive(int layer, ref string current, ref float weight, string wanted, float target, float fade, float dt)
        {
            if (layer < 0) return;
            if (wanted != current && wanted != "Empty")
            {
                anim.CrossFadeInFixedTime(wanted, fade, layer, 0f);
                current = wanted;
                StatesEntered.TryGetValue(wanted, out int n); StatesEntered[wanted] = n + 1;
            }
            weight = Mathf.MoveTowards(weight, target, dt * (target > weight ? 12f : 6f));
            if (target == 0f && weight <= 0.001f && current != "Empty") { anim.Play("Empty", layer, 0f); current = "Empty"; }
            anim.SetLayerWeight(layer, weight);
        }

        int ikMode;                                                      // 0 normal, 1 right arm free, 2 both free + weapon hidden
        readonly System.Collections.Generic.List<Renderer> hiddenWeapons = new();
        void SetIkMode(int mode)
        {
            if (mode == ikMode) return;
            ikMode = mode;
            if (hold != null) { hold.rightWeight = mode >= 1 ? 0f : holdRight; hold.leftWeight = mode >= 2 ? 0f : holdLeft; }
            if (swordGrip != null) swordGrip.enabled = mode < 2;
            if (mode == 2)
            {
                foreach (var r in GetComponentsInChildren<Renderer>())
                    if (r.enabled && IsWeapon(r.transform)) { r.enabled = false; hiddenWeapons.Add(r); }
            }
            else { foreach (var r in hiddenWeapons) if (r != null) r.enabled = true; hiddenWeapons.Clear(); }
        }

        static bool IsWeapon(Transform t)
        {
            for (int i = 0; i < 4 && t != null; i++, t = t.parent)
            {
                string n = t.name;
                if (n.Contains("Bazooka") || n.Contains("Sword") || n.Contains("Pistol")) return true;
            }
            return false;
        }

        void LateUpdate()
        {
            if (!IsSpawned || anim == null) { UpdateRope(); return; }
            float dt = Time.deltaTime;
            bool dead = health != null && health.Dead.Value;
            // respawn: the body grows back from small
            float g = Mathf.Clamp01((Time.time - spawnTime) / 0.3f);
            visualRoot.localScale = rootScale * (g < 1f ? Mathf.Lerp(0.3f, 1f, 1f - (1f - g) * (1f - g)) : 1f);
            if (dead) { UpdateRope(); return; }

            // earthquake: the body sways (each player its own phase), on top of the host's shoves
            var director = NetMatchDirector.Instance;
            bool quake = director != null && director.IsSpawned && director.EventRunning && director.CurrentEvent == MatchEvent.Earthquake;
            quakeWeight = Mathf.MoveTowards(quakeWeight, quake ? 1f : 0f, dt * 3f);
            if (quakeWeight > 0.01f && spineBone != null)
            {
                float ph = OwnerClientId * 1.7f, t = Time.time;
                // 2026-12-06: +40 % (was 7 / 5 degrees)
                spineBone.rotation = Quaternion.AngleAxis(Mathf.Sin(t * 11f + ph) * QuakeSwayRoll * quakeWeight, transform.forward)
                                   * Quaternion.AngleAxis(Mathf.Sin(t * 8.3f + ph * 2f) * QuakeSwayPitch * quakeWeight, transform.right) * spineBone.rotation;
            }

            // guard: sword raised in front (procedural only when the controller has no guard clip layer)
            bool guard = guardLayer < 0 && abilities != null && abilities.Blocking.Value;
            guardWeight = Mathf.MoveTowards(guardWeight, guard ? 1f : 0f, dt * 7f);
            if (guardWeight > 0.01f)
            {
                Vector3 front = (transform.forward * 0.8f + Vector3.up * 0.55f).normalized;
                PointAt(rUpArm, rLoArm, front, guardWeight * 0.8f);
                PointAt(lUpArm, lLoArm, front, guardWeight * 0.8f);
            }
            // hook: on top of the TF_Hook pose, the arm points exactly at the anchor
            bool hooking = abilities != null && abilities.Hooking.Value;
            hookShown = Mathf.MoveTowards(hookShown, hooking ? 1f : 0f, dt * 10f);
            if (hookShown > 0.01f && rUpArm != null)
                PointAt(rUpArm, rLoArm, (abilities.HookPoint.Value - rUpArm.position).normalized, hookShown);
            UpdateRope();
        }

        /// <summary>Turns an upper arm (and straightens its forearm) toward a world direction, by weight.</summary>
        static void PointAt(Transform upper, Transform lower, Vector3 dir, float weight)
        {
            if (upper == null || lower == null || weight <= 0f) return;
            Vector3 cur = lower.position - upper.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            upper.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, dir), weight) * upper.rotation;
            if (lower.childCount > 0)
            {
                var hand = lower.GetChild(0);
                Vector3 fore = hand.position - lower.position;
                if (fore.sqrMagnitude > 1e-6f) lower.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fore, dir), weight * 0.8f) * lower.rotation;
            }
        }

        Color TeamColor => identity != null && identity.Team == Towerfall.Gameplay.Team.Blue ? new Color(0.35f, 0.6f, 1f) : new Color(1f, 0.35f, 0.28f);

        void DetectEvents()
        {
            if (health != null)
            {
                int hits = health.HitsTaken.Value;
                if (seenHits >= 0 && hits > seenHits && !health.Dead.Value) { hitTime = Time.time; hitVariant++; FlinchesShown++; }
                seenHits = hits;
                bool dead = health.Dead.Value;
                if (wasDead && !dead)
                {
                    spawnTime = Time.time;
                    NetFx.Burst(transform.position + Vector3.up * 1f, TeamColor, 50, 5f, 0.2f);
                    if (anim != null && fullLayer >= 0) { anim.Play("Empty", fullLayer, 0f); fullState = "Empty"; fullWeight = 0f; anim.SetLayerWeight(fullLayer, 0f); }
                }
                if (!wasDead && dead) NetFx.Burst(transform.position + Vector3.up * 1f, new Color(1f, 0.9f, 0.7f), 30, 4f);
                wasDead = dead;
            }
            if (thrower != null)
            {
                int t = thrower.Thrown.Value;
                if (seenThrows >= 0 && t > seenThrows) { throwTime = Time.time; ThrowsShown++; }
                seenThrows = t;
            }
            if (abilities != null)
            {
                int b = abilities.BlocksMade.Value;
                if (seenBlocks >= 0 && b > seenBlocks) NetFx.Burst(transform.position + Vector3.up * 1.3f + transform.forward * 0.6f, new Color(0.8f, 0.95f, 1f), 26, 6f, 0.15f);
                seenBlocks = b;
            }
            if (powerups != null)
            {
                int gr = powerups.GrantCount.Value;
                if (seenGrants >= 0 && gr > seenGrants)
                    NetFx.Burst(transform.position + Vector3.up * 1.2f, NetMatchDirector.PowerupColor((Powerup)powerups.LastGranted.Value), 45, 4f, 0.2f);
                seenGrants = gr;
            }
        }

        void UpdateRope()
        {
            bool on = abilities != null && abilities.Hooking.Value && (health == null || !health.Dead.Value);
            if (!on) { if (rope != null && rope.enabled) rope.enabled = false; return; }
            if (rope == null)
            {
                var go = new GameObject("HookRope");
                rope = go.AddComponent<LineRenderer>();
                rope.positionCount = 2; rope.widthMultiplier = 0.06f; rope.numCapVertices = 2;
                rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var lib = NetFx.Lib; if (lib != null) rope.sharedMaterial = lib.additive;
                rope.startColor = new Color(1f, 0.85f, 0.5f, 1f); rope.endColor = new Color(1f, 0.95f, 0.8f, 1f);
            }
            rope.enabled = true;
            Vector3 from = rHand != null ? rHand.position : transform.position + Vector3.up * 1.4f;
            rope.SetPosition(0, from);
            rope.SetPosition(1, Vector3.Lerp(from, abilities.HookPoint.Value, Mathf.Clamp01(hookShown * 1.5f)));
        }
    }
}
