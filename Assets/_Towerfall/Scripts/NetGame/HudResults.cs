using System.Collections.Generic;
using TMPro;
using Towerfall.Menu;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using static Towerfall.NetGame.HudUi;

namespace Towerfall.NetGame
{
    /// <summary>
    /// End-of-match screen of the redesigned HUD (2026-12-13): VICTORIA / DERROTA / EMPATE (each with its own entrance),
    /// the winning team's banner, celebration confetti on a victory, the MVP chosen by the host with its character
    /// portrait, the summary table (name, team, kills, deaths, damage, crates; the local player and the MVP stand out),
    /// both teams' totals and the countdown back to the menu. It only READS what the match already decided
    /// (NetMatchState.Result, NetMatchDirector.Stats / Mvp): no rule, no score and no network message here. Sounds are
    /// local 2D one-shots of this machine (each machine plays its own victory or defeat once).
    /// </summary>
    public sealed class HudResults
    {
        public const int MaxRows = 8;   // 2026-12-13: 8 players (compact rows when more than 4)
        public const float RowsStart = 1.9f, RowStep = 0.14f, MvpAt = 1.25f;

        HudContext c; RectTransform root; CanvasGroup group; Image dim, teamGlow, line;
        TextMeshProUGUI title, banner, reason, footer, totalsRed, totalsBlue;
        RectTransform titleRt, bannerRt, mvpRt, tableRt, totalsRt; Image bannerPlate; CanvasGroup tableGroup, totalsGroup;
        // MVP card
        Image mvpPortrait, mvpGlow; TextMeshProUGUI mvpName, mvpTeam, mvpStats;
        // rows
        readonly RectTransform[] rows = new RectTransform[MaxRows];
        readonly CanvasGroup[] rowGroups = new CanvasGroup[MaxRows];
        readonly Image[] rowPlate = new Image[MaxRows], rowFrame = new Image[MaxRows], rowAccent = new Image[MaxRows], rowFace = new Image[MaxRows], rowCrown = new Image[MaxRows];
        readonly TextMeshProUGUI[] rowName = new TextMeshProUGUI[MaxRows], rowTeam = new TextMeshProUGUI[MaxRows], rowKills = new TextMeshProUGUI[MaxRows],
                                   rowDeaths = new TextMeshProUGUI[MaxRows], rowDamage = new TextMeshProUGUI[MaxRows], rowCrates = new TextMeshProUGUI[MaxRows];
        readonly List<(RectTransform rt, Image img, Vector2 v, float spin)> confetti = new();
        Sprite portraitRed, portraitBlue;

        float mvpY = 48f;
        float t; bool shown, won, draw, hasMvp; int rowsCount, rowsRevealed, lastLeft = -1; bool mvpSounded; MatchResult result;
        ulong mvpId;

        public bool Visible => shown;
        public string TitleText => title != null ? title.text : "";
        public int RowsShown => rowsCount;
        public int RowsRevealed => rowsRevealed;
        public bool MvpShown => hasMvp && mvpRt != null && mvpRt.gameObject.activeSelf;
        public ulong MvpClientId => mvpId;
        public int LocalRow { get; private set; } = -1;
        public int MvpRow { get; private set; } = -1;
        public int ConfettiCount => confetti.Count;

