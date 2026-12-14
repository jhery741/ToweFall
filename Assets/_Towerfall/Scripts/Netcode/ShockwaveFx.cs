using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Visual of the sword's shock wave (2026-12-12): two flat rings on the ground that grow from the blade's impact point
    /// to the wave radius at the wave speed (the same numbers the host uses to push), fading out. Pure visual, no colliders,
    /// destroys itself. Uses the shared additive material of NetFxLibrary (no extra shader in the build).
    /// </summary>
    public sealed class ShockwaveFx : MonoBehaviour
    {
        const int Points = 56;
        LineRenderer outer, inner;
        float radius, speed, age;
        Color color;
        float Life => radius / Mathf.Max(0.1f, speed) + 0.4f;   // grows to the radius, then fades out in place

        public static void Spawn(Vector3 centre, float radius, float speed, Color color)
        {
            var go = new GameObject("TF_Shockwave");
            go.transform.position = centre;
            var fx = go.AddComponent<ShockwaveFx>();
            fx.radius = radius; fx.speed = speed; fx.color = color;
            fx.outer = fx.Ring("Outer", 0.55f);
            fx.inner = fx.Ring("Inner", 0.25f);
            fx.Draw();
        }

        LineRenderer Ring(string name, float width)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false; lr.loop = true; lr.positionCount = Points; lr.widthMultiplier = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.alignment = LineAlignment.TransformZ;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);     // lies flat on the ground
            var lib = NetFx.Lib; if (lib != null) lr.sharedMaterial = lib.additive;
            return lr;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age > Life) { Destroy(gameObject); return; }
            Draw();
        }

        void Draw()
        {
            float r = Mathf.Min(radius, Mathf.Max(0.3f, age * speed));
            float fade = 1f - Mathf.Clamp01(age / Life);
            Set(outer, r, fade);
            Set(inner, r * 0.72f, fade * 0.7f);
        }

        void Set(LineRenderer lr, float r, float alpha)
        {
            if (lr == null) return;
            for (int i = 0; i < Points; i++)
            {
                float a = i * Mathf.PI * 2f / Points;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));   // local XY = world XZ (rotated 90 on X)
            }
            var c = new Color(color.r, color.g, color.b, alpha);
            lr.startColor = c; lr.endColor = c;
        }
    }
}
