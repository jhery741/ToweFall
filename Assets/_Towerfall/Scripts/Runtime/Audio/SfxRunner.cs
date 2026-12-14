using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Towerfall.Audio
{
    /// <summary>
    /// The one object that plays every game sound (2026-12-13): 40 pooled AudioSources created once, reused forever
    /// (never a GameObject per sound). Voice stealing by priority / age, per-sound voice limits and intervals, loops that
    /// follow their object and stop when it goes away, fades, and a stop of every loop when the scene changes.
    /// </summary>
    public sealed class SfxRunner : MonoBehaviour
    {
        const int Voices = 40;
        static SfxRunner instance;
        readonly List<SfxHandle> voices = new();
        readonly Dictionary<AudioSource, int> serials = new();
        readonly Dictionary<string, float> lastPlay = new();
        static AnimationCurve rolloff;
        Transform listener; float nextListenerSearch;

        public static int Active { get; private set; }
        public static int ActiveLoops { get; private set; }

        public static SfxRunner Get()
        {
            if (instance != null) return instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("TF_Audio");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SfxRunner>();
            return instance;
        }

        void Awake()
        {
            // a soft logarithmic-like curve that reaches 0 at max distance (so a far sound really fades away)
            rolloff ??= new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.08f, 0.85f), new Keyframe(0.25f, 0.45f), new Keyframe(0.55f, 0.15f), new Keyframe(1f, 0f));
            for (int i = 0; i < Voices; i++)
            {
                var child = new GameObject("Voice" + i);
                child.transform.SetParent(transform, false);
                var s = child.AddComponent<AudioSource>();
                s.playOnAwake = false; s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
                voices.Add(new SfxHandle { Source = s });
                serials[s] = 0;
            }
            SceneManager.activeSceneChanged += OnScene;
        }

        void OnDestroy() { SceneManager.activeSceneChanged -= OnScene; if (instance == this) instance = null; }
        void OnScene(Scene a, Scene b) => StopLoops();

        internal static int SerialOf(AudioSource s) => instance != null && instance.serials.TryGetValue(s, out int v) ? v : -1;

        // 2026-12-13 fix: the ear that really hears (an ENABLED AudioListener). It used to keep any listener found first, also
        // a switched-off one (the waiting-room ear on the NetGameFlow object, at the map centre): then the distance check
        // measured from there and skipped the shots and bomb throws of a player standing in a tower, far from that point.
        AudioListener ear;
        Transform Listener()
        {
            if (ear != null && ear.isActiveAndEnabled) return listener;
            if (ear != null || Time.unscaledTime >= nextListenerSearch)
            {
                nextListenerSearch = Time.unscaledTime + 0.5f;
                ear = null;
                foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                    if (l.isActiveAndEnabled) { ear = l; break; }
                listener = ear != null ? ear.transform : null;
            }
            return listener;
        }

        /// <summary>Where the sounds are heard from (tests / diagnostics); null when no enabled listener.</summary>
        public static Transform Ear => instance != null ? instance.Listener() : null;

        /// <summary>False when the listener is clearly beyond the sound's range (the sound is skipped).</summary>
        internal bool Audible(Vector3 at, float maxDistance)
        {
            var l = Listener();
            return l == null || (l.position - at).sqrMagnitude <= maxDistance * maxDistance * 1.1f;
        }

        internal float VolumeOf(SfxHandle h)
        {
            var bank = SfxBank.Instance;
            string id = h.Entry != null ? h.Entry.Id : "";
            float master = bank != null ? (id.StartsWith("amb_") ? bank.AmbienceVolume : Sfx.IsVoice(id) ? bank.VoiceVolume : bank.SfxVolume) : 1f;
            master *= Sfx.IsVoice(id) ? Sfx.VoiceVolume : Sfx.EffectsVolume;   // the player's own volumes (Opciones)
            float fade = h.Fade >= 0f ? h.Fade : 1f;
            return Mathf.Clamp01((h.Entry != null ? h.Entry.Volume : 1f) * h.BaseVolume * master * fade);
        }

        internal SfxHandle Acquire(SfxEntry e, bool loop, bool is2D)
        {
            float now = Time.unscaledTime;
            if (!loop && e.MinInterval > 0f && lastPlay.TryGetValue(e.Id, out float last) && now - last < e.MinInterval) return null;
            // per-sound voice limit: reuse the oldest of its own voices
            int same = 0; SfxHandle oldestSame = null; float oldestSameT = float.MaxValue;
            SfxHandle free = null, steal = null; int stealPriority = -1; float stealT = float.MaxValue;
            foreach (var h in voices)
            {
                bool busy = h.Source.isPlaying;
                if (!busy) { free ??= h; continue; }
                float t = h.Source.time;
                if (h.Entry == e) { same++; if (h.Fade < 0f && (oldestSame == null || h.Source.time > (oldestSame.Source.time))) oldestSame = h; }
                // steal: lowest importance (highest priority number), then oldest; never a loop
                if (!h.Source.loop && (h.Entry == null || h.Entry.Priority > stealPriority || (h.Entry.Priority == stealPriority && t > stealT)))
                { steal = h; stealPriority = h.Entry != null ? h.Entry.Priority : 256; stealT = t; }
                _ = oldestSameT;
            }
            SfxHandle pick;
            if (same >= Mathf.Max(1, e.MaxVoices)) pick = oldestSame;
            else if (free != null) pick = free;
            else if (steal != null && stealPriority >= e.Priority) pick = steal;
            else return null;
            if (pick == null) return null;
            if (pick.Source.isPlaying) pick.Source.Stop();
            serials[pick.Source] = serials[pick.Source] + 1;
            pick.Serial = serials[pick.Source];
            pick.Follow = null; pick.Fade = -1f;
            lastPlay[e.Id] = now;
            return pick;
        }

        internal static void Free(SfxHandle h)
        {
            if (h?.Source == null) return;
            h.Source.Stop(); h.Source.clip = null; h.Follow = null; h.Fade = -1f;
            if (instance != null) instance.serials[h.Source] = instance.serials[h.Source] + 1;
        }

        internal static void StopLoops()
        {
            if (instance == null) return;
            foreach (var h in instance.voices) if (h.Source.isPlaying && h.Source.loop) Free(h);
        }

        void LateUpdate()
        {
            int active = 0, loops = 0;
            float dt = Time.unscaledDeltaTime;
            foreach (var h in voices)
            {
                var s = h.Source;
                if (!s.isPlaying) continue;
                if (h.Follow != null)
                {
                    if (!h.Follow.gameObject.activeInHierarchy) { Free(h); continue; }
                    s.transform.position = h.Follow.position + h.Offset;
                }
                else if (s.loop && ReferenceEquals(h.Follow, null) == false) { Free(h); continue; }   // its object was destroyed
                if (h.Fade >= 0f)
                {
                    h.Fade -= h.FadeSpeed * dt;
                    if (h.Fade <= 0f) { Free(h); continue; }
                }
                s.volume = VolumeOf(h);
                active++; if (s.loop) loops++;
            }
            Active = active; ActiveLoops = loops;
        }
    }
}
