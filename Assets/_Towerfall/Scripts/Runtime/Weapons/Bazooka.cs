using Towerfall.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Weapons
{
    /// <summary>
    /// Prototype bazooka. Aims at the crosshair (camera centre) and fires a pooled rocket from the
    /// muzzle. If the muzzle is inside a wall, the rocket detonates at the wall immediately.
    /// In multiplayer this becomes a "fire" request validated by the server.
    /// </summary>
    public sealed class Bazooka : MonoBehaviour
    {
        [SerializeField] Camera aimCamera;
        [SerializeField] Transform muzzle;
        [SerializeField] ProjectilePool projectiles;
        [SerializeField] float cooldown = 0.8f;
        [SerializeField] float aimDistance = 200f;

        InputAction attack;
        float nextFire;
        int aimMask;
        bool lockedLastFrame;

        public float CooldownLeft => Mathf.Max(0f, nextFire - Time.time);

        void Awake()
        {
            attack = InputSystem.actions != null ? InputSystem.actions.FindAction("Player/Attack", false) : null;
        }

        void Start()
        {
            // After every Awake: the pool fills in its default hit mask there.
            aimMask = projectiles != null ? projectiles.HitMask.value & ~LayerMask.GetMask("Player") : ~0;
        }

        void Update()
        {
            // The click that locks the cursor must not fire.
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool canFire = locked && lockedLastFrame;
            lockedLastFrame = locked;
            if (!canFire || attack == null || !attack.WasPressedThisFrame() || Time.time < nextFire) return;
            if (aimCamera == null || muzzle == null || projectiles == null) return;

            nextFire = Time.time + cooldown;
            var ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 target = Physics.Raycast(ray, out var hit, aimDistance, aimMask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(aimDistance);

            Vector3 origin = muzzle.position;
            if (Physics.Linecast(aimCamera.transform.position, origin, out var blocked, aimMask, QueryTriggerInteraction.Ignore))
            {
                projectiles.Explosions.Detonate(blocked.point + blocked.normal * 0.1f);
                return;
            }

            Vector3 dir = target - origin;
            if (dir.sqrMagnitude < 0.01f) dir = aimCamera.transform.forward;
            projectiles.Fire(origin, dir, transform.root);
        }
    }
}
