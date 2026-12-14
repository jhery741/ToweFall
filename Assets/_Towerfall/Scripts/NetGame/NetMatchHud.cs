using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.NetGame
{
    /// <summary>
    /// In-match overlay of an online game (only while the match map is loaded in a network session): code, players
    /// n/4 and the local player's health (or the respawn notice) in the top right corner. F1 opens a small panel to
    /// copy the code (host) or leave the match; leaving returns to the main menu (NetGameFlow).
    /// </summary>
    public sealed class NetMatchHud : MonoBehaviour
    {
        bool panel;
        GUIStyle bar, big, box, button, victory, victorySub;
        NetSessionService service;

        void Awake()
        {
            service = GetComponent<NetSessionService>();
            if (GetComponent<MatchOverlay>() == null) gameObject.AddComponent<MatchOverlay>();   // timer, events, feed, abilities, scoreboard
            if (GetComponent<CannonHud>() == null) gameObject.AddComponent<CannonHud>();         // launch cannons (2026-12-12)
            if (GetComponent<ArcadeHud>() == null) gameObject.AddComponent<ArcadeHud>();         // redesigned HUD (2026-12-12)
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && Active && !ArcadeHud.Showing) panel = !panel;   // 2026-12-13: the new HUD has its PAUSA menu
            if (!Active) panel = false;
            useGUILayout = panel;                                  // only the F1 panel uses GUILayout: no layout pass (and its garbage) otherwise
            if (panel) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        bool Active => NetGameFlow.Instance != null && NetGameFlow.Instance.InGame && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        public static int Players()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return 0;
            if (nm.IsServer) return nm.ConnectedClientsIds.Count;
            return NetLobbyState.Instance != null ? NetLobbyState.Instance.Players.Value : 0;
        }

        void Styles()
        {
            if (bar != null) return;
            bar = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, richText = true, wordWrap = false, clipping = TextClipping.Clip };
            bar.normal.textColor = new Color(1f, 0.96f, 0.86f);
            big = new GUIStyle(bar) { fontSize = 26, alignment = TextAnchor.MiddleCenter };
            box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 12, 12) };
            button = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            victory = new GUIStyle(GUI.skin.label) { fontSize = 96, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            victory.normal.textColor = new Color(1f, 0.85f, 0.3f);
            victorySub = new GUIStyle(victory) { fontSize = 54 };
        }

        /// <summary>Text of the final announcement (same on every machine: it comes from NetMatchState.Winner).</summary>
        public static string ResultTitle(MatchResult r) => r == MatchResult.Draw ? "¡EMPATE!" : "¡VICTORIA!";
        public static string ResultLine(MatchResult r) => r switch
        {
            MatchResult.RedWins => "¡GANA EL EQUIPO ROJO!",
            MatchResult.BlueWins => "¡GANA EL EQUIPO AZUL!",
            MatchResult.Draw => "Los dos equipos han sido eliminados a la vez",
            _ => "",
        };

        void DrawResult(MatchResult r)
        {
            float top = MatchOverlay.ResultTop(H);   // moved up when the summary below would not fit (2026-12-06)
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, top, W, 260), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string color = r == MatchResult.RedWins ? "#ff5a4a" : r == MatchResult.BlueWins ? "#5a9aff" : "#ffffff";
            // each machine sees its own outcome: its team won (VICTORIA), lost (DERROTA) or a draw
            var meId = PlayerRegistry.Local;
            string titleText = ResultTitle(r);
            if (meId != null && r != MatchResult.Draw)
            {
                bool won = (r == MatchResult.RedWins) == (meId.Team == Towerfall.Gameplay.Team.Red);
                titleText = won ? "¡VICTORIA!" : "<color=#d0d0d0>DERROTA</color>";
            }
            GUI.Label(new Rect(0, top + 20, W, 120), titleText, victory);
            var m = NetMatchState.Instance;
            string line = m != null && m.EndReason.Value == 1 && r != MatchResult.Draw ? ResultLine(r) + "  (tiempo agotado)"
                        : m != null && m.EndReason.Value == 1 ? "Tiempo agotado: igualados en spawners y bajas" : ResultLine(r);
            GUI.Label(new Rect(0, top + 140, W, 90), $"<color={color}>{(line.Length > 26 ? $"<size=38>{line}</size>" : line)}</color>", victorySub);
        }

        // ------------------------------------------------------------------ ability roulette and power-ups

        GUIStyle small, smallCenter, smallRight;

        // cached texts (rebuilt only when what they show changes)
        string topBarText, rouletteText, noticeTitle, noticeEffect;
        (string, int, int, int, int, int, bool, bool) topBarKey;
        (byte, int, byte, int) rouletteKey;
        int noticeTitleFor = -1;
        readonly string[] rowTimeText = new string[PowerupCatalog.TimedCount];
        readonly int[] rowTenths = new int[PowerupCatalog.TimedCount];

        void Small()
        {
            if (small != null) return;
            small = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, richText = true, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            smallCenter = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            smallRight = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
        }

        /// <summary>Layout of the HUD pieces in its own (scaled) space, for the tests: indicator, notification, power-up rows.</summary>
        // (w, h = the HUD's own space: screen size / scale)
        public static Rect IndicatorRect(float w, float h) => new(w / 2f - 260f, 46f, 520f, 52f);
        public static Rect NotificationRect(float w, float h) => new(w / 2f - 210f, h * 0.22f, 420f, 64f);
        public static Rect PowerupRowRect(float w, float h, int index) => new(16f, h - 70f - 58f * index, 290f, 52f);
        public static Rect TopBarRect(float w, float h) => new(w - 820f, 6f, 812f, 34f);
        /// <summary>The spinning wheel (left, above the power-up rows) and the name under it.</summary>
        public static Rect RouletteWheelRect(float w, float h) => new(24f, Mathf.Max(60f, h * 0.5f - 230f), 280f, 280f);
        public static Rect RouletteNameRect(float w, float h) { var r = RouletteWheelRect(w, h); return new Rect(r.x - 8f, r.yMax + 4f, r.width + 16f, 50f); }
        /// <summary>The wheel stays on screen this long after it stops (the result is read).</summary>
        public const float RouletteHold = 2.5f;
        int seenGrants = -1; float noticeUntil; Powerup noticeType;

        static string Clock(float seconds) { int t = Mathf.CeilToInt(seconds); return $"{t / 60}:{t % 60:00}"; }

        /// <summary>2026-12-12: this player died during its ability (it is lost until the next roulette).</summary>
        static bool LostByDying(NetAbilityRoulette r)
        {
            var me = Towerfall.Multiplayer.PlayerRegistry.Local;
            if (me == null || !PowerupCatalog.IsTimed(r.Current) || r.MyAbilityLeft <= 0f) return false;
            var hp = me.GetComponent<NetHealth>(); var pw = me.GetComponent<NetPowerups>();
            if (hp != null && hp.Dead.Value) return true;
            double sinceStart = Unity.Netcode.NetworkManager.Singleton != null ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time - r.ActiveStart : 0d;
            return pw != null && !pw.IsActive(r.Current) && sinceStart > 1.0;
        }

        /// <summary>Text of the roulette indicator (also used by the tests and the auto test).</summary>
        public static string RouletteLine(NetAbilityRoulette r)
        {
            if (r == null) return "";
            int total = NetAbilityRoulette.Times.Length;
            return r.Phase switch
            {
                RouletteRules.Phase.Spinning => $"¡GIRA LA RULETA DE HABILIDADES!  ({r.Round.Value}/{total})",
                RouletteRules.Phase.Active when LostByDying(r) => $"HABILIDAD PERDIDA AL MORIR  -  PRÓXIMA RULETA EN {Clock(r.ActiveLeft + RouletteRules.ChargeSeconds)}",
                RouletteRules.Phase.Active => r.MyAbilityLeft > 0f || !PowerupCatalog.IsTimed(r.Current)
                    ? $"{(PowerupCatalog.IsCurse(r.Current) ? "MALDICIÓN" : "TU HABILIDAD")}: {PowerupCatalog.Name(r.Current).ToUpperInvariant()}  -  {Clock(PowerupCatalog.IsTimed(r.Current) ? r.MyAbilityLeft : r.ActiveLeft)}"
                    : $"{PowerupCatalog.Name(r.Current).ToUpperInvariant()} TERMINADA  -  PRÓXIMA RULETA EN {Clock(r.ActiveLeft + RouletteRules.ChargeSeconds)}",
                RouletteRules.Phase.Finished => "SIN MÁS RULETAS  -  TRAMO FINAL",
                _ => r.NextIn < 0f ? "RULETA DE HABILIDADES" : r.Round.Value == 0
                    ? $"PRIMERA RULETA DE HABILIDADES EN {Clock(r.NextIn)}"
                    : $"PRÓXIMA RULETA EN {Clock(r.NextIn)}  ({r.Round.Value}/{total} jugadas)",
            };
        }

        /// <summary>Top indicator (where the flag's was) and, while it spins and a moment after, the wheel itself.</summary>
        void DrawRoulette()
        {
            var r = NetAbilityRoulette.Instance;
            if (r == null || !r.IsSpawned) return;
            Small();
            var ind = IndicatorRect(W, H);
            float w = ind.width, x = ind.x, y = ind.y;
            var phase = r.Phase;
            GUI.color = new Color(0f, 0f, 0f, 0.5f); GUI.DrawTexture(new Rect(x, y, w, 52), Texture2D.whiteTexture);
            float fill = phase switch
            {
                RouletteRules.Phase.Active => LostByDying(r) ? 0f : PowerupCatalog.IsTimed(r.Current) ? r.MyAbilityLeft / NetAbilityRoulette.LengthOf(r.Current) : r.ActiveLeft / NetAbilityRoulette.Ability,
                RouletteRules.Phase.Spinning => 1f,
                _ => 0f,
            };
            GUI.color = new Color(1f, 1f, 1f, 0.15f); GUI.DrawTexture(new Rect(x + 8, y + 32, w - 16, 12), Texture2D.whiteTexture);
            GUI.color = phase == RouletteRules.Phase.Spinning ? (Mathf.Repeat(Time.time * 4f, 1f) < 0.5f ? new Color(1f, 0.85f, 0.3f) : Color.white) : PowerupIcons.Tint(r.Current);
            GUI.DrawTexture(new Rect(x + 8, y + 32, (w - 16) * Mathf.Clamp01(fill), 12), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var key = ((byte)phase, r.Round.Value, (byte)r.Current, Mathf.CeilToInt(phase == RouletteRules.Phase.Active ? r.ActiveLeft + 1000f * r.MyAbilityLeft : Mathf.Max(0f, r.NextIn)));
            if (rouletteText == null || !key.Equals(rouletteKey)) { rouletteKey = key; rouletteText = RouletteLine(r); }
            GUI.Label(new Rect(x, y + 4, w, 26), rouletteText, smallCenter);

            // the wheel: during the spin and RouletteHold seconds after it stops
            if (r.Round.Value <= 0 || r.Cancelled.Value) return;
            var match = NetMatchState.Instance;
            if (match != null && match.IsOver) return;
            float sinceStop = (float)(NetworkManager.Singleton.ServerTime.Time - r.ActiveStart);
            if (phase != RouletteRules.Phase.Spinning && !(phase == RouletteRules.Phase.Active && sinceStop < RouletteHold)) return;
            var wr = RouletteWheelRect(W, H);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(wr.x - 8, wr.y - 18, wr.width + 16, wr.height + 82), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float rot = r.Rotation;
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(rot, Vector2.Scale(wr.center, new Vector2(UiScale, UiScale)));   // pivot in screen space
            GUI.DrawTexture(wr, RouletteArt.Wheel, ScaleMode.ScaleToFit, true);
            GUI.matrix = saved;
            // pointer: a gold triangle at the top
            var tip = new Rect(wr.center.x - 14f, wr.y - 14f, 28f, 26f);
            GUI.Label(tip, "<size=30><color=#ffd34a>▼</color></size>", smallCenter);
            // the name under the pointer (changes while it spins; the result once it stops)
            var under = phase == RouletteRules.Phase.Spinning ? RouletteRules.UnderPointer(rot) : r.Current;
            var nr = RouletteNameRect(W, H);
            string title = phase == RouletteRules.Phase.Spinning ? PowerupCatalog.Name(under).ToUpperInvariant()
                         : $"<color=#ffd34a>{PowerupCatalog.Name(under).ToUpperInvariant()}</color>";
            GUI.Label(new Rect(nr.x, nr.y, nr.width, 26), title, smallCenter);
            GUI.Label(new Rect(nr.x, nr.y + 24, nr.width, 24), phase == RouletteRules.Phase.Spinning ? "..." : $"{PowerupCatalog.Effect(under)} · {NetAbilityRoulette.LengthOf(under):0} s", smallCenter);
        }

        void DrawPowerups(PlayerIdentity me)
        {
            var pw = me != null ? me.GetComponent<NetPowerups>() : null;
            if (pw == null || !pw.IsSpawned) return;
            Small();
            // notification of the last power-up received (Heal included: no timer)
            if (seenGrants < 0) seenGrants = pw.GrantCount.Value;
            if (pw.GrantCount.Value != seenGrants) { seenGrants = pw.GrantCount.Value; noticeType = (Powerup)pw.LastGranted.Value; noticeUntil = Time.unscaledTime + 3f; }
            if (Time.unscaledTime < noticeUntil)
            {
                var r = NotificationRect(W, H);
                GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = PowerupIcons.Tint(noticeType); GUI.DrawTexture(new Rect(r.x + 8, r.y + 4, 56, 56), PowerupIcons.Get(noticeType));
                GUI.color = Color.white;
                if (noticeTitleFor != (int)noticeType)
                {
                    noticeTitleFor = (int)noticeType;
                    noticeTitle = "MEJORA: " + PowerupCatalog.Name(noticeType).ToUpperInvariant();
                    noticeEffect = PowerupCatalog.Effect(noticeType) + (PowerupCatalog.IsTimed(noticeType) ? $"  ({Mathf.Max(PowerupCatalog.Duration(noticeType), pw.Remaining(noticeType)):0} s)" : "");
                }
                GUI.Label(new Rect(r.x + 72, r.y + 6, r.width - 80, 26), noticeTitle, small);
                GUI.Label(new Rect(r.x + 72, r.y + 32, r.width - 80, 24), noticeEffect, small);
            }
            // active power-ups with the time left, bottom left (out of the line of fire)
            int row = 0;
            for (int i = PowerupCatalog.TimedCount - 1; i >= 0; i--)
            {
                var p = (Powerup)i;
                float left = pw.Remaining(p);
                if (left <= 0f) continue;
                var r = PowerupRowRect(W, H, row++);
                GUI.color = new Color(0f, 0f, 0f, 0.5f); GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = PowerupIcons.Tint(p); GUI.DrawTexture(new Rect(r.x + 4, r.y + 4, 44, 44), PowerupIcons.Get(p));
                // the roulette's minute (or any longer grant) fills the bar from its own length
                var rl = NetAbilityRoulette.Instance;
                float total = rl != null && rl.IsSpawned && rl.Phase == RouletteRules.Phase.Active && rl.Current == p ? NetAbilityRoulette.LengthOf(p) : PowerupCatalog.Duration(p);
                float frac = Mathf.Clamp01(left / Mathf.Max(total, 0.01f));
                GUI.DrawTexture(new Rect(r.x + 54, r.y + 40, (r.width - 62) * frac, 6), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x + 54, r.y + 6, r.width - 112, 30), PowerupCatalog.Name(p), small);
                int tenths = Mathf.CeilToInt(left * 10f);
                if (rowTimeText[i] == null || rowTenths[i] != tenths) { rowTenths[i] = tenths; rowTimeText[i] = $"{left:0.0} s"; }
                GUI.Label(new Rect(r.x + r.width - 58, r.y + 6, 52, 30), rowTimeText[i], smallRight);
            }
        }

        // Small screens: the whole HUD is drawn at a reduced scale (at least 0.75), as if the screen were 1280 x 720, so
        // the pieces keep their places and never overlap; at 1280 x 720 and above nothing changes (scale 1).
        public const float ReferenceWidth = 1280f, ReferenceHeight = 720f, MinScale = 0.75f;
        public static float ScaleFor(float screenW, float screenH) => Mathf.Clamp(Mathf.Min(screenW / ReferenceWidth, screenH / ReferenceHeight), MinScale, 1f);
        public static float UiScale => ScaleFor(Screen.width, Screen.height);
        static float W => Screen.width / UiScale;
        static float H => Screen.height / UiScale;

        void OnGUI()
        {
            GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));
            if (!Active || service == null) return;
            Styles();
            var nm = NetworkManager.Singleton;
            var me = PlayerRegistry.Local;
            var health = me != null ? me.GetComponent<NetHealth>() : null;
            var match = NetMatchState.Instance;
            bool canRespawn = match == null || me == null || match.CanRespawn(me.Team);
            // the text is rebuilt only when something it shows changes (OnGUI runs twice per frame: no garbage each frame)
            var key = (service.Code, Players(), me != null ? (int)me.Team : -1, match != null ? match.RedSpawners.Value : -2, match != null ? match.BlueSpawners.Value : -2,
                       health != null ? Mathf.FloorToInt(health.Health.Value * 10f) : -1, health != null && health.Dead.Value, canRespawn);
            if (topBarText == null || !key.Equals(topBarKey))
            {
                topBarKey = key;
                string life = health == null ? "" : health.Dead.Value
                    ? (canRespawn ? "   <color=#ff8080>ELIMINADO - reapareces en unos segundos</color>" : "   <color=#ff8080>ELIMINADO - tu equipo ya no puede reaparecer</color>")
                    : "";                                          // health has its own bar (MatchOverlay)
                string spawners = match == null || match.RedSpawners.Value < 0 ? "" :
                    $"   Spawners <color=#ff6060>{match.RedSpawners.Value}</color>/<color=#6aa8ff>{match.BlueSpawners.Value}</color>";
                string team = me != null ? (me.Team == Towerfall.Gameplay.Team.Red ? "   Equipo <color=#ff6060>ROJO</color>" : "   Equipo <color=#6aa8ff>AZUL</color>") : "   Entrando...";
                topBarText = $"Codigo <b>{service.Code}</b>   Jugadores {Players()}/{NetSessionService.MaxPlayers}{team}{spawners}{life}   <size=14>(F1 menu)</size>";
            }
            if (!ArcadeHud.Showing)                                  // 2026-12-12: the new HUD shows all of this its own way
            {
                var r = new Rect(W - 820, 8, 810, 30);
                GUI.color = new Color(0f, 0f, 0f, 0.45f); GUI.DrawTexture(new Rect(W - 820, 6, 812, 34), Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.Label(r, topBarText, bar);
                DrawRoulette();
                DrawPowerups(me);
            }
            if (match != null && match.IsOver && !ArcadeHud.ResultsShowing) DrawResult(match.Result);   // 2026-12-13: the new results screen
            if (!panel) return;
            var area = new Rect(W / 2f - 230, H / 2f - 140, 460, 280);
            GUILayout.BeginArea(area, box);
            GUILayout.Label("PARTIDA ONLINE", big);
            GUILayout.Label($"Codigo: <b>{service.Code}</b>   ·   Jugadores {Players()}/{NetSessionService.MaxPlayers}", bar);
            GUILayout.Space(8);
            if (nm.IsServer && GUILayout.Button("Copiar codigo", button, GUILayout.Height(40)) && service.Code.Length > 0) GUIUtility.systemCopyBuffer = service.Code;
            GUI.enabled = !service.Busy;
            if (GUILayout.Button(nm.IsServer ? "Cerrar la partida y volver al menu" : "Salir de la partida", button, GUILayout.Height(44)))
            {
                NetGameFlow.EndMessage = nm.IsServer ? "Has cerrado la partida." : "Has salido de la partida.";
                _ = service.Leave();
            }
            GUI.enabled = true;
            if (GUILayout.Button("Seguir jugando", button, GUILayout.Height(40))) panel = false;
            GUILayout.EndArea();
        }
    }
}
