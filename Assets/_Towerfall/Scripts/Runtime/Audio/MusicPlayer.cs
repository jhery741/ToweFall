using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Audio
{
    /// <summary>
    /// Background music (2026-12-13, the team's tracks in Resources/Music), ONLY in the menus (user's choice): every time
    /// the main menu opens, the playlist starts again: Mountain, then Korg (whole, from its beginning: the user likes its
    /// intro), then Mountain again, and so on. Leaving the menu (the match map) fades the music out: no music in a match. 2D, local to each
    /// machine. Volume = the player's "Música" option x <see cref="BaseVolume"/>; the general volume applies on top.
    /// One object for the whole run (DontDestroyOnLoad), made at start-up.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        /// <summary>The menu playlist, in order; every track always plays whole, from its very beginning (the Korg intro too).</summary>
        public static readonly string[] MenuPlaylist = { "Music/music_mountain", "Music/music_korg" };
        public const float BaseVolume = 0.55f, FadeSeconds = 1.5f;

        /// <summary>The player's music volume (Opciones > Música), 0..1.</summary>
        public static float Volume = 1f;
        /// <summary>Tests and tools may switch the music off (nothing is created then).</summary>
        public static bool Enabled = true;
        public static MusicPlayer Instance { get; private set; }

        AudioSource a, b;            // a = current, b = fading out
        bool inMenu; int index; float startedAt;
        /// <summary>Resources path of the track playing ("" = silence).</summary>
        public string CurrentTrack { get; private set; } = "";
        public AudioSource Current => a;
        public int TracksStarted { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; Volume = 1f; Enabled = true; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Instance != null || !Enabled || Application.isBatchMode) return;   // headless test clients: no audio at all
            var go = new GameObject("TF_Musica");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MusicPlayer>();
        }

        void Awake()
        {
            a = NewSource(); b = NewSource();
            SceneManager.sceneLoaded += OnSceneLoaded;
            Enter(SceneManager.GetActiveScene().name);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        AudioSource NewSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = false; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; s.priority = 0;
            s.ignoreListenerPause = true;
            return s;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (mode == LoadSceneMode.Single) Enter(scene.name); }

        /// <summary>Every opening of the menu starts the playlist again (Korg from its beginning); other scenes: silence.</summary>
        void Enter(string scene)
        {
            bool menu = scene == MenuScene;
            if (!menu && !inMenu) return;
            inMenu = menu;
            if (menu) { index = 0; Play(MenuPlaylist[0], fadeIn: false); }   // from the very beginning, at full volume
            else Play("", fadeIn: true);                                      // a match (or any other scene): silence
        }

        /// <summary>Starts a track from its beginning (Resources path; "" fades the music out).</summary>
        void Play(string track, bool fadeIn)
        {
            CurrentTrack = track;
            (a, b) = (b, a);                                   // the old one fades out from its current volume
            a.Stop(); a.clip = null; a.volume = 0f;
            if (string.IsNullOrEmpty(track)) return;
            var clip = Resources.Load<AudioClip>(track);
            if (clip == null) { Debug.LogWarning($"[Towerfall] musica: no se encuentra {track}"); return; }
            a.clip = clip; a.time = 0f; a.volume = fadeIn ? 0f : Target; a.Play(); startedAt = Time.unscaledTime;
            TracksStarted++;
        }

        float Target => BaseVolume * Mathf.Clamp01(Volume);

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float step = dt / FadeSeconds * BaseVolume;
            if (a.clip != null)
            {
                a.volume = Mathf.MoveTowards(a.volume, Target, step);
                // next track of the playlist when this one ends (streamed clips: isPlaying goes false at the end)
                if (inMenu && !a.isPlaying && Time.unscaledTime - startedAt > 1f)
                {
                    index = (index + 1) % MenuPlaylist.Length;
                    Play(MenuPlaylist[index], fadeIn: false);
                }
            }
            if (b.isPlaying)
            {
                b.volume = Mathf.MoveTowards(b.volume, 0f, step);
                if (b.volume <= 0f) { b.Stop(); b.clip = null; }
            }
        }
    }
}