        public void Build(HudContext ctx)
        {
            c = ctx; var s = ctx.Skin;
            root = Rect(ctx.Root, "Resultados", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            dim = Stretch(Img(root, "Velo", null, new Color(0.01f, 0.015f, 0.03f, 0.62f), Vector2.zero, Vector2.zero));
            teamGlow = Img(root, "BrilloEquipo", s.Glow, A(Color.white, 0f), new Vector2(0f, 330f), new Vector2(1500f, 520f));
            line = Img(root, "Linea", s.LineGlow, A(Color.white, 0f), new Vector2(0f, 262f), new Vector2(1100f, 10f));

            titleRt = Rect(root, "Titulo", new Vector2(0.5f, 0.5f), new Vector2(0f, 340f), new Vector2(1400f, 190f));
            title = Txt(titleRt, "Texto", s.Title, 168f, Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(1400f, 190f));
            title.fontSharedMaterial = ctx.TitleShadow; title.characterSpacing = 6f;

            bannerRt = Rect(root, "Ganador", new Vector2(0.5f, 0.5f), new Vector2(0f, 208f), new Vector2(820f, 66f));
            bannerPlate = Stretch(Img(bannerRt, "Placa", s.HexFill, Color.white, Vector2.zero, Vector2.zero, sliced: true));
            Stretch(Img(bannerRt, "Marco", s.HexFrame, A(Color.white, 0.55f), Vector2.zero, Vector2.zero, sliced: true));
            banner = Txt(bannerRt, "Texto", s.Title, 36f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, 2f), new Vector2(800f, 60f));
            banner.fontSharedMaterial = ctx.TitleShadow;
            reason = Txt(root, "Motivo", s.BodySemi, 24f, A(HudStyle.Grey, 0.95f), TextAlignmentOptions.Center, new Vector2(0f, 160f), new Vector2(900f, 30f));
            reason.fontSharedMaterial = ctx.SemiShadow;

            // MVP card (gold: the special highlight)
            mvpRt = Rect(root, "MVP", new Vector2(0.5f, 0.5f), new Vector2(0f, 48f), new Vector2(1100f, 168f));
            mvpGlow = Img(mvpRt, "Brillo", s.Glow, A(HudStyle.Gold, 0.4f), Vector2.zero, new Vector2(1300f, 330f));
            Stretch(Img(mvpRt, "Placa", s.PanelFill, A(HudStyle.Bg, 0.92f), Vector2.zero, Vector2.zero, sliced: true));
            Stretch(Img(mvpRt, "Marco", s.PanelFrame, A(HudStyle.Gold, 0.95f), Vector2.zero, Vector2.zero, sliced: true));
            Img(mvpRt, "Retrato_Fondo", s.BadgeFill, A(HudStyle.Gold, 0.25f), new Vector2(-460f, 0f), new Vector2(150f, 150f));
            mvpPortrait = Img(mvpRt, "Retrato", null, Color.white, new Vector2(-460f, -4f), new Vector2(140f, 140f));
            mvpPortrait.preserveAspect = true;
            Img(mvpRt, "Corona", s.IconCrown, HudStyle.Gold, new Vector2(-460f, 84f), new Vector2(64f, 48f));
            var mvpTag = Txt(mvpRt, "Etiqueta", s.Title, 52f, HudStyle.Gold, TextAlignmentOptions.Left, new Vector2(-170f, 34f), new Vector2(200f, 64f), "MVP");
            mvpTag.fontSharedMaterial = ctx.TitleShadow;
            mvpName = Txt(mvpRt, "Nombre", s.Title, 40f, Color.white, TextAlignmentOptions.Left, new Vector2(110f, 34f), new Vector2(500f, 56f));
            mvpName.fontSharedMaterial = ctx.TitleShadow;
            mvpTeam = Txt(mvpRt, "Equipo", s.Body, 26f, HudStyle.Grey, TextAlignmentOptions.Right, new Vector2(380f, 34f), new Vector2(260f, 40f));
            mvpTeam.fontSharedMaterial = ctx.BodyShadow;
            mvpStats = Txt(mvpRt, "Estadisticas", s.Body, 32f, HudStyle.White, TextAlignmentOptions.Left, new Vector2(180f, -34f), new Vector2(900f, 44f));
            mvpStats.fontSharedMaterial = ctx.BodyShadow;

            // table
            tableRt = Rect(root, "Tabla", new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1100f, 40f));
            tableGroup = tableRt.gameObject.AddComponent<CanvasGroup>();
            string[] heads = { "JUGADOR", "EQUIPO", "BAJAS", "MUERTES", "DAÑO", "CAJAS" };
            float[] cols = { -360f, 40f, 190f, 310f, 430f, 520f };
            for (int i = 0; i < heads.Length; i++)
            {
                var h = Txt(tableRt, "Cabecera_" + heads[i], s.BodySemi, 22f, HudStyle.Grey, i == 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center,
                            new Vector2(i == 0 ? cols[0] + 60f : cols[i], 0f), new Vector2(i == 0 ? 260f : 120f, 30f), heads[i]);
                h.fontSharedMaterial = ctx.SemiShadow; h.characterSpacing = 4f;
            }
            for (int r = 0; r < MaxRows; r++)
            {
                var row = Rect(root, "Fila_" + (r + 1), new Vector2(0.5f, 0.5f), new Vector2(0f, -110f - 60f * r), new Vector2(1100f, 54f));
                rows[r] = row; rowGroups[r] = row.gameObject.AddComponent<CanvasGroup>();
                rowPlate[r] = Stretch(Img(row, "Placa", s.PanelFill, A(HudStyle.Bg, 0.85f), Vector2.zero, Vector2.zero, sliced: true));
                rowFrame[r] = Stretch(Img(row, "Marco", s.PanelFrame, A(Color.white, 0.12f), Vector2.zero, Vector2.zero, sliced: true));
                rowAccent[r] = Img(row, "Acento", s.TagFill, Color.white, new Vector2(-543f, 0f), new Vector2(8f, 40f));
                rowFace[r] = Img(row, "Retrato", null, Color.white, new Vector2(-500f, 0f), new Vector2(46f, 46f)); rowFace[r].preserveAspect = true;
                rowCrown[r] = Img(row, "Corona", s.IconCrown, HudStyle.Gold, new Vector2(-500f, 30f), new Vector2(30f, 22f));
                rowName[r] = Txt(row, "Nombre", s.Title, 27f, Color.white, TextAlignmentOptions.Left, new Vector2(-240f, 1f), new Vector2(460f, 44f)); rowName[r].fontSharedMaterial = ctx.TitleShadow;
                rowTeam[r] = Txt(row, "Equipo", s.Body, 26f, Color.white, TextAlignmentOptions.Center, new Vector2(cols[1], 0f), new Vector2(150f, 44f)); rowTeam[r].fontSharedMaterial = ctx.BodyShadow;
                rowKills[r] = Num(row, "Bajas", cols[2]); rowDeaths[r] = Num(row, "Muertes", cols[3]); rowDamage[r] = Num(row, "Dano", cols[4]); rowCrates[r] = Num(row, "Cajas", cols[5]);
            }
            totalsRt = Rect(root, "Totales", new Vector2(0.5f, 0.5f), new Vector2(0f, -372f), new Vector2(1100f, 52f));
            totalsGroup = totalsRt.gameObject.AddComponent<CanvasGroup>();
            Stretch(Img(totalsRt, "Placa", s.PanelFill, A(HudStyle.Bg2, 0.8f), Vector2.zero, Vector2.zero, sliced: true));
            totalsRed = Txt(totalsRt, "Rojo", s.Body, 25f, Color.white, TextAlignmentOptions.Left, new Vector2(-270f, 0f), new Vector2(520f, 40f)); totalsRed.fontSharedMaterial = ctx.BodyShadow;
            totalsBlue = Txt(totalsRt, "Azul", s.Body, 25f, Color.white, TextAlignmentOptions.Right, new Vector2(270f, 0f), new Vector2(520f, 40f)); totalsBlue.fontSharedMaterial = ctx.BodyShadow;
            footer = Txt(root, "Volver", s.BodySemi, 24f, A(HudStyle.Grey, 0.95f), TextAlignmentOptions.Center, new Vector2(0f, -500f), new Vector2(1200f, 34f));
            footer.fontSharedMaterial = ctx.SemiShadow;

