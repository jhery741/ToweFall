using TMPro;
using Towerfall.Menu;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static Towerfall.NetGame.HudUi;

namespace Towerfall.NetGame
{
    /// <summary>
    /// In-match PAUSA menu (2026-12-13, replaces the old F1 IMGUI panel when the new HUD is on): Esc or F1 opens it.
    /// The match keeps running for everybody (it is an online match): the menu says so. CONTINUAR, COPIAR (the room's code /
    /// the LAN host's IP), AYUDA (the controls card of the HUD), and SALIR DE LA PARTIDA / CERRAR LA PARTIDA (host).
    /// Its own canvas with a raycaster (the HUD never takes input); an EventSystem is created only while it is open and the
    /// scene has none. While it is open a click never captures the mouse again.
    /// </summary>
    public sealed class HudPause
    {
        HudContext c; GameObject canvasGo; RectTransform root; TextMeshProUGUI room; Button copy, leave;
        TextMeshProUGUI leaveLabel, notice; GameObject ownEventSystem; float noticeUntil;
        NetSessionService service; System.Action toggleHelp;

        public bool Open { get; private set; }
        public Button LeaveButton => leave;
        public Button ContinueButton { get; private set; }

        public void Build(HudContext ctx, NetSessionService session, System.Action helpToggle)
        {
            c = ctx; service = session; toggleHelp = helpToggle; var s = ctx.Skin;
            canvasGo = new GameObject("TF_Pausa", typeof(RectTransform)) { layer = 5 };
            Object.DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 70;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var dim = Stretch(Img(canvasGo.transform, "Velo", null, new Color(0.01f, 0.015f, 0.03f, 0.6f), Vector2.zero, Vector2.zero));
            dim.raycastTarget = true;
            root = Rect(canvasGo.transform, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 600f));
            Stretch(Img(root, "Fondo", s.PanelFill, A(HudStyle.Bg, 0.94f), Vector2.zero, Vector2.zero, sliced: true));
            Stretch(Img(root, "Marco", s.PanelFrame, A(Color.white, 0.18f), Vector2.zero, Vector2.zero, sliced: true));
            var title = Txt(root, "Titulo", s.Title, 64f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, 236f), new Vector2(560f, 80f), "PAUSA");
            title.fontSharedMaterial = ctx.TitleShadow;
            Img(root, "Linea", s.LineGlow, A(HudStyle.Red, 0.9f), new Vector2(0f, 192f), new Vector2(460f, 8f));
            var sub = Txt(root, "Aviso", s.BodySemi, 24f, HudStyle.Grey, TextAlignmentOptions.Center, new Vector2(0f, 160f), new Vector2(560f, 32f), "La partida sigue en curso para todos");
            sub.fontSharedMaterial = ctx.SemiShadow;
            room = Txt(root, "Sala", s.Body, 28f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, 118f), new Vector2(580f, 40f));
            room.fontSharedMaterial = ctx.BodyShadow;
            ContinueButton = Btn(root, "Button_Continuar", "CONTINUAR", new Vector2(0f, 50f), HudStyle.Red, () => SetOpen(false));
            copy = Btn(root, "Button_Copiar", "COPIAR CÓDIGO", new Vector2(0f, -30f), HudStyle.Bg2, Copy);
            Btn(root, "Button_Ayuda", "AYUDA (CONTROLES)", new Vector2(0f, -110f), HudStyle.Bg2, () => { toggleHelp?.Invoke(); SetOpen(false); });
            leave = Btn(root, "Button_Salir", "SALIR DE LA PARTIDA", new Vector2(0f, -190f), new Color(0.35f, 0.08f, 0.12f), Leave);
            leaveLabel = leave.GetComponentInChildren<TextMeshProUGUI>();
            notice = Txt(root, "Nota", s.BodySemi, 22f, HudStyle.Gold, TextAlignmentOptions.Center, new Vector2(0f, -258f), new Vector2(580f, 30f));
            notice.fontSharedMaterial = ctx.SemiShadow;
            canvasGo.SetActive(false);
        }

        Button Btn(RectTransform parent, string name, string text, Vector2 pos, Color fill, UnityEngine.Events.UnityAction onClick)
        {
            var s = c.Skin;
            var img = Img(parent, name, s.PanelFill, A(fill, 0.95f), pos, new Vector2(440f, 64f), sliced: true);
            img.raycastTarget = true;
            Stretch(Img(img.rectTransform, "Marco", s.PanelFrame, A(Color.white, 0.3f), Vector2.zero, Vector2.zero, sliced: true));
            var t = Txt(img.rectTransform, "Text", s.Title, 30f, Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(420f, 56f), text);
            t.fontSharedMaterial = c.TitleShadow;
            var b = img.gameObject.AddComponent<Button>(); b.targetGraphic = img;
            var cb = b.colors; cb.highlightedColor = new Color(1.25f, 1.25f, 1.3f); cb.colorMultiplier = 1.3f; cb.pressedColor = new Color(0.8f, 0.8f, 0.85f); b.colors = cb;
            b.onClick.AddListener(() => MenuSfx.Play(name == "Button_Continuar" ? MenuSfx.Kind.Back : MenuSfx.Kind.Confirm));
            b.onClick.AddListener(onClick);
            return b;
        }

        public void Toggle() => SetOpen(!Open);

        public void SetOpen(bool open)
        {
            if (canvasGo == null || Open == open) return;
            Open = open;
            canvasGo.SetActive(open);
            Towerfall.Player.PrototypePlayerController.CursorLockBlocked = open;
            if (open)
            {
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                if (EventSystem.current == null)
                {
                    ownEventSystem = new GameObject("TF_Pausa_EventSystem");
                    ownEventSystem.AddComponent<EventSystem>(); ownEventSystem.AddComponent<InputSystemUIInputModule>();
                }
                MenuSfx.Play(MenuSfx.Kind.Panel, 0.8f);
                Refresh();
            }
            else if (ownEventSystem != null) { Object.Destroy(ownEventSystem); ownEventSystem = null; }
        }

        public void Tick()
        {
            if (!Open) return;
            Refresh();
        }

        void Refresh()
        {
            var nm = NetworkManager.Singleton;
            bool host = nm != null && nm.IsServer;
            bool lan = service != null && service.Mode == NetSessionService.SessionMode.Lan;
            string code = service != null ? service.Code : "";
            string line = code.Length > 0 ? $"{(lan ? "IP" : "CÓDIGO")}: <color=#FFC83D>{code}</color>   ·   {NetMatchHud.Players()}/{NetSessionService.MaxPlayers} JUGADORES" : $"{NetMatchHud.Players()}/{NetSessionService.MaxPlayers} JUGADORES";
            if (room.text != line) room.text = line;
            copy.gameObject.SetActive(code.Length > 0);
            var copyText = copy.GetComponentInChildren<TextMeshProUGUI>(); string ct = lan ? "COPIAR IP" : "COPIAR CÓDIGO";
            if (copyText.text != ct) copyText.text = ct;
            string lt = host ? "CERRAR LA PARTIDA" : "SALIR DE LA PARTIDA";
            if (leaveLabel.text != lt) leaveLabel.text = lt;
            leave.interactable = service != null && !service.Busy;
            string n = Time.unscaledTime < noticeUntil ? (lan ? "IP copiada al portapapeles" : "Código copiado al portapapeles") : host ? "Si cierras la partida, terminará para todos." : "";
            if (notice.text != n) notice.text = n;
        }

        void Copy()
        {
            if (service == null || string.IsNullOrEmpty(service.Code)) return;
            GUIUtility.systemCopyBuffer = service.Code;
            noticeUntil = Time.unscaledTime + 2.5f;
        }

        void Leave()
        {
            var nm = NetworkManager.Singleton;
            if (service == null || service.Busy) return;
            NetGameFlow.EndMessage = nm != null && nm.IsServer ? "Has cerrado la partida." : "Has salido de la partida.";
            SetOpen(false);
            _ = service.Leave();
        }

        public void Destroy()
        {
            SetOpen(false);
            if (canvasGo != null) Object.Destroy(canvasGo);
        }
    }
}
