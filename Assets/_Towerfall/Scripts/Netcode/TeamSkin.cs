using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Visual design of the player's team (2026-12-06), purely cosmetic. The blue team wears the blue knight downloaded
    /// from Tripo (tripo_convert_453ef675: its own mesh and its own textures), the red team keeps the original knight.
    ///
    /// Both FBX share the same skeleton (67 bones, same names and order, identical rest pose at the same import scale),
    /// so the blue design is applied by giving the knight's SkinnedMeshRenderer the blue mesh and material: the
    /// skeleton, Animator, animations, weapon IK, colliders, CharacterController and network objects are untouched, and
    /// the first-person body hider keeps working (same renderer). Every machine decides it from the synchronised team
    /// (PlayerIdentity.Team, set from the slot by NetPlayerLink), and the assets are referenced by the player prefab,
    /// so they are in every build: nothing depends on one machine's local files.
    /// </summary>
    public sealed class TeamSkin : MonoBehaviour
    {
        [Tooltip("Mesh of the original (red) knight: renderers using it are the knight's body.")]
        [SerializeField] Mesh redMesh;
        [Tooltip("Mesh of the blue Tripo knight (same skeleton and bone order).")]
        [SerializeField] Mesh blueMesh;
        [SerializeField] Material[] blueMaterials;

        PlayerIdentity identity;
        SkinnedMeshRenderer[] bodies;
        Material[][] redMaterials;
        Team? applied;
        float nextScan;

        /// <summary>Team whose design is shown now (null before the first frame).</summary>
        public Team? Applied => applied;
        public Mesh BlueMesh => blueMesh;
        public Mesh RedMesh => redMesh;
        public int BodiesFound => bodies != null ? bodies.Length : 0;

        void Awake() => identity = GetComponent<PlayerIdentity>();

        void LateUpdate()
        {
            if (identity == null || redMesh == null || blueMesh == null) return;
            Team team = identity.Team;
            if (bodies == null || (bodies.Length == 0 && Time.unscaledTime >= nextScan)) Scan();
            if (applied == team || bodies.Length == 0) return;
            for (int i = 0; i < bodies.Length; i++)
            {
                var r = bodies[i];
                if (r == null) continue;
                Swap(r, team == Team.Blue ? blueMesh : redMesh, team == Team.Blue ? blueMaterials : redMaterials[i]);
            }
            applied = team;
        }

        /// <summary>
        /// Gives a body renderer another mesh of the same skeleton. Measured 2026-12-06: a mesh swapped on an enabled
        /// SkinnedMeshRenderer was not drawn (its skinning was not rebuilt; the baked mesh was right); swapped while the
        /// renderer is switched off it is drawn correctly. The renderer ends in the same enabled state it had.
        /// </summary>
        public static void Swap(SkinnedMeshRenderer r, Mesh mesh, Material[] materials)
        {
            bool was = r.enabled;
            r.enabled = false;
            r.sharedMesh = mesh;
            r.sharedMaterials = materials;
            r.enabled = was;
        }

        /// <summary>The knight body renderers under this player (third-person body and any copy of it).</summary>
        void Scan()
        {
            nextScan = Time.unscaledTime + 0.5f;
            var all = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            int n = 0;
            foreach (var r in all) if (r.sharedMesh == redMesh || r.sharedMesh == blueMesh) n++;
            bodies = new SkinnedMeshRenderer[n];
            redMaterials = new Material[n][];
            n = 0;
            foreach (var r in all)
                if (r.sharedMesh == redMesh || r.sharedMesh == blueMesh)
                {
                    bodies[n] = r;
                    redMaterials[n] = r.sharedMesh == redMesh ? r.sharedMaterials : redMaterials[n] ?? r.sharedMaterials;
                    n++;
                }
            applied = null;
        }
    }
}
