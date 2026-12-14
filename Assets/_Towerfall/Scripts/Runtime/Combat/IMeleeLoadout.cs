namespace Towerfall.Combat
{
    /// <summary>2026-12-12 (user): the basic sword attack and its animation are 50 % faster. The animator plays the Attack
    /// state at this speed, the cooldown is divided by it and the host's hit windows (seconds) are scaled by it.</summary>
    public static class MeleeTiming
    {
        public const float AttackSpeed = 1.5f;
    }

    /// <summary>
    /// The player's melee weapon as seen by the network layer (implemented by PlayerWeaponLoadout, the great sword
    /// integration). Lets NetSword synchronise "sword out / put away" and the basic attack without depending on the
    /// presentation code.
    /// </summary>
    public interface IMeleeLoadout
    {
        bool SwordEquipped { get; }
        /// <summary>Takes the sword out (true) or puts it away (false), even during an attack (network correction).</summary>
        void SetSwordEquipped(bool equipped);
        /// <summary>Owner: starts a basic attack through the same checks as the attack button (one at a time, cooldown, router).</summary>
        bool TryAttack();
        /// <summary>Plays one basic attack on this machine (owner after its own checks, or a remote player told by the host).</summary>
        void PlayAttack();
        int AttacksPlayed { get; }
        float AttackCooldown { get; }
        /// <summary>Online: asked by the owner's loadout before each attack starts (null offline).</summary>
        IMeleeAttackRouter MeleeRouter { get; set; }
        event System.Action<bool> SwordEquippedChanged;
        /// <summary>Plays the heavy ground slam on this machine (told by the host; the damage is the host's). False if it cannot start now.</summary>
        bool PlaySpecial();
        /// <summary>Stops the slam animation on this machine (charge cancelled by moving, 2026-12-12).</summary>
        void CancelSpecial();
        /// <summary>True while an attack or the slam is playing.</summary>
        bool Busy { get; }
    }

    public interface IMeleeAttackRouter
    {
        /// <summary>The owner wants to start a basic attack: false = not allowed (dead, match over...).</summary>
        bool AttackStarting();
    }
}
