using UnityEngine;

namespace Towerfall.Combat
{
    /// <summary>
    /// Kinematic rocket: no Rigidbody, a sphere cast per frame along its path. On impact it
    /// detonates through the ExplosionSystem. It ignores its owner and never hits debris.
    /// </summary>
    public sealed class Projectile : MonoBehaviour
    {
        ProjectilePool pool;
        ExplosionSystem explosions;
        Vector3 velocity;
        float radius, endTime;
        LayerMask mask;
        Transform owner;
        readonly RaycastHit[] hits = new RaycastHit[8];

        internal void Launch(ProjectilePool from, ExplosionSystem boom, Vector3 position, Vector3 direction,
                             float speed, float castRadius, float lifetime, LayerMask hitMask, Transform ownerRoot)
        {
            pool = from;
            explosions = boom;
            velocity = direction * speed;
            radius = castRadius;
            endTime = Time.time + lifetime;
            mask = hitMask;
            owner = ownerRoot;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        }

        void Update()
        {
            Vector3 pos = transform.position;
            Vector3 step = velocity * Time.deltaTime;
            float dist = step.magnitude;
            if (dist > 0f)
            {
                int n = Physics.SphereCastNonAlloc(pos, radius, step / dist, hits, dist, mask, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                Vector3 point = default;
                for (int i = 0; i < n; i++)
                {
                    var h = hits[i];
                    if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
                    if (h.distance < best)
                    {
                        best = h.distance;
                        // distance == 0 means the sphere started overlapping: explode where we are.
                        point = h.distance > 0f ? pos + step / dist * h.distance : pos;
                    }
                }
                if (best < float.MaxValue)
                {
                    explosions.Detonate(point);
                    pool.Return(this);
                    return;
                }
            }

            transform.position = pos + step;
            if (Time.time >= endTime) pool.Return(this);
        }
    }
}
