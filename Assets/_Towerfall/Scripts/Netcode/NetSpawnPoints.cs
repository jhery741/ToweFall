using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>Spawn poses for network players, by client index (wraps around). One per scene.</summary>
    public sealed class NetSpawnPoints : MonoBehaviour
    {
        [SerializeField] Transform[] points = new Transform[0];

        static NetSpawnPoints current;
        public Transform[] Points { get => points; set => points = value; }

        void OnEnable() => current = this;
        void OnDisable() { if (current == this) current = null; }

        public static bool TryGet(int index, out Pose pose)
        {
            pose = default;
            var s = current != null ? current : FindFirstObjectByType<NetSpawnPoints>();
            if (s == null || s.points == null || s.points.Length == 0) return false;
            var t = s.points[((index % s.points.Length) + s.points.Length) % s.points.Length];
            if (t == null) return false;
            pose = new Pose(t.position, t.rotation);
            return true;
        }
    }
}
