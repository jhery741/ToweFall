using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.EditorTools.MapBuilder
{
    public enum PieceKind
    {
        StoneA, StoneB, StoneC, StoneDark, Trim,
        Grass, Dirt, Rock, Path, Wood,
        SlabA, SlabB, SlabC, PillarCap,   // half-height (1 x 0.5 x 1) pieces
        StairStep, EntryStep,
        Banner, Torch, Bush, Crystal
    }

    public enum PieceGroup { Terrain, Tower, Generator, Platforms }

    /// <summary>
    /// One piece of a team's island, in LOCAL tower coordinates:
    /// the tower occupies x 0..12, y 0..16, z 0..12 (min corner at the origin).
    /// </summary>
    public struct PieceSpec
    {
        public PieceKind Kind;
        public PieceGroup Group;
        public int Floor;        // 1..4 for tower pieces, 0 otherwise
        public Vector3 Center;   // continuous local position of the piece center
        public float Yaw;        // degrees around Y
        public string Id;        // stable, unique id within one team
        public bool IsBlock;     // structural block (B_) vs decorative prop (P_)
        public bool HasLight;    // gets a point light (only a few, for the iGPU)
        public float LightRange;      // 0 = builder default
        public float LightIntensity;  // 0 = builder default
    }

    /// <summary>
    /// Deterministic description of ONE tower + island. The second tower is the
    /// mirror image of the same data (see TowerfallMapBuilder), so both teams and
    /// every client always get identical geometry and ids.
    /// </summary>
    public static class TowerLayout
    {
        public const int Size = 12;            // tower footprint (blocks)
        public const int Height = 16;          // total tower height
        public const int FloorHeight = 4;      // 4 floors x 4 units
        public const int IslandSize = 14;      // island footprint (blocks)
        public const int IslandMargin = 1;     // (14 - 12) / 2
        public const int IslandDepth = 8;      // layers below the surface
        public const int StepsPerFloor = 8;
        public const float StepHeight = 0.5f;

        // Bridge opening on the bridge-side wall (local x = 11), rooftop level.
        public const int BridgeZMin = 4, BridgeZMax = 7;

        public static List<PieceSpec> Build()
        {
            var list = new List<PieceSpec>(2500);
            BuildTower(list);
            BuildStairs(list);
            BuildGenerator(list);
            BuildPlatforms(list);
            BuildIsland(list);
            BuildDecor(list);
            return list;
        }

        // ------------------------------------------------------------------ tower

        static void BuildTower(List<PieceSpec> list)
        {
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Size; x++)
            for (int z = 0; z < Size; z++)
            {
                int floor = Mathf.Min(y / FloorHeight + 1, 4);
                int level = y % FloorHeight;
                bool perimeter = x == 0 || x == Size - 1 || z == 0 || z == Size - 1;
                bool corner = (x == 0 || x == Size - 1) && (z == 0 || z == Size - 1);

                if (perimeter)
                {
                    if (IsWallOpening(x, y, z)) continue;
                    if (y == Height - 1 && !corner && !IsMerlon(x, z)) continue; // crenels
                    bool trimBand = level == 0 && y > 0;
                    var kind = corner || trimBand ? PieceKind.StoneDark : StoneVariant(x, y, z);
                    AddBlock(list, kind, PieceGroup.Tower, floor, x, y, z);
                }
                else if (level == 0)
                {
                    // Floor slabs. Ground floor (y = 0) is a full block resting on the island.
                    // Slabs at y = 4, 8, 12 are half-height pieces in the UPPER half of their
                    // layer: walking surfaces stay at 5, 9, 13 and every floor gets 3.5 of
                    // clear height (ceiling at 4.5, 8.5, 12.5).
                    if (IsSlabHole(x, y, z)) continue;
                    if (y == 0) AddBlock(list, StoneVariant(x, y, z), PieceGroup.Tower, floor, x, y, z);
                    else AddHalf(list, SlabVariant(x, y, z), PieceGroup.Tower, floor, x, y, z, upper: true);
                }
                else if (floor == 3 && x >= 5 && x <= 6 && z >= 5 && z <= 6)
                {
                    // Central pillar of the combat floor (supports the generator).
                    AddBlock(list, PieceKind.StoneDark, PieceGroup.Tower, floor, x, y, z);
                    // Half-height cap (y 12..12.5) so the pillar still meets the rooftop slab.
                    if (level == FloorHeight - 1)
                        AddHalf(list, PieceKind.PillarCap, PieceGroup.Tower, floor, x, y + 1, z, upper: false,
                                id: $"cap_{x}_{z}");
                }
            }
        }

        /// <summary>Index along the wall, 0..11.</summary>
        static int WallIndex(int x, int z) => (x == 0 || x == Size - 1) ? z : x;

        static bool IsMerlon(int x, int z) => WallIndex(x, z) % 3 == 0;

        static bool IsWallOpening(int x, int y, int z)
        {
            int t = WallIndex(x, z);
            bool front = z == 0, outerSide = x == 0, bridgeSide = x == Size - 1;

            // Floor 1 - main entrance (2 wide x 3 high) on the front wall.
            if (front && y >= 1 && y <= 3 && (x == 5 || x == 6)) return true;
            // Floor 1 - small windows on the other walls.
            if (!front && y == 2 && (t == 3 || t == 8)) return true;

            // Floor 2 - arrow slits on every wall + door (2 wide x 3 high) to the defensive balcony.
            if (y == 6 && (t == 3 || t == 8)) return true;
            if (outerSide && y >= 5 && y <= 7 && (z == 5 || z == 6)) return true;

            // Floor 3 - wide combat windows (2 x 2) on every wall, with a 1-block sill (floor at 9).
            if ((y == 10 || y == 11) && (t == 2 || t == 3 || t == 8 || t == 9)) return true;

            // Floor 4 - rooftop opening to the bridge.
            if (bridgeSide && y >= 13 && z >= BridgeZMin && z <= BridgeZMax) return true;

            return false;
        }

        /// <summary>
        /// Holes in the slab above each staircase (head room + arrival). Only the first
        /// step of each flight stays under the slab, with 3.0 of head room.
        /// </summary>
        static bool IsSlabHole(int x, int y, int z)
        {
            switch (y)
            {
                case 4:  return z >= 9 && z <= 10 && x >= 3 && x <= 9;  // stair 1 (+x, back)
                case 8:  return z >= 1 && z <= 2  && x >= 2 && x <= 8;  // stair 2 (-x, front)
                case 12: return z >= 9 && z <= 10 && x >= 3 && x <= 9;  // stair 3 (+x, back)
                default: return false;
            }
        }

        // ----------------------------------------------------------------- stairs

        static void BuildStairs(List<PieceSpec> list)
        {
            for (int floor = 1; floor <= 3; floor++)
            {
                float baseY = (floor - 1) * FloorHeight + 1;      // top of this floor's slab
                bool reverse = floor == 2;                        // zig-zag like the reference
                int z0 = reverse ? 1 : 9;

                for (int k = 0; k < StepsPerFloor; k++)
                {
                    int x = reverse ? 9 - k : 2 + k;
                    float cy = baseY + k * StepHeight + StepHeight * 0.5f;
                    for (int z = z0; z <= z0 + 1; z++)
                    {
                        list.Add(new PieceSpec
                        {
                            Kind = PieceKind.StairStep, Group = PieceGroup.Tower, Floor = floor,
                            Center = new Vector3(x + 0.5f, cy, z + 0.5f),
                            Id = $"f{floor}_k{k}_z{z}", IsBlock = true
                        });
                    }
                }
            }

            // Entrance step outside the door (path at y -1..0, slab top at y 1).
            for (int x = 5; x <= 6; x++)
            {
                list.Add(new PieceSpec
                {
                    Kind = PieceKind.EntryStep, Group = PieceGroup.Tower, Floor = 1,
                    Center = new Vector3(x + 0.5f, StepHeight * 0.5f, -0.5f),
                    Id = $"entry_x{x}", IsBlock = true
                });
            }
        }

        // -------------------------------------------------------------- generator

        static void BuildGenerator(List<PieceSpec> list)
        {
            // 4x4 pedestal on the rooftop slab (top of slab = 13).
            for (int x = 4; x <= 7; x++)
            for (int z = 4; z <= 7; z++)
            {
                bool corner = (x == 4 || x == 7) && (z == 4 || z == 7);
                AddBlock(list, corner ? PieceKind.Trim : PieceKind.StoneDark,
                         PieceGroup.Generator, 4, x, 13, z);
            }

            // Crystal: 2 units tall, from y 14 to y 16 (total tower height stays 16).
            list.Add(new PieceSpec
            {
                Kind = PieceKind.Crystal, Group = PieceGroup.Generator, Floor = 4,
                Center = new Vector3(6f, 15f, 6f), Id = "crystal", IsBlock = false, HasLight = true
            });
        }

        // -------------------------------------------------------------- platforms

        static void BuildPlatforms(List<PieceSpec> list)
        {
            // Defensive balcony on floor 2, outer side (away from the bridge).
            for (int x = -2; x <= -1; x++)
            for (int z = 4; z <= 7; z++)
                AddBlock(list, PieceKind.Wood, PieceGroup.Platforms, 2, x, 4, z);

            // Low railing.
            for (int z = 4; z <= 7; z++)
                AddBlock(list, PieceKind.Wood, PieceGroup.Platforms, 2, -2, 5, z);
            AddBlock(list, PieceKind.Wood, PieceGroup.Platforms, 2, -1, 5, 4);
            AddBlock(list, PieceKind.Wood, PieceGroup.Platforms, 2, -1, 5, 7);
        }

        // ----------------------------------------------------------------- island

        static void BuildIsland(List<PieceSpec> list)
        {
            int min = -IslandMargin, max = Size - 1 + IslandMargin;   // -1 .. 12  (14 blocks)

            for (int d = 1; d <= IslandDepth; d++)
            {
                int y = -d;
                int inset = d <= 2 ? 0 : d - 2;
                int lo = min + inset, hi = max - inset;

                for (int x = lo; x <= hi; x++)
                for (int z = lo; z <= hi; z++)
                {
                    bool edge = x == lo || x == hi || z == lo || z == hi;
                    if (d >= 3 && edge && Hash(x, y, z) % 3 == 0) continue;   // voxel jitter

                    PieceKind kind;
                    if (d == 1)
                    {
                        bool ring = x == min || x == max || z == min || z == max;
                        bool path = z == min && (x == 5 || x == 6);
                        kind = path ? PieceKind.Path : ring ? PieceKind.Grass : PieceKind.Dirt;
                    }
                    else kind = d == 2 ? PieceKind.Dirt : PieceKind.Rock;

                    AddBlock(list, kind, PieceGroup.Terrain, 0, x, y, z);
                }
            }
        }

        // ------------------------------------------------------------------ decor

        static void BuildDecor(List<PieceSpec> list)
        {
            // Banners on the front and both side faces, floors 1-3.
            for (int floor = 1; floor <= 3; floor++)
            {
                float cy = (floor - 1) * FloorHeight + 2.5f;
                AddProp(list, PieceKind.Banner, floor, new Vector3(1f, cy, -0.05f), 0f, $"banner_front_l_f{floor}");
                AddProp(list, PieceKind.Banner, floor, new Vector3(11f, cy, -0.05f), 0f, $"banner_front_r_f{floor}");
                AddProp(list, PieceKind.Banner, floor, new Vector3(-0.05f, cy, 1f), 90f, $"banner_outer_l_f{floor}");
                AddProp(list, PieceKind.Banner, floor, new Vector3(-0.05f, cy, 11f), 90f, $"banner_outer_r_f{floor}");
                AddProp(list, PieceKind.Banner, floor, new Vector3(12.05f, cy, 1f), 90f, $"banner_bridge_l_f{floor}");
                AddProp(list, PieceKind.Banner, floor, new Vector3(12.05f, cy, 11f), 90f, $"banner_bridge_r_f{floor}");
            }

            // Lit torches beside the entrance.
            AddProp(list, PieceKind.Torch, 1, new Vector3(4.4f, 2.6f, -0.13f), 0f, "torch_door_l", light: true);
            AddProp(list, PieceKind.Torch, 1, new Vector3(7.6f, 2.6f, -0.13f), 0f, "torch_door_r", light: true);

            // Lit interior torches (one per habitable floor) on the wall facing each staircase.
            // The torch light points along its local -Z, so yaw 180 faces +Z (into the room).
            AddProp(list, PieceKind.Torch, 1, new Vector3(8.5f, 3.0f, 1.13f), 180f, "torch_in_f1",
                    light: true, range: 8f, intensity: 2f);
            AddProp(list, PieceKind.Torch, 2, new Vector3(5.5f, 7.0f, 10.87f), 0f, "torch_in_f2",
                    light: true, range: 8f, intensity: 2f);
            AddProp(list, PieceKind.Torch, 3, new Vector3(5.5f, 11.0f, 1.13f), 180f, "torch_in_f3",
                    light: true, range: 8f, intensity: 2f);

            // Emissive-only torches standing in the rooftop crenels.
            AddProp(list, PieceKind.Torch, 4, new Vector3(1.5f, 15.33f, 0.5f), 0f, "torch_roof_fl");
            AddProp(list, PieceKind.Torch, 4, new Vector3(10.5f, 15.33f, 0.5f), 0f, "torch_roof_fr");
            AddProp(list, PieceKind.Torch, 4, new Vector3(1.5f, 15.33f, 11.5f), 0f, "torch_roof_bl");
            AddProp(list, PieceKind.Torch, 4, new Vector3(10.5f, 15.33f, 11.5f), 0f, "torch_roof_br");

            // Small bushes on the island corners (no large trees: the island is 14x14).
            int min = -IslandMargin, max = Size - 1 + IslandMargin;
            foreach (var (x, z) in new[] { (min, min), (max, min), (min, max), (max, max) })
            {
                list.Add(new PieceSpec
                {
                    Kind = PieceKind.Bush, Group = PieceGroup.Terrain,
                    Center = new Vector3(x + 0.5f, 0.4f, z + 0.5f), Id = $"bush_{x}_{z}", IsBlock = false
                });
            }
        }

        // ---------------------------------------------------------------- helpers

        static void AddBlock(List<PieceSpec> list, PieceKind kind, PieceGroup group, int floor, int x, int y, int z)
        {
            list.Add(new PieceSpec
            {
                Kind = kind, Group = group, Floor = floor,
                Center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f),
                Id = $"{x}_{y}_{z}", IsBlock = true
            });
        }

        /// <summary>Half-height piece in the lower (y..y+0.5) or upper (y+0.5..y+1) half of a layer.</summary>
        static void AddHalf(List<PieceSpec> list, PieceKind kind, PieceGroup group, int floor,
                            int x, int y, int z, bool upper, string id = null)
        {
            list.Add(new PieceSpec
            {
                Kind = kind, Group = group, Floor = floor,
                Center = new Vector3(x + 0.5f, y + (upper ? 0.75f : 0.25f), z + 0.5f),
                Id = id ?? $"{x}_{y}_{z}", IsBlock = true
            });
        }

        static void AddProp(List<PieceSpec> list, PieceKind kind, int floor, Vector3 center, float yaw, string id,
                            bool light = false, float range = 0f, float intensity = 0f)
        {
            list.Add(new PieceSpec
            {
                Kind = kind, Group = PieceGroup.Tower, Floor = floor,
                Center = center, Yaw = yaw, Id = id, IsBlock = false, HasLight = light,
                LightRange = range, LightIntensity = intensity
            });
        }

        public static PieceKind StoneVariant(int x, int y, int z)
        {
            int h = Hash(x, y, z) % 10;
            return h < 6 ? PieceKind.StoneA : h < 9 ? PieceKind.StoneB : PieceKind.StoneC;
        }

        public static PieceKind SlabVariant(int x, int y, int z) => StoneVariant(x, y, z) switch
        {
            PieceKind.StoneA => PieceKind.SlabA,
            PieceKind.StoneB => PieceKind.SlabB,
            _ => PieceKind.SlabC
        };

        public static int Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 73856093 ^ y * 19349663 ^ z * 83492791;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return h & 0x7fffffff;
            }
        }
    }
}
