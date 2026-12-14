using System.Collections.Generic;
using Towerfall.Combat;
using Towerfall.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Hit rules of the basic sword attack (pure, EditMode-testable). A target is hit when the closest point of its
    /// body is inside the slash: in front of the attacker (within <c>halfAngle</c> of its facing, horizontally), no
    /// farther than <c>reach</c> horizontally from its feet, between <c>minY</c> and <c>maxY</c> above them. Very close
    /// targets (within <c>closeRange</c>) are hit whatever the angle on the front half, so an enemy pressed against the
    /// attacker is not missed.
    /// </summary>
    public static class SwordRules
    {
        public static bool InSlash(Vector3 attackerFeet, Vector3 attackerForward, Vector3 targetPoint,
                                   float reach, float halfAngle, float minY, float maxY, float closeRange)
        {
            Vector3 d = targetPoint - attackerFeet;
            if (d.y < minY || d.y > maxY) return false;
            Vector3 h = new(d.x, 0f, d.z);
            float dist = h.magnitude;
            if (dist > reach) return false;
            Vector3 f = new(attackerForward.x, 0f, attackerForward.z);
            if (f.sqrMagnitude < 1e-6f) return dist <= closeRange;
            float angle = dist < 1e-4f ? 0f : Vector3.Angle(f, h);
            if (dist <= closeRange) return angle <= 100f;
            return angle <= halfAngle;
        }

        /// <summary>True while <paramref name="t"/> (seconds since the attack started) is inside an impact window.</summary>
        public static int Window(float t, Vector2 first, Vector2 second) =>
            t >= first.x && t <= first.y ? 1 : t >= second.x && t <= second.y ? 2 : 0;
    }

    /// <summary>
    /// Great sword in network play, on top of the existing pieces: the player's IMeleeLoadout (PlayerWeaponLoadout:
    /// sword rig, Animator and the basic attack clip) and NetHealth (health, death, respawn).
    ///
    ///  - Sword out / put away: the owner writes <see cref="SwordOut"/>; every other machine equips or puts away the
    ///    sword of that player, so everybody sees the same weapon.
    ///  - Basic attack: the owner's loadout checks its own gate (one attack at a time, cooldown) and asks this router;
    ///    the attack plays at once on the owner and is sent to the host (AttackRpc). The host validates it (sword out,
    ///    alive, match not over, cooldown), tells the other machines to play it (AttackVisualRpc) and is the only one
    ///    that looks for hits: during the two impact windows of the clip (the two slashes) it checks every other
    ///    player against <see cref="SwordRules.InSlash"/> using positions it knows. Each target is hit at most ONCE per
    ///    attack, never the attacker, never a team-mate, never a dead player; the damage goes through
    ///    NetHealth.ServerApplyDamage (host only), so a client can never decide damage.
    /// </summary>
    public sealed class NetSword : NetworkBehaviour, IMeleeAttackRouter
    {
        [Header("Damage (host)")]
        [Tooltip("Damage of one basic attack to one enemy (players have 100).")]
        [SerializeField] float damage = 35f;
        [Tooltip("Push given to the target of a hit (m/s forward, m/s up).")]
        [SerializeField] float shoveSpeed = 7f, shoveUp = 2.5f;
        [Header("Slash (measured on the great sword attack clip, 2026-12-02)")]
        [Tooltip("Blade tip measured up to 1.14 m from the attacker's feet (horizontal) in the impact windows, + 0.4 m margin (latency, body radius).")]
        [SerializeField] float reach = 1.55f;
        [Tooltip("Measured sweep: from 58 deg left to 105 deg right of the facing.")]
        [SerializeField] float halfAngle = 100f;
        [SerializeField] float minY = -0.6f, maxY = 2.3f;
        [SerializeField] float closeRange = 0.8f;
        [Tooltip("Impact windows, seconds after the attack starts: first and second slash (clip frames 5-8 and 18-22 at 30 fps, plus the 0.1 s blend).")]
        [SerializeField] Vector2 firstWindow = new(0.15f, 0.36f);
        [SerializeField] Vector2 secondWindow = new(0.58f, 0.82f);
        [Tooltip("Host check: fraction of the loadout cooldown accepted between two attacks (network jitter).")]
        [SerializeField] float cooldownTolerance = 0.8f;

        public readonly NetworkVariable<bool> SwordOut = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        IMeleeLoadout loadout; NetHealth health; PlayerIdentity identity;
        float attackStart = -1f, lastAccepted = float.NegativeInfinity;
        readonly HashSet<NetHealth> hitThisAttack = new();

        public float Damage => damage;
        public IMeleeLoadout Loadout => loadout;
        public int AttacksRequested { get; private set; }   // owner
        public int AttacksAccepted { get; private set; }    // host
        public int AttacksRejected { get; private set; }    // host
        public int AttacksSeen { get; private set; }        // other machines (visual)
        public int Hits { get; private set; }               // host: damage applied
        public int TeammatesSpared { get; private set; }    // host: team-mates inside the slash, not damaged
        public bool Attacking => attackStart >= 0f;

        public override void OnNetworkSpawn()
        {
            loadout = GetComponentInChildren<IMeleeLoadout>(true);
            health = GetComponent<NetHealth>(); identity = GetComponent<PlayerIdentity>();
            if (loadout == null) { Debug.LogWarning("[TFNET] NetSword: el jugador no tiene espada (IMeleeLoadout)."); return; }
            if (IsOwner)
            {
                loadout.MeleeRouter = this;
                loadout.SwordEquippedChanged += OnLocalEquip;
                SwordOut.Value = loadout.SwordEquipped;
            }
            else
            {
                SwordOut.OnValueChanged += OnRemoteEquip;
                if (SwordOut.Value != loadout.SwordEquipped) loadout.SetSwordEquipped(SwordOut.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (loadout == null) return;
            if (IsOwner) { if (ReferenceEquals(loadout.MeleeRouter, this)) loadout.MeleeRouter = null; loadout.SwordEquippedChanged -= OnLocalEquip; }
            else SwordOut.OnValueChanged -= OnRemoteEquip;
        }

        void OnLocalEquip(bool on) { if (IsSpawned && IsOwner) SwordOut.Value = on; }
        void OnRemoteEquip(bool previous, bool on) { if (loadout != null && loadout.SwordEquipped != on) loadout.SetSwordEquipped(on); }

        bool Alive => health == null || !health.Dead.Value;
        static bool MatchOver => (NetMatchState.Instance != null && NetMatchState.Instance.IsOver) || NetMatchDirector.CountdownActive;   // 2026-12-14: + start countdown

        // ----------------------------------------------------------------- owner (IMeleeAttackRouter)

        public bool AttackStarting()
        {
            if (!IsSpawned || !Alive || MatchOver) return false;
            AttacksRequested++;
            if (IsServer) ServerBegin();
            else AttackRpc();
            return true;                                         // the owner plays its attack at once
        }

        [Rpc(SendTo.Server)]
        void AttackRpc() => ServerBegin();

        // ----------------------------------------------------------------- host

        void ServerBegin()
        {
            float cd = loadout != null ? loadout.AttackCooldown : 1.35f;
            if (!SwordOut.Value || !Alive || MatchOver || Time.time - lastAccepted < cd * cooldownTolerance) { AttacksRejected++; return; }
            lastAccepted = Time.time; attackStart = Time.time; hitThisAttack.Clear(); AttacksAccepted++;
            AttackVisualRpc();
        }

        /// <summary>2026-12-13 audio: the clang of a hit, once on every machine.</summary>
        [Rpc(SendTo.Everyone)]
        void SwordHitRpc(Vector3 at) => Towerfall.Audio.Sfx.Play("sword_hit", at);

        [Rpc(SendTo.NotOwner)]
        void AttackVisualRpc()
        {
            AttacksSeen++;
            if (loadout != null) loadout.PlayAttack();
        }

        void Update()
        {
            if (!IsServer || attackStart < 0f) return;
            float t = (Time.time - attackStart) * MeleeTiming.AttackSpeed;   // windows are in seconds of the clip at speed 1 (2026-12-12)
            if (t > secondWindow.y || !Alive || MatchOver) { attackStart = -1f; return; }
            if (SwordRules.Window(t, firstWindow, secondWindow) == 0) return;
            Vector3 feet = transform.position, fwd = transform.forward, chest = feet + Vector3.up * 1.2f;
            foreach (var other in FindObjectsByType<NetHealth>())
            {
                if (other == health || !other.IsSpawned || other.Dead.Value || hitThisAttack.Contains(other)) continue;
                var cc = other.GetComponent<CharacterController>();
                Vector3 p = cc != null && cc.enabled ? cc.ClosestPoint(chest) : other.transform.position + Vector3.up * 0.9f;
                if (!SwordRules.InSlash(feet, fwd, p, reach, halfAngle, minY, maxY, closeRange)) continue;
                hitThisAttack.Add(other);                         // once per attack, even if both slashes reach it
                var otherId = other.GetComponent<PlayerIdentity>();
                if (identity != null && otherId != null && otherId.Team == identity.Team) { TeammatesSpared++; continue; }
                if (other.ServerApplyDamage(damage, "espada", OwnerClientId, feet))
                {
                    Hits++;
                    // shove: the hit pushes the target away (a raised guard halves the push)
                    var ab = other.GetComponent<NetPlayerAbilities>();
                    float push = ab != null && ab.Blocking.Value ? 0.5f : 1f;
                    other.ServerKnockback((fwd * shoveSpeed + Vector3.up * shoveUp) * push);
                    SwordHitRpc(other.transform.position + Vector3.up * 1.1f);   // 2026-12-13 audio (the host decides the hit)
                    Debug.Log($"[TFNET] espada: jugador {OwnerClientId + 1} golpea al jugador {other.OwnerClientId + 1} ({damage:0} de dano, vida {other.Health.Value:0})");
                }
            }
        }
    }
}
