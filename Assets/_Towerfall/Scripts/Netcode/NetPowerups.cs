using Towerfall.Combat;
using Towerfall.Player;
using Towerfall.Weapons;
using Unity.Netcode;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Power-ups of one player (PF_NetPlayer). Only the host grants or removes them: each temporary power-up is the
    /// server time at which it ends (NetworkVariable, read by everyone), so every machine knows what is active and for
    /// how long. Getting the same one again restarts its time (the strength never stacks); different ones coexist.
    /// Heal is instant (NetHealth.ServerHeal, never above the maximum) and holds no slot. Death clears everything.
    ///
    /// Effects, through small factors that are 1 without a power-up:
    ///   fast bazooka  Bazooka.CooldownMultiplier (owner fires) + the host's shot check (NetCombat uses it too);
    ///   fast bombs    NetBombThrower.CooldownMultiplier (checked by the host);
    ///   shield        NetHealth.DamageMultiplier (host: every damage taken, rockets, bombs and sword);
    ///   speed         PrototypePlayerController.SpeedMultiplier (the owner simulates its movement);
    ///   bigger blast  ExplosionSystem.RadiusMultiplier (host: rockets and bombs caused by this player, checked at the
    ///                 moment of the explosion).
    /// </summary>
    public sealed class NetPowerups : NetworkBehaviour
    {
        // server time at which each temporary power-up ends (NGO only finds NetworkVariables declared as fields)
        public readonly NetworkVariable<double> FastBazookaEnd = NewEnd(), FastBombsEnd = NewEnd(), ShieldEnd = NewEnd(), SpeedEnd = NewEnd(), BigBlastEnd = NewEnd(), SuperJumpEnd = NewEnd();
        // 2026-12-12: the new roulette abilities
        public readonly NetworkVariable<double> MegaBombEnd = NewEnd(), SwordUltimateEnd = NewEnd(), BazookaBombsEnd = NewEnd(), BombTrailEnd = NewEnd(),
            InfiniteMinesEnd = NewEnd(), DrunkEnd = NewEnd(), InvertedEnd = NewEnd(), MegaJumpEnd = NewEnd();
        static NetworkVariable<double> NewEnd() => new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        NetworkVariable<double>[] ends;
        void Awake() => ends = new[] { FastBazookaEnd, FastBombsEnd, ShieldEnd, SpeedEnd, BigBlastEnd, SuperJumpEnd,
                                       MegaBombEnd, SwordUltimateEnd, BazookaBombsEnd, BombTrailEnd, InfiniteMinesEnd, DrunkEnd, InvertedEnd, MegaJumpEnd };   // indexed by Powerup
        /// <summary>Last power-up granted (for the notification): count + type, so a repeated one is still seen.</summary>
        public readonly NetworkVariable<int> GrantCount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> LastGranted = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        NetHealth health; Bazooka bazooka; NetBombThrower thrower; PrototypePlayerController controller;

        public int GrantsReceived { get; private set; }      // host
        public int ClearedOnDeath { get; private set; }      // host

        double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;

        public override void OnNetworkSpawn()
        {
            health = GetComponent<NetHealth>();
            bazooka = GetComponentInChildren<Bazooka>(true);
            thrower = GetComponent<NetBombThrower>();
            controller = GetComponent<PrototypePlayerController>();
            if (IsServer && health != null) health.Dead.OnValueChanged += OnDeadChanged;
            ExplosionSystem.RadiusMultiplier ??= BlastFactorOf;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && health != null) health.Dead.OnValueChanged -= OnDeadChanged;
            ApplyFactors(false);
        }

        // ----------------------------------------------------------------- queries (any machine)

        public bool IsActive(Powerup p) => PowerupCatalog.IsTimed(p) && IsSpawned && ends[(int)p].Value > Now;

        /// <summary>Seconds left of a temporary power-up (0 when not active).</summary>
        public float Remaining(Powerup p) => IsActive(p) ? (float)(ends[(int)p].Value - Now) : 0f;

        /// <summary>The radius factor of an explosion caused by <paramref name="instigator"/> (bigger blast power-up).</summary>
        static float BlastFactorOf(Transform instigator)
        {
            var p = instigator != null ? instigator.GetComponentInParent<NetPowerups>() : null;
            return p != null && p.IsActive(Powerup.BigBlast) ? PowerupCatalog.BigBlastRadiusFactor : 1f;
        }

        // ----------------------------------------------------------------- host

        /// <summary>Host: grants one power-up (restarts its time if already active; Heal is instant). False if not allowed.</summary>
        public bool ServerGrant(Powerup p)
        {
            if (!IsServer || !IsSpawned || (health != null && health.Dead.Value)) return false;
            if (p == Powerup.Heal) { if (health != null) health.ServerHeal(health.MaxHealth); }   // full health (ServerHeal caps at the maximum)
            // restarts its time; never shortens a longer one already running (2026-12-09: the roulette's 60 s ability)
            else ends[(int)p].Value = System.Math.Max(ends[(int)p].Value, Now + PowerupCatalog.Duration(p));
            LastGranted.Value = (byte)p; GrantCount.Value++;
            GrantsReceived++;
            Debug.Log($"[TFNET] mejora: jugador {OwnerClientId + 1} recibe {PowerupCatalog.Name(p)}");
            return true;
        }

        /// <summary>
        /// Host, ability roulette: a temporary power-up active until <paramref name="end"/> (server time), same effect and
        /// values as always, only the length differs. Already active until then: nothing changes (no duplicate, no new
        /// notification). False if not allowed (dead, Heal, already over).
        /// </summary>
        public bool ServerGrantUntil(Powerup p, double end)
        {
            if (!IsServer || !IsSpawned || !PowerupCatalog.IsTimed(p) || (health != null && health.Dead.Value) || end <= Now) return false;
            if (ends[(int)p].Value >= end - 0.05) return false;
            ends[(int)p].Value = end;
            LastGranted.Value = (byte)p; GrantCount.Value++;
            GrantsReceived++;
            Debug.Log($"[TFNET] mejora: jugador {OwnerClientId + 1} recibe {PowerupCatalog.Name(p)} hasta {end:0.0} ({end - Now:0.0} s)");
            return true;
        }

        /// <summary>Host: ends a temporary power-up now (its effect stops on every machine at once).</summary>
        public void ServerClear(Powerup p)
        {
            if (!IsServer || !IsSpawned || !PowerupCatalog.IsTimed(p)) return;
            if (ends[(int)p].Value > 0d) ends[(int)p].Value = 0d;
        }

        /// <summary>Server time at which a temporary power-up ends (0 when never granted).</summary>
        public double EndOf(Powerup p) => PowerupCatalog.IsTimed(p) ? ends[(int)p].Value : 0d;

        /// <summary>Host: a random power-up for a supply crate (classic seven, approved probabilities), granted at once.</summary>
        public Powerup ServerGrantRandom()
        {
            var p = PowerupCatalog.RollCrate(Random.value);
            ServerGrant(p);
            return p;
        }

        void OnDeadChanged(bool was, bool dead)
        {
            if (!dead) return;
            bool any = false;
            for (int i = 0; i < ends.Length; i++) if (ends[i].Value > 0d) { ends[i].Value = 0d; any = true; }
            if (any) { ClearedOnDeath++; Debug.Log($"[TFNET] mejoras del jugador {OwnerClientId + 1} eliminadas al morir"); }
        }

        // ----------------------------------------------------------------- every machine: effects

        void Update()
        {
            if (!IsSpawned) return;
            ApplyFactors(true);
        }

        void ApplyFactors(bool on)
        {
            bool A(Powerup p) => on && IsActive(p);
            if (bazooka != null) bazooka.CooldownMultiplier = A(Powerup.FastBazooka) ? PowerupCatalog.FastBazookaCooldownFactor : 1f;
            if (thrower != null) thrower.CooldownMultiplier = A(Powerup.FastBombs) ? PowerupCatalog.FastBombsCooldownFactor : 1f;
            if (health != null) health.DamageMultiplier = A(Powerup.Shield) ? PowerupCatalog.ShieldDamageFactor : 1f;
            if (controller != null)
            {
                controller.SpeedMultiplier = A(Powerup.Speed) ? PowerupCatalog.SpeedFactor : 1f;
                // 2026-12-12: mega mega jump x4 (the bigger of the two jump power-ups wins)
                controller.JumpMultiplier = A(Powerup.MegaJump) ? PowerupCatalog.MegaJumpFactor : A(Powerup.SuperJump) ? PowerupCatalog.SuperJumpFactor : 1f;
                controller.InvertMove = A(Powerup.Inverted);                     // curse: W/S and A/D swapped
                controller.DrunkAmount = Mathf.MoveTowards(controller.DrunkAmount, A(Powerup.Drunk) ? 1f : 0f, on ? Time.deltaTime * 0.8f : 1f);
            }
        }
    }
}
