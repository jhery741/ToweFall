using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Pure rules of the ability roulette (2026-12-09; replaces the domination point): calendar, sections of the wheel
    /// and its spin. Tested in EditMode; NetAbilityRoulette applies them on the host and every machine draws from them.
    ///
    /// 2026-12-12 (later): ability 30 s, waiting 15 s -> roulettes at 0:15, 1:03, 1:51 ... 9:03 (12; the last ability ends 9:36).
    /// Dying loses the ability for the rest of the round: the next one comes with the next roulette.
    /// Previous calendar (2026-12-12, user: 1 min of ability, 30 s of charge):
    ///   a 30 s charge, then the roulette spins 3 s and the ability lasts 60 s; again 30 s of charge, and so on. Roulettes at
    ///   0:30, 2:03, 3:36, 5:09, 6:42 and 8:15 (abilities 0:33-1:33, 2:06-3:06, 3:39-4:39, 5:12-6:12, 6:45-7:45, 8:18-9:18);
    ///   no seventh (its minute would not fit before 10:00). Each player gets ITS OWN ability (one roll per player).
    /// Wheel: one section per PowerupCatalog entry, its size proportional to the catalogue probability (what the wheel
    /// shows is the real chance); angles in degrees, clockwise from the top, where the pointer is.
    /// </summary>
    public static class RouletteRules
    {
        public const float MatchSeconds = 600f;
        public const float SpinSeconds = 3f;
        public const float AbilitySeconds = 30f;      // 2026-12-12: 30 s (was 60)
        /// <summary>Start of each roulette, seconds since the match started.</summary>
        public const float ChargeSeconds = 15f;       // 2026-12-12: 15 s of waiting (was 30)
        public static readonly float[] SpinTimes = Calendar(ChargeSeconds, SpinSeconds, AbilitySeconds, MatchSeconds);
        public const int Rounds = 12;

        /// <summary>Spin times: charge, spin + ability, charge, ... while a whole ability still fits in the match.</summary>
        public static float[] Calendar(float charge, float spin, float ability, float match)
        {
            var list = new System.Collections.Generic.List<float>();
            for (float t = charge; t + spin + ability <= match + 1e-3f; t += spin + ability + charge) list.Add(t);
            return list.ToArray();
        }
        /// <summary>Full turns of the wheel before it stops.</summary>
        public const int Turns = 5;

        public enum Phase : byte { Waiting = 0, Spinning = 1, Active = 2, Finished = 3 }

        /// <summary>Phase at <paramref name="now"/> for the last started round (round 0 = none started yet).</summary>
        public static Phase PhaseAt(double now, int round, double spinStart, float spin = SpinSeconds, float ability = AbilitySeconds)
        {
            if (round <= 0) return Phase.Waiting;
            if (now < spinStart + spin) return Phase.Spinning;
            if (now < spinStart + spin + ability) return Phase.Active;
            return round >= Rounds ? Phase.Finished : Phase.Waiting;
        }

        /// <summary>
        /// Next round to start (0-based index into <paramref name="times"/>) at <paramref name="elapsed"/> seconds of
        /// match, or -1. A round whose whole window already passed (time jump, very late host) is skipped, never started
        /// late; <paramref name="next"/> is the first index not handled yet.
        /// </summary>
        public static int Due(float elapsed, int next, float[] times, float spin = SpinSeconds, float ability = AbilitySeconds)
        {
            if (next < 0 || next >= times.Length || elapsed < times[next]) return -1;
            return elapsed < times[next] + spin + ability ? next : -2;      // -2: this one is missed, skip it
        }

        // ------------------------------------------------------------------ wheel

        public static int Sections => PowerupCatalog.Count;

        /// <summary>Start angle and width (degrees) of the section of <paramref name="p"/>.</summary>
        public static void Section(Powerup p, out float start, out float width)
        {
            start = 0f;
            for (int i = 0; i < (int)p; i++) start += PowerupCatalog.Weight((Powerup)i) * 3.6f;
            width = PowerupCatalog.Weight(p) * 3.6f;
        }

        /// <summary>Section under the pointer when the wheel is turned <paramref name="rotation"/> degrees clockwise.</summary>
        public static Powerup UnderPointer(float rotation)
        {
            float a = Mathf.Repeat(-rotation, 360f);
            for (int i = 0; i < PowerupCatalog.Count; i++)
            {
                Section((Powerup)i, out float s, out float w);
                if (a >= s && a < s + w) return (Powerup)i;
            }
            return (Powerup)(PowerupCatalog.Count - 1);
        }

        /// <summary>
        /// Final rotation of a spin that starts at <paramref name="from"/> and stops with <paramref name="result"/> under
        /// the pointer: <see cref="Turns"/> full turns plus what is needed, landing inside the section (offset u in
        /// [-1, 1] from its centre, at most 35 % of the half width, so the pointer never sits on a border).
        /// </summary>
        public static float SpinTarget(float from, Powerup result, float u)
        {
            Section(result, out float s, out float w);
            float centre = s + w * 0.5f + Mathf.Clamp(u, -1f, 1f) * w * 0.35f;
            float wanted = Mathf.Repeat(360f - centre, 360f);                // rotation that puts the centre at the top
            float delta = Mathf.Repeat(wanted - Mathf.Repeat(from, 360f), 360f);
            return from + Turns * 360f + delta;
        }

        /// <summary>Rotation during the spin: fast at first, slowing down to stop exactly at <paramref name="to"/>.</summary>
        public static float Rotation(double now, double spinStart, float from, float to, float spin = SpinSeconds)
        {
            float t = Mathf.Clamp01((float)((now - spinStart) / spin));
            float e = 1f - (1f - t) * (1f - t) * (1f - t);                   // ease-out cubic
            return Mathf.Lerp(from, to, e);
        }
    }
}
