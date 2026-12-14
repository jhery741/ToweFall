using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Netcode
{
    /// <summary>
    /// Pure rules of the launch cannons (2026-12-12), tested in EditMode. Eight cannons on the roofs of
    /// TwinTowers_Definitivo (approved layout): per tower two at the front terrace (towards the bridge) and two at the
    /// back terrace, at x +-8. The blue ones are the red ones turned 180 degrees about the bridge centre
    /// (x, y, z) -> (-x, y, -146 - z). A cannon is used only by its team; its occupant aims it with the view (any
    /// horizontal direction, elevation 5-85 degrees), chooses the power (25-65 m/s) and is launched along a parabola
    /// (the player's own gravity), the same formula the trajectory preview draws.
    /// </summary>
    public static class CannonRules
    {
        public const int Count = 8;
        public const float MinSpeed = 25f, MaxSpeed = 65f;
        public const float MinElevation = 5f, MaxElevation = 85f;
        public const float Cooldown = 5f;
        /// <summary>Horizontal distance from the cannon centre to enter it (and the host's tolerance, a bit more).</summary>
        public const float EnterRange = 3f, EnterRangeHost = 4.5f;
        /// <summary>Barrel pivot height above the cannon's feet and barrel length to the muzzle.</summary>
        public const float PivotHeight = 1.55f, BarrelLength = 2.2f;
        /// <summary>The launched player's capsule centre starts this far beyond the muzzle (clear of the barrel and the base).</summary>
        public const float LaunchClearance = 0.9f;
        /// <summary>Height of the player's capsule centre above its feet (CharacterController 1.8 m).</summary>
        public const float BodyCentre = 0.9f;
        public const float MaxFlightSeconds = 8f;
        public const float DefaultPower = 0.6f;
        /// <summary>Support: the cannon works while at least this many of its roof tiles are intact and attached.</summary>
        public const int MinSupportTiles = 3;
        /// <summary>2026-12-12: the cannon stands on a 3 x 3 m platform of slabs, 1 m high (its feet = the slabs' bottom).</summary>
        public const float SlabHeight = 1f, SlabHalf = 1.5f;
        /// <summary>2026-12-12: losing its support the cannon falls to the next floor below (at most this far) and works there.</summary>
        public const float MaxFall = 90f, VoidY = -30f;

        public struct Spot
        {
            public Team Team;
            public Vector3 Feet;
            public float RestYaw;
            public bool Front;
            public string Name;
            /// <summary>Where the occupant is put when it leaves: between the cannon and the pyramid (always roof).</summary>
            public Vector3 Exit;
        }

        static Vector3 Mirror(Vector3 p) => new(-p.x, p.y, -146f - p.z);

        static Spot[] spots;
        /// <summary>The eight approved spots: 0-3 red (front right, front left, back right, back left), 4-7 the blue mirrors.</summary>
        public static Spot[] Spots
        {
            get
            {
                if (spots != null) return spots;
                var red = new (Vector3 feet, bool front, string name)[]
                {
                    (new Vector3(-8f, 29.5f, -18f), true, "delantero derecho"),
                    (new Vector3(8f, 29.5f, -18f), true, "delantero izquierdo"),
                    (new Vector3(-8f, 29.5f, 18f), false, "trasero derecho"),
                    (new Vector3(8f, 29.5f, 18f), false, "trasero izquierdo"),
                };
                spots = new Spot[Count];
                for (int i = 0; i < 4; i++)
                {
                    var r = red[i];
                    Vector3 exitRed = r.feet + new Vector3(0f, 0.05f, r.front ? 3f : -3f);   // towards the pyramid side of the terrace
                    spots[i] = new Spot { Team = Team.Red, Feet = r.feet, RestYaw = 180f, Front = r.front, Name = "rojo " + r.name, Exit = exitRed };
                    spots[i + 4] = new Spot { Team = Team.Blue, Feet = Mirror(r.feet), RestYaw = 0f, Front = r.front, Name = "azul " + r.name, Exit = Mirror(exitRed) };
                }
                return spots;
            }
        }

        public static float ClampElevation(float e) => Mathf.Clamp(e, MinElevation, MaxElevation);
        public static float ClampPower(float p) => Mathf.Clamp01(p);
        public static float Speed(float power01) => Mathf.Lerp(MinSpeed, MaxSpeed, ClampPower(power01));

        /// <summary>Unit direction of the barrel: yaw (degrees, 0 = +Z) and elevation (degrees above the horizon).</summary>
        public static Vector3 Direction(float yaw, float elevation) => Quaternion.Euler(-ClampElevation(elevation), yaw, 0f) * Vector3.forward;

        public static Vector3 Pivot(Vector3 feet) => feet + Vector3.up * (SlabHeight + PivotHeight);
        /// <summary>Top of the slabs (where the cannon itself and its occupant stand).</summary>
        public static Vector3 Mount(Vector3 feet) => feet + Vector3.up * SlabHeight;
        public static Vector3 Muzzle(Vector3 feet, float yaw, float elevation) => Pivot(feet) + Direction(yaw, elevation) * BarrelLength;

        /// <summary>Start of the flight: the capsule centre, just beyond the muzzle.</summary>
        public static Vector3 LaunchCentre(Vector3 feet, float yaw, float elevation) => Muzzle(feet, yaw, elevation) + Direction(yaw, elevation) * LaunchClearance;

        public static Vector3 Velocity(float yaw, float elevation, float power01) => Direction(yaw, elevation) * Speed(power01);

        /// <summary>Capsule centre at time t of a flight (same formula for the preview and the flight).</summary>
        public static Vector3 Position(Vector3 start, Vector3 velocity, float gravity, float t) => start + velocity * t + 0.5f * gravity * t * t * Vector3.down;

        /// <summary>Velocity at time t of a flight.</summary>
        public static Vector3 VelocityAt(Vector3 velocity, float gravity, float t) => velocity + Vector3.down * gravity * t;

        /// <summary>Horizontal range on level ground (to the launch height), for the HUD.</summary>
        public static float FlatRange(float elevation, float power01, float gravity)
        {
            float v = Speed(power01), a = ClampElevation(elevation) * Mathf.Deg2Rad;
            return v * v * Mathf.Sin(2f * a) / Mathf.Max(0.01f, gravity);
        }

        public static bool SupportValid(int intactTiles) => intactTiles >= MinSupportTiles;
        /// <summary>
        /// 2026-12-12: support at any place: no destructible tiles under it (island, bridge stone) = always valid; otherwise
        /// at least half of the tiles found there (and never more than 3 needed: the roof spot has 6).
        /// </summary>
        public static bool SupportValid(int intactTiles, int tilesFound) => tilesFound <= 0 || intactTiles >= Mathf.Min(MinSupportTiles, (tilesFound + 1) / 2);
        /// <summary>Seconds a cannon takes to fall <paramref name="height"/> metres (same gravity as the players).</summary>
        public static float FallSeconds(float height) => Mathf.Max(0.35f, Mathf.Sqrt(2f * Mathf.Max(0f, height) / 20f));

        /// <summary>Why a player may not enter cannon <paramref name="index"/> (null = it may).</summary>
        public static string EnterBlocker(int index, Team playerTeam, bool alive, bool matchRunning, bool disabled, bool occupied, bool alreadyInOne, float horizontalDistance, float range)
        {
            if (index < 0 || index >= Count) return "Ese canon no existe.";
            if (!matchRunning) return "La partida no esta en curso.";
            if (!alive) return "Estas eliminado.";
            if (Spots[index].Team != playerTeam) return "Es un canon del equipo enemigo.";
            if (disabled) return "Este canon esta inutilizado.";
            if (occupied) return "Este canon ya esta ocupado.";
            if (alreadyInOne) return "Ya estas en un canon.";
            if (horizontalDistance > range) return "Estas demasiado lejos.";
            return null;
        }

        /// <summary>Why the occupant may not fire now (null = it may).</summary>
        public static string FireBlocker(bool isOccupant, bool alive, bool matchRunning, bool disabled, double now, double cooldownEnd)
        {
            if (!isOccupant) return "No estas en este canon.";
            if (!matchRunning) return "La partida no esta en curso.";
            if (!alive) return "Estas eliminado.";
            if (disabled) return "Este canon esta inutilizado.";
            if (now < cooldownEnd) return "El canon se esta recargando.";
            return null;
        }
    }
}
