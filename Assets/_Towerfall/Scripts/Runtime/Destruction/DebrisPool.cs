using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.Destruction
{
    /// <summary>
    /// Pre-allocated pool of small cosmetic debris cubes (Debris layer). When every slot is in
    /// use the oldest one is recycled, so the cost is bounded.
    /// </summary>
    public sealed class DebrisPool : MonoBehaviour
    {
        [SerializeField] Mesh mesh;
        [SerializeField] int capacity = 200;
        [SerializeField] float lifetime = 3.5f;
        [SerializeField] float shrinkTime = 0.5f;
        [SerializeField] Vector2 sizeRange = new(0.3f, 0.4f);
        [SerializeField] float impulse = 6f;

        struct Item
        {
            public GameObject Go;
            public Transform T;
            public Rigidbody Rb;
            public MeshRenderer Renderer;
            public float EndTime, Size;
            public bool Active;
        }

        Item[] items;
        int next;

        public int ActiveCount { get; private set; }
        public int Capacity => capacity;

        void Awake()
        {
            int layer = LayerMask.NameToLayer("Debris");
            if (mesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            items = new Item[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("Debris") { layer = layer };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.2f;
                go.SetActive(false);
                items[i] = new Item { Go = go, T = go.transform, Rb = rb, Renderer = mr };
            }
        }

        public void Spawn(Vector3 center, Material material, int count, Vector3 explosionCenter)
        {
            for (int k = 0; k < count; k++)
            {
                ref var it = ref items[next];
                next = (next + 1) % capacity;
                if (!it.Active) ActiveCount++;

                it.Size = Random.Range(sizeRange.x, sizeRange.y);
                it.T.SetPositionAndRotation(center + Random.insideUnitSphere * 0.3f, Random.rotation);
                it.T.localScale = Vector3.one * it.Size;
                it.Renderer.sharedMaterial = material;
                it.EndTime = Time.time + lifetime * Random.Range(0.85f, 1.15f);
                it.Active = true;
                it.Go.SetActive(true);

                Vector3 dir = center - explosionCenter;
                dir = dir.sqrMagnitude < 0.0001f ? Random.onUnitSphere : dir.normalized;
                it.Rb.linearVelocity = (dir + Random.insideUnitSphere * 0.5f) * impulse + Vector3.up * 2f;
                it.Rb.angularVelocity = Random.insideUnitSphere * 10f;
            }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = 0; i < items.Length; i++)
            {
                ref var it = ref items[i];
                if (!it.Active) continue;
                float left = it.EndTime - now;
                if (left <= 0f)
                {
                    it.Active = false;
                    it.Go.SetActive(false);
                    ActiveCount--;
                }
                else if (left < shrinkTime)
                {
                    it.T.localScale = Vector3.one * (it.Size * left / shrinkTime);
                }
            }
        }
    }
}