            for (int i = 0; i < 64; i++)
            {
                var img = Img(root, "Confeti" + i, i % 3 == 0 ? s.Spark : s.PanelFill, A(Color.white, 0f), Vector2.zero, i % 3 == 0 ? new Vector2(22f, 22f) : new Vector2(14f, 8f));
                confetti.Add((img.rectTransform, img, Vector2.zero, 0f));
            }
            portraitRed = Resources.Load<Sprite>(MatchLobbyPanel.PortraitRed);
            portraitBlue = Resources.Load<Sprite>(MatchLobbyPanel.PortraitBlue);
            root.gameObject.SetActive(false);
        }

        TextMeshProUGUI Num(RectTransform row, string name, float x)
        {
            var t = Txt(row, name, c.Skin.Title, 28f, Color.white, TextAlignmentOptions.Center, new Vector2(x, 1f), new Vector2(110f, 44f));
            t.fontSharedMaterial = c.TitleShadow;
            return t;
        }

        static Color TeamColor(byte team) => team == (byte)Towerfall.Gameplay.Team.Blue ? HudStyle.Blue : HudStyle.Red;
        static string TeamName(byte team) => team == (byte)Towerfall.Gameplay.Team.Blue ? "AZUL" : "ROJO";

        public void Hide()
        {
            shown = false; t = 0f; rowsRevealed = 0; mvpSounded = false; lastLeft = -1; voiced = false;
            if (root != null) root.gameObject.SetActive(false);
        }

