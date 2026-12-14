using Towerfall.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Weapons
{
    /// <summary>
    /// Optional receiver of the bazooka's shots (network play): the bazooka still reads the input, checks the cooldown
    /// and computes the shot exactly as before, but hands it over instead of firing locally.
    /// </summary>
    public interface IBazookaFireRouter
    {
        void RouteShot(Bazooka bazooka, Vector3 origin, Vector3 direction);
        /// <summary>The muzzle is behind cover: the rocket explodes at <paramref name="point"/> at once.</summary>
        void RouteBlocked(Bazooka bazooka, Vector3 point);
    }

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
        public float Cooldown => cooldown;
        /// <summary>Temporary factor on the time between shots (1 = normal; 0.5 = twice as fast). Set by power-ups only.</summary>
        public float CooldownMultiplier { get; set; } = 1f;
        public Transform Muzzle => muzzle;
        public Camera AimCamera => aimCamera;

        /// <summary>Projectile pool (settable at run time: a network-spawned player cannot reference the scene's pool).</summary>
        public ProjectilePool Projectiles
        {
            get => projectiles;
            set { projectiles = value; aimMask = projectiles != null ? projectiles.HitMask.value & ~LayerMask.GetMask("Player") : ~0; }
        }

        /// <summary>Null (default): fire locally, as always. Set: the shot is handed to the router.</summary>
        public IBazookaFireRouter Router { get; set; }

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

            nextFire = Time.time + cooldown * CooldownMultiplier;
            var ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 target = Physics.Raycast(ray, out var hit, aimDistance, aimMask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(aimDistance);

            Vector3 origin = muzzle.position;
            if (Physics.Linecast(aimCamera.transform.position, origin, out var blocked, aimMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 at = blocked.point + blocked.normal * 0.1f;
                if (Router != null) Router.RouteBlocked(this, at);
                else projectiles.Explosions.Detonate(at);
                return;
            }

            Vector3 dir = target - origin;
            if (dir.sqrMagnitude < 0.01f) dir = aimCamera.transform.forward;
            if (Router != null) { Router.RouteShot(this, origin, dir); return; }
            projectiles.Fire(origin, dir, transform.root);
        }
    }
}
