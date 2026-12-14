using Towerfall.Audio;
using Towerfall.Multiplayer;
using Towerfall.Player;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Sounds of one player, on EVERY machine, from what that machine already sees of it (2026-12-13): footsteps from its
    /// real movement on the ground (never standing, airborne, seated, dead), jumps / landings / falls, hurt / death /
    /// respawn from the synchronised health, the hook (synchronised Hooking / HookPoint), the guard, the bomb throw, the
    /// sword going in / out, a remote player's power-ups (the local player's come from the HUD) and the local dizziness.
    /// Each change is seen once per machine, so nothing plays twice. Added by NetHealth when the player spawns.
    /// </summary>
    public sealed class NetPlayerAudio : MonoBehaviour
    {
        PlayerIdentity id; NetHealth health; NetPlayerAbilities ab; NetBombThrower thrower; NetPowerups pw; NetSword sword; PrototypePlayerController pc;
        Vector3 lastPos; float vy, speed, stepDist, airTime, minVy; bool grounded = true, wasDead, initialised, sliding;
        float lastHealth = -1f; bool hooking, blocking, swordOut; int thrown = -1, blocks = -1, grants = -1;
        SfxHandle reel, wind, drunk;
        public int Steps { get; private set; }
        public int Jumps { get; private set; }
        public int Landings { get; private set; }
        public bool AnyLoop => (reel?.Playing ?? false) || (wind?.Playing ?? false) || (drunk?.Playing ?? false);
        static int groundMask = -2;
        static int GroundMask => groundMask != -2 ? groundMask : groundMask = LayerMask.GetMask("Block", "Environment", "Default", "Generator", "Debris");

        void Awake()
        {
            id = GetComponent<PlayerIdentity>(); health = GetComponent<NetHealth>(); ab = GetComponent<NetPlayerAbilities>();
            thrower = GetComponent<NetBombThrower>(); pw = GetComponent<NetPowerups>(); sword = GetComponent<NetSword>(); pc = GetComponent<PrototypePlayerController>();
            lastPos = transform.position;
        }

        bool Local => id != null && id.IsLocal;

        void OnDisable() => StopLoops();
        void OnDestroy() => StopLoops();
        void StopLoops() { reel?.Stop(0f); wind?.Stop(0f); drunk?.Stop(0f); reel = wind = drunk = null; }

        float lastOuch = -10f, nextKillCheck; int kills = -1;
        /// <summary>Kill taunts this machine played for this player (tests: once per kill).</summary>
        public int Taunts { get; private set; }

        void LateUpdate()
        {
            if (health == null || !health.IsSpawned) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 pos = transform.position, d = pos - lastPos;
            bool teleport = d.sqrMagnitude > 36f;                      // respawn / cannon seat: not a movement
            lastPos = pos;
            bool dead = health.Dead.Value;
            if (!initialised) { initialised = true; wasDead = dead; lastHealth = health.Health.Value; hooking = ab != null && ab.Hooking.Value; blocking = ab != null && ab.Blocking.Value; swordOut = sword != null && sword.SwordOut.Value; thrown = thrower != null ? thrower.Thrown.Value : 0; blocks = ab != null ? ab.BlocksMade.Value : 0; grants = pw != null ? pw.GrantCount.Value : 0; return; }

            // ---- life
            if (dead != wasDead)
            {
                if (dead) { Sfx.Play("death", pos); Sfx.PlayOn("vox_death", transform); StopLoops(); }
                else { Sfx.Play("respawn", pos); Sfx.PlayOn("vox_respawn", transform); }
                wasDead = dead;
            }
            float hp = health.Health.Value;
            if (!dead && hp < lastHealth - 0.5f)
            {
                Sfx.Play("hurt", pos + Vector3.up, Mathf.Clamp(0.6f + (lastHealth - hp) / 60f, 0.6f, 1.2f));
                // 2026-12-13: the robot voice says "ouch" at most every 1.5 s (never a stream of complaints)
                if (Time.time - lastOuch > 1.5f) { lastOuch = Time.time; Sfx.PlayOn("vox_hurt", transform); }
            }
            lastHealth = hp;
            // a kill of this player (its score, synchronised): a mocking laugh where it stands
            if (Time.time >= nextKillCheck)
            {
                nextKillCheck = Time.time + 0.25f;
                var director = NetMatchDirector.Instance;
                int i = director != null && director.IsSpawned ? director.IndexOfStat(health.OwnerClientId) : -1;
                if (i >= 0)
                {
                    int k = director.Stats[i].Kills;
                    if (kills >= 0 && k > kills) { Taunts++; Sfx.PlayOn("vox_taunt", transform); }
                    kills = k;
                }
            }
            if (dead) { minVy = 0f; airTime = 0f; return; }

            // ---- movement (real displacement: same for the local player and the remote ones)
            if (!teleport)
            {
                vy = Mathf.Lerp(vy, d.y / dt, 0.5f);
                float h = new Vector2(d.x, d.z).magnitude / dt;
                speed = Mathf.Lerp(speed, h, 0.3f);
            }
            bool seated = pc != null && pc.Seated;
            bool onGround = Local && pc != null ? pc.IsGrounded : Physics.Raycast(pos + Vector3.up * 0.25f, Vector3.down, 0.45f, GroundMask, QueryTriggerInteraction.Ignore);
            if (seated) onGround = false;
            if (onGround)
            {
                if (!grounded && airTime > 0.25f)
                {
                    Landings++;
                    if (minVy < -15f) Sfx.Play("land_heavy", pos); else if (minVy < -5f) Sfx.Play("land", pos, Mathf.InverseLerp(-5f, -15f, minVy) * 0.5f + 0.5f);
                }
                grounded = true; airTime = 0f; minVy = 0f;
                if (speed > 1.2f && !teleport)
                {
                    stepDist += speed * dt;
                    float stride = speed > 6.5f ? 2.3f : 1.7f;            // longer, harder strides when running
                    if (stepDist >= stride)
                    {
                        stepDist = 0f; Steps++;
                        Sfx.Play("step", pos, speed > 6.5f ? 1f : 0.7f, speed > 6.5f ? 1.08f : 1f);
                    }
                }
                else stepDist = Mathf.Min(stepDist, 1.2f);
            }
            else
            {
                if (grounded && vy > 3.5f && !seated)
                {
                    Jumps++;
                    bool mega = vy > 16f || (pc != null && pc.JumpMultiplier >= 8f && Local);
                    Sfx.Play(mega ? "megajump" : "jump", pos, 0.9f);
                }
                grounded = false; airTime += dt; minVy = Mathf.Min(minVy, vy);
            }
            // falling fast or flying from a cannon: rushing air around the player
            bool rushing = !onGround && !seated && (vy < -14f || speed > 22f);
            if (rushing && !(wind?.Playing ?? false)) wind = Sfx.Loop("fall_wind", transform);
            if (wind != null && wind.Playing) { if (!rushing) { wind.Stop(0.3f); wind = null; } else wind.SetVolume(Mathf.Clamp01(Mathf.Max(-vy, speed) / 40f)); }

            // ---- abilities
            if (ab != null)
            {
                bool hk = ab.Hooking.Value;
                if (hk != hooking)
                {
                    hooking = hk;
                    if (hk) { Sfx.Play("hook_fire", pos + Vector3.up * 1.3f); Sfx.Play("hook_attach", ab.HookPoint.Value); reel = Sfx.Loop("hook_reel", transform); }
                    else { reel?.Stop(0.1f); reel = null; Sfx.Play("hook_release", pos + Vector3.up * 1.3f); }
                }
                bool bl = ab.Blocking.Value;
                if (bl != blocking) { blocking = bl; if (bl) Sfx.Play("guard_up", pos + Vector3.up); }
                int b = ab.BlocksMade.Value;
                if (b != blocks) { if (b > blocks) Sfx.Play("guard_block", pos + Vector3.up); blocks = b; }
            }
            if (thrower != null) { int t = thrower.Thrown.Value; if (t != thrown) { if (t > thrown) Sfx.Play("bomb_throw", pos + Vector3.up * 1.4f); thrown = t; } }
            if (sword != null) { bool so = sword.SwordOut.Value; if (so != swordOut) { swordOut = so; Sfx.Play(so ? "equip_sword" : "equip_bazooka", pos + Vector3.up * 1.2f); } }
            if (pw != null)
            {
                int g = pw.GrantCount.Value;
                if (g != grants)
                {
                    grants = g;
                    if (!Local)                                        // the local player hears its own through the HUD card
                    {
                        var p = (Powerup)pw.LastGranted.Value;
                        Sfx.Play(p switch { Powerup.Shield => "pw_shield", Powerup.Heal => "pw_heal", Powerup.Speed => "pw_speed", Powerup.Drunk or Powerup.Inverted => "pw_curse", _ => "pw_generic" }, pos + Vector3.up);
                    }
                }
            }
            // ---- local dizziness: a soft wobble, as long as the view still sways
            if (Local && pc != null)
            {
                bool dz = pc.DrunkAmount > 0.05f;
                if (dz && !(drunk?.Playing ?? false)) drunk = Sfx.Loop("drunk_loop", null, default, 0.1f, true);
                if (drunk != null && drunk.Playing) { if (!dz) { drunk.Stop(0.6f); drunk = null; } else drunk.SetVolume(pc.DrunkAmount); }
            }
            if (reel != null && reel.Playing && !hooking) { reel.Stop(0.1f); reel = null; }
        }
    }
}
