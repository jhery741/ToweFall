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

        /// <summary>2026-12-13 audio: a falling section that hits something hard (limited by the bank: a few voices, spaced).</summary>
        void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v < 3f) return;
            var rb = GetComponent<Rigidbody>();
            // the big rumble belongs to the moment a section breaks off (StructureView); a heavy section bouncing is a deeper debris hit
            bool heavy = rb != null && rb.mass > 2000f;
            Towerfall.Audio.Sfx.Play("debris_hit", c.GetContact(0).point, Mathf.Clamp01(v / 14f) * (heavy ? 1.2f : 1f), heavy ? 0.7f : 1f);
        }

        /// <summary>2026-12-12: explosions break loose pieces; a section with none left ends like one fallen into the void.</summary>
        public void CheckEmpty()
        {
            for (int i = 0; i < transform.childCount; i++) if (transform.GetChild(i).gameObject.activeSelf) return;
            enabled = false;
            gameObject.SetActive(false);
            if (owner != null) owner.NotifySectionEnded();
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
