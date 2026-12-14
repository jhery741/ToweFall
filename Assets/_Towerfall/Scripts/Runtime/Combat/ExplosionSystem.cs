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
        /// <summary>Radius of the last explosion on this machine (the one given to the effect).</summary>
        public float LastRadius { get; private set; }
        /// <summary>Radius of structure damage of the last explosion (= LastRadius except for bombs, x3 since 2026-12-09).</summary>
        public float LastStructureRadius { get; private set; }
        /// <summary>Authority: pieces damaged by the last explosion.</summary>
        public int LastStructureHits { get; private set; }

        /// <summary>
        /// Raised after every detonation: centre, radius and impulse scale (1 = bazooka). Physical
        /// objects outside the destruction system (spawn platforms) push themselves from here.
        /// </summary>
        public event System.Action<Vector3, float, float> Detonated;

        readonly Collider[] players = new Collider[16];
        int playerMask;

        void Awake() => playerMask = LayerMask.GetMask("Player");

        /// <summary>
        /// Online matches: a team's explosions do not damage its own structure (its island region). Off by default, so
        /// offline labs are unchanged; NetGameFlow turns it on for the online match.
        /// </summary>
        public static bool ProtectOwnStructure;

        /// <summary>Optional: radius factor of an explosion from its cause (power-ups). Null or no cause = 1.</summary>
        public static System.Func<Transform, float> RadiusMultiplier;

        public void Detonate(Vector3 center) => Detonate(center, 1f);

        /// <summary>Detonation with a custom impulse scale for physical objects (e.g. a future bomb).</summary>
        public void Detonate(Vector3 center, float impulseScale) => Detonate(center, impulseScale, null);

        /// <summary>
        /// Detonation caused by <paramref name="instigator"/> (the shooter's root, may be null). Only used to spare the
        /// shooter's own structure when <see cref="ProtectOwnStructure"/> is on; power, radius and knockback are unchanged.
        /// </summary>
        public void Detonate(Vector3 center, float impulseScale, Transform instigator) =>
            Detonate(center, impulseScale, instigator, radius, maxDamage);   // rockets: the configured radius and damage

        /// <summary>
        /// Same explosion with its own radius and block damage (the bomb, which is stronger than a rocket). Everything else
        /// is shared: block damage through the authority (own structure spared), player knockback, Detonated (player
        /// health, spawn platforms and any physical object push themselves from it) and the effect.
        /// </summary>
        public void Detonate(Vector3 center, float impulseScale, Transform instigator, float blastRadius, float blockDamage)
            => Detonate(center, impulseScale, instigator, blastRadius, blockDamage, PushKind.Rocket);

        /// <summary>Same, declaring which kind of explosion it is: that alone decides its player push (no shared multiplier).</summary>
        public void Detonate(Vector3 center, float impulseScale, Transform instigator, float blastRadius, float blockDamage, PushKind push)
            => Detonate(center, impulseScale, instigator, blastRadius, blockDamage, push, 1f);

        /// <summary>
        /// Same, with the radius of STRUCTURE damage scaled by <paramref name="structureRadiusScale"/> (2026-12-09: bombs x3).
        /// Only the blocks reached change: players (push, damage through Exploded / Detonated), the effect and LastRadius
        /// keep <paramref name="blastRadius"/>. 1 = every other explosion, unchanged.
        /// </summary>
        public void Detonate(Vector3 center, float impulseScale, Transform instigator, float blastRadius, float blockDamage, PushKind push, float structureRadiusScale)
        {
            // power-up "bigger blast": decided by the cause, at the moment of the explosion (1 without it)
            float radius = blastRadius * (RadiusMultiplier != null && instigator != null ? Mathf.Max(0.01f, RadiusMultiplier(instigator)) : 1f);
            float maxDamage = blockDamage * StructureDamageMultiplier;   // block destruction only (player health is NetHealth's)
            LastRadius = radius;                                   // the radius used (damage on the host, effect everywhere)
            LastStructureRadius = radius * Mathf.Max(0f, structureRadiusScale);
            Detonations++;
            // Network play: only the machine with authority (offline or host) damages blocks, pushes players and
            // raises Detonated; a client only shows the effect (the results come from the host).
            if (!GameAuthority.HasAuthority)
            {
                { if (fx != null) fx.Play(center, radius); EffectShown?.Invoke(center, radius); RaiseKind(center, radius, EffectKindHint); }
                return;
            }
            LastStructureHits = authority != null ? authority.ApplyExplosion(center, LastStructureRadius, maxDamage, ProtectedRegionOf(instigator)) : 0;

            int n = Physics.OverlapSphereNonAlloc(center, radius, players, playerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var pc = players[i].GetComponentInParent<PrototypePlayerController>();
                if (pc == null) continue;
                Vector3 dir = pc.CenterOfMass - center;
                float d = dir.magnitude;
                Vector3 v = ExplosionPush.Velocity(push, dir, radius, maxKnockback);
                if (v == Vector3.zero) continue;
                pc.AddImpulse(v);
            }

            CurrentInstigator = instigator;                        // who caused it, readable by Detonated listeners (kill credit)
            try
            {
                Detonated?.Invoke(center, radius, impulseScale);
                Exploded?.Invoke(new ExplosionInfo { Center = center, Radius = radius, ImpulseScale = impulseScale, Push = push, Instigator = instigator, MaxKnockback = maxKnockback });
            }
            finally { CurrentInstigator = null; }
            { if (fx != null) fx.Play(center, radius); EffectShown?.Invoke(center, radius); RaiseKind(center, radius, push); }
        }

        /// <summary>Cause (shooter / dropper root) of the explosion being raised through <see cref="Detonated"/>; null otherwise.</summary>
        public static Transform CurrentInstigator { get; private set; }

        /// <summary>Block destruction of every explosion (rockets, bombs, mines, meteors): +35 % (2026-12-05). Players not affected.</summary>
        public const float StructureDamageMultiplier = 1.35f;

        // Blast push by distance (2026-12-05): about three times the old linear push up to 2 m, easing back to the old
        // value between 2 m and 3.2 m (at 3 m it is already much weaker), the old one beyond. Safety caps on the result.
        public const float NearDistance = 2f, FadeEndDistance = 3.2f, NearFactor = 3f, MaxHorizontalPush = 24f, MaxVerticalPush = 9f;

        /// <summary>Factor on the old linear push at a distance d: 3 up to 2 m, smooth down to 1 at 3.2 m.</summary>
        public static float PushFactor(float d)
        {
            if (d <= NearDistance) return NearFactor;
            if (d >= FadeEndDistance) return 1f;
            float t = (d - NearDistance) / (FadeEndDistance - NearDistance);
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(NearFactor, 1f, t);
        }

        /// <summary>
        /// Velocity change of the distance CURVE (x3 up to 2 m, easing to x1 at 3.2 m) times <paramref name="scale"/>, with
        /// safety caps that grow with the scale (at most x1.5). Bombs (scale 3), mines and meteors (scale 1) use it through
        /// <see cref="ExplosionPush"/>; rockets use the original linear push instead.
        /// </summary>
        public static Vector3 KnockbackVelocity(Vector3 offset, float radius, float maxKnockback, float scale)
        {
            float d = offset.magnitude;
            if (radius <= 0f || d >= radius) return Vector3.zero;
            float speed = maxKnockback * (1f - d / radius) * PushFactor(d) * Mathf.Max(0f, scale);
            Vector3 v = (d < 0.01f ? Vector3.up : offset / d) * speed;
            float capScale = Mathf.Clamp(scale, 1f, 1.5f);
            float hCap = MaxHorizontalPush * capScale, vCap = MaxVerticalPush * capScale;
            Vector3 h = new Vector3(v.x, 0f, v.z);
            if (h.magnitude > hCap) h = h.normalized * hCap;
            return new Vector3(h.x, Mathf.Clamp(v.y, -vCap, vCap), h.z);
        }

        /// <summary>Authority machine: every explosion with its kind (player pushes read it from here).</summary>
        public event System.Action<ExplosionInfo> Exploded;

        /// <summary>Any machine: an explosion effect was shown here (camera shake listens to it).</summary>
        public static event System.Action<Vector3, float> EffectShown;
        /// <summary>2026-12-13 (audio): the same, with the explosion's kind (the authority knows it; a client is told by its caller).</summary>
        public static event System.Action<Vector3, float, PushKind> EffectShownKind;
        /// <summary>Client effect paths set this right before showing a host-decided explosion (bomb, mine, meteor); rocket otherwise.</summary>
        public static PushKind EffectKindHint = PushKind.Rocket;
        static void RaiseKind(Vector3 c, float r, PushKind k) { EffectKindHint = PushKind.Rocket; EffectShownKind?.Invoke(c, r, k); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEffectEvent() { EffectShown = null; EffectShownKind = null; EffectKindHint = PushKind.Rocket; CurrentInstigator = null; }

        /// <summary>Effect only (no damage, no push) on any machine: used for remote views of host-decided explosions.</summary>
        public void PlayEffect(Vector3 center, float radius) { { if (fx != null) fx.Play(center, radius); EffectShown?.Invoke(center, radius); RaiseKind(center, radius, EffectKindHint); } }

        /// <summary>
        /// Authority only: damages structure blocks in a sphere without effect, push or Detonated (earthquake cracks).
        /// The destruction reaches the clients like any other (DestructionAuthority -> network sync).
        /// </summary>
        public void ApplyStructureDamage(Vector3 center, float radius, float blockDamage)
        {
            if (!GameAuthority.HasAuthority || authority == null) return;
            authority.ApplyExplosion(center, radius, blockDamage, -1);
        }

        /// <summary>Region of the shooter's own structure (red team -> red island, blue -> blue island), -1 if none / off.</summary>
        static int ProtectedRegionOf(Transform instigator)
        {
            if (!ProtectOwnStructure || instigator == null) return -1;
            var id = instigator.GetComponentInParent<PlayerIdentity>();
            if (id == null) return -1;
            return id.Team == Towerfall.Gameplay.Team.Red ? StructureRegion.RedIsland : StructureRegion.BlueIsland;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ProtectOwnStructure = false; RadiusMultiplier = null; }
    }
}
