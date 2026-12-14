using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>Small helpers to build and play cheap visual effects at runtime (every machine, purely visual).</summary>
    public static class NetFx
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static MaterialPropertyBlock mpb;
        static ParticleSystem sparks;

        public static NetFxLibrary Lib => NetFxLibrary.Instance != null ? NetFxLibrary.Instance : Object.FindAnyObjectByType<NetFxLibrary>();

        /// <summary>Primitive without collider, with a library material tinted by a property block.</summary>
        public static GameObject Shape(PrimitiveType type, Material mat, Color color, Transform parent, Vector3 localPos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            if (Application.isPlaying) Object.Destroy(go.GetComponent<Collider>()); else Object.DestroyImmediate(go.GetComponent<Collider>());
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos; go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (mat != null) r.sharedMaterial = mat;
            Tint(r, color);
            return go;
        }

        public static void Tint(Renderer r, Color c)
        {
            if (r == null) return;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb); mpb.SetColor(BaseColor, c); r.SetPropertyBlock(mpb);
        }

        public static TrailRenderer Trail(GameObject go, Color color, float width, float time)
        {
            var t = go.AddComponent<TrailRenderer>();
            t.time = time; t.startWidth = width; t.endWidth = 0f;
            t.minVertexDistance = 0.4f;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.sharedMaterial = Lib != null ? Lib.additive : null;
            t.startColor = color; t.endColor = new Color(color.r, color.g, color.b, 0f);
            return t;
        }

        /// <summary>A burst of sparks (one shared, pooled particle system; emit is cheap).</summary>
        public static void Burst(Vector3 at, Color color, int count = 24, float speed = 6f, float size = 0.18f)
        {
            if (sparks == null) sparks = CreateSparks();
            if (sparks == null) return;
            var e = new ParticleSystem.EmitParams { position = at, startColor = color, startSize = size, applyShapeToPosition = true };
            for (int i = 0; i < count; i++)
            {
                e.velocity = Random.onUnitSphere * (speed * Random.Range(0.4f, 1f)) + Vector3.up * speed * 0.3f;
                sparks.Emit(e, 1);
            }
        }

        static ParticleSystem CreateSparks()
        {
            var lib = Lib; if (lib == null || lib.additive == null) return null;
            var go = new GameObject("NetFx_Sparks");
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.maxParticles = 600;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.gravityModifier = 1.2f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.additive; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        // ---------------------------------------------------------------- camera shake (local view only)

        static float shakeAmp, shakeUntil;
        /// <summary>Asks the local camera to shake (amplitude in metres, duration in seconds). Strongest request wins.</summary>
        public static void Shake(float amplitude, float duration)
        {
            if (Time.unscaledTime > shakeUntil || amplitude > shakeAmp) shakeAmp = amplitude;
            shakeUntil = Mathf.Max(shakeUntil, Time.unscaledTime + duration);
        }
        /// <summary>Current shake offset (applied by CameraShaker after the camera's own placement).</summary>
        public static Vector3 ShakeOffset()
        {
            if (Time.unscaledTime > shakeUntil) return Vector3.zero;
            float t = Time.unscaledTime * 31f;
            return new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * shakeAmp);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { sparks = null; shakeAmp = 0f; shakeUntil = 0f; }
    }
}
