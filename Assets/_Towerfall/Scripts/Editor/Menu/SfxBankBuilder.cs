using System.Collections.Generic;
using System.IO;
using System.Linq;
using Towerfall.Audio;
using UnityEditor;
using UnityEngine;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Game sound bank (2026-12-13): imports the synthesised WAVs of Audio/SFX/&lt;category&gt;/ (id.wav or id_N.wav for
    /// variations), sets their import (short = decompressed, long loops = compressed in memory, mono) and writes
    /// Resources/SfxBank with how each one plays: volume, 3D range (map: towers 146 m apart), voices, grouping interval.
    /// </summary>
    public static class SfxBankBuilder
    {
        const string Dir = "Assets/_Towerfall/Audio/SFX", BankPath = "Assets/_Towerfall/Resources/SfxBank.asset";

        // id, volume, spatial (0 = 2D), min, max distance, voices, min interval, priority, loop
        static readonly (string id, float vol, float sp, float min, float max, int voices, float gap, int prio, bool loop)[] Table =
        {
            ("bazooka_fire", 1.0f, 1f, 4f, 90f, 6, 0f, 40, false), ("rocket_fly", 0.55f, 1f, 3f, 45f, 6, 0f, 90, true),
            ("rocket_hit_player", 0.8f, 1f, 3f, 50f, 3, 0.05f, 60, false), ("rocket_hit_block", 0.75f, 1f, 3f, 60f, 3, 0.05f, 70, false),
            ("equip_bazooka", 0.6f, 1f, 2f, 25f, 3, 0.1f, 120, false), ("equip_sword", 0.6f, 1f, 2f, 25f, 3, 0.1f, 120, false),
            ("exp_rocket", 1.0f, 1f, 6f, 150f, 4, 0.04f, 20, false), ("exp_bomb", 1.0f, 1f, 7f, 160f, 4, 0.04f, 20, false),
            ("exp_mega", 1.0f, 1f, 10f, 220f, 2, 0.05f, 10, false), ("exp_mine", 0.9f, 1f, 5f, 130f, 3, 0.04f, 25, false),
            ("exp_meteor", 1.0f, 1f, 7f, 170f, 5, 0.05f, 25, false),
            ("bomb_throw", 0.6f, 1f, 2f, 35f, 4, 0f, 110, false), ("bomb_arm", 0.5f, 1f, 2f, 30f, 4, 0f, 110, false),
            ("bomb_countdown", 0.75f, 1f, 3f, 55f, 6, 0f, 45, false),   // 2026-12-13: the user's countdown recording
            ("bomb_bounce", 0.5f, 1f, 2f, 30f, 4, 0.03f, 130, false),
            ("mine_place", 0.7f, 1f, 2f, 35f, 4, 0f, 100, false), ("mine_arm", 0.5f, 1f, 2f, 30f, 4, 0f, 110, false), ("mine_fizzle", 0.5f, 1f, 2f, 30f, 3, 0f, 120, false),
            ("sword_swing", 0.7f, 1f, 2f, 30f, 4, 0f, 90, false), ("sword_hit", 0.9f, 1f, 3f, 45f, 4, 0f, 60, false),
            ("guard_up", 0.5f, 1f, 2f, 25f, 3, 0.1f, 120, false), ("guard_block", 0.9f, 1f, 3f, 45f, 3, 0f, 60, false),
            ("slam_charge", 0.8f, 1f, 3f, 50f, 4, 0f, 60, false), ("slam_release", 1.0f, 1f, 5f, 90f, 3, 0f, 40, false),
            ("slam_ultimate", 1.0f, 1f, 6f, 140f, 2, 0f, 30, false), ("slam_cancel", 0.6f, 1f, 2f, 35f, 3, 0f, 100, false),
            ("hook_fire", 0.7f, 1f, 2f, 45f, 4, 0f, 90, false), ("hook_attach", 0.7f, 1f, 3f, 60f, 4, 0f, 90, false),
            ("hook_fail", 0.5f, 0f, 1f, 10f, 2, 0.15f, 120, false), ("hook_reel", 0.45f, 1f, 2f, 30f, 4, 0f, 100, true),
            ("hook_release", 0.5f, 1f, 2f, 30f, 4, 0f, 110, false),
            ("step", 0.45f, 1f, 1.5f, 22f, 8, 0f, 150, false), ("jump", 0.5f, 1f, 2f, 25f, 4, 0f, 130, false),
            ("land", 0.6f, 1f, 2f, 30f, 4, 0f, 120, false), ("land_heavy", 0.85f, 1f, 3f, 50f, 3, 0f, 80, false),
            ("fall_wind", 0.5f, 1f, 2f, 30f, 4, 0f, 100, true), ("hurt", 0.7f, 1f, 2f, 35f, 4, 0.05f, 70, false),
            ("death", 0.85f, 1f, 3f, 60f, 4, 0f, 50, false), ("respawn", 0.7f, 1f, 2f, 40f, 4, 0f, 80, false), ("megajump", 0.85f, 1f, 3f, 50f, 3, 0f, 70, false),
            ("cannon_enter", 0.6f, 1f, 2f, 35f, 3, 0f, 100, false), ("cannon_turn", 0.35f, 1f, 2f, 25f, 4, 0f, 140, true),
            ("cannon_power", 0.35f, 1f, 1.5f, 15f, 2, 0.05f, 160, false), ("cannon_fire", 1.0f, 1f, 6f, 140f, 3, 0f, 30, false),
            ("cannon_drop", 0.9f, 1f, 4f, 80f, 3, 0f, 50, false),
            ("meteor_fall", 0.6f, 1f, 5f, 110f, 6, 0f, 70, true), ("quake_rumble", 0.75f, 0f, 1f, 10f, 1, 0f, 30, true),
            ("quake_crack", 0.8f, 1f, 5f, 90f, 4, 0.15f, 90, false), ("wind_loop", 0.6f, 0f, 1f, 10f, 1, 0f, 40, true),
            ("crate_flutter", 0.4f, 1f, 3f, 50f, 3, 0f, 120, true), ("crate_land", 0.7f, 1f, 3f, 60f, 3, 0f, 100, false), ("crate_open", 0.7f, 1f, 2f, 40f, 3, 0f, 90, false),
            ("block_break", 0.75f, 1f, 4f, 90f, 4, 0.06f, 70, false), ("block_break_big", 0.9f, 1f, 6f, 130f, 3, 0.2f, 40, false),
            ("collapse_big", 1.0f, 1f, 8f, 180f, 2, 0.4f, 30, false), ("support_loss", 0.8f, 1f, 6f, 110f, 3, 0.2f, 50, false),
            ("debris_hit", 0.5f, 1f, 3f, 60f, 4, 0.07f, 160, false), ("spawner_lost", 0.85f, 0.5f, 5f, 200f, 3, 0f, 40, false),
            ("bridge_collapse", 1.0f, 1f, 10f, 220f, 1, 0f, 10, false),
            ("pw_shield", 0.6f, 1f, 2f, 35f, 3, 0f, 110, false), ("pw_heal", 0.6f, 1f, 2f, 35f, 3, 0f, 110, false), ("pw_speed", 0.6f, 1f, 2f, 35f, 3, 0f, 110, false),
            ("pw_generic", 0.5f, 1f, 2f, 35f, 3, 0f, 120, false), ("pw_curse", 0.5f, 1f, 2f, 35f, 3, 0f, 120, false), ("drunk_loop", 0.4f, 0f, 1f, 10f, 1, 0f, 120, true),
            ("amb_wind", 0.5f, 0f, 1f, 10f, 1, 0f, 200, true), ("amb_creak", 0.5f, 1f, 6f, 90f, 2, 0f, 200, false),
            // 2026-12-13: robotic, cartoonish character voices (Audio/SFX/Voices, synth_voices.py.txt); category "voices"
            ("vox_taunt", 0.9f, 1f, 3f, 45f, 3, 0.3f, 60, false), ("vox_hurt", 0.65f, 1f, 2f, 30f, 3, 0.25f, 90, false),
            ("vox_death", 0.9f, 1f, 3f, 50f, 3, 0f, 50, false), ("vox_respawn", 0.7f, 1f, 2f, 35f, 3, 0f, 80, false),
            ("vox_victory", 0.85f, 0f, 1f, 10f, 1, 0f, 40, false), ("vox_defeat", 0.85f, 0f, 1f, 10f, 1, 0f, 40, false),
        };

        public static string Build()
        {
            var files = Directory.GetFiles(Dir, "*.wav", SearchOption.AllDirectories).Select(f => f.Replace('\\', '/')).ToList();
            var bank = AssetDatabase.LoadAssetAtPath<SfxBank>(BankPath);
            if (bank == null) { bank = ScriptableObject.CreateInstance<SfxBank>(); AssetDatabase.CreateAsset(bank, BankPath); }
            bank.Entries.Clear();
            int clips = 0; var missing = new List<string>();
            foreach (var t in Table)
            {
                var mine = files.Where(f => { string n = Path.GetFileNameWithoutExtension(f); return n == t.id || (n.StartsWith(t.id + "_") && int.TryParse(n.Substring(t.id.Length + 1), out _)); }).OrderBy(f => f).ToList();
                var list = new List<AudioClip>();
                foreach (var f in mine)
                {
                    var imp = (AudioImporter)AssetImporter.GetAtPath(f);
                    var s = imp.defaultSampleSettings;
                    bool longClip = t.loop || (new FileInfo(f).Length > 200_000 && t.id != "bomb_countdown");   // the countdown seeks: decompressed, exact
                    s.loadType = longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                    s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.6f; s.preloadAudioData = true;
                    imp.defaultSampleSettings = s; imp.forceToMono = true; imp.loadInBackground = false;
                    imp.SaveAndReimport();
                    list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(f));
                }
                if (list.Count == 0) missing.Add(t.id);
                clips += list.Count;
                bank.Entries.Add(new SfxEntry
                {
                    Id = t.id, Clips = list.ToArray(), Volume = t.vol, Spatial = t.sp, MinDistance = t.min, MaxDistance = t.max,
                    MaxVoices = t.voices, MinInterval = t.gap, Priority = t.prio, Loop = t.loop,
                    PitchJitter = t.id == "step" ? 0.1f : t.loop ? 0f : 0.05f, VolumeJitter = t.id == "step" ? 0.2f : 0.08f,
                });
            }
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            return $"SfxBank: {bank.Entries.Count} sounds, {clips} clips, missing [{string.Join(",", missing)}]|";
        }
    }
}
