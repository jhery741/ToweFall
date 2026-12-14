using System;
using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.Audio
{
    /// <summary>How a game sound is played (2026-12-13): variations, mix and space. Filled by SfxBankBuilder (Editor).</summary>
    [Serializable]
    public sealed class SfxEntry
    {
        public string Id;
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        [Range(0f, 1.5f)] public float Volume = 1f;
        [Range(0f, 0.5f)] public float PitchJitter = 0.05f, VolumeJitter = 0.08f;
        /// <summary>0 = 2D (interface / personal), 1 = fully 3D (world).</summary>
        [Range(0f, 1f)] public float Spatial = 1f;
        public float MinDistance = 4f, MaxDistance = 60f;
        /// <summary>At most this many voices of this sound at once (the oldest is reused).</summary>
        public int MaxVoices = 4;
        /// <summary>Seconds between two plays of this sound (groups bursts: dozens of blocks = one crunch).</summary>
        public float MinInterval = 0f;
        /// <summary>Unity priority: 0 most important ... 256 least.</summary>
        public int Priority = 128;
        public bool Loop;
    }

    /// <summary>Every game sound of Towerfall (Resources/SfxBank). Original synthesised sounds, see Audio/SFX/PROCEDENCIA.txt.</summary>
    public sealed class SfxBank : ScriptableObject
    {
        public List<SfxEntry> Entries = new();
        [Range(0f, 1f)] public float SfxVolume = 0.8f, AmbienceVolume = 0.55f, VoiceVolume = 0.85f;

        Dictionary<string, SfxEntry> map;
        public SfxEntry Get(string id)
        {
            if (map == null) { map = new Dictionary<string, SfxEntry>(); foreach (var e in Entries) if (e != null && !string.IsNullOrEmpty(e.Id)) map[e.Id] = e; }
            return map.TryGetValue(id, out var x) ? x : null;
        }

        static SfxBank instance; static bool tried;
        public static SfxBank Instance { get { if (instance == null && !tried) { tried = true; instance = Resources.Load<SfxBank>("SfxBank"); } return instance; } }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { instance = null; tried = false; }
    }
}
