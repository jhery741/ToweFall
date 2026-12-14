using System;
using System.Collections.Generic;
using System.IO;
using Towerfall.EditorTools.MapBuilder;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// Materials, textures, meshes and modular prefabs of the red test tower. Everything lives in
    /// its own folders (Art/RedTower, Prefabs/RedTower); the map's existing assets are only read
    /// (Torch, Block_Cube, Crystal_Octahedron).
    /// </summary>
    public static class RedTowerAssets
    {
        public const string ArtDir = TowerfallMapAssets.Root + "/Art/RedTower";
        public const string MatDir = ArtDir + "/Materials";
        public const string TexDir = ArtDir + "/Textures";
        public const string MeshDir = ArtDir + "/Meshes";
        public const string PrefabDir = TowerfallMapAssets.Root + "/Prefabs/RedTower";

        // Definitive asset set (TwinTowers_Definitivo): own folders, every asset named TT_ (the original
        // RT_ assets are never rewritten while it is built). Toy plastic bricks: see EnsureAllDefinitive.
        public const string TTArtDir = TowerfallMapAssets.Root + "/Art/TwinTowersDefinitivo";
        public const string TTMatDir = TTArtDir + "/Materials";
        public const string TTTexDir = TTArtDir + "/Textures";
        public const string TTMeshDir = TTArtDir + "/Meshes";
        public const string TTPrefabDir = TowerfallMapAssets.Root + "/Prefabs/TwinTowersDefinitivo";
        public const string TTDataDir = "Assets/_Towerfall/Data/TwinTowersDefinitivo";

        static bool tt;   // the definitive (TT_) set is being built
        static string CurMatDir => tt ? TTMatDir : MatDir;
        static string CurTexDir => tt ? TTTexDir : TexDir;
        static string CurMeshDir => tt ? TTMeshDir : MeshDir;
        static string CurPrefabDir => tt ? TTPrefabDir : PrefabDir;

        /// <summary>Asset name in the set being built: identity for the original set, TT_ prefix for the definitive one.</summary>
        static string Map(string name)
        {
            if (!tt) return name;
            if (name.StartsWith("M_RT_")) return "M_TT_" + name.Substring(5);
            if (name.StartsWith("T_RT_")) return "T_TT_" + name.Substring(5);
            if (name.StartsWith("T_")) return "T_TT_" + name.Substring(2);
            if (name.StartsWith("RT_")) return "TT_" + name.Substring(3);
            return "TT_" + name;
        }

        /// <summary>
        /// Team colours. Everything else (stone, bronze, gold, wood, terracotta, island) is neutral
        /// and shared, so the blue tower only needs <see cref="Blue"/> to get its own accents.
        /// </summary>
        public sealed class TeamPalette
        {
            public string Name;                    // asset suffix: M_RT_{Name}_*, T_RT_{Name}_*
            public Color Primary, Dark, Bright, Secondary;
            public Color Glow;                     // emission of glass and roof tip
        }

        public static readonly TeamPalette Red = new()
        {
            Name = "Red",
            Primary = Hex(0xB3121F),   // crimson
            Dark = Hex(0x7A0E17),      // dark red
            Bright = Hex(0xE0202E),    // roof tip, banners
            Secondary = Hex(0xE86A1F), // orange (stained glass)
            Glow = new Color(2.2f, 0.28f, 0.14f),
        };

        /// <summary>Future blue tower: same materials, team colours swapped (not built yet).</summary>
        public static readonly TeamPalette Blue = new()
        {
            Name = "Blue",
            Primary = Hex(0x1F4FB3), Dark = Hex(0x0E2A7A), Bright = Hex(0x2E6BE0), Secondary = Hex(0x1FB8E8),
            Glow = new Color(0.25f, 0.9f, 2.4f),
        };

        // ---- neutral palette (approved): charcoal / violet stone, warm stone, bronze, gold, terracotta
        static readonly Color StoneCharcoal = Hex(0x4A4252), StoneViolet = Hex(0x574660), StoneWarm = Hex(0x6B5650),
                              StoneDeep = Hex(0x3A3442), Mortar = Hex(0x221D26), Basalt = Hex(0x302A35),
                              Sandstone = Hex(0x7A6656), SandLight = Hex(0x9C8670), Slate = Hex(0x2E2A33),
                              Gold = Hex(0xE2B54A), Bronze = Hex(0xA8722E), Terracotta = Hex(0x9C4A2F),
                              Sand = Hex(0xB89A72), Wood = Hex(0x6B2E1E);

        /// <summary>Team prefabs of non-red teams get a suffix (RT_Cornice_Blue); red keeps its original names.</summary>
        static readonly HashSet<string> TeamKeys = new()
        {
            "Cornice", "ColumnBase", "FloorBorder", "RoofBlockRed", "ColumnRed", "StainedGlass", "Banner", "Arch", "Flag", "Flame",
        };

        /// <summary>Neutral + red assets (original behaviour).</summary>
        public static Dictionary<string, GameObject> EnsureAll(int blockLayer, int generatorLayer) =>
            EnsureAll(blockLayer, generatorLayer, Red);

        public static Dictionary<string, GameObject> EnsureAll(int blockLayer, int generatorLayer, TeamPalette palette)
        {
            foreach (var d in new[] { MatDir, TexDir, MeshDir, PrefabDir }) EnsureFolder(d);

            var cube = AssetDatabase.LoadAssetAtPath<Mesh>(TowerfallMapAssets.MeshDir + "/Block_Cube.asset");
            var octa = AssetDatabase.LoadAssetAtPath<Mesh>(TowerfallMapAssets.MeshDir + "/Crystal_Octahedron.asset");
            if (cube == null || octa == null)
                throw new InvalidOperationException("Map meshes not found. Run Towerfall > Build Map once first.");
            var team = palette ?? Red;
            string sfx = team == Red ? "" : "_" + team.Name;
            string N(string key) => TeamKeys.Contains(key) ? key + sfx : key;

            // ================================================================ neutral (shared)
            // Stone: four variants. Muted red/terracotta accent bricks only in the warm and deep variants
            // (randomly placed, 40 % of walls), so they never form a regular pattern; thin gold veins.
            var accents = new[] { Hex(0x5E1218), Hex(0x7A3E2A) };   // muted dark red / terracotta
            var texWallA = Tex("T_Wall_A", Bricks(64, 4, 2, StoneCharcoal, Mortar, 11, null, 0f, Gold, 0.02f));
            var texWallB = Tex("T_Wall_B", Bricks(64, 4, 2, StoneViolet, Mortar, 23, null, 0f, Gold, 0.02f));
            var texWallC = Tex("T_Wall_C", Bricks(64, 4, 2, StoneWarm, Mortar, 37, accents, 0.16f, Gold, 0.02f));
            var texWallD = Tex("T_Wall_D", Bricks(64, 4, 2, StoneDeep, Hex(0x1A161D), 43, accents, 0.2f, Gold, 0.02f));
            var texHalf = Tex("T_Wall_Half", Bricks(64, 2, 2, StoneViolet, Mortar, 41, null, 0f, Gold, 0.02f));
            var texBasalt = Tex("T_Basalt", Banded(64, Basalt, Mortar, Bronze, top: true, bottom: false, rows: 1, seed: 53));
            var texBalustrade = Tex("T_Balustrade", Banded(64, SandLight, Hex(0x5E4E40), Bronze, top: true, bottom: false, rows: 1, seed: 57));
            var texColumn = Tex("T_Column", Bricks(64, 4, 1, Sandstone, Hex(0x4A3C32), 71, null, 0f, Gold, 0.015f));
            var texStair = Tex("T_Stair", Flagstones(32, Hex(0xB8A58C), Hex(0x6E5E4C), 79));
            var texFloorA = Tex("T_Floor", Checker(64, Terracotta, Sand, Hex(0x4A2A1E), 61));
            var texFloorB = Tex("T_Floor_B", Checker(64, Hex(0x8A3F28), Hex(0xA88A64), Hex(0x452619), 67));
            var texFloorDark = Tex("T_Floor_Dark", Flagstones(64, Hex(0x5A4E60), Hex(0x2C2532), 73));
            var texRoof = Tex("T_Roof", Bricks(32, 4, 2, Slate, Hex(0x131016), 83, null, 0f, Gold, 0f));
            var texGoldTex = Tex("T_Gold", Bricks(32, 4, 2, Gold, Bronze, 87, null, 0f, Gold, 0f));
            var texWood = Tex("T_Wood", Planks(32, Wood, Hex(0x3A160E)));
            var texGlass = Tex("T_Glass", Leaded(32, new Color(1f, 0.82f, 0.52f, 0.35f), new Color(0.85f, 0.65f, 0.25f, 1f), null, false));
            var texIsland = Tex("T_IslandRock", Bricks(64, 4, 2, new Color(0.24f, 0.17f, 0.27f), new Color(0.12f, 0.08f, 0.14f), 97));
            var texIslandTop = Tex("T_IslandTop", Bricks(64, 2, 2, new Color(0.33f, 0.27f, 0.36f), new Color(0.15f, 0.11f, 0.17f), 101));

            var mWallA = Mat("M_RT_Wall_A", texWallA);
            var mWallB = Mat("M_RT_Wall_B", texWallB);
            var mWallC = Mat("M_RT_Wall_C", texWallC);
            var mWallD = Mat("M_RT_Wall_D", texWallD);
            var mHalf = Mat("M_RT_Wall_Half", texHalf);
            var mBasalt = Mat("M_RT_Basalt", texBasalt);
            var mBalustrade = Mat("M_RT_Balustrade", texBalustrade);
            var mColumn = Mat("M_RT_Column", texColumn);
            var mStair = Mat("M_RT_Stair", texStair);
            var mFloorA = Mat("M_RT_Floor_A", texFloorA);
            var mFloorB = Mat("M_RT_Floor_B", texFloorB);
            var mFloorDark = Mat("M_RT_Floor_Dark", texFloorDark);
            var mRoof = Mat("M_RT_Roof", texRoof);
            var mRoofGold = Mat("M_RT_Roof_Gold", texGoldTex, smoothness: 0.55f, emission: new Color(0.30f, 0.20f, 0.05f));
            var mWood = Mat("M_RT_Wood", texWood, smoothness: 0.25f);
            var mGold = Mat("M_RT_Gold", null, Gold, smoothness: 0.6f, emission: new Color(0.18f, 0.12f, 0.03f));
            var mBronze = Mat("M_RT_Bronze", null, Bronze, smoothness: 0.45f);
            var mWhite = Mat("M_RT_White", null, new Color(0.95f, 0.93f, 0.90f), emission: new Color(0.15f, 0.15f, 0.15f));
            var mGlass = Mat("M_RT_Glass", texGlass, smoothness: 0.92f, transparent: true, emission: new Color(0.22f, 0.15f, 0.06f), emissionMap: true);
            var mIslandTop = Mat("M_RT_IslandTop", texIslandTop);
            // Island rock: the 2 x 2 brick texture keeps its scale on 1, 2 and 4 high blocks (side faces).
            var mIsland1 = Mat("M_RT_IslandRock_1", texIsland, tiling: new Vector2(1f, 0.5f));
            var mIsland2 = Mat("M_RT_IslandRock_2", texIsland);
            var mIsland4 = Mat("M_RT_IslandRock_4", texIsland, tiling: new Vector2(1f, 2f));

            // ================================================================ team accents
            string t = team.Name;
            var texCornice = Tex($"T_RT_{t}_Cornice", Banded(64, team.Dark, Hex(0x2A0508), Gold, top: true, bottom: true, rows: 1, seed: 59));
            var texColumnBase = Tex($"T_RT_{t}_ColumnBase", ColumnBase(64, Sandstone, Hex(0x4A3C32), team.Primary, Gold, 71));
            var texBorder = Tex($"T_RT_{t}_FloorBorder", Mosaic(64, Hex(0x2A2430), team.Primary, Gold));
            var texRoofTeam = Tex($"T_RT_{t}_Roof", Bricks(32, 4, 2, team.Bright, team.Dark, 89, null, 0f, Gold, 0f));
            var texArch = Tex($"T_RT_{t}_Arch", ArchVoussoirs(64, team.Primary, StoneDeep, Gold, Mortar));
            var texStained = Tex($"T_RT_{t}_StainedGlass", Leaded(32, WithAlpha(team.Primary, 0.82f), new Color(0.85f, 0.62f, 0.22f, 1f), WithAlpha(team.Secondary, 0.82f), true));
            var texBanner = Tex($"T_RT_{t}_Banner", Banner(32, 64, team.Primary, team.Dark, Gold));

            var mCornice = Mat($"M_RT_{t}_Cornice", texCornice, emission: Scale(team.Primary, 0.12f));
            var mColumnBase = Mat($"M_RT_{t}_ColumnBase", texColumnBase);
            var mBorder = Mat($"M_RT_{t}_FloorBorder", texBorder, smoothness: 0.3f);
            var mRoofTeam = Mat($"M_RT_{t}_Roof", texRoofTeam, emission: Scale(team.Primary, 0.35f));
            var mArch = Mat($"M_RT_{t}_Arch", texArch);
            var mTeamSolid = Mat($"M_RT_{t}_Accent", null, team.Primary, emission: Scale(team.Primary, 0.25f));
            // Stained glass: crimson + orange diamonds, gold leading. The emission map is the texture
            // itself, so the leading and the diamond pattern stay readable while the panes glow.
            var mStained = Mat($"M_RT_{t}_StainedGlass", texStained, smoothness: 0.85f, transparent: true,
                               emission: team.Glow, emissionMap: true);
            var mFlame = Mat($"M_RT_{t}_Flame", null, Color.Lerp(team.Bright, Color.white, 0.2f), smoothness: 0.8f,
                             emission: team.Glow * 2f);
            var mBanner = Mat($"M_RT_{t}_Banner", texBanner, emission: Scale(team.Primary, 0.15f));
            var mFlag = Mat($"M_RT_{t}_Flag", null, team.Primary, emission: Scale(team.Primary, 0.3f));
            var mSpawnerCore = Mat($"M_RT_{t}_SpawnerCore", null, team.Primary, smoothness: 0.8f, emission: team.Glow * 0.4f);   // red glow, not washed out by bloom

            var archMesh = SaveMesh("RT_Arch", BuildArch(16));

            // ================================================================ prefabs
            var p = new Dictionary<string, GameObject>();
            void Box(string key, Material[] mats, Mesh mesh = null, int? layer = null, bool shadows = true) =>
                p[key] = MeshPrefab("RT_" + N(key), mesh ?? cube, mats, RedTowerParts.Sizes[key], layer ?? blockLayer, shadows);

            Box("WallA", new[] { mWallA });
            Box("WallB", new[] { mWallB });
            Box("WallC", new[] { mWallC });
            Box("WallD", new[] { mWallD });
            Box("WallHalf", new[] { mHalf });
            Box("FloorA", new[] { mFloorA });
            Box("FloorB", new[] { mFloorB });
            Box("FloorDark", new[] { mFloorDark });
            Box("FloorBorder", new[] { mBorder });
            Box("Column", new[] { mColumn });
            Box("ColumnBase", new[] { mColumnBase });
            Box("ColumnHalf", new[] { mColumn });
            Box("ColumnRed", new[] { mTeamSolid });
            Box("Cornice", new[] { mCornice });
            Box("Plinth", new[] { mBasalt });
            Box("StairStep4", new[] { mStair });
            Box("Bearing", new[] { mFloorDark });
            Box("BearingStrip", new[] { mFloorDark });
            Box("RoofBlock", new[] { mRoof });
            Box("RoofBlockRed", new[] { mRoofTeam });
            Box("RoofBlockGold", new[] { mRoofGold });
            Box("Balcony", new[] { mWood });
            Box("Balustrade", new[] { mBalustrade });
            Box("BalustradeEnd", new[] { mBalustrade });
            Box("IslandTop", new[] { mIslandTop });
            Box("IslandRock1", new[] { mIsland1 });
            Box("IslandRock2", new[] { mIsland2 });
            Box("IslandRock4", new[] { mIsland4 });
            Box("AnchorRock", new[] { mIsland1 });
            Box("Glass", new[] { mGlass }, shadows: false);
            Box("StainedGlass", new[] { mStained }, shadows: false);
            Box("Capital", new[] { mBronze });
            Box("Banner", new[] { mBanner });
            p["Arch"] = MeshPrefab("RT_" + N("Arch"), archMesh, new[] { mArch }, Vector3.one, blockLayer, true);
            p["Corbel"] = CorbelPrefab(cube, mBasalt, blockLayer);
            p["Flag"] = FlagPrefab(cube, mWood, mFlag, mWhite, mGold, blockLayer, "RT_" + N("Flag"));
            p["Flame"] = MeshPrefab("RT_" + N("Flame"), octa, new[] { mFlame }, new Vector3(0.5f, 0.6f, 0.5f), blockLayer, false);
            p["Ladder"] = LadderPrefab(cube, mWood, blockLayer);
            if (!AssetDatabase.IsValidFolder("Assets/_Towerfall/Data/RedTower")) AssetDatabase.CreateFolder("Assets/_Towerfall/Data", "RedTower");
            p["Spawner"] = RedTowerSpawners.Prefab(PrefabDir, cube, mBasalt, mBronze, mFloorDark, mSpawnerCore,
                                                   team == Blue ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red,
                                                   generatorLayer, "Assets/_Towerfall/Data/RedTower/PM_Spawner.asset");

            // Existing map props, reused as they are.
            p["Torch"] = Load(TowerfallMapAssets.PropDir + "/Torch.prefab");

            AssetDatabase.SaveAssets();
            return p;
        }

        /// <summary>
        /// Central bridge (TwinTowers_Lab): dark stone material and box meshes whose UVs are in world
        /// units (one texture tile per 2 x 2 units on every face), so a 44-unit slab is not stretched.
        /// </summary>
        public static (Material material, Mesh span, Mesh end) EnsureBridgeAssets(Vector3 spanSize, Vector3 endSize)
        {
            foreach (var d in new[] { MatDir, TexDir, MeshDir }) EnsureFolder(d);
            var tex = Tex("T_Bridge", Flagstones(64, Hex(0x3E3644), Hex(0x1C181F), 113));
            var mat = Mat("M_RT_Bridge", tex, smoothness: 0.12f);
            var span = SaveMesh("RT_BridgeSpan", WorldUvBox(spanSize));
            var end = SaveMesh("RT_BridgeEnd", WorldUvBox(endSize));
            AssetDatabase.SaveAssets();
            return (mat, span, end);
        }

        // ================================================================ definitive set: toy plastic bricks

        /// <summary>
        /// The definitive (TT_) set for TwinTowers_Definitivo: the same prefab keys and sizes as the original
        /// set (plus 4 x 2 slabs and corner blocks), built as moulded plastic toy bricks. Walls, columns,
        /// cornices, plinth, balustrades and pyramid share ONE grey-scale atlas (staggered bricks with
        /// grooves and bevels on the vertical faces, round studs on the horizontal faces) tinted per
        /// material, on box meshes with real-size UVs (same brick size on every piece; 24 vertices, one
        /// material per piece, exactly like the original cubes). Floors and stairs are plastic tiles.
        /// The island reuses the ORIGINAL island prefabs (design and materials kept).
        /// </summary>
        public static Dictionary<string, GameObject> EnsureAllDefinitive(int blockLayer, int generatorLayer, TeamPalette palette)
        {
            tt = true;
            try { return EnsurePlastic(blockLayer, generatorLayer, palette ?? Red); }
            finally { tt = false; }
        }

        // Toy palette: four light/medium greys for the walls (mixed like a real brick build), sand corner
        // blocks and columns, tan balustrades, dark grey trims, yellow details; team colours unchanged.
        static readonly Color PWallA = Hex(0xA4A6AE), PWallB = Hex(0x8E8F99), PWallC = Hex(0xB0A9A6), PWallD = Hex(0x7C7B86),
                              PSand = Hex(0xC9B48A), PTan = Hex(0xDCCDA8), PDark = Hex(0x4A4954), PRoof = Hex(0x3E3D48),
                              PYellow = Hex(0xE8B828), PBrown = Hex(0x7A4A2E);
        const float PlasticSmooth = 0.55f;

        static Dictionary<string, GameObject> EnsurePlastic(int blockLayer, int generatorLayer, TeamPalette team)
        {
            foreach (var d in new[] { CurMatDir, CurTexDir, CurMeshDir, CurPrefabDir }) EnsureFolder(d);
            var cube = AssetDatabase.LoadAssetAtPath<Mesh>(TowerfallMapAssets.MeshDir + "/Block_Cube.asset");
            var octa = AssetDatabase.LoadAssetAtPath<Mesh>(TowerfallMapAssets.MeshDir + "/Crystal_Octahedron.asset");
            if (cube == null || octa == null)
                throw new InvalidOperationException("Map meshes not found. Run Towerfall > Build Map once first.");
            string sfx = team == Red ? "" : "_" + team.Name;
            string N(string key) => TeamKeys.Contains(key) ? key + sfx : key;
            string t = team.Name;

            // ---------------------------------------------------------------- materials
            var atlas = Tex("T_PlasticAtlas", PlasticAtlas(), mips: true, width: 128);
            Material P(string name, Color c, float smooth = PlasticSmooth, Color? emission = null) => Mat(name, atlas, c, smooth, emission: emission);
            var mWallA = P("M_RT_Wall_A", PWallA);
            var mWallB = P("M_RT_Wall_B", PWallB);
            var mWallC = P("M_RT_Wall_C", PWallC);
            var mWallD = P("M_RT_Wall_D", PWallD);
            var mQuoin = P("M_RT_Wall_Quoin", PSand);
            var mHalf = P("M_RT_Wall_Half", PWallB);
            var mBasalt = P("M_RT_Basalt", PDark);
            var mBalustrade = P("M_RT_Balustrade", PTan);
            var mColumn = P("M_RT_Column", PSand);
            var mRoof = P("M_RT_Roof", PRoof);
            var mRoofGold = P("M_RT_Roof_Gold", PYellow, 0.65f, new Color(0.30f, 0.20f, 0.05f));
            var mBalcony = P("M_RT_Balcony", PBrown);
            var mFloorA = Mat("M_RT_Floor_A", Tex("T_Floor", PlasticTiles(64, Hex(0xC9693E), Hex(0xD9C49A)), mips: true), smoothness: 0.5f);
            var mFloorB = Mat("M_RT_Floor_B", Tex("T_Floor_B", PlasticTiles(64, Hex(0x9E4A2E), Hex(0xB89A72)), mips: true), smoothness: 0.5f);
            var mFloorDark = Mat("M_RT_Floor_Dark", Tex("T_Floor_Dark", PlasticTiles(64, Hex(0x5A586E), Hex(0x4C4A5E)), mips: true), smoothness: 0.5f);
            var mStair = Mat("M_RT_Stair", Tex("T_Stair", PlasticTiles(32, Hex(0xD3BF92), Hex(0xC2AD80)), mips: true), smoothness: 0.5f);
            var mWood = Mat("M_RT_Wood", Tex("T_Wood", Planks(32, Wood, Hex(0x3A160E))), smoothness: 0.4f);
            var mGold = Mat("M_RT_Gold", null, PYellow, smoothness: 0.7f, emission: new Color(0.18f, 0.12f, 0.03f));
            var mCapital = Mat("M_RT_Capital", null, PYellow, smoothness: 0.6f);
            var mBronze = Mat("M_RT_Bronze", null, Hex(0xC8962E), smoothness: 0.6f);
            var mPlainDark = Mat("M_RT_PlainDark", null, PDark, smoothness: PlasticSmooth);
            var mWhite = Mat("M_RT_White", null, new Color(0.95f, 0.93f, 0.90f), emission: new Color(0.15f, 0.15f, 0.15f));
            var texGlass = Tex("T_Glass", Leaded(32, new Color(1f, 0.82f, 0.52f, 0.35f), new Color(0.85f, 0.65f, 0.25f, 1f), null, false));
            var mGlass = Mat("M_RT_Glass", texGlass, smoothness: 0.92f, transparent: true, emission: new Color(0.22f, 0.15f, 0.06f), emissionMap: true);

            var mColumnBase = P($"M_RT_{t}_ColumnBase", team.Primary);
            var mCornice = P($"M_RT_{t}_Cornice", team.Primary, emission: Scale(team.Primary, 0.08f));
            var mRoofTeam = P($"M_RT_{t}_Roof", team.Bright, emission: Scale(team.Primary, 0.3f));
            var mTeamCap = P($"M_RT_{t}_Accent", team.Bright, emission: Scale(team.Primary, 0.2f));
            var mBorder = Mat($"M_RT_{t}_FloorBorder", Tex($"T_RT_{t}_FloorBorder", PlasticTiles(64, team.Primary, Hex(0xD9A92C)), mips: true), smoothness: 0.5f);
            var mArch = Mat($"M_RT_{t}_Arch", Tex($"T_RT_{t}_Arch", ArchVoussoirs(64, team.Primary, PSand, PYellow, PDark)), smoothness: 0.5f);
            var texStained = Tex($"T_RT_{t}_StainedGlass", Leaded(32, WithAlpha(team.Primary, 0.82f), new Color(0.85f, 0.62f, 0.22f, 1f), WithAlpha(team.Secondary, 0.82f), true));
            var mStained = Mat($"M_RT_{t}_StainedGlass", texStained, smoothness: 0.85f, transparent: true, emission: team.Glow, emissionMap: true);
            var mFlame = Mat($"M_RT_{t}_Flame", null, Color.Lerp(team.Bright, Color.white, 0.2f), smoothness: 0.8f, emission: team.Glow * 2f);
            var mBanner = Mat($"M_RT_{t}_Banner", Tex($"T_RT_{t}_Banner", Banner(32, 64, team.Primary, team.Dark, Gold)), emission: Scale(team.Primary, 0.15f));
            var mFlag = Mat($"M_RT_{t}_Flag", null, team.Primary, smoothness: 0.5f, emission: Scale(team.Primary, 0.3f));
            var mSpawnerCore = Mat($"M_RT_{t}_SpawnerCore", null, team.Primary, smoothness: 0.8f, emission: team.Glow * 0.4f);
            var archMesh = SaveMesh("RT_Arch", BuildArch(16));

            // ---------------------------------------------------------------- prefabs
            var p = new Dictionary<string, GameObject>();
            void Plastic(string key, Material m) =>
                p[key] = MeshPrefab("RT_" + N(key), AtlasBox(RedTowerParts.Sizes[key]), new[] { m }, Vector3.one, blockLayer, true);
            void Box(string key, Material m, bool shadows = true) =>
                p[key] = MeshPrefab("RT_" + N(key), cube, new[] { m }, RedTowerParts.Sizes[key], blockLayer, shadows);

            Plastic("WallA", mWallA);
            Plastic("WallB", mWallB);
            Plastic("WallC", mWallC);
            Plastic("WallD", mWallD);
            Plastic("WallQuoin", mQuoin);
            Plastic("WallHalf", mHalf);
            Plastic("WallHalfQuoin", mQuoin);
            Plastic("Column", mColumn);
            Plastic("ColumnHalf", mColumn);
            Plastic("ColumnBase", mColumnBase);
            Plastic("ColumnRed", mTeamCap);
            Plastic("Cornice", mCornice);
            Plastic("Plinth", mBasalt);
            Plastic("RoofBlock", mRoof);
            Plastic("RoofBlockRed", mRoofTeam);
            Plastic("RoofBlockGold", mRoofGold);
            Plastic("Balcony", mBalcony);
            Plastic("Balustrade", mBalustrade);
            Plastic("BalustradeEnd", mBalustrade);
            Box("FloorA", mFloorA);
            Box("FloorB", mFloorB);
            Box("FloorDark", mFloorDark);
            Box("FloorBorder", mBorder);
            Box("StairStep4", mStair);
            Box("Bearing", mFloorDark);
            Box("BearingStrip", mFloorDark);
            Box("Glass", mGlass, shadows: false);
            Box("StainedGlass", mStained, shadows: false);
            Box("Capital", mCapital);
            Box("Banner", mBanner);
            foreach (var key in new[] { "IslandTop", "IslandRock1", "IslandRock2", "IslandRock4", "AnchorRock" })
                p[key] = Load($"{PrefabDir}/RT_{key}.prefab");   // original island, unchanged
            // 4 x 2 slabs: one box mesh with world-unit UVs (one texture tile per 2 x 2 units, as two tiles).
            var slabMesh = SaveMesh("RT_Slab_4x2", WorldUvBox(RedTowerParts.Sizes["FloorA_4x2"]));
            foreach (var (key, m) in new[] { ("FloorA", mFloorA), ("FloorB", mFloorB), ("FloorDark", mFloorDark), ("FloorBorder", mBorder) })
                p[key + "_4x2"] = MeshPrefab("RT_" + N(key) + "_4x2", slabMesh, new[] { m }, Vector3.one, blockLayer, true);
            p["Arch"] = MeshPrefab("RT_" + N("Arch"), archMesh, new[] { mArch }, Vector3.one, blockLayer, true);
            p["Corbel"] = CorbelPrefab(cube, mPlainDark, blockLayer);
            p["Flag"] = FlagPrefab(cube, mWood, mFlag, mWhite, mGold, blockLayer, "RT_" + N("Flag"));
            p["Flame"] = MeshPrefab("RT_" + N("Flame"), octa, new[] { mFlame }, new Vector3(0.5f, 0.6f, 0.5f), blockLayer, false);
            p["Ladder"] = LadderPrefab(cube, mWood, blockLayer);
            EnsureFolder(TTDataDir);
            p["Spawner"] = RedTowerSpawners.Prefab(CurPrefabDir, cube, mPlainDark, mBronze, mFloorDark, mSpawnerCore,
                                                   team == Blue ? Towerfall.Gameplay.Team.Blue : Towerfall.Gameplay.Team.Red,
                                                   generatorLayer, TTDataDir + "/PM_TT_Spawner.asset", "TT_");
            p["Torch"] = Load(TowerfallMapAssets.PropDir + "/Torch.prefab");
            AssetDatabase.SaveAssets();
            return p;
        }

        /// <summary>
        /// Box of the given size, centred, with atlas UVs in real units: vertical faces map to the brick
        /// half of the atlas (u 0..0.5 = 2 units), horizontal faces to the stud half (u 0.5..1). Every face
        /// of every piece is at most 2 x 2 units, so no wrapping is ever needed. One mesh per size.
        /// </summary>
        static Mesh AtlasBox(Vector3 size)
        {
            string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string name = $"RT_PBox_{F(size.x)}x{F(size.y)}x{F(size.z)}";
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 normal, Vector3 u, Vector3 w, float lu, float lw, float offset, float u0)
            {
                int i = v.Count;
                Vector3 c = normal * offset;
                Vector3 a = u * (lu * 0.5f), b = w * (lw * 0.5f);
                v.Add(c - a - b); v.Add(c + a - b); v.Add(c + a + b); v.Add(c - a + b);
                for (int k = 0; k < 4; k++) n.Add(normal);
                float du = lu / 4f, dv = lw / 2f;
                uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u0 + du, 0f)); uv.Add(new Vector2(u0 + du, dv)); uv.Add(new Vector2(u0, dv));
                AddTri(tris, v, normal, i, i + 1, i + 2);
                AddTri(tris, v, normal, i, i + 2, i + 3);
            }
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z, h.y, 0.5f);
            Face(Vector3.down, Vector3.right, Vector3.forward, size.x, size.z, h.y, 0.5f);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y, h.x, 0f);
            Face(Vector3.left, Vector3.forward, Vector3.up, size.z, size.y, h.x, 0f);
            Face(Vector3.forward, Vector3.right, Vector3.up, size.x, size.y, h.z, 0f);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y, h.z, 0f);
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return SaveMesh(name, mesh);
        }

        // ------------------------------------------------------------ plastic bridge

        /// <summary>Materials of the TwinTowers_Definitivo bridge (TT_ set, toy plastic).</summary>
        public sealed class PlasticBridgeMaterials
        {
            public Material DeckTop, DeckSide, ReservedTop, Rail, Cap, Girder;
        }

        public static PlasticBridgeMaterials EnsurePlasticBridgeMaterials()
        {
            tt = true;
            try
            {
                foreach (var d in new[] { CurMatDir, CurTexDir, CurMeshDir }) EnsureFolder(d);
                var studs = Tex("T_Bridge_Studs", StudTile(64), mips: true);
                var bricks = Tex("T_Bridge_Bricks", BrickTile(64), mips: true);
                var reserved = Tex("T_Bridge_Reserved", ReservedZone(80), mips: true);
                var set = new PlasticBridgeMaterials
                {
                    DeckTop = Mat("M_RT_Bridge_Deck", studs, Hex(0x9C9AA6), PlasticSmooth),
                    DeckSide = Mat("M_RT_Bridge_Side", bricks, PWallD, PlasticSmooth),
                    ReservedTop = Mat("M_RT_Bridge_Reserved", reserved, Color.white, 0.5f),
                    Rail = Mat("M_RT_Bridge_Rail", null, PTan, 0.6f),
                    Cap = Mat("M_RT_Bridge_Cap", null, PYellow, 0.65f, emission: new Color(0.12f, 0.08f, 0.02f)),
                    Girder = Mat("M_RT_Bridge_Girder", null, PDark, PlasticSmooth),
                };
                AssetDatabase.SaveAssets();
                return set;
            }
            finally { tt = false; }
        }

        /// <summary>Saves a mesh in the definitive (TT_) mesh folder (name RT_x -> TT_x).</summary>
        public static Mesh SaveDefinitiveMesh(string name, Mesh mesh)
        {
            tt = true;
            try { EnsureFolder(TTMeshDir); return SaveMesh(name, mesh); }
            finally { tt = false; }
        }

        /// <summary>Box of the given size centred on the origin; UV = world units / 2 on every face.</summary>
        static Mesh WorldUvBox(Vector3 size)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 normal, Vector3 u, Vector3 w, float lu, float lw, float offset)
            {
                int i = v.Count;
                Vector3 c = normal * offset;
                Vector3 a = u * (lu * 0.5f), b = w * (lw * 0.5f);
                v.Add(c - a - b); v.Add(c + a - b); v.Add(c + a + b); v.Add(c - a + b);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(lu / 2f, 0f)); uv.Add(new Vector2(lu / 2f, lw / 2f)); uv.Add(new Vector2(0f, lw / 2f));
                AddTri(tris, v, normal, i, i + 1, i + 2);
                AddTri(tris, v, normal, i, i + 2, i + 3);
            }
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z, h.y);
            Face(Vector3.down, Vector3.right, Vector3.forward, size.x, size.z, h.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y, h.x);
            Face(Vector3.left, Vector3.forward, Vector3.up, size.z, size.y, h.x);
            Face(Vector3.forward, Vector3.right, Vector3.up, size.x, size.y, h.z);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y, h.z);
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Materials and textures of earlier versions that no longer exist (removed on build).</summary>
        public static readonly string[] Obsolete =
        {
            MatDir + "/M_RT_Trim.mat", MatDir + "/M_RT_Roof_Red.mat", MatDir + "/M_RT_Red_Trim.mat",
            MatDir + "/M_RT_StainedGlass.mat", MatDir + "/M_RT_Flame_Red.mat", MatDir + "/M_RT_Banner.mat",
            MatDir + "/M_RT_Flag_Red.mat",
            TexDir + "/T_Trim_Dark.png", TexDir + "/T_Roof_Red.png", TexDir + "/T_StainedGlass.png", TexDir + "/T_Banner_Red.png",
        };

        static Color Hex(int rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
        static Color WithAlpha(Color c, float a) => new(c.r, c.g, c.b, a);
        static Color Scale(Color c, float k) => new(c.r * k, c.g * k, c.b * k, 1f);

        // ------------------------------------------------------------- prefabs

        static GameObject MeshPrefab(string name, Mesh mesh, Material[] mats, Vector3 scale, int layer, bool shadows)
        {
            var go = new GameObject(name) { layer = layer };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            go.AddComponent<BoxCollider>();   // fits the mesh bounds
            go.transform.localScale = scale;
            return SavePrefab(go, $"{CurPrefabDir}/{Map(name)}.prefab");
        }

        /// <summary>Stepped corbel: 1 wide, 1.5 high, 3 deep (the deep side along local +z... -z is the wall).</summary>
        static GameObject CorbelPrefab(Mesh cube, Material mat, int layer)
        {
            var root = new GameObject("RT_Corbel") { layer = layer };
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1.5f, 3f);
            // Upper bar (full depth) + lower block against the wall (local -z side = wall side for yaw 0? the
            // builder places yaw 0 corbels with the wall at +z, so the lower block sits at +z).
            Part(root, cube, mat, "Bar", new Vector3(0f, 0.375f, 0f), new Vector3(1f, 0.75f, 3f), layer);
            Part(root, cube, mat, "Step", new Vector3(0f, -0.375f, 0.75f), new Vector3(0.9f, 0.75f, 1.5f), layer);
            return SavePrefab(root, $"{CurPrefabDir}/{Map("RT_Corbel")}.prefab");
        }

        /// <summary>
        /// Large flag (5 x 6.4 x 0.5 bounds x FlagScale, centred): wooden pole at local x -2.25 (x FlagScale) with a gold finial,
        /// red swallowtail pennant and a white diamond emblem (visible from both sides).
        /// </summary>
        static GameObject FlagPrefab(Mesh cube, Material wood, Material red, Material white, Material gold, int layer, string name = "RT_Flag")
        {
            const float k = RedTowerParts.FlagScale;
            var root = new GameObject(name) { layer = layer };
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(5f, 6.4f, 0.5f) * k;
            Part(root, cube, wood, "Pole", new Vector3(-2.25f, -0.2f, 0f) * k, new Vector3(0.3f, 6f, 0.3f) * k, layer);
            Part(root, cube, gold, "Finial", new Vector3(-2.25f, 3f, 0f) * k, new Vector3(0.5f, 0.4f, 0.5f) * k, layer);
            Part(root, cube, red, "Cloth", new Vector3(-0.25f, 1.6f, 0f) * k, new Vector3(3.7f, 2.4f, 0.08f) * k, layer);
            Part(root, cube, red, "TailTop", new Vector3(2.05f, 2.275f, 0f) * k, new Vector3(0.9f, 1.05f, 0.08f) * k, layer);
            Part(root, cube, red, "TailBottom", new Vector3(2.05f, 0.925f, 0f) * k, new Vector3(0.9f, 1.05f, 0.08f) * k, layer);
            var d1 = Part(root, cube, white, "Diamond", new Vector3(-0.25f, 1.6f, 0f) * k, new Vector3(1.2f, 1.2f, 0.12f) * k, layer);
            var d2 = Part(root, cube, red, "DiamondInner", new Vector3(-0.25f, 1.6f, 0f) * k, new Vector3(0.75f, 0.75f, 0.14f) * k, layer);
            var d3 = Part(root, cube, white, "Dot", new Vector3(-0.25f, 1.6f, 0f) * k, new Vector3(0.28f, 0.28f, 0.16f) * k, layer);
            foreach (var d in new[] { d1, d2, d3 }) d.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            return SavePrefab(root, $"{CurPrefabDir}/{Map(name)}.prefab");
        }

        /// <summary>
        /// Steep ladder (5.5 x 5.5 x 2, centred, rising towards +x): two wooden rails and 11 rungs.
        /// Walking is carried by 11 invisible step colliders of 0.5 rise x 0.5 run (CharacterController
        /// Step Offset 0.55 climbs them), each rung sits on the front edge of its step.
        /// </summary>
        static GameObject LadderPrefab(Mesh cube, Material wood, int layer)
        {
            var root = new GameObject("RT_Ladder") { layer = layer };
            const int n = RedTowerLayout.LadderRungs;
            const float h = 2.75f, step = 0.5f;
            for (int k = 0; k < n; k++)
            {
                var c = new GameObject($"Step_{k}") { layer = layer };
                c.transform.SetParent(root.transform, false);
                c.transform.localPosition = new Vector3(-h + step * k + step * 0.5f, -h + step * k + step * 0.5f, 0f);
                c.AddComponent<BoxCollider>().size = new Vector3(step, step, 2f);
                Part(root, cube, wood, $"Rung_{k}", new Vector3(-h + step * k + 0.06f, -h + step * (k + 1) - 0.06f, 0f),
                     new Vector3(0.12f, 0.12f, 1.8f), layer);
            }
            // Rails along the diagonal, kept inside the 5.5 x 5.5 bounds.
            float len = 7.62f;   // half extent along x/y = 7.62/2 * cos45 + 0.08 * sin45 = 2.75: touches floor and roof
            foreach (float z in new[] { -0.92f, 0.92f })
            {
                var rail = Part(root, cube, wood, z < 0 ? "Rail_L" : "Rail_R", new Vector3(0f, 0f, z), new Vector3(len, 0.16f, 0.16f), layer);
                rail.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            return SavePrefab(root, $"{CurPrefabDir}/{Map("RT_Ladder")}.prefab");
        }

        static GameObject Part(GameObject root, Mesh mesh, Material mat, string name, Vector3 pos, Vector3 scale, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject SavePrefab(GameObject go, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject Load(string path) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException($"Missing prefab {path}");

        static Material LoadMat(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{TowerfallMapAssets.MaterialDir}/{name}.mat")
            ?? throw new InvalidOperationException($"Missing material {name}");

        // ----------------------------------------------------------- materials

        static Material Mat(string name, Texture2D tex, Color? color = null, float smoothness = 0.08f,
                            bool transparent = false, Color? emission = null, bool emissionMap = false, Vector2? tiling = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP Lit not found");
            name = Map(name);
            string path = $"{CurMatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;

            m.SetColor("_BaseColor", color ?? Color.white);
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);

            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);   // visible from inside and outside
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                m.SetFloat("_Surface", 0f);
                m.SetFloat("_ZWrite", 1f);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = -1;
            }

            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.SetTexture("_EmissionMap", emissionMap ? tex : null);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------ textures

        static Texture2D Tex(string name, Color[] pixels, bool mips = false, int width = 0)
        {
            int size = (int)Mathf.Sqrt(pixels.Length);
            int w = size, h = size;
            if (width > 0) { w = width; h = pixels.Length / width; }
            else if (w * h != pixels.Length) { w = 32; h = pixels.Length / 32; }   // banner (32 x 64)
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(pixels);
            t.Apply();
            name = Map(name);
            string path = $"{CurTexDir}/{name}.png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = mips;   // definitive set: mipmaps keep the thin grooves calm at a distance
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Noise(int x, int y, int seed) => (RedTowerLayout.Hash(x, y, seed) % 1000) / 1000f;

        static Color Shade(Color c, float k) => new(c.r * k, c.g * k, c.b * k, c.a);

        /// <summary>
        /// Running-bond bricks: rows x cols per tile, 1 px mortar, per-brick and per-pixel noise.
        /// Optional accents (deterministic per brick): a share of bricks takes one of the accent
        /// colours, and a smaller share gets a thin gold vein across its middle.
        /// </summary>
        // ------------------------------------------------------- toy plastic textures

        // Grey-scale values (tinted by the material colour): flat moulded face, dark groove between
        // bricks, light bevel on the top/left edge of each brick, darker bevel on the bottom/right edge.
        const float PFace = 0.88f, PGroove = 0.42f, PLight = 1f, PLightSide = 0.96f, PShadow = 0.72f, PShadowSide = 0.76f;

        /// <summary>Bricks of 1 x 0.5 units (32 x 16 px), staggered, on a 2 x 2 unit tile (64 x 64 px).</summary>
        static float BrickValue(int x, int y)
        {
            int row = y / 16, off = (row % 2) * 16;
            int xs = (x + off) % 64, bx = xs % 32, by = y % 16;
            if (by == 0 || bx == 0) return PGroove;
            if (by == 15) return PLight;
            if (bx == 1) return PLightSide;
            if (by == 1) return PShadow;
            if (bx == 31) return PShadowSide;
            int brick = row * 4 + ((x + off) % 64) / 32;
            return PFace + 0.02f * (Noise(brick, 3, 919) - 0.5f);   // moulded parts: almost uniform
        }

        /// <summary>
        /// Plate with round studs every 0.5 units (16 px) on a 2 x 2 unit tile: lit top, light rim towards
        /// the upper left, shadow rim and a short drop shadow towards the lower right; groove on the tile edge.
        /// </summary>
        static float StudValue(int x, int y)
        {
            if (x % 64 == 0 || y % 64 == 0) return PGroove + 0.1f;
            float dx = (x % 16) - 7.5f, dy = (y % 16) - 7.5f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            const float r = 4.6f;
            if (d <= r) return 0.93f + 0.07f * Mathf.Clamp((-dx + dy) / (r * 1.414f), -1f, 1f);
            if (d <= r + 1.2f) return (dx - dy) > 0f ? 0.6f : 0.99f;
            if (d <= r + 2.8f && dx > 0f && dy < 0f) return 0.76f;
            return 0.85f;
        }

        static Color Grey(float g) => new(g, g, g, 1f);

        /// <summary>128 x 64 atlas: bricks (u 0..0.5) and studs (u 0.5..1), each 2 x 2 units.</summary>
        static Color[] PlasticAtlas()
        {
            const int w = 128, h = 64;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = Grey(x < 64 ? BrickValue(x, y) : StudValue(x - 64, y));
            return px;
        }

        static Color[] BrickTile(int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = Grey(BrickValue(x, y));
            return px;
        }

        static Color[] StudTile(int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = Grey(StudValue(x, y));
            return px;
        }

        /// <summary>Smooth plastic floor tiles, 1 x 1 unit each, two colours in a checker, grooves and bevels.</summary>
        static Color[] PlasticTiles(int size, Color a, Color b)
        {
            var px = new Color[size * size];
            int cell = size / 2;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = x / cell, cy = y / cell, lx = x % cell, ly = y % cell;
                var c = (cx + cy) % 2 == 0 ? a : b;
                float k = lx == 0 || ly == 0 ? 0.55f : ly == cell - 1 || lx == 1 ? 1.08f : ly == 1 || lx == cell - 1 ? 0.86f : 1f;
                px[y * size + x] = Shade(c, k);
            }
            return px;
        }

        /// <summary>
        /// Reserved 10 x 10 square in the middle of the bridge (one tile over the whole square, 8 px per
        /// unit): smooth light build plate with a faint 1-unit grid, a yellow border and dark corner marks.
        /// </summary>
        static Color[] ReservedZone(int size)
        {
            var px = new Color[size * size];
            Color plate = Hex(0xC9C3B6), grid = Hex(0xB3AD9F), border = Hex(0xE8B828), mark = Hex(0x3A3944);
            int ppu = size / 10;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                bool corner = (x < 2 * ppu || x >= size - 2 * ppu) && (y < 2 * ppu || y >= size - 2 * ppu);
                Color c = e == 0 ? Shade(border, 0.6f)
                        : e < ppu / 2 ? border
                        : corner && e < ppu ? mark
                        : (x % ppu == 0 || y % ppu == 0) ? grid : plate;
                px[y * size + x] = c;
            }
            return px;
        }

        static Color[] Bricks(int size, int rows, int cols, Color brick, Color mortar, int seed,
                              Color[] accents = null, float accentChance = 0f, Color vein = default, float veinChance = 0f)
        {
            var px = new Color[size * size];
            int rh = size / rows, cw = size / cols;
            for (int y = 0; y < size; y++)
            {
                int row = y / rh;
                int offset = (row % 2) * cw / 2;
                for (int x = 0; x < size; x++)
                {
                    int xs = (x + offset) % size, col = xs / cw;
                    bool m = y % rh == 0 || xs % cw == 0;
                    float k = 0.86f + 0.22f * Noise(row, col, seed) + 0.08f * (Noise(x, y, seed + 1) - 0.5f);
                    bool top = y % rh == rh - 1;
                    var c = brick;
                    float roll = Noise(row, col, seed + 7);
                    if (accents != null && accents.Length > 0 && roll < accentChance)
                        c = accents[(int)(Noise(row, col, seed + 8) * accents.Length) % accents.Length];
                    bool veined = veinChance > 0f && roll > 1f - veinChance && y % rh == rh / 2 && xs % cw > 1 && xs % cw < cw - 1;
                    px[y * size + x] = m ? mortar : veined ? vein : Shade(c, top ? k * 1.12f : k);
                }
            }
            return px;
        }

        /// <summary>Trim band: one brick row with optional metal lines along the top and/or bottom edge.</summary>
        static Color[] Banded(int size, Color stone, Color mortar, Color metal, bool top, bool bottom, int rows, int seed)
        {
            var px = Bricks(size, rows, 2, stone, mortar, seed);
            int line = Mathf.Max(2, size / 16);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edge = (top && y >= size - line) || (bottom && y < line);
                if (edge) px[y * size + x] = Shade(metal, 0.9f + 0.2f * Noise(x / 4, y, seed + 2));
            }
            return px;
        }

        /// <summary>Column shaft with a team-coloured base band and a gold line above it.</summary>
        static Color[] ColumnBase(int size, Color stone, Color mortar, Color band, Color gold, int seed)
        {
            var px = Bricks(size, 4, 1, stone, mortar, seed);
            int bandTop = size / 4, line = Mathf.Max(2, size / 32);
            for (int y = 0; y < bandTop + line; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = y >= bandTop ? gold : Shade(band, 0.9f + 0.15f * Noise(x / 8, y / 8, seed));
            return px;
        }

        /// <summary>Floor tiles in a 2 x 2 checker (one cell = 1 x 1 unit on a 2 x 2 slab).</summary>
        static Color[] Checker(int size, Color a, Color b, Color joint, int seed)
        {
            var px = new Color[size * size];
            int cell = size / 2;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = x / cell, cy = y / cell;
                bool j = x % cell == 0 || y % cell == 0;
                float k = 0.9f + 0.16f * Noise(cx, cy, seed) + 0.08f * (Noise(x, y, seed + 3) - 0.5f);
                px[y * size + x] = j ? joint : Shade((cx + cy) % 2 == 0 ? a : b, k);
            }
            return px;
        }

        /// <summary>Ornamental border tile: dark stone with a team-coloured diamond mosaic and gold dots.</summary>
        static Color[] Mosaic(int size, Color stone, Color accent, Color gold)
        {
            var px = new Color[size * size];
            int cell = size / 4;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int lx = x % cell - cell / 2, ly = y % cell - cell / 2;
                int d = Mathf.Abs(lx) + Mathf.Abs(ly);
                bool frame = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                var c = frame ? gold : d <= 2 ? gold : d <= cell / 2 - 2 ? accent : stone;
                px[y * size + x] = Shade(c, 0.92f + 0.12f * Noise(x / 2, y / 2, 13));
            }
            return px;
        }

        /// <summary>
        /// Window arch (arch mesh UV: u = x * 0.5 + 0.5, v = y + 0.5, arc centre at u 0.5, v 0):
        /// voussoirs alternating team colour and dark stone, gold keystone at the top.
        /// </summary>
        static Color[] ArchVoussoirs(int size, Color accent, Color stone, Color gold, Color mortar)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size;   // arch space, centre (0, 0)
                float angle = Mathf.Atan2(v, u);                                 // 0..pi
                int seg = Mathf.FloorToInt(angle / (Mathf.PI / 9f));
                float segFrac = angle / (Mathf.PI / 9f) - seg;
                bool joint = segFrac < 0.06f || segFrac > 0.94f;
                var c = Mathf.Abs(u) < 0.17f && v > 0.55f ? gold : seg % 2 == 0 ? accent : stone;
                px[y * size + x] = joint ? mortar : Shade(c, 0.92f + 0.12f * Noise(seg, y / 8, 31));
            }
            return px;
        }

        static Color[] Flagstones(int size, Color stone, Color joint, int seed)
        {
            var px = new Color[size * size];
            int cell = size / 2;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = x / cell, cy = y / cell;
                bool j = x % cell == 0 || y % cell == 0;
                float k = 0.88f + 0.2f * Noise(cx, cy, seed) + 0.1f * (Noise(x, y, seed + 3) - 0.5f);
                px[y * size + x] = j ? joint : Shade(stone, k);
            }
            return px;
        }

        static Color[] Planks(int size, Color wood, Color gap)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int plank = x / 8;
                bool g = x % 8 == 0;
                float k = 0.85f + 0.2f * Noise(plank, 0, 5) + 0.12f * (Noise(plank, y / 3, 9) - 0.5f);
                px[y * size + x] = g ? gap : Shade(wood, k);
            }
            return px;
        }

        /// <summary>Leaded window: lead frame + diamond (stained: three tones) or cross (clear) cames.</summary>
        static Color[] Leaded(int size, Color pane, Color lead, Color? second, bool diamonds)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool frame = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                bool came = diamonds ? ((x + y) % 8 == 0 || (x - y + size) % 8 == 0) : (x == size / 2 || y == size / 2);
                var c = pane;
                if (diamonds)
                {
                    int cell = ((x + y) / 8 + (x - y + size) / 8) % 3;
                    c = cell == 0 ? pane : cell == 1 ? Shade(pane, 0.72f) : second ?? pane;
                }
                px[y * size + x] = frame || came ? lead : c;
            }
            return px;
        }

        static Color[] Banner(int w, int h, Color main, Color dark, Color gold)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool goldEdge = x < 2 || x >= w - 2;
                bool border = x < 4 || x >= w - 4;
                int dx = Mathf.Abs(x - w / 2), dy = Mathf.Abs(y - h * 5 / 8);
                bool diamond = dx + dy <= 8 && dx + dy >= 6;
                bool dot = dx + dy <= 2;
                px[y * w + x] = diamond || dot || goldEdge ? gold : border ? dark : Shade(main, 0.95f + 0.1f * Noise(x / 4, y / 4, 3));
            }
            return px;
        }

        // --------------------------------------------------------------- meshes

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            name = Map(name);
            mesh.name = name;
            string path = $"{CurMeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            return existing;
        }

        /// <summary>
        /// Arch for a 2 x 2 window: the two spandrels between a half circle (radius 1) and the top
        /// corners of the opening, 2 wide x 1 high x 0.25 deep, centred on the origin, faces -z.
        /// Seen from outside, the opening reads as a round-arched window.
        /// </summary>
        static Mesh BuildArch(int segments)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            const float d = 0.125f;   // half depth

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(e);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(a.x * 0.5f + 0.5f, a.y + 0.5f)); uv.Add(new Vector2(b.x * 0.5f + 0.5f, b.y + 0.5f));
                uv.Add(new Vector2(c.x * 0.5f + 0.5f, c.y + 0.5f)); uv.Add(new Vector2(e.x * 0.5f + 0.5f, e.y + 0.5f));
                AddTri(tris, v, normal, i, i + 1, i + 2);
                AddTri(tris, v, normal, i, i + 2, i + 3);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                for (int k = 0; k < 3; k++) n.Add(normal);
                uv.Add(new Vector2(a.x * 0.5f + 0.5f, a.y + 0.5f)); uv.Add(new Vector2(b.x * 0.5f + 0.5f, b.y + 0.5f));
                uv.Add(new Vector2(c.x * 0.5f + 0.5f, c.y + 0.5f));
                AddTri(tris, v, normal, i, i + 1, i + 2);
            }

            // Arc centre at the bottom middle (0, -0.5); radius 1 (x) by 1 (y).
            Vector3 P(float t, float z) => new(Mathf.Cos(t), -0.5f + Mathf.Sin(t), z);
            var tl = new Vector2(-1f, 0.5f);
            var tr = new Vector2(1f, 0.5f);

            for (int s = 0; s < segments; s++)
            {
                float t0 = Mathf.PI * s / segments, t1 = Mathf.PI * (s + 1) / segments;
                var corner = (t0 + t1) * 0.5f < Mathf.PI * 0.5f ? tr : tl;
                foreach (float z in new[] { -d, d })
                {
                    var c = new Vector3(corner.x, corner.y, z);
                    Tri(c, P(t0, z), P(t1, z), new Vector3(0f, 0f, Mathf.Sign(z)));
                }
                // Inner (curved) surface, facing the arc centre.
                Vector3 mid = P((t0 + t1) * 0.5f, 0f);
                var inward = new Vector3(-mid.x, -(mid.y + 0.5f), 0f).normalized;
                Quad(P(t0, -d), P(t1, -d), P(t1, d), P(t0, d), inward);
            }
            // Top face and outer sides.
            Quad(new Vector3(-1f, 0.5f, -d), new Vector3(1f, 0.5f, -d), new Vector3(1f, 0.5f, d), new Vector3(-1f, 0.5f, d), Vector3.up);
            Quad(new Vector3(1f, -0.5f, -d), new Vector3(1f, 0.5f, -d), new Vector3(1f, 0.5f, d), new Vector3(1f, -0.5f, d), Vector3.right);
            Quad(new Vector3(-1f, -0.5f, -d), new Vector3(-1f, 0.5f, -d), new Vector3(-1f, 0.5f, d), new Vector3(-1f, -0.5f, d), Vector3.left);

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AddTri(List<int> tris, List<Vector3> v, Vector3 normal, int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), normal) < 0) (b, c) = (c, b);
            tris.Add(a); tris.Add(b); tris.Add(c);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
