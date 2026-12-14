using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Audio
{
    /// <summary>A playing sound that can be changed or stopped (loops, the slam charge, the rope...).</summary>
    public sealed class SfxHandle
    {
        internal AudioSource Source; internal Transform Follow; internal Vector3 Offset; internal float BaseVolume, Fade = -1f, FadeSpeed; internal int Serial;
        internal SfxEntry Entry;
        public bool Playing => Source != null && Source.isPlaying && Serial == SfxRunner.SerialOf(Source);
        public string Id => Entry != null ? Entry.Id : "";
        /// <summary>Volume factor (0..1+) on top of the bank's volume.</summary>
        public void SetVolume(float v) { if (Playing) BaseVolume = v; }
        public void SetPitch(float p) { if (Playing) Source.pitch = p; }
        public void SetPan(float pan) { if (Playing) Source.panStereo = Mathf.Clamp(pan, -1f, 1f); }
        public void SetPosition(Vector3 p) { if (Playing && Follow == null) Source.transform.position = p; }
        /// <summary>Fades out over <paramref name="seconds"/> (0 = now) and frees the voice.</summary>
        public void Stop(float seconds = 0.15f) { if (!Playing) return; if (seconds <= 0f) SfxRunner.Free(this); else { Fade = 1f; FadeSpeed = 1f / seconds; } }
    }

    /// <summary>
    /// Game sound effects (2026-12-13). One pooled set of AudioSources (no GameObject per sound), 3D for the world, 2D for
    /// personal feedback; per-sound voice limits and minimum intervals (dozens of simultaneous blocks / bombs = a few voices),
    /// sounds beyond their audible range are skipped, loops follow their object and stop by themselves when it is
    /// destroyed, disabled, or the scene changes. Every call site is an event that happens ONCE per machine (an RPC to
    /// everyone, a synchronised variable change, the local visual of a shot), so nothing plays twice.
    /// </summary>
    public static class Sfx
    {
        public static bool Muted;
        /// <summary>2026-12-13: the player's volumes (Opciones): world and interface effects, and character voices (0..1).</summary>
        public static float EffectsVolume = 1f, VoiceVolume = 1f;
        public static bool IsVoice(string id) => id != null && id.StartsWith("vox_");
        public static readonly Dictionary<string, int> Played = new();
        public static int Skipped { get; internal set; }
        public static int ActiveVoices => SfxRunner.Active;
        public static int ActiveLoops => SfxRunner.ActiveLoops;
        public static string LastId { get; private set; }
        /// <summary>Same world sound at the same point within 30 ms (should stay 0: nothing plays twice).</summary>
        public static int Duplicates { get; private set; }
        static string lastId; static float lastTime; static Vector3 lastAt;

        static SfxEntry Entry(string id) { var bank = SfxBank.Instance; return bank != null ? bank.Get(id) : null; }

        /// <summary>A one-shot in the world at <paramref name="at"/> (or 2D when the sound is 2D in the bank).</summary>
        public static SfxHandle Play(string id, Vector3 at, float volume = 1f, float pitch = 1f) => Start(id, at, null, volume, pitch, false);
        /// <summary>A one-shot that follows <paramref name="follow"/> (a moving player, a cannon).</summary>
        public static SfxHandle PlayOn(string id, Transform follow, float volume = 1f, float pitch = 1f) => Start(id, follow != null ? follow.position : Vector3.zero, follow, volume, pitch, false);
        /// <summary>A personal 2D sound (interface-like), whatever the bank says.</summary>
        public static SfxHandle Play2D(string id, float volume = 1f, float pitch = 1f) => Start(id, Vector3.zero, null, volume, pitch, true);
        /// <summary>A one-shot that follows <paramref name="follow"/>, started <paramref name="startTime"/> seconds into its
        /// (first) clip, at an exact pitch (no random variation): a recording lined up with a game time (the bomb's countdown).</summary>
        public static SfxHandle PlayOnFrom(string id, Transform follow, float startTime, float volume = 1f, float pitch = 1f) => Start(id, follow != null ? follow.position : Vector3.zero, follow, volume, pitch, false, false, startTime);
        /// <summary>Length in seconds of the sound's first clip (0 if it is not in the bank).</summary>
        public static float ClipLength(string id) { var e = Entry(id); return e != null && e.Clips != null && e.Clips.Length > 0 && e.Clips[0] != null ? e.Clips[0].length : 0f; }
        /// <summary>A loop that follows <paramref name="follow"/> (null: at a fixed point / 2D). Keep the handle and Stop() it.</summary>
        public static SfxHandle Loop(string id, Transform follow, Vector3 at = default, float volume = 1f, bool force2D = false) => Start(id, follow != null ? follow.position : at, follow, volume, 1f, force2D, true);

        static SfxHandle Start(string id, Vector3 at, Transform follow, float volume, float pitch, bool force2D, bool loop = false, float startTime = -1f)
        {
            if (Muted || string.IsNullOrEmpty(id)) return null;
            var e = Entry(id);
            if (e == null || e.Clips == null || e.Clips.Length == 0) return null;
            var runner = SfxRunner.Get();
            if (runner == null) return null;
            bool is2D = force2D || e.Spatial <= 0f;
            if (!is2D && !runner.Audible(at, e.MaxDistance)) { Skipped++; return null; }
            var h = runner.Acquire(e, loop || e.Loop, is2D);
            if (h == null) { Skipped++; return null; }
            var clip = e.Clips[e.Clips.Length == 1 || startTime >= 0f ? 0 : Random.Range(0, e.Clips.Length)];
            var s = h.Source;
            s.clip = clip; s.loop = loop || e.Loop;
            s.spatialBlend = is2D ? 0f : e.Spatial; s.minDistance = e.MinDistance; s.maxDistance = e.MaxDistance;
            s.rolloffMode = AudioRolloffMode.Custom; s.dopplerLevel = 0f; s.spread = 30f; s.panStereo = 0f;
            s.priority = e.Priority;
            s.pitch = Mathf.Max(0.1f, startTime >= 0f ? pitch : pitch * (1f + Random.Range(-e.PitchJitter, e.PitchJitter)));
            h.BaseVolume = volume * (1f + Random.Range(-e.VolumeJitter, e.VolumeJitter));
            h.Follow = follow; h.Entry = e; h.Fade = -1f;
            s.transform.position = at;
            s.volume = runner.VolumeOf(h);
            if (s.loop && clip != null) s.time = Random.Range(0f, clip.length * 0.9f);   // two loops of the same sound never phase
            else if (startTime > 0f && clip != null) s.time = Mathf.Min(startTime, clip.length - 0.01f);   // lined up with a game time
            s.Play();
            Played.TryGetValue(id, out int n); Played[id] = n + 1; LastId = id;
            // duplicate guard (diagnostics): the same world sound at the same point in the same instant = played twice
            float now = Time.unscaledTime;
            if (!is2D && !loop && lastId == id && now - lastTime < 0.03f && (lastAt - at).sqrMagnitude < 0.0025f) Duplicates++;
            lastId = id; lastTime = now; lastAt = at;
            return h;
        }

        /// <summary>Stops every loop (leaving the match, scene change). One-shots finish by themselves.</summary>
        public static void StopAllLoops() => SfxRunner.StopLoops();

        public static string Summary()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in Played) sb.Append(kv.Key).Append(' ').Append(kv.Value).Append(", ");
            return sb.ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Played.Clear(); Skipped = 0; Muted = false; LastId = null; Duplicates = 0; lastId = null; }
    }
}
