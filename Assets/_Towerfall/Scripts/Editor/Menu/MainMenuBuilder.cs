using System;
using System.Collections.Generic;
using System.Linq;
using Towerfall.Menu;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Towerfall.EditorTools.Menu
{
    /// <summary>
    /// Towerfall > Build Main Menu: the start-up scene (Assets/_Towerfall/Scenes/MainMenu.unity), after the
    /// reference "Menú épico de Towerfall en voxel".
    ///
    /// Backdrop: the real towers, islands and bridge of TwinTowers_Definitivo, READ (the scene is opened, never
    /// modified or saved) and merged into a few static meshes per material (Art/MainMenu/Meshes; render only, no
    /// colliders, no destruction), the same dusk lighting, a slowly drifting camera and the player's knight
    /// (PF_PlayerVisual, Rifle Idle) on a plastic-brick ledge in the foreground.
    /// UI (uGUI, scales with the screen): block-letter TOWERFALL title with crown and ribbons, four buttons on
    /// the left (JUGAR red/gold, OPCIONES, CRÉDITOS, SALIR riveted metal) and the play, options and credits panels.
    /// Build Settings: MainMenu first, TwinTowers_Definitivo second, earlier entries kept after them.
    /// </summary>
    public static class MainMenuBuilder
    {
        public const string ScenePath = "Assets/_Towerfall/Scenes/MainMenu.unity";
        public const string GameScenePath = "Assets/_Towerfall/Scenes/TwinTowers_Definitivo.unity";
        public const string MeshDir = MenuArt.Dir + "/Meshes";
        const string SkyPath = "Assets/_Towerfall/Art/TwinTowersDefinitivo/Materials/M_TT_Sky_Dusk.mat";
        const string VolumePath = "Assets/_Towerfall/Data/TwinTowersDefinitivo/TT_Volume.asset";
        const string PlayerVisualPrefab = "Assets/_Towerfall/Prefabs/Player/PF_PlayerVisual.prefab";
        const string WallPrefab = "Assets/_Towerfall/Prefabs/TwinTowersDefinitivo/TT_WallB.prefab";
        const string QuoinPrefab = "Assets/_Towerfall/Prefabs/TwinTowersDefinitivo/TT_WallQuoin.prefab";

        // Camera: beside the red tower, looking past it to the blue tower across the bridge (red right, blue left).
        public static readonly Vector3 CameraPosition = new(155f, 38f, 2f);        // 2026-12-13: both towers and the bridge right of the buttons
        public static readonly Vector3 CameraTarget = new(-30f, 20f, -128f);
        public const float CameraFov = 48f;

        static Font font;
        static GameObject sessionPrefab;
        static readonly Color Cream = new(1f, 0.957f, 0.863f), Gold = new(0.965f, 0.784f, 0.353f);

        [MenuItem("Towerfall/Build Main Menu")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("Towerfall", "Main menu built: " + ScenePath, "OK");
        }

        /// <summary>Keys that cannot be rebound (options panel).</summary>
        public const string FixedKeysText = "Teclas fijas: 1 / 2 armas · F espada · R golpe sísmico · Clic der. guardia · G bomba · E mina · Q gancho · V cámara · Tab puntos · H ayuda · Esc / F1 pausa";

        public static void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var art = MenuArt.EnsureAll();
            sessionPrefab = NetGameAssetsBuilder.EnsureAll();
            var backdrop = BakeBackdrop();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new GameObject("Menu_Backdrop").transform;
            foreach (var (mesh, mat, shadows) in backdrop)
            {
                var go = new GameObject(mesh.name);
                go.transform.SetParent(world, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = shadows;
                // Not static: the meshes are already merged, and static batching would re-pack them at start-up.
            }
            BuildLighting(world);
            var cam = BuildCamera();
            BuildForeground(world, cam.transform);
            ArcadeMenuBuilder.BuildUi(sessionPrefab);          // 2026-12-13: the redesigned (arcade) interface
            ArcadeMenuBuilder.Ambient(cam.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            SetBuildScenes();
            AssetDatabase.SaveAssets();
        }

        // ================================================================== backdrop

        /// <summary>
        /// Opens TwinTowers_Definitivo (read only) and merges the renderers of Towerfall_Map (islands and towers,
        /// stairs excluded: never seen from outside) and Twin_Bridge into one mesh per material and shadow mode.
        /// Vertex format: position float3, normal half4, uv float2 (28 bytes).
        /// </summary>
        static List<(Mesh, Material, ShadowCastingMode)> BakeBackdrop()
        {
            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(MenuArt.Dir, "Meshes");
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            var groups = new Dictionary<(Material, ShadowCastingMode), List<CombineInstance>>();
            bool Under(Transform t, string n) { for (; t != null; t = t.parent) if (t.name == n) return true; return false; }
            foreach (var root in scene.GetRootGameObjects().Where(g => g.name == "Towerfall_Map" || g.name == "Twin_Bridge"))
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!r.enabled || Under(r.transform, "Lighting") || Under(r.transform, "Stairs")) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mats = r.sharedMaterials;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount && s < mats.Length; s++)
                    {
                        if (mats[s] == null) continue;
                        var key = (mats[s], r.shadowCastingMode);
                        if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                        list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = r.localToWorldMatrix });
                    }
                }
            if (scene.isDirty) throw new InvalidOperationException("TwinTowers_Definitivo became dirty while reading it: aborted, nothing saved.");

            // Remove the meshes of an earlier build.
            foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            var result = new List<(Mesh, Material, ShadowCastingMode)>();
            int n = 0;
            foreach (var g in groups.OrderBy(g => g.Key.Item1.name))
            {
                var merged = new Mesh { indexFormat = IndexFormat.UInt32 };
                merged.CombineMeshes(g.Value.ToArray(), true, true, false);
                var mesh = Compact(merged);
                UnityEngine.Object.DestroyImmediate(merged);
                mesh.name = $"Backdrop_{n++:00}_{g.Key.Item1.name}{(g.Key.Item2 == ShadowCastingMode.Off ? "_NoShadow" : "")}";
                AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{mesh.name}.asset");
                result.Add((mesh, g.Key.Item1, g.Key.Item2));
            }
            return result;
        }

        struct PackedVertex
        {
            public Vector3 position;
            public ushort nx, ny, nz, nw;
            public Vector2 uv;
        }

        static Mesh Compact(Mesh src)
        {
            var pos = src.vertices; var nor = src.normals; var uv = src.uv;
            var data = new PackedVertex[pos.Length];
            ushort S(float v) => Mathf.FloatToHalf(v);
            for (int i = 0; i < pos.Length; i++)
            {
                var nn = i < nor.Length ? nor[i] : Vector3.up;
                data[i] = new PackedVertex { position = pos[i], nx = S(nn.x), ny = S(nn.y), nz = S(nn.z), nw = 0, uv = i < uv.Length ? uv[i] : Vector2.zero };
            }
            var mesh = new Mesh { indexFormat = pos.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(pos.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float16, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(data, 0, 0, data.Length);
            var tris = src.triangles;
            mesh.SetIndexBufferParams(tris.Length, mesh.indexFormat);
            if (mesh.indexFormat == IndexFormat.UInt16) mesh.SetIndexBufferData(tris.Select(t => (ushort)t).ToArray(), 0, 0, tris.Length);
            else mesh.SetIndexBufferData(tris, 0, 0, tris.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, tris.Length));
            mesh.bounds = src.bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        static void BuildLighting(Transform world)
        {
            var sunGo = new GameObject("Directional Light");
            sunGo.transform.SetParent(world, false);
            sunGo.transform.rotation = Quaternion.Euler(24f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.74f, 0.62f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            var volumeGo = new GameObject("Global Volume");
            volumeGo.transform.SetParent(world, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.50f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.64f, 0.45f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.23f, 0.27f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.36f, 0.22f, 0.48f);
            RenderSettings.fogStartDistance = 170f;
            RenderSettings.fogEndDistance = 430f;
            DynamicGI.UpdateEnvironment();
        }

        static Camera BuildCamera()
        {
            var go = new GameObject("Menu Camera") { tag = "MainCamera" };
            go.transform.position = CameraPosition;
            go.transform.LookAt(CameraTarget);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = CameraFov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            go.AddComponent<AudioListener>();
            go.AddComponent<MenuCameraDrift>();
            return cam;
        }

        /// <summary>
        /// Foreground, bottom right of the view: a ledge of plastic bricks (the game's TT_ blocks, colliders
        /// removed) and the player's knight (PF_PlayerVisual without its gameplay components: model, Animator in
        /// Rifle Idle, bazooka hold pose) turned towards the blue tower.
        /// </summary>
        static void BuildForeground(Transform world, Transform cam)
        {
            var fg = new GameObject("Foreground").transform;
            fg.SetParent(world, false);
            Vector3 feet = cam.TransformPoint(new Vector3(2.4f, -2.25f, 6.6f));
            feet.y = Mathf.Round(feet.y * 2f) / 2f;
            var flat = Quaternion.Euler(0f, cam.eulerAngles.y, 0f);
            var wall = AssetDatabase.LoadAssetAtPath<GameObject>(WallPrefab);
            var quoin = AssetDatabase.LoadAssetAtPath<GameObject>(QuoinPrefab);
            int k = 0;
            for (int i = -3; i <= 3; i++)
            for (int j = 0; j <= 1; j++)
            {
                var prefab = (i + j) % 3 == 0 ? quoin : wall;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, fg);
                go.name = $"Ledge_{k++}";
                go.transform.SetPositionAndRotation(feet + flat * new Vector3(i * 2f, -1f, j * 1f - 0.5f), flat);
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            }
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerVisualPrefab), fg);
            visual.name = "Knight";
            // Facing the camera, turned a little towards the towers (like the reference's knights).
            var toCamera = cam.position - feet; toCamera.y = 0f;
            visual.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(toCamera) * Quaternion.Euler(0f, 28f, 0f));
            foreach (var type in new[] { "PlayerVisualDriver", "VisualMuzzleSync", "PlayerCrosshair", "PlayerCameraMode", "FirstPersonBodyHider", "PlayerWeaponLoadout" })
                foreach (var c in visual.GetComponents<MonoBehaviour>().Where(m => m != null && m.GetType().Name == type).ToArray())
                    UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);   // scenery only
        }

        // ================================================================== UI

        static GameObject Node(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return go;
        }

        static GameObject Fill(string name, Transform parent) => Node(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        static Image Img(GameObject go, Sprite sprite, bool sliced = false, bool raycast = false)
        {
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            img.raycastTarget = raycast;
            return img;
        }

        static Text Label(Transform parent, string text, int size, Color color, TextAnchor align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta, bool bold = true)
        {
            var go = Node("Text", parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, sizeDelta);
            var t = go.AddComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var o = go.AddComponent<Outline>(); o.effectColor = new Color(0.08f, 0.05f, 0.04f, 0.95f); o.effectDistance = new Vector2(2f, -2f);
            var s = go.AddComponent<Shadow>(); s.effectColor = new Color(0f, 0f, 0f, 0.55f); s.effectDistance = new Vector2(3f, -4f);
            return t;
        }

        /// <summary>Menu button: glow (hover / selection) behind a sliced plate with an icon and a label.</summary>
        static Button MenuButton(Transform parent, string name, string text, Sprite plate, Sprite icon, MenuArt.Set art, Vector2 pos, Vector2 size, int fontSize)
        {
            var root = Node(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size);
            var glow = Node("Glow", root.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 50f));
            Img(glow, art.Glow, sliced: true);
            var group = glow.AddComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;
            var face = Fill("Face", root.transform);
            var img = Img(face, plate, sliced: true, raycast: true);
            var button = face.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = button.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(1f, 0.96f, 0.88f); colors.selectedColor = new Color(1f, 0.96f, 0.88f);
            colors.pressedColor = new Color(0.78f, 0.74f, 0.7f); colors.fadeDuration = 0.08f;
            button.colors = colors;
            var fx = face.AddComponent<MenuButtonFx>();
            var so = new SerializedObject(fx); so.FindProperty("glow").objectReferenceValue = group; so.ApplyModifiedPropertiesWithoutUndo();
            if (icon != null)
            {
                float s = size.y * 0.6f;
                var ic = Node("Icon", face.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size.y * 0.75f, 0f), new Vector2(s, s));
                Img(ic, icon);
            }
            Label(face.transform, text, fontSize, Cream, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(icon != null ? size.y * 0.35f : 0f, 2f), new Vector2(-size.y * 0.7f, 0f));
            return button;
        }

        /// <summary>
        /// Updates ONLY the waiting room of the existing MainMenu scene (2026-12-06: names, READY, team designs): the old
        /// Panel_SalaEspera is replaced by a new one in the same place of the hierarchy and wired again. Nothing else of
        /// the scene, and no network prefab, is rebuilt (the full Build regenerates the session prefabs).
        /// </summary>
        [MenuItem("Towerfall/Update Main Menu Waiting Room")]
        public static void UpdateWaitingRoomFromMenu() => Debug.Log(UpdateWaitingRoom());

        public static string UpdateWaitingRoom()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var art = MenuArt.EnsureAll();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var controller = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MainMenuController>(true)).Single();
            var lobby = controller.GetComponent<Towerfall.NetGame.MatchLobbyPanel>() ?? throw new InvalidOperationException("MatchLobbyPanel missing");
            var root = controller.transform;
            var old = root.Find("Panel_SalaEspera") ?? throw new InvalidOperationException("Panel_SalaEspera missing");
            int index = old.GetSiblingIndex();
            UnityEngine.Object.DestroyImmediate(old.gameObject);
            var room = ArcadeMenuBuilder.BuildRoom(root, controller, lobby);
            room.transform.SetSiblingIndex(index);
            room.SetActive(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"waiting room rebuilt at index {index}|";
        }

        static void Set(UnityEngine.Object target, params (string field, UnityEngine.Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs)
            {
                var p = so.FindProperty(field) ?? throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Header(Transform panel, string text, MenuArt.Set art)
        {
            var h = Node("Header", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(600f, 92f));
            Img(h, art.Header, sliced: true);
            Label(h.transform, text, 46, Cream, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0f, 2f), Vector2.zero);
        }

        static Button SmallButton(Transform parent, string name, string text, MenuArt.Set art, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = Node(name, parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, size);
            var img = Img(go, art.ButtonMetal, sliced: true, raycast: true);
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Label(go.transform, text, 24, Cream, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0f, 1f), Vector2.zero);
            return b;
        }

        /// <summary>Code field: big centred letters, placeholder, upper case only (MatchLobbyPanel filters the input).</summary>
        static InputField CodeInput(Transform parent, MenuArt.Set art)
        {
            var go = DefaultControls.CreateInputField(Res(art));
            go.name = "Codigo_Entrada";
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(80f, -140f); rt.sizeDelta = new Vector2(560f, 110f);
            go.GetComponent<Image>().type = Image.Type.Sliced;
            var field = go.GetComponent<InputField>();
            field.textComponent.font = font; field.textComponent.fontSize = 58; field.textComponent.fontStyle = FontStyle.Bold;
            field.textComponent.color = Gold; field.textComponent.alignment = TextAnchor.MiddleCenter;
            var ph = (Text)field.placeholder;
            ph.font = font; ph.fontSize = 34; ph.alignment = TextAnchor.MiddleCenter; ph.color = new Color(0.7f, 0.66f, 0.75f, 0.8f); ph.text = "Escribe el código";
            field.caretColor = Gold; field.customCaretColor = true;
            field.selectionColor = new Color(0.9f, 0.7f, 0.2f, 0.4f);
            return field;
        }

        /// <summary>Player name field of the waiting room (MatchLobbyPanel limits and cleans what is typed).</summary>
        static InputField NameInput(Transform parent, MenuArt.Set art)
        {
            var go = DefaultControls.CreateInputField(Res(art));
            go.name = "Nombre_Entrada";
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(300f, -655f); rt.sizeDelta = new Vector2(560f, 76f);
            go.GetComponent<Image>().type = Image.Type.Sliced;
            var field = go.GetComponent<InputField>();
            field.textComponent.font = font; field.textComponent.fontSize = 34; field.textComponent.fontStyle = FontStyle.Bold;
            field.textComponent.color = Gold; field.textComponent.alignment = TextAnchor.MiddleLeft;
            field.textComponent.supportRichText = false;                      // a typed '<' can never become a tag
            var ph = (Text)field.placeholder;
            ph.font = font; ph.fontSize = 26; ph.alignment = TextAnchor.MiddleLeft; ph.color = new Color(0.7f, 0.66f, 0.75f, 0.8f); ph.text = "Escribe tu nombre (max. 16)";
            field.caretColor = Gold; field.customCaretColor = true;
            field.selectionColor = new Color(0.9f, 0.7f, 0.2f, 0.4f);
            field.lineType = InputField.LineType.SingleLine;
            return field;
        }

        static DefaultControls.Resources Res(MenuArt.Set art) => new()
        {
            standard = art.Field, background = art.SliderBack, inputField = art.Field, knob = art.Knob, checkmark = art.Check, dropdown = art.DropArrow, mask = art.Field,
        };

        static GameObject RowLabel(Transform col, string label, float y)
        {
            Label(col, label, 28, Cream, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(150f, y), new Vector2(300f, 50f), bold: false);
            return null;
        }

        static Slider SliderRow(Transform col, string label, float y, MenuArt.Set art, out Text value)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateSlider(Res(art));
            go.name = "Slider_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-100f, y); rt.sizeDelta = new Vector2(250f, 34f);
            var slider = go.GetComponent<Slider>();
            slider.fillRect.GetComponent<Image>().sprite = art.SliderFill;
            slider.fillRect.GetComponent<Image>().type = Image.Type.Sliced;
            go.transform.Find("Background").GetComponent<Image>().type = Image.Type.Sliced;
            ((RectTransform)slider.handleRect).sizeDelta = new Vector2(40f, 0f);
            value = Label(col, "", 26, Gold, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, y), new Vector2(90f, 44f));
            return slider;
        }

        static Dropdown DropdownRow(Transform col, string label, float y, MenuArt.Set art)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateDropdown(Res(art));
            go.name = "Dropdown_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, y); rt.sizeDelta = new Vector2(350f, 54f);
            var dd = go.GetComponent<Dropdown>();
            go.GetComponent<Image>().type = Image.Type.Sliced;
            foreach (var t in go.GetComponentsInChildren<Text>(true)) { t.font = font; t.fontSize = 24; t.color = Cream; }
            dd.captionText.alignment = TextAnchor.MiddleLeft;
            var template = (RectTransform)dd.template;
            template.sizeDelta = new Vector2(0f, 220f);
            template.GetComponent<Image>().sprite = art.Field; template.GetComponent<Image>().type = Image.Type.Sliced;
            var item = template.GetComponentInChildren<Toggle>(true);
            ((RectTransform)item.transform).sizeDelta = new Vector2(0f, 40f);
            item.targetGraphic.color = new Color(0.2f, 0.2f, 0.25f, 1f);
            var itemText = item.GetComponentInChildren<Text>(true); itemText.color = Cream;
            return dd;
        }

        static Toggle ToggleRow(Transform col, string label, float y, MenuArt.Set art)
        {
            RowLabel(col, label, y);
            var go = DefaultControls.CreateToggle(Res(art));
            go.name = "Toggle_" + label;
            var rt = (RectTransform)go.transform;
            rt.SetParent(col, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-302f, y); rt.sizeDelta = new Vector2(48f, 48f);
            var toggle = go.GetComponent<Toggle>();
            var bg = (RectTransform)go.transform.Find("Background");
            bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.anchoredPosition = Vector2.zero; bg.sizeDelta = Vector2.zero;
            bg.GetComponent<Image>().type = Image.Type.Sliced;
            var check = (RectTransform)toggle.graphic.transform;
            check.anchorMin = Vector2.zero; check.anchorMax = Vector2.one; check.anchoredPosition = Vector2.zero; check.sizeDelta = new Vector2(-8f, -8f);
            var text = go.GetComponentInChildren<Text>(true);
            if (text != null) UnityEngine.Object.DestroyImmediate(text.gameObject);
            return toggle;
        }

        // ================================================================== build settings

        /// <summary>MainMenu first (start-up scene), TwinTowers_Definitivo second, every earlier entry kept after them.</summary>
        static void SetBuildScenes()
        {
            var list = new List<EditorBuildSettingsScene> { new(ScenePath, true), new(GameScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != ScenePath && s.path != GameScenePath) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
