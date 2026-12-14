using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.NetGame
{
    /// <summary>Visual class of an ability in the redesigned HUD (2026-12-12). Purely cosmetic: odds are PowerupCatalog's.</summary>
    public enum HudRarity : byte { Common = 0, Epic = 1, Legendary = 2, Curse = 3 }

    /// <summary>
    /// HUD redesign (2026-12-12, "Modern Arcade Gaming UI"): palette, rarity of each ability, accented display texts and the
    /// 14 equal wheel segments. Nothing here changes a rule: probabilities, durations and results stay in PowerupCatalog /
    /// NetAbilityRoulette; the wheel only DRAWS the result the host chose.
    /// </summary>
    public static class HudStyle
    {
        public static readonly Color Bg = Hex(0x0B101B), Bg2 = Hex(0x172131), Blue = Hex(0x00BFFF), Red = Hex(0xFF304F), Green = Hex(0x39E75F),
                                     Purple = Hex(0xB44DFF), Gold = Hex(0xFFC83D), White = Hex(0xF5F7FF), Grey = Hex(0xAAB4C5);

        public static Color Hex(int rgb, float a = 1f) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        public static string Html(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static HudRarity RarityOf(Powerup p) => p switch
        {
            Powerup.InfiniteMines or Powerup.BazookaBombs or Powerup.BombTrail or Powerup.MegaJump => HudRarity.Epic,
            Powerup.MegaBomb or Powerup.SwordUltimate => HudRarity.Legendary,
            Powerup.Drunk or Powerup.Inverted => HudRarity.Curse,
            _ => HudRarity.Common,
        };

        public static Color ColorOf(HudRarity r) => r switch { HudRarity.Epic => Purple, HudRarity.Legendary => Gold, HudRarity.Curse => Red, _ => Green };
        public static Color ColorOf(Powerup p) => ColorOf(RarityOf(p));

        public static string Label(HudRarity r) => r switch
        {
            HudRarity.Epic => "PODER ÉPICO", HudRarity.Legendary => "PODER LEGENDARIO", HudRarity.Curse => "MALDICIÓN", _ => "PODER COMÚN",
        };

        public static string Name(Powerup p) => p switch
        {
            Powerup.FastBazooka => "Bazuca rápida",
            Powerup.FastBombs => "Bombas rápidas",
            Powerup.Shield => "Escudo reforzado",
            Powerup.Speed => "Velocidad aumentada",
            Powerup.BigBlast => "Explosión potenciada",
            Powerup.SuperJump => "Súper salto",
            Powerup.MegaBomb => "Bomba megadestructiva",
            Powerup.SwordUltimate => "Espada definitiva",
            Powerup.BazookaBombs => "Bazuca de bombas",
            Powerup.BombTrail => "Rastro de bombas",
            Powerup.InfiniteMines => "Minas infinitas",
            Powerup.Drunk => "Mareo",
            Powerup.Inverted => "Controles al revés",
            Powerup.MegaJump => "Mega mega salto",
            Powerup.Heal => "Recuperación",
            _ => "",
        };

        public static string Description(Powerup p) => p switch
        {
            Powerup.FastBazooka => "Doble cadencia de disparo",
            Powerup.FastBombs => "Doble cadencia de bombas",
            Powerup.Shield => "Recibes la mitad de daño",
            Powerup.Speed => "Corres un 60 % más rápido",
            Powerup.BigBlast => "Explosiones un 30 % más grandes",
            Powerup.SuperJump => "Saltos mucho más altos",
            Powerup.MegaBomb => "Tus bombas, el doble en todo",
            Powerup.SwordUltimate => "Onda de la espada (R) x4",
            Powerup.BazookaBombs => "La bazuca dispara bombas",
            Powerup.BombTrail => "Sueltas bombas al caminar",
            Powerup.InfiniteMines => "Minas sin límite ni espera",
            Powerup.Drunk => "¡Todo te da vueltas!",
            Powerup.Inverted => "Tus controles van al revés",
            Powerup.MegaJump => "Saltos ocho veces más altos",
            Powerup.Heal => "Vida al máximo al instante",
            _ => "",
        };

        // ------------------------------------------------------------------ the wheel: 14 equal segments

        /// <summary>The 14 abilities of the wheel (Super salto removed), clockwise from the pointer; rarities spread around.</summary>
        public static readonly Powerup[] WheelOrder =
        {
            Powerup.Shield, Powerup.MegaBomb, Powerup.FastBazooka, Powerup.BazookaBombs, Powerup.Drunk, Powerup.FastBombs, Powerup.InfiniteMines,
            Powerup.BigBlast, Powerup.SwordUltimate, Powerup.Speed, Powerup.BombTrail, Powerup.Inverted, Powerup.Heal, Powerup.MegaJump,
        };
        public const int Segments = 14;
        public const float SegmentAngle = 360f / Segments;

        public static int SegmentOf(Powerup p) => System.Array.IndexOf(WheelOrder, p);
        /// <summary>Centre of the segment of <paramref name="p"/>, degrees clockwise from the top.</summary>
        public static float CentreOf(Powerup p) => (Mathf.Max(0, SegmentOf(p)) + 0.5f) * SegmentAngle;

        /// <summary>Segment under the top pointer when the wheel is turned <paramref name="rotation"/> degrees clockwise.</summary>
        public static Powerup UnderPointer(float rotation)
        {
            float a = Mathf.Repeat(-rotation, 360f);
            return WheelOrder[Mathf.Clamp(Mathf.FloorToInt(a / SegmentAngle), 0, Segments - 1)];
        }

        /// <summary>A rest rotation that shows <paramref name="p"/> under the pointer (offset u in [-1,1], at most 30 % of the half width).</summary>
        public static float RestFor(Powerup p, float u) => Mathf.Repeat(-(CentreOf(p) + Mathf.Clamp(u, -1f, 1f) * SegmentAngle * 0.3f), 360f);
    }

    /// <summary>
    /// The visual spin of both wheels (HUD and bridge), on THIS machine, for THIS player's roll: it always ends on
    /// NetAbilityRoulette.Current (the host's choice), with the same 3 s timing and easing as the logic wheel.
    /// </summary>
    public static class RouletteVisual
    {
        const int Turns = 5;
        static int plannedRound = -1; static Powerup plannedResult; static float from, to, rest;

        public static float Rotation(NetAbilityRoulette r)
        {
            if (r == null || !r.IsSpawned || r.Round.Value <= 0) return rest;
            int round = r.Round.Value; var p = r.Current;
            if (round != plannedRound || p != plannedResult)
            {
                if (round != plannedRound) from = rest;          // a new spin starts from where the last one stopped
                plannedRound = round; plannedResult = p;
                float u = (Mathf.Abs((round * 7919 + (int)p * 104729) % 200) / 100f) - 1f;
                float wanted = HudStyle.RestFor(p, u);
                to = from + Turns * 360f + Mathf.Repeat(wanted - Mathf.Repeat(from, 360f), 360f);
            }
            double now = Unity.Netcode.NetworkManager.Singleton != null ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : 0d;
            float rot = RouletteRules.Rotation(now, r.SpinStart.Value, from, to, NetAbilityRoulette.Spin);
            if (now >= r.SpinStart.Value + NetAbilityRoulette.Spin) rest = to;
            return rot;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { plannedRound = -1; from = to = rest = 0f; }
    }
}