        /// <summary>Shows the result (first call after the match ends) and animates it.</summary>
        public void Tick(NetMatchState match, NetMatchDirector d, float secondsLeft, float dt)
        {
            if (!shown) Show(match, d);
            t += dt;
            Animate(dt);
            if (Key(d) != filledKey) Fill(d);                                   // texts rebuilt only when a stat changes (no garbage per frame)
            int left = Mathf.Max(0, Mathf.CeilToInt(secondsLeft));
            if (left != lastLeft) { lastLeft = left; footer.text = $"Volviendo al menú en {left} s   ·   Esc: pausa (salir ya)"; }
        }

        void Show(NetMatchState match, NetMatchDirector d)
        {
            shown = true; t = 0f; rowsRevealed = 0; mvpSounded = false;
            root.gameObject.SetActive(true);
            result = match != null ? match.Result : MatchResult.Draw;
            draw = result == MatchResult.Draw;
            var me = Towerfall.Multiplayer.PlayerRegistry.Local;
            won = !draw && me != null && (result == MatchResult.RedWins) == (me.Team == Towerfall.Gameplay.Team.Red);
            if (me == null && !draw) won = true;                                     // no own player (spectating): neutral wording
            byte winner = result == MatchResult.BlueWins ? (byte)Towerfall.Gameplay.Team.Blue : (byte)Towerfall.Gameplay.Team.Red;
            Color tc = draw ? HudStyle.White : TeamColor(winner);
            title.text = draw ? "EMPATE" : won ? "VICTORIA" : "DERROTA";
            title.color = draw ? HudStyle.White : won ? Color.Lerp(tc, Color.white, 0.25f) : new Color(0.82f, 0.84f, 0.9f);
            teamGlow.color = A(tc, draw ? 0.12f : won ? 0.4f : 0.22f);
            line.color = A(tc, 0.9f);
            bannerPlate.color = A(draw ? HudStyle.Bg2 : tc, 0.92f);
            banner.text = draw ? "NINGÚN EQUIPO GANA" : $"GANA EL EQUIPO {TeamName(winner)}";
            bool timeUp = match != null && match.EndReason.Value == 1;
            reason.text = draw ? (timeUp ? "Tiempo agotado: igualados en spawners y bajas" : "Los dos equipos han sido eliminados a la vez")
                        : timeUp ? "Tiempo agotado" : match != null && match.EndReason.Value == 2 ? "El otro equipo ha abandonado" : "Spawners enemigos destruidos";
            MenuSfx.Play(won && !draw ? MenuSfx.Kind.Victory : MenuSfx.Kind.Defeat);
            // confetti only for a victory: the winner's colour, gold and white
            for (int i = 0; i < confetti.Count; i++)
            {
                var (rt, img, _, _) = confetti[i];
                Color col = i % 4 == 0 ? HudStyle.Gold : i % 4 == 1 ? Color.white : tc;
                img.color = A(col, won && !draw ? 1f : 0f);
                rt.anchoredPosition = new Vector2(Random.Range(-900f, 900f), Random.Range(560f, 900f));
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                confetti[i] = (rt, img, new Vector2(Random.Range(-120f, 120f), Random.Range(-380f, -120f)), Random.Range(-360f, 360f));
            }
            Fill(d);
        }

