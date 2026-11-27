using UnityEngine;

namespace Towerfall.Destruction
{
    /// <summary>
    /// A section that lost its structural support (one Rigidbody, compound collider made of its
    /// pieces).
    ///
    /// Losing support does NOT make a section disappear: it keeps its renderers and colliders
    /// while it falls and for as long as it rests on the island or any other surface. The only
    /// removal condition is leaving the playable area: crossing the kill height (killY), i.e.
    /// falling into the void. Pieces are then deactivated, not destroyed (reloading the scene
    /// restores the map).
    /// </summary>
    public sealed class DetachedChunk : MonoBehaviour
    {
        StructureView owner;
        float killY;

        public float KillY => killY;

        public void Init(StructureView view, float killHeight)
        {
            owner = view;
            killY = killHeight;
        }

        void Update()
        {
            if (transform.position.y >= killY) return;
            enabled = false;
            gameObject.SetActive(false);
            if (owner != null) owner.NotifySectionEnded();
        }
    }
}
