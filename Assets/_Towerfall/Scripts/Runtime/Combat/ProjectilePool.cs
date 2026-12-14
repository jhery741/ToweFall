using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.Combat
{
    /// <summary>Pre-allocated rockets (Projectile layer, no colliders, no Rigidbody).</summary>
    public sealed class ProjectilePool : MonoBehaviour
    {
        [SerializeField] ExplosionSystem explosions;
        [SerializeField] Mesh mesh;
        [SerializeField] Material material;
        [SerializeField] int capacity = 16;
        [SerializeField] float speed = 35f;
        [SerializeField] float castRadius = 0.15f;
        [SerializeField] float lifetime = 4f;
        [Tooltip("What rockets collide with. Debris is intentionally excluded.")]
        [SerializeField] LayerMask hitMask;

        readonly Stack<Projectile> free = new();
        public int Active { get; private set; }
        public LayerMask HitMask => hitMask;
        public ExplosionSystem Explosions => explosions;

        void Awake()
        {
            if (hitMask.value == 0) hitMask = LayerMask.GetMask("Block", "Generator", "Environment", "Player", "Default");
            hitMask |= LayerMask.GetMask("Debris");   // 2026-12-12: rockets also hit the pieces of a structure that lost its support
            int layer = LayerMask.NameToLayer("Projectile");
            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("Rocket") { layer = layer };
                go.transform.SetParent(transform, false);
                var body = new GameObject("Body") { layer = layer };
                body.transform.SetParent(go.transform, false);
                body.transform.localScale = new Vector3(0.15f, 0.15f, 0.5f);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = body.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var p = go.AddComponent<Projectile>();
                go.SetActive(false);
                free.Push(p);
            }
        }

        public bool Fire(Vector3 origin, Vector3 direction, Transform owner)
        {
            if (free.Count == 0) return false;
            var p = free.Pop();
            p.Launch(this, explosions, origin, direction.normalized, speed, castRadius, lifetime, hitMask, owner);
            p.gameObject.SetActive(true);
            Active++;
            return true;
        }

        internal void Return(Projectile p)
        {
            if (!p.gameObject.activeSelf) return;
            p.gameObject.SetActive(false);
            free.Push(p);
            Active--;
        }
    }
}
