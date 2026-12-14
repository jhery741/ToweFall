using UnityEngine;
using UnityEngine.InputSystem;

namespace Towerfall.Menu
{
    /// <summary>
    /// Player settings of Towerfall: volume, graphics quality, resolution, full screen, mouse sensitivity and
    /// key bindings. Every change is applied at once and saved in PlayerPrefs; at start-up (before the first
    /// scene loads) the saved values are applied again, so they hold in every scene and after a restart.
    /// Only values the player has actually saved are applied: a first run keeps the project defaults.
    ///
    /// Controls act on the project-wide actions (InputSystem.actions) that the player controller and the
    /// bazooka already read: binding overrides and a mouse-delta scale processor; no gameplay script changes.
    /// </summary>
    public static class GameSettings
    {
        public const string DefaultPrefix = "towerfall.settings.";
        /// <summary>PlayerPrefs key prefix (tests use their own so the player's settings are never touched).</summary>
        public static string KeyPrefix = DefaultPrefix;
        public const float MinSensitivity = 0.2f, MaxSensitivity = 3f;
        public const string LookAction = "Player/Look";
        const string MousePath = "<Pointer>/delta";

        static string K(string name) => KeyPrefix + name;
        static bool Has(string name) => PlayerPrefs.HasKey(K(name));

        // ---------------------------------------------------------------- values

        public static float Volume => PlayerPrefs.GetFloat(K("volume"), 1f);
        /// <summary>2026-12-13: effects (world, interface) and character voices, on top of the general volume.</summary>
        public static float EffectsVolume => PlayerPrefs.GetFloat(K("effects"), 1f);
        public static float VoiceVolume => PlayerPrefs.GetFloat(K("voices"), 1f);
        /// <summary>2026-12-13: background music (menu and match tracks).</summary>
        public static float MusicVolume => PlayerPrefs.GetFloat(K("music"), 1f);

        public static void SetMusicVolume(float value)
        {
            value = Mathf.Clamp01(value);
            Towerfall.Audio.MusicPlayer.Volume = value;
            PlayerPrefs.SetFloat(K("music"), value);
            PlayerPrefs.Save();
        }

        public static void SetEffectsVolume(float value)
        {
            value = Mathf.Clamp01(value);
            Towerfall.Audio.Sfx.EffectsVolume = value;
            PlayerPrefs.SetFloat(K("effects"), value);
            PlayerPrefs.Save();
        }

