using Towerfall.Destruction;
using Towerfall.Multiplayer;
using Towerfall.Player;
using UnityEngine;

namespace Towerfall.Combat
{
    /// <summary>
    /// Explosion entry point: block damage (through the authority), player knockback and the
    /// visual flash. Players take no damage in this prototype.
    /// </summary>
    public sealed class ExplosionSystem : MonoBehaviour
    {
        [SerializeField] DestructionAuthority authority;
        [SerializeField] ExplosionFx fx;
        [SerializeField] float radius = 3.5f;
        [SerializeField] float maxDamage = 130f;
        [SerializeField] float maxKnockback = 12f;

        public float Radius => radius;
        public float MaxKnockback => maxKnockback;
        public int Detonations { get; private set; }

        /// <summary>
        /// Raised after every detonation: centre, radius and impulse scale (1 = bazooka). Physical
        /// objects outside the destruction system (spawn platforms) push themselves from here.
        /// </summary>
        public event System.Action<Vector3, float, float> Detonated;

        readonly Collider[] players = new Collider[16];
        int playerMask;

        void Awake() => playerMask = LayerMask.GetMask("Player");

        public void Detonate(Vector3 center) => Detonate(center, 1f);

        /// <summary>Detonation with a custom impulse scale for physical objects (e.g. a future bomb).</summary>
        public void Detonate(Vector3 center, float impulseScale)
        {
            Detonations++;
            // Network play: only the machine with authority (offline or host) damages blocks, pushes players and
            // raises Detonated; a client only shows the effect (the results come from the host).
            if (!GameAuthority.HasAuthority)
            {
                if (fx != null) fx.Play(center, radius);
                return;
            }
            if (authority != null) authority.ApplyExplosion(center, radius, maxDamage);

            int n = Physics.OverlapSphereNonAlloc(center, radius, players, playerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var pc = players[i].GetComponentInParent<PrototypePlayerController>();
                if (pc == null) continue;
                Vector3 dir = pc.CenterOfMass - center;
                float d = dir.magnitude;
                float force = maxKnockback * (1f - d / radius);
                if (force <= 0f) continue;
                pc.AddImpulse((d < 0.01f ? Vector3.up : dir / d) * force);
            }

            Detonated?.Invoke(center, radius, impulseScale);
            if (fx != null) fx.Play(center, radius);
        }
    }
}
