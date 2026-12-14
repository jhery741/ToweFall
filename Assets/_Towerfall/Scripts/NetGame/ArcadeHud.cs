using System.Collections.Generic;
using Towerfall.Multiplayer;
using Towerfall.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.NetGame
{
    /// <summary>
    /// Redesigned in-match HUD (2026-12-12, "Modern Arcade Gaming UI", reference image approved by the user): a uGUI
    /// overlay canvas (scaled from 1920 x 1080, never takes input) with TextMeshPro texts and the generated sprites of
    /// HudSkin. It replaces the IMGUI top bar, clock, event notices, roulette, power-up rows, health bar and skill slots;
    /// the kill feed, name tags, help, scoreboard, result screen and the cannon panel stay as they were. It only READS
    /// the game state (roulette results, timers, health, cooldowns): no rule, no network message, nothing decided here.
    /// Every sound is a local 2D one-shot triggered by this machine's own state, so nothing plays twice in multiplayer.
    /// </summary>
    public sealed class ArcadeHud : MonoBehaviour
    {
        public static ArcadeHud Instance { get; private set; }
        /// <summary>True while the new HUD is on screen (the IMGUI parts it replaces stay hidden).</summary>
        public static bool Showing => Instance != null && Instance.shown;

        HudContext ctx; GameObject canvasGo; AudioSource audioSource; NetSessionService service;
        public HudTopBar Top { get; private set; }
        public HudEventAlert Alert { get; private set; }
        public HudWheel Wheel { get; private set; }
        public HudReward Card { get; private set; }
        public HudAbilities Abilities { get; private set; }
        public HudVitals Vitals { get; private set; }
        /// <summary>2026-12-13: the end-of-match screen (victory / defeat, MVP, summary).</summary>
        public HudResults Results { get; private set; }
        /// <summary>True while the new results screen is shown (the IMGUI result and summary stay hidden).</summary>
        public static bool ResultsShowing => Showing && Instance.Results != null && (Instance.Results.Visible || Instance.Cinematic.Active);
        /// <summary>2026-12-13: the losing tower's fall, before the results (local, visual only).</summary>
        public HudCinematic Cinematic { get; } = new HudCinematic();
        /// <summary>2026-12-13: the PAUSA menu (Esc / F1).</summary>
        public HudPause Pause { get; private set; }
        /// <summary>2026-12-14: 3, 2, 1, ¡A LUCHAR! at the start of the match.</summary>
        public HudCountdown Countdown { get; private set; }
        bool cinematicStarted;
        public Canvas Canvas { get; private set; }
        bool shown; int seenGrants = -1;
        /// <summary>Sounds played by this HUD (tests: no duplicates).</summary>
        public readonly Dictionary<string, int> SoundCounts = new();
        public float UiVolume = 0.6f;

        void Awake()
        {
            Instance = this;
            service = GetComponent<NetSessionService>();
            var skin = HudSkin.Instance;
            if (skin == null || skin.Title == null) { Debug.LogWarning("[TFNET] HUD: falta Resources/HudSkin; se usa el HUD anterior"); enabled = false; return; }
            Build(skin);
        }

        void OnDestroy() { Towerfall.Player.PrototypePlayerController.MovementFrozen = false; Cinematic.Reset(); Pause?.Destroy(); if (Instance == this) Instance = null; if (canvasGo != null) Destroy(canvasGo); }

        void Build(HudSkin skin)
        {
            canvasGo = new GameObject("TF_ArcadeHud", typeof(RectTransform));
            canvasGo.layer = 5;
            DontDestroyOnLoad(canvasGo);
            Canvas = canvasGo.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay; Canvas.sortingOrder = 50; Canvas.pixelPerfect = false;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 1f;
            // no GraphicRaycaster: the HUD can never catch a click or block the controls
            audioSource = canvasGo.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f; audioSource.playOnAwake = false; audioSource.priority = 64;

            ctx = new HudContext
            {
                Skin = skin, Root = (RectTransform)canvasGo.transform,
                TitleShadow = HudUi.Shadowed(skin.Title, new Color(0f, 0f, 0f, 0.75f), 0.5f, -1f),
                BodyShadow = HudUi.Shadowed(skin.Body, new Color(0f, 0f, 0f, 0.8f), 0.6f, -0.6f),
                SemiShadow = HudUi.Shadowed(skin.BodySemi, new Color(0f, 0f, 0f, 0.8f), 0.6f, -0.6f),
                Play = Play,
            };
            // texts that share a font share the material (one draw batch); the semibold one gets its own copy
            Top = new HudTopBar(); Top.Build(ctx);
            Alert = new HudEventAlert(); Alert.Build(ctx);
            Card = new HudReward(); Card.Build(ctx);
            Wheel = new HudWheel { Card = Card }; Wheel.Build(ctx);
            Abilities = new HudAbilities(); Abilities.Build(ctx);
            Vitals = new HudVitals(); Vitals.Build(ctx);
            Results = new HudResults(); Results.Build(ctx);
            Countdown = new HudCountdown(); Countdown.Build(ctx);
            var overlay = GetComponent<MatchOverlay>();
            Pause = new HudPause(); Pause.Build(ctx, service, () => { if (overlay != null) overlay.ToggleHelp(); });
            canvasGo.SetActive(false);
        }

        /// <summary>Back to the previous IMGUI HUD (performance comparison in the auto test).</summary>
        public void ForceOff() { shown = false; if (canvasGo != null) canvasGo.SetActive(false); enabled = false; }

        void Play(AudioClip clip, float volume)
        {
            if (clip == null || audioSource == null) return;
            audioSource.PlayOneShot(clip, volume * UiVolume * Towerfall.Audio.Sfx.EffectsVolume);   // 2026-12-13: Opciones > Efectos
            SoundCounts.TryGetValue(clip.name, out int n); SoundCounts[clip.name] = n + 1;
            if (clip.name != "hud_wheel_tick" && clip.name != "hud_cooldown_ready") Debug.Log($"[TFHUD] sonido {clip.name}");   // rare sounds only (duplicates check)
        }

        static bool InMatch => NetGameFlow.Instance != null && NetGameFlow.Instance.InGame && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        void Update()
        {
            bool show = InMatch && canvasGo != null;
            if (show != shown)
            {
                shown = show; canvasGo.SetActive(show);
                if (!show) { Wheel.Hide(); Card.Hide(); Alert.HideNow(); Results.Hide(); Cinematic.Reset(); cinematicStarted = false; Pause.SetOpen(false); Countdown.Hide(); Towerfall.Player.PrototypePlayerController.MovementFrozen = false; CombatHud(true); seenGrants = -1; }
            }
            if (!shown) return;
            float dt = Time.unscaledDeltaTime;
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys != null && (keys.escapeKey.wasPressedThisFrame || keys.f1Key.wasPressedThisFrame) && !Cinematic.Active) Pause.Toggle();
            Pause.Tick();
            var me = PlayerRegistry.Local;
            var director = NetMatchDirector.Instance; var match = NetMatchState.Instance; var rl = NetAbilityRoulette.Instance;
            bool over = match != null && match.IsOver;
            // 2026-12-14: start countdown (network time: the same on every machine); the local player waits for it
            Towerfall.Player.PrototypePlayerController.MovementFrozen = !over && director != null && director.InCountdown;
            var myId = me != null ? me.GetComponent<PlayerIdentity>() : null;
            Countdown.Tick(over ? null : director, myId != null ? myId.Team : (Towerfall.Gameplay.Team?)null, dt);

            // 2026-12-13: once the match is over the combat HUD goes away and the results screen takes the whole view
            CombatHud(!over);
            if (over)
            {
                // first the losing tower falls (about 5 s, skippable), then the results
                if (!cinematicStarted) { cinematicStarted = true; Cinematic.Begin(match.Result); }
                if (Cinematic.Active)
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current; var mouse = UnityEngine.InputSystem.Mouse.current;
                    bool skip = (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);
                    Cinematic.Tick(dt, skip);
                }
                else { Cinematic.Hold(dt); Results.Tick(match, director, MatchOverlay.SecondsToMenu, dt); }
            }
            else
            {
                if (Results.Visible) Results.Hide();
                if (cinematicStarted) { Cinematic.Reset(); cinematicStarted = false; }
            }
            if (!over) Top.Tick(me, director, match, service != null ? service.Code : "", NetMatchHud.Players());
            if (over) { Alert.HideNow(); Wheel.Hide(); Card.Hide(); return; }
            else
            {
                Alert.Tick(director, dt);
                Wheel.Tick(rl, dt);
                Card.Tick(dt);
                CratePickups(me, rl);
            }
            Abilities.Tick(over ? null : me, rl, Wheel.Visible, dt);
            Vitals.Tick(over ? null : me, dt);
        }

        void CombatHud(bool on)
        {
            foreach (var r in new[] { Top.Root, Abilities.Root, Vitals.Root })
                if (r != null && r.gameObject.activeSelf != on) r.gameObject.SetActive(on);
            // the aiming crosshair (its own canvas on the local player) is not needed over the results either
            var me = PlayerRegistry.Local;
            var cross = me != null ? me.GetComponentInChildren<Towerfall.Player.Visual.PlayerCrosshair>(true) : null;
            if (cross != null && cross.Canvas != null && cross.Canvas.enabled != on) cross.Canvas.enabled = on;
        }

        /// <summary>A power-up from a supply crate (not the roulette's own grant) gets a small card too.</summary>
        void CratePickups(PlayerIdentity me, NetAbilityRoulette rl)
        {
            var pw = me != null ? me.GetComponent<NetPowerups>() : null;
            if (pw == null || !pw.IsSpawned) return;
            if (seenGrants < 0) { seenGrants = pw.GrantCount.Value; return; }
            if (pw.GrantCount.Value == seenGrants) return;
            seenGrants = pw.GrantCount.Value;
            var p = (Powerup)pw.LastGranted.Value;
            bool fromRoulette = rl != null && rl.IsSpawned && rl.Round.Value > 0 && rl.Current == p && ctx.Now - rl.ActiveStart < 2.5 && ctx.Now >= rl.SpinStart.Value;
            if (!fromRoulette && !Wheel.Visible) Card.Show(p, false);
        }
    }
}
