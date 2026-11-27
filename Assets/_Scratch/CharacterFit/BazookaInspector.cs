using System.Collections.Generic;
using UnityEngine;

// TEST ONLY (CharacterFit_Test). Visual inspection of PF_Bazooka placements A-D on the Tripo knight driven by the armed clips.
// Works only in Play Mode. The bazooka is a temporary in-memory instance with no scripts and no colliders: it never fires.
// Alternatives A-D and C1-C3: no IK, hands/elbows/body come exclusively from the clips.
// Alternative E: experimental pose correction (torso, head, two-bone arm IK; see CharacterFitIK) on top of C2. Clips are never modified.
public class BazookaInspector : MonoBehaviour
{
    [Tooltip("Visual bazooka model (Assets/Weapons/Bazooka/Prefabs/PF_Bazooka.prefab). Not Bazooka_Model, which is only a cube marker.")]
    public GameObject bazookaPrefab;
    [Tooltip("Animator of the knight (controller CF_ArmedTest, avatar from the Tripo FBX).")]
    public Animator character;

    // ---- PF_Bazooka geometry in its own space at scale 1 (measured in the previous stage)
    static readonly Vector3 GripLocal = new Vector3(0f, -0.035f, 0f);
    const float AxisY = 0.263f, TubeRear = -0.25f, TubeFront = 0.75f, TubeRadius = 0.17f, MuzzleZ = 0.753f;
    static readonly Vector3 EyeLocal = new Vector3(0f, 1.445f, 0.17f);   // first-person eye point used for the crosshair check
    const float FrameTime = 1f / 30f;                                    // Mixamo clips are 30 fps

    public static readonly string[] AltNames = { "A  Dos manos, línea del rifle", "B  Apoyada en el hombro", "C  Solo mano derecha", "D  Girada 60° hacia fuera", "C1  Una mano, escala 0,7", "C2  Una mano, escala 0,6", "C3  Una mano, escala 0,6 adelantada", "E  C2 + IK y corrección de postura (prototipo)" };
    static readonly string[] AltButtons = { "A", "B", "C", "D", "C1", "C2", "C3", "E" };
    static readonly string[] States = { "RifleIdle", "IdleAiming", "FiringRifle" };
    static readonly int[] StateParam = { 0, 1, 3 };                     // value of the int "Clip" of CF_ArmedTest for each state
    public static readonly string[] ClipNames = { "Rifle Idle", "Idle Aiming", "Firing Rifle" };
    static readonly string[] ViewNames = { "Frontal", "Lateral", "Trasera", "Superior" };

    // ---- state (public so it can be driven and checked from a validation script)
    public int alternative = 0, clip = 0, view = 0;
    public bool paused = false, showHands = true, showAxis = true, showPenetration = true, showLabels = true, seeThrough = true, hideHelpers = true, focusWeapon = false, showPanel = true;
    public float[] scales = { 0.6f, 0.8f, 0.8f, 0.6f };
    [Tooltip("Scales of the experimental variants C1, C2, C3.")] public float[] cVariantScales = { 0.7f, 0.6f, 0.6f };
    [Tooltip("C3: forward shift of the bazooka along its local +Z, in metres (the grip moves away from the right palm by this amount).")] public float c3Forward = 0.10f;
    public float CurrentScale => alternative < 4 ? scales[alternative] : alternative < 7 ? cVariantScales[alternative - 4] : eScale;

    // ---- alternative E: prototype IK and pose correction (all values adjustable from the panel)
    [Header("E: prototype IK")] public float eScale = 0.6f;
    public bool ikMaster = true, ikArms = true, headFix = true, torsoFix = true, animatorTransitions = false, measureArmsInBody = true;
    [Range(0, 1)] public float rightWeight = 1f, leftWeight = 1f;
    [Tooltip("Right palm contact point relative to the grip centre, metres, weapon axes (x right, y up, z forward).")] public Vector3 rightGripOffset = new Vector3(0.035f, 0f, 0f);
    [Tooltip("Right hand: tilt of the knuckles down (+) / up (-) and roll of the palm, degrees.")] public float rightHandPitch = 0f, rightHandRoll = 0f;
    [Tooltip("Left palm along the tube, weapon local z at scale 1 (tube -0.25 rear .. 0.75 muzzle).")] public float leftAlongTube = 0.28f;
    [Tooltip("Left palm around the tube, degrees (0 = straight below, + towards the left side).")] public float leftAroundTube = 0f;
    [Tooltip("Gap between left palm point and tube surface, metres.")] public float leftClearance = 0.01f;
    [Tooltip("Left fingers: 0 = pointing to the right across the tube, 90 = pointing forward along it.")] public float leftFingerAngle = 30f;
    [Tooltip("Elbow direction: degrees from straight down towards the outside, and how much backwards (0..1).")] public float rightElbowOut = 70f, leftElbowOut = 70f, elbowBack = 0.3f;
    [Tooltip("Head: up (+), tilt away from the tube to the left (+), turn to the left (+); degrees, 40% neck / 60% head.")] public float headUp = 12f, headTilt = 12f, headTurn = 0f;
    [Tooltip("Torso over spine/chest/upper chest: turn right (+), lean back (+), lean left (+); degrees.")] public float torsoTurn = 0f, torsoBack = 6f, torsoLean = 6f;
    [Tooltip("Weapon offset from the C2 anchor for each clip (Rifle Idle, Idle Aiming, Firing Rifle), metres, character axes (x right, y up, z forward). Blended during Animator transitions.")]
    public Vector3[] eClipOffset = { new Vector3(0.08f, 0.03f, 0.08f), new Vector3(0.08f, -0.14f, 0.04f), new Vector3(0.08f, -0.14f, 0.04f) };   // values chosen from the measured sweep
    public Vector3 currentWeaponOffset;
    int StateIndex(AnimatorStateInfo st) { for (int i = 0; i < States.Length; i++) if (st.IsName(States[i])) return i; return clip; }
    Vector3 BlendedOffset()
    {
        if (!(animatorTransitions && !paused)) return eClipOffset[clip];
        var cur = character.GetCurrentAnimatorStateInfo(0);
        if (!character.IsInTransition(0)) return eClipOffset[StateIndex(cur)];
        return Vector3.Lerp(eClipOffset[StateIndex(cur)], eClipOffset[StateIndex(character.GetNextAnimatorStateInfo(0))], character.GetAnimatorTransitionInfo(0).normalizedTime);
    }
    public float distance = 2.6f;
    public float time;
    float yaw, pitch;