        long filledKey = long.MinValue;
        static long Key(NetMatchDirector d)
        {
            if (d == null || !d.IsSpawned) return -1;
            long k = d.Stats.Count * 7919L + (long)d.Mvp.Value;
            for (int i = 0; i < d.Stats.Count; i++) { var s = d.Stats[i]; k = k * 31 + (long)s.ClientId * 17 + s.Team * 5 + s.Kills * 131 + s.Deaths * 151 + s.Damage * 7 + s.Pickups * 211; }
            var m = NetMatchState.Instance;
            if (m != null) k = k * 31 + m.RedSpawners.Value * 13 + m.BlueSpawners.Value;
            return k;
        }

        void Fill(NetMatchDirector d)
        {
            filledKey = Key(d);
            rowsCount = 0; LocalRow = -1; MvpRow = -1;
            hasMvp = d != null && d.HasMvp && d.IndexOfStat(d.Mvp.Value) >= 0;
            mvpId = hasMvp ? d.Mvp.Value : NetMatchDirector.NoMvp;
            ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            int rKills = 0, rDamage = 0, rCrates = 0, bKills = 0, bDamage = 0, bCrates = 0;
            if (d != null && d.IsSpawned)
            {
                for (int team = 0; team < 2; team++)
                    for (int i = 0; i < d.Stats.Count && rowsCount < MaxRows; i++)
                    {
                        var s = d.Stats[i];
                        if (s.Team != team) continue;
                        int r = rowsCount++;
                        bool mine = s.ClientId == localId, mvp = hasMvp && s.ClientId == mvpId;
                        if (mine) LocalRow = r; if (mvp) MvpRow = r;
                        var tc = TeamColor(s.Team);
                        rowPlate[r].color = mvp ? new Color(0.22f, 0.17f, 0.04f, 0.92f) : Color.Lerp(A(HudStyle.Bg, 0.88f), A(tc, 0.88f), 0.16f);
                        rowFrame[r].color = mvp ? A(HudStyle.Gold, 0.95f) : mine ? A(Color.white, 0.75f) : A(Color.white, 0.12f);
                        rowAccent[r].color = tc;
                        rowFace[r].sprite = s.Team == (byte)Towerfall.Gameplay.Team.Blue ? portraitBlue : portraitRed;
                        rowCrown[r].enabled = mvp;
                        string name = NetMatchDirector.PlayerName(s.ClientId);
                        rowName[r].text = mine ? $"{name}  <size=20><mark=#FFFFFF38 padding=\"10,10,3,3\">TÚ</mark></size>" : name;   // (TMP draws the mark over the text: a light one)
                        rowName[r].color = mvp ? HudStyle.Gold : Color.white;
                        rowTeam[r].text = TeamName(s.Team); rowTeam[r].color = tc;
                        rowKills[r].text = s.Kills.ToString(); rowDeaths[r].text = s.Deaths.ToString();
                        rowDamage[r].text = s.Damage.ToString(); rowCrates[r].text = s.Pickups.ToString();
                        if (s.Team == (byte)Towerfall.Gameplay.Team.Blue) { bKills += s.Kills; bDamage += s.Damage; bCrates += s.Pickups; }
                        else { rKills += s.Kills; rDamage += s.Damage; rCrates += s.Pickups; }
                    }
                if (hasMvp)
                {
                    var s = d.Stats[d.IndexOfStat(mvpId)];
                    mvpPortrait.sprite = s.Team == (byte)Towerfall.Gameplay.Team.Blue ? portraitBlue : portraitRed;
                    mvpName.text = NetMatchDirector.PlayerName(s.ClientId); mvpName.color = Color.Lerp(TeamColor(s.Team), Color.white, 0.2f);
                    mvpTeam.text = $"EQUIPO {TeamName(s.Team)}";
                    mvpStats.text = $"<color=#FFC83D>{s.Kills}</color> {(s.Kills == 1 ? "baja" : "bajas")}   ·   <color=#FFC83D>{s.Deaths}</color> {(s.Deaths == 1 ? "muerte" : "muertes")}   ·   " +
                                    $"<color=#FFC83D>{s.Damage}</color> daño   ·   <color=#FFC83D>{s.Pickups}</color> {(s.Pickups == 1 ? "caja" : "cajas")}";
                }
            }
            var m = NetMatchState.Instance;
            string sp(int v) => v >= 0 ? v.ToString() : "-";
            totalsRed.text = $"<color=#FF304F>ROJO</color>   {rKills} bajas · {rDamage} daño · {rCrates} cajas · spawners {sp(m != null ? m.RedSpawners.Value : -1)}";
            totalsBlue.text = $"spawners {sp(m != null ? m.BlueSpawners.Value : -1)} · {bCrates} cajas · {bDamage} daño · {bKills} bajas   <color=#00BFFF>AZUL</color>";
            mvpRt.gameObject.SetActive(hasMvp);
            // more than 4 players: compact rows and a slightly smaller MVP card, so 8 rows and the totals fit
            bool compact = rowsCount > 4;
            float step = compact ? 44f : 60f, rowH = compact ? 40f : 54f;
            mvpY = compact ? 72f : 48f;
            mvpRt.localScale = Vector3.one * (compact ? 0.82f : 1f);
            float tableY = hasMvp ? (compact ? -20f : -60f) : 40f;                   // without an MVP the table moves up
            tableRt.anchoredPosition = new Vector2(0f, tableY);
            for (int r = 0; r < MaxRows; r++)
            {
                rows[r].gameObject.SetActive(r < rowsCount);
                rows[r].sizeDelta = new Vector2(1100f, rowH);
                var p = rows[r].anchoredPosition; p.y = tableY - 50f - step * r; rows[r].anchoredPosition = new Vector2(p.x, p.y);
            }
            totalsRt.anchoredPosition = new Vector2(0f, tableY - 50f - step * (Mathf.Max(1, rowsCount) - 1) - rowH * 0.5f - 34f);
        }

