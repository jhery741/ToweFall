using NUnit.Framework;
using Towerfall.NetGame;
using UnityEngine;

namespace Towerfall.Tests.Menu
{
    /// <summary>Online HUD layout at usual resolutions: nothing overlaps, everything on screen, big screens unchanged.</summary>
    public class HudLayoutTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new(731, 411), new(640, 360), new(800, 600), new(1024, 576), new(1024, 768), new(1280, 720),
            new(1366, 768), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160),
        };

        static bool Inside(Rect r, float w, float h) => r.xMin >= 0f && r.yMin >= 0f && r.xMax <= w + 0.01f && r.yMax <= h + 0.01f;

        [Test]
        public void FinalScreen_ResultBand_And_SummaryWithMvp_NeverOverlap_AllOnScreen()
        {
            foreach (var res in Resolutions)
            {
                float s = NetMatchHud.ScaleFor(res.x, res.y), h = res.y / s;
                foreach (var (rows, mvp) in new[] { (4, true), (4, false), (2, true), (1, false) })
                {
                    float top = MatchOverlay.ResultTop(h, rows, mvp);
                    float board = top + MatchOverlay.ResultBand, boardEnd = board + MatchOverlay.BoardHeight(rows, mvp);
                    string at = $"{res.x}x{res.y} rows {rows} mvp {mvp}";
                    Assert.GreaterOrEqual(top, 8f, at + ": result band on screen");
                    if (h >= 46f + MatchOverlay.ResultBand + MatchOverlay.BoardHeight(rows, mvp) + 8f)
                        Assert.LessOrEqual(boardEnd, h - 46f + 0.01f, at + ": summary fits above the bottom line");
                    Assert.GreaterOrEqual(board, top + 260f, at + ": summary starts below the result text");
                    if (h >= 1080f) Assert.AreEqual(h * 0.3f, top, 0.01f, at + ": big screens unchanged");
                }
            }
        }

        [Test]
        public void FivePowerups_Indicator_Notification_TopBar_NeverOverlap_AllOnScreen()
        {
            foreach (var res in Resolutions)
            {
                float s = NetMatchHud.ScaleFor(res.x, res.y), w = res.x / s, h = res.y / s;
                var ind = NetMatchHud.IndicatorRect(w, h); var note = NetMatchHud.NotificationRect(w, h); var top = NetMatchHud.TopBarRect(w, h);
                string at = $"{res.x}x{res.y} (scale {s:0.00})";
                Assert.IsTrue(Inside(ind, w, h) && Inside(note, w, h) && Inside(top, w, h), at + ": on screen");
                Assert.IsFalse(ind.Overlaps(note), at + ": indicator / notification");
                Assert.IsFalse(top.Overlaps(ind) || top.Overlaps(note), at + ": top bar");
                for (int i = 0; i < 5; i++)
                {
                    var row = NetMatchHud.PowerupRowRect(w, h, i);
                    Assert.IsTrue(Inside(row, w, h), $"{at}: power-up row {i} on screen");
                    Assert.IsFalse(row.Overlaps(ind), $"{at}: row {i} over the roulette indicator");
                    Assert.IsFalse(row.Overlaps(note), $"{at}: row {i} over the reward notification");
                    Assert.IsFalse(row.Overlaps(top), $"{at}: row {i} over the top bar");
                    if (i > 0) Assert.IsFalse(row.Overlaps(NetMatchHud.PowerupRowRect(w, h, i - 1)), $"{at}: rows {i - 1}/{i}");
                }
            }
        }

        [Test]
        public void BigScreens_KeepTheCurrentLayout_SmallOnesAreScaled()
        {
            Assert.AreEqual(1f, NetMatchHud.ScaleFor(1280, 720));
            Assert.AreEqual(1f, NetMatchHud.ScaleFor(1920, 1080));
            Assert.AreEqual(1f, NetMatchHud.ScaleFor(3840, 2160));
            Assert.AreEqual(0.8f, NetMatchHud.ScaleFor(1024, 576), 1e-4f);
            Assert.AreEqual(0.75f, NetMatchHud.ScaleFor(731, 411), 1e-4f, "small game view: scaled, never below 0.75 (text stays readable)");
        }
    }
}
