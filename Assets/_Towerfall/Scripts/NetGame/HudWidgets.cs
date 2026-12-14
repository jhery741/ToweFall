using System.Collections.Generic;
using TMPro;
using Towerfall.Gameplay;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using static Towerfall.NetGame.HudUi;

namespace Towerfall.NetGame
{
    /// <summary>Shared context of the redesigned HUD widgets (2026-12-12): skin, fonts, materials, sound and the canvas.</summary>
    public sealed class HudContext
    {
        public HudSkin Skin; public RectTransform Root; public Material TitleShadow, BodyShadow, SemiShadow;
        public System.Action<AudioClip, float> Play;
        public double Now => NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : 0d;
    }

    // ====================================================================== top bar

    /// <summary>Blue / red team panels with the spawners each team still has (real data), title, match clock and session line.</summary>
    public sealed class HudTopBar
    {
        HudContext c; RectTransform root; TextMeshProUGUI blueNum, redNum, timer, info, mine; Image timerPlate, clockIcon;
        public RectTransform Root;
        int lastBlue = int.MinValue, lastRed = int.MinValue, lastSecs = -1; string lastInfo;

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "TopBar", new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(1200f, 216f), new Vector2(0.5f, 1f));
            Root = root;
            Panel(s.TopBlue, HudStyle.Blue, -350f, out blueNum, true);
            Panel(s.TopRed, HudStyle.Red, 350f, out redNum, false);
            Img(root, "Centre", s.TopCentre, Color.white, new Vector2(0f, -70f), new Vector2(560f, 140f), new Vector2(0.5f, 1f));
            Img(root, "Crown", s.IconCrown, HudStyle.Red, new Vector2(0f, -22f), new Vector2(40f, 32f), new Vector2(0.5f, 1f));
            var title = Txt(root, "Title", s.Title, 50f, Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(520f, 64f), "TOWERFALL");
            var tr = title.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 1f); tr.anchoredPosition = new Vector2(0f, -68f);
            title.fontSharedMaterial = c.TitleShadow; title.enableVertexGradient = true;
            title.colorGradient = new VertexGradient(Color.white, Color.white, new Color(0.7f, 0.78f, 0.9f), new Color(0.7f, 0.78f, 0.9f));
            title.characterSpacing = 4f;
            timerPlate = Img(root, "TimerPlate", s.TopTimer, Color.white, new Vector2(0f, -150f), new Vector2(300f, 80f), new Vector2(0.5f, 1f));
            clockIcon = Img(timerPlate.transform, "Clock", s.IconClock, Color.white, new Vector2(-62f, 2f), new Vector2(40f, 40f));
            timer = Txt(timerPlate.transform, "Time", s.Body, 50f, Color.white, TextAlignmentOptions.Center, new Vector2(22f, 2f), new Vector2(180f, 60f), "--:--");
            timer.fontSharedMaterial = c.BodyShadow;
            info = Txt(root, "Info", s.BodySemi, 20f, HudStyle.Grey, TextAlignmentOptions.Center, Vector2.zero, new Vector2(700f, 26f));
            var ir = info.rectTransform; ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 1f); ir.anchoredPosition = new Vector2(0f, -206f);
            info.fontSharedMaterial = c.SemiShadow;
            mine = Txt(root, "Mine", s.Body, 20f, Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(160f, 24f), "TU EQUIPO");
            mine.rectTransform.anchorMin = mine.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            mine.fontSharedMaterial = c.BodyShadow;
        }

        void Panel(Sprite sprite, Color col, float x, out TextMeshProUGUI num, bool left)
        {
            var s = c.Skin;
            var p = Img(root, left ? "Blue" : "Red", sprite, Color.white, new Vector2(x, -66f), new Vector2(440f, 120f), new Vector2(0.5f, 1f));
            Img(p.transform, "Tower", s.IconTower, col, new Vector2(left ? -70f : 70f, 0f), new Vector2(66f, 66f));
            num = Txt(p.transform, "Spawners", s.Title, 58f, Color.white, TextAlignmentOptions.Center, new Vector2(left ? 40f : -40f, 8f), new Vector2(140f, 64f), "0");
            num.fontSharedMaterial = c.TitleShadow;
            var cap = Txt(p.transform, "Caption", s.BodySemi, 18f, A(col, 0.95f), TextAlignmentOptions.Center, new Vector2(left ? 40f : -40f, -32f), new Vector2(180f, 22f), "SPAWNERS");
            cap.characterSpacing = 6f;
        }

        public void Tick(PlayerIdentity me, NetMatchDirector d, NetMatchState m, string code, int players)
        {
            int blue = m != null ? m.BlueSpawners.Value : -1, red = m != null ? m.RedSpawners.Value : -1;
            if (blue != lastBlue) { lastBlue = blue; blueNum.text = blue < 0 ? "-" : blue.ToString(); }
            if (red != lastRed) { lastRed = red; redNum.text = red < 0 ? "-" : red.ToString(); }
            float left = d != null && d.IsSpawned ? d.TimeLeft : -1f;
            int secs = left < 0f ? -1 : Mathf.CeilToInt(left);
            if (secs != lastSecs)
            {
                lastSecs = secs; timer.text = secs < 0 ? "--:--" : $"{secs / 60:00}:{secs % 60:00}";
                timer.color = secs >= 0 && secs <= 60 ? HudStyle.Red : Color.white;
                clockIcon.color = timer.color;
            }
            if (secs >= 0 && secs <= 30) timerPlate.transform.localScale = Vector3.one * (1f + 0.03f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)));
            else timerPlate.transform.localScale = Vector3.one;
            string inf = $"SALA {code}   ·   {players}/{NetSessionService.MaxPlayers} JUGADORES   ·   ESC PAUSA";
            if (inf != lastInfo) { lastInfo = inf; info.text = inf; }
            bool has = me != null;
            mine.gameObject.SetActive(has);
            if (has)
            {
                bool redTeam = me.Team == Team.Red;
                mine.color = redTeam ? HudStyle.Red : HudStyle.Blue;
                mine.rectTransform.anchoredPosition = new Vector2(redTeam ? 350f : -350f, -196f);
            }
        }
    }

    // ====================================================================== map event alerts

    /// <summary>Meteor rain / earthquake / wind / supplies: a horizontal card under the clock, with its countdown and duration.</summary>
    public sealed class HudEventAlert
    {
        HudContext c; RectTransform root; CanvasGroup group; Image fill, frame, icon, warnL, warnR, arrow; TextMeshProUGUI title, sub;
        MatchEvent shown; double shownStart; float alpha, appear; string lastSub; float hideAt = -1f;
        public MatchEvent Showing => alpha > 0.01f ? shown : MatchEvent.None;
        public int Alerts { get; private set; }
        public RectTransform Root;

        public static Color ColorOf(MatchEvent e) => e switch
        {
            MatchEvent.Meteors => HudStyle.Hex(0xFF5A1F), MatchEvent.Earthquake => HudStyle.Hex(0xFFB020), MatchEvent.Wind => HudStyle.Hex(0x5FD3FF), _ => HudStyle.Green,
        };
        public static string TitleOf(MatchEvent e) => e switch
        {
            MatchEvent.Meteors => "LLUVIA DE METEORITOS", MatchEvent.Earthquake => "TERREMOTO", MatchEvent.Wind => "VIENTO FUERTE", MatchEvent.Supplies => "SUMINISTROS", _ => "",
        };

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "EventAlert", new Vector2(0.5f, 1f), new Vector2(0f, -292f), new Vector2(880f, 112f));
            Root = root;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
            fill = Stretch(Img(root, "Fill", s.HexFill, A(HudStyle.Bg, 0.9f), Vector2.zero, Vector2.zero, null, true));
            frame = Stretch(Img(root, "Frame", s.HexFrame, Color.white, Vector2.zero, Vector2.zero, null, true));
            warnL = Img(root, "WarnL", s.IconWarning, HudStyle.Gold, new Vector2(-375f, 0f), new Vector2(56f, 56f));
            warnR = Img(root, "WarnR", s.IconWarning, HudStyle.Gold, new Vector2(375f, 0f), new Vector2(56f, 56f));
            icon = Img(root, "Icon", s.IconMeteor, Color.white, new Vector2(-280f, 0f), new Vector2(92f, 92f));
            title = Txt(root, "Title", s.Title, 42f, Color.white, TextAlignmentOptions.Center, new Vector2(40f, 16f), new Vector2(600f, 50f));
            title.fontStyle = FontStyles.Italic; title.fontSharedMaterial = c.TitleShadow;
            sub = Txt(root, "Sub", s.BodySemi, 28f, Color.white, TextAlignmentOptions.Center, new Vector2(40f, -26f), new Vector2(600f, 34f));
            sub.fontSharedMaterial = c.SemiShadow;
            arrow = Img(root, "Arrow", s.IconArrow, Color.white, new Vector2(300f, -26f), new Vector2(34f, 34f));
            root.gameObject.SetActive(false);
        }

        public void Tick(NetMatchDirector d, float dt)
        {
            var e = d != null && d.IsSpawned ? d.CurrentEvent : MatchEvent.None;
            if (e != MatchEvent.None && (e != shown || d.EventStart.Value != shownStart))
            {
                shown = e; shownStart = d.EventStart.Value; appear = 0f; hideAt = -1f; Alerts++;
                var col = ColorOf(e);
                frame.color = col; fill.color = Color.Lerp(A(HudStyle.Bg, 0.92f), A(col * 0.35f, 0.92f), 0.35f);
                icon.sprite = e switch { MatchEvent.Meteors => c.Skin.IconMeteor, MatchEvent.Earthquake => c.Skin.IconQuake, MatchEvent.Wind => c.Skin.IconWind, _ => c.Skin.IconCrate };
                icon.color = e == MatchEvent.Meteors ? HudStyle.Hex(0xFFB060) : Color.white;
                title.text = TitleOf(e);
                title.enableVertexGradient = true;
                title.colorGradient = new VertexGradient(Color.white, Color.white, Color.Lerp(Color.white, col, 0.6f), Color.Lerp(Color.white, col, 0.6f));
                bool warn = e == MatchEvent.Meteors || e == MatchEvent.Earthquake;
                warnL.gameObject.SetActive(warn); warnR.gameObject.SetActive(warn);
                root.gameObject.SetActive(true);
                c.Play(e switch { MatchEvent.Meteors => c.Skin.AlertMeteor, MatchEvent.Earthquake => c.Skin.AlertQuake, MatchEvent.Wind => c.Skin.AlertWind, _ => c.Skin.AlertSupplies }, 0.8f);
            }
            if (e == MatchEvent.None && shown != MatchEvent.None && hideAt < 0f) hideAt = Time.unscaledTime;
            if (!root.gameObject.activeSelf) return;

            appear += dt;
            bool hiding = hideAt >= 0f;
            float target = hiding ? 0f : 1f;
            alpha = Mathf.MoveTowards(alpha, target, dt / (hiding ? 0.35f : 0.22f));
            group.alpha = alpha;
            float sc = hiding ? 1f : Mathf.Lerp(0.85f, 1f, EaseOutBack(appear / 0.3f));
            root.localScale = Vector3.one * sc;
            if (hiding && alpha <= 0f) { root.gameObject.SetActive(false); shown = MatchEvent.None; return; }
            if (hiding) return;

            double now = c.Now;
            float countdown = (float)(d.EventStart.Value - now), remain = (float)(d.EventEnd.Value - now);
            int n = Mathf.CeilToInt(Mathf.Max(0f, countdown)), r = Mathf.CeilToInt(Mathf.Max(0f, remain));
            string text = countdown > 0f
                ? shown switch { MatchEvent.Meteors => $"Impacto en {n} segundos", MatchEvent.Supplies => $"Llegan en {n} segundos", _ => $"Empieza en {n} segundos" }
                : shown switch { MatchEvent.Meteors => $"¡Ponte a cubierto!   {r} s", MatchEvent.Earthquake => $"¡La torre tiembla!   {r} s", MatchEvent.Wind => $"Te empuja el viento   {r} s", _ => "Cajas en el puente: tócalas primero" };
            if (text != lastSub) { lastSub = text; sub.text = text; }

            // per-event animation
            Vector2 basePos = new(0f, -292f);
            float t = Time.unscaledTime;
            if (shown == MatchEvent.Earthquake && countdown <= 0f) basePos += new Vector2(Mathf.Sin(t * 47f) * 3f, Mathf.Sin(t * 61f) * 2f);
            root.anchoredPosition = basePos;
            if (warnL.gameObject.activeSelf) { float b = Mathf.Repeat(t * 2f, 1f) < 0.6f ? 1f : 0.35f; warnL.color = warnR.color = A(HudStyle.Gold, b); }
            frame.color = A(ColorOf(shown), 0.75f + 0.25f * Mathf.Sin(t * (countdown > 0f ? 9f : 4f)));
            if (shown == MatchEvent.Supplies) icon.rectTransform.anchoredPosition = new Vector2(-280f, 8f - Mathf.Repeat(t * 18f, 16f));
            else icon.rectTransform.anchoredPosition = new Vector2(-280f, 0f);
            bool windNow = shown == MatchEvent.Wind && countdown <= 0f && Camera.main != null;
            arrow.gameObject.SetActive(windNow);
            if (windNow)
            {
                Vector3 w = d.Wind.Value; var cam = Camera.main.transform;
                float ang = Mathf.Atan2(Vector3.Dot(w, cam.right), Vector3.Dot(w, Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized)) * Mathf.Rad2Deg;
                arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -ang);
                arrow.rectTransform.anchoredPosition = new Vector2(310f + Mathf.Sin(t * 6f) * 4f, -26f);
            }
        }

        public void HideNow() { alpha = 0f; group.alpha = 0f; root.gameObject.SetActive(false); shown = MatchEvent.None; }
    }

    // ====================================================================== the wheel + reward card

    /// <summary>
    /// The roulette on the left: appears, spins 3 s (RouletteVisual: same timing, it stops on the host's choice for THIS
    /// player), lights the winning segment, then shows the reward card and fades out. Ticks between segments, slowdown,
    /// and a reward sound by rarity. Never selects anything itself.
    /// </summary>
    public sealed class HudWheel
    {
        HudContext c; RectTransform root, disc; CanvasGroup group; Image highlight, ring, pointer; TextMeshProUGUI note;
        int round = -1; float shownAt = -1f, stoppedAt = -1f; bool slowPlayed, stopped; Powerup lastUnder; float lastTick;
        public HudReward Card;
        public RectTransform Root;
        public bool Visible => root.gameObject.activeSelf;
        public Powerup? StoppedOn { get; private set; }
        public float DiscRotation => -disc.localEulerAngles.z;
        public int Ticks { get; private set; }
        public int ShownRound => round;
        const float Size = 440f;

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "Wheel", new Vector2(0f, 0.5f), new Vector2(270f, 190f), new Vector2(Size, Size));
            Root = root;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            root.gameObject.AddComponent<Canvas>();           // its own canvas: spinning does not rebuild the rest of the HUD
            disc = Img(root, "Disc", s.WheelDisc, Color.white, Vector2.zero, new Vector2(Size, Size)).rectTransform;
            highlight = Img(root, "Highlight", s.WheelHighlight, A(Color.white, 0f), Vector2.zero, new Vector2(Size, Size));
            ring = Img(root, "Ring", s.WheelRing, Color.white, Vector2.zero, new Vector2(Size, Size));
            Img(root, "Hub", s.WheelHub, Color.white, Vector2.zero, new Vector2(Size * 320f / 1024f * 1.02f, Size * 320f / 1024f * 1.02f));
            pointer = Img(root, "Pointer", s.WheelPointer, Color.white, new Vector2(0f, Size * 0.5f - 22f), new Vector2(64f, 68f));
            note = Txt(root, "Note", s.BodySemi, 17f, HudStyle.Grey, TextAlignmentOptions.Center, new Vector2(0f, -Size * 0.5f - 4f), new Vector2(420f, 22f), "Cada poder tiene su propia probabilidad");
            note.fontSharedMaterial = c.SemiShadow;
            root.gameObject.SetActive(false);
        }

        public void Tick(NetAbilityRoulette r, float dt)
        {
            if (r == null || !r.IsSpawned || r.Round.Value <= 0) { Hide(); return; }
            double now = c.Now, start = r.SpinStart.Value, end = start + NetAbilityRoulette.Spin;
            bool inWindow = now >= start - 0.4 && now < end + 3.2;
            if (r.Round.Value != round && inWindow)
            {
                round = r.Round.Value; shownAt = Time.unscaledTime; stopped = false; slowPlayed = false; StoppedOn = null; stoppedAt = -1f;
                note.gameObject.SetActive(true);
                root.gameObject.SetActive(true);
                c.Play(c.Skin.WheelAppear, 0.7f);
            }
            if (!root.gameObject.activeSelf) return;
            if (Card != null && Card.Visible && note.gameObject.activeSelf) note.gameObject.SetActive(false);   // never under a card
            float rot = RouletteVisual.Rotation(r);
            disc.localRotation = Quaternion.Euler(0f, 0f, -rot);
            float age = Time.unscaledTime - shownAt;
            float k = EaseOutBack(age / 0.35f);
            root.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, k);
            float fade = now > end + 2.8 ? Mathf.Clamp01((float)(end + 3.2 - now) / 0.4f) : 1f;
            group.alpha = Mathf.Clamp01(age / 0.25f) * fade;
            if (!stopped)
            {
                var under = HudStyle.UnderPointer(rot);
                if (under != lastUnder) { lastUnder = under; if (Time.unscaledTime - lastTick > 0.045f) { lastTick = Time.unscaledTime; Ticks++; c.Play(c.Skin.WheelTick, 0.35f); } }
                pointer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 40f) * 4f * (float)Mathf.Clamp01((float)(end - now)));
                if (!slowPlayed && now >= start + 1.3) { slowPlayed = true; c.Play(c.Skin.WheelSlowdown, 0.45f); }
                if (now >= end)
                {
                    stopped = true; stoppedAt = Time.unscaledTime; StoppedOn = HudStyle.UnderPointer(rot);
                    note.gameObject.SetActive(false);                    // the card's tag takes that place
                    pointer.rectTransform.localRotation = Quaternion.identity;
                    var p = r.Current;
                    Card.Show(p, true);
                }
            }
            if (stopped)
            {
                var col = HudStyle.ColorOf(r.Current);
                float since = Time.unscaledTime - stoppedAt;
                highlight.color = A(Color.Lerp(Color.white, col, 0.5f), Mathf.Clamp01(since / 0.15f) * (0.55f + 0.35f * Mathf.Sin(since * 9f)));
                ring.color = Color.Lerp(Color.white, col, 0.25f * Mathf.Clamp01(1f - since));
            }
            else highlight.color = A(Color.white, 0f);
            if (!inWindow && now >= end + 3.2) Hide();
        }

        public void Hide() { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); }
    }

    /// <summary>The reward card under the wheel (also used for supply crates): rarity tag, icon, name, effect, real duration.</summary>
    public sealed class HudReward
    {
        HudContext c; RectTransform root, banner, shake; CanvasGroup group; Image fill, frame, tag, badgeFill, badgeFrame, icon, flash, ringFx;
        TextMeshProUGUI tagText, name, desc, dur, bannerText, ghostA, ghostB; Image clock;
        readonly List<(Image img, Vector2 v, float life)> sparks = new();
        float shownAt = -1f, life; HudRarity rarity;
        public Powerup? Shown { get; private set; }
        public string ShownDuration => dur != null ? dur.text : "";
        public bool Visible => root.gameObject.activeSelf;
        public int Cards { get; private set; }
        public RectTransform Root;

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "RewardCard", new Vector2(0f, 0.5f), new Vector2(300f, -140f), new Vector2(560f, 176f));
            Root = root;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            shake = Rect(root, "Body", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 176f));
            ringFx = Img(shake, "Ring", s.GlowRing, A(Color.white, 0f), new Vector2(-190f, -6f), new Vector2(200f, 200f));
            fill = Stretch(Img(shake, "Fill", s.HexFill, A(HudStyle.Bg, 0.92f), Vector2.zero, Vector2.zero, null, true));
            frame = Stretch(Img(shake, "Frame", s.HexFrame, Color.white, Vector2.zero, Vector2.zero, null, true));
            flash = Stretch(Img(shake, "Flash", s.HexFill, A(Color.white, 0f), Vector2.zero, Vector2.zero, null, true));
            tag = Img(shake, "Tag", s.TagFill, HudStyle.Green, new Vector2(0f, 88f), new Vector2(250f, 36f), null, true);
            tagText = Txt(tag.transform, "TagText", s.Body, 21f, HudStyle.Bg, TextAlignmentOptions.Center, new Vector2(0f, -1f), new Vector2(240f, 30f));
            tagText.characterSpacing = 3f;
            badgeFill = Img(shake, "BadgeFill", s.BadgeFill, A(HudStyle.Bg2, 1f), new Vector2(-190f, -6f), new Vector2(128f, 128f));
            badgeFrame = Img(shake, "BadgeFrame", s.BadgeFrame, Color.white, new Vector2(-190f, -6f), new Vector2(128f, 128f));
            icon = Img(shake, "Icon", null, Color.white, new Vector2(-190f, -6f), new Vector2(84f, 84f));
            name = Txt(shake, "Name", s.Title, 34f, Color.white, TextAlignmentOptions.Left, new Vector2(52f, 30f), new Vector2(344f, 44f));
            name.fontSharedMaterial = c.TitleShadow; name.enableAutoSizing = true; name.fontSizeMin = 22f; name.fontSizeMax = 34f;
            ghostA = Txt(shake, "GhostA", s.Title, 34f, A(new Color(0f, 1f, 1f), 0f), TextAlignmentOptions.Left, new Vector2(54f, 31f), new Vector2(344f, 44f));
            ghostB = Txt(shake, "GhostB", s.Title, 34f, A(HudStyle.Red, 0f), TextAlignmentOptions.Left, new Vector2(50f, 29f), new Vector2(344f, 44f));
            desc = Txt(shake, "Desc", s.BodySemi, 25f, HudStyle.White, TextAlignmentOptions.Left, new Vector2(52f, -10f), new Vector2(344f, 30f));
            desc.enableAutoSizing = true; desc.fontSizeMin = 18f; desc.fontSizeMax = 25f;
            desc.fontSharedMaterial = c.SemiShadow;
            clock = Img(shake, "Clock", s.IconClock, HudStyle.Gold, new Vector2(-108f, -48f), new Vector2(30f, 30f));
            dur = Txt(shake, "Duration", s.Body, 26f, HudStyle.White, TextAlignmentOptions.Left, new Vector2(66f, -48f), new Vector2(312f, 32f));
            dur.fontSharedMaterial = c.BodyShadow;
            banner = Rect(shake, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0f, 88f), new Vector2(380f, 44f));
            Stretch(Img(banner, "BannerFill", s.TagFill, Color.white, Vector2.zero, Vector2.zero, null, true)).name = "BannerFill";
            bannerText = Txt(banner, "Text", s.Title, 28f, HudStyle.Gold, TextAlignmentOptions.Center, new Vector2(0f, -1f), new Vector2(380f, 40f));
            bannerText.fontSharedMaterial = c.TitleShadow; bannerText.fontStyle = FontStyles.Italic;
            for (int i = 0; i < 18; i++) { var sp = Img(root, "Spark" + i, s.Spark, A(Color.white, 0f), Vector2.zero, new Vector2(22f, 22f)); sparks.Add((sp, Vector2.zero, 0f)); }
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows the card for <paramref name="p"/>; <paramref name="roulette"/>: from the wheel (else a supply crate).</summary>
        public void Show(Powerup p, bool roulette)
        {
            var s = c.Skin; Shown = p; Cards++;
            rarity = roulette ? HudStyle.RarityOf(p) : HudRarity.Common;
            var col = HudStyle.ColorOf(rarity);
            shownAt = Time.unscaledTime; life = roulette ? 4.6f : 3.4f;
            root.gameObject.SetActive(true);
            frame.color = col; tag.color = col; badgeFrame.color = col;
            tagText.text = roulette ? HudStyle.Label(rarity) : "SUMINISTRO";
            tagText.color = rarity == HudRarity.Curse || rarity == HudRarity.Epic ? HudStyle.White : HudStyle.Bg;
            icon.sprite = s.Abilities[(int)p];
            name.text = HudStyle.Name(p).ToUpperInvariant(); ghostA.text = ghostB.text = name.text;
            desc.text = HudStyle.Description(p);
            float len = roulette ? NetAbilityRoulette.LengthOf(p) : PowerupCatalog.Duration(p);
            dur.text = PowerupCatalog.IsTimed(p) ? $"Duración: <color={HudStyle.Html(col)}>{len:0} s</color>" : $"<color={HudStyle.Html(col)}>Instantáneo</color>";
            bannerText.text = !roulette ? "" : rarity == HudRarity.Legendary ? "¡PODER LEGENDARIO!" : rarity == HudRarity.Curse ? "¡MALDICIÓN!" : rarity == HudRarity.Epic ? "¡PODER ÉPICO!" : "";
            bannerText.color = rarity == HudRarity.Legendary ? HudStyle.Bg : Color.white;
            banner.GetChild(0).GetComponent<Image>().color = col;
            bool special = bannerText.text.Length > 0;
            tag.gameObject.SetActive(!special); banner.gameObject.SetActive(special);
            int n = rarity == HudRarity.Legendary ? 18 : rarity == HudRarity.Epic ? 10 : 0;
            for (int i = 0; i < sparks.Count; i++)
            {
                float a = Random.value * Mathf.PI * 2f, sp = Random.Range(180f, 420f);
                var img = sparks[i].img; img.rectTransform.anchoredPosition = new Vector2(-190f, -6f);
                img.color = A(Color.Lerp(col, Color.white, 0.4f), i < n ? 1f : 0f);
                sparks[i] = (img, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp, i < n ? Random.Range(0.5f, 0.9f) : 0f);
            }
            c.Play(!roulette ? s.RewardCommon : rarity switch { HudRarity.Legendary => s.RewardLegendary, HudRarity.Epic => s.RewardEpic, HudRarity.Curse => s.Curse, _ => s.RewardCommon }, rarity == HudRarity.Legendary ? 0.85f : 0.75f);
        }

        public void Tick(float dt)
        {
            if (!root.gameObject.activeSelf) return;
            float t = Time.unscaledTime - shownAt;
            var col = HudStyle.ColorOf(rarity);
            // entrance by rarity
            float scale = rarity switch
            {
                HudRarity.Epic => Mathf.Lerp(0.6f, 1f, EaseOutBack(t / 0.35f)),
                HudRarity.Legendary => Mathf.Lerp(0.4f, 1f, EaseOutBack(t / 0.45f)),
                HudRarity.Curse => 1f,
                _ => Mathf.Lerp(0.88f, 1f, EaseOut(t / 0.2f)),
            };
            root.localScale = Vector3.one * scale;
            float a = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((life - t) / 0.4f);
            group.alpha = a;
            frame.color = A(col, 0.7f + 0.3f * Mathf.Sin(t * (rarity == HudRarity.Common ? 4f : 8f)));
            flash.color = A(Color.white, rarity == HudRarity.Legendary ? Mathf.Clamp01(0.7f - t * 1.6f) : rarity == HudRarity.Epic ? Mathf.Clamp01(0.35f - t * 1.5f) : 0f);
            // legendary / epic: an expanding ring around the icon
            if (rarity == HudRarity.Legendary || rarity == HudRarity.Epic)
            {
                float u = Mathf.Repeat(t, 1.2f) / 1.2f;
                ringFx.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, rarity == HudRarity.Legendary ? 2.2f : 1.5f, u);
                ringFx.color = A(col, (1f - u) * 0.8f);
            }
            else ringFx.color = A(col, 0f);
            // curse: digital glitch for the first half second
            if (rarity == HudRarity.Curse && t < 0.6f)
            {
                shake.anchoredPosition = new Vector2(Random.Range(-8f, 8f), Random.Range(-3f, 3f));
                ghostA.color = A(new Color(0f, 1f, 1f), 0.6f); ghostB.color = A(HudStyle.Red, 0.7f);
                ghostA.rectTransform.anchoredPosition = new Vector2(52f + Random.Range(2f, 7f), 31f); ghostB.rectTransform.anchoredPosition = new Vector2(52f - Random.Range(2f, 7f), 29f);
            }
            else { shake.anchoredPosition = Vector2.zero; ghostA.color = A(ghostA.color, 0f); ghostB.color = A(ghostB.color, 0f); }
            // banner pop
            banner.localScale = Vector3.one * (Mathf.Lerp(1.5f, 1f, EaseOut(t / 0.3f)) * (1f + 0.03f * Mathf.Sin(t * 10f)));
            // sparks
            for (int i = 0; i < sparks.Count; i++)
            {
                var (img, v, lifeLeft) = sparks[i];
                if (lifeLeft <= 0f) continue;
                lifeLeft -= dt; img.rectTransform.anchoredPosition += v * dt; v *= 0.93f;
                img.color = A(img.color, Mathf.Clamp01(lifeLeft / 0.4f));
                img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 180f);
                sparks[i] = (img, v, lifeLeft);
            }
            if (t >= life) Hide();
        }

        public void Hide() { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); Shown = null; }
    }

    // ====================================================================== active abilities (bottom left)

    /// <summary>Active timed abilities with their real time left; pulse in the last 5 s; gone at once on death.</summary>
    public sealed class HudAbilities
    {
        sealed class Row { public RectTransform Rt; public CanvasGroup G; public Image Frame, Badge, Icon, Bar; public TextMeshProUGUI Name, Time; public Powerup P; public float Hide = -1f; public int Secs = -1; }
        HudContext c; RectTransform root; readonly List<Row> rows = new(); readonly List<Powerup> active = new();
        RectTransform pill; TextMeshProUGUI pillText; Image pillFrame; string lastPill;
        public int VisibleRows { get; private set; }
        public RectTransform Root;
        public string PillText => lastPill ?? "";
        public readonly List<Powerup> Showing = new();

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "Abilities", new Vector2(0f, 0f), new Vector2(36f, 36f), new Vector2(480f, 260f), new Vector2(0f, 0f));
            Root = root;
            for (int i = 0; i < 2; i++)
            {
                var r = new Row();
                r.Rt = Rect(root, "Row" + i, new Vector2(0f, 0f), new Vector2(0f, i * 104f), new Vector2(470f, 94f), new Vector2(0f, 0f));
                r.G = r.Rt.gameObject.AddComponent<CanvasGroup>(); r.G.blocksRaycasts = false;
                Stretch(Img(r.Rt, "Fill", s.PanelFill, A(HudStyle.Bg, 0.88f), Vector2.zero, Vector2.zero, null, true));
                r.Frame = Stretch(Img(r.Rt, "Frame", s.PanelFrame, Color.white, Vector2.zero, Vector2.zero, null, true));
                Img(r.Rt, "BadgeFill", s.BadgeFill, HudStyle.Bg2, new Vector2(-180f, 0f), new Vector2(92f, 92f));
                r.Badge = Img(r.Rt, "Badge", s.BadgeFrame, Color.white, new Vector2(-180f, 0f), new Vector2(92f, 92f));
                r.Icon = Img(r.Rt, "Icon", null, Color.white, new Vector2(-180f, 0f), new Vector2(58f, 58f));
                r.Name = Txt(r.Rt, "Name", s.Title, 24f, Color.white, TextAlignmentOptions.Left, new Vector2(10f, 14f), new Vector2(250f, 32f));
                r.Name.fontSharedMaterial = c.TitleShadow; r.Name.enableAutoSizing = true; r.Name.fontSizeMin = 16f; r.Name.fontSizeMax = 24f;
                Img(r.Rt, "Clock", s.IconClock, Color.white, new Vector2(155f, 14f), new Vector2(26f, 26f));
                r.Time = Txt(r.Rt, "Time", s.Body, 30f, Color.white, TextAlignmentOptions.Right, new Vector2(186f, 13f), new Vector2(70f, 34f));
                r.Time.fontSharedMaterial = c.BodyShadow;
                Img(r.Rt, "BarBack", s.BarFill, A(Color.black, 0.55f), new Vector2(50f, -22f), new Vector2(330f, 14f), null, true);
                r.Bar = Img(r.Rt, "Bar", s.BarFill, Color.white, new Vector2(50f, -22f), new Vector2(330f, 14f));
                r.Bar.type = Image.Type.Filled; r.Bar.fillMethod = Image.FillMethod.Horizontal; r.Bar.fillOrigin = 0;
                r.Rt.gameObject.SetActive(false);
                rows.Add(r);
            }
            pill = Rect(root, "Pill", new Vector2(0f, 0f), Vector2.zero, new Vector2(400f, 42f), new Vector2(0f, 0f));
            Stretch(Img(pill, "Fill", s.PanelFill, A(HudStyle.Bg, 0.82f), Vector2.zero, Vector2.zero, null, true));
            pillFrame = Stretch(Img(pill, "Frame", s.PanelFrame, A(HudStyle.Blue, 0.7f), Vector2.zero, Vector2.zero, null, true));
            pillText = Txt(pill, "Text", s.Body, 22f, Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(390f, 34f));
            pillText.fontSharedMaterial = c.BodyShadow;
        }

        public void Tick(PlayerIdentity me, NetAbilityRoulette rl, bool wheelVisible, float dt)
        {
            var pw = me != null ? me.GetComponent<NetPowerups>() : null;
            var hp = me != null ? me.GetComponent<NetHealth>() : null;
            bool dead = hp != null && hp.Dead.Value;
            active.Clear();
            if (pw != null && pw.IsSpawned && !dead)
            {
                if (rl != null && rl.IsSpawned && rl.Round.Value > 0 && PowerupCatalog.IsTimed(rl.Current) && pw.IsActive(rl.Current)) active.Add(rl.Current);
                for (int i = 0; i < PowerupCatalog.TimedCount; i++) { var p = (Powerup)i; if (pw.IsActive(p) && !active.Contains(p)) active.Add(p); }
            }
            Showing.Clear();
            // rows: keep the order, a row that ends fades (sound) unless the player died (then at once)
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                bool want = i < active.Count;
                if (want)
                {
                    var p = active[i];
                    if (!r.Rt.gameObject.activeSelf || r.P != p || r.Hide >= 0f)
                    {
                        r.P = p; r.Hide = -1f; r.Rt.gameObject.SetActive(true); r.Secs = -1;
                        var col = HudStyle.ColorOf(p);
                        r.Frame.color = col; r.Badge.color = col; r.Bar.color = col;
                        r.Icon.sprite = c.Skin.Abilities[(int)p]; r.Name.text = HudStyle.Name(p).ToUpperInvariant();
                    }
                    float left = pw.Remaining(p);
                    float total = rl != null && rl.IsSpawned && rl.Phase == RouletteRules.Phase.Active && rl.Current == p ? NetAbilityRoulette.LengthOf(p) : PowerupCatalog.Duration(p);
                    total = Mathf.Max(total, left);
                    int secs = Mathf.CeilToInt(left);
                    if (secs != r.Secs) { r.Secs = secs; r.Time.text = secs + " s"; }
                    r.Bar.fillAmount = Mathf.Clamp01(left / Mathf.Max(0.01f, total));
                    bool last5 = left <= 5f;
                    float pulse = last5 ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f) : 0f;
                    r.Frame.color = A(HudStyle.ColorOf(p), 0.75f + 0.25f * pulse);
                    r.Rt.localScale = Vector3.one * (1f + 0.02f * pulse);
                    r.G.alpha = 1f;
                    Showing.Add(p);
                }
                else if (r.Rt.gameObject.activeSelf)
                {
                    if (dead) { r.Rt.gameObject.SetActive(false); continue; }
                    if (r.Hide < 0f) { r.Hide = Time.unscaledTime; c.Play(c.Skin.AbilityEnd, 0.5f); }
                    float u = (Time.unscaledTime - r.Hide) / 0.3f;
                    r.G.alpha = 1f - u; r.Rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.9f, u);
                    if (u >= 1f) r.Rt.gameObject.SetActive(false);
                }
            }
            VisibleRows = 0; foreach (var r in rows) if (r.Rt.gameObject.activeSelf) VisibleRows++;

            // the roulette line above the rows
            string text = null; Color fc = HudStyle.Blue;
            if (rl != null && rl.IsSpawned && !wheelVisible)
            {
                var ph = rl.Phase;
                if (ph == RouletteRules.Phase.Active && PowerupCatalog.IsTimed(rl.Current) && rl.MyAbilityLeft > 0f && pw != null && (dead || (!pw.IsActive(rl.Current) && c.Now - rl.ActiveStart > 1.0)))
                { text = $"HABILIDAD PERDIDA  ·  RULETA EN {Clock(rl.ActiveLeft + RouletteRules.ChargeSeconds)}"; fc = HudStyle.Red; }
                else if (ph == RouletteRules.Phase.Waiting && rl.NextIn >= 0f) text = rl.Round.Value == 0 ? $"PRIMERA RULETA EN {Clock(rl.NextIn)}" : $"PRÓXIMA RULETA EN {Clock(rl.NextIn)}";
                else if (ph == RouletteRules.Phase.Active && rl.MyAbilityLeft <= 0f && rl.NextIn >= 0f) text = $"PRÓXIMA RULETA EN {Clock(rl.ActiveLeft + RouletteRules.ChargeSeconds)}";
                else if (ph == RouletteRules.Phase.Finished) { text = "SIN MÁS RULETAS"; fc = HudStyle.Grey; }
            }
            pill.gameObject.SetActive(text != null);
            if (text != null)
            {
                if (text != lastPill) { lastPill = text; pillText.text = text; }
                pillFrame.color = A(fc, 0.75f);
                pill.anchoredPosition = new Vector2(0f, VisibleRows * 104f);
            }
            else lastPill = null;
        }
    }

    // ====================================================================== health + skills (bottom centre)

    public sealed class HudVitals
    {
        HudContext c; RectTransform root; CanvasGroup group; Image fill, trail, shield, frame; TextMeshProUGUI hpText, notice;
        float shown = 1f, trailF = 1f; int lastHp = int.MinValue; bool lastDead; string lastNotice;
        sealed class Slot { public CanvasGroup G; public Image Frame, Icon, Shade; public TextMeshProUGUI Key, Name, Cd, Extra; public float LastLeft; public float ReadyFlash = -10f; public string LastExtra; public int LastCd = -1; }
        readonly Slot[] slots = new Slot[5];
        public string HealthText => hpText.text;
        public Color HealthColor => fill.color;
        public bool Hidden => group.alpha < 0.05f;
        public int ReadySounds { get; private set; }
        public RectTransform Root;

        public void Build(HudContext ctx)
        {
            c = ctx; var s = c.Skin;
            root = Rect(c.Root, "Vitals", new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(860f, 220f), new Vector2(0.5f, 0f));
            Root = root;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false;
            // health bar
            var hb = Rect(root, "Health", new Vector2(0.5f, 0f), new Vector2(20f, 160f), new Vector2(620f, 44f), new Vector2(0.5f, 0f));
            frame = Img(hb, "Frame", s.BarFrame, A(new Color(0.75f, 0.85f, 1f), 0.9f), new Vector2(0f, 0f), new Vector2(650f, 60f), null, true);
            Img(hb, "Back", s.BarFill, A(Color.black, 0.65f), Vector2.zero, new Vector2(620f, 40f), null, true);
            trail = Img(hb, "Trail", s.BarFill, A(new Color(1f, 0.95f, 0.8f), 0.85f), Vector2.zero, new Vector2(620f, 40f));
            trail.type = Image.Type.Filled; trail.fillMethod = Image.FillMethod.Horizontal;
            fill = Img(hb, "Fill", s.BarFill, HudStyle.Green, Vector2.zero, new Vector2(620f, 40f));
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            shield = Img(hb, "Shield", s.LineGlow, A(HudStyle.Blue, 0f), new Vector2(0f, 16f), new Vector2(600f, 10f), null, true);
            var badge = Img(hb, "HealthBadge", s.PanelFill, HudStyle.Green, new Vector2(-362f, 0f), new Vector2(54f, 54f), null, true);
            Img(badge.transform, "Cross", s.IconHealth, Color.white, Vector2.zero, new Vector2(34f, 34f));
            hpText = Txt(hb, "Text", s.Body, 30f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(400f, 40f));
            hpText.fontSharedMaterial = c.BodyShadow;
            notice = Txt(hb, "Notice", s.Body, 24f, HudStyle.Red, TextAlignmentOptions.Center, new Vector2(0f, 46f), new Vector2(700f, 30f));
            notice.fontSharedMaterial = c.BodyShadow;
            // skills
            string[] keys = { "G", "Q", "E", "R", "Clic der." }, names = { "Bomba", "Gancho", "Mina", "Onda", "Guardia" };
            Sprite[] icons = { s.IconBomb, s.IconHook, s.IconMine, s.IconWave, s.IconGuard };
            for (int i = 0; i < 5; i++)
            {
                var sl = new Slot();
                var r = Rect(root, "Slot" + i, new Vector2(0.5f, 0f), new Vector2((i - 2) * 164f, 0f), new Vector2(150f, 128f), new Vector2(0.5f, 0f));
                sl.G = r.gameObject.AddComponent<CanvasGroup>(); sl.G.blocksRaycasts = false;
                Stretch(Img(r, "Fill", s.PanelFill, A(HudStyle.Bg, 0.86f), Vector2.zero, Vector2.zero, null, true));
                sl.Frame = Stretch(Img(r, "Frame", s.PanelFrame, A(HudStyle.Blue, 0.75f), Vector2.zero, Vector2.zero, null, true));
                sl.Key = Txt(r, "Key", s.Body, 22f, HudStyle.Gold, TextAlignmentOptions.Center, new Vector2(0f, 42f), new Vector2(140f, 26f), $"[{keys[i]}]");
                sl.Name = Txt(r, "Name", s.BodySemi, 22f, HudStyle.White, TextAlignmentOptions.Center, new Vector2(0f, 18f), new Vector2(140f, 26f), names[i]);
                sl.Icon = Img(r, "Icon", icons[i], Color.white, new Vector2(0f, -24f), new Vector2(50f, 50f));
                sl.Shade = Img(r, "Cooldown", s.PanelFill, A(Color.black, 0.6f), Vector2.zero, new Vector2(136f, 114f), null, true);
                sl.Shade.rectTransform.anchorMin = sl.Shade.rectTransform.anchorMax = new Vector2(0.5f, 0f); sl.Shade.rectTransform.pivot = new Vector2(0.5f, 0f);
                sl.Shade.rectTransform.anchoredPosition = new Vector2(0f, 7f);
                sl.Cd = Txt(r, "Seconds", s.Title, 34f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, -22f), new Vector2(140f, 44f));
                sl.Cd.fontSharedMaterial = c.TitleShadow;
                sl.Extra = Txt(r, "Extra", s.Body, 17f, HudStyle.Gold, TextAlignmentOptions.Center, new Vector2(0f, -54f), new Vector2(146f, 20f));
                sl.Extra.fontSharedMaterial = c.BodyShadow;
                slots[i] = sl;
            }
        }

        public void Tick(PlayerIdentity me, float dt)
        {
            var hp = me != null ? me.GetComponent<NetHealth>() : null;
            var pc = me != null ? me.GetComponent<Towerfall.Player.PrototypePlayerController>() : null;
            bool seated = pc != null && pc.Seated;                       // the cannon panel takes this place
            shown = Mathf.MoveTowards(shown, me != null && !seated ? 1f : 0f, dt / 0.2f);
            group.alpha = shown;
            if (hp == null || !hp.IsSpawned) return;

            float f = Mathf.Clamp01(hp.Health.Value / Mathf.Max(1f, hp.MaxHealth));
            if (hp.Dead.Value) f = 0f;
            fill.fillAmount = Mathf.MoveTowards(fill.fillAmount, f, dt * 3f);
            trailF = f > trailF ? f : Mathf.MoveTowards(trailF, f, dt * 0.6f);
            trail.fillAmount = trailF;
            Color col = f > 0.5f ? HudStyle.Green : f > 0.25f ? HudStyle.Gold : Color.Lerp(HudStyle.Red, Color.white, 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f)));
            fill.color = col;
            var pw = me.GetComponent<NetPowerups>();
            shield.color = A(HudStyle.Blue, pw != null && pw.IsActive(Powerup.Shield) && !hp.Dead.Value ? 0.9f : 0f);
            int h = Mathf.CeilToInt(hp.Health.Value);
            if (h != lastHp || hp.Dead.Value != lastDead)
            {
                lastHp = h; lastDead = hp.Dead.Value;
                hpText.text = hp.Dead.Value ? "ELIMINADO" : $"{h} / {hp.MaxHealth:0}";
            }
            var match = NetMatchState.Instance;
            string n = !hp.Dead.Value ? "" : match == null || match.CanRespawn(me.Team) ? "Reapareces en unos segundos" : "Tu equipo ya no puede reaparecer";
            if (n != lastNotice) { lastNotice = n; notice.text = n; }

            // skills: the same values as before (cooldowns from the real components)
            var ab = me.GetComponent<NetPlayerAbilities>(); var bomb = me.GetComponent<NetBombThrower>(); var sword = me.GetComponent<NetSword>();
            var director = NetMatchDirector.Instance;
            int mines = 0;
            if (director != null && director.Entities != null) foreach (var e in director.Entities) if (e.Kind == WorldEntity.Mine && e.Owner == me.OwnerClientId()) mines++;
            bool swordOut = sword != null && sword.SwordOut.Value;
            SetSlot(0, bomb != null ? bomb.CooldownLeft : 0f, bomb != null ? bomb.Cooldown * bomb.CooldownMultiplier : 1f, true, null, true);
            SetSlot(1, ab != null ? ab.HookCooldownLeft : 0f, ab != null ? ab.HookCooldown : 1f, ab != null, ab != null && ab.Hooking.Value ? "ACTIVO" : null, true);
            SetSlot(2, ab != null ? ab.MineCooldownLeft : 0f, ab != null ? ab.MineCooldown : 1f, ab != null, ab != null && ab.InfiniteMines ? $"{mines} · SIN LÍMITE" : $"{mines}/2", true);
            SetSlot(3, ab != null ? ab.SlamCooldownLeft : 0f, ab != null ? ab.SlamCooldown : 1f, swordOut,
                    !swordOut ? "CON ESPADA (2)" : ab != null && ab.Charging ? "CARGANDO" : ab != null && ab.TooFastForSlam ? "QUIETO" : null, true);
            SetSlot(4, 0f, 1f, swordOut, swordOut ? (ab != null && ab.Blocking.Value ? "ARRIBA" : null) : "CON ESPADA (2)", false);
        }

        void SetSlot(int i, float left, float total, bool available, string extra, bool readySound)
        {
            var sl = slots[i];
            sl.G.alpha = available ? 1f : 0.45f;
            bool cooling = left > 0.05f;
            float frac = cooling ? Mathf.Clamp01(left / Mathf.Max(0.01f, total)) : 0f;
            sl.Shade.rectTransform.sizeDelta = new Vector2(136f, 114f * frac);
            sl.Shade.enabled = cooling;
            int cd = cooling ? Mathf.CeilToInt(left * 10f) : -1;
            if (cd != sl.LastCd) { sl.LastCd = cd; sl.Cd.text = cooling ? (left >= 10f ? $"{left:0}" : $"{left:0.0}") : ""; }
            sl.Icon.color = A(Color.white, cooling ? 0.35f : 1f);
            if (sl.LastLeft > 0.05f && !cooling && available)
            {
                sl.ReadyFlash = Time.unscaledTime;
                if (readySound) { ReadySounds++; c.Play(c.Skin.CooldownReady, 0.35f); }
            }
            sl.LastLeft = left;
            float since = Time.unscaledTime - sl.ReadyFlash;
            sl.Frame.color = since < 0.35f ? Color.Lerp(Color.white, HudStyle.Blue, since / 0.35f) : A(HudStyle.Blue, available ? 0.75f : 0.4f);
            sl.Frame.rectTransform.localScale = Vector3.one * (since < 0.35f ? 1f + 0.06f * (1f - since / 0.35f) : 1f);
            string ex = cooling ? "" : extra ?? "";
            if (ex != sl.LastExtra) { sl.LastExtra = ex; sl.Extra.text = ex; }
        }
    }
}
