using System.Collections.Generic;
using Towerfall.Bridge;
using Towerfall.Destruction;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Towerfall.EditorTools.RedTower
{
    /// <summary>
    /// The central bridge of TwinTowers_Definitivo: a 10-wide toy-plastic bridge between the floor-6
    /// doors of both towers (100 units of free space between the facades), its ends resting on the
    /// bearing floors of RedTowerLayout.Specs.Definitive, with railings, girders, cross beams and a
    /// RESERVED 10 x 10 square exactly in the middle (left free for a future construction).
    ///
    /// Same rules as the TwinTowers_Lab bridge (TwinBridgeBuilder): ONE Rigidbody (kinematic until a
    /// support is lost) driven by TowerBridge, Environment layer, scene root "Twin_Bridge" outside
    /// Towerfall_Map: never part of the structural graph, never damaged. Colliders: the deck in three
    /// parts (red span, reserved square, blue span), the two ends, and four railings. Every decoration
    /// (posts, caps, girders, beams, brackets) is render-only, merged into three meshes.
    /// </summary>
    public static class PlasticBridgeBuilder
    {
        public const string RootName = TwinBridgeBuilder.RootName;
        public const string ReservedName = "Reserved_Center_10x10";
        public const float Width = 10f;
        public const float ReservedSize = 10f;
        public const float RailHeight = 1.1f, RailThickness = 0.3f;
        const float StoneDensity = 2.6f;
        const float Clearance = TwinBridgeBuilder.SideClearance;

        public static TowerBridge Build(DestructionAuthority authority, TowerPlacement red, TowerPlacement blue)
        {
            float top = RedTowerLayout.FloorTop(6);                // 24
            float endBottom = RedTowerLayout.BridgeBearingTop;     // 23.5
            float deckBottom = top - 1f;                           // 23
            Bounds Footprint(TowerPlacement t)
            {
                var s = t.Spec;
                var b = new Bounds(t.ToWorld(new Vector3(s.BridgeX0, endBottom, s.BridgeZ0)), Vector3.zero);
                b.Encapsulate(t.ToWorld(new Vector3(s.BridgeX1, top, s.BridgeZ1)));
                return b;
            }
            float FacadeZ(TowerPlacement t) => t.ToWorld(new Vector3(t.LocalCenterX, 0f, RedTowerLayout.UpperMin)).z;
            var redEnd = Footprint(red);
            var blueEnd = Footprint(blue);
            if (Mathf.Abs(redEnd.size.x - Width) > 0.01f || Mathf.Abs(blueEnd.size.x - Width) > 0.01f)
                throw new System.InvalidOperationException("The bearing floors must be exactly as wide as the bridge.");
            float zRed = FacadeZ(red), zBlue = FacadeZ(blue);   // -23, -123
            float zMid = (zRed + zBlue) * 0.5f;                 // -73
            float x0 = redEnd.center.x;
            float half = ReservedSize * 0.5f;
            float zr0 = zMid - half, zr1 = zMid + half;         // reserved square z -78..-68

            var mats = RedTowerAssets.EnsurePlasticBridgeMaterials();
            int layer = LayerMask.NameToLayer("Environment");
            var root = new GameObject(RootName) { layer = layer };
            root.transform.position = new Vector3(x0, (top + deckBottom) * 0.5f, zMid);
            float volume = 0f;

            // ---------------------------------------------------------------- deck parts (colliders)
            void Deck(string name, float z0, float z1, float bottom, Material topMat, bool topWorldUv, float tip = 0f)
            {
                var size = new Vector3(Width, top - bottom, z1 - z0);
                var centre = new Vector3(x0, (top + bottom) * 0.5f, (z0 + z1) * 0.5f);
                var mesh = RedTowerAssets.SaveDefinitiveMesh($"RT_Bridge_{name}", DeckMesh(size, topWorldUv));
                var go = new GameObject(name) { layer = layer };
                go.transform.SetParent(root.transform, false);
                go.transform.position = centre;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { mats.DeckSide, topMat };
                r.shadowCastingMode = ShadowCastingMode.On;
                // Same clearances as the lab bridge: a hair away from the door jambs and the next floor tile.
                var col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(size.x - 2f * Clearance, size.y, size.z - Mathf.Abs(tip) * Clearance);
                col.center = new Vector3(0f, 0f, -tip * Clearance * 0.5f);
                volume += size.x * size.y * size.z;
            }
            Deck("Span_Red", zr1, zRed, deckBottom, mats.DeckTop, true);
            Deck(ReservedName, zr0, zr1, deckBottom, mats.ReservedTop, false);
            Deck("Span_Blue", zBlue, zr0, deckBottom, mats.DeckTop, true);
            Deck("End_Red", redEnd.min.z, redEnd.max.z, endBottom, mats.DeckTop, true, Mathf.Sign(redEnd.center.z - zMid));
            Deck("End_Blue", blueEnd.min.z, blueEnd.max.z, endBottom, mats.DeckTop, true, Mathf.Sign(blueEnd.center.z - zMid));

            // ---------------------------------------------------------------- railings (colliders)
            // Along both spans, on the deck edges; they stop 1 unit before each facade and at the edges of
            // the reserved square, which stays open on every side.
            float railX = Width * 0.5f - Clearance - RailThickness * 0.5f;
            var railSegments = new[] { ("Red", zr1 + 0.2f, zRed - 1f), ("Blue", zBlue + 1f, zr0 - 0.2f) };
            foreach (var (team, z0, z1) in railSegments)
                foreach (float side in new[] { -1f, 1f })
                {
                    var go = new GameObject($"Rail_{team}_{(side < 0 ? "L" : "R")}") { layer = layer };
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = new Vector3(x0 + side * railX, top + RailHeight * 0.5f, (z0 + z1) * 0.5f);
                    go.AddComponent<BoxCollider>().size = new Vector3(RailThickness, RailHeight, z1 - z0);
                    volume += RailThickness * RailHeight * (z1 - z0) * 0.5f;
                }

            // ---------------------------------------------------------------- decoration (render only)
            var rails = new List<(Vector3 c, Vector3 s)>();
            var caps = new List<(Vector3 c, Vector3 s)>();
            var supports = new List<(Vector3 c, Vector3 s)>();
            foreach (var (_, z0, z1) in railSegments)
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = x0 + side * railX, len = z1 - z0;
                    rails.Add((new Vector3(x, top + 1.025f, (z0 + z1) * 0.5f), new Vector3(0.3f, 0.15f, len)));   // top rail
                    rails.Add((new Vector3(x, top + 0.5f, (z0 + z1) * 0.5f), new Vector3(0.2f, 0.12f, len)));     // middle rail
                    int posts = Mathf.Max(2, Mathf.RoundToInt(len / 2.5f) + 1);
                    for (int k = 0; k < posts; k++)
                    {
                        float z = Mathf.Lerp(z0 + 0.2f, z1 - 0.2f, k / (float)(posts - 1));
                        bool endPost = k == 0 || k == posts - 1;
                        float h = endPost ? 1.5f : RailHeight;
                        rails.Add((new Vector3(x, top + h * 0.5f, z), new Vector3(0.4f, h, 0.4f)));
                        caps.Add((new Vector3(x, top + h + 0.06f, z), new Vector3(0.4f, 0.12f, endPost ? 0.6f : 0.5f)));   // flush with the deck edge
                    }
                }
            // Girders under both deck edges, cross beams every 5 units, a square frame under the reserved square,
            // stepped brackets against each facade.
            float gx = Width * 0.5f - 0.8f, gy0 = deckBottom - 1.2f;
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (var (z0, z1) in new[] { (zr1, zRed - 0.5f), (zBlue + 0.5f, zr0) })
                    supports.Add((new Vector3(x0 + side * gx, (gy0 + deckBottom) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.8f, 1.2f, z1 - z0)));
                foreach (var (zf, dir) in new[] { (zRed, -1f), (zBlue, 1f) })
                    for (int k = 0; k < 3; k++)
                        supports.Add((new Vector3(x0 + side * gx, gy0 - 0.4f * (k + 0.5f), zf + dir * (0.5f + 0.6f * (2 - k))),
                                      new Vector3(0.8f, 0.4f, 1.2f * (3 - k))));
            }
            for (float z = zRed - 5f; z > zBlue + 2f; z -= 5f)
            {
                if (z > zr0 - 0.5f && z < zr1 + 0.5f) continue;
                supports.Add((new Vector3(x0, deckBottom - 0.4f, z), new Vector3(2f * gx, 0.8f, 0.5f)));
            }
            foreach (float zz in new[] { zr0 + 0.4f, zr1 - 0.4f })
                supports.Add((new Vector3(x0, deckBottom - 0.7f, zz), new Vector3(Width - 0.2f, 1.4f, 0.8f)));
            foreach (float side in new[] { -1f, 1f })
                supports.Add((new Vector3(x0 + side * (Width * 0.5f - 0.5f), deckBottom - 0.7f, zMid), new Vector3(0.8f, 1.4f, ReservedSize)));

            void Decor(string name, List<(Vector3 c, Vector3 s)> boxes, Material m, bool shadows)
            {
                var mesh = RedTowerAssets.SaveDefinitiveMesh($"RT_Bridge_{name}", Boxes(boxes, root.transform.position));
                var go = new GameObject(name) { layer = layer };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                foreach (var (_, s) in boxes) volume += s.x * s.y * s.z * 0.5f;
            }
            Decor("Decor_Railings", rails, mats.Rail, true);
            Decor("Decor_Caps", caps, mats.Cap, false);
            Decor("Decor_Supports", supports, mats.Girder, true);

            // ---------------------------------------------------------------- body + TowerBridge
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = volume * StoneDensity;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var bridge = root.AddComponent<TowerBridge>();
            var so = new SerializedObject(bridge);
            so.FindProperty("authority").objectReferenceValue = authority;
            void SetEnd(string prop, Bounds fp, float facadeZ)
            {
                var e = so.FindProperty(prop);
                e.FindPropertyRelative("FootprintMin").vector3Value = new Vector3(fp.min.x, endBottom, fp.min.z);
                e.FindPropertyRelative("FootprintMax").vector3Value = new Vector3(fp.max.x, endBottom, fp.max.z);
                e.FindPropertyRelative("Pivot").vector3Value = new Vector3(fp.center.x, deckBottom, facadeZ);
            }
            SetEnd("red", redEnd, zRed);
            SetEnd("blue", blueEnd, zBlue);
            var islands = so.FindProperty("islands");
            var terrains = new List<Transform>();
            foreach (var sceneRoot in authority.transform.root.gameObject.scene.GetRootGameObjects())
                if (sceneRoot.name == StructureSceneScanner.MapRootName)
                    foreach (Transform group in sceneRoot.transform)
                        foreach (Transform child in group)
                            if (child.name.EndsWith("_Terrain")) terrains.Add(child);
            islands.arraySize = terrains.Count;
            for (int i = 0; i < terrains.Count; i++) islands.GetArrayElementAtIndex(i).objectReferenceValue = terrains[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return bridge;
        }

        /// <summary>
        /// Deck box, centred: submesh 0 = sides and bottom (bricks, UV in units / 2), submesh 1 = top
        /// (studs in units / 2, or ONE tile over the whole face for the reserved square).
        /// </summary>
        static Mesh DeckMesh(Vector3 size, bool topWorldUv)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var sides = new List<int>();
            var topTris = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(List<int> tris, Vector3 normal, Vector3 u, Vector3 w, float lu, float lw, float offset, bool unit)
            {
                int i = v.Count;
                Vector3 c = normal * offset, a = u * (lu * 0.5f), b = w * (lw * 0.5f);
                v.Add(c - a - b); v.Add(c + a - b); v.Add(c + a + b); v.Add(c - a + b);
                for (int k = 0; k < 4; k++) n.Add(normal);
                float su = unit ? 1f : lu / 2f, sw = unit ? 1f : lw / 2f;
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(su, 0f)); uv.Add(new Vector2(su, sw)); uv.Add(new Vector2(0f, sw));
                // winding: front face towards the normal (Unity: front side = Cross(v1 - v0, v2 - v0))
                if (Vector3.Dot(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]), normal) > 0f)
                { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
                else
                { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
            }
            Face(topTris, Vector3.up, Vector3.right, Vector3.forward, size.x, size.z, h.y, !topWorldUv);
            Face(sides, Vector3.down, Vector3.right, Vector3.forward, size.x, size.z, h.y, false);
            Face(sides, Vector3.right, Vector3.forward, Vector3.up, size.z, size.y, h.x, false);
            Face(sides, Vector3.left, Vector3.forward, Vector3.up, size.z, size.y, h.x, false);
            Face(sides, Vector3.forward, Vector3.right, Vector3.up, size.x, size.y, h.z, false);
            Face(sides, Vector3.back, Vector3.right, Vector3.up, size.x, size.y, h.z, false);
            var mesh = new Mesh { subMeshCount = 2 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(sides, 0);
            mesh.SetTriangles(topTris, 1);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Many axis-aligned boxes (world centre, size) merged into one mesh, relative to <paramref name="origin"/>.</summary>
        static Mesh Boxes(List<(Vector3 c, Vector3 s)> boxes, Vector3 origin)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            var dirs = new[] { (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.right, Vector3.forward),
                               (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.forward, Vector3.up),
                               (Vector3.forward, Vector3.right, Vector3.up), (Vector3.back, Vector3.right, Vector3.up) };
            foreach (var (c, s) in boxes)
            {
                var h = s * 0.5f;
                foreach (var (normal, u, w) in dirs)
                {
                    int i = v.Count;
                    float off = Mathf.Abs(Vector3.Dot(h, normal)), lu = Mathf.Abs(Vector3.Dot(s, u)), lw = Mathf.Abs(Vector3.Dot(s, w));
                    Vector3 fc = c - origin + normal * off, a = u * (lu * 0.5f), b = w * (lw * 0.5f);
                    v.Add(fc - a - b); v.Add(fc + a - b); v.Add(fc + a + b); v.Add(fc - a + b);
                    for (int k = 0; k < 4; k++) n.Add(normal);
                    uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.one); uv.Add(Vector2.up);
                    if (Vector3.Dot(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]), normal) > 0f)
                    { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
                    else
                    { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
                }
            }
            var mesh = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
