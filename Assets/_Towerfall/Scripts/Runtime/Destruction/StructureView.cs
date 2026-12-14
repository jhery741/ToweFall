using UnityEngine;

namespace Towerfall.Destruction
{
    /// <summary>
    /// Presentation of destruction results. Two separate paths:
    /// - Destroyed by damage: the piece is hidden and replaced by pooled debris.
    /// - Lost support: the pieces are NOT hidden; they are moved, with their renderers, materials
    ///   and colliders, into one physics body per section, which stays in the world until it falls
    ///   below killY. Sections live on the Debris layer (they hit blocks and environment, never
    ///   players or projectiles).
    /// </summary>
    public sealed class StructureView : MonoBehaviour
    {
        [SerializeField] DebrisPool debris;
        [SerializeField, Range(0, 6)] int debrisPerPiece = 3;
        [SerializeField] int maxDebrisPerResult = 60;
        [Tooltip("Sections are removed only when they fall below this height (out of the playable area). " +
                 "Sections resting on the island or any surface stay visible indefinitely.")]
        [SerializeField] float killY = -40f;
        [Tooltip("Colliders of a falling section shrink slightly so it never starts touching the structure.")]
        [SerializeField, Range(0.9f, 1f)] float colliderShrink = 0.98f;

        public int ActiveSections { get; private set; }
        public int SectionsCreated { get; private set; }

        int debrisLayer;

        void Awake()
        {
            debrisLayer = LayerMask.NameToLayer("Debris");
            if (debrisLayer < 0) Debug.LogError("[Towerfall] Layer 'Debris' is missing.");
        }

        // ------------------------------------------------------------------ 2026-12-12: explosions break loose pieces
        // A section that lost its support (and the pieces lying on the ground after it fell) is no longer part of the
        // destruction graph, so the explosions did not touch it. Now every explosion shown on this machine (rockets, bombs,
        // mines, meteors; host and clients alike, the sections are local physics on every machine) breaks the loose pieces
        // inside its radius into debris, exactly like a destroyed block; a section left without pieces ends.

        void OnEnable() => Towerfall.Combat.ExplosionSystem.EffectShown += OnExplosionShown;
        void OnDisable() => Towerfall.Combat.ExplosionSystem.EffectShown -= OnExplosionShown;
        void OnExplosionShown(Vector3 center, float radius) => BreakLoose(center, radius);

        readonly Collider[] looseHits = new Collider[512];
        public int LoosePiecesBroken { get; private set; }

        /// <summary>Breaks the pieces of detached sections inside the sphere; returns how many.</summary>
        public int BreakLoose(Vector3 center, float radius)
        {
            if (debrisLayer < 0 || radius <= 0f) return 0;
            int n = Physics.OverlapSphereNonAlloc(center, radius, looseHits, 1 << debrisLayer, QueryTriggerInteraction.Ignore);
            int broken = 0, budget = maxDebrisPerResult;
            for (int i = 0; i < n; i++)
            {
                var c = looseHits[i];
                if (c == null || !c.enabled) continue;
                var chunk = c.GetComponentInParent<DetachedChunk>();
                if (chunk == null) continue;                                       // the pooled debris cubes are not pieces
                Transform piece = c.transform;
                while (piece.parent != null && piece.parent != chunk.transform) piece = piece.parent;
                if (!piece.gameObject.activeSelf) continue;
                var r = piece.GetComponentInChildren<Renderer>();
                if (debris != null && budget > 0 && r != null)
                {
                    int k = Mathf.Min(debrisPerPiece, budget); budget -= k;
                    var mats = r.sharedMaterials;
                    debris.Spawn(r.bounds.center, mats[mats.Length - 1], k, center);
                }
                piece.gameObject.SetActive(false);
                broken++;
                chunk.CheckEmpty();
            }
            LoosePiecesBroken += broken;
            return broken;
        }

        public void Apply(DestructionResult result, StructureScan scan, Vector3 impact)
        {
            int budget = maxDebrisPerResult;
            foreach (int id in result.Destroyed)
            {
                var piece = scan.Pieces[id];
                if (debris != null && budget > 0 && piece.Renderer != null)
                {
                    int n = Mathf.Min(debrisPerPiece, budget);
                    budget -= n;
                    var mats = piece.Renderer.sharedMaterials;
                    debris.Spawn(piece.Bounds.center, mats[mats.Length - 1], n, impact);
                }
                piece.Transform.gameObject.SetActive(false);
            }

            foreach (var section in result.Detached)
                CreateSection(section, scan);
            DestructionSounds(result, scan, impact);

            if (result.Detached.Count > 0) Physics.SyncTransforms();
        }

