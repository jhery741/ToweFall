using UnityEngine;

namespace Towerfall.Menu
{
    /// <summary>A loading ring that turns (creating / joining a room). Unscaled time.</summary>
    public sealed class MenuSpinner : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = -220f;
        void Update() => transform.Rotate(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime);
    }
}