        public static void SetVoiceVolume(float value)
        {
            value = Mathf.Clamp01(value);
            Towerfall.Audio.Sfx.VoiceVolume = value;
            PlayerPrefs.SetFloat(K("voices"), value);
            PlayerPrefs.Save();
        }
        public static int Quality => Mathf.Clamp(PlayerPrefs.GetInt(K("graphics"), QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
        public static bool Fullscreen => PlayerPrefs.GetInt(K("fullscreen"), Screen.fullScreenMode == FullScreenMode.Windowed ? 0 : 1) == 1;
        public static Vector2Int Resolution => new(PlayerPrefs.GetInt(K("width"), Screen.width), PlayerPrefs.GetInt(K("height"), Screen.height));
        public static float MouseSensitivity => Mathf.Clamp(PlayerPrefs.GetFloat(K("sensitivity"), 1f), MinSensitivity, MaxSensitivity);

        public static void SetVolume(float value)
        {
            value = Mathf.Clamp01(value);
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(K("volume"), value);
            PlayerPrefs.Save();
        }

        public static void SetQuality(int level)
        {
            level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(level, true);
            PlayerPrefs.SetInt(K("graphics"), level);
            PlayerPrefs.Save();
        }

        public static void SetFullscreen(bool on)
        {
            Screen.fullScreenMode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            PlayerPrefs.SetInt(K("fullscreen"), on ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetResolution(int width, int height)
        {
            Screen.SetResolution(width, height, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            PlayerPrefs.SetInt(K("width"), width);
            PlayerPrefs.SetInt(K("height"), height);
            PlayerPrefs.Save();
        }

        public static void SetMouseSensitivity(float value)
        {
            value = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
            PlayerPrefs.SetFloat(K("sensitivity"), value);
            PlayerPrefs.Save();
            ApplySensitivity(value);
        }

        /// <summary>Saves the current key binding overrides of the project-wide actions.</summary>
        public static void SaveBindings()
        {
            if (InputSystem.actions == null) return;
            PlayerPrefs.SetString(K("bindings"), InputSystem.actions.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }

        /// <summary>Restores the default keys (the mouse sensitivity is kept).</summary>
        public static void ResetBindings()
        {
            if (InputSystem.actions == null) return;
            InputSystem.actions.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(K("bindings"));
            PlayerPrefs.Save();
            ApplySensitivity(MouseSensitivity);
        }

        /// <summary>Back to the project defaults: removes every saved setting and override.</summary>
        public static void ResetAll()
        {
            foreach (var n in new[] { "volume", "music", "effects", "voices", "graphics", "fullscreen", "width", "height", "sensitivity", "bindings" }) PlayerPrefs.DeleteKey(K(n));
            PlayerPrefs.Save();
            AudioListener.volume = 1f;
            Towerfall.Audio.Sfx.EffectsVolume = 1f; Towerfall.Audio.Sfx.VoiceVolume = 1f; Towerfall.Audio.MusicPlayer.Volume = 1f;
            InputSystem.actions?.RemoveAllBindingOverrides();
        }

        // ---------------------------------------------------------------- start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyOnStart()
        {
            KeyPrefix = DefaultPrefix;
            ApplySaved();
        }

        /// <summary>Applies every saved value (and only those).</summary>
        public static void ApplySaved()
        {
            if (Has("volume")) AudioListener.volume = Volume;
            Towerfall.Audio.Sfx.EffectsVolume = EffectsVolume; Towerfall.Audio.Sfx.VoiceVolume = VoiceVolume; Towerfall.Audio.MusicPlayer.Volume = MusicVolume;
            if (Has("graphics") && QualitySettings.GetQualityLevel() != Quality) QualitySettings.SetQualityLevel(Quality, true);
            if (Has("width") && Has("height"))
            {
                var r = Resolution;
                Screen.SetResolution(r.x, r.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            }
            else if (Has("fullscreen")) Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (InputSystem.actions != null)
            {
                if (Has("bindings")) InputSystem.actions.LoadBindingOverridesFromJson(PlayerPrefs.GetString(K("bindings")));
                if (Has("sensitivity")) ApplySensitivity(MouseSensitivity);
            }
        }

        /// <summary>
        /// Mouse look speed: a scaleVector2 processor on the mouse/pointer binding of Player/Look, on top of the
        /// controller's own look sensitivity (1 = unchanged).
        /// </summary>
        static void ApplySensitivity(float value)
        {
            var look = InputSystem.actions?.FindAction(LookAction, false);
            if (look == null) return;
            for (int i = 0; i < look.bindings.Count; i++)
            {
                if (look.bindings[i].path != MousePath) continue;
                string baseProcessors = look.bindings[i].processors;
                string scale = $"scaleVector2(x={value.ToString(System.Globalization.CultureInfo.InvariantCulture)},y={value.ToString(System.Globalization.CultureInfo.InvariantCulture)})";
                look.ApplyBindingOverride(i, new InputBinding
                {
                    overridePath = look.bindings[i].overridePath,
                    overrideProcessors = string.IsNullOrEmpty(baseProcessors) ? scale : baseProcessors + "," + scale,
                });
            }
        }

        /// <summary>Current effective mouse scale on Player/Look (1 when no override): for tests and the UI.</summary>
        public static float EffectiveMouseScale()
        {
            var look = InputSystem.actions?.FindAction(LookAction, false);
            if (look == null) return 1f;
            foreach (var b in look.bindings)
            {
                if (b.path != MousePath || string.IsNullOrEmpty(b.overrideProcessors)) continue;
                int i = b.overrideProcessors.IndexOf("x=", System.StringComparison.Ordinal);
                if (i < 0) continue;
                int j = b.overrideProcessors.IndexOf(',', i);
                if (float.TryParse(b.overrideProcessors.Substring(i + 2, (j < 0 ? b.overrideProcessors.Length : j) - i - 2),
                                   System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) return v;
            }
            return 1f;
        }
    }
}
