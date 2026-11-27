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

        void Awake()
        {
            items = new Item[capacity];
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
                it.T.localScale = Vector3.one * Mathf.Lerp(0.3f, it.Size * 0.9f, Mathf.Sqrt(k));
                it.Light.intensity = 6f * (1f - k);
            }
        }
    }
}
