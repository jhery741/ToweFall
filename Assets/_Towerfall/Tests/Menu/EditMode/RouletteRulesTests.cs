using System.Linq;
using NUnit.Framework;
using Towerfall.NetGame;
using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    /// <summary>Ability roulette (2026-12-09): calendar, wheel sections, spin and HUD layout.</summary>
    public class RouletteRulesTests
    {
        static float M(int min, int sec) => min * 60 + sec;

        [Test]
        public void Catalog_NewAbilities_RouletteOnly_RarerWhenStronger_Durations_CratesUnchanged()
        {
            // 2026-12-12: 15 abilities in the roulette (sum 100), crates keep the classic seven at the approved 2026-12-04 odds
            int sum = 0, crate = 0;
            for (int i = 0; i < PowerupCatalog.Count; i++) { sum += PowerupCatalog.Weight((Powerup)i); crate += PowerupCatalog.CrateWeight((Powerup)i); }
            Assert.AreEqual(100, sum); Assert.AreEqual(100, crate);
            Assert.AreEqual(15, PowerupCatalog.Count); Assert.AreEqual(PowerupCatalog.TimedCount, (int)Powerup.Heal);
            foreach (var p in new[] { Powerup.MegaBomb, Powerup.SwordUltimate, Powerup.BazookaBombs, Powerup.BombTrail, Powerup.InfiniteMines, Powerup.Drunk, Powerup.Inverted, Powerup.MegaJump })
            {
                Assert.IsFalse(PowerupCatalog.IsClassic(p)); Assert.AreEqual(0, PowerupCatalog.CrateWeight(p), $"{p}: never in a crate");
                Assert.Greater(PowerupCatalog.Weight(p), 0, $"{p}: in the roulette");
                Assert.IsNotEmpty(PowerupCatalog.Name(p)); Assert.IsNotEmpty(PowerupCatalog.Effect(p));
            }
            Assert.AreEqual(22, PowerupCatalog.CrateWeight(Powerup.Shield)); Assert.AreEqual(14, PowerupCatalog.CrateWeight(Powerup.Heal));
            // the most destructive ones are the rarest
            int strongest = Mathf.Max(PowerupCatalog.Weight(Powerup.MegaBomb), PowerupCatalog.Weight(Powerup.SwordUltimate));
            for (int i = 0; i < PowerupCatalog.Count; i++)
                if (PowerupCatalog.IsClassic((Powerup)i) && !PowerupCatalog.Removed((Powerup)i)) Assert.Greater(PowerupCatalog.Weight((Powerup)i), strongest, $"{(Powerup)i} more common than the mega abilities");
            // lengths: 5 s bazooka of bombs, 20 s trail and curses, the minute for the rest
            Assert.AreEqual(5f, PowerupCatalog.RouletteSeconds(Powerup.BazookaBombs));
            Assert.AreEqual(20f, PowerupCatalog.RouletteSeconds(Powerup.BombTrail));
            Assert.AreEqual(20f, PowerupCatalog.RouletteSeconds(Powerup.Drunk)); Assert.AreEqual(20f, PowerupCatalog.RouletteSeconds(Powerup.Inverted));
            Assert.AreEqual(30f, PowerupCatalog.RouletteSeconds(Powerup.MegaBomb)); Assert.AreEqual(30f, PowerupCatalog.RouletteSeconds(Powerup.Shield));
            Assert.IsTrue(PowerupCatalog.IsCurse(Powerup.Drunk) && PowerupCatalog.IsCurse(Powerup.Inverted) && !PowerupCatalog.IsCurse(Powerup.MegaJump));
            Assert.AreEqual(2f, PowerupCatalog.MegaBombFactor); Assert.AreEqual(4f, PowerupCatalog.SwordUltimateFactor); Assert.AreEqual(8f, PowerupCatalog.MegaJumpFactor);
            // rolls: crates never give a new one; the roulette gives every one (10k uniform samples)
            var seen = new System.Collections.Generic.HashSet<Powerup>();
            for (int k = 0; k < 10000; k++)
            {
                float u = k / 10000f;
                Assert.IsTrue(PowerupCatalog.IsClassic(PowerupCatalog.RollCrate(u)));
                seen.Add(PowerupCatalog.Roll(u));
            }
            Assert.AreEqual(14, seen.Count, "every ability but the removed Super salto can come out of the roulette");
        }

        [Test]
        public void HudWheel_14EqualSegments_ByRarity_NoSuperJump_EveryRestShowsItsAbility_OddsUntouched()
        {
            var order = Towerfall.NetGame.HudStyle.WheelOrder;
            Assert.AreEqual(14, order.Length);
            Assert.AreEqual(14, order.Distinct().Count());
            CollectionAssert.DoesNotContain(order, Powerup.SuperJump);
            for (int i = 0; i < PowerupCatalog.Count; i++)
                if (PowerupCatalog.Weight((Powerup)i) > 0) CollectionAssert.Contains(order, (Powerup)i, "every ability that can come out is on the wheel");
            Assert.AreEqual(Towerfall.NetGame.HudRarity.Legendary, Towerfall.NetGame.HudStyle.RarityOf(Powerup.MegaBomb));
            Assert.AreEqual(Towerfall.NetGame.HudRarity.Epic, Towerfall.NetGame.HudStyle.RarityOf(Powerup.MegaJump));
            Assert.AreEqual(Towerfall.NetGame.HudRarity.Curse, Towerfall.NetGame.HudStyle.RarityOf(Powerup.Inverted));
            Assert.AreEqual(Towerfall.NetGame.HudRarity.Common, Towerfall.NetGame.HudStyle.RarityOf(Powerup.Heal));
            foreach (var p in order)
                foreach (float u in new[] { -1f, -0.5f, 0f, 0.5f, 1f })
                    foreach (float turns in new[] { 0f, 360f, 1800f })
                        Assert.AreEqual(p, Towerfall.NetGame.HudStyle.UnderPointer(Towerfall.NetGame.HudStyle.RestFor(p, u) + turns), $"{p} u {u}");
            // the drawing does not touch the real odds (sum 100, Super salto 0)
            Assert.AreEqual(100, Enumerable.Range(0, PowerupCatalog.Count).Sum(i => PowerupCatalog.Weight((Powerup)i)));
            Assert.AreEqual(0, PowerupCatalog.Weight(Powerup.SuperJump));
        }

        [Test]
        public void Calendar_15sWait_3sSpin_30sAbility_Repeating_TwelveRoulettes()
        {
            // 2026-12-12 (later): ability 30 s, waiting 15 s, repeated through the 10-minute match
            Assert.AreEqual(600f, RouletteRules.MatchSeconds);
            Assert.AreEqual(3f, RouletteRules.SpinSeconds);
            Assert.AreEqual(30f, RouletteRules.AbilitySeconds);
            Assert.AreEqual(15f, RouletteRules.ChargeSeconds);
            Assert.AreEqual(12, RouletteRules.SpinTimes.Length); Assert.AreEqual(RouletteRules.Rounds, RouletteRules.SpinTimes.Length);
            Assert.AreEqual(15f, RouletteRules.SpinTimes[0], "first roulette after 15 s");
            Assert.AreEqual(M(1, 3), RouletteRules.SpinTimes[1]); Assert.AreEqual(M(9, 3), RouletteRules.SpinTimes[11]);
            for (int i = 0; i + 1 < RouletteRules.SpinTimes.Length; i++)
                Assert.AreEqual(15f, RouletteRules.SpinTimes[i + 1] - (RouletteRules.SpinTimes[i] + 33f), 1e-3f, $"15 s after ability {i + 1}");
            Assert.AreEqual(M(9, 36), RouletteRules.SpinTimes[11] + 33f, "last ability ends 9:36");
            Assert.AreEqual(-1, RouletteRules.Due(14.9f, 0, RouletteRules.SpinTimes));
            Assert.AreEqual(0, RouletteRules.Due(15f, 0, RouletteRules.SpinTimes));
            Assert.AreEqual(-1, RouletteRules.Due(599f, 12, RouletteRules.SpinTimes), "no 13th roulette");
            Assert.AreEqual(-2, RouletteRules.Due(60f, 0, RouletteRules.SpinTimes), "a missed window is skipped");
            Assert.AreEqual(RouletteRules.Phase.Active, RouletteRules.PhaseAt(47.9, 1, 15));
            Assert.AreEqual(RouletteRules.Phase.Waiting, RouletteRules.PhaseAt(48, 1, 15));
            Assert.AreEqual(RouletteRules.Phase.Finished, RouletteRules.PhaseAt(576, 12, 543));
            // the short abilities keep their own time inside the 30 s
            Assert.AreEqual(5f, PowerupCatalog.RouletteSeconds(Powerup.BazookaBombs)); Assert.AreEqual(20f, PowerupCatalog.RouletteSeconds(Powerup.Drunk));
            Assert.AreEqual(30f, PowerupCatalog.RouletteSeconds(Powerup.Shield));
        }

        [Test]
        public void Wheel_OneSectionPerAbility_SizedByProbability_SpinStopsOnTheResult()
        {
            float sum = 0f, expectStart = 0f;
            for (int i = 0; i < PowerupCatalog.Count; i++)
            {
                var p = (Powerup)i;
                RouletteRules.Section(p, out float s, out float w);
                Assert.AreEqual(expectStart, s, 1e-3f, $"{p} starts where the previous ends");
                Assert.AreEqual(PowerupCatalog.Weight(p) * 3.6f, w, 1e-3f, $"{p} size = its probability");
                if (w > 0f) Assert.AreEqual(p, RouletteRules.UnderPointer(-(s + w * 0.5f)), $"{p} under the pointer when its centre is at the top");
                expectStart += w; sum += w;
            }
            Assert.AreEqual(RouletteRules.Sections, PowerupCatalog.Count);
            Assert.AreEqual(360f, sum, 1e-3f, "the whole circle");
            // every result, from any rest position, with any offset: the wheel stops inside that section, after 5+ turns
            foreach (float from in new[] { 0f, 37f, 359f, 1234.5f })
                for (int i = 0; i < PowerupCatalog.Count; i++)
                    foreach (float u in new[] { -1f, -0.3f, 0f, 0.6f, 1f })
                    {
                        var p = (Powerup)i;
                        if (PowerupCatalog.Weight(p) == 0) continue;                 // removed (Super salto): never a result
                        float to = RouletteRules.SpinTarget(from, p, u);
                        Assert.AreEqual(p, RouletteRules.UnderPointer(to), $"{p} from {from} u {u}");
                        Assert.GreaterOrEqual(to - from, RouletteRules.Turns * 360f, "at least 5 full turns");
                        Assert.Less(to - from, (RouletteRules.Turns + 1) * 360f);
                        // never on a border: at most 35 % of the width from the centre, so 15 % of the width from each edge
                        RouletteRules.Section(p, out float s, out float w);
                        float a = Mathf.Repeat(-to, 360f);
                        Assert.GreaterOrEqual(Mathf.Min(a - s, s + w - a), w * 0.15f - 1e-2f, "well inside the section");
                    }
            // the spin: starts at "from", slows down, ends exactly at "to" after 3 s and stays there
            float f0 = 10f, t0 = RouletteRules.SpinTarget(10f, Powerup.Shield, 0f);
            Assert.AreEqual(f0, RouletteRules.Rotation(100, 100, f0, t0), 1e-3f);
            Assert.AreEqual(t0, RouletteRules.Rotation(103, 100, f0, t0), 1e-3f);
            Assert.AreEqual(t0, RouletteRules.Rotation(150, 100, f0, t0), 1e-3f);
            float prev = f0, prevStep = float.MaxValue;
            for (int k = 1; k <= 30; k++)
            {
                float r = RouletteRules.Rotation(100 + k * 0.1, 100, f0, t0);
                Assert.GreaterOrEqual(r, prev, "always forwards");
                Assert.LessOrEqual(r - prev, prevStep + 1e-3f, "slowing down");
                prevStep = r - prev; prev = r;
            }
        }

        [Test]
        public void HudWheel_DoesNotCoverIndicator_PowerupRows_Notification_OnUsualScreens()
        {
            foreach (var res in new[] { new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) })
            {
                float s = NetMatchHud.ScaleFor(res.x, res.y), w = res.x / s, h = res.y / s;
                var wheel = NetMatchHud.RouletteWheelRect(w, h); var name = NetMatchHud.RouletteNameRect(w, h);
                string at = $"{res.x}x{res.y}";
                Assert.IsTrue(wheel.yMin >= 0f && name.yMax <= h && wheel.xMin >= 0f, at + ": on screen");
                Assert.IsFalse(wheel.Overlaps(NetMatchHud.IndicatorRect(w, h)), at + ": indicator");
                Assert.IsFalse(wheel.Overlaps(NetMatchHud.NotificationRect(w, h)) || name.Overlaps(NetMatchHud.NotificationRect(w, h)), at + ": notification");
                for (int i = 0; i < 3; i++)
                    Assert.IsFalse(name.Overlaps(NetMatchHud.PowerupRowRect(w, h, i)) || wheel.Overlaps(NetMatchHud.PowerupRowRect(w, h, i)), $"{at}: power-up row {i}");
            }
        }
    }
}
