using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Towerfall.Menu;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Towerfall.Tests.Menu
{
    /// <summary>
    /// The main menu in Play Mode: start-up scene, every button through real UI click events, Esc, options that
    /// apply and persist (under a test PlayerPrefs prefix, the player's own settings are never touched), key
    /// rebinding with a virtual keyboard, layout at several resolutions, and the game scene in the build.
    /// Any error in the console fails these tests (Unity Test Framework).
    /// </summary>
    public class MainMenuPlayTests
    {
        const string TestPrefix = "towerfall.tests.menu.";
        const string Log = "Logs/MainMenuTests.txt";
        MainMenuController menu;
        Keyboard kb;
        int qualityBefore;
        float volumeBefore;

        static void Report(string text) { Directory.CreateDirectory("Logs"); File.AppendAllText(Log, text + "\n"); TestContext.WriteLine(text); }

        IEnumerator LoadMenu()
        {
            SceneManager.LoadScene(0);   // build index 0 = the start-up scene
            yield return null; yield return null;
            menu = Object.FindAnyObjectByType<MainMenuController>();
            Assert.IsNotNull(menu, "MainMenuController in the start-up scene");
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSettings.KeyPrefix = TestPrefix;
            Towerfall.NetGame.MatchLobbyPanel.AutoHost = false;   // these tests never contact Unity services
            qualityBefore = QualitySettings.GetQualityLevel();
            volumeBefore = AudioListener.volume;
            MainMenuController.QuitOverride = null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSettings.ResetAll();                       // deletes only the test keys
            GameSettings.KeyPrefix = GameSettings.DefaultPrefix;
            QualitySettings.SetQualityLevel(qualityBefore, true);
            AudioListener.volume = volumeBefore;
            InputSystem.actions?.RemoveAllBindingOverrides();
            MainMenuController.QuitOverride = null;
            Towerfall.NetGame.MatchLobbyPanel.AutoHost = true;
            if (kb != null) { InputSystem.RemoveDevice(kb); kb = null; }
            yield return null;
        }

        static void Click(Selectable s)
        {
            Assert.IsTrue(s.isActiveAndEnabled && s.interactable, $"{s.name} visible and enabled");
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(s.gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        static string Label(Button b) => b.GetComponentInChildren<Text>(true).text;

        // ------------------------------------------------------------------ start-up and navigation

        [UnityTest]
        public IEnumerator StartUpScene_IsTheMainMenu_WithFourButtons()
        {
            yield return LoadMenu();
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MainMenuController.Panel.Main, menu.Current);
            Assert.IsTrue(menu.MainPanel.activeInHierarchy && menu.Title.activeInHierarchy);
            Assert.IsFalse(menu.PlayPanel.activeSelf || menu.OptionsPanelObject.activeSelf || menu.CreditsPanel.activeSelf);
            CollectionAssert.AreEqual(new[] { "JUGAR", "OPCIONES", "CRÉDITOS", "SALIR" }, new[] { menu.PlayButton, menu.OptionsButton, menu.CreditsButton, menu.QuitButton }.Select(Label).ToArray());
            Assert.AreSame(menu.PlayButton.gameObject, EventSystem.current.currentSelectedGameObject, "JUGAR selected first (keyboard / gamepad)");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Report($"Start-up: scene {SceneManager.GetActiveScene().name} (build index {SceneManager.GetActiveScene().buildIndex}), panel {menu.Current}");
        }

        // 2026-12-13: background music, menus only: Mountain, then Korg (whole, from its beginning), and again; OPCIONES >
        // Música sets its volume (saved)
        [UnityTest]
        public IEnumerator Music_MenuPlaylist_TracksWholeFromTheBeginning_MusicSliderSetsAndSavesItsVolume()
        {
            yield return LoadMenu();
            var music = Towerfall.Audio.MusicPlayer.Instance;
            Assert.IsNotNull(music, "one music player for the whole run");
            CollectionAssert.AreEqual(new[] { "Music/music_mountain", "Music/music_korg" }, Towerfall.Audio.MusicPlayer.MenuPlaylist);
            Assert.AreEqual("Music/music_mountain", music.CurrentTrack, "the playlist starts when the menu opens");
            Assert.IsNotNull(music.Current.clip, "track loaded from Resources");
            Assert.IsTrue(music.Current.isPlaying, "playing");
            Assert.Less(music.Current.time, 3f, "from its beginning");
            Assert.AreEqual(0f, music.Current.spatialBlend, "2D");
            Assert.IsNotNull(Resources.Load<AudioClip>(Towerfall.Audio.MusicPlayer.MenuPlaylist[1]), "Mountain present (next in the list)");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(Towerfall.Audio.MusicPlayer.BaseVolume, music.Current.volume, 0.02f, "at its volume from the first note");
            Click(menu.OptionsButton); yield return null;
            var options = Object.FindAnyObjectByType<OptionsPanel>();
            Assert.IsNotNull(options.Music, "Música slider in OPCIONES");
            options.Music.value = 0.3f; yield return null;
            Assert.AreEqual(0.3f, Towerfall.Audio.MusicPlayer.Volume, 1e-3f, "applied at once");
            Assert.AreEqual(0.3f, PlayerPrefs.GetFloat(TestPrefix + "music", -1f), 1e-3f, "saved");
            yield return new WaitForSecondsRealtime(1.6f);
            Assert.AreEqual(Towerfall.Audio.MusicPlayer.BaseVolume * 0.3f, music.Current.volume, 0.02f, "the music follows the slider");
            options.Music.value = 1f; yield return null;
            // the end of Mountain: Korg follows from its very beginning (its intro is not cut)
            float firstLength = music.Current.clip.length;
            music.Current.time = firstLength - 0.4f;
            float waited = 0f;
            while (music.CurrentTrack == "Music/music_mountain" && waited < 5f) { waited += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual("Music/music_korg", music.CurrentTrack, "Korg after Mountain");
            Assert.IsTrue(music.Current.isPlaying);
            Assert.Less(music.Current.time, 1f, "Korg from 0:00 (its intro)");
            Report($"Music: Mountain {firstLength:0.0} s, then {music.CurrentTrack} ({music.Current.clip.length:0.0} s) from {music.Current.time:0.00} s, volume {music.Current.volume:0.00}");
        }

        [UnityTest]
        public IEnumerator EveryButton_OpensItsPanel_AndBackButtonsReturn()
        {
            yield return LoadMenu();
            Click(menu.PlayButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Play, menu.Current);
            Assert.IsTrue(menu.PlayPanel.activeInHierarchy && !menu.MainPanel.activeSelf);
            Click(menu.CreateButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Host, menu.Current, "CREAR PARTIDA opens the host panel");
            Assert.IsTrue(menu.HostPanel.activeInHierarchy && !menu.Title.activeSelf);
            var lobby = Object.FindAnyObjectByType<Towerfall.NetGame.MatchLobbyPanel>();
            Click(lobby.HostBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Play, menu.Current, "CANCELAR returns to the play panel");
            Click(menu.JoinButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Join, menu.Current, "UNIRSE A PARTIDA opens the join panel");
            Assert.IsTrue(lobby.CodeInput.isActiveAndEnabled && lobby.ConnectButton.interactable);
            Click(lobby.ConnectButton); yield return null;
            StringAssert.Contains("codigo", lobby.JoinStatus.text.ToLowerInvariant(), "empty code: plain message, no connection attempt");
            Click(lobby.JoinBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Play, menu.Current);
            Click(menu.PlayBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Main, menu.Current);

            Click(menu.OptionsButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Options, menu.Current);
            Assert.IsTrue(menu.OptionsPanelObject.activeInHierarchy && !menu.Title.activeSelf, "large panel: title hidden");
            Click(menu.OptionsBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Main, menu.Current);
            Assert.IsTrue(menu.Title.activeSelf);

            Click(menu.CreditsButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Credits, menu.Current);
            Assert.IsTrue(menu.CreditsPanel.activeInHierarchy);
            Click(menu.CreditsBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Main, menu.Current);

            int quits = 0;
            MainMenuController.QuitOverride = () => quits++;
            Click(menu.QuitButton); yield return null;
            Assert.AreEqual(1, quits, "SALIR requests the application to quit (Application.Quit in a build)");
            Report("Navigation: JUGAR -> Jugar -> Crear (panel anfitrion) -> Cancelar -> Unirse (codigo vacio: aviso) -> Cancelar -> Volver; OPCIONES -> Volver; CRÉDITOS -> Volver; SALIR -> quit requested");
        }

        [UnityTest]
        public IEnumerator Escape_ReturnsToTheMainPanel()
        {
            yield return LoadMenu();
            kb = InputSystem.AddDevice<Keyboard>("Menu_TestKeyboard");
            foreach (var p in new[] { MainMenuController.Panel.Play, MainMenuController.Panel.Options, MainMenuController.Panel.Credits, MainMenuController.Panel.Host, MainMenuController.Panel.Join })
            {
                menu.Show(p); yield return null;
                kb.MakeCurrent();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Escape)); yield return null; yield return null;
                InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null;
                var expected = p == MainMenuController.Panel.Host || p == MainMenuController.Panel.Join ? MainMenuController.Panel.Play : MainMenuController.Panel.Main;
                Assert.AreEqual(expected, menu.Current, $"Esc from {p}");
            }
        }

        // ------------------------------------------------------------------ 2026-12-13: arcade feedback

        [UnityTest]
        public IEnumerator Buttons_Sound_Confirm_Back_Hover_PanelsAnimateIn_StillUsableAtOnce()
        {
            yield return LoadMenu();
            MenuSfx.Played.Clear();
            int Count(MenuSfx.Kind k) => MenuSfx.Played.TryGetValue(k, out int n) ? n : 0;
            yield return new WaitForSecondsRealtime(0.3f);
            // hover: the tick and the highlight
            var fx = menu.OptionsButton.GetComponent<MenuButtonFx>();
            fx.OnPointerEnter(new PointerEventData(EventSystem.current));
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.AreEqual(1, Count(MenuSfx.Kind.Hover), "hover tick");
            Assert.Greater(menu.OptionsButton.transform.localScale.x, 1.01f, "the hovered button grows");
            fx.OnPointerExit(new PointerEventData(EventSystem.current));
            // JUGAR: big start sound, the play panel animates in but its buttons work from the first frame
            Click(menu.PlayButton); yield return null;
            Assert.AreEqual(1, Count(MenuSfx.Kind.Play), "JUGAR sound");
            var pfx = menu.PlayPanel.GetComponent<MenuPanelFx>();
            Assert.IsTrue(pfx.Animating, "the panel enters with an animation");
            Assert.Less(menu.PlayPanel.GetComponent<CanvasGroup>().alpha, 1f);
            Click(menu.PlayBackButton); yield return null;
            Assert.AreEqual(MainMenuController.Panel.Main, menu.Current, "usable during the animation");
            Assert.AreEqual(1, Count(MenuSfx.Kind.Back), "VOLVER sounds as back");
            Click(menu.OptionsButton); yield return null;
            Assert.AreEqual(1, Count(MenuSfx.Kind.Confirm), "OPCIONES sounds as confirm");
            Assert.AreEqual(1, Count(MenuSfx.Kind.Panel), "the large panel's whoosh");
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsFalse(menu.OptionsPanelObject.GetComponent<MenuPanelFx>().Animating);
            Assert.AreEqual(1f, menu.OptionsPanelObject.GetComponent<CanvasGroup>().alpha, 1e-3f, "fully shown afterwards");
            Click(menu.OptionsBackButton); yield return null;
            Assert.AreEqual(2, Count(MenuSfx.Kind.Back));
            // 2026-12-13: the HOT STUDIOS intro plays once per run (about 2.6 s); the logo enters after it
            Assert.IsTrue(MenuIntro.Shown, "the studio intro was shown");
            float introWait = 0f;
            while (MenuIntro.Playing && introWait < 6f) { introWait += Time.unscaledDeltaTime; yield return null; }
            Assert.IsFalse(MenuIntro.Playing, "the intro ends by itself");
            yield return new WaitForSecondsRealtime(0.8f);
            // the logo has entered and the camera drifts
            var cam = Object.FindAnyObjectByType<MenuCameraDrift>().transform; var p0 = cam.position;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Greater(Vector3.Distance(p0, cam.position), 0.001f, "cinematic camera movement");
            Assert.AreEqual(1f, menu.Title.GetComponent<CanvasGroup>().alpha, 1e-3f, "logo shown");
            Report($"Arcade feedback: sounds {string.Join(", ", MenuSfx.Played.Select(kv => kv.Key + " " + kv.Value))}");
        }

        // ------------------------------------------------------------------ options

        [UnityTest]
        public IEnumerator Options_ApplyAtOnce_AndPersistAfterReload()
        {
            yield return LoadMenu();
            Click(menu.OptionsButton); yield return null;
            var options = Object.FindAnyObjectByType<OptionsPanel>();
            options.Volume.value = 0.3f;
            // Levels available on this platform (on PC the project enables only "PC"; "Mobile" excludes Standalone).
            int levels = QualitySettings.names.Length;
            int targetQuality = levels > 1 ? (QualitySettings.GetQualityLevel() == 0 ? 1 : 0) : 0;
            Assert.AreEqual(levels, options.Quality.options.Count, "the dropdown offers every quality level of the platform");
            options.Quality.value = targetQuality;
            options.Fullscreen.isOn = !options.Fullscreen.isOn;
            bool fullscreen = options.Fullscreen.isOn;
            options.Sensitivity.value = 2f;
            yield return null;
            if (levels == 1) { options.Quality.onValueChanged.Invoke(0); yield return null; }   // single level: selecting it still applies and saves
            Report($"Quality: {levels} level(s) on this platform [{string.Join(", ", QualitySettings.names)}]; selected {targetQuality}, applied {QualitySettings.GetQualityLevel()}, saved {PlayerPrefs.GetInt(TestPrefix + "graphics", -1)}");
            Assert.AreEqual(targetQuality, PlayerPrefs.GetInt(TestPrefix + "graphics", -1), "quality saved");
            Assert.AreEqual(0.3f, AudioListener.volume, 1e-4f, "volume applied");
            Assert.AreEqual(targetQuality, QualitySettings.GetQualityLevel(), "quality applied");
            Assert.AreEqual(2f, GameSettings.EffectiveMouseScale(), 1e-4f, "mouse sensitivity applied to Player/Look");
            Assert.AreEqual(0.3f, PlayerPrefs.GetFloat(TestPrefix + "volume"), 1e-4f, "saved");
            Assert.AreEqual(fullscreen ? 1 : 0, PlayerPrefs.GetInt(TestPrefix + "fullscreen"));
            int resolutions = options.Resolutions.Count;

            // "Restart": defaults back in memory, reload the menu, apply the saved settings as at start-up.
            AudioListener.volume = 1f;
            QualitySettings.SetQualityLevel(qualityBefore, true);
            InputSystem.actions.RemoveAllBindingOverrides();
            GameSettings.ApplySaved();
            yield return LoadMenu();
            Click(menu.OptionsButton); yield return null;
            options = Object.FindAnyObjectByType<OptionsPanel>();
            Report($"Options: volume {AudioListener.volume:0.00}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, fullscreen {fullscreen}, mouse x{GameSettings.EffectiveMouseScale():0.0}; {resolutions} resolutions offered; after reload: slider {options.Volume.value:0.00}, dropdown {options.Quality.value}, toggle {options.Fullscreen.isOn}, sensitivity {options.Sensitivity.value:0.0}");
            Assert.AreEqual(0.3f, AudioListener.volume, 1e-4f, "volume restored at start-up");
            Assert.AreEqual(targetQuality, QualitySettings.GetQualityLevel(), "quality restored");
            Assert.AreEqual(2f, GameSettings.EffectiveMouseScale(), 1e-4f, "sensitivity restored");
            Assert.AreEqual(0.3f, options.Volume.value, 1e-4f, "the panel shows the saved values");
            Assert.AreEqual(targetQuality, options.Quality.value);
            Assert.AreEqual(fullscreen, options.Fullscreen.isOn);
            Assert.AreEqual(2f, options.Sensitivity.value, 1e-4f);
            Assert.Greater(resolutions, 0);
            Click(options.ResetButton); yield return null;
            Assert.AreEqual(1f, AudioListener.volume, 1e-4f, "reset all");
            Assert.IsFalse(PlayerPrefs.HasKey(TestPrefix + "volume"));
        }

        [UnityTest]
        public IEnumerator Controls_RebindJump_WithAKey_IsSavedAndRestored_ResetBack()
        {
            yield return LoadMenu();
            kb = InputSystem.AddDevice<Keyboard>("Menu_TestKeyboard");
            Click(menu.OptionsButton); yield return null;
            var controls = Object.FindAnyObjectByType<ControlsPanel>();
            var row = controls.Rows.First(r => r.action == "Player/Jump");
            var jump = ControlsPanel.Find("Player/Jump");
            int index = ControlsPanel.BindingIndex(jump, row.part, row.defaultPath);
            Assert.AreEqual("<Keyboard>/space", jump.bindings[index].effectivePath);
            Click(row.button); yield return null;
            Assert.IsTrue(controls.IsRebinding);
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.J)); yield return null;
            float t0 = Time.realtimeSinceStartup;
            while (controls.IsRebinding && Time.realtimeSinceStartup - t0 < 2f) yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null;
            Assert.IsFalse(controls.IsRebinding);
            Assert.AreEqual("<Keyboard>/j", jump.bindings[index].effectivePath, "Jump now on J");
            Assert.AreEqual("J", row.keyLabel.text);
            string saved = PlayerPrefs.GetString(TestPrefix + "bindings");
            StringAssert.Contains("<Keyboard>/j", saved, "saved");
            jump.RemoveAllBindingOverrides();
            GameSettings.ApplySaved();
            Assert.AreEqual("<Keyboard>/j", jump.bindings[index].effectivePath, "restored from the saved settings");
            Click(controls.ResetButton); yield return null;
            Assert.AreEqual("<Keyboard>/space", jump.bindings[index].effectivePath, "reset to the default key");
            Report($"Controls: Jump rebound to {row.keyLabel.text}... then reset; saved JSON length {saved.Length}");
        }

        // ------------------------------------------------------------------ resolutions

        [UnityTest]
        public IEnumerator Layout_FitsEveryResolution_NoOverlaps()
        {
            yield return LoadMenu();
            var canvas = menu.GetComponent<Canvas>();
            var cam = Camera.main;
            var sizes = new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(1024, 768), new Vector2Int(2560, 1080), new Vector2Int(3840, 2160), new Vector2Int(1366, 768) };
            string report = "";
            try
            {
                foreach (var size in sizes)
                {
                    var rt = new RenderTexture(size.x, size.y, 24);
                    cam.targetTexture = rt;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 0.5f;
                    var screen = new Rect(0, 0, size.x, size.y);
                    foreach (var panel in new[] { MainMenuController.Panel.Main, MainMenuController.Panel.Play, MainMenuController.Panel.Options, MainMenuController.Panel.Credits, MainMenuController.Panel.Host, MainMenuController.Panel.Join })
                    {
                        menu.Show(panel);
                        yield return null;
                        Canvas.ForceUpdateCanvases();
                        Rect R(RectTransform t)
                        {
                            var c = new Vector3[4]; t.GetWorldCorners(c);
                            var a = RectTransformUtility.WorldToScreenPoint(cam, c[0]); var b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
                            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
                        }
                        bool Inside(Rect r) => r.xMin >= -1f && r.yMin >= -1f && r.xMax <= screen.xMax + 1f && r.yMax <= screen.yMax + 1f;
                        var buttons = canvas.GetComponentsInChildren<Button>(false).Select(b => (RectTransform)b.transform).ToList();
                        foreach (var b in buttons) Assert.IsTrue(Inside(R(b)), $"{size} {panel}: {b.parent.name}/{b.name} {R(b)} off screen");
                        for (int i = 0; i < buttons.Count; i++)
                            for (int j = i + 1; j < buttons.Count; j++)
                                Assert.IsFalse(R(buttons[i]).Overlaps(R(buttons[j])), $"{size} {panel}: {buttons[i].parent.name} overlaps {buttons[j].parent.name}");
                        if (menu.Title.activeSelf)
                        {
                            var logo = R((RectTransform)menu.Title.transform.Find("Logo_TOWERFALL"));
                            Assert.IsTrue(Inside(logo), $"{size} title inside the screen");
                            foreach (var b in buttons) Assert.IsFalse(logo.Overlaps(R(b)), $"{size} {panel}: the title is covered by {b.parent.name}");
                        }
                        foreach (var p in new[] { menu.OptionsPanelObject, menu.CreditsPanel, menu.HostPanel, menu.JoinPanel }.Where(p => p.activeSelf))
                            Assert.IsTrue(Inside(R((RectTransform)p.transform)), $"{size} {panel}: panel inside the screen");
                    }
                    report += $"{size.x}x{size.y} ok; ";
                    cam.targetTexture = null; rt.Release(); Object.Destroy(rt);
                }
            }
            finally { cam.targetTexture = null; canvas.renderMode = RenderMode.ScreenSpaceOverlay; menu.Show(MainMenuController.Panel.Main); }
            Report("Layout: " + report);
        }

        // ------------------------------------------------------------------ game scene

        [UnityTest]
        public IEnumerator GameScene_IsInTheBuild_AndLoadsAfterTheMenu()
        {
            yield return LoadMenu();
            SceneManager.LoadScene(1);
            yield return null; yield return null;
            Assert.AreEqual("TwinTowers_Definitivo", SceneManager.GetActiveScene().name, "build index 1");
            Assert.IsNotNull(Object.FindAnyObjectByType<Towerfall.Player.PrototypePlayerController>());
            Report("Game scene: build index 1 = TwinTowers_Definitivo loads with its player");
        }
    }
}
