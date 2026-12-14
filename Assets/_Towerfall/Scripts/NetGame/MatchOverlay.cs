using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Second layer of the in-match HUD (added by NetMatchHud next to it, same scaled IMGUI space): match timer (top
    /// left), random event banner, kill feed (right), health bar and ability slots (bottom centre), hook reticle,
    /// damage flash, controls help (H, shown at the start), scoreboard (Tab, and under the final result) and the
    /// automatic return to the menu after the match ends.
    /// 2026-12-06: the chosen name above every other player (only when in sight, no names through walls), and the summary
    /// with each player's name, team (with its design) and stats, and the MVP decided by the host (NetMatchDirector.Mvp).
    /// </summary>
    public sealed class MatchOverlay : MonoBehaviour
    {
        public const float ReturnToMenuAfter = 25f;
        /// <summary>Seconds left before the automatic return to the menu (results screen); 0 before the match ends.</summary>
        public static float SecondsToMenu { get; private set; }

        NetSessionService service;
        GUIStyle label, center, right, title, tiny, keyStyle, small, feedStyle;
        float lastHealth = -1f, damageFlash, overSince = -1f, helpUntil = -1f;
        bool helpToggled, leaving; float helpFrom;
        string timerText; int timerSecs = -1;

        void Awake() => service = GetComponent<NetSessionService>();

        /// <summary>Shows / hides the controls card (H, or AYUDA in the pause menu).</summary>
        public void ToggleHelp() { helpToggled = !helpToggled; helpUntil = 0f; helpFrom = 0f; }

        static bool Active => NetGameFlow.Instance != null && NetGameFlow.Instance.InGame && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        static float S => NetMatchHud.UiScale;
        static float W => Screen.width / S;
        static float H => Screen.height / S;

        // layout (HUD space), public for the layout tests
        public static Rect TimerRect(float w, float h) => new(16f, 6f, 190f, 34f);
        public static Rect EventRect(float w, float h) => new(w / 2f - 220f, 104f, 440f, 50f);
        public static Rect FeedRect(float w, float h, int row) => new(w - 416f, 104f + 26f * row, 400f, 24f);
        public static Rect HealthRect(float w, float h) => new(w / 2f - 220f, h - 112f, 440f, 20f);
        public const int Slots = 5;
        public static Rect SlotRect(float w, float h, int i) => new(w / 2f - 276f + 112f * i, h - 84f, 104f, 72f);
        public static Rect HelpRect(float w, float h) => new(w - 436f, h - 392f, 420f, 262f);
        /// <summary>2026-12-12: with the redesigned HUD the feed is narrower (right of the event card) and the help panel sits higher.</summary>
        public const float ArcadeFeedShift = 80f, ArcadeHelpShift = 70f;

        void Update()
        {
            if (!Active) { overSince = -1f; helpUntil = -1f; leaving = false; lastHealth = -1f; return; }
            var kb = Keyboard.current;
            if (NetMatchDirector.CountdownActive) helpUntil = -1f;              // 2026-12-14: after the start countdown
            else if (helpUntil < 0f) { helpFrom = Time.unscaledTime + 1.5f; helpUntil = helpFrom + 14f; }   // after "¡A LUCHAR!"
            if (kb != null && kb.hKey.wasPressedThisFrame) { helpToggled = !helpToggled; helpUntil = 0f; helpFrom = 0f; }
            var match = NetMatchState.Instance;
            if (match != null && match.IsOver)
            {
                if (overSince < 0f) overSince = Time.unscaledTime;
                SecondsToMenu = Mathf.Max(0f, ReturnToMenuAfter - (Time.unscaledTime - overSince));
                // the host waits a moment longer so the clients leave on their own (no "host closed" message)
                float wait = ReturnToMenuAfter + (NetworkManager.Singleton.IsServer ? 2f : 0f);
                if (!leaving && Time.unscaledTime - overSince > wait && service != null && !service.Busy)
                {
                    leaving = true;
                    NetGameFlow.EndMessage = "Partida terminada.";
                    _ = service.Leave();
                }
            }
            else { overSince = -1f; SecondsToMenu = ReturnToMenuAfter; }
            // damage flash for the local player
            var me = PlayerRegistry.Local;
            var health = me != null ? me.GetComponent<NetHealth>() : null;
            if (health != null && health.IsSpawned)
            {
                float hp = health.Health.Value;
                if (lastHealth >= 0f && hp < lastHealth - 0.5f && !health.Dead.Value) damageFlash = Mathf.Clamp01(damageFlash + (lastHealth - hp) / 60f + 0.25f);
                lastHealth = hp;
            }
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, Time.unscaledDeltaTime * 1.6f);
        }

        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, richText = true, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            label.normal.textColor = new Color(1f, 0.96f, 0.88f);
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            right = new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            title = new GUIStyle(center) { fontSize = 22 };
            tiny = new GUIStyle(center) { fontSize = 13 };
            keyStyle = new GUIStyle(center) { fontSize = 14 };
            keyStyle.normal.textColor = new Color(1f, 0.85f, 0.4f);
            small = new GUIStyle(label) { fontSize = 14 };
            feedStyle = new GUIStyle(right) { fontSize = 14 };
        }

        static void Box(Rect r, float a = 0.5f) { GUI.color = new Color(0f, 0f, 0f, a); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

        void OnGUI()
        {
            if (!Active) return;
            GUI.matrix = Matrix4x4.Scale(new Vector3(S, S, 1f));
            Styles();
            var director = NetMatchDirector.Instance;
            var match = NetMatchState.Instance;
            var me = PlayerRegistry.Local;
            bool over = match != null && match.IsOver;

            if (damageFlash > 0.01f) DrawDamageFlash();
            bool arcade = ArcadeHud.Showing;                       // 2026-12-12: the new HUD draws the clock, events, health and slots
            if (director != null && director.IsSpawned)
            {
                if (!arcade) DrawTimer(director);
                if (!over && !arcade) DrawEvent(director);
                if (!ArcadeHud.ResultsShowing) DrawFeed();                    // 2026-12-13: the results screen owns the view
            }
            if (me != null && !over) DrawNameTags(me);
            if (me != null && !over) { if (!arcade) { DrawHealth(me); DrawSlots(me); } DrawReticle(me); DrawHitMarker(); }
            if (!over && !NetMatchDirector.CountdownActive && (helpToggled || (Time.unscaledTime >= helpFrom && Time.unscaledTime < helpUntil))) DrawHelp();
            var kb = Keyboard.current;
            bool results = ArcadeHud.ResultsShowing;
            if (director != null && director.IsSpawned && ((over && !results) || (!over && kb != null && kb.tabKey.isPressed)))
                DrawScoreboard(director, over ? ResultTop(H) + ResultBand : H * 0.22f, over);
            if (over && overSince >= 0f && !results)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(ReturnToMenuAfter - (Time.unscaledTime - overSince)));
                GUI.Label(new Rect(0, H - 40f, W, 30f), $"Volviendo al menú en {left} s   ·   Esc: pausa (salir ya)", center);
            }
        }

        void DrawTimer(NetMatchDirector d)
        {
            float left = d.TimeLeft;
            if (left < 0f) return;
            int secs = Mathf.CeilToInt(left);
            if (secs != timerSecs || timerText == null)
            {
                timerSecs = secs;
                string col = secs <= 60 ? "#ff7060" : "#fff2d8";
                timerText = $"TIEMPO  <color={col}>{secs / 60:00}:{secs % 60:00}</color>";
            }
            var r = TimerRect(W, H);
            Box(r, 0.45f);
            GUI.Label(new Rect(r.x + 10, r.y, r.width - 12, r.height), timerText, label);
        }

        void DrawEvent(NetMatchDirector d)
        {
            var e = d.CurrentEvent;
            if (e == MatchEvent.None) return;
            var r = EventRect(W, H);
            float countdown = d.EventCountdown;
            bool blink = countdown > 0f && Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.5f;
            Box(r, 0.6f);
            Fill(new Rect(r.x, r.y, r.width, 3), blink ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.45f, 0.2f));
            string head = countdown > 0f ? $"{MatchExtrasRules.Title(e)} EN {Mathf.CeilToInt(countdown)} s" : MatchExtrasRules.Title(e);
            GUI.Label(new Rect(r.x, r.y + 3, r.width, 26), $"<color=#ffb050>{head}</color>", center);
            GUI.Label(new Rect(r.x, r.y + 26, r.width, 22), MatchExtrasRules.Hint(e), tiny);
            if (e == MatchEvent.Wind && countdown <= 0f && Camera.main != null)
            {
                // arrow: wind direction relative to the camera
                Vector3 w = d.Wind.Value; var cam = Camera.main.transform;
                float ang = Mathf.Atan2(Vector3.Dot(w, cam.right), Vector3.Dot(w, Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized)) * Mathf.Rad2Deg;
                var c = new Vector2(r.x + r.width - 30f, r.y + 25f);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, c * S);
                GUI.Label(new Rect(c.x - 20f, c.y - 18f, 40f, 36f), "<size=30>↑</size>", center);
                GUI.matrix = m;
            }
        }

        void DrawFeed()
        {
            var feed = NetMatchDirector.Feed;
            int row = 0;
            for (int i = 0; i < feed.Count; i++)
            {
                float age = Time.unscaledTime - feed[i].Time;
                if (age > 7f) continue;
                var r = FeedRect(W, H, row++);
                if (ArcadeHud.Showing) { r.x += ArcadeFeedShift; r.width -= ArcadeFeedShift; }   // 2026-12-12: right of the new event card
                float a = Mathf.Clamp01((7f - age) / 1f);
                GUI.color = new Color(0f, 0f, 0f, 0.45f * a); GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 12, r.height), feed[i].Text, feedStyle);
                GUI.color = Color.white;
            }
        }

        void DrawHealth(PlayerIdentity me)
        {
            var h = me.GetComponent<NetHealth>();
            if (h == null || !h.IsSpawned) return;
            var r = HealthRect(W, H);
            Box(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), 0.55f);
            float f = Mathf.Clamp01(h.Health.Value / Mathf.Max(1f, h.MaxHealth));
            Color c = f > 0.5f ? new Color(0.35f, 0.9f, 0.4f) : f > 0.25f ? new Color(1f, 0.8f, 0.25f) : new Color(1f, 0.3f, 0.25f);
            Fill(new Rect(r.x, r.y, r.width * f, r.height), c);
            var pw = me.GetComponent<NetPowerups>();
            if (pw != null && pw.IsActive(Powerup.Shield)) Fill(new Rect(r.x, r.y, r.width * f, 4), new Color(0.5f, 0.8f, 1f));
            GUI.Label(r, h.Dead.Value ? "ELIMINADO" : $"{h.Health.Value:0} / {h.MaxHealth:0}", tiny);
        }

        void DrawSlots(PlayerIdentity me)
        {
            var ab = me.GetComponent<NetPlayerAbilities>();
            var bomb = me.GetComponent<NetBombThrower>();
            var sword = me.GetComponent<NetSword>();
            var director = NetMatchDirector.Instance;
            int mines = 0;
            if (director != null && director.Entities != null)
                foreach (var e in director.Entities) if (e.Kind == WorldEntity.Mine && e.Owner == me.OwnerClientId()) mines++;
            Slot(0, "G", "Bomba", bomb != null ? bomb.CooldownLeft : 0f, bomb != null ? bomb.Cooldown * bomb.CooldownMultiplier : 1f, true, null);
            Slot(1, "Q", "Gancho", ab != null ? ab.HookCooldownLeft : 0f, ab != null ? ab.HookCooldown : 1f, ab != null, ab != null && ab.Hooking.Value ? "ACTIVO" : null);
            Slot(2, "E", "Mina", ab != null ? ab.MineCooldownLeft : 0f, ab != null ? ab.MineCooldown : 1f, ab != null, ab != null && ab.InfiniteMines ? $"{mines} · ∞" : $"{mines}/2");
            bool swordOut = sword != null && sword.SwordOut.Value;
            // 2026-12-12: the slam is a charge made standing still; it launches a shock wave that pushes
            Slot(3, "R", "Onda", ab != null ? ab.SlamCooldownLeft : 0f, ab != null ? ab.SlamCooldown : 1f, swordOut,
                 !swordOut ? "con espada (2)" : ab != null && ab.Charging ? "CARGANDO" : ab != null && ab.TooFastForSlam ? "quieto" : null);
            Slot(4, "Clic der.", "Guardia", 0f, 1f, swordOut, swordOut ? (ab != null && ab.Blocking.Value ? "ARRIBA" : null) : "con espada (2)");
        }

        void Slot(int i, string key, string name, float left, float total, bool available, string extra)
        {
            var r = SlotRect(W, H, i);
            Box(r, 0.5f);
            if (!available) { GUI.color = new Color(1f, 1f, 1f, 0.45f); }
            GUI.Label(new Rect(r.x, r.y + 4, r.width, 18), $"[{key}]", keyStyle);
            GUI.Label(new Rect(r.x, r.y + 22, r.width, 24), name, center);
            GUI.color = Color.white;
            if (left > 0.05f)
            {
                float f = Mathf.Clamp01(left / Mathf.Max(0.01f, total));
                Fill(new Rect(r.x, r.y + r.height - 6, r.width * f, 6), new Color(1f, 0.6f, 0.2f));
                GUI.Label(new Rect(r.x, r.y + 46, r.width, 20), $"{left:0.0} s", tiny);
            }
            else
            {
                if (available) Fill(new Rect(r.x, r.y + r.height - 4, r.width, 4), new Color(0.4f, 1f, 0.5f, 0.8f));
                if (extra != null) GUI.Label(new Rect(r.x, r.y + 46, r.width, 20), extra, tiny);
            }
        }

        void DrawReticle(PlayerIdentity me)
        {
            var ab = me.GetComponent<NetPlayerAbilities>();
            if (ab == null || !ab.HookTargetInRange || ab.HookCooldownLeft > 0f) return;
            float cx = W / 2f, cy = H / 2f;
            Color c = new Color(0.4f, 1f, 0.6f, 0.9f);
            Fill(new Rect(cx - 16, cy - 16, 8, 2), c); Fill(new Rect(cx - 16, cy - 16, 2, 8), c);
            Fill(new Rect(cx + 8, cy - 16, 8, 2), c); Fill(new Rect(cx + 14, cy - 16, 2, 8), c);
            Fill(new Rect(cx - 16, cy + 14, 8, 2), c); Fill(new Rect(cx - 16, cy + 8, 2, 8), c);
            Fill(new Rect(cx + 8, cy + 14, 8, 2), c); Fill(new Rect(cx + 14, cy + 8, 2, 8), c);
        }

        void DrawHitMarker()
        {
            float age = Time.unscaledTime - NetMatchDirector.LastHitTime;
            if (age > 0.25f) return;
            float cx = W / 2f, cy = H / 2f, a = 1f - age / 0.25f;
            Color c = NetMatchDirector.LastHitLethal ? new Color(1f, 0.25f, 0.2f, a) : new Color(1f, 1f, 1f, a);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy) * S);
            Fill(new Rect(cx - 13, cy - 1.5f, 8, 3), c); Fill(new Rect(cx + 5, cy - 1.5f, 8, 3), c);
            Fill(new Rect(cx - 1.5f, cy - 13, 3, 8), c); Fill(new Rect(cx - 1.5f, cy + 5, 3, 8), c);
            GUI.matrix = m;
        }

        void DrawDamageFlash()
        {
            float a = damageFlash * 0.55f, t = 70f;
            Color c = new Color(0.9f, 0.05f, 0.05f, a);
            Fill(new Rect(0, 0, W, t), c); Fill(new Rect(0, H - t, W, t), c);
            Fill(new Rect(0, t, t, H - 2 * t), c); Fill(new Rect(W - t, t, t, H - 2 * t), c);
        }

        void DrawHelp()
        {
            var r = HelpRect(W, H); if (ArcadeHud.Showing) r.y -= ArcadeHelpShift;   // 2026-12-12: clear of the new health bar
            Box(r, 0.6f);
            GUI.Label(new Rect(r.x, r.y + 6, r.width, 24), "CONTROLES  <size=12>(H oculta / muestra)</size>", center);
            string[] lines =
            {
                "WASD mover · Espacio saltar · Shift correr",
                "Clic izq.: disparar / atacar · 1 bazuca · 2 espada",
                "F: ataque · R (quieto): onda · Clic der.: guardia",
                "G: bomba · E: mina · Q: gancho · T: cañón",
                "V: primera / tercera persona",
                "Tab: puntuaciones · Esc o F1: pausa",
                "",
                "Objetivo: destruye los spawners de la torre",
                "enemiga y elimina a sus jugadores. La ruleta",
                "del puente da a cada uno su propia habilidad 30 s.",
            };
            for (int i = 0; i < lines.Length; i++) GUI.Label(new Rect(r.x + 12, r.y + 32 + 22 * i, r.width - 20, 22), lines[i], small);
        }

        // ------------------------------------------------------------------ names, summary and MVP (2026-12-06)

        public const float NameTagRange = 45f;
        /// <summary>Height of the result band (NetMatchHud) above the summary.</summary>
        public const float ResultBand = 270f;
        public const float BoardRow = 30f, BoardMvp = 92f;

        /// <summary>Height of the summary / scoreboard for <paramref name="rows"/> players, with or without the MVP banner.</summary>
        public static float BoardHeight(int rows, bool mvp) => 70f + (mvp ? BoardMvp : 0f) + BoardRow * Mathf.Max(1, rows);

        /// <summary>
        /// Top of the final result band: 30 % of the screen as before, moved up just enough for the summary (with the MVP)
        /// to fit under it without covering the result text (small windows, e.g. 1280 x 720).
        /// </summary>
        public static float ResultTop(float h)
        {
            var d = NetMatchDirector.Instance;
            int rows = d != null && d.IsSpawned ? d.Stats.Count : 4;
            bool mvp = d != null && d.HasMvp;
            return ResultTop(h, rows, mvp);
        }

        public static float ResultTop(float h, int rows, bool mvp) => Mathf.Max(8f, Mathf.Min(h * 0.3f, h - 46f - ResultBand - BoardHeight(rows, mvp)));
        public static int NameTagsDrawn { get; private set; }   // last frame, for tests
        static Texture2D portraitRed, portraitBlue;
        static Texture2D Portrait(byte team)
        {
            if (portraitRed == null) portraitRed = Resources.Load<Texture2D>(MatchLobbyPanel.PortraitRed);
            if (portraitBlue == null) portraitBlue = Resources.Load<Texture2D>(MatchLobbyPanel.PortraitBlue);
            return team == (byte)Towerfall.Gameplay.Team.Blue ? portraitBlue : portraitRed;
        }
        static string TeamColor(byte team) => team == (byte)Towerfall.Gameplay.Team.Blue ? "#6aa8ff" : "#ff6a5a";
        static string TeamName(byte team) => team == (byte)Towerfall.Gameplay.Team.Blue ? "Azul" : "Rojo";

        GUIStyle tagStyle;
        int tagMask = -1;

        /// <summary>The chosen name above every other living player in sight of the local camera (not through walls).</summary>
        void DrawNameTags(PlayerIdentity me)
        {
            NameTagsDrawn = 0;
            Camera cam = null;
            foreach (var c in me.GetComponentsInChildren<Camera>()) if (c.isActiveAndEnabled) { cam = c; break; }
            if (cam == null) return;
            if (tagMask == -1) tagMask = ~LayerMask.GetMask("Player", "Projectile", "Trigger");
            if (tagStyle == null) { tagStyle = new GUIStyle(center) { fontSize = 15 }; }
            Vector3 eye = cam.transform.position;
            foreach (var p in PlayerRegistry.Players)
            {
                if (p == null || p == me || !p.isActiveAndEnabled) continue;
                var hp = p.GetComponent<NetHealth>();
                if (hp != null && (hp.Dead.Value || !hp.IsSpawned)) continue;
                ulong cid = p.OwnerClientId();
                if (cid == ulong.MaxValue) continue;
                var cc = p.GetComponent<CharacterController>();
                Vector3 head = p.transform.position + Vector3.up * ((cc != null ? cc.height : 1.8f) + 0.45f);
                float dist = Vector3.Distance(eye, head);
                if (dist > NameTagRange) continue;
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0.2f) continue;
                if (Physics.Linecast(eye, head, out var hit, tagMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(p.transform)) continue;
                byte team = (byte)p.Team;
                string text = $"<color={TeamColor(team)}>{NetMatchDirector.PlayerName(cid)}</color>";
                float x = sp.x / S, yy = (Screen.height - sp.y) / S;
                float a = Mathf.Clamp01(1.2f - dist / NameTagRange);
                var size = tagStyle.CalcSize(new GUIContent(NetMatchDirector.PlayerName(cid)));
                var r = new Rect(x - size.x / 2f - 8f, yy - 24f, size.x + 16f, 22f);
                GUI.color = new Color(0f, 0f, 0f, 0.45f * a); GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(r, text, tagStyle);
                GUI.color = Color.white;
                NameTagsDrawn++;
            }
        }

        void DrawScoreboard(NetMatchDirector d, float y, bool final)
        {
            int n = d.Stats.Count;
            bool showMvp = final && d.HasMvp && d.IndexOfStat(d.Mvp.Value) >= 0;
            float w = 760f, rowH = BoardRow, mvpH = showMvp ? BoardMvp : 0f, h = BoardHeight(n, showMvp);
            var r = new Rect(W / 2f - w / 2f, y, w, h);
            if (r.yMax > H - 46f) r.y = Mathf.Max(10f, H - 46f - h);
            Box(r, 0.7f);
            GUI.Label(new Rect(r.x, r.y + 4, w, 28), final ? "RESUMEN DE LA PARTIDA" : "PUNTUACIONES", title);
            float top = r.y + 34f;
            if (showMvp) { DrawMvp(d, new Rect(r.x + 12f, top, w - 24f, mvpH - 8f)); top += mvpH; }
            float[] cols = { 20f, 300f, 400f, 480f, 570f, 660f };
            string[] heads = { "Jugador", "Equipo", "Bajas", "Muertes", "Daño", "Cajas" };
            for (int c = 0; c < cols.Length; c++) GUI.Label(new Rect(r.x + cols[c], top, 110, 24), $"<color=#c8b890>{heads[c]}</color>", label);
            ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            int row = 0;
            for (int team = 0; team < 2; team++)
                for (int i = 0; i < n; i++)
                {
                    var s = d.Stats[i];
                    if (s.Team != team) continue;
                    float ry = top + 26f + rowH * row++;
                    bool mvp = showMvp && s.ClientId == d.Mvp.Value;
                    if (mvp) Fill(new Rect(r.x + 8, ry, w - 16, rowH - 2), new Color(1f, 0.83f, 0.29f, 0.22f));
                    else if (s.ClientId == localId) Fill(new Rect(r.x + 8, ry, w - 16, rowH - 2), new Color(1f, 1f, 1f, 0.08f));
                    var face = Portrait(s.Team);
                    if (face != null) GUI.DrawTexture(new Rect(r.x + cols[0], ry + 1, rowH - 4, rowH - 4), face, ScaleMode.ScaleToFit);
                    string col = TeamColor(s.Team);
                    GUI.Label(new Rect(r.x + cols[0] + rowH, ry, cols[1] - cols[0] - rowH, rowH), $"<color={col}>{NetMatchDirector.PlayerName(s.ClientId)}</color>{(s.ClientId == localId ? " (tu)" : "")}{(mvp ? "  <color=#ffd34a>MVP</color>" : "")}", label);
                    GUI.Label(new Rect(r.x + cols[1], ry, 90, rowH), $"<color={col}>{TeamName(s.Team)}</color>", label);
                    GUI.Label(new Rect(r.x + cols[2], ry, 80, rowH), s.Kills.ToString(), label);
                    GUI.Label(new Rect(r.x + cols[3], ry, 80, rowH), s.Deaths.ToString(), label);
                    GUI.Label(new Rect(r.x + cols[4], ry, 90, rowH), s.Damage.ToString(), label);
                    GUI.Label(new Rect(r.x + cols[5], ry, 80, rowH), s.Pickups.ToString(), label);
                }
        }

        static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

        /// <summary>The MVP chosen by the host: portrait of its team design, name, team and the stats that made it MVP.</summary>
        void DrawMvp(NetMatchDirector d, Rect r)
        {
            var s = d.Stats[d.IndexOfStat(d.Mvp.Value)];
            Fill(r, new Color(1f, 0.83f, 0.29f, 0.16f));
            Fill(new Rect(r.x, r.y, r.width, 2f), new Color(1f, 0.83f, 0.29f, 0.9f));
            Fill(new Rect(r.x, r.yMax - 2f, r.width, 2f), new Color(1f, 0.83f, 0.29f, 0.9f));
            var face = Portrait(s.Team);
            if (face != null) GUI.DrawTexture(new Rect(r.x + 8f, r.y + 4f, r.height - 8f, r.height - 8f), face, ScaleMode.ScaleToFit);
            float x = r.x + r.height + 10f;
            GUI.Label(new Rect(x, r.y + 6f, r.width - x + r.x, 34f), $"<size=26><color=#ffd34a>MVP</color></size>   <size=24><color={TeamColor(s.Team)}>{NetMatchDirector.PlayerName(s.ClientId)}</color></size>   <color=#c8b890>Equipo {TeamName(s.Team)}</color>", label);
            GUI.Label(new Rect(x, r.y + 42f, r.width - x + r.x, 28f), $"{Count(s.Kills, "baja", "bajas")}  ·  {Count(s.Deaths, "muerte", "muertes")}  ·  {s.Damage} daño  ·  {Count(s.Pickups, "caja", "cajas")}", small);
        }
    }

    static class PlayerIdentityExtensions
    {
        public static ulong OwnerClientId(this PlayerIdentity id)
        {
            var no = id != null ? id.GetComponent<NetworkObject>() : null;
            return no != null ? no.OwnerClientId : ulong.MaxValue;
        }
    }
}