        bool voiced;
        void Animate(float dt)
        {
            // 2026-12-13: the robot voice cheers or sighs right after the fanfare (once, this machine only)
            if (!voiced && t >= 0.9f) { voiced = true; Towerfall.Audio.Sfx.Play2D(draw ? "vox_defeat" : won ? "vox_victory" : "vox_defeat"); }
            group.alpha = Mathf.Clamp01(t / 0.25f);
            dim.color = A(dim.color, 0.62f * Mathf.Clamp01(t / 0.4f));
            // title: victory = punch in with a flash; defeat = drops in with a playful wobble; draw = fade
            float k = Mathf.Clamp01(t / 0.55f);
            if (draw) { titleRt.localScale = Vector3.one; titleRt.localRotation = Quaternion.identity; titleRt.anchoredPosition = new Vector2(0f, 340f); title.alpha = k; }
            else if (won)
            {
                float s = Mathf.LerpUnclamped(2.4f, 1f, EaseOutBack(k));
                titleRt.localScale = new Vector3(s, s, 1f); titleRt.localRotation = Quaternion.identity;
                titleRt.anchoredPosition = new Vector2(0f, 340f) + (t < 0.7f && t > 0.45f ? Random.insideUnitCircle * 6f : Vector2.zero);
                title.alpha = Mathf.Clamp01(t / 0.15f);
            }
            else
            {
                float y = Mathf.Lerp(640f, 340f, Bounce(k));
                titleRt.anchoredPosition = new Vector2(0f, y); titleRt.localScale = Vector3.one;
                titleRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 7f) * 4f * Mathf.Exp(-t * 1.5f) - 2f * Mathf.Clamp01(t * 2f));
                title.alpha = Mathf.Clamp01(t / 0.2f);
            }
            float bk = EaseOut((t - 0.45f) / 0.35f);
            bannerRt.localScale = new Vector3(Mathf.Lerp(0.2f, 1f, bk), 1f, 1f);
            banner.alpha = bk; reason.alpha = EaseOut((t - 0.7f) / 0.3f);
            line.rectTransform.sizeDelta = new Vector2(1100f * EaseOut((t - 0.3f) / 0.5f), 10f);
            // MVP: slides in with the gold sound
            if (hasMvp)
            {
                float mk = EaseOutBack((t - MvpAt) / 0.5f);
                mvpRt.anchoredPosition = new Vector2(Mathf.Lerp(-1400f, 0f, mk), mvpY);
                mvpGlow.color = A(HudStyle.Gold, (0.25f + 0.15f * Mathf.Sin(t * 2.4f)) * Mathf.Clamp01(mk));
                if (!mvpSounded && t >= MvpAt) { mvpSounded = true; MenuSfx.Play(MenuSfx.Kind.Mvp); }
            }
            // rows one after the other, each with a tick
            for (int r = 0; r < rowsCount; r++)
            {
                float start = RowsStart + RowStep * r - (hasMvp ? 0f : 0.6f);
                float rk = EaseOut((t - start) / 0.3f);
                rowGroups[r].alpha = rk;
                var p = rows[r].anchoredPosition; rows[r].anchoredPosition = new Vector2(Mathf.Lerp(120f, 0f, rk), p.y);
                if (r >= rowsRevealed && t >= start) { rowsRevealed = r + 1; MenuSfx.Play(MenuSfx.Kind.Row, 0.8f); }
            }
            float tk = EaseOut((t - RowsStart - RowStep * rowsCount - 0.1f) / 0.4f);
            totalsGroup.alpha = tk; footer.alpha = tk;
            tableGroup.alpha = EaseOut((t - RowsStart + (hasMvp ? 0.25f : 0.85f)) / 0.3f);   // the column titles just before the first row
            // confetti
            if (won && !draw && t > 0.25f)
                for (int i = 0; i < confetti.Count; i++)
                {
                    var (rt, img, v, spin) = confetti[i];
                    v.y -= 220f * dt;                                               // gravity
                    rt.anchoredPosition += v * dt + new Vector2(Mathf.Sin(t * 3f + i) * 30f * dt, 0f);
                    rt.localRotation = Quaternion.Euler(0f, 0f, rt.localEulerAngles.z + spin * dt);
                    if (rt.anchoredPosition.y < -620f && t < 6f) { rt.anchoredPosition = new Vector2(Random.Range(-900f, 900f), 600f); v.y = Random.Range(-300f, -120f); }
                    if (t >= 6f) img.color = A(img.color, Mathf.Max(0f, img.color.a - dt));
                    confetti[i] = (rt, img, v, spin);
                }
        }

        static float Bounce(float x)
        {
            x = Mathf.Clamp01(x);
            const float n = 7.5625f, d = 2.75f;
            if (x < 1f / d) return n * x * x;
            if (x < 2f / d) { x -= 1.5f / d; return n * x * x + 0.75f; }
            if (x < 2.5f / d) { x -= 2.25f / d; return n * x * x + 0.9375f; }
            x -= 2.625f / d; return n * x * x + 0.984375f;
        }
    }
}