    // ---- runtime objects
    GameObject weapon; Camera cam; Material overlayMat, lineMat; Mesh overlayMesh; GameObject overlayGO; LineRenderer axisLine, forwardLine, rightGapLine, leftGapLine;
    readonly List<Camera> disabledCams = new List<Camera>(); readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    readonly Dictionary<string, float> clipLength = new Dictionary<string, float>();
    SkinnedMeshRenderer smr; int[] group; Mesh baked; Transform root;
    Transform B(HumanBodyBones b) => character.GetBoneTransform(b);

    // ---- live measurements (current frame)
    public Vector3 rightPalm, leftPalm, gripWorld, muzzleWorld, weaponPosLocal, weaponEulerLocal;
    public float rightToGripCm, leftGapCm, leftAlongTubePct, elbowRight, elbowLeft, crosshairDeg, yawOffDeg, pitchDeg;
    public int insideHelmet, insideCoraza, insideArms;
    public float weaponLengthM, weaponDiameterM, lengthToHeightPct; Vector3 weaponSize1;
    public CharacterFitIK.Result ikRight, ikLeft;
    public Vector3 rightTargetWorld, leftTargetWorld; public bool targetsValid;
    public float rightTargetErrCm, leftTargetErrCm, wristRight, wristLeft, helmetClearCm;
    public int armsInBody, handsInBody; public string overShoulder = "-";
    Vector3 osCamPosLocal, osCamFwdLocal; bool hasOsCam; readonly List<Vector3> bodyHits = new List<Vector3>();
    readonly List<(Vector3 p, Color c)> penPoints = new List<(Vector3, Color)>();