        // 2026-12-13 audio: ONE sound per result (dozens of blocks = one crunch), a bigger one for big results, a creak + crash
        // for every section that loses its support (the biggest ones rumble), all grouped by the bank's voice limits
        public int BreakSounds { get; private set; }
        void DestructionSounds(DestructionResult result, StructureScan scan, Vector3 impact)
        {
            int n = result.Destroyed.Count;
            if (n > 0) { BreakSounds++; Towerfall.Audio.Sfx.Play(n >= 15 ? "block_break_big" : "block_break", impact, Mathf.Clamp(0.6f + n / 20f, 0.6f, 1.2f)); }
            int pieces = 0; Vector3 c = Vector3.zero;
            foreach (var section in result.Detached) { pieces += section.Length; if (section.Length > 0) c += scan.Pieces[section[0]].Bounds.center; }
            if (result.Detached.Count > 0)
            {
                c /= result.Detached.Count;
                Towerfall.Audio.Sfx.Play("support_loss", c);
                if (pieces >= 20) Towerfall.Audio.Sfx.Play("collapse_big", c, Mathf.Clamp(pieces / 200f + 0.6f, 0.6f, 1.2f));
            }
        }

        void CreateSection(int[] ids, StructureScan scan)
        {
            Vector3 center = Vector3.zero;
            float mass = 0f;
            foreach (int id in ids)
            {
                var p = scan.Pieces[id];
                center += p.Bounds.center * p.Mass;
                mass += p.Mass;
            }
            center /= Mathf.Max(mass, 0.0001f);

            var go = new GameObject($"Section_{++SectionsCreated}_{ids.Length}") { layer = debrisLayer };
            go.transform.position = center;

            // The body is created BEFORE the pieces are attached, with its mass properties set by hand.
            // Adding a Rigidbody to an object that already has thousands of child colliders makes
            // PhysX rebuild the compound's mass properties in O(n^2) (measured: 2.1 s for 2,788
            // pieces, 9 s for 5,615); attaching the colliders to an existing body with fixed mass
            // properties is linear. Colliders, renderers and layers are unchanged.
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(mass, 1f, 100000f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.automaticCenterOfMass = false;
            rb.automaticInertiaTensor = false;
            rb.centerOfMass = Vector3.zero;                    // the section origin is its mass-weighted centre
            rb.inertiaTensor = SectionInertia(ids, scan, center, rb.mass / Mathf.Max(mass, 0.0001f));
            rb.inertiaTensorRotation = Quaternion.identity;

            foreach (int id in ids)
            {
                var p = scan.Pieces[id];
                p.Transform.SetParent(go.transform, true);
                SetLayer(p.Transform, debrisLayer);
                foreach (var c in p.Colliders)
                    if (c is BoxCollider box) box.size *= colliderShrink;
            }

            go.AddComponent<DetachedChunk>().Init(this, killY);
            ActiveSections++;
            if (ids.Length >= 20)
                Debug.Log($"[Towerfall] {go.name}: {ids.Length} pieces lost support and fall as one body (mass {rb.mass:0}).");
        }

        /// <summary>
        /// Diagonal inertia tensor of the section about its centre: every piece is a solid box of its
        /// own mass (parallel-axis theorem). massScale follows the clamp applied to Rigidbody.mass.
        /// </summary>
        static Vector3 SectionInertia(int[] ids, StructureScan scan, Vector3 center, float massScale)
        {
            Vector3 inertia = Vector3.zero;
            foreach (int id in ids)
            {
                var p = scan.Pieces[id];
                float m = p.Mass * massScale;
                Vector3 s = p.Bounds.size, d = p.Bounds.center - center;
                inertia.x += m * ((s.y * s.y + s.z * s.z) / 12f + d.y * d.y + d.z * d.z);
                inertia.y += m * ((s.x * s.x + s.z * s.z) / 12f + d.x * d.x + d.z * d.z);
                inertia.z += m * ((s.x * s.x + s.y * s.y) / 12f + d.x * d.x + d.y * d.y);
            }
            const float min = 0.01f;   // PhysX rejects zero components
            return new Vector3(Mathf.Max(inertia.x, min), Mathf.Max(inertia.y, min), Mathf.Max(inertia.z, min));
        }

        internal void NotifySectionEnded() => ActiveSections = Mathf.Max(0, ActiveSections - 1);

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
