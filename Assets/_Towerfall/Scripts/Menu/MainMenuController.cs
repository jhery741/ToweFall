using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// Navigation of the main menu: four panels (main, play, options, credits), one visible at a time. The
    /// title stays on screen. Esc / Back returns to the main panel. Only navigation lives here: the option
    /// values are handled by <see cref="OptionsPanel"/> and <see cref="GameSettings"/>.
    ///
    /// JUGAR opens the play panel; Crear / Unirse open the host and join panels (their network logic is in
    /// Towerfall.NetGame.MatchLobbyPanel; without those panels they only show a notice),
    /// SALIR calls Application.Quit (in the Editor it stops Play Mode instead).
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        public enum Panel { Main, Play, Options, Credits, Host, Join, Lobby, Lan }   // Lan: 2026-12-13

        [Header("Panels")]
        [SerializeField] GameObject title;          // shown with the main and play panels (large panels hide it)
        [SerializeField] GameObject mainPanel;
        [SerializeField] GameObject playPanel;
        [SerializeField] GameObject optionsPanel;
        [SerializeField] GameObject creditsPanel;
        [Header("Main")]
        [SerializeField] Button playButton;
        [SerializeField] Button optionsButton;
        [SerializeField] Button creditsButton;
        [SerializeField] Button quitButton;
        [Header("Play")]
        [SerializeField] Button createButton;
        [SerializeField] Button joinButton;
        [SerializeField] Button playBackButton;
        [SerializeField] Text playStatus;
        [Header("Online (optional)")]
        [SerializeField] GameObject hostPanel;
        [SerializeField] GameObject joinPanel;
        [SerializeField] Button hostBackButton;     // leaves the session (MatchLobbyPanel) and returns to the play panel
        [SerializeField] Button joinBackButton;
        [SerializeField] GameObject lobbyPanel;     // waiting room (after creating or joining)
        [SerializeField] Button lobbyBackButton;    // leaves the session
        [Header("LAN (2026-12-13, optional)")]
        [SerializeField] GameObject lanPanel;       // find / create / join matches on the local network
        [SerializeField] Button lanButton;          // the RED LOCAL card of the play panel
        [SerializeField] Button lanBackButton;
        [Header("Options / credits")]
        [SerializeField] Button optionsBackButton;
        [SerializeField] Button creditsBackButton;
        [SerializeField] ControlsPanel controls;

        public const string CreateNotice = "CREAR PARTIDA: se conectará con Relay en la próxima etapa.";
        public const string JoinNotice = "UNIRSE A PARTIDA: se conectará con Relay en la próxima etapa.";

        /// <summary>Replaces the real quit (tests).</summary>
        public static Action QuitOverride;

        public Panel Current { get; private set; }
        public event Action<Panel> Changed;
        public int QuitRequests { get; private set; }

        public Button PlayButton => playButton;
        public Button OptionsButton => optionsButton;
        public Button CreditsButton => creditsButton;
        public Button QuitButton => quitButton;
        public Button CreateButton => createButton;
        public Button JoinButton => joinButton;
        public Button PlayBackButton => playBackButton;
        public Button OptionsBackButton => optionsBackButton;
        public Button CreditsBackButton => creditsBackButton;
        public Text PlayStatus => playStatus;
        public GameObject Title => title;
        public GameObject MainPanel => mainPanel;
        public GameObject PlayPanel => playPanel;
        public GameObject OptionsPanelObject => optionsPanel;
        public GameObject CreditsPanel => creditsPanel;
        public GameObject HostPanel => hostPanel;
        public GameObject JoinPanel => joinPanel;
        public GameObject LobbyPanel => lobbyPanel;
        public GameObject LanPanel => lanPanel;
        public Button LanButton => lanButton;
        public Button LanBackButton => lanBackButton;
        /// <summary>Shows a message on the play panel (e.g. why the last online session ended).</summary>
        public void ShowPlayMessage(string message) { Show(Panel.Play); playStatus.text = message; }

        void Awake()
        {
            playButton.onClick.AddListener(() => Show(Panel.Play));
            optionsButton.onClick.AddListener(() => Show(Panel.Options));
            creditsButton.onClick.AddListener(() => Show(Panel.Credits));
            quitButton.onClick.AddListener(Quit);
            createButton.onClick.AddListener(() => { if (hostPanel != null) Show(Panel.Host); else playStatus.text = CreateNotice; });
            joinButton.onClick.AddListener(() => { if (joinPanel != null) Show(Panel.Join); else playStatus.text = JoinNotice; });
            playBackButton.onClick.AddListener(() => Show(Panel.Main));
            if (lanButton != null) lanButton.onClick.AddListener(() => { if (lanPanel != null) Show(Panel.Lan); });
            optionsBackButton.onClick.AddListener(() => Show(Panel.Main));
            creditsBackButton.onClick.AddListener(() => Show(Panel.Main));
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Show(Panel.Main);
        }

        public void Show(Panel panel)
        {
            Current = panel;
            if (title != null) title.SetActive(panel == Panel.Main || panel == Panel.Play);   // large panels hide it
            mainPanel.SetActive(panel == Panel.Main);
            playPanel.SetActive(panel == Panel.Play);
            optionsPanel.SetActive(panel == Panel.Options);
            creditsPanel.SetActive(panel == Panel.Credits);
            if (hostPanel != null) hostPanel.SetActive(panel == Panel.Host);
            if (joinPanel != null) joinPanel.SetActive(panel == Panel.Join);
            if (lobbyPanel != null) lobbyPanel.SetActive(panel == Panel.Lobby);
            if (lanPanel != null) lanPanel.SetActive(panel == Panel.Lan);
            if (panel == Panel.Play) playStatus.text = "";
            var first = panel switch
            {
                Panel.Main => playButton,
                Panel.Play => createButton,
                Panel.Options => optionsBackButton,
                Panel.Host => hostBackButton,
                Panel.Join => joinBackButton,
                Panel.Lobby => lobbyBackButton,
                Panel.Lan => lanBackButton,
                _ => creditsBackButton,
            };
            if (EventSystem.current != null && first != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
            Changed?.Invoke(panel);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (controls != null && controls.IsRebinding) return;   // Esc cancels the key being rebound
            if (Current == Panel.Main) return;
            // 2026-12-13: the back sound (the buttons' own clicks play theirs; Esc on a panel without a back button too)
            if (Current != Panel.Host && Current != Panel.Join && Current != Panel.Lobby && Current != Panel.Lan) MenuSfx.Play(MenuSfx.Kind.Back);
            if (Current == Panel.Host && hostBackButton != null) hostBackButton.onClick.Invoke();        // leaves the session first
            else if (Current == Panel.Join && joinBackButton != null) joinBackButton.onClick.Invoke();
            else if (Current == Panel.Lobby && lobbyBackButton != null) lobbyBackButton.onClick.Invoke();
            else if (Current == Panel.Lan && lanBackButton != null) lanBackButton.onClick.Invoke();
            else if (Current != Panel.Main) Show(Panel.Main);
        }

        public void Quit()
        {
            QuitRequests++;
            if (QuitOverride != null) { QuitOverride(); return; }
#if UNITY_EDITOR
            Debug.Log("[Towerfall] SALIR: en una build se llama a Application.Quit(); en el Editor se detiene el modo Play.");
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
