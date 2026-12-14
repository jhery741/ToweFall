using TMPro;
using Towerfall.Gameplay;
using Towerfall.Netcode;
using UnityEngine;
using UnityEngine.UI;
using static Towerfall.NetGame.HudUi;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Match start countdown (2026-12-14): "¿LISTOS?", 3, 2, 1, "¡A LUCHAR!" in the middle of the screen. Each number
    /// punches in (big to normal size, a ring bursting out in the player's team colour, a beep), "¡A LUCHAR!" in gold with
    /// sparks flying and a fanfare. It reads the host's countdown end (network time), so every machine shows the same number
    /// at the same moment; while it runs nobody moves, shoots or uses abilities (see NetMatchDirector.InCountdown).
    /// </summary>
    public sealed class HudCountdown
    {
        HudContext c; RectTransform root, ring, ring2, glow; TextMeshProUGUI big, sub, team;
        Image ringImg, ring2Img, glowImg, band, disc, fixedRing; Material outlined; readonly RectTransform[] sparks = new RectTransform[14]; readonly Vector2[] sparkDir = new Vector2[14];
        AudioClip tick, go;
        int shownStep = -99; float stepT, goT = -1f; bool counting;

        public bool Visible => root != null && root.gameObject.activeSelf;
        public string Text => big != null ? big.text : "";
        public int NumbersShown { get; private set; }
        public bool GoShown { get; private set; }

        public void Build(HudContext ctx)
        {
            c = ctx; var s = ctx.Skin;
            tick = Resources.Load<AudioClip>("Countdown/cd_tick"); go = Resources.Load<AudioClip>("Countdown/cd_go");
            root = Rect(ctx.Root, "CuentaAtras", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));
            band = Img(root, "Franja", s.LineGlow, A(HudStyle.Bg, 0.55f), new Vector2(0f, 40f), new Vector2(1920f, 420f));
            glowImg = Img(root, "Brillo", s.Glow, A(Color.white, 0.5f), new Vector2(0f, 60f), new Vector2(760f, 760f)); glow = glowImg.rectTransform;
            disc = Img(root, "Disco", s.Glow, A(HudStyle.Bg, 0.85f), new Vector2(0f, 60f), new Vector2(430f, 430f));
            ringImg = Img(root, "Aro", s.GlowRing, Color.white, new Vector2(0f, 60f), new Vector2(400f, 400f)); ring = ringImg.rectTransform;
            fixedRing = Img(root, "AroFijo", s.GlowRing, Color.white, new Vector2(0f, 60f), new Vector2(360f, 360f));
            ring2Img = Img(root, "Aro2", s.GlowRing, Color.white, new Vector2(0f, 60f), new Vector2(380f, 380f)); ring2 = ring2Img.rectTransform;
            for (int i = 0; i < sparks.Length; i++)
            {
                var sp = Img(root, $"Chispa_{i}", s.Spark, HudStyle.Gold, new Vector2(0f, 60f), new Vector2(46f, 46f));
                sparks[i] = sp.rectTransform;
                float a = (i / (float)sparks.Length) * Mathf.PI * 2f + 0.2f;
                sparkDir[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (0.8f + 0.4f * ((i * 37) % 10) / 10f);
            }
            big = Txt(root, "Numero", s.Title, 280f, Color.white, TextAlignmentOptions.Center, new Vector2(0f, 60f), new Vector2(1600f, 320f));
            big.fontSharedMaterial = ctx.TitleShadow; big.textWrappingMode = TextWrappingModes.NoWrap;
            outlined = new Material(ctx.TitleShadow) { name = "TF_CuentaAtras_Contorno" };
            outlined.EnableKeyword("OUTLINE_ON");
            outlined.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.22f);
            outlined.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.03f, 0.04f, 0.09f, 1f));
            outlined.SetFloat(ShaderUtilities.ID_FaceDilate, 0.12f);
            big.fontSharedMaterial = outlined;
            big.enableVertexGradient = true;
            sub = Txt(root, "Subtitulo", s.BodySemi, 40f, HudStyle.White, TextAlignmentOptions.Center, new Vector2(0f, -150f), new Vector2(1400f, 56f));
            sub.fontSharedMaterial = ctx.SemiShadow;
            team = Txt(root, "Equipo", s.Body, 30f, HudStyle.Grey, TextAlignmentOptions.Center, new Vector2(0f, -200f), new Vector2(1400f, 44f));
            team.fontSharedMaterial = ctx.BodyShadow;
            root.gameObject.SetActive(false);
        }

        public void Hide() { if (root != null) root.gameObject.SetActive(false); shownStep = -99; goT = -1f; counting = false; }

        /// <summary>Per frame: the director's countdown (network time) and the local player's team.</summary>
        public void Tick(NetMatchDirector d, Team? myTeam, float dt)
        {
            if (root == null) return;
            bool inCountdown = d != null && d.InCountdown;
            if (inCountdown)
            {
                counting = true;
                float left = d.CountdownLeft;
                int step = left > 3f ? 4 : Mathf.Clamp(Mathf.CeilToInt(left), 1, 3);   // 4 = "¿LISTOS?"
                if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
                Color tc = myTeam == Team.Blue ? HudStyle.Blue : myTeam == Team.Red ? HudStyle.Red : HudStyle.Gold;
                if (step != shownStep)
                {
                    shownStep = step; stepT = 0f;
                    big.text = step == 4 ? "¿LISTOS?" : step.ToString();
                    big.fontSize = step == 4 ? 150f : 280f;
                    sub.text = step == 4 ? "Destruye los spawners de la torre enemiga" : "¡PREPÁRATE!";
                    team.text = myTeam.HasValue ? $"EQUIPO {(myTeam == Team.Blue ? "AZUL" : "ROJO")}" : "";
                    big.colorGradient = new VertexGradient(Color.white, Color.white, Color.Lerp(Color.white, tc, 0.85f), Color.Lerp(Color.white, tc, 0.85f));
                    team.color = A(tc, 0.95f);
                    if (step <= 3) { NumbersShown++; c.Play?.Invoke(tick, 0.9f); }
                }
                stepT += dt;
                Punch(stepT, tc, step == 4 ? 0.6f : 1f);
                SetSparks(-1f);
                return;
            }
            if (counting)                                     // the countdown just ended: ¡A LUCHAR!
            {
                counting = false; goT = 0f; GoShown = true; shownStep = 0;
                big.text = "¡A LUCHAR!"; big.fontSize = 190f; sub.text = ""; team.text = "";
                big.colorGradient = new VertexGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.1f), new Color(1f, 0.55f, 0.1f));
                c.Play?.Invoke(go, 1f);
            }
            if (goT >= 0f)
            {
                goT += dt;
                Punch(goT, HudStyle.Gold, 1.2f);
                big.color = Color.Lerp(Color.white, new Color(1f, 1f, 0.85f), Mathf.PingPong(goT * 6f, 1f));
                SetSparks(goT);
                float fade = 1f - Mathf.Clamp01((goT - 0.9f) / 0.35f);
                SetAlpha(fade);
                if (goT > 1.3f) { goT = -1f; root.gameObject.SetActive(false); }
                return;
            }
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        /// <summary>One step's animation: the text punches in, the rings burst out and fade, the glow breathes.</summary>
        void Punch(float t, Color tc, float strength)
        {
            float k = EaseOutBack(Mathf.Clamp01(t / 0.35f));
            float scale = Mathf.LerpUnclamped(1.9f, 1f, k);
            big.rectTransform.localScale = new Vector3(scale, scale, 1f);
            float tail = Mathf.Clamp01((t - 0.75f) / 0.25f);                    // the end of each second: shrink and fade a little
            big.alpha = Mathf.Clamp01(t / 0.12f) * (1f - 0.45f * tail);
            if (goT < 0f) big.color = Color.white;
            float r = EaseOut(Mathf.Clamp01(t / 0.6f));
            ring.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.9f * strength, r);
            ringImg.color = A(Color.Lerp(tc, Color.white, 0.3f), (1f - r));
            float r2 = EaseOut(Mathf.Clamp01((t - 0.12f) / 0.7f));
            ring2.localScale = Vector3.one * Mathf.Lerp(0.4f, 2.6f * strength, r2);
            ring2Img.color = A(Color.white, (1f - r2) * 0.5f);
            glow.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(t * 9f));
            glowImg.color = A(tc, 0.55f * (1f - 0.4f * tail));
            disc.color = A(HudStyle.Bg, goT >= 0f ? 0f : 0.75f);
            fixedRing.color = A(tc, goT >= 0f ? 0f : 0.9f);
            fixedRing.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -t * 40f);
            fixedRing.rectTransform.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(t * 12f));
            band.color = A(HudStyle.Bg, 0.5f);
            sub.alpha = Mathf.Clamp01(t / 0.25f); team.alpha = sub.alpha;
        }

        void SetSparks(float t)
        {
            for (int i = 0; i < sparks.Length; i++)
            {
                bool on = t >= 0f && t < 1.2f;
                if (sparks[i].gameObject.activeSelf != on) sparks[i].gameObject.SetActive(on);
                if (!on) continue;
                float k = EaseOut(Mathf.Clamp01(t / 0.9f));
                sparks[i].anchoredPosition = new Vector2(0f, 60f) + sparkDir[i] * (120f + 520f * k);
                sparks[i].localScale = Vector3.one * (1.4f - k);
                sparks[i].localRotation = Quaternion.Euler(0f, 0f, t * 360f * (i % 2 == 0 ? 1f : -1f));
            }
        }

        void SetAlpha(float a)
        {
            big.alpha = Mathf.Min(big.alpha, a);
            band.color = A(HudStyle.Bg, 0.5f * a);
            glowImg.color = A(glowImg.color, glowImg.color.a * a);
        }
    }
}
