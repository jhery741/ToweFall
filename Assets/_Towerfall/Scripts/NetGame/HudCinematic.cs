using System.Collections.Generic;
using Towerfall.Audio;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Towerfall.NetGame
{
    /// <summary>
    /// End-of-match cinematic (2026-12-13, about 5 s): once the host has decided the result, every machine on its own shows
    /// the LOSING team's tower falling: a camera circles it, explosions burst on it, bricks rain down from it, dust rises and
    /// the view shakes; then the results screen appears. Purely visual and local: nothing is sent over the network, nothing
    /// is detonated (ExplosionSystem.PlayEffect is the effect only: no damage, no blocks broken, no kills, no stats), the
    /// result is already decided. The local player's movement is paused while it plays (combat is already locked by the
    /// match state). A draw has no losing tower: no cinematic. Any key / click after 1 s skips it.
    /// Afterwards the camera stays on the ruined tower, turning slowly, as the backdrop of the results (the player's own
    /// first-person view would show its knight's body over the table); the player's camera and controls come back when the
    /// match scene is left (Reset).
    /// </summary>
    public sealed class HudCinematic
    {
        public const float Length = 5f;
        public static bool Enabled = true;                 // tests that are not about it may switch it off

        public bool Active { get; private set; }
        public bool Done { get; private set; }
        /// <summary>After the cinematic: its camera stays as the backdrop of the results.</summary>
        public bool Holding => !Active && cam != null;
        public int EffectsShown { get; private set; }
        public Camera Camera => cam;

        Camera cam, playerCam; Towerfall.Player.PrototypePlayerController controller; bool controllerWas;
        ParticleSystem debris; SfxHandle rumble;
        Vector3 center; Vector3 fromDir; float t, nextBoom; bool collapsed;
        Combat.ExplosionSystem explosions;

        // the two towers (TwinTowers_Definitivo): red around z 0, blue around z -146; blocks up to y 59
        static readonly Vector3 RedTower = new(0f, 22f, 0f), BlueTower = new(0f, 22f, -146f);

        public void Reset()
        {
            End();
            Active = false; Done = false; t = 0f; EffectsShown = 0; collapsed = false;
        }

        /// <summary>Starts the cinematic for this result (false = nothing to show: a draw, switched off, no camera).</summary>
        public bool Begin(MatchResult result)
        {
            Done = true;
            if (!Enabled || result == MatchResult.Draw || result == MatchResult.None) return false;
            bool redLost = result == MatchResult.BlueWins;
            center = redLost ? RedTower : BlueTower;
            fromDir = (redLost ? Vector3.back : Vector3.forward);       // seen from the winners' side (the bridge)
            var me = PlayerRegistry.Local;
            if (me != null)
            {
                foreach (var c in me.GetComponentsInChildren<Camera>()) if (c.isActiveAndEnabled) { playerCam = c; break; }
                controller = me.GetComponent<Towerfall.Player.PrototypePlayerController>();
            }
            if (playerCam == null) playerCam = Camera.main;
            var go = new GameObject("TF_Cinematica_Final");
            cam = go.AddComponent<Camera>();
            if (playerCam != null)
            {
                cam.CopyFrom(playerCam);
                var src = playerCam.GetUniversalAdditionalCameraData(); var dst = cam.GetUniversalAdditionalCameraData();
                dst.renderPostProcessing = src.renderPostProcessing; dst.antialiasing = src.antialiasing; dst.renderShadows = src.renderShadows;
                playerCam.enabled = false;
            }
            cam.fieldOfView = 55f; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 600f);
            if (controller != null) { controllerWas = controller.enabled; controller.enabled = false; }
            explosions = Object.FindAnyObjectByType<Combat.ExplosionSystem>();
            debris = MakeDebris();
            rumble = Sfx.Loop("quake_rumble", null, default, 0.9f, true);
            Active = true; Done = false; t = 0f; nextBoom = 0.35f;
            Pose(0f);
            return true;
        }

        /// <summary>Advances the cinematic; true while it is still playing.</summary>
        public bool Tick(float dt, bool skip)
        {
            if (!Active) return false;
            t += dt;
            if (t >= Length || (skip && t > 1f)) { Finish(); return false; }
            Pose(t);
            // explosions all over the tower, faster and faster, then the collapse
            if (t >= nextBoom && t < 3.9f)
            {
                nextBoom = t + Mathf.Lerp(0.42f, 0.16f, t / 3.9f);
                var p = center + new Vector3(Random.Range(-16f, 16f), Random.Range(-8f, 30f) * (1f - t / 8f), Random.Range(-16f, 16f));
                Combat.ExplosionSystem.EffectKindHint = EffectsShown % 3 == 2 ? Combat.PushKind.Meteor : Combat.PushKind.Bomb;
                if (explosions != null) explosions.PlayEffect(p, Random.Range(3.5f, 6.5f));        // the effect only: no damage, no blocks
                EffectsShown++;
                // the listener stays with the player (maybe 150 m away): the booms are also heard here, softer, 2D
                Sfx.Play2D(EffectsShown % 3 == 0 ? "exp_meteor" : "exp_bomb", 0.45f, Random.Range(0.85f, 1.05f));
                if (EffectsShown % 4 == 1) Sfx.Play2D("quake_crack", 0.6f, Random.Range(0.9f, 1.1f));
            }
            if (debris != null)
            {
                var em = debris.emission;
                em.rateOverTime = t < 1f ? 0f : t < 3.6f ? Mathf.Lerp(40f, 140f, (t - 1f) / 2.6f) : 20f;
            }
            if (!collapsed && t >= 2.8f)
            {
                collapsed = true;
                Sfx.Play2D("collapse_big", 1f, 0.85f);
                for (int i = 0; i < 6; i++)
                    NetFx.Burst(center + new Vector3(Random.Range(-14f, 14f), -14f + Random.Range(0f, 6f), Random.Range(-14f, 14f)), new Color(0.6f, 0.56f, 0.5f), 40, 7f, 0.9f);
            }
            if (rumble != null) rumble.SetVolume(t < 3.5f ? 0.9f : Mathf.Lerp(0.9f, 0f, (t - 3.5f) / 1.5f));
            return true;
        }

        /// <summary>The cinematic is over: effects stop, the camera stays (see Hold).</summary>
        void Finish()
        {
            if (rumble != null) { rumble.Stop(0.4f); rumble = null; }
            if (debris != null) { var em = debris.emission; em.rateOverTime = 0f; }
            Active = false; Done = true; t = Mathf.Max(t, Length);
        }

        /// <summary>Results backdrop: a very slow turn around the ruins, no shake.</summary>
        public void Hold(float dt)
        {
            if (Active || cam == null) return;
            t += dt * 0.25f;
            Pose(t, calm: true);
        }

        void Pose(float time, bool calm = false)
        {
            if (cam == null) return;
            float k = time / Length;
            Vector3 side = Vector3.Cross(Vector3.up, fromDir);
            float ang = Mathf.LerpUnclamped(-28f, 14f, k) * Mathf.Deg2Rad;
            Vector3 dir = fromDir * Mathf.Cos(ang) + side * Mathf.Sin(ang);
            float kc = Mathf.Clamp01(k);
            float dist = Mathf.Lerp(78f, 62f, kc), h = Mathf.Lerp(26f, 18f, kc);
            Vector3 look = center + Vector3.up * Mathf.Lerp(12f, 2f, kc);
            float shake = calm ? 0f : time < 1f ? 0.15f : time < 3.4f ? 0.45f + 0.6f * Mathf.Sin(time * 1.3f) * 0.5f : Mathf.Lerp(0.9f, 0f, (time - 3.4f) / 1.6f);
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(time * 23f, 1.3f) - 0.5f, Mathf.PerlinNoise(2.1f, time * 23f) - 0.5f, 0f) * shake;
            cam.transform.position = center + dir * dist + Vector3.up * h;
            cam.transform.LookAt(look);
            cam.transform.position += cam.transform.right * jitter.x + cam.transform.up * jitter.y;
        }

        /// <summary>Bricks falling from the tower: cube particles in the tower's own material (visual only, no physics).</summary>
        ParticleSystem MakeDebris()
        {
            var go = new GameObject("TF_Cinematica_Escombros");
            go.transform.position = center + Vector3.up * 26f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.maxParticles = 500; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.6f);
            main.startRotation3D = true; main.gravityModifier = 2.2f;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(30f, 20f, 30f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = rot.y = rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            r.sharedMaterial = TowerMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static Material brick;
        /// <summary>Brick-coloured debris (the towers' warm brick tone), made once.</summary>
        static Material TowerMaterial()
        {
            if (brick != null) return brick;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            brick = new Material(shader) { name = "TF_Cinematica_Ladrillo", enableInstancing = true };
            brick.color = new Color(0.72f, 0.42f, 0.32f);
            if (brick.HasProperty("_Smoothness")) brick.SetFloat("_Smoothness", 0.15f);
            return brick;
        }

        void End()
        {
            if (rumble != null) { rumble.Stop(0.3f); rumble = null; }
            if (debris != null) { Object.Destroy(debris.gameObject); debris = null; }
            if (cam != null) { Object.Destroy(cam.gameObject); cam = null; }
            if (playerCam != null) { playerCam.enabled = true; playerCam = null; }
            if (controller != null) { controller.enabled = controllerWas; controller = null; }
            Active = false;
        }
    }
}
