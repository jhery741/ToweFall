using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.Combat
{
    /// <summary>Pooled low poly flash (emissive mesh that grows and fades) with a short light.</summary>
    public sealed class ExplosionFx : MonoBehaviour
    {
        [SerializeField] Mesh mesh;
        [SerializeField] Material material;
        [SerializeField] int capacity = 8;
        [SerializeField] float duration = 0.3f;
        [SerializeField] Color lightColor = new(1f, 0.6f, 0.25f);

        struct Item { public Transform T; public Light Light; public float Start, Size; public bool Active; }
        Item[] items;
        int next;
        // per-axis factor that brings the mesh's furthest points (its half extents, e.g. the crystal octahedron's six tips)
        // exactly to the explosion radius: the effect then shows the real radius of the blast (damage radius unchanged)
        Vector3 toRadius = Vector3.one;
        public Vector3 MeshHalfExtents { get; private set; } = Vector3.one * 0.5f;
        const float PeakAt = 0.8f;                           // fraction of the duration at which the full radius is reached

        void Awake()
        {
            items = new Item[capacity];
            if (mesh != null)
            {
                var e = mesh.bounds.extents;
                MeshHalfExtents = e;
                toRadius = new Vector3(e.x > 1e-4f ? 1f / e.x : 1f, e.y > 1e-4f ? 1f / e.y : 1f, e.z > 1e-4f ? 1f / e.z : 1f);
            }
            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("ExplosionFx");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = lightColor;
                light.shadows = LightShadows.None;
                go.SetActive(false);
                items[i] = new Item { T = go.transform, Light = light };
            }
        }

        public void Play(Vector3 position, float radius)
        {
            ref var it = ref items[next];
            next = (next + 1) % capacity;
            it.T.SetPositionAndRotation(position, Random.rotation);
            it.Start = Time.time;
            it.Size = radius;
            it.Light.range = radius * 3f;
            it.Active = true;
            it.T.gameObject.SetActive(true);
        }

        void Update()
        {
            for (int i = 0; i < items.Length; i++)
            {
                ref var it = ref items[i];
                if (!it.Active) continue;
                float k = (Time.time - it.Start) / duration;
                if (k >= 1f)
                {
                    it.Active = false;
                    it.T.gameObject.SetActive(false);
                    continue;
                }
                // grows quickly to the explosion radius (reached at 80 % of the duration), its tips touching the radius
                float g = Mathf.Sqrt(Mathf.Clamp01(k / PeakAt));
                it.T.localScale = Vector3.Lerp(Vector3.one * 0.3f, toRadius * it.Size, g);
                it.Light.intensity = 6f * (1f - k);
            }
        }
    }
}
