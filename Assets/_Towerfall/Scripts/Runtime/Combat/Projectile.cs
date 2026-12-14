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
        static int debrisLayer = -2;
        static int DebrisLayer => debrisLayer != -2 ? debrisLayer : debrisLayer = LayerMask.NameToLayer("Debris");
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
            // 2026-12-13 audio: every machine launches each rocket once (the shooter's own, the host's real one or a remote view)
            Towerfall.Audio.Sfx.Play("bazooka_fire", position);
            flySfx?.Stop(0f);
            flySfx = Towerfall.Audio.Sfx.Loop("rocket_fly", transform);
        }
        Towerfall.Audio.SfxHandle flySfx;
        void OnDisable() { flySfx?.Stop(0f); flySfx = null; }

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
                    // 2026-12-12: on the Debris layer only the loose structure pieces stop a rocket, never the little debris cubes
                    if (h.collider.gameObject.layer == DebrisLayer && h.collider.GetComponentInParent<Towerfall.Destruction.DetachedChunk>() == null) continue;
                    if (h.distance < best)
                    {
                        best = h.distance;
                        // distance == 0 means the sphere started overlapping: explode where we are.
                        point = h.distance > 0f ? pos + step / dist * h.distance : pos;
                    }
                }
                if (best < float.MaxValue)
                {
                    flySfx?.Stop(0f); flySfx = null;
                    Collider hitCol = null; float hb = float.MaxValue;
                    for (int k = 0; k < n; k++) if (hits[k].collider != null && hits[k].distance < hb && (owner == null || !hits[k].collider.transform.IsChildOf(owner))) { hb = hits[k].distance; hitCol = hits[k].collider; }
                    bool hitPlayer = hitCol != null && hitCol.gameObject.layer == LayerMask.NameToLayer("Player");
                    Towerfall.Audio.Sfx.Play(hitPlayer ? "rocket_hit_player" : "rocket_hit_block", point);
                    explosions.Detonate(point, 1f, owner);   // the shooter (own-structure protection, online)
                    pool.Return(this);
                    return;
                }
            }

            transform.position = pos + step;
            if (Time.time >= endTime) pool.Return(this);
        }
    }
}
