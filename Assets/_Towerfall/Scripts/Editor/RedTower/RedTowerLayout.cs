using System.Collections.Generic;
using UnityEngine;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// One piece of the red test tower in LOCAL tower coordinates: the lower floors occupy
    /// x/z 0..40, the upper floors x/z -3..43, y = 0 is the top of the lab ground.
    /// </summary>
    public struct TowerPiece
    {
        public string Prefab;    // key in RedTowerParts
        public string Name;      // "B_{Kind}_{id}" (structural) or "P_{Kind}_{id}" (decoration)
        public string Group;     // hierarchy path under Red_Island, e.g. "Red_Tower/Floor_1/Walls"
        public Vector3 Min;      // world-aligned bounds (after yaw)
        public Vector3 Size;
        public float Yaw;        // 0 or 90 (90 swaps the prefab's x and z)
        public bool Structural;
        public int Floor;        // 1..6, 7 = roof, 0 = ground
        public float LightRange; // > 0: gets a point light
        public float LightIntensity;
        public Vector3 Center => Min + Size * 0.5f;
    }

    /// <summary>Prefab catalogue of the red tower: key -> size along the prefab's own axes (yaw 0).</summary>
    public static class RedTowerParts
    {
        /// <summary>Size multiplier of the top flag (visible from the other tower, like the reference).</summary>
        public const float FlagScale = 1.8f;

        public static readonly Dictionary<string, Vector3> Sizes = new()
        {
            // structural (aligned to the 1 x 0.5 x 1 destruction grid)
            ["WallA"] = new Vector3(2f, 2f, 1f),      // wall block 2 long x 2 high x 1 thick
            ["WallB"] = new Vector3(2f, 2f, 1f),
            ["WallC"] = new Vector3(2f, 2f, 1f),
            ["WallD"] = new Vector3(2f, 2f, 1f),
            ["WallHalf"] = new Vector3(2f, 1f, 1f),   // complement course (upper floors, parapet)
            ["FloorA"] = new Vector3(2f, 0.5f, 2f),   // floor slab 2 x 0.5 x 2
            ["FloorB"] = new Vector3(2f, 0.5f, 2f),
            ["FloorDark"] = new Vector3(2f, 0.5f, 2f),      // floors 5-6 and roof terrace
            ["FloorBorder"] = new Vector3(2f, 0.5f, 2f),    // floors 5-6 ornamental border ring
            ["Column"] = new Vector3(2f, 2f, 2f),
            ["ColumnHalf"] = new Vector3(2f, 1f, 2f),
            ["ColumnBase"] = new Vector3(2f, 2f, 2f),       // lowest column block (team band)
            ["ColumnRed"] = new Vector3(2f, 1f, 2f),        // turret cap (team colour)
            ["Cornice"] = new Vector3(2f, 0.5f, 1f),
            ["Plinth"] = new Vector3(2f, 1f, 1f),
            ["StairStep4"] = new Vector3(1f, 0.5f, 4f),     // stair step: 1 deep x 0.5 rise x 4 wide
            ["Bearing"] = new Vector3(2f, 0.5f, 2f),        // bridge bearing floor (0.5 below the floor 6 surface)
            ["BearingStrip"] = new Vector3(2f, 0.5f, 1f),   // bridge bearing floor, strip against the facade wall
            ["RoofBlock"] = new Vector3(2f, 1.5f, 2f),     // stepped pyramid roof
            ["RoofBlockRed"] = new Vector3(2f, 1.5f, 2f),
            ["RoofBlockGold"] = new Vector3(2f, 1.5f, 2f),  // pyramid tip
            ["Balcony"] = new Vector3(2f, 0.5f, 2f),
            ["Balustrade"] = new Vector3(2f, 1f, 1f),
            ["BalustradeEnd"] = new Vector3(1f, 1f, 1f),
            ["IslandTop"] = new Vector3(2f, 1f, 2f),
            ["IslandRock1"] = new Vector3(2f, 1f, 2f),
            ["IslandRock2"] = new Vector3(2f, 2f, 2f),
            ["IslandRock4"] = new Vector3(2f, 4f, 2f),
            ["AnchorRock"] = new Vector3(2f, 1f, 2f),
            // decorations (leaves of the structural graph)
            ["Glass"] = new Vector3(2f, 2f, 0.1f),
            ["StainedGlass"] = new Vector3(2f, 2f, 0.1f),
            ["Arch"] = new Vector3(2f, 1f, 0.25f),
            ["Corbel"] = new Vector3(1f, 1.5f, 3f),
            ["Capital"] = new Vector3(2.6f, 0.35f, 2.6f),
            ["Banner"] = new Vector3(1.6f, 2.8f, 0.1f),     // red banner (textured)
            ["Torch"] = new Vector3(0.25f, 0.67f, 0.25f),   // existing Torch prefab (collider size)
            ["Flame"] = new Vector3(0.6f, 1.2f, 0.6f),
            ["Ladder"] = new Vector3(5.5f, 5.5f, 2f),       // 11 rungs x (0.5 run, 0.5 rise), 2 wide
            ["Flag"] = new Vector3(5f, 6.4f, 0.5f) * FlagScale,   // pole + swallowtail pennant (pole at local x -2.25 x FlagScale)
        };

        /// <summary>Kind token used in piece names (BlockMaterialTable key).</summary>
        public static string Kind(string prefab) => prefab switch
        {
            "StairStep4" => "StairStep",       // keeps the existing stair-flight linking ("B_StairStep_f{f}_k{k}_z{z}")
            // Visual variants keep the kind (health/density class) of the piece they replace, so
            // names, health and every structural rule stay exactly as before the colour pass.
            "WallD" => "WallC",
            "FloorDark" => "FloorB",
            "Bearing" or "BearingStrip" => "FloorB",   // structural floor, same health class as the slabs
            "FloorBorder" => "FloorA",
            "ColumnBase" => "Column",
            "ColumnRed" => "ColumnHalf",
            "RoofBlockGold" => "RoofBlockRed",
            "AnchorRock" => "Rock",            // anchors are detected by the existing Rock/_Terrain rule
            "IslandRock1" or "IslandRock2" or "IslandRock4" => "IslandRock",
            _ => prefab
        };
    }

    /// <summary>
    /// Deterministic description of the red test tower (six floors). Pure data: the lab builder
    /// instantiates it, the verifier and the tests read the resulting scene.
    ///
    /// Vertical layout (y of the lab ground top = 0):
    ///   floor n (1..4): slab 4.5(n-1) .. +0.5, clear height 4, walls 2 x 2-high courses
    ///   floor 5: slab 18..18.5, floor 6: slab 23.5..24 (46 x 46), clear height 5,
    ///            walls = 1-high sill course + 2 x 2-high courses
    ///   roof slab 29..29.5, stepped pyramid to 32.5, flag to ~34.7
    /// </summary>
    public static class RedTowerLayout
    {
        public const int LowerMin = 0, LowerSize = 40;      // floors 1-4
        public const int UpperMin = -3, UpperSize = 46;     // floors 5-6 (3 units of overhang per side)
        public const float SlabThickness = 0.5f;
        public const float LowerClear = 4f, UpperClear = 5f;
        public const float RoofSlabBottom = 29f;
        public const float RoofTop = 47.5f;          // pyramid tip: 29.5 + 12 layers x 1.5
        public const int RoofLayers = 12, RoofBase = 24;
        public const float StepHeight = 0.5f;
        public const int Floors = 6;

        // Floating island (local): top = tower base with plinth, x/z -1..41, 21 x 21 columns of 2 x 2.
        public const int IslandMin = -1, IslandCells = 21;
        const int AnchorCell = 19;   // anchor core in the columns x/z 19..23

        public static float SlabBottom(int floor) => floor <= 4 ? 4.5f * (floor - 1) : floor == 5 ? 18f : 23.5f;
        public static float FloorTop(int floor) => SlabBottom(floor) + SlabThickness;
        public static float Clear(int floor) => floor <= 4 ? LowerClear : UpperClear;
        public static int FootMin(int floor) => floor <= 4 ? LowerMin : UpperMin;
        public static int FootSize(int floor) => floor <= 4 ? LowerSize : UpperSize;

        /// <summary>
        /// Stair flight from floor f to f + 1: 4 wide along z (Z0..Z0+4), steps go along x in
        /// direction Dir (+1: step k at X0+k..X0+k+1; -1: step k at X0-k-1..X0-k).
        /// </summary>
        public struct Flight { public int From, X0, Z0, Steps, Dir; }

        public const int StairWidth = 4;

        // Two flights per room in opposite corners. Consecutive floors swap corners so a flight never
        // stands on the hole of the flight below. Holes in the 46 x 46 slabs (floors 5, 6) use the
        // odd tile grid, holes in the 40 x 40 slabs the even grid.
        public static readonly Flight[] Flights =
        {
            new() { From = 1, X0 = 4,  Z0 = 2,  Steps = 8, Dir = +1 },    // front-left  -> +x
            new() { From = 1, X0 = 36, Z0 = 34, Steps = 8, Dir = -1 },    // back-right  -> -x
            new() { From = 2, X0 = 36, Z0 = 2,  Steps = 8, Dir = -1 },    // front-right -> -x
            new() { From = 2, X0 = 4,  Z0 = 34, Steps = 8, Dir = +1 },    // back-left   -> +x
            new() { From = 3, X0 = 4,  Z0 = 2,  Steps = 8, Dir = +1 },
            new() { From = 3, X0 = 36, Z0 = 34, Steps = 8, Dir = -1 },
            new() { From = 4, X0 = 37, Z0 = 3,  Steps = 8, Dir = -1 },    // arrive on the 46 x 46 slab (odd grid)
            new() { From = 4, X0 = 3,  Z0 = 33, Steps = 8, Dir = +1 },
            new() { From = 5, X0 = 1,  Z0 = -1, Steps = 10, Dir = +1 },   // rise 5.5: 10 steps + slab edge
            new() { From = 5, X0 = 39, Z0 = 37, Steps = 10, Dir = -1 },
        };

        /// <summary>Hole in the slab ABOVE a flight (x range, z range): head room + arrival.</summary>
        public static (int x0, int x1, int z0, int z1) StairHole(Flight f)
        {
            int start = f.Steps == 8 ? 2 : 4;      // steps under the remaining slab keep >= 3.0 of head room
            return f.Dir > 0
                ? (f.X0 + start, f.X0 + f.Steps, f.Z0, f.Z0 + StairWidth)
                : (f.X0 - f.Steps, f.X0 - start, f.Z0, f.Z0 + StairWidth);
        }

        // Upper-floor windows: centres along the wall run.
        static readonly int[] WindowCentersX = { 2, 8, 14, 26, 32, 38 };   // front/back runs (odd piece starts)
        static readonly int[] WindowCentersZ = { 3, 9, 15, 25, 31, 37 };   // side runs (even piece starts)
        const int Floor6DoorX = 19;   // front wall piece 19..21 -> balcony door (floor 6)
        const int Floor5DoorZ = 20;   // outer side wall piece 20..22 -> balcony door (floor 5)

        static readonly int[] LowerColumns = { 9, 29 };
        static readonly int[] UpperColumns = { 7, 19, 31 };

        /// <summary>
        /// The same tower for another team. Red is exactly <see cref="Build()"/>. Other teams get their
        /// own hierarchy prefix ("Blue_Tower/...", "Blue_Terrain") and neutral kind names where the red
        /// tower's kind carries the colour: RoofBlockRed (and RoofBlockGold, which maps to it) become
        /// RoofBlock - the same health and density (110 / 2.4) in the material table, so nothing
        /// changes for the destruction system. Ids stay unique (layer + coordinates).
        /// </summary>
        public static List<TowerPiece> Build(Towerfall.Gameplay.Team team) => Build(team, false);

        /// <summary>
        /// <paramref name="bridgeEnds"/> (TwinTowers_Lab only): floor 6 receives the end of the central
        /// bridge on its main facade - see <see cref="ApplyBridgeEnd"/>.
        /// </summary>
        public static List<TowerPiece> Build(Towerfall.Gameplay.Team team, bool bridgeEnds)
        {
            var list = Build();
            if (bridgeEnds) ApplyBridgeEnd(list);
            if (team == Towerfall.Gameplay.Team.Red) return list;
            string prefix = team.ToString();
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p.Group.StartsWith("Red_")) p.Group = prefix + "_" + p.Group.Substring(4);
                if (p.Name.StartsWith("B_RoofBlockRed_")) p.Name = "B_RoofBlock_" + p.Name.Substring("B_RoofBlockRed_".Length);
                list[i] = p;
            }
            return list;
        }

        public static List<TowerPiece> Build()
        {
            var list = new List<TowerPiece>(6000);
            BuildIsland(list);
            for (int f = 1; f <= Floors; f++)
            {
                BuildSlab(list, f);
                BuildWalls(list, f);
                BuildColumns(list, f);
            }
            BuildStairs(list);
            BuildTrim(list);
            BuildBalconies(list);
            BuildRoofAccess(list);
            BuildRoof(list);
            BuildDecor(list);
            return list;
        }

        // ------------------------------------------------------------ bridge end

        // Floor 6 main facade, centre: door widened to 6 (local x 17..23), the bridge end (0.5 thick,
        // top flush with the floor at 24) enters through it and goes 3 units into the room
        // (local z -3..1: 1 unit through the wall + 3 inside).
        public const int BridgeX0 = 17, BridgeX1 = 23, BridgeZ0 = -3, BridgeZ1 = 1;
        public const float BridgeBearingTop = 23.5f;   // = floor 6 surface (24) - bridge end thickness (0.5)

        /// <summary>
        /// Prepares floor 6 to receive the bridge end, so the end RESTS DIRECTLY ON STRUCTURAL FLOOR
        /// with its top flush with the room floor:
        /// - removes the front balcony (platform, railings, flames) that is in the bridge's way;
        /// - widens the front door to 6 (removes the 2 lower courses at x 17..19 and 21..23; the upper
        ///   course stays as the lintel);
        /// - replaces the 6 floor-6 slab tiles under the end (x 17..23, z -3..1) with a bearing floor
        ///   0.5 lower (y 23..23.5) inside the room (z -2..1). In the doorway (z -3..-2) the end rests on
        ///   the top of the floor-5 facade wall (y 23.5), which the bearing floor is also joined to.
        /// </summary>
        static void ApplyBridgeEnd(List<TowerPiece> list)
        {
            list.RemoveAll(p =>
                p.Group == "Red_Tower/Floor_6/Balconies" ||
                (p.Group == "Red_Tower/Floor_6/Walls" && p.Min.z == UpperMin && p.Min.y < FloorTop(6) + 3f
                    && p.Min.x >= BridgeX0 && p.Min.x + 2f <= BridgeX1) ||
                (p.Group == "Red_Tower/Floor_6/Floor" && p.Min.x >= BridgeX0 && p.Min.x + 2f <= BridgeX1
                    && p.Min.z >= BridgeZ0 && p.Min.z + 2f <= BridgeZ1));
            float y = BridgeBearingTop - SlabThickness;   // 23.0
            for (int x = BridgeX0; x < BridgeX1; x += 2)
            {
                Block(list, "BearingStrip", $"bearing_{x}_{UpperMin + 1}", "Red_Tower/Floor_6/Floor", new Vector3(x, y, UpperMin + 1), 0, 0f, 6);
                Block(list, "Bearing", $"bearing_{x}_{UpperMin + 2}", "Red_Tower/Floor_6/Floor", new Vector3(x, y, UpperMin + 2), 0, 0f, 6);
            }
        }

        // ---------------------------------------------------------------- island

        /// <summary>
        /// Floating island under the tower (like the reference): its top is exactly the tower base
        /// with its plinth (local -1..41, no free ground around the structure), and below it hangs
        /// an inverted, jagged rock cone made of 2 x 2 columns of different depths with a few
        /// stalactites. Each column = 1-high top block + stacked 4/2/1-high rock blocks.
        /// The anchor core (existing rule: Rock pieces named x/z 5..6, y -4..-8 under *_Terrain)
        /// sits inside the four central columns, 1..6 below the top.
        /// </summary>
        static void BuildIsland(List<TowerPiece> list)
        {
            const string group = "Red_Terrain";
            for (int i = 0; i < IslandCells; i++)
            for (int j = 0; j < IslandCells; j++)
            {
                int x = IslandMin + 2 * i, z = IslandMin + 2 * j;
                int depth = IslandDepth(x, z);
                Block(list, "IslandTop", $"{x}_{z}", group, new Vector3(x, -1f, z), 0, 0f);

                float y = -1f;   // top of the rock below the top block
                bool anchor = (x == AnchorCell || x == AnchorCell + 2) && (z == AnchorCell || z == AnchorCell + 2);
                if (anchor)
                {
                    int ax = x == AnchorCell ? 5 : 6, az = z == AnchorCell ? 5 : 6;
                    for (int ay = -4; ay >= -8; ay--)
                    {
                        Block(list, "AnchorRock", $"{ax}_{ay}_{az}", group, new Vector3(x, y - 1f, z), 0, 0f);
                        y -= 1f;
                    }
                }

                int k = 0;
                foreach (int h in new[] { 4, 2, 1 })
                    while (y - h >= -depth)
                    {
                        Block(list, "IslandRock" + h, $"{x}_{z}_{k++}", group, new Vector3(x, y - h, z), 0, 0f);
                        y -= h;
                    }
            }
        }

        /// <summary>Total depth of an island column below the top surface (y = 0).</summary>
        public static int IslandDepth(int x, int z)
        {
            float cx = x + 1 - 20f, cz = z + 1 - 20f;   // column centre relative to the tower centre
            float cheb = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz)) / 21f;
            float eucl = Mathf.Sqrt(cx * cx + cz * cz) / 21f;
            float r = Mathf.Clamp01(0.55f * cheb + 0.45f * eucl);
            float d = 2f + 22f * Mathf.Pow(1f - r, 1.25f);
            d += Hash(x, 101, z) % 5 - 1;                                   // jagged underside: -1..+3
            if (r < 0.85f && Hash(x, 202, z) % 9 == 0) d += 3 + Hash(x, 303, z) % 6;   // stalactites
            int depth = Mathf.Max(2, Mathf.RoundToInt(d));
            bool anchor = (x == AnchorCell || x == AnchorCell + 2) && (z == AnchorCell || z == AnchorCell + 2);
            return anchor ? Mathf.Max(depth, 8) : depth;
        }

        // ----------------------------------------------------------------- slabs

        static void BuildSlab(List<TowerPiece> list, int floor)
        {
            int min = FootMin(floor), n = FootSize(floor) / 2;
            float y = SlabBottom(floor);
            var holes = new List<(int x0, int x1, int z0, int z1)>();
            foreach (var fl in Flights) if (fl.From == floor - 1) holes.Add(StairHole(fl));

            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                int x = min + 2 * i, z = min + 2 * j;
                bool inHole = false;
                foreach (var (hx0, hx1, hz0, hz1) in holes)
                    if (x >= hx0 && x + 2 <= hx1 && z >= hz0 && z + 2 <= hz1) inHole = true;
                if (inHole) continue;
                string key;
                if (floor <= 4) key = Hash(x, floor, z) % 3 == 0 ? "FloorB" : "FloorA";   // terracotta / sand checker
                else
                {
                    // Floors 5-6: dark slabs with an ornamental ring just inside the walls.
                    bool ring0 = i == 0 || j == 0 || i == n - 1 || j == n - 1;
                    bool ring1 = !ring0 && (i == 1 || j == 1 || i == n - 2 || j == n - 2);
                    key = ring1 ? "FloorBorder" : "FloorDark";
                }
                Block(list, key, $"f{floor}_{x}_{z}", $"Red_Tower/Floor_{floor}/Floor", new Vector3(x, y, z), 0, 0f, floor);
            }
        }

        // ----------------------------------------------------------------- walls

        /// <summary>
        /// Perimeter walls, 1 thick. Front/back runs (z faces) span the full width including the
        /// corners; side runs (x faces) fill the space between them.
        /// </summary>
        static void BuildWalls(List<TowerPiece> list, int floor)
        {
            int min = FootMin(floor), size = FootSize(floor), max = min + size;
            float y0 = FloorTop(floor);
            bool upper = floor >= 5;
            string group = $"Red_Tower/Floor_{floor}/Walls";

            // Courses: (bottom offset, height, prefab key or null = 2-high variant)
            var courses = upper
                ? new[] { (0f, 1f, "WallHalf"), (1f, 2f, (string)null), (3f, 2f, null) }
                : new[] { (0f, 2f, (string)null), (2f, 2f, null) };

            for (int c = 0; c < courses.Length; c++)
            {
                var (dy, h, fixedKey) = courses[c];
                float y = y0 + dy;

                // Front (z = min) and back (z = max - 1) runs along x.
                foreach (int zFace in new[] { min, max - 1 })
                {
                    bool front = zFace == min;
                    for (int x = min; x < max; x += 2)
                    {
                        int center = x + 1 - min;   // 1-based run position in the 40/46 run
                        if (!upper && floor == 1 && front && c <= 1 && x >= 18 && x < 22) continue;          // main entrance 4 x 4
                        if (upper && floor == 6 && front && c <= 1 && x == Floor6DoorX) continue;            // balcony door 2 x 3
                        if (upper && c == 1 && System.Array.IndexOf(WindowCentersX, x + 1) >= 0)
                        {
                            AddWindow(list, floor, new Vector3(x, y, zFace), alongX: true, outward: front ? -1 : 1);
                            continue;
                        }
                        string key = fixedKey ?? WallVariant(x, floor * 10 + c, zFace);
                        Block(list, key, $"f{floor}_c{c}_{x}_{zFace}", group, new Vector3(x, y, zFace), 0, h, floor, alongX: true);
                    }
                }

                // Sides (x = min, x = max - 1) along z, between the front and back runs.
                foreach (int xFace in new[] { min, max - 1 })
                {
                    bool outer = xFace == min;
                    for (int z = min + 1; z < max - 1; z += 2)
                    {
                        if (upper && floor == 5 && outer && c <= 1 && z == Floor5DoorZ) continue;            // balcony door 2 x 3
                        if (upper && c == 1 && System.Array.IndexOf(WindowCentersZ, z + 1) >= 0)
                        {
                            AddWindow(list, floor, new Vector3(xFace, y, z), alongX: false, outward: outer ? -1 : 1);
                            continue;
                        }
                        string key = fixedKey ?? WallVariant(xFace, floor * 10 + c, z);
                        Block(list, key, $"f{floor}_c{c}_{xFace}_{z}", group, new Vector3(xFace, y, z), 90, h, floor, alongX: false);
                    }
                }
            }
        }

        /// <summary>2 x 2 window in a wall course: glass pane in the wall plane + arch on the outer face.</summary>
        static void AddWindow(List<TowerPiece> list, int floor, Vector3 wallMin, bool alongX, int outward)
        {
            bool stained = floor == 6 || (alongX ? (int)wallMin.x : (int)wallMin.z) is >= 13 and <= 26;
            string key = stained ? "StainedGlass" : "Glass";
            string id = $"f{floor}_{(int)wallMin.x}_{(int)wallMin.z}";
            string group = $"Red_Tower/Floor_{floor}/Windows";

            // Pane: 0.1 thick, centred in the 1-thick wall.
            Vector3 paneMin = alongX ? wallMin + new Vector3(0f, 0f, 0.45f) : wallMin + new Vector3(0.45f, 0f, 0f);
            Vector3 paneSize = alongX ? new Vector3(2f, 2f, 0.1f) : new Vector3(0.1f, 2f, 2f);
            Leaf(list, key, id, group, paneMin, paneSize, alongX ? 0 : 90, floor);

            // Arch: upper half of the opening, flush with the outer face (0.25 proud).
            float outerFace = alongX ? (outward < 0 ? wallMin.z : wallMin.z + 1f) : (outward < 0 ? wallMin.x : wallMin.x + 1f);
            float archMin = outward < 0 ? outerFace - 0.25f : outerFace;
            Vector3 aMin = alongX ? new Vector3(wallMin.x, wallMin.y + 1f, archMin) : new Vector3(archMin, wallMin.y + 1f, wallMin.z);
            Vector3 aSize = alongX ? new Vector3(2f, 1f, 0.25f) : new Vector3(0.25f, 1f, 2f);
            float yaw = alongX ? (outward < 0 ? 0f : 180f) : (outward < 0 ? 90f : 270f);
            Leaf(list, "Arch", id, group, aMin, aSize, yaw, floor);
        }

        // --------------------------------------------------------------- columns

        static void BuildColumns(List<TowerPiece> list, int floor)
        {
            var at = floor <= 4 ? LowerColumns : UpperColumns;
            float y0 = FloorTop(floor);
            string group = $"Red_Tower/Floor_{floor}/Columns";
            foreach (int cx in at)
            foreach (int cz in at)
            {
                if (floor >= 5 && cx == 19 && cz == 19) continue;   // central hall (generator on floor 6)
                string id = $"f{floor}_{cx}_{cz}";
                Block(list, "ColumnBase", id + "_a", group, new Vector3(cx, y0, cz), 0, 0f, floor);
                Block(list, "Column", id + "_b", group, new Vector3(cx, y0 + 2f, cz), 0, 0f, floor);
                if (floor >= 5) Block(list, "ColumnHalf", id + "_c", group, new Vector3(cx, y0 + 4f, cz), 0, 0f, floor);
                float top = y0 + Clear(floor);
                Leaf(list, "Capital", id, group, new Vector3(cx - 0.3f, top - 0.35f, cz - 0.3f), RedTowerParts.Sizes["Capital"], 0, floor);
            }
        }

        // ---------------------------------------------------------------- stairs

        static void BuildStairs(List<TowerPiece> list)
        {
            foreach (var f in Flights)
            {
                float baseY = FloorTop(f.From);
                for (int k = 0; k < f.Steps; k++)
                {
                    // Name format required by StructureSceneScanner.LinkStairFlights: B_StairStep_f{f}_k{k}_z{z}.
                    list.Add(new TowerPiece
                    {
                        Prefab = "StairStep4", Name = $"B_StairStep_f{f.From}_k{k}_z{f.Z0}",
                        Group = $"Red_Tower/Floor_{f.From}/Stairs",
                        Min = new Vector3(f.Dir > 0 ? f.X0 + k : f.X0 - k - 1, baseY + k * StepHeight, f.Z0),
                        Size = new Vector3(1f, StepHeight, StairWidth), Structural = true, Floor = f.From
                    });
                }
            }
        }

        // ------------------------------------------------------------------ trim

        static void BuildTrim(List<TowerPiece> list)
        {
            // Plinth around the base (y 0..1), open in front of the entrance.
            Ring(list, "Plinth", "plinth", "Red_Tower/Floor_1/Trim", LowerMin - 1, LowerSize + 2, 0f, 1,
                 skip: (alongX, a, face) => alongX && face == LowerMin - 1 && a >= 17 && a < 23);

            // Cornice bands at the slab level between floors (like the reference): floors 2-4 and 6.
            foreach (int f in new[] { 2, 3, 4, 6 })
            {
                int min = FootMin(f) - 1, size = FootSize(f) + 2;
                // Floor 6: open where the front balcony leaves the slab (x 17..23).
                Ring(list, "Cornice", $"f{f}", $"Red_Tower/Floor_{f}/Trim", min, size, SlabBottom(f), f,
                     f == 6 ? (alongX, a, face) => alongX && face == min && a >= 16 && a < 24 : null);
            }

            // Corbels under the floor 5 overhang (leaves: hang from the floor 4 walls and the floor 5 slab).
            for (int a = 2; a <= 38; a += 4)
            {
                float y = SlabBottom(5) - 1.5f;
                string g = "Red_Tower/Floor_5/Trim";
                Leaf(list, "Corbel", $"front_{a}", g, new Vector3(a - 0.5f, y, -3f), new Vector3(1f, 1.5f, 3f), 0, 5);
                Leaf(list, "Corbel", $"back_{a}", g, new Vector3(a - 0.5f, y, 40f), new Vector3(1f, 1.5f, 3f), 180, 5);
                Leaf(list, "Corbel", $"outer_{a}", g, new Vector3(-3f, y, a - 0.5f), new Vector3(3f, 1.5f, 1f), 90, 5);
                Leaf(list, "Corbel", $"inner_{a}", g, new Vector3(40f, y, a - 0.5f), new Vector3(3f, 1.5f, 1f), 270, 5);
            }
        }

        /// <summary>Ring of 2-long, 1-thick pieces just outside a square footprint (min..min+size).</summary>
        static void Ring(List<TowerPiece> list, string key, string idPrefix, string group, int min, int size, float y, int floor,
                         System.Func<bool, int, int, bool> skip)
        {
            int max = min + size;
            float h = RedTowerParts.Sizes[key].y;
            foreach (int zFace in new[] { min, max - 1 })
                for (int x = min; x < max; x += 2)
                {
                    if (skip != null && skip(true, x, zFace)) continue;
                    Block(list, key, $"{idPrefix}_{x}_{zFace}", group, new Vector3(x, y, zFace), 0, h, floor, alongX: true);
                }
            foreach (int xFace in new[] { min, max - 1 })
                for (int z = min + 1; z < max - 1; z += 2)
                {
                    if (skip != null && skip(false, z, xFace)) continue;
                    Block(list, key, $"{idPrefix}_{xFace}_{z}", group, new Vector3(xFace, y, z), 90, h, floor, alongX: false);
                }
        }

        // ------------------------------------------------------------- balconies

        static void BuildBalconies(List<TowerPiece> list)
        {
            // Floor 6, front: platform x 17..23, z -7..-3 at slab level, door at x 19..21.
            {
                float y = SlabBottom(6);
                string g = "Red_Tower/Floor_6/Balconies";
                for (int x = 17; x < 23; x += 2)
                for (int z = -7; z < -3; z += 2)
                    Block(list, "Balcony", $"f6_{x}_{z}", g, new Vector3(x, y, z), 0, 0f, 6);
                float ry = y + SlabThickness;
                for (int x = 17; x < 23; x += 2)
                    Block(list, "Balustrade", $"f6_front_{x}", g, new Vector3(x, ry, -7f), 0, 1f, 6, alongX: true);
                foreach (int x in new[] { 17, 22 })
                {
                    Block(list, "Balustrade", $"f6_side_{x}", g, new Vector3(x, ry, -6f), 90, 1f, 6, alongX: false);
                    Block(list, "BalustradeEnd", $"f6_end_{x}", g, new Vector3(x, ry, -4f), 0, 1f, 6);
                }
            }

            // Floor 5, outer side: platform x -7..-3, z 17..23, door at z 20..22.
            {
                float y = SlabBottom(5);
                string g = "Red_Tower/Floor_5/Balconies";
                for (int x = -7; x < -3; x += 2)
                for (int z = 17; z < 23; z += 2)
                    Block(list, "Balcony", $"f5_{x}_{z}", g, new Vector3(x, y, z), 0, 0f, 5);
                float ry = y + SlabThickness;
                for (int z = 17; z < 23; z += 2)
                    Block(list, "Balustrade", $"f5_outer_{z}", g, new Vector3(-7f, ry, z), 90, 1f, 5, alongX: false);
                foreach (int z in new[] { 17, 22 })
                {
                    Block(list, "Balustrade", $"f5_side_{z}", g, new Vector3(-6f, ry, z), 0, 1f, 5, alongX: true);
                    Block(list, "BalustradeEnd", $"f5_end_{z}", g, new Vector3(-4f, ry, z), 0, 1f, 5);
                }
            }
        }

        // ------------------------------------------------------------ roof access

        // Floor 6 -> roof terrace (replaces the generator crystal; the pyramid covers the centre, so
        // the access sits beside it, just outside the pyramid base 8..32):
        //   hatch in the roof slab x 33..37, z 21..23;
        //   ladder-style steep stair x 31.5..37, z 21..23 (11 rungs of 0.5 rise x 0.5 run,
        //     climbable with the existing Step Offset 0.55), last rung flush with the roof (29.5);
        //   new column x 35..37, z 23..25 from floor 6 to the roof slab, the ladder leans on it.
        /// <summary>
        /// Roof access: hatch in the roof slab, ladder bounds (MinX, Z0, 5.5 x 5.5 x 2) rising in
        /// direction Dir, and the column the ladder leans on. The second one is the first rotated
        /// 180 degrees about the tower centre (opposite corner).
        /// </summary>
        public struct Access { public int HatchX0, HatchX1, HatchZ0, HatchZ1, Dir, ColumnX, ColumnZ; public float LadderMinX; }

        public static readonly Access[] Accesses =
        {
            new() { HatchX0 = 33, HatchX1 = 37, HatchZ0 = 21, HatchZ1 = 23, Dir = +1, LadderMinX = 31.5f, ColumnX = 35, ColumnZ = 23 },
            new() { HatchX0 = 3,  HatchX1 = 7,  HatchZ0 = 17, HatchZ1 = 19, Dir = -1, LadderMinX = 3f,    ColumnX = 3,  ColumnZ = 15 },
        };
        public const int LadderRungs = 11;

        static void BuildRoofAccess(List<TowerPiece> list)
        {
            float y0 = FloorTop(6);
            string g = "Red_Tower/Floor_6/Columns";
            foreach (var a in Accesses)
            {
                string id = $"f6_access_{a.ColumnX}_{a.ColumnZ}";
                Block(list, "ColumnBase", id + "_a", g, new Vector3(a.ColumnX, y0, a.ColumnZ), 0, 0f, 6);
                Block(list, "Column", id + "_b", g, new Vector3(a.ColumnX, y0 + 2f, a.ColumnZ), 0, 0f, 6);
                Block(list, "ColumnHalf", id + "_c", g, new Vector3(a.ColumnX, y0 + 4f, a.ColumnZ), 0, 0f, 6);
                Leaf(list, "Capital", id, g, new Vector3(a.ColumnX - 0.3f, y0 + Clear(6) - 0.35f, a.ColumnZ - 0.3f),
                     RedTowerParts.Sizes["Capital"], 0, 6);

                // One decoration piece (rails, rungs, step colliders) hanging from the floor 6 slab,
                // the two columns beside it and the roof slab at the hatch edge.
                Leaf(list, "Ladder", $"roof_{a.HatchX0}_{a.HatchZ0}", "Red_Tower/Floor_6/Stairs",
                     new Vector3(a.LadderMinX, y0, a.HatchZ0), RedTowerParts.Sizes["Ladder"], a.Dir > 0 ? 0 : 180, 6);
            }
        }

        static bool InHatch(int x, int z)
        {
            foreach (var a in Accesses)
                if (x >= a.HatchX0 && x + 2 <= a.HatchX1 && z >= a.HatchZ0 && z + 2 <= a.HatchZ1) return true;
            return false;
        }

        // ------------------------------------------------------------------ roof

        static void BuildRoof(List<TowerPiece> list)
        {
            // Roof slab (ceiling of floor 6).
            for (int i = 0; i < UpperSize / 2; i++)
            for (int j = 0; j < UpperSize / 2; j++)
            {
                int x = UpperMin + 2 * i, z = UpperMin + 2 * j;
                if (InHatch(x, z)) continue;   // roof hatches
                Block(list, "FloorDark", $"roof_{x}_{z}", "Red_Tower/Roof/Slab",
                      new Vector3(x, RoofSlabBottom, z), 0, 0f, 7);
            }
            float top = RoofSlabBottom + SlabThickness;   // 29.5

            // Corner turrets (2 x 2 columns) with a red flame crystal on top.
            int lo = UpperMin, hi = UpperMin + UpperSize - 2;   // -3, 41
            foreach (var (tx, tz) in new[] { (lo, lo), (hi, lo), (lo, hi), (hi, hi) })
            {
                string id = $"{tx}_{tz}";
                Block(list, "Column", $"turret_{id}", "Red_Tower/Roof/Turrets", new Vector3(tx, top, tz), 0, 0f, 7);
                Block(list, "ColumnRed", $"turret_{id}", "Red_Tower/Roof/Turrets", new Vector3(tx, top + 2f, tz), 0, 0f, 7);
                Leaf(list, "Capital", $"turret_{id}", "Red_Tower/Roof/Turrets", new Vector3(tx - 0.3f, top + 2.65f, tz - 0.3f),
                     RedTowerParts.Sizes["Capital"], 0, 7);
                Leaf(list, "Flame", $"turret_{id}", "Red_Tower/Roof/Turrets", new Vector3(tx + 0.7f, top + 3f, tz + 0.7f),
                     RedTowerParts.Sizes["Flame"], 0, 7);
            }

            // Parapet between the turrets (1 high) with merlons on every other piece.
            int pMin = lo + 2, pMax = hi;   // -1 .. 41
            for (int a = pMin, n = 0; a < pMax; a += 2, n++)
            {
                foreach (int face in new[] { lo, hi + 1 })
                {
                    Block(list, "WallHalf", $"parapet_{a}_{face}", "Red_Tower/Roof/Parapet", new Vector3(a, top, face), 0, 1f, 7, alongX: true);
                    Block(list, "WallHalf", $"parapet_{face}_{a}", "Red_Tower/Roof/Parapet", new Vector3(face, top, a), 90, 1f, 7, alongX: false);
                    if (n % 2 == 0)
                    {
                        Block(list, "WallHalf", $"merlon_{a}_{face}", "Red_Tower/Roof/Parapet", new Vector3(a, top + 1f, face), 0, 1f, 7, alongX: true);
                        Block(list, "WallHalf", $"merlon_{face}_{a}", "Red_Tower/Roof/Parapet", new Vector3(face, top + 1f, a), 90, 1f, 7, alongX: false);
                    }
                }
            }

            // Tall stepped pyramid (like the reference): base 24 x 24 on the roof slab, 12 layers of
            // 1.5, each inset 1 per side, ending in a 2 x 2 spire at 47.5; the top 4 layers are red.
            // Hollow: each layer is a 2-wide ring that rests on the inner half of the ring below.
            for (int l = 0; l < RoofLayers; l++)
            {
                int w = RoofBase - 2 * l, m = 20 - w / 2;
                float y = top + l * 1.5f;
                // Gold tip, red top 4 layers, a red stripe every third layer below.
                string key = l == RoofLayers - 1 ? "RoofBlockGold"
                           : l >= RoofLayers - 4 || l % 3 == 2 ? "RoofBlockRed" : "RoofBlock";
                for (int x = m; x < m + w; x += 2)
                for (int z = m; z < m + w; z += 2)
                {
                    bool ring = x == m || z == m || x == m + w - 2 || z == m + w - 2;
                    if (!ring) continue;
                    Block(list, key, $"l{l}_{x}_{z}", "Red_Tower/Roof/Pyramid", new Vector3(x, y, z), 0, 0f, 7);
                }
            }

            // Large flag on the spire tip: the pole (local x -2.25) stands on the centre of the tip.
            var flag = RedTowerParts.Sizes["Flag"];
            float poleX = 2.25f * RedTowerParts.FlagScale;   // pole offset from the flag centre
            Leaf(list, "Flag", "top", "Red_Tower/Flag", new Vector3(20f + poleX - flag.x * 0.5f, RoofTop, 20f - flag.z * 0.5f), flag, 0, 7);
        }

        // ----------------------------------------------------------------- decor

        static void BuildDecor(List<TowerPiece> list)
        {
            // Long red banners on every face of floors 1-4 (two per face, like the reference).
            for (int f = 1; f <= 4; f++)
            {
                float cy = FloorTop(f) + 2f;
                string g = $"Red_Tower/Floor_{f}/Decor";
                foreach (int a in new[] { 12, 28 })
                {
                    Leaf(list, "Banner", $"f{f}_front_{a}", g, new Vector3(a - 0.8f, cy - 1.4f, -0.1f), new Vector3(1.6f, 2.8f, 0.1f), 0, f);
                    Leaf(list, "Banner", $"f{f}_back_{a}", g, new Vector3(a - 0.8f, cy - 1.4f, 40f), new Vector3(1.6f, 2.8f, 0.1f), 180, f);
                    Leaf(list, "Banner", $"f{f}_outer_{a}", g, new Vector3(-0.1f, cy - 1.4f, a - 0.8f), new Vector3(0.1f, 2.8f, 1.6f), 90, f);
                    Leaf(list, "Banner", $"f{f}_inner_{a}", g, new Vector3(40f, cy - 1.4f, a - 0.8f), new Vector3(0.1f, 2.8f, 1.6f), 270, f);
                }
            }

            // Torches. Interior ones carry the few point lights (one per floor).
            var torch = RedTowerParts.Sizes["Torch"];
            void Torch(string id, int floor, Vector3 wallPoint, float yaw, bool lit, string group = null)
            {
                list.Add(new TowerPiece
                {
                    Prefab = "Torch", Name = $"P_Torch_{id}", Group = group ?? $"Red_Tower/Floor_{floor}/Decor",
                    Min = wallPoint - torch * 0.5f, Size = torch, Yaw = yaw, Structural = false, Floor = floor,
                    LightRange = lit ? 12f : 0f, LightIntensity = lit ? 2.5f : 0f
                });
            }

            // Entrance (outside the front wall, beside the 4-wide door).
            Torch("door_l", 1, new Vector3(16.5f, 3f, -0.125f), 0f, true);
            Torch("door_r", 1, new Vector3(23.5f, 3f, -0.125f), 0f, true);
            // One lit torch per floor on the inner face of the back wall (yaw 180 faces into the room).
            for (int f = 1; f <= 6; f++)
            {
                int back = FootMin(f) + FootSize(f) - 1;
                Torch($"in_f{f}", f, new Vector3(20f, FloorTop(f) + 2.6f, back - 0.125f), 0f, true);
                // Two more on the inner faces of the side walls (z 12..14 is solid wall on every floor).
                int side0 = FootMin(f) + 1, side1 = FootMin(f) + FootSize(f) - 1;
                Torch($"in_f{f}_outer", f, new Vector3(side0 + 0.125f, FloorTop(f) + 2.6f, 13f), 270f, true);
                Torch($"in_f{f}_inner", f, new Vector3(side1 - 0.125f, FloorTop(f) + 2.6f, 27f), 90f, true);
            }
            // Unlit torches on the outer faces of the upper floors (between windows), like the reference.
            foreach (int f in new[] { 5, 6 })
            {
                float y = FloorTop(f) + 3.6f;
                foreach (int a in new[] { 5, 35 })
                {
                    Torch($"out_f{f}_front_{a}", f, new Vector3(a, y, UpperMin - 0.125f), 0f, false);
                    Torch($"out_f{f}_back_{a}", f, new Vector3(a, y, UpperMin + UpperSize + 0.125f), 180f, false);
                }
            }

            // Red flame crystals on the balcony railings.
            var flame = RedTowerParts.Sizes["Flame"];
            Leaf(list, "Flame", "balcony6_l", "Red_Tower/Floor_6/Balconies", new Vector3(17.2f, FloorTop(6) + 1f, -6.8f), flame, 0, 6);
            Leaf(list, "Flame", "balcony6_r", "Red_Tower/Floor_6/Balconies", new Vector3(22.2f, FloorTop(6) + 1f, -6.8f), flame, 0, 6);
            Leaf(list, "Flame", "balcony5_l", "Red_Tower/Floor_5/Balconies", new Vector3(-6.8f, FloorTop(5) + 1f, 17.2f), flame, 0, 5);
            Leaf(list, "Flame", "balcony5_r", "Red_Tower/Floor_5/Balconies", new Vector3(-6.8f, FloorTop(5) + 1f, 22.2f), flame, 0, 5);
        }

        // --------------------------------------------------------------- helpers

        static string WallVariant(int a, int b, int c)
        {
            // Four stone variants, deterministic: charcoal 30 %, violet 30 %, warm 25 %, deep 15 %.
            int h = Hash(a, b, c) % 20;
            return h < 6 ? "WallA" : h < 12 ? "WallB" : h < 17 ? "WallC" : "WallD";
        }

        /// <summary>
        /// Structural piece. For keys whose prefab is longer along x, alongX = false rotates it
        /// 90 degrees (size x and z swapped). height overrides nothing; it documents the course.
        /// </summary>
        static void Block(List<TowerPiece> list, string key, string id, string group, Vector3 min, float yaw, float height,
                          int floor = 0, bool alongX = true)
        {
            var s = RedTowerParts.Sizes[key];
            var size = yaw is 90f or 270f ? new Vector3(s.z, s.y, s.x) : s;
            list.Add(new TowerPiece
            {
                Prefab = key, Name = $"B_{RedTowerParts.Kind(key)}_{id}", Group = group,
                Min = min, Size = size, Yaw = yaw, Structural = true, Floor = floor
            });
        }

        static void Leaf(List<TowerPiece> list, string key, string id, string group, Vector3 min, Vector3 size, float yaw, int floor)
        {
            list.Add(new TowerPiece
            {
                Prefab = key, Name = $"P_{RedTowerParts.Kind(key)}_{id}", Group = group,
                Min = min, Size = size, Yaw = yaw, Structural = false, Floor = floor
            });
        }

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
