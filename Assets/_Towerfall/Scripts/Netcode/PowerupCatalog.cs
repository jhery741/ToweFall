namespace Towerfall.Netcode
{
    /// <summary>
    /// Power-ups (ability roulette, 2026-12-09, and supply crates). Temporary ones first (they index NetPowerups' end times),
    /// the instant Heal last.
    /// 2026-12-12 (user): eight new ROULETTE-ONLY abilities (the crates keep giving the original seven with their approved
    /// probabilities): mega bomb (x2), sword ultimate (slam x4), bazooka of bombs (5 s), bomb trail (20 s), infinite mines,
    /// dizziness (20 s) and reversed controls (20 s) - both curses for whoever gets them - and mega mega jump (x4).
    /// </summary>
    public enum Powerup : byte
    {
        FastBazooka = 0, FastBombs = 1, Shield = 2, Speed = 3, BigBlast = 4, SuperJump = 5,
        MegaBomb = 6, SwordUltimate = 7, BazookaBombs = 8, BombTrail = 9, InfiniteMines = 10, Drunk = 11, Inverted = 12, MegaJump = 13,
        Heal = 14,
    }

    /// <summary>Catalog of the power-ups: effects, durations and probabilities (approved 2026-12-04; Super salto 2026-12-05).</summary>
    public static class PowerupCatalog
    {
        public const int Count = 15;
        /// <summary>Temporary power-ups (Heal is instant and holds no slot). They are the first TimedCount values of the enum.</summary>
        public const int TimedCount = 14;
        /// <summary>The original seven (the supply crates only give these).</summary>
        public const int ClassicCount = 7;

        public const float FastBazookaCooldownFactor = 0.5f;   // twice the fire rate
        public const float FastBombsCooldownFactor = 0.5f;     // twice the drop rate
        public const float ShieldDamageFactor = 0.5f;          // half the damage taken
        public const float SpeedFactor = 1.6f;                 // +60 % movement (2026-12-12; was +40 %)
        public const float BigBlastRadiusFactor = 1.3f;        // +30 % explosion radius (rockets and bombs)
        public const float SuperJumpFactor = 2.2f;             // jump height x2.2 (about x1.5 the jump speed)
        /// <summary>Recuperacion restores ALL health (2026-12-05; was +30), never above the maximum.</summary>
        public const bool HealRestoresFull = true;

        // 2026-12-12: the new roulette abilities
        public const float MegaBombFactor = 2f;                // the player's bombs: radius, structure radius, block damage, push x2
        public const float SwordUltimateFactor = 4f;           // the sword's strong ability (R wave): reach, push, damage, blocks x4
        public const float MegaJumpFactor = 8f;                // jump height x8 (2026-12-12; was x4)
        public const float InfiniteMinesCooldown = 0.5f;       // seconds between mines (was 8)
        public const int InfiniteMinesLimit = 20;              // active mines per player (was 2): safety cap
        public const float BombTrailSpacing = 2f;              // one bomb every 2 m walked
        public const int ExtraBombsLimit = 20;                 // bombs of the trail / bazooka alive at once per player: safety cap
        public const float BazookaBombSpeed = 24f;             // m/s, along the aim

        public static bool IsTimed(Powerup p) => p != Powerup.Heal;
        /// <summary>2026-12-12 (user): Super salto removed from the game (weight 0 in the roulette and in the crates; the enum value stays).</summary>
        public static bool Removed(Powerup p) => p == Powerup.SuperJump;
        public static bool IsClassic(Powerup p) => p <= Powerup.SuperJump || p == Powerup.Heal;
        /// <summary>Curses: bad luck for whoever gets them in the roulette.</summary>
        public static bool IsCurse(Powerup p) => p == Powerup.Drunk || p == Powerup.Inverted;

        /// <summary>Length when granted on its own (crates; HUD bar of a short grant).</summary>
        public static float Duration(Powerup p) => p switch
        {
            Powerup.FastBazooka => 5f,
            Powerup.FastBombs => 5f,
            Powerup.Shield => 7f,
            Powerup.Speed => 7f,
            Powerup.BigBlast => 5f,
            Powerup.SuperJump => 10f,
            Powerup.Heal => 0f,
            _ => RouletteSeconds(p),
        };

        /// <summary>How long the ability lasts when it comes from the roulette (the minute, or less for these).</summary>
        public static float RouletteSeconds(Powerup p) => p switch
        {
            Powerup.BazookaBombs => 5f,
            Powerup.BombTrail => 20f,
            Powerup.Drunk => 20f,
            Powerup.Inverted => 20f,
            _ => RouletteRules.AbilitySeconds,
        };

        /// <summary>Probability in the ROULETTE, percent (sum 100): the more powerful / destructive, the rarer (2026-12-12).</summary>
        public static int Weight(Powerup p) => p switch
        {
            Powerup.FastBazooka => 11,   // 2026-12-12: Super salto's 8 % shared out among the classic ones
            Powerup.FastBombs => 11,
            Powerup.Shield => 13,
            Powerup.Speed => 9,          // stronger now (+60 %): stays at 9
            Powerup.BigBlast => 11,
            Powerup.SuperJump => 0,      // removed
            Powerup.MegaBomb => 3,
            Powerup.SwordUltimate => 3,
            Powerup.BazookaBombs => 4,
            Powerup.BombTrail => 4,
            Powerup.InfiniteMines => 5,
            Powerup.Drunk => 7,
            Powerup.Inverted => 7,
            Powerup.MegaJump => 4,
            Powerup.Heal => 8,
            _ => 0,
        };

        /// <summary>Probability in a SUPPLY CRATE, percent (sum 100): the approved 2026-12-04 values, classic seven only.</summary>
        public static int CrateWeight(Powerup p) => p switch
        {
            Powerup.FastBazooka => 17,   // 2026-12-12: Super salto's 10 % shared out
            Powerup.FastBombs => 17,
            Powerup.Shield => 22,
            Powerup.Speed => 15,
            Powerup.BigBlast => 15,
            Powerup.SuperJump => 0,      // removed
            Powerup.Heal => 14,
            _ => 0,
        };

        /// <summary>Roulette power-up for a uniform random value in [0, 1).</summary>
        public static Powerup Roll(float u01) => RollBy(u01, Weight);

        /// <summary>Crate power-up for a uniform random value in [0, 1) (classic seven, approved probabilities).</summary>
        public static Powerup RollCrate(float u01) => RollBy(u01, CrateWeight);

        static Powerup RollBy(float u01, System.Func<Powerup, int> weight)
        {
            float x = u01 * 100f, acc = 0f;
            for (int i = 0; i < Count; i++)
            {
                acc += weight((Powerup)i);
                if (x < acc) return (Powerup)i;
            }
            return Powerup.Heal;
        }

        public static string Name(Powerup p) => p switch
        {
            Powerup.FastBazooka => "Bazooka rapida",
            Powerup.FastBombs => "Bombas rapidas",
            Powerup.Shield => "Escudo reforzado",
            Powerup.Speed => "Velocidad aumentada",
            Powerup.BigBlast => "Explosion potenciada",
            Powerup.SuperJump => "Super salto",
            Powerup.MegaBomb => "Bomba megadestructiva",
            Powerup.SwordUltimate => "Espada definitiva",
            Powerup.BazookaBombs => "Bazooka de bombas",
            Powerup.BombTrail => "Rastro de bombas",
            Powerup.InfiniteMines => "Minas infinitas",
            Powerup.Drunk => "Mareo",
            Powerup.Inverted => "Controles al reves",
            Powerup.MegaJump => "Mega mega salto",
            Powerup.Heal => "Recuperacion",
            _ => "",
        };

        public static string Effect(Powerup p) => p switch
        {
            Powerup.FastBazooka => "x2 cadencia de la bazooka",
            Powerup.FastBombs => "x2 cadencia de bombas",
            Powerup.Shield => "-50 % de dano recibido",
            Powerup.Speed => "+60 % de velocidad",
            Powerup.BigBlast => "+30 % radio de explosion",
            Powerup.SuperJump => "saltos mucho mas altos",
            Powerup.MegaBomb => "tus bombas x2 en todo",
            Powerup.SwordUltimate => "onda de la espada (R) x4",
            Powerup.BazookaBombs => "la bazooka dispara bombas",
            Powerup.BombTrail => "sueltas bombas al caminar",
            Powerup.InfiniteMines => "minas sin limite ni espera",
            Powerup.Drunk => "¡estas mareado!",
            Powerup.Inverted => "¡controles invertidos!",
            Powerup.MegaJump => "saltos x8 de altura",
            Powerup.Heal => "vida al maximo",
            _ => "",
        };
    }
}
