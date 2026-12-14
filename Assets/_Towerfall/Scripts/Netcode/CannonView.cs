using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// One launch cannon on the roof (PF_Cannon, placed by NetCannonSystem on every machine). Shows the synchronised
    /// state: the turret turns to the aim direction and the barrel to the elevation (smoothed), the team colour on the
    /// trim and bands, a recoil and a smoke puff on every shot. 2026-12-12: it stands on a platform of slabs and, when the
    /// host moves it (support lost), it drops WITHOUT physics to its new place (the synchronised Feet) and keeps working;
    /// only when the host loses it over the void does it fall out of sight. No Rigidbody ever.
    /// </summary>
    public sealed class CannonView : MonoBehaviour
    {
        [SerializeField] Transform turret;
        [SerializeField] Transform barrel;
        [SerializeField] Renderer[] teamRenderers;
        [SerializeField] Collider body;

        public int Index { get; private set; } = -1;
        public bool Wrecked => wrecked;
        public float ShownYaw => yaw;
        public float ShownElevation => elevation;

        float yaw, elevation, recoil; int seenShots = -1; bool wrecked, gone;
        Vector3 dropFrom, dropTo; float dropStart = -1f, dropTime; int seenFalls = -1;
        public bool Dropping => dropStart >= 0f;
        Vector3 fallFrom, fallTo; float fallStart; Quaternion tiltTo;
        Renderer[] renderers;
        static MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Vector3 barrelRest;

        /// <summary>
        /// This machine's player sits in this cannon: its own barrel would cover the middle of its view (and the
        /// trajectory), so the barrel is hidden on this machine only; every other machine still shows it.
        /// </summary>
        public void SetLocalOccupant(bool inside)
        {
            if (barrel == null || wrecked) return;
            foreach (var r in barrel.GetComponentsInChildren<Renderer>(true)) r.enabled = !inside;
        }

        public static Color TeamColor(Team t) => t == Team.Blue ? new Color(0.25f, 0.5f, 1f) : new Color(1f, 0.25f, 0.2f);

        public void Init(int index)
        {
            Index = index;
            renderers = GetComponentsInChildren<Renderer>(true);
            mpb ??= new MaterialPropertyBlock();
            var spot = CannonRules.Spots[index];
            foreach (var r in teamRenderers) { if (r == null) continue; r.GetPropertyBlock(mpb); mpb.SetColor(BaseColor, TeamColor(spot.Team)); r.SetPropertyBlock(mpb); }
            yaw = spot.RestYaw; elevation = 30f;
            if (barrel != null) barrelRest = barrel.localPosition;
            Apply();
        }

        void Apply()
        {
            if (turret != null) turret.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (barrel != null) { barrel.localRotation = Quaternion.Euler(-elevation, 0f, 0f); barrel.localPosition = barrelRest + Vector3.back * (recoil * 0.45f); }
        }

        void Update()
        {
            if (Index < 0 || gone) return;
            var sys = NetCannonSystem.Instance;
            if (sys == null || !sys.Ready) return;
            var s = sys.State(Index);
            if (s.Disabled && !wrecked) StartWreck();
            if (wrecked) { UpdateWreck(); return; }
            UpdateDrop(s);
            float k = 1f - Mathf.Exp(-Time.deltaTime * 12f);
            yaw = Mathf.LerpAngle(yaw, s.YawDegrees, k);
            elevation = Mathf.Lerp(elevation, s.ElevationDegrees, k);
            if (seenShots < 0) seenShots = s.Shots;
            if (s.Shots != seenShots)
            {
                seenShots = s.Shots; recoil = 1f;
                Towerfall.Audio.Sfx.Play("cannon_fire", CannonRules.Muzzle(sys.FeetOf(Index), s.YawDegrees, s.ElevationDegrees));
                NetFx.Burst(CannonRules.Muzzle(sys.FeetOf(Index), s.YawDegrees, s.ElevationDegrees), new Color(0.85f, 0.85f, 0.82f), 34, 7f, 0.35f);
                NetFx.Shake(0.05f, 0.2f);
            }
            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 2.5f);
            CannonSounds(s);
            Apply();
        }

        /// <summary>2026-12-12: the host moved the cannon (support lost): drop to the new place, land with a puff of dust.</summary>
        void UpdateDrop(CannonState s)
        {
            if (seenFalls < 0) { seenFalls = s.Falls; if (s.Feet != Vector3.zero) transform.position = s.Feet; }
            if (s.Falls != seenFalls && s.Feet != Vector3.zero)
            {
                seenFalls = s.Falls;
                dropFrom = transform.position; dropTo = s.Feet;
                dropTime = CannonRules.FallSeconds(dropFrom.y - dropTo.y); dropStart = Time.time;
                NetFx.Burst(dropFrom + Vector3.up * 0.5f, new Color(0.6f, 0.55f, 0.5f), 30, 5f, 0.4f);
                Drops++;
            }
            if (dropStart < 0f) return;
            float u = Mathf.Clamp01((Time.time - dropStart) / dropTime);
            transform.position = Vector3.Lerp(dropFrom, dropTo, u * u);
            if (u >= 1f)
            {
                dropStart = -1f; transform.position = dropTo;
                Towerfall.Audio.Sfx.Play("cannon_drop", dropTo);
                NetFx.Burst(dropTo + Vector3.up * 0.3f, new Color(0.6f, 0.55f, 0.5f), 36, 5f, 0.4f);
                if (Camera.main != null && Vector3.Distance(Camera.main.transform.position, dropTo) < 20f) NetFx.Shake(0.12f, 0.3f);
            }
        }
        public int Drops { get; private set; }

        // 2026-12-13 audio: someone climbs in, the turret grinds while it turns, the power clicks
        ulong seenOccupant = ulong.MaxValue; float lastYaw, lastElev; byte lastPower; bool soundInit; float turning;
        Towerfall.Audio.SfxHandle turnSfx;
        void CannonSounds(CannonState s)
        {
            if (!soundInit) { soundInit = true; seenOccupant = s.Occupant; lastYaw = yaw; lastElev = elevation; lastPower = s.Power; return; }
            if (s.Occupant != seenOccupant) { if (s.Occupant != NetCannonSystem.NoOccupant) Towerfall.Audio.Sfx.Play("cannon_enter", transform.position + Vector3.up * 2f); seenOccupant = s.Occupant; }
            float rate = (Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) + Mathf.Abs(elevation - lastElev)) / Mathf.Max(Time.deltaTime, 1e-4f);
            lastYaw = yaw; lastElev = elevation;
            turning = Mathf.Lerp(turning, Mathf.Clamp01((rate - 4f) / 60f), 0.2f);
            if (turning > 0.08f && !(turnSfx?.Playing ?? false)) turnSfx = Towerfall.Audio.Sfx.Loop("cannon_turn", transform);
            if (turnSfx != null && turnSfx.Playing) { if (turning < 0.04f) { turnSfx.Stop(0.15f); turnSfx = null; } else turnSfx.SetVolume(turning); }
            if (s.Power != lastPower) { lastPower = s.Power; Towerfall.Audio.Sfx.Play("cannon_power", transform.position + Vector3.up * 2f); }
        }
        void OnDisable() { turnSfx?.Stop(0f); turnSfx = null; }

        void StartWreck()
        {
            wrecked = true;
            if (body != null) body.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            fallFrom = transform.position;
            bool hit = false;                                     // 2026-12-12: only a cannon lost over the void is wrecked
            fallTo = fallFrom + Vector3.down * 60f;
            gone = false;
            fallStart = Time.time;
            tiltTo = Quaternion.Euler(18f, 0f, Index % 2 == 0 ? 14f : -14f) * transform.rotation;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in renderers) { if (r == null) continue; r.GetPropertyBlock(mpb); var c = r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColor) ? r.sharedMaterial.GetColor(BaseColor) : Color.grey; mpb.SetColor(BaseColor, c * 0.35f); r.SetPropertyBlock(mpb); }
            NetFx.Burst(fallFrom + Vector3.up * 0.5f, new Color(0.6f, 0.55f, 0.5f), 40, 5f, 0.4f);
            if (!hit) Debug.Log($"[TFNET] canon {Index}: cae al vacio");
        }

        void UpdateWreck()
        {
            float t = Time.time - fallStart, dur = Mathf.Max(0.4f, Mathf.Sqrt(2f * Mathf.Max(0.1f, fallFrom.y - fallTo.y) / 20f));
            float u = Mathf.Clamp01(t / dur);
            transform.position = Vector3.Lerp(fallFrom, fallTo, u * u);
            transform.rotation = Quaternion.Slerp(Quaternion.identity, tiltTo, u);
            if (u >= 1f)
            {
                if (fallTo.y < -40f || fallFrom.y - fallTo.y > 59f) foreach (var r in renderers) if (r != null) r.enabled = false;   // into the void
                else NetFx.Burst(fallTo + Vector3.up * 0.3f, new Color(0.6f, 0.55f, 0.5f), 24, 4f, 0.35f);
                gone = true;
                enabled = false;
            }
        }
    }
}
