using NUnit.Framework;
using Towerfall.NetGame;
using Towerfall.Netcode;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    public class MatchExtrasRulesTests
    {
        [Test]
        public void TimeUp_MoreSpawnersWins_ThenKills_ThenDraw()
        {
            Assert.AreEqual(MatchResult.RedWins, MatchExtrasRules.TimeUpResult(3, 1, 0, 9));
            Assert.AreEqual(MatchResult.BlueWins, MatchExtrasRules.TimeUpResult(0, 2, 5, 0));
            Assert.AreEqual(MatchResult.BlueWins, MatchExtrasRules.TimeUpResult(2, 2, 3, 4));
            Assert.AreEqual(MatchResult.RedWins, MatchExtrasRules.TimeUpResult(2, 2, 4, 3));
            Assert.AreEqual(MatchResult.Draw, MatchExtrasRules.TimeUpResult(2, 2, 3, 3));
            Assert.AreEqual(MatchResult.Draw, MatchExtrasRules.TimeUpResult(-1, -1, 0, 0), "maps without spawners: kills only");
        }

        [Test]
        public void Pick_NeverRepeatsThePreviousEvent_AndCoversTheOthers()
        {
            foreach (MatchEvent prev in new[] { MatchEvent.None, MatchEvent.Meteors, MatchEvent.Earthquake, MatchEvent.Wind, MatchEvent.Supplies })
            {
                var seen = new System.Collections.Generic.HashSet<MatchEvent>();
                for (int i = 0; i < 1000; i++)
                {
                    var e = MatchExtrasRules.Pick((i + 0.5f) / 1000f, prev);
                    Assert.AreNotEqual(prev, e);
                    Assert.AreNotEqual(MatchEvent.None, e);
                    seen.Add(e);
                }
                Assert.AreEqual(prev == MatchEvent.None ? 4 : 3, seen.Count, prev.ToString());
            }
        }

        [Test]
        public void Events_HaveDurationTitleAndHint()
        {
            foreach (MatchEvent e in new[] { MatchEvent.Meteors, MatchEvent.Earthquake, MatchEvent.Wind, MatchEvent.Supplies })
            {
                Assert.Greater(MatchExtrasRules.Duration(e), 0f, e.ToString());
                Assert.IsNotEmpty(MatchExtrasRules.Title(e));
                Assert.IsNotEmpty(MatchExtrasRules.Hint(e));
            }
        }

        [Test]
        public void SuperJump_RemovedFromRouletteAndCrates_2026_12_12()
        {
            Assert.IsTrue(PowerupCatalog.Removed(Powerup.SuperJump));
            Assert.AreEqual(0, PowerupCatalog.Weight(Powerup.SuperJump), "never in the roulette");
            Assert.AreEqual(0, PowerupCatalog.CrateWeight(Powerup.SuperJump), "never in a crate");
            for (int k = 0; k < 2000; k++) { Assert.AreNotEqual(Powerup.SuperJump, PowerupCatalog.Roll(k / 2000f)); Assert.AreNotEqual(Powerup.SuperJump, PowerupCatalog.RollCrate(k / 2000f)); }
            Assert.AreEqual(1.6f, PowerupCatalog.SpeedFactor, 1e-4f, "speed +60 %");
            Assert.AreEqual(8f, PowerupCatalog.MegaJumpFactor, "mega mega jump x8");
            Assert.AreEqual(PowerupCatalog.TimedCount, (int)Powerup.Heal, "timed power-ups come first, Heal last");
        }

        // Reference formulas (copied from the code as it was): the ORIGINAL rocket push before 2026-12-05 and the
        // distance curve of 2026-12-05 (x3 up to 2 m, smooth to x1 at 3.2 m, caps 24 / 9 m/s).
        static float OriginalLinear(float d, float r, float max) => d >= r ? 0f : max * (1f - d / r);
        static float Curve(float d, float r, float max, float scale)
        {
            if (d >= r) return 0f;
            float f = d <= 2f ? 3f : d >= 3.2f ? 1f : Mathf.Lerp(3f, 1f, Smooth((d - 2f) / 1.2f));
            float capScale = Mathf.Clamp(scale, 1f, 1.5f);
            return Mathf.Min(max * (1f - d / r) * f * scale, 24f * capScale);
        }
        static float Smooth(float t) => t * t * (3f - 2f * t);
        static float Push(Towerfall.Combat.PushKind k, float d, float r) => Towerfall.Combat.ExplosionPush.Velocity(k, new Vector3(d, 0f, 0f), r, 12f).magnitude;

        [Test]
        public void Push_PerKind_RocketBackToOriginal_BombX3_MineAndMeteorUnchanged()
        {
            const float max = 12f, rocketR = 3.5f, bombR = 4.5f, mineR = 2.8f, meteorR = 3.2f;
            var log = new System.Text.StringBuilder();
            foreach (float d in new[] { 0.5f, 1f, 1.5f, 2f, 2.5f, 3f, 3.4f })
            {
                float rocket = Push(Towerfall.Combat.PushKind.Rocket, d, rocketR);
                Assert.AreEqual(OriginalLinear(d, rocketR, max), rocket, 1e-3f, $"rocket at {d} m = original linear push");
                log.Append($"cohete {d} m: {rocket:0.00} (curva compartida daba {Curve(d, rocketR, max, 1f):0.00}); ");
            }
            foreach (float d in new[] { 2.5f, 3f, 3.5f, 4f, 4.3f })
            {
                float bomb = Push(Towerfall.Combat.PushKind.Bomb, d, bombR);
                Assert.AreEqual(Curve(d, bombR, max, 1f) * 3f, bomb, 0.02f, $"bomb at {d} m = x3 the curve");
                log.Append($"bomba {d} m: {bomb:0.00}; ");
            }
            Assert.LessOrEqual(Push(Towerfall.Combat.PushKind.Bomb, 1f, bombR), 36f + 1e-3f, "bomb cap 36 m/s near the centre");
            foreach (float d in new[] { 0.5f, 1f, 2f, 2.5f })
            {
                Assert.AreEqual(Curve(d, mineR, max, 1f), Push(Towerfall.Combat.PushKind.Mine, d, mineR), 0.02f, $"mine at {d} m unchanged");
                Assert.AreEqual(Curve(d, meteorR, max, 1f), Push(Towerfall.Combat.PushKind.Meteor, d, meteorR), 0.02f, $"meteor at {d} m unchanged");
            }
            // caps of the curve kinds
            var up = Towerfall.Combat.ExplosionPush.Velocity(Towerfall.Combat.PushKind.Mine, new Vector3(0f, 0.2f, 0f), mineR, max);
            Assert.LessOrEqual(up.y, Towerfall.Combat.ExplosionSystem.MaxVerticalPush + 1e-3f, "mine vertical cap");
            Assert.AreEqual(1.35f, Towerfall.Combat.ExplosionSystem.StructureDamageMultiplier, 1e-4f, "destruction unchanged (+35 %)");
            TestContext.WriteLine(log.ToString());
        }

        static PlayerStat St(ulong id, int k, int d, int dmg, int p = 0, byte team = 0) => new PlayerStat { ClientId = id, Team = team, Kills = k, Deaths = d, Damage = dmg, Pickups = p };

        [Test]
        public void Mvp_HostRule_Deterministic_TieBreaks_OrderIndependent()
        {
            Assert.AreEqual(-1, MatchExtrasRules.PickMvp(new PlayerStat[0]), "no stats, no MVP");
            // score = kills x100 + damage - deaths x20
            var a = St(0, 2, 1, 150); var b = St(1, 1, 0, 300); var c = St(2, 0, 3, 90); var d = St(3, 2, 0, 100);
            Assert.AreEqual(330, MatchExtrasRules.MvpScore(a));
            Assert.AreEqual(400, MatchExtrasRules.MvpScore(b));
            var list = new[] { a, b, c, d };
            Assert.AreEqual(1UL, list[MatchExtrasRules.PickMvp(list)].ClientId, "highest score (400)");
            // same answer in any order
            foreach (var order in new[] { new[] { d, c, b, a }, new[] { c, a, d, b }, new[] { b, d, a, c } })
                Assert.AreEqual(1UL, order[MatchExtrasRules.PickMvp(order)].ClientId, "order independent");
            // ties: same score -> more kills -> fewer deaths -> more damage -> more crates -> lower client id
            var t1 = St(5, 2, 0, 0); var t2 = St(6, 1, 0, 100);               // both 200
            Assert.AreEqual(5UL, new[] { t2, t1 }[MatchExtrasRules.PickMvp(new[] { t2, t1 })].ClientId, "more kills");
            var t3 = St(7, 1, 1, 120); var t4 = St(8, 1, 0, 100);             // both 200
            Assert.AreEqual(8UL, new[] { t3, t4 }[MatchExtrasRules.PickMvp(new[] { t3, t4 })].ClientId, "fewer deaths");
            var t5 = St(9, 0, 0, 0, 2); var t6 = St(10, 0, 0, 0, 1);
            Assert.AreEqual(9UL, new[] { t6, t5 }[MatchExtrasRules.PickMvp(new[] { t6, t5 })].ClientId, "more crates");
            var t7 = St(12, 0, 0, 0); var t8 = St(11, 0, 0, 0);
            Assert.AreEqual(11UL, new[] { t7, t8 }[MatchExtrasRules.PickMvp(new[] { t7, t8 })].ClientId, "all equal: lowest client id");
        }

        [Test]
        public void Push_KindsAreIndependent_NoSharedState()
        {
            // alternate kinds in any order: each one always gives its own value (nothing is left over from another)
            float r0 = Push(Towerfall.Combat.PushKind.Rocket, 2f, 3.5f);
            float b0 = Push(Towerfall.Combat.PushKind.Bomb, 3f, 4.5f);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(b0, Push(Towerfall.Combat.PushKind.Bomb, 3f, 4.5f), 1e-5f);
                Assert.AreEqual(r0, Push(Towerfall.Combat.PushKind.Rocket, 2f, 3.5f), 1e-5f);
            }
            Assert.AreEqual(2.5f, NetBomb.DamageFactor, 1e-5f, "bomb damage x2.5 kept");
            Assert.AreEqual(3f, NetBomb.PushFactor, 1e-5f, "bomb push x3 kept");
        }

        [Test]
        public void WindPlus30PercentMore_Meteors36_Quake_Plus40Percent()
        {
            Assert.AreEqual(0.16f * 1.4f, NetMatchDirector.QuakeCameraShake, 1e-4f, "quake camera +40 %");
            Assert.AreEqual(7f * 1.4f, NetPlayerAnimFx.QuakeSwayRoll, 1e-4f, "quake body roll +40 %");
            Assert.AreEqual(5f * 1.4f, NetPlayerAnimFx.QuakeSwayPitch, 1e-4f, "quake body pitch +40 %");
            Assert.AreEqual(MatchExtrasRules.Duration(MatchEvent.Wind), 15f, "wind duration kept");
            Assert.AreEqual(MatchExtrasRules.Duration(MatchEvent.Earthquake), 7f, "quake duration kept");
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Towerfall/Prefabs/Net/PF_NetMatch.prefab");
            var so = new UnityEditor.SerializedObject(prefab.GetComponent<NetMatchDirector>());
            Assert.AreEqual(6.5f * 1.4f * 1.3f, so.FindProperty("windSpeed").floatValue, 1e-3f, "wind +40 % and then +30 % (2026-12-12) on the prefab");
            Assert.AreEqual(36, so.FindProperty("meteorCount").intValue, "meteors x2 (2026-12-12)");
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(LayerMask.NameToLayer("Player"), LayerMask.NameToLayer("Debris")), "players collide with the pieces of a destroyed structure (2026-12-12)");
            void Near(Vector2 want, Vector2 got, string what) { Assert.AreEqual(want.x, got.x, 1e-3f, what); Assert.AreEqual(want.y, got.y, 1e-3f, what); }
            Near(new Vector2(2.5f, 4.5f) * 1.4f, so.FindProperty("quakeShoveSpeed").vector2Value, "quake shove +40 %");
            Near(new Vector2(0.6f, 1.8f) * 1.4f, so.FindProperty("quakeShoveUp").vector2Value, "quake lift +40 %");
            Near(new Vector2(0.45f, 0.75f), so.FindProperty("quakeShoveEvery").vector2Value, "quake frequency kept");
        }

        [Test]
        public void Wind_BlowsAcrossTheBridge_NotAlongIt()
        {
            foreach (var axis in new[] { Vector3.forward, Vector3.right })
                for (int i = 0; i < 20; i++)
                {
                    var w = MatchExtrasRules.WindAcross(axis, i / 20f, -1f + i / 10f);
                    Assert.AreEqual(0f, w.y, 1e-5f);
                    Assert.AreEqual(1f, w.magnitude, 1e-4f);
                    Assert.Less(Mathf.Abs(Vector3.Dot(w, axis)), 0.16f, "at most ~15 % toward the towers");
                }
            Assert.Less(Vector3.Dot(MatchExtrasRules.WindAcross(Vector3.forward, 0.2f, 0f), MatchExtrasRules.WindAcross(Vector3.forward, 0.8f, 0f)), -0.9f, "both sides");
        }

        [Test]
        public void OverlayLayout_DoesNotOverlapTheExistingHud([Values(1280f, 1920f)] float w, [Values(720f, 1080f)] float h)
        {
            var fixedRects = new System.Collections.Generic.List<Rect>
            {
                NetMatchHud.TopBarRect(w, h), NetMatchHud.IndicatorRect(w, h), NetMatchHud.NotificationRect(w, h),
                MatchOverlay.TimerRect(w, h), MatchOverlay.EventRect(w, h), MatchOverlay.HealthRect(w, h), MatchOverlay.HelpRect(w, h),
            };
            for (int i = 0; i < MatchOverlay.Slots; i++) fixedRects.Add(MatchOverlay.SlotRect(w, h, i));
            int feedStart = fixedRects.Count;
            for (int i = 0; i < 6; i++) fixedRects.Add(MatchOverlay.FeedRect(w, h, i));
            for (int i = 0; i < 3; i++) fixedRects.Add(NetMatchHud.PowerupRowRect(w, h, i));
            for (int a = 0; a < fixedRects.Count; a++)
            {
                Assert.IsTrue(fixedRects[a].xMin >= 0 && fixedRects[a].xMax <= w && fixedRects[a].yMin >= 0 && fixedRects[a].yMax <= h, $"rect {a} off screen");
                for (int b = a + 1; b < fixedRects.Count; b++)
                {
                    bool bothFeed = a >= feedStart && a < feedStart + 6 && b >= feedStart && b < feedStart + 6;
                    if (!bothFeed) Assert.IsFalse(fixedRects[a].Overlaps(fixedRects[b]), $"rects {a} and {b} overlap at {w}x{h}: {fixedRects[a]} {fixedRects[b]}");
                }
            }
        }
    }
}
