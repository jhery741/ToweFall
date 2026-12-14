using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// OPCIONES: binds the panel controls to <see cref="GameSettings"/>. Each change is applied and saved at
    /// once (no separate "apply" step). Opening the panel reads the current values again.
    /// </summary>
    public sealed class OptionsPanel : MonoBehaviour
    {
        [SerializeField] Slider volume;
        [SerializeField] Text volumeValue;
        [SerializeField] Dropdown quality;
        [SerializeField] Dropdown resolution;
        [SerializeField] Toggle fullscreen;
        [SerializeField] Slider sensitivity;
        [SerializeField] Text sensitivityValue;
        [SerializeField] Button resetButton;
        [SerializeField] Slider effects;          // 2026-12-13
        [SerializeField] Text effectsValue;
        [SerializeField] Slider voices;
        [SerializeField] Slider music;            // 2026-12-13
        [SerializeField] Text musicValue;
        [SerializeField] Text voicesValue;

        readonly List<Vector2Int> resolutions = new();
        bool refreshing;

        public Slider Volume => volume;
        public Dropdown Quality => quality;
        public Dropdown Resolution => resolution;
        public Toggle Fullscreen => fullscreen;
        public Slider Sensitivity => sensitivity;
        public Button ResetButton => resetButton;
        public Slider Effects => effects;
        public Slider Voices => voices;
        public Slider Music => music;
        public IReadOnlyList<Vector2Int> Resolutions => resolutions;

        void Awake()
        {
            volume.minValue = 0f; volume.maxValue = 1f;
            sensitivity.minValue = GameSettings.MinSensitivity; sensitivity.maxValue = GameSettings.MaxSensitivity;
            volume.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetVolume(v); Labels(); });
            if (effects != null) { effects.minValue = 0f; effects.maxValue = 1f; effects.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetEffectsVolume(v); Labels(); }); }
            if (music != null) { music.minValue = 0f; music.maxValue = 1f; music.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetMusicVolume(v); Labels(); }); }
            if (voices != null) { voices.minValue = 0f; voices.maxValue = 1f; voices.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetVoiceVolume(v); Labels(); }); }
            quality.onValueChanged.AddListener(i => { if (!refreshing) GameSettings.SetQuality(i); });
            resolution.onValueChanged.AddListener(i => { if (!refreshing && i >= 0 && i < resolutions.Count) GameSettings.SetResolution(resolutions[i].x, resolutions[i].y); });
            fullscreen.onValueChanged.AddListener(on => { if (!refreshing) GameSettings.SetFullscreen(on); });
            sensitivity.onValueChanged.AddListener(v => { if (!refreshing) GameSettings.SetMouseSensitivity(v); Labels(); });
            resetButton.onClick.AddListener(() => { GameSettings.ResetAll(); Refresh(); });
        }

        void OnEnable() => Refresh();

        /// <summary>Reads every value from the settings into the controls (without saving anything).</summary>
        public void Refresh()
        {
            refreshing = true;
            try
            {
                volume.SetValueWithoutNotify(GameSettings.Volume);
                if (effects != null) effects.SetValueWithoutNotify(GameSettings.EffectsVolume);
                if (voices != null) voices.SetValueWithoutNotify(GameSettings.VoiceVolume);
                if (music != null) music.SetValueWithoutNotify(GameSettings.MusicVolume);
                quality.ClearOptions();
                quality.AddOptions(QualitySettings.names.ToList());   // 2026-12-13: Baja / Media / Alta
                quality.SetValueWithoutNotify(GameSettings.Quality);
                resolutions.Clear();
                foreach (var r in Screen.resolutions) { var v = new Vector2Int(r.width, r.height); if (!resolutions.Contains(v)) resolutions.Add(v); }
                var current = GameSettings.Resolution;
                if (!resolutions.Contains(current)) resolutions.Add(current);
                resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
                resolution.ClearOptions();
                resolution.AddOptions(resolutions.Select(r => $"{r.x} x {r.y}").ToList());
                resolution.SetValueWithoutNotify(resolutions.IndexOf(current));
                fullscreen.SetIsOnWithoutNotify(GameSettings.Fullscreen);
                sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
                quality.RefreshShownValue();
                resolution.RefreshShownValue();
            }
            finally { refreshing = false; }
            Labels();
        }

        void Labels()
        {
            if (volumeValue != null) volumeValue.text = $"{Mathf.RoundToInt(volume.value * 100f)} %";
            if (effectsValue != null && effects != null) effectsValue.text = $"{Mathf.RoundToInt(effects.value * 100f)} %";
            if (musicValue != null && music != null) musicValue.text = $"{Mathf.RoundToInt(music.value * 100f)} %";
            if (voicesValue != null && voices != null) voicesValue.text = $"{Mathf.RoundToInt(voices.value * 100f)} %";
            if (sensitivityValue != null) sensitivityValue.text = $"x{sensitivity.value:0.0}";
        }
    }
}
