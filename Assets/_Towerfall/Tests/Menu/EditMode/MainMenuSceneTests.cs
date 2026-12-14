using System.Linq;
using NUnit.Framework;
using Towerfall.Menu;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Towerfall.Tests.Menu
{
    /// <summary>MainMenu.unity and the start-up configuration (read only).</summary>
    public class MainMenuSceneTests
    {
        const string MenuPath = "Assets/_Towerfall/Scenes/MainMenu.unity";
        const string GamePath = "Assets/_Towerfall/Scenes/TwinTowers_Definitivo.unity";
        Scene scene;
        bool opened;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.GetSceneByPath(MenuPath);
            opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(MenuPath, OpenSceneMode.Additive);
        }

        [TearDown]
        public void TearDown()
        {
            if (opened && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        T One<T>() where T : Component
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
            Assert.AreEqual(1, all.Length, typeof(T).Name);
            return all[0];
        }

        [Test]
        public void BuildSettings_StartWithTheMainMenu_ThenTheGameScene_EarlierEntriesKept()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.AreEqual(MenuPath, scenes[0].path, "the game opens the main menu first");
            Assert.IsTrue(scenes[0].enabled);
            Assert.IsTrue(scenes.Any(s => s.path == GamePath && s.enabled), "TwinTowers_Definitivo in the build");
            Assert.IsTrue(scenes.Any(s => s.path == "Assets/Scenes/SampleScene.unity"), "the earlier entry is kept");
            Assert.IsTrue(scenes.All(s => System.IO.File.Exists(s.path)), "every entry exists");
        }

        [Test]
        public void Ui_ScalesWithTheScreen_InputSystemModule_ControllerFullyWired()
        {
            var scaler = One<CanvasScaler>();
            Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            Assert.AreEqual(new Vector2(1920f, 1080f), scaler.referenceResolution);
            Assert.AreEqual(0.5f, scaler.matchWidthOrHeight);
            One<EventSystem>();
            One<InputSystemUIInputModule>();
            var controller = One<MainMenuController>();
            var so = new SerializedObject(controller);
            var it = so.GetIterator();
            int refs = 0;
            for (bool enter = true; it.NextVisible(enter); enter = false)
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.name != "m_Script") { refs++; Assert.IsNotNull(it.objectReferenceValue, it.name); }
            Assert.AreEqual(25, refs, "title, 8 panels (waiting room and LAN included), 14 buttons, status text, controls panel: all assigned (2026-12-13: + RED LOCAL)");
        }

        [Test]
        public void MainPanel_HasTheFourButtonsOfTheReference_InOrder()
        {
            var main = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Panel_Main");
            var labels = main.GetComponentsInChildren<Button>(true).Select(b => b.GetComponentInChildren<Text>(true).text).ToArray();
            CollectionAssert.AreEqual(new[] { "JUGAR", "OPCIONES", "CRÉDITOS", "SALIR" }, labels);
        }

        // 2026-12-13: arcade redesign
        [Test]
        public void ArcadeRedesign_Fonts_Sounds_Animations_StudioMark_Particles()
        {
            var texts = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Text>(true)).ToArray();
            Assert.Greater(texts.Length, 40);
            var fonts = texts.Select(t => t.font != null ? t.font.name : "null").Distinct().OrderBy(n => n).ToArray();
            CollectionAssert.IsSubsetOf(fonts, new[] { "Rajdhani-Bold", "Rajdhani-SemiBold", "RussoOne-Regular" }, "only the HUD fonts (no default Unity font): " + string.Join(",", fonts));
            var sounds = Resources.Load<MenuSounds>("MenuSounds");
            Assert.IsNotNull(sounds, "Resources/MenuSounds");
            foreach (var c in new[] { sounds.Hover, sounds.Confirm, sounds.Back, sounds.Panel, sounds.Play, sounds.Victory, sounds.Defeat, sounds.Mvp, sounds.Row })
                Assert.IsNotNull(c, "every interface sound assigned");
            var controller = One<MainMenuController>();
            foreach (var panel in new[] { controller.MainPanel, controller.PlayPanel, controller.OptionsPanelObject, controller.CreditsPanel, controller.HostPanel, controller.JoinPanel, controller.LobbyPanel })
                Assert.IsNotNull(panel.GetComponent<MenuPanelFx>(), panel.name + " animates in");
            foreach (var b in new[] { controller.PlayButton, controller.OptionsButton, controller.CreditsButton, controller.QuitButton, controller.CreateButton, controller.JoinButton,
                                      controller.PlayBackButton, controller.OptionsBackButton, controller.CreditsBackButton })
                Assert.IsNotNull(b.GetComponent<MenuButtonFx>(), b.transform.parent.name + " has hover / press feedback and sounds");
            Assert.AreEqual(MenuButtonFx.Kind.Back, controller.CreditsBackButton.GetComponent<MenuButtonFx>().SoundKind, "back buttons sound as back");
            Assert.AreEqual(MenuButtonFx.Kind.Play, controller.PlayButton.GetComponent<MenuButtonFx>().SoundKind, "JUGAR stands out");
            Assert.IsNotNull(controller.Title.GetComponent<MenuLogoFx>(), "animated logo");
            Assert.IsTrue(texts.Any(t => t.text == "HOT STUDIOS" && !t.transform.IsChildOf(controller.CreditsPanel.transform)), "discreet studio mark on the main screen");
            Assert.IsTrue(controller.CreditsPanel.GetComponentsInChildren<Text>(true).Any(t => t.text == "HOT STUDIOS"), "studio in the credits");
            var ps = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ParticleSystem>(true)).ToArray();
            Assert.AreEqual(1, ps.Length, "one light ambient particle system");
            Assert.LessOrEqual(ps[0].main.maxParticles, 200, "cheap on integrated graphics");
            Assert.IsNotNull(ps[0].GetComponent<ParticleSystemRenderer>().sharedMaterial);
            Assert.IsNotNull(scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MenuCameraDrift>(true)).FirstOrDefault(), "cinematic camera");
        }

        [Test]
        public void Credits_HotStudios_NoPlaceholders_ThirdPartyCredited()
        {
            // 2026-12-13 (final mission): developed by HOT STUDIOS, roles to the studio, no invented names, external resources credited
            var credits = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Panel_Creditos");
            var texts = credits.GetComponentsInChildren<Text>(true).Select(t => t.text).ToArray();
            string all = string.Join(" | ", texts);
            Assert.IsFalse(all.Contains("Pendiente"), "no placeholder left");
            Assert.IsTrue(texts.Contains("DESARROLLADO POR") && texts.Contains("HOT STUDIOS"));
            foreach (var mustCredit in new[] { "Tripo AI", "Mixamo", "SIL Open Font License", "Russo One", "Rajdhani", "Unity" })
                StringAssert.Contains(mustCredit, all, "third-party resource credited: " + mustCredit);
        }

        [Test]
        public void Backdrop_IsRenderOnly_NoGameplayOrDestructionObjects()
        {
            var roots = scene.GetRootGameObjects();
            Assert.IsFalse(roots.Any(g => g.name == "Towerfall_Map"), "not a structure the destruction system would scan");
            Assert.AreEqual(0, roots.SelectMany(g => g.GetComponentsInChildren<Collider>(true)).Count(), "no colliders");
            Assert.AreEqual(0, roots.SelectMany(g => g.GetComponentsInChildren<Rigidbody>(true)).Count(), "no bodies");
            Assert.AreEqual(0, roots.SelectMany(g => g.GetComponentsInChildren<Towerfall.Player.PrototypePlayerController>(true)).Count(), "no player");
            var backdrop = roots.First(g => g.name == "Menu_Backdrop");
            Assert.Greater(backdrop.GetComponentsInChildren<MeshRenderer>(true).Count(r => r.GetComponent<MeshFilter>().sharedMesh != null), 20);
            Assert.IsNotNull(backdrop.GetComponentInChildren<Animator>(true), "the knight is animated (Idle)");
            Assert.IsFalse(backdrop.GetComponentInChildren<Animator>(true).applyRootMotion);
        }
    }
}
