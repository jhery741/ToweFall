using Towerfall.Multiplayer;
using Towerfall.Player;
using Towerfall.Player.Visual;
using Towerfall.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Local presentation (no networking): switches the player's visual weapon between the bazooka and the great sword.
/// Keys: the existing project actions Player/Previous (1) = bazooka, Player/Next (2) = great sword. Starts with the
/// bazooka, so the player behaves exactly as before until the sword is chosen.
///
/// Bazooka: the original setup (AC_PlayerVisual, BazookaHoldPose, PlayerVisualDriver, VisualMuzzleSync, the visual
/// PF_Bazooka and the Bazooka component on the player root), untouched.
/// Great sword: those components are switched off (nothing is modified), the knight plays the great-sword controller and
/// the sword rig prefab (the stage 1-3C great-sword components, used as they are) is created; switching back destroys it,
/// which also removes its first-person copy and restores every renderer.
///
/// The sword components were written as test harnesses (W = run, V = view, C / U = test toggles). Every frame, after
/// them, this component gives them the real state instead: the Speed parameter from the player's horizontal velocity and
/// the first-person flag from PlayerCameraMode. Attack controls are the tested ones: left mouse / F = normal attack,
/// right mouse / E = special attack. The weapon cannot be switched in the middle of an attack.
/// </summary>
[DefaultExecutionOrder(305)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponLoadout : MonoBehaviour, ILocalInputConsumer, Towerfall.Combat.IMeleeLoadout
{
    public enum Weapon { Bazooka = 0, GreatSword = 1 }

    /// <summary>
    /// Online: decides whether a sword attack may start and forwards it to the host (NetSword). Null offline: the attack
    /// only plays locally (no damage offline: there are no enemies).
    /// </summary>
    public Towerfall.Combat.IMeleeAttackRouter MeleeRouter { get; set; }
    public bool SwordEquipped => Current == Weapon.GreatSword;
    public void SetSwordEquipped(bool equipped) => Equip(equipped ? Weapon.GreatSword : Weapon.Bazooka, true);
    public event System.Action<bool> SwordEquippedChanged;

    [Header("Basic sword attack")]
    [Tooltip("Seconds between two basic attacks (the clip lasts 1.27 s): one attack at a time, no queued attacks.")]
    [SerializeField] float attackCooldown = 1.35f;
    public float AttackCooldown => attackCooldown / Towerfall.Combat.MeleeTiming.AttackSpeed;   // 2026-12-12: attack 50 % faster
    /// <summary>Basic attacks played on this machine (local or remote player).</summary>
    public int AttacksPlayed { get; private set; }


    [Header("Knight")]
    [SerializeField] Animator animator;
    [SerializeField] RuntimeAnimatorController greatSwordController;

    [Header("Great sword")]
    [Tooltip("PF_GreatSwordRig: TP sword + GreatSwordGripTest, GreatSwordFirstPerson, GreatSwordAttackTest, GreatSwordSpecialTest.")]
    [SerializeField] GameObject greatSwordRig;
    [Tooltip("Horizontal speed (m/s) above which the sword plays Run.")]
    [SerializeField] float runSpeed = 1.0f;

    [Header("Bazooka presentation (switched off while the sword is held)")]
    [SerializeField] GameObject bazookaVisual;
    [SerializeField] BazookaHoldPose holdPose;
    [SerializeField] PlayerVisualDriver visualDriver;
    [SerializeField] VisualMuzzleSync muzzleSync;
    [SerializeField] PlayerCameraMode cameraMode;
    [SerializeField] Towerfall.Player.Visual.FirstPersonBodyHider bodyHider;

    public Weapon Current { get; private set; } = Weapon.Bazooka;
    /// <summary>False for a remote player (LocalPlayerControl): keys 1 / 2 and the sword test input are ignored.</summary>
    public bool LocalInputEnabled { get; private set; } = true;
    public GameObject Rig => rig;
    public GreatSwordGripTest Grip => grip;
    public GreatSwordAttackTest NormalAttack => attack;
    public GreatSwordSpecialTest SpecialAttack => special;
    /// <summary>True while a sword attack plays (the weapon cannot be switched then).</summary>
    public bool Busy => (attack != null && attack.AttackWeight > 0f) || (special != null && special.SpecialWeight > 0f);

    Bazooka bazooka; CharacterController body; RuntimeAnimatorController bazookaController;
    InputAction previous, next, attackAction;
    float nextAttackTime;
    GameObject rig; GreatSwordGripTest grip; GreatSwordFirstPerson firstPerson; GreatSwordAttackTest attack; GreatSwordSpecialTest special;
    SkinnedMeshRenderer knightBody; ShadowCastingMode knightShadows; bool shadowsFixed;
    static readonly System.Reflection.FieldInfo SrcBodyShadows = typeof(GreatSwordFirstPerson).GetField("srcBodyShadows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    void Awake()
    {
        bazooka = GetComponentInParent<Bazooka>();
        body = GetComponentInParent<CharacterController>();
        if (animator != null) { bazookaController = animator.runtimeAnimatorController; knightBody = animator.GetComponentInChildren<SkinnedMeshRenderer>(); }
        if (knightBody != null) knightShadows = knightBody.shadowCastingMode;
        var actions = InputSystem.actions;
        previous = actions != null ? actions.FindAction("Player/Previous", false) : null;
        next = actions != null ? actions.FindAction("Player/Next", false) : null;
        attackAction = actions != null ? actions.FindAction("Player/Attack", false) : null;   // left mouse / gamepad
    }

    void OnDisable() { if (Current == Weapon.GreatSword) Equip(Weapon.Bazooka, true); }

    void Update()
    {
        if (LocalInputEnabled && next != null && next.WasPressedThisFrame()) Equip(Weapon.GreatSword);
        else if (LocalInputEnabled && previous != null && previous.WasPressedThisFrame()) Equip(Weapon.Bazooka);
        if (Current != Weapon.GreatSword || grip == null) return;
        if (LocalInputEnabled && AttackPressed()) TryAttack();
        // the real state for the sword components (they ran their test input at order 300-310)
        Vector3 v = body != null ? body.velocity : Vector3.zero; v.y = 0f;
        animator.SetFloat(grip.speedParam, v.magnitude > runSpeed ? 1f : 0f);
        grip.firstPerson = cameraMode != null && cameraMode.Current == PlayerCameraMode.Mode.FirstPerson;
        grip.corrections = true;
        if (attack != null) attack.upperBodyWhileRunning = true;   // 2026-12-12: attacking while walking keeps the legs stepping
    }

    bool AttackPressed()
    {
        if (attackAction != null && attackAction.WasPressedThisFrame()) return true;
        var kb = Keyboard.current;
        return kb != null && kb.fKey.wasPressedThisFrame;                                  // F, as in the tested controls
    }

    /// <summary>
    /// Owner: starts one basic attack if none is playing and the cooldown is over (and, online, the router agrees).
    /// Returns true when the attack started.
    /// </summary>
    public bool TryAttack()
    {
        if (Current != Weapon.GreatSword || attack == null || !attack.isActiveAndEnabled) return false;
        if (Busy || Time.time < nextAttackTime) return false;
        if (MeleeRouter != null && !MeleeRouter.AttackStarting()) return false;
        PlayAttack();
        return true;
    }

    /// <summary>Plays one basic attack on this machine (owner after TryAttack, or a remote player told by the host).</summary>
    /// <summary>Plays the ground slam here (any machine; the host decides it and its damage).</summary>
    public bool PlaySpecial()
    {
        if (!SwordEquipped || special == null || Busy) return false;
        special.Special();
        return true;
    }

    /// <summary>Stops the slam animation here (the charge was cancelled by moving). 2026-12-12.</summary>
    public void CancelSpecial() { if (special != null) special.CancelSpecial(); }

    public void PlayAttack()
    {
        if (Current != Weapon.GreatSword) Equip(Weapon.GreatSword, true);
        if (attack == null) return;
        nextAttackTime = Time.time + AttackCooldown;
        var an = animator;
        if (an != null) an.ResetTrigger(attack.attackTrigger);                              // never a queued second attack
        attack.Attack();
        AttacksPlayed++;
        Towerfall.Audio.Sfx.Play("sword_swing", transform.position + Vector3.up * 1.2f);   // 2026-12-13 audio
    }

    void LateUpdate()
    {
        // GreatSwordFirstPerson remembers the knight's shadow mode in Start; if that happened right after a first-person
        // frame it would remember "shadows only". Give it the knight's real mode once.
        if (!shadowsFixed && firstPerson != null && firstPerson.Ready && SrcBodyShadows != null) { SrcBodyShadows.SetValue(firstPerson, knightShadows); shadowsFixed = true; }
    }

    /// <summary>Switches the visual weapon (ignored during a sword attack unless forced).</summary>
    public void Equip(Weapon weapon, bool force = false)
    {
        if (weapon == Current || animator == null) return;
        if (Busy && !force) return;
        if (weapon == Weapon.GreatSword)
        {
            if (greatSwordRig == null || greatSwordController == null) { Debug.LogWarning("[Towerfall] PlayerWeaponLoadout: great sword rig or controller missing.", this); return; }
            SetBazooka(false);
            animator.runtimeAnimatorController = greatSwordController;
            rig = Instantiate(greatSwordRig, transform);
            rig.name = greatSwordRig.name + " (runtime)";
            grip = rig.GetComponent<GreatSwordGripTest>(); firstPerson = rig.GetComponent<GreatSwordFirstPerson>();
            attack = rig.GetComponent<GreatSwordAttackTest>(); special = rig.GetComponent<GreatSwordSpecialTest>();
            if (attack != null) attack.showImpactMarker = false;                              // debug spheres: not in the game
            if (special != null) special.showImpactMarker = false;
            grip.animator = animator; grip.viewCamera = null; grip.bodyRenderers = new Renderer[0]; grip.Bind();
            PushInputFlag();
            if (firstPerson != null) firstPerson.firstPersonCamera = bodyHider != null ? bodyHider.FirstPersonCamera : null;
            shadowsFixed = false;
            Current = Weapon.GreatSword;
            SwordEquippedChanged?.Invoke(Current == Weapon.GreatSword);
        }
        else
        {
            if (rig != null) Destroy(rig);
            rig = null; grip = null; firstPerson = null; attack = null; special = null;
            if (knightBody != null) knightBody.shadowCastingMode = knightShadows;
            animator.runtimeAnimatorController = bazookaController;
            SetBazooka(true);
            Current = Weapon.Bazooka;
            SwordEquippedChanged?.Invoke(Current == Weapon.GreatSword);
        }
    }

    /// <summary>ILocalInputConsumer: switched off for remote players by LocalPlayerControl.</summary>
    public void SetLocalInputEnabled(bool enabled) { LocalInputEnabled = enabled; PushInputFlag(); }

    void PushInputFlag()
    {
        if (grip != null) grip.readInput = LocalInputEnabled;
        if (attack != null) attack.readInput = false;                                       // the basic attack is driven by TryAttack
        if (special != null) special.readInput = false;                                     // the slam is a network ability (R, NetPlayerAbilities)
    }

    void SetBazooka(bool on)
    {
        if (bazooka != null) bazooka.enabled = on;
        if (visualDriver != null) visualDriver.enabled = on;
        if (holdPose != null) holdPose.enabled = on;
        if (muzzleSync != null) muzzleSync.enabled = on;
        if (bazookaVisual != null) bazookaVisual.SetActive(on);
    }
}
