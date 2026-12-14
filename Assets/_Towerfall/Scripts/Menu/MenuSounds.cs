using UnityEngine;

namespace Towerfall.Menu
{
    /// <summary>
    /// Interface sounds of the menus and the results screen (2026-12-13, original synthesised clips in Audio/UI, see
    /// synth_ui.py.txt). Loaded once from Resources/MenuSounds; played as quiet 2D one-shots by <see cref="MenuSfx"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Towerfall/Menu Sounds")]
    public sealed class MenuSounds : ScriptableObject
    {
        public AudioClip Hover, Confirm, Back, Panel, Play;
        public AudioClip Victory, Defeat, Mvp, Row;
        [Range(0f, 1f)] public float Volume = 0.7f;

        static MenuSounds instance; static bool tried;
        public static MenuSounds Instance
        {
            get
            {
                if (instance == null && !tried) { tried = true; instance = Resources.Load<MenuSounds>("MenuSounds"); }
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; tried = false; }
    }

    /// <summary>
    /// Plays the interface sounds: one 2D AudioSource (created on first use, lives with the scene), never more than one
    /// hover sound every 60 ms so sweeping the mouse over the buttons is never noisy. Counts what it played (tests).
    /// </summary>
    public static class MenuSfx
    {
        public enum Kind { Hover, Confirm, Back, Panel, Play, Victory, Defeat, Mvp, Row }

        static AudioSource source; static float lastHover = -1f;
        public static readonly System.Collections.Generic.Dictionary<Kind, int> Played = new();
        public static bool Muted;

        public static void Play(Kind kind, float volume = 1f)
        {
            if (Muted) return;
            var s = MenuSounds.Instance;
            if (s == null) return;
            var clip = kind switch
            {
                Kind.Hover => s.Hover, Kind.Confirm => s.Confirm, Kind.Back => s.Back, Kind.Panel => s.Panel, Kind.Play => s.Play,
                Kind.Victory => s.Victory, Kind.Defeat => s.Defeat, Kind.Mvp => s.Mvp, _ => s.Row,
            };
            if (clip == null) return;
            if (kind == Kind.Hover)
            {
                if (Time.unscaledTime - lastHover < 0.06f) return;
                lastHover = Time.unscaledTime;
            }
            if (source == null)
            {
                var go = new GameObject("TF_MenuSfx");
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 0f; source.priority = 32; source.ignoreListenerPause = true;
            }
            source.PlayOneShot(clip, s.Volume * volume * Towerfall.Audio.Sfx.EffectsVolume);
            Played.TryGetValue(kind, out int n); Played[kind] = n + 1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { source = null; lastHover = -1f; Played.Clear(); Muted = false; }
    }
}
