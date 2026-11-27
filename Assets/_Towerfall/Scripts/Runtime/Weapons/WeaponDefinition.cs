using UnityEngine;

namespace Towerfall.Weapons
{
    /// <summary>
    /// Data of one weapon type, shared by every player: identity, visual prefab and the knight's
    /// right-arm hold pose. Adding a weapon = a new definition + its prefab + an inventory entry
    /// (and, if it acts, its behaviour component); the inventory, views and pose driver are generic.
    /// </summary>
    [CreateAssetMenu(menuName = "Towerfall/Weapon Definition", fileName = "WD_Weapon")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [SerializeField] string id;
        [SerializeField] string displayName;
        [Tooltip("Visual prefab (grip at the root, +Z muzzle/tip, +Y up), used for both first and third person.")]
        [SerializeField] GameObject prefab;
        [Tooltip("Value of the Animator's HoldPose parameter (0 = none: the arm follows Idle/Running).")]
        [SerializeField] int holdPose;
        [Tooltip("Apply the hold pose only while moving; standing keeps the Idle arm.")]
        [SerializeField] bool holdPoseWhileMovingOnly;

        public string Id => id;
        public string DisplayName => displayName;
        public GameObject Prefab => prefab;
        public int HoldPose => holdPose;
        public bool HoldPoseWhileMovingOnly => holdPoseWhileMovingOnly;
    }
}
