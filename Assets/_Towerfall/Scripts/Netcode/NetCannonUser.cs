using Towerfall.Multiplayer;
using Towerfall.Player;
using Towerfall.Weapons;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Netcode
{
    /// <summary>
    /// The player side of the launch cannons (2026-12-12), on PF_NetPlayer.
    /// Owner: T near a cannon of its own team asks the host to enter; once the host lists it as the occupant the player
    /// sits behind the breech (PrototypePlayerController.Seated: the view keeps working and aims the cannon), the bazooka
    /// and the weapon input step aside, abilities and bombs wait (ControlLocked). Mouse = direction and elevation,
    /// wheel or W / S = power, left click = fire, T or Space = leave. The aim goes to the host 10 times per second; the
    /// shot is validated by the host, which answers with the exact start and velocity (Launch): the owner flies
    /// (Launched) and the other machines see it through the usual NetworkTransform. A trajectory preview (only for the
    /// occupant) draws the same parabola as the flight and ends where it would hit something.
    /// Every machine: the body of a player inside a cannon is hidden (its renderers, restored exactly when it leaves).
    /// </summary>
    public sealed class NetCannonUser : NetworkBehaviour
    {
        [SerializeField] Key enterKey = Key.T;
        public const float AimSendInterval = 0.1f, PreviewInterval = 0.05f, PowerPerSecond = 0.6f, SeatBehind = 1.3f;

        PrototypePlayerController controller; NetHealth health; PlayerIdentity identity; Bazooka bazooka;
        ILocalInputConsumer[] inputConsumers;                 // weapon loadout (sword attacks, weapon switch)

        /// <summary>Cannon this machine shows the player in (-1 none).</summary>
        public int SeatedIn { get; private set; } = -1;
        /// <summary>Owner: cannon of its own team within reach and usable (-1 none), and what else is near (HUD).</summary>
        public int NearIndex { get; private set; } = -1;
        public int NearEnemyIndex { get; private set; } = -1;
        public int NearDisabledIndex { get; private set; } = -1;
        public float Power { get; private set; } = CannonRules.DefaultPower;
        public float AimYaw { get; private set; }
        public float AimElevation { get; private set; } = 30f;
        public string LastRefusal { get; private set; } = "";
        public float LastRefusalTime { get; private set; } = -10f;
        /// <summary>Preview result (owner, seated): where the flight ends and whether it is a landing (true) or a hit.</summary>
        public Vector3 PreviewEnd { get; private set; }
        public bool PreviewLands { get; private set; }
        public bool PreviewOverVoid { get; private set; }
        // flight record (tests, auto test)
        public Vector3 LastPredictedLanding { get; private set; }
        public Vector3 LastLanding { get; private set; }
        public int Launches { get; private set; }

        float nextAim, nextPreview, leaveAt = -1f, launchedUntil; bool enterPending; int launchedFrom = -1;
        bool bazookaWasEnabled, loadoutWasEnabled, inputSuspended;
        float sentYaw = -999f, sentElevation = -999f, sentPower = -1f;

        // body hiding (every machine)
        readonly System.Collections.Generic.List<Renderer> hidden = new();
        bool bodyHidden; float nextHide;

        // preview (owner)
        LineRenderer line; GameObject ring, beam;
        static readonly Vector3[] previewPoints = new Vector3[121];
        static readonly RaycastHit[] castHits = new RaycastHit[8];

        public override void OnNetworkSpawn()
        {
            controller = GetComponent<PrototypePlayerController>(); health = GetComponent<NetHealth>(); identity = GetComponent<PlayerIdentity>();
            bazooka = GetComponentInChildren<Bazooka>(true);
            inputConsumers = GetComponentsInChildren<ILocalInputConsumer>(true);
            NetCannonSystem.Refused += OnRefused;
            if (controller != null) controller.LaunchEnded += OnLaunchEnded;
        }

        public override void OnNetworkDespawn()
        {
            NetCannonSystem.Refused -= OnRefused;
            if (controller != null) controller.LaunchEnded -= OnLaunchEnded;
            ResumeInput();
            ShowBody();
            if (line != null) Destroy(line.gameObject);
            if (ring != null) Destroy(ring);
            if (beam != null) Destroy(beam);
        }

        void OnRefused(string reason)
        {
            if (!IsOwner) return;
            enterPending = false;
            LastRefusal = reason; LastRefusalTime = Time.unscaledTime;
        }

        bool LocalOwner => IsOwner && (identity == null || identity.IsLocal);

        void Update()
        {
            if (!IsSpawned) return;
            var sys = NetCannonSystem.Instance;
            int occ = sys != null ? sys.IndexOf(OwnerClientId) : -1;
            if (!LocalOwner) return;
            // the launch order may arrive before the list that frees the cannon: that cannon does not count until it does
            if (launchedFrom >= 0) { if (occ != launchedFrom || Time.unscaledTime > launchedUntil) launchedFrom = -1; else occ = -1; }
            if (sys == null || !sys.Ready || controller == null) { NearIndex = NearEnemyIndex = NearDisabledIndex = -1; return; }

            // the host's list decides: inside -> seat; no longer inside -> leave (unless a launch arrived first)
            if (occ >= 0 && SeatedIn != occ) Sit(occ, sys);
            else if (occ < 0 && SeatedIn >= 0)
            {
                if (leaveAt < 0f) leaveAt = Time.unscaledTime + 0.25f;   // the launch order may arrive just after the list
                else if (Time.unscaledTime >= leaveAt) StandUp();
            }
            var kb = Keyboard.current;
            if (SeatedIn >= 0 && occ == SeatedIn) Seated(sys, kb);
            else FindNear(sys, kb);
            UpdatePreview(sys);
        }

        // ------------------------------------------------------------------ outside: find a cannon, ask to enter

        void FindNear(NetCannonSystem sys, Keyboard kb)
        {
            NearIndex = NearEnemyIndex = NearDisabledIndex = -1;
            if (controller.ControlLocked || (health != null && health.Dead.Value)) return;
            Vector3 p = transform.position; float best = float.MaxValue;
            for (int i = 0; i < CannonRules.Count; i++)
            {
                var spot = CannonRules.Spots[i]; Vector3 feet = sys.FeetOf(i);
                if (Mathf.Abs(p.y - feet.y) > 2.5f || sys.Falling(i)) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(feet.x, feet.z));
                if (d > CannonRules.EnterRange || d >= best) continue;
                best = d;
                var s = sys.State(i);
                NearIndex = NearEnemyIndex = NearDisabledIndex = -1;
                if (identity != null && spot.Team != identity.Team) NearEnemyIndex = i;
                else if (s.Disabled) NearDisabledIndex = i;
                else NearIndex = i;
            }
            if (NearIndex >= 0 && kb != null && kb[enterKey].wasPressedThisFrame && !enterPending && sys.State(NearIndex).Occupant == NetCannonSystem.NoOccupant)
            { enterPending = true; sys.RequestEnter(NearIndex); }
        }

        /// <summary>Owner, tests and auto test: asks to enter cannon <paramref name="index"/> (the host decides).</summary>
        public void RequestEnter(int index) { var sys = NetCannonSystem.Instance; if (sys != null && LocalOwner) { enterPending = true; sys.RequestEnter(index); } }
        public void RequestExit() { var sys = NetCannonSystem.Instance; if (sys != null && SeatedIn >= 0) sys.RequestExit(SeatedIn); }

        void Sit(int index, NetCannonSystem sys)
        {
            enterPending = false; leaveAt = -1f;
            var s = sys.State(index);
            AimYaw = s.YawDegrees; AimElevation = s.ElevationDegrees; Power = s.Power01;
            SeatedIn = index;
            controller.BeginSeat(SeatPoint(index, AimYaw), AimYaw, -(AimElevation - 10f));
            SuspendInput();
            if (sys.Views[index] != null) sys.Views[index].SetLocalOccupant(true);
            Debug.Log($"[TFSTAT] canon: dentro del canon {index} ({CannonRules.Spots[index].Name})");
        }

        static Vector3 SeatPoint(int index, float yaw)
        {
            Vector3 back = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            var sys = NetCannonSystem.Instance;
            Vector3 feet = sys != null ? sys.FeetOf(index) : CannonRules.Spots[index].Feet;
            return CannonRules.Mount(feet) + back * SeatBehind + Vector3.up * 0.05f;   // on the slabs (2026-12-12)
        }

        void StandUp()
        {
            int was = SeatedIn;
            ShowCannon(was);
            SeatedIn = -1; leaveAt = -1f;
            ResumeInput();
            var sysX = NetCannonSystem.Instance;
            if (controller.Seated && was >= 0 && (health == null || !health.Dead.Value)) controller.EndSeat(sysX != null ? sysX.ExitOf(was) : CannonRules.Spots[was].Exit);
            Debug.Log($"[TFSTAT] canon: fuera del canon {was}");
        }

        // ------------------------------------------------------------------ inside: aim, power, fire, leave

        void Seated(NetCannonSystem sys, Keyboard kb)
        {
            // the view aims the cannon: yaw as it is, elevation = looking up (pitch is negative upwards)
            AimYaw = Mathf.Repeat(controller.Yaw, 360f);
            AimElevation = CannonRules.ClampElevation(-controller.Pitch + 10f);
            float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            if (Mathf.Abs(wheel) > 0.01f) Power = CannonRules.ClampPower(Power + Mathf.Sign(wheel) * 0.05f);
            if (kb != null)
            {
                if (kb.wKey.isPressed) Power = CannonRules.ClampPower(Power + PowerPerSecond * Time.deltaTime);
                if (kb.sKey.isPressed) Power = CannonRules.ClampPower(Power - PowerPerSecond * Time.deltaTime);
            }
            // stay behind the breech as the barrel turns
            Vector3 seat = SeatPoint(SeatedIn, AimYaw);
            if ((transform.position - seat).sqrMagnitude > 0.0004f) controller.BeginSeat(seat, controller.Yaw, controller.Pitch);
            if (Time.unscaledTime >= nextAim && (Mathf.Abs(Mathf.DeltaAngle(AimYaw, sentYaw)) > 0.2f || Mathf.Abs(AimElevation - sentElevation) > 0.2f || Mathf.Abs(Power - sentPower) > 0.005f))
            {
                nextAim = Time.unscaledTime + AimSendInterval;
                sentYaw = AimYaw; sentElevation = AimElevation; sentPower = Power;
                sys.SendAim(SeatedIn, AimYaw, AimElevation, Power);
            }
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool fire = locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (fire) Fire();
            else if (kb != null && (kb[enterKey].wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) sys.RequestExit(SeatedIn);
        }

        /// <summary>Owner (also tests and the auto test): fire with the current aim and power.</summary>
        public void Fire()
        {
            var sys = NetCannonSystem.Instance;
            if (sys == null || SeatedIn < 0) return;
            sys.RequestFire(SeatedIn, AimYaw, AimElevation, Power);
        }

        /// <summary>Owner, tests and auto test: sets the aim (the view follows) and the power.</summary>
        public void SetAim(float yaw, float elevation, float power01)
        {
            Power = CannonRules.ClampPower(power01);
            if (controller != null) controller.SetLook(yaw, -(CannonRules.ClampElevation(elevation) - 10f));
            AimYaw = Mathf.Repeat(yaw, 360f); AimElevation = CannonRules.ClampElevation(elevation);
            sentPower = -1f;
        }

        void SuspendInput()
        {
            if (inputSuspended) return;
            inputSuspended = true;
            bazookaWasEnabled = bazooka != null && bazooka.enabled;
            if (bazooka != null) bazooka.enabled = false;
            loadoutWasEnabled = identity == null || identity.IsLocal;   // a local player has its input on (LocalPlayerControl)
            if (inputConsumers != null) foreach (var c in inputConsumers) c?.SetLocalInputEnabled(false);
        }

        void ResumeInput()
        {
            if (!inputSuspended) return;
            inputSuspended = false;
            if (bazooka != null && bazookaWasEnabled) bazooka.enabled = true;
            if (inputConsumers != null && loadoutWasEnabled) foreach (var c in inputConsumers) c?.SetLocalInputEnabled(true);
        }

        // ------------------------------------------------------------------ the host's order: fly

        /// <summary>Host: orders the owner of this player to fly from <paramref name="centre"/> at <paramref name="velocity"/>.</summary>
        public void Launch(Vector3 centre, Vector3 velocity, int index) { if (IsServer) LaunchRpc(centre, velocity, index); }

        [Rpc(SendTo.Owner)]
        void LaunchRpc(Vector3 centre, Vector3 velocity, int index)
        {
            if (controller == null) return;
            LastPredictedLanding = Predict(centre, velocity, controller.Gravity, out _, out _, null);
            ShowCannon(index); ShowCannon(SeatedIn);
            launchedFrom = index; launchedUntil = Time.unscaledTime + 2f;
            SeatedIn = -1; leaveAt = -1f;
            ResumeInput();
            controller.BeginLaunch(centre, velocity);
            Launches++;
            Debug.Log($"[TFSTAT] canon: lanzado desde el canon {index} a {velocity.magnitude:0.0} m/s, aterrizaje previsto {LastPredictedLanding:F1}");
        }

        static void ShowCannon(int index)
        {
            var sys = NetCannonSystem.Instance;
            if (sys != null && index >= 0 && index < sys.Views.Length && sys.Views[index] != null) sys.Views[index].SetLocalOccupant(false);
        }

        void OnLaunchEnded(PrototypePlayerController c)
        {
            if (!IsOwner) return;
            LastLanding = c.transform.position;
            string how = c.LastLaunchEnd switch { 1 => "aterriza", 2 => "choca", 3 => "tiempo maximo", 4 => "empujado por una explosion", _ => "cancelado" };
            Debug.Log($"[TFSTAT] canon: vuelo terminado ({how}) en {LastLanding:F1}, previsto {LastPredictedLanding:F1}, diferencia {Vector3.Distance(LastLanding, LastPredictedLanding):0.00} m");
        }

        // ------------------------------------------------------------------ trajectory preview (owner, seated)

        /// <summary>
        /// Feet position where a flight from <paramref name="centre"/> ends: the player capsule (1.8 m, radius 0.4) swept along the
        /// parabola until it touches something; <paramref name="lands"/> = on a floor (normal up), else a wall / ceiling;
        /// <paramref name="overVoid"/> = nothing within 8 s. Fills <paramref name="points"/> (centre path) when given.
        /// </summary>
        public static Vector3 Predict(Vector3 centre, Vector3 velocity, float gravity, out bool lands, out bool overVoid, Vector3[] points)
        {
            lands = false; overVoid = false;
            const float dt = 1f / 15f;
            Vector3 prev = centre; int count = 0;
            if (points != null) points[count++] = prev;
            int mask = ~LayerMask.GetMask("Player", "Projectile", "Trigger");
            for (float t = dt; t <= CannonRules.MaxFlightSeconds; t += dt)
            {
                Vector3 p = CannonRules.Position(centre, velocity, gravity, t);
                Vector3 d = p - prev; float len = d.magnitude;
                if (len > 1e-4f)
                {
                    // the whole body (capsule 1.8 m, radius 0.4), not only its centre: low shots clip parapets with the feet
                    int n = Physics.CapsuleCastNonAlloc(prev + Vector3.up * CapsuleHalf, prev - Vector3.up * CapsuleHalf, 0.4f, d / len, castHits, len, mask, QueryTriggerInteraction.Ignore);
                    float bestDist = float.MaxValue; RaycastHit best = default;
                    for (int i = 0; i < n; i++) if (castHits[i].distance < bestDist && castHits[i].distance > 0f) { bestDist = castHits[i].distance; best = castHits[i]; }
                    if (bestDist < float.MaxValue)
                    {
                        Vector3 c = prev + d / len * bestDist;
                        if (points != null && count < points.Length) points[count++] = c;
                        lands = best.normal.y > 0.6f;
                        previewCount = count;
                        return c - Vector3.up * CannonRules.BodyCentre;
                    }
                }
                if (points != null && count < points.Length) points[count++] = p;
                prev = p;
                if (p.y < -40f) break;
            }
            overVoid = true;
            previewCount = count;
            return prev - Vector3.up * CannonRules.BodyCentre;
        }
        static int previewCount;
        const float CapsuleHalf = CannonRules.BodyCentre - 0.4f;   // centre to the centre of the bottom / top spheres

        void UpdatePreview(NetCannonSystem sys)
        {
            bool on = SeatedIn >= 0;
            if (!on) { if (line != null && line.enabled) { line.enabled = false; ring.SetActive(false); beam.SetActive(false); } return; }
            if (line == null)
            {
                var go = new GameObject("CannonTrajectory");
                line = go.AddComponent<LineRenderer>();
                line.widthMultiplier = 0.3f; line.numCapVertices = 2; line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.textureMode = LineTextureMode.Tile;
                var lib = NetFx.Lib; if (lib != null) line.sharedMaterial = lib.additive;
                ring = NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.glow : null, Color.green, null, Vector3.zero, new Vector3(2f, 0.03f, 2f));
                ring.name = "CannonImpactRing";
                // a tall beam over the impact point: seen from the cannon even 150 m away, where the ring is tiny
                beam = NetFx.Shape(PrimitiveType.Cylinder, lib != null ? lib.glow : null, Color.green, null, Vector3.zero, new Vector3(0.45f, 8f, 0.45f));
                beam.name = "CannonImpactBeam";
            }
            if (Time.unscaledTime < nextPreview && line.enabled) return;
            nextPreview = Time.unscaledTime + PreviewInterval;
            Vector3 start = CannonRules.LaunchCentre(sys.FeetOf(SeatedIn), AimYaw, AimElevation), v = CannonRules.Velocity(AimYaw, AimElevation, Power);
            PreviewEnd = Predict(start, v, controller.Gravity, out bool lands, out bool overVoid, previewPoints);
            PreviewLands = lands; PreviewOverVoid = overVoid;
            line.positionCount = previewCount;
            for (int i = 0; i < previewCount; i++) line.SetPosition(i, previewPoints[i]);
            Color c = overVoid ? new Color(1f, 0.25f, 0.2f) : lands ? new Color(0.35f, 1f, 0.4f) : new Color(1f, 0.6f, 0.15f);
            line.startColor = new Color(c.r, c.g, c.b, 0.5f); line.endColor = new Color(c.r, c.g, c.b, 1f);
            line.enabled = true;
            ring.SetActive(!overVoid);
            ring.transform.position = PreviewEnd + Vector3.up * 0.05f;
            NetFx.Tint(ring.GetComponent<Renderer>(), c);
            beam.SetActive(!overVoid);
            beam.transform.position = PreviewEnd + Vector3.up * 8f;
            NetFx.Tint(beam.GetComponent<Renderer>(), c);
        }

        // ------------------------------------------------------------------ every machine: hide the body inside a cannon

        void LateUpdate()
        {
            if (!IsSpawned) return;
            var sys = NetCannonSystem.Instance;
            bool inside = sys != null && sys.IndexOf(OwnerClientId) >= 0;
            if (inside && (!bodyHidden || Time.unscaledTime >= nextHide)) { nextHide = Time.unscaledTime + 0.25f; HideBody(); }
            else if (!inside && bodyHidden) ShowBody();
        }

        void HideBody()
        {
            bodyHidden = true;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.enabled && r != line) { r.enabled = false; hidden.Add(r); }
        }

        void ShowBody()
        {
            if (!bodyHidden) return;
            bodyHidden = false;
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
        }
    }
}