    void Start()
    {
        if (!character) character = FindAnyObjectByType<Animator>();
        root = character.transform; smr = character.GetComponentInChildren<SkinnedMeshRenderer>();
        foreach (var c in character.runtimeAnimatorController.animationClips) clipLength[c.name] = c.length;
        character.speed = 0f; character.applyRootMotion = false;

        // temporary weapon: in memory only, no colliders, no scripts
        weapon = Instantiate(bazookaPrefab, Vector3.zero, Quaternion.identity); weapon.name = "PF_Bazooka (inspección, temporal)"; weapon.hideFlags = HideFlags.DontSave;
        foreach (var col in weapon.GetComponentsInChildren<Collider>(true)) col.enabled = false;
        foreach (var mb in weapon.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        weapon.transform.localScale = Vector3.one; var wb = new Bounds(); bool firstB = true;          // size of the model at scale 1, in its own axes
        foreach (var r in weapon.GetComponentsInChildren<Renderer>()) { if (firstB) { wb = r.bounds; firstB = false; } else wb.Encapsulate(r.bounds); }
        weaponSize1 = wb.size;

        // vertex groups by dominant bone: 0 helmet, 1 coraza/torso, 2 arms, 3 hands, 4 legs
        var mesh = smr.sharedMesh; var bpv = mesh.GetBonesPerVertex(); var bw = mesh.GetAllBoneWeights(); group = new int[mesh.vertexCount]; int k = 0;
        var head = B(HumanBodyBones.Head); var rs = B(HumanBodyBones.RightShoulder); var ls = B(HumanBodyBones.LeftShoulder); var rh = B(HumanBodyBones.RightHand); var lh = B(HumanBodyBones.LeftHand);
        for (int v = 0; v < bpv.Length; v++)
        {
            int bi = -1; float best = 0; for (int j = 0; j < bpv[v]; j++) if (bw[k + j].weight > best) { best = bw[k + j].weight; bi = bw[k + j].boneIndex; } k += bpv[v];
            if (bi < 0) { group[v] = -1; continue; }
            var t = smr.bones[bi];
            group[v] = t == head || t.name.EndsWith("_Eye") ? 0 : (t.IsChildOf(rh) || t.IsChildOf(lh)) ? 3 : (t.IsChildOf(rs) || t.IsChildOf(ls)) ? 2
                : (root.InverseTransformPoint(t.position).y > 0.75f || t.name.Contains("Spine") || t.name.Contains("Chest") || t.name.Contains("Neck") || t.name == "Hips") ? 1 : 4;
        }
        baked = new Mesh();

        // overlay drawn on top of everything (built-in colored shader, rendered by URP as an unlit pass)
        var sh = Shader.Find("Hidden/Internal-Colored");
        overlayMat = new Material(sh) { hideFlags = HideFlags.DontSave, renderQueue = 4000 }; overlayMat.SetInt("_Cull", 0); overlayMat.SetInt("_ZWrite", 0);
        lineMat = new Material(overlayMat) { hideFlags = HideFlags.DontSave };
        overlayMesh = new Mesh { hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        overlayGO = new GameObject("Inspection overlay (temporal)") { hideFlags = HideFlags.DontSave };
        overlayGO.AddComponent<MeshFilter>().sharedMesh = overlayMesh; var mr = overlayGO.AddComponent<MeshRenderer>(); mr.sharedMaterial = overlayMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        axisLine = NewLine("Eje de la bazuca", new Color(1f, 0.85f, 0.1f), 0.012f);
        forwardLine = NewLine("Frente del personaje", Color.white, 0.006f);
        rightGapLine = NewLine("Mano D -> empuñadura", new Color(0.2f, 0.5f, 1f), 0.006f);
        leftGapLine = NewLine("Mano I -> tubo", new Color(0.2f, 1f, 1f), 0.006f);

        // inspection camera; the scene cameras are disabled only while playing
        foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Include)) if (c.name == "TP_OverShoulder") { hasOsCam = true; osCamPosLocal = root.InverseTransformPoint(c.transform.position); osCamFwdLocal = root.InverseTransformDirection(c.transform.forward); }
        foreach (var c in FindObjectsByType<Camera>()) if (c.enabled) { c.enabled = false; disabledCams.Add(c); }
        cam = new GameObject("Inspection camera (temporal)") { hideFlags = HideFlags.DontSave }.AddComponent<Camera>();
        cam.fieldOfView = 35f; cam.nearClipPlane = 0.02f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.22f, 0.24f, 0.28f);
        cam.gameObject.AddComponent<AudioListener>();
        SetView(0);
        ApplyHelpers();
    }

    LineRenderer NewLine(string name, Color c, float width)
    {
        var go = new GameObject(name + " (temporal)") { hideFlags = HideFlags.DontSave }; var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = lineMat; lr.startColor = lr.endColor = c; lr.startWidth = lr.endWidth = width; lr.positionCount = 2; lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return lr;
    }

    void OnDisable()
    {
        foreach (var c in disabledCams) if (c) c.enabled = true; disabledCams.Clear();
        foreach (var r in hiddenRenderers) if (r) r.enabled = true; hiddenRenderers.Clear();
    }

    void OnDestroy()
    {
        foreach (var o in new Object[] { weapon, overlayGO, cam ? cam.gameObject : null, overlayMat, lineMat, overlayMesh, baked,
                 axisLine ? axisLine.gameObject : null, forwardLine ? forwardLine.gameObject : null, rightGapLine ? rightGapLine.gameObject : null, leftGapLine ? leftGapLine.gameObject : null })
            if (o) Destroy(o);
    }

    // ---------------------------------------------------------------- controls (also used by the on-screen buttons)
    public float ClipLength => clipLength.TryGetValue(ClipNames[clip], out var l) ? l : 1f;
    public void SetAlternative(int a) => alternative = Mathf.Clamp(a, 0, 7);
    public void C3Shift(float d) => c3Forward = Mathf.Clamp(Mathf.Round((c3Forward + d) * 100f) / 100f, 0f, 0.6f);
    public void SetClip(int c) { clip = Mathf.Clamp(c, 0, 2); time = 0f; }
    public void Step(int frames) { paused = true; time = Mathf.Repeat(time + frames * FrameTime, ClipLength); }
    public void SetView(int v) { view = Mathf.Clamp(v, 0, 3); yaw = new[] { 0f, 90f, 180f, 0f }[view]; pitch = view == 3 ? 89f : 8f; }
    public void Zoom(float factor) => distance = Mathf.Clamp(distance * factor, 0.35f, 7f);
    public void ScaleStep(float d)
    {
        float v = Mathf.Clamp(Mathf.Round((CurrentScale + d) * 10f) / 10f, 0.4f, 1.2f);
        if (alternative < 4) scales[alternative] = v; else if (alternative < 7) cVariantScales[alternative - 4] = v; else eScale = v;
    }
    public void ApplyHelpers()
    {
        foreach (var r in hiddenRenderers) if (r) r.enabled = true; hiddenRenderers.Clear();
        if (!hideHelpers) return;
        foreach (var r in FindObjectsByType<Renderer>())
            if (r.enabled && !r.transform.IsChildOf(root) && !r.transform.IsChildOf(weapon.transform) && r.gameObject != overlayGO && !(r is LineRenderer) && r.name != "Ground") { r.enabled = false; hiddenRenderers.Add(r); }
    }

    void Update()
    {
        character.SetInteger("Clip", StateParam[clip]);                       // keeps the Any State transitions of CF_ArmedTest quiet
        if (animatorTransitions && !paused)
        {   // normal playback through CF_ArmedTest: clip changes use its 0.2 s cross-fades
            character.speed = 1f;
            var st = character.GetCurrentAnimatorStateInfo(0);
            if (st.IsName(States[clip])) time = st.loop ? Mathf.Repeat(st.normalizedTime, 1f) * ClipLength : Mathf.Min(st.normalizedTime, 1f) * ClipLength;
            return;
        }
        character.speed = 0f;
        if (!paused) time = Mathf.Repeat(time + Time.deltaTime, ClipLength);
        character.Play(States[clip], 0, time / ClipLength);                   // speed 0: the pose is exactly the one at 'time'
    }

    // ---------------------------------------------------------------- placement (same formulas as the measurement study)
    Vector3 Palm(Transform hand, HumanBodyBones mid, Vector3 palmLocal) => Vector3.Lerp(hand.position, B(mid).position, 0.6f) + hand.TransformDirection(palmLocal).normalized * 0.025f;

    void LateUpdate()
    {
        float s = CurrentScale; Vector3 up = root.up, fwd; Quaternion rot; Vector3 pos;
        rightPalm = Palm(B(HumanBodyBones.RightHand), HumanBodyBones.RightMiddleProximal, new Vector3(0.342f, 0.042f, 0.939f));
        leftPalm = Palm(B(HumanBodyBones.LeftHand), HumanBodyBones.LeftMiddleProximal, new Vector3(-0.081f, 0.043f, -0.996f));
        switch (alternative)
        {
            case 0: // A: grip in the right palm, tube resting on the left palm, no correction of the direction
            {
                var a0 = rightPalm + up * (0.298f * s); var l0 = leftPalm + up * (0.17f * s + 0.02f);
                fwd = (l0 - a0).normalized; rot = Quaternion.LookRotation(fwd, Vector3.ProjectOnPlane(up, fwd).normalized); pos = rightPalm - rot * (GripLocal * s); break;
            }
            case 1: // B: tube on top of the right shoulder, pointing forward; the hands are not moved
            {
                fwd = root.forward; var axis = B(HumanBodyBones.RightUpperArm).position + up * (0.07f + 0.17f * s) + root.right * 0.03f;
                rot = Quaternion.LookRotation(fwd, up); pos = axis - rot * (new Vector3(0f, AxisY, 0.15f) * s); break;
            }
            case 2: // C: grip in the right palm, pointing forward; the left hand is free
            case 4: // C1: same placement as C, scale 0.7
            case 5: // C2: same placement as C, scale 0.6
            {
                fwd = root.forward; rot = Quaternion.LookRotation(fwd, up); pos = rightPalm - rot * (GripLocal * s); break;
            }
            case 6: // C3: C2 shifted forward along the weapon's local +Z (no IK: the hand stays where the clip puts it)
            {
                fwd = root.forward; rot = Quaternion.LookRotation(fwd, up); pos = rightPalm - rot * (GripLocal * s) + rot * Vector3.forward * c3Forward; break;
            }
            case 7: // E: C2 anchor (right palm on the grip contact point), facing forward, optional small offset; then pose correction
            {
                fwd = root.forward; rot = Quaternion.LookRotation(fwd, up);
                currentWeaponOffset = BlendedOffset();
                pos = rightPalm - rot * (GripLocal * s) - rot * rightGripOffset + root.rotation * currentWeaponOffset; break;
            }
            default: // D: as A but the tube rolled 60 deg outward around the hand-to-hand line
            {
                var line = (leftPalm - rightPalm).normalized; var outDir = Quaternion.AngleAxis(-60f, line) * Vector3.ProjectOnPlane(up, line).normalized;
                var a0 = rightPalm + outDir * (0.298f * s); var l0 = leftPalm + outDir * (0.17f * s + 0.02f);
                fwd = (l0 - a0).normalized; rot = Quaternion.LookRotation(fwd, Vector3.ProjectOnPlane(outDir, fwd).normalized); pos = rightPalm - rot * (GripLocal * s); break;
            }
        }
        weapon.transform.SetPositionAndRotation(pos, rot); weapon.transform.localScale = Vector3.one * s;
        targetsValid = false;
        if (alternative == 7) CorrectPose(s);
        rightPalm = Palm(B(HumanBodyBones.RightHand), HumanBodyBones.RightMiddleProximal, PalmR);
        leftPalm = Palm(B(HumanBodyBones.LeftHand), HumanBodyBones.LeftMiddleProximal, PalmL);
        Measure(s, fwd);
        DrawOverlay(s);
        UpdateCamera();
    }

    // ---------------------------------------------------------------- alternative E: torso, head, arms
    static readonly Vector3 PalmR = new Vector3(0.342f, 0.042f, 0.939f), PalmL = new Vector3(-0.081f, 0.043f, -0.996f);   // palm normals, hand-local

    void CorrectPose(float s)
    {
        ikRight = ikLeft = default;
        var w = weapon.transform; var wr = w.rotation;
        var rh = B(HumanBodyBones.RightHand); var lh = B(HumanBodyBones.LeftHand);
        // targets in weapon space (computed always so the markers can show them even with IK off)
        rightTargetWorld = w.TransformPoint(GripLocal) + wr * rightGripOffset;
        var axisPt = new Vector3(0f, AxisY, leftAlongTube);
        var radial = Quaternion.AngleAxis(-leftAroundTube, Vector3.forward) * Vector3.down;     // + towards the character's left (weapon -x)
        leftTargetWorld = w.TransformPoint(axisPt + radial * (TubeRadius + leftClearance / s));
        targetsValid = true;
        if (!ikMaster) return;

        // palm point and finger axis in hand-local space, from the animated pose (rigid with the hand)
        Vector3 palmOffR = Quaternion.Inverse(rh.rotation) * (rightPalm - rh.position), palmOffL = Quaternion.Inverse(lh.rotation) * (leftPalm - lh.position);
        Vector3 fingR = Quaternion.Inverse(rh.rotation) * (B(HumanBodyBones.RightMiddleProximal).position - rh.position);
        Vector3 fingL = Quaternion.Inverse(lh.rotation) * (B(HumanBodyBones.LeftMiddleProximal).position - lh.position);

        if (torsoFix) CharacterFitIK.Spread(new[] { B(HumanBodyBones.Spine), B(HumanBodyBones.Chest), B(HumanBodyBones.UpperChest) }, root, torsoTurn, torsoBack, torsoLean);
        if (headFix)
        {
            var neck = B(HumanBodyBones.Neck); var head = B(HumanBodyBones.Head);
            Quaternion Q(float k) => Quaternion.AngleAxis(-headTurn * k, root.up) * Quaternion.AngleAxis(-headUp * k, root.right) * Quaternion.AngleAxis(headTilt * k, root.forward);
            if (neck) neck.rotation = Q(0.4f) * neck.rotation;
            head.rotation = Q(neck ? 0.6f : 1f) * head.rotation;
        }
        if (!ikArms) return;
        // right hand: palm facing the grip from its right side, knuckles forward (handshake grip)
        var rFing = wr * (Quaternion.AngleAxis(rightHandPitch, Vector3.right) * Vector3.forward);
        var rPalmN = wr * (Quaternion.AngleAxis(rightHandRoll, Vector3.forward) * Vector3.left);
        var rRot = CharacterFitIK.HandRotation(fingR, PalmR, rFing, rPalmN);
        // left hand: palm up against the underside of the tube, fingers across it
        var lPalmN = (w.TransformPoint(axisPt) - leftTargetWorld).normalized;
        var lFing = wr * (Quaternion.AngleAxis(-leftFingerAngle, Vector3.up) * Vector3.right);
        var lRot = CharacterFitIK.HandRotation(fingL, PalmL, lFing, lPalmN);
        Vector3 Hint(float outDeg, float side) => (-root.up * Mathf.Cos(outDeg * Mathf.Deg2Rad) + root.right * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - root.forward * elbowBack).normalized;
        ikRight = CharacterFitIK.SolveArm(B(HumanBodyBones.RightUpperArm), B(HumanBodyBones.RightLowerArm), rh, rightTargetWorld - rRot * palmOffR, rRot, Hint(rightElbowOut, 1f), rightWeight);
        ikLeft = CharacterFitIK.SolveArm(B(HumanBodyBones.LeftUpperArm), B(HumanBodyBones.LeftLowerArm), lh, leftTargetWorld - lRot * palmOffL, lRot, Hint(leftElbowOut, -1f), leftWeight);
    }

    void Measure(float s, Vector3 fwd)
    {
        var w = weapon.transform;
        weaponPosLocal = root.InverseTransformPoint(w.position); weaponEulerLocal = (Quaternion.Inverse(root.rotation) * w.rotation).eulerAngles;
        weaponLengthM = weaponSize1.z * s; weaponDiameterM = 2f * TubeRadius * s; lengthToHeightPct = weaponLengthM / 1.80f * 100f;
        gripWorld = w.TransformPoint(GripLocal); muzzleWorld = w.TransformPoint(new Vector3(0f, AxisY, MuzzleZ));
        rightToGripCm = Vector3.Distance(rightPalm, gripWorld) * 100f;
        var ll = w.InverseTransformPoint(leftPalm); leftGapCm = (new Vector2(ll.x, ll.y - AxisY).magnitude - TubeRadius) * s * 100f; leftAlongTubePct = (ll.z - TubeRear) / (TubeFront - TubeRear) * 100f;
        elbowRight = Vector3.Angle(B(HumanBodyBones.RightUpperArm).position - B(HumanBodyBones.RightLowerArm).position, B(HumanBodyBones.RightHand).position - B(HumanBodyBones.RightLowerArm).position);
        elbowLeft = Vector3.Angle(B(HumanBodyBones.LeftUpperArm).position - B(HumanBodyBones.LeftLowerArm).position, B(HumanBodyBones.LeftHand).position - B(HumanBodyBones.LeftLowerArm).position);
        var lf = root.InverseTransformDirection(fwd); yawOffDeg = Mathf.Atan2(lf.x, lf.z) * Mathf.Rad2Deg; pitchDeg = Mathf.Asin(Mathf.Clamp(lf.y, -1f, 1f)) * Mathf.Rad2Deg;
        var eye = root.TransformPoint(EyeLocal); crosshairDeg = 99f;
        for (float tz = TubeRear; tz <= TubeFront + 1e-4f; tz += 0.05f)
        {
            var p = w.TransformPoint(new Vector3(0f, AxisY, tz)) - eye; float d = p.magnitude;
            crosshairDeg = Mathf.Min(crosshairDeg, Vector3.Angle(root.forward, p) - Mathf.Rad2Deg * Mathf.Atan2(TubeRadius * s, Mathf.Max(d, 0.01f)));
        }
        // body vertices inside the weapon volume (tube cylinder r 0.165 or grip box), from the real skinned mesh
        smr.BakeMesh(baked, false); var verts = baked.vertices; penPoints.Clear(); insideHelmet = insideCoraza = insideArms = 0;
        var tp = smr.transform.position; var tr = smr.transform.rotation;
        for (int v = 0; v < verts.Length; v++)
        {
            int g = group[v]; if (g < 0 || g == 3) continue;                   // hands excluded: the fist wraps the grip by construction
            var pw = tp + tr * verts[v]; var l = w.InverseTransformPoint(pw);
            bool inside = (l.z > TubeRear && l.z < TubeFront && new Vector2(l.x, l.y - AxisY).magnitude < 0.165f) || (Mathf.Abs(l.x) < 0.065f && l.y > -0.14f && l.y < 0.08f && Mathf.Abs(l.z) < 0.065f);
            if (!inside) continue;
            Color c; if (g == 0) { insideHelmet++; c = new Color(1f, 0.15f, 0.15f); } else if (g == 2) { insideArms++; c = new Color(1f, 0.2f, 1f); } else { insideCoraza++; c = new Color(1f, 0.55f, 0f); }
            penPoints.Add((pw, c));
        }
        // helmet clearance to the tube surface (negative = inside)
        helmetClearCm = 99f;
        for (int v = 0; v < verts.Length; v++)
        {
            if (group[v] != 0) continue; var l = w.InverseTransformPoint(tp + tr * verts[v]);
            if (l.z < TubeRear || l.z > TubeFront) continue;
            helmetClearCm = Mathf.Min(helmetClearCm, (new Vector2(l.x, l.y - AxisY).magnitude - TubeRadius) * s * 100f);
        }
        // hands vs their targets, wrists
        rightTargetErrCm = targetsValid ? Vector3.Distance(rightPalm, rightTargetWorld) * 100f : -1f;
        leftTargetErrCm = targetsValid ? Vector3.Distance(leftPalm, leftTargetWorld) * 100f : -1f;
        wristRight = Vector3.Angle(B(HumanBodyBones.RightHand).position - B(HumanBodyBones.RightLowerArm).position, B(HumanBodyBones.RightMiddleProximal).position - B(HumanBodyBones.RightHand).position);
        wristLeft = Vector3.Angle(B(HumanBodyBones.LeftHand).position - B(HumanBodyBones.LeftLowerArm).position, B(HumanBodyBones.LeftMiddleProximal).position - B(HumanBodyBones.LeftHand).position);
        // arm and hand vertices behind the body surface (coraza, helmet, legs)
        bodyHits.Clear(); armsInBody = handsInBody = 0;
        if (measureArmsInBody)
        {
            var nrm = baked.normals; var grid = new Dictionary<Vector3Int, List<int>>(); const float cell = 0.05f; var pwA = new Vector3[verts.Length];
            for (int v = 0; v < verts.Length; v++) pwA[v] = tp + tr * verts[v];
            for (int v = 0; v < verts.Length; v++) { int g = group[v]; if (g == 0 || g == 1 || g == 4) { var c = Vector3Int.FloorToInt(pwA[v] / cell); if (!grid.TryGetValue(c, out var lst)) grid[c] = lst = new List<int>(); lst.Add(v); } }
            for (int v = 0; v < verts.Length; v++)
            {
                int g = group[v]; if (g != 2 && g != 3) continue;
                var c = Vector3Int.FloorToInt(pwA[v] / cell); int best = -1; float bd = 99f;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    if (grid.TryGetValue(c + new Vector3Int(dx, dy, dz), out var lst)) foreach (var bv in lst) { float d2 = (pwA[bv] - pwA[v]).sqrMagnitude; if (d2 < bd) { bd = d2; best = bv; } }
                if (best >= 0 && bd < 0.04f * 0.04f && Vector3.Dot(pwA[v] - pwA[best], tr * nrm[best]) < -0.01f) { if (g == 2) armsInBody++; else handsInBody++; bodyHits.Add(pwA[v]); }
            }
        }
        // over-the-shoulder camera of the scene: is the centre of its view covered by the helmet or the tube?
        overShoulder = "-";
        if (hasOsCam)
        {
            var o = root.TransformPoint(osCamPosLocal); var dir = root.TransformDirection(osCamFwdLocal).normalized; bool helm = false, tube = false;
            for (int v = 0; v < verts.Length && !helm; v++) if (group[v] == 0) { var q = tp + tr * verts[v] - o; float along = Vector3.Dot(q, dir); if (along > 0f && (q - dir * along).magnitude < 0.03f) helm = true; }
            for (float t = 0.05f; t < 3f && !tube; t += 0.02f) { var l = w.InverseTransformPoint(o + dir * t); if (l.z > TubeRear && l.z < TubeFront && new Vector2(l.x, l.y - AxisY).magnitude < TubeRadius) tube = true; }
            overShoulder = helm && tube ? "tapado por casco y tubo" : helm ? "tapado por el casco" : tube ? "tapado por el tubo" : "libre";
        }
    }

    // ---------------------------------------------------------------- overlay
    readonly List<Vector3> ov = new List<Vector3>(); readonly List<Color> oc = new List<Color>(); readonly List<int> oi = new List<int>();
    void Cube(Vector3 p, float h, Color c)
    {
        int b = ov.Count;
        for (int i = 0; i < 8; i++) { ov.Add(p + new Vector3((i & 1) == 0 ? -h : h, (i & 2) == 0 ? -h : h, (i & 4) == 0 ? -h : h)); oc.Add(c); }
        int[] f = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
        foreach (var x in f) oi.Add(b + x);
    }
    void DrawOverlay(float s)
    {
        int zt = seeThrough ? 8 : 4; overlayMat.SetInt("_ZTest", zt); lineMat.SetInt("_ZTest", zt);
        ov.Clear(); oc.Clear(); oi.Clear();
        if (showHands)
        {
            Cube(rightPalm, 0.018f, new Color(0.2f, 0.5f, 1f)); Cube(leftPalm, 0.018f, new Color(0.2f, 1f, 1f));
            Cube(gripWorld, 0.016f, new Color(0.2f, 1f, 0.3f)); Cube(muzzleWorld, 0.022f, new Color(1f, 0.25f, 0.2f));
        }
        if (showHands && targetsValid) { Cube(rightTargetWorld, 0.010f, Color.white); Cube(leftTargetWorld, 0.010f, Color.white); }
        if (showPenetration) { foreach (var (p, c) in penPoints) Cube(p, 0.006f, c); foreach (var p in bodyHits) Cube(p, 0.005f, new Color(0.55f, 0.35f, 1f)); }
        overlayMesh.Clear(); overlayMesh.SetVertices(ov); overlayMesh.SetColors(oc); overlayMesh.SetTriangles(oi, 0); overlayMesh.RecalculateBounds();
        overlayMesh.bounds = new Bounds(root.position, Vector3.one * 50f);

        var w = weapon.transform;
        axisLine.enabled = forwardLine.enabled = showAxis;
        axisLine.SetPosition(0, w.TransformPoint(new Vector3(0f, AxisY, TubeRear))); axisLine.SetPosition(1, muzzleWorld + w.forward * 2.5f);
        forwardLine.SetPosition(0, muzzleWorld); forwardLine.SetPosition(1, muzzleWorld + root.forward * 2.5f);
        rightGapLine.enabled = leftGapLine.enabled = showHands;
        rightGapLine.SetPosition(0, rightPalm); rightGapLine.SetPosition(1, targetsValid ? rightTargetWorld : gripWorld);
        var ll = w.InverseTransformPoint(leftPalm); var radial = new Vector2(ll.x, ll.y - AxisY); radial = radial.sqrMagnitude > 1e-8f ? radial.normalized : Vector2.down;
        var tubePoint = w.TransformPoint(new Vector3(radial.x * TubeRadius, AxisY + radial.y * TubeRadius, Mathf.Clamp(ll.z, TubeRear, TubeFront)));
        leftGapLine.SetPosition(0, leftPalm); leftGapLine.SetPosition(1, targetsValid ? leftTargetWorld : tubePoint);
    }

    void UpdateCamera()
    {
        var target = focusWeapon ? Vector3.Lerp(gripWorld, muzzleWorld, 0.4f) : root.position + root.up * 1.05f;
        var dir = root.rotation * (Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * Vector3.forward);
        cam.transform.position = target + dir * distance; cam.transform.LookAt(target, pitch > 80f ? root.forward : root.up);
    }

    // ---------------------------------------------------------------- on-screen panel, keys, mouse
    void OnGUI()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown) HandleKey(e.keyCode);
        if (e.type == EventType.ScrollWheel) { Zoom(e.delta.y > 0 ? 1.1f : 1f / 1.1f); e.Use(); }
        if (e.type == EventType.MouseDrag && e.button == 1) { yaw += e.delta.x * 0.4f; pitch = Mathf.Clamp(pitch + e.delta.y * 0.4f, -60f, 89f); e.Use(); }

        if (showLabels && cam)
        {
            Label(gripWorld, "Empuñadura"); Label(muzzleWorld, "Boca del tubo"); Label(rightPalm, "Mano D"); Label(leftPalm, "Mano I");
            Label(B(HumanBodyBones.Head).position + root.up * 0.22f, "Casco"); Label(B(HumanBodyBones.Chest).position + root.forward * 0.2f, "Coraza");
        }
        if (!showPanel) { GUI.Label(new Rect(10, 10, 300, 22), "Tab: mostrar panel"); return; }

        GUILayout.BeginArea(new Rect(10, 10, 400, Screen.height - 20), GUI.skin.box);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label("<b>Inspección bazuca (solo prueba, sin IK)</b>", Rich());
        GUILayout.Label("Alternativa (1-4; C1 C2 C3: 5 6 7; E: 8)"); GUILayout.BeginHorizontal(); for (int i = 0; i < 8; i++) if (GUILayout.Toggle(alternative == i, AltButtons[i], "Button")) SetAlternative(i); GUILayout.EndHorizontal();
        GUILayout.Label(AltNames[alternative]);
        GUILayout.Label("Animación (Q W E)"); GUILayout.BeginHorizontal(); for (int i = 0; i < 3; i++) if (GUILayout.Toggle(clip == i, ClipNames[i], "Button") && clip != i) SetClip(i); GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(paused ? "Reanudar (Espacio)" : "Pausa (Espacio)")) paused = !paused;
        if (GUILayout.Button("◀ fotog. (,)")) Step(-1); if (GUILayout.Button("fotog. ▶ (.)")) Step(1);
        GUILayout.EndHorizontal();
        GUILayout.Label($"Tiempo {time:0.000} / {ClipLength:0.000} s   fotograma {Mathf.RoundToInt(time / FrameTime)} / {Mathf.RoundToInt(ClipLength / FrameTime)}");
        GUILayout.Label("Cámara (F L B T, rueda o +/- zoom, botón derecho: orbitar)"); GUILayout.BeginHorizontal(); for (int i = 0; i < 4; i++) if (GUILayout.Toggle(view == i, ViewNames[i], "Button") && view != i) SetView(i); GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal(); if (GUILayout.Button("Acercar (+)")) Zoom(1f / 1.2f); if (GUILayout.Button("Alejar (-)")) Zoom(1.2f); focusWeapon = GUILayout.Toggle(focusWeapon, "Centrar en arma (V)"); GUILayout.EndHorizontal();
        if (alternative == 6) { GUILayout.BeginHorizontal(); GUILayout.Label($"C3 adelanto {c3Forward * 100f:0} cm"); if (GUILayout.Button("-5")) C3Shift(-0.05f); if (GUILayout.Button("-1 (N)")) C3Shift(-0.01f); if (GUILayout.Button("+1 (M)")) C3Shift(0.01f); if (GUILayout.Button("+5")) C3Shift(0.05f); GUILayout.EndHorizontal(); }
        GUILayout.BeginHorizontal(); GUILayout.Label($"Escala ×{CurrentScale:0.0}"); if (GUILayout.Button("- ([)")) ScaleStep(-0.1f); if (GUILayout.Button("+ (])")) ScaleStep(0.1f); GUILayout.EndHorizontal();
        showHands = GUILayout.Toggle(showHands, " Puntos de agarre y manos (G)");
        showAxis = GUILayout.Toggle(showAxis, " Eje de la bazuca y frente del personaje (J)");
        showPenetration = GUILayout.Toggle(showPenetration, " Vértices dentro del arma (P)");
        showLabels = GUILayout.Toggle(showLabels, " Etiquetas (K)");
        seeThrough = GUILayout.Toggle(seeThrough, " Marcadores visibles a través del cuerpo (R)");
        bool h = GUILayout.Toggle(hideHelpers, " Ocultar cápsula, poste y réplicas (H)"); if (h != hideHelpers) { hideHelpers = h; ApplyHelpers(); }
        GUILayout.Space(4);
        GUILayout.Label("<b>Medición en este fotograma</b>", Rich());
        GUILayout.Label($"Bazuca pos {weaponPosLocal.ToString("F3")}  rot {weaponEulerLocal.ToString("F0")}  (respecto a la raíz)");
        GUILayout.Label($"Mano D → empuñadura {rightToGripCm:0} cm   Mano I → tubo {leftGapCm:0} cm a {leftAlongTubePct:0}% del tubo");
        GUILayout.Label($"Arma: largo {weaponLengthM:0.00} m ({lengthToHeightPct:0}% de la altura de 1,80 m), diámetro {weaponDiameterM:0.00} m");
        GUILayout.Label($"Codos: derecho {elbowRight:0}°  izquierdo {elbowLeft:0}°");
        GUILayout.Label($"Dirección: {Mathf.Abs(yawOffDeg):0}° {(yawOffDeg < 0 ? "a la izquierda" : "a la derecha")}, {Mathf.Abs(pitchDeg):0}° {(pitchDeg < 0 ? "abajo" : "arriba")}");
        GUILayout.Label($"Mira despejada: {crosshairDeg:0.0}° {(crosshairDeg < 0 ? "(el tubo TAPA el centro)" : crosshairDeg < 10 ? "(justo)" : "")}");
        GUILayout.Label($"Vértices dentro del arma: <color=#ff4444>casco {insideHelmet}</color>  <color=#ff9900>coraza {insideCoraza}</color>  <color=#ff44ff>brazos {insideArms}</color>", Rich());
        GUILayout.Label("Marcadores: azul mano D, cian mano I, verde empuñadura, rojo boca; línea amarilla = eje, blanca = frente", Small());
        if (alternative == 7) EPanel();
        GUILayout.Label("Tab: ocultar panel", Small());
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    Vector2 scroll;
    float Slider(string label, float v, float min, float max, string fmt = "0")
    {
        GUILayout.BeginHorizontal(); GUILayout.Label($"{label}: {v.ToString(fmt)}", GUILayout.Width(215)); v = GUILayout.HorizontalSlider(v, min, max); GUILayout.EndHorizontal(); return v;
    }
    void EPanel()
    {
        GUILayout.Space(6);
        GUILayout.Label("<b>E: IK y corrección de postura (prototipo)</b>", Rich());
        ikMaster = GUILayout.Toggle(ikMaster, " Corrección activa: corregida / original (I)");
        GUILayout.BeginHorizontal(); ikArms = GUILayout.Toggle(ikArms, " IK brazos"); headFix = GUILayout.Toggle(headFix, " Cabeza"); torsoFix = GUILayout.Toggle(torsoFix, " Torso"); GUILayout.EndHorizontal();
        animatorTransitions = GUILayout.Toggle(animatorTransitions, " Reproducir con transiciones del Animator, 0,2 s (X)");
        measureArmsInBody = GUILayout.Toggle(measureArmsInBody, " Medir brazos dentro del cuerpo");
        rightWeight = Slider("Peso IK brazo derecho", rightWeight, 0f, 1f, "0.00");
        leftWeight = Slider("Peso IK brazo izquierdo", leftWeight, 0f, 1f, "0.00");
        GUILayout.Label("Mano derecha (empuñadura)", Small());
        rightGripOffset.x = Slider("  lateral (m)", rightGripOffset.x, -0.06f, 0.08f, "0.000");
        rightGripOffset.y = Slider("  altura (m)", rightGripOffset.y, -0.06f, 0.06f, "0.000");
        rightGripOffset.z = Slider("  adelante (m)", rightGripOffset.z, -0.06f, 0.06f, "0.000");
        rightHandPitch = Slider("  inclinación nudillos (°)", rightHandPitch, -40f, 40f);
        rightHandRoll = Slider("  giro palma (°)", rightHandRoll, -40f, 40f);
        GUILayout.Label("Mano izquierda (bajo el tubo)", Small());
        leftAlongTube = Slider("  posición en el tubo (z local)", leftAlongTube, -0.2f, 0.7f, "0.00");
        leftAroundTube = Slider("  alrededor del tubo (°, + izq.)", leftAroundTube, -60f, 60f);
        leftClearance = Slider("  separación (m)", leftClearance, -0.02f, 0.05f, "0.000");
        leftFingerAngle = Slider("  dedos (0 cruzados, 90 adelante)", leftFingerAngle, 0f, 90f);
        GUILayout.Label("Codos", Small());
        rightElbowOut = Slider("  derecho hacia fuera (°)", rightElbowOut, 0f, 90f);
        leftElbowOut = Slider("  izquierdo hacia fuera (°)", leftElbowOut, 0f, 90f);
        elbowBack = Slider("  hacia atrás", elbowBack, -0.5f, 1f, "0.00");
        GUILayout.Label("Cabeza (40% cuello, 60% cabeza)", Small());
        headUp = Slider("  levantar (°)", headUp, -20f, 30f);
        headTilt = Slider("  inclinar a la izquierda (°)", headTilt, -20f, 30f);
        headTurn = Slider("  girar a la izquierda (°)", headTurn, -30f, 30f);
        GUILayout.Label("Torso (repartido en Spine, Chest, UpperChest)", Small());
        torsoTurn = Slider("  girar a la derecha (°)", torsoTurn, -30f, 30f);
        torsoBack = Slider("  inclinar atrás (°)", torsoBack, -15f, 15f);
        torsoLean = Slider("  inclinar a la izquierda (°)", torsoLean, -15f, 15f);
        GUILayout.Label($"Bazuca respecto al anclaje C2 en {ClipNames[clip]} (m, ejes del personaje)", Small());
        eClipOffset[clip].x = Slider("  derecha", eClipOffset[clip].x, -0.1f, 0.15f, "0.000");
        eClipOffset[clip].y = Slider("  arriba", eClipOffset[clip].y, -0.25f, 0.1f, "0.000");
        eClipOffset[clip].z = Slider("  adelante", eClipOffset[clip].z, -0.1f, 0.15f, "0.000");
        GUILayout.Label("<b>Resultado IK en este fotograma</b>", Rich());
        GUILayout.Label($"Mano D al objetivo {rightTargetErrCm:0.0} cm · alcance {ikRight.reach * 100f:0}%{(ikRight.unreachable ? " <color=#ff4444>FUERA DE ALCANCE</color>" : "")} · codo {elbowRight:0}° · muñeca {wristRight:0}° · giro brazo {ikRight.twistDeg:0}°", Rich());
        GUILayout.Label($"Mano I al objetivo {leftTargetErrCm:0.0} cm · alcance {ikLeft.reach * 100f:0}%{(ikLeft.unreachable ? " <color=#ff4444>FUERA DE ALCANCE</color>" : "")} · codo {elbowLeft:0}° · muñeca {wristLeft:0}° · giro brazo {ikLeft.twistDeg:0}°", Rich());
        GUILayout.Label($"Casco a {helmetClearCm:0.0} cm del tubo · brazos dentro del cuerpo {armsInBody}, manos {handsInBody} · cámara sobre el hombro: {overShoulder}");
        GUILayout.Label("Blanco = objetivos de agarre; violeta = brazo/mano dentro del cuerpo", Small());
    }

    GUIStyle Rich() => new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
    GUIStyle Small() => new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true };
    void Label(Vector3 world, string text)
    {
        var sp = cam.WorldToScreenPoint(world); if (sp.z <= 0) return;
        var r = new Rect(sp.x + 6, Screen.height - sp.y - 10, 120, 20);
        GUI.color = Color.black; GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text); GUI.color = Color.white; GUI.Label(r, text);
    }

    void HandleKey(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.Alpha1: case KeyCode.Alpha2: case KeyCode.Alpha3: case KeyCode.Alpha4: case KeyCode.Alpha5: case KeyCode.Alpha6: case KeyCode.Alpha7: SetAlternative(k - KeyCode.Alpha1); break;
            case KeyCode.N: C3Shift(-0.01f); break; case KeyCode.M: C3Shift(0.01f); break;
            case KeyCode.Alpha8: SetAlternative(7); break; case KeyCode.I: ikMaster = !ikMaster; break; case KeyCode.X: animatorTransitions = !animatorTransitions; break;
            case KeyCode.Q: SetClip(0); break; case KeyCode.W: SetClip(1); break; case KeyCode.E: SetClip(2); break;
            case KeyCode.Space: paused = !paused; break;
            case KeyCode.Comma: case KeyCode.LeftArrow: Step(-1); break; case KeyCode.Period: case KeyCode.RightArrow: Step(1); break;
            case KeyCode.F: SetView(0); break; case KeyCode.L: SetView(1); break; case KeyCode.B: SetView(2); break; case KeyCode.T: SetView(3); break;
            case KeyCode.Plus: case KeyCode.KeypadPlus: case KeyCode.Equals: Zoom(1f / 1.2f); break; case KeyCode.Minus: case KeyCode.KeypadMinus: Zoom(1.2f); break;
            case KeyCode.V: focusWeapon = !focusWeapon; break;
            case KeyCode.LeftBracket: ScaleStep(-0.1f); break; case KeyCode.RightBracket: ScaleStep(0.1f); break;
            case KeyCode.G: showHands = !showHands; break; case KeyCode.J: showAxis = !showAxis; break; case KeyCode.P: showPenetration = !showPenetration; break;
            case KeyCode.K: showLabels = !showLabels; break; case KeyCode.R: seeThrough = !seeThrough; break; case KeyCode.H: hideHelpers = !hideHelpers; ApplyHelpers(); break;
            case KeyCode.Tab: showPanel = !showPanel; break;
            default: return;
        }
        Event.current.Use();
    }
}
