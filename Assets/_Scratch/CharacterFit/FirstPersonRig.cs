using System.Collections.Generic;
using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.Rendering;

// TEST ONLY (CharacterFit_PlayerTest). First-person-only hold of the bazooka, isolated from pose E.
//
// Two bodies, separated per camera:
//  - The knight with pose E (BazookaHoldPose, untouched) is what every other camera sees (spectators, Scene view,
//    and in a networked game every other player). For the first-person camera it only casts its shadow.
//  - A copy of the knight built at run time (no head, neck or legs) whose upper body is fixed to the first-person
//    camera, holding a second PF_Bazooka at the shoulder, at face height. Only the first-person camera draws it.
// The copy keeps a static Rifle Idle upper body captured from its own Animator at start (no run sway), so the hold
// is the same at every pitch and while running. Arms use ArmIK (never stretched). Rotations only on bones; the copy's
// root is placed so that its neck sits at a fixed point under the camera.
//
// Shot origin: while the first-person view is the active one, the gameplay Muzzle is placed on the muzzle of the
// first-person bazooka (camera space, so no frame of delay). Otherwise VisualMuzzleSync keeps it on the pose-E muzzle.
// Bazooka.cs, the Muzzle object, pose E and the shooting logic are not modified.
[DefaultExecutionOrder(300)]
public class FirstPersonRig : MonoBehaviour
{
    [Header("References")]
    public Animator source;                 // knight with pose E
    public BazookaHoldPose sourcePose;      // only read (bazooka renderers, geometry constants)
    public Camera firstPersonCamera;        // PlayerCamera
    public Camera thirdPersonCamera;        // spectator camera: when it is enabled the first-person view is not shown
    public Transform muzzle;                // gameplay Muzzle (Bazooka.cs)
    public GameObject bazookaPrefab;        // PF_Bazooka
    [Tooltip("Knight mesh without head, neck, hips and legs, generated in the editor (FP_KnightUpperBody.asset). The FBX mesh is not readable at run time.")]
    public Mesh firstPersonMesh;

    [Header("Upper body fixed to the camera (camera space, metres / degrees)")]
    public Vector3 neckOffset = new Vector3(0f, -0.14f, 0.12f);
    public float bodyYaw = 0f, bodyLean = 0f;

    [Header("Bazooka at the shoulder (camera space)")]
    public Vector3 gripOffset = new Vector3(0.14f, -0.20f, 0.38f);
    public float weaponScale = 0.6f;
    public Vector3 rightGripOffset = new Vector3(0.035f, 0f, 0f);
    [Tooltip("Left palm along the tube, weapon local z at scale 1 (0 = above the grip).")] public float leftAlongTube = 0.35f;
    [Tooltip("Left palm around the tube, degrees (0 = under it, + towards the left side, the side the camera sees).")] public float leftAroundTube = 70f;
    public float leftClearance = 0.03f, leftFingerAngle = 90f;
    [Tooltip("Elbows: degrees from straight down towards the outside, and backwards (camera axes).")] public float rightElbowOut = 60f, leftElbowOut = 40f, elbowBack = 0.3f;

    // results
    public ArmIK.Result RightResult { get; private set; }
    public ArmIK.Result LeftResult { get; private set; }
    public Vector3 RightTarget { get; private set; }
    public Vector3 LeftTarget { get; private set; }
    public bool FirstPersonActive { get; private set; }
    public Transform Copy => copyRoot;
    public Transform Weapon => fpWeapon;
    public SkinnedMeshRenderer CopyRenderer => copyBody;
    public Vector3 FirstPersonMuzzle => fpWeapon != null ? fpWeapon.TransformPoint(new Vector3(0f, BazookaHoldPose.AxisY, BazookaHoldPose.MuzzleZ)) : Vector3.zero;
    public bool Ready => ready;

    static readonly Vector3 PalmR = new Vector3(0.342f, 0.042f, 0.939f), PalmL = new Vector3(-0.081f, 0.043f, -0.996f);

    Transform copyRoot, fpWeapon, cNeck, cRU, cRL, cRH, cLU, cLL, cLH, cRMid, cLMid;
    Animator copyAnim; SkinnedMeshRenderer srcBody, copyBody;
    Transform[] copyBones; Quaternion[] tplRot; Vector3[] tplPos; Vector3 neckInRoot;
    Renderer[] srcWeaponRenderers, fpWeaponRenderers; ShadowCastingMode srcBodyShadows; ShadowCastingMode[] srcWeaponShadows;
    int warmup = 8; bool ready;

    void Start()
    {
        if (source == null || firstPersonCamera == null || bazookaPrefab == null) { Debug.LogWarning("[FirstPersonRig] Missing references.", this); enabled = false; return; }
        srcBody = source.GetComponentInChildren<SkinnedMeshRenderer>();
        // copy of the knight (model + Animator only), next to the original
        var clone = Instantiate(source.gameObject, source.transform.parent);
        clone.name = source.name + " (primera persona, runtime)"; clone.hideFlags = HideFlags.DontSave;
        foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
        copyRoot = clone.transform; copyAnim = clone.GetComponent<Animator>();
        copyBody = clone.GetComponentInChildren<SkinnedMeshRenderer>();
        copyBones = copyBody.bones;
        Transform C(HumanBodyBones b) { var t = source.GetBoneTransform(b); return t == null ? null : copyRoot.Find(Path(source.transform, t)); }
        cNeck = C(HumanBodyBones.Neck); cRU = C(HumanBodyBones.RightUpperArm); cRL = C(HumanBodyBones.RightLowerArm); cRH = C(HumanBodyBones.RightHand);
        cLU = C(HumanBodyBones.LeftUpperArm); cLL = C(HumanBodyBones.LeftLowerArm); cLH = C(HumanBodyBones.LeftHand);
        cRMid = C(HumanBodyBones.RightMiddleProximal); cLMid = C(HumanBodyBones.LeftMiddleProximal);

        // first-person mesh (no head, neck, hips or legs), generated in the editor: same vertices and bones as the FBX mesh
        if (firstPersonMesh == null || firstPersonMesh.vertexCount != srcBody.sharedMesh.vertexCount)
        { Debug.LogWarning("[FirstPersonRig] First-person mesh missing or not matching the knight mesh.", this); Destroy(clone); enabled = false; return; }
        copyBody.sharedMesh = firstPersonMesh; copyBody.shadowCastingMode = ShadowCastingMode.Off; copyBody.updateWhenOffscreen = true; copyBody.forceRenderingOff = true;

        // second PF_Bazooka, child of the first-person camera (no colliders, no scripts)
        var w = Instantiate(bazookaPrefab, firstPersonCamera.transform);
        w.name = "PF_Bazooka (primera persona, runtime)"; w.hideFlags = HideFlags.DontSave;
        foreach (var c in w.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var mb in w.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
        foreach (var t in w.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        fpWeapon = w.transform;
        fpWeaponRenderers = w.GetComponentsInChildren<Renderer>(true);
        foreach (var r in fpWeaponRenderers) { r.shadowCastingMode = ShadowCastingMode.Off; r.forceRenderingOff = true; }
        srcWeaponRenderers = sourcePose != null && sourcePose.Weapon != null ? sourcePose.Weapon.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        srcWeaponShadows = new ShadowCastingMode[srcWeaponRenderers.Length]; for (int i = 0; i < srcWeaponRenderers.Length; i++) srcWeaponShadows[i] = srcWeaponRenderers[i].shadowCastingMode;
        srcBodyShadows = srcBody.shadowCastingMode;
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
    }

    static string Path(Transform root, Transform t) { var parts = new List<string>(); while (t != null && t != root) { parts.Insert(0, t.name); t = t.parent; } return string.Join("/", parts); }

    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        if (srcBody != null) srcBody.shadowCastingMode = srcBodyShadows;
        if (srcWeaponRenderers != null) for (int i = 0; i < srcWeaponRenderers.Length; i++) if (srcWeaponRenderers[i] != null) srcWeaponRenderers[i].shadowCastingMode = srcWeaponShadows[i];
        if (copyRoot != null) Destroy(copyRoot.gameObject);
        if (fpWeapon != null) Destroy(fpWeapon.gameObject);
    }

    void LateUpdate()
    {
        if (copyRoot == null) return;
        if (!ready)
        {   // let the copy's own Animator play the default state (Rifle Idle) for a few frames, then freeze that pose as template
            if (--warmup > 0) return;
            tplRot = new Quaternion[copyBones.Length]; tplPos = new Vector3[copyBones.Length];
            for (int i = 0; i < copyBones.Length; i++) if (copyBones[i] != null) { tplRot[i] = copyBones[i].localRotation; tplPos[i] = copyBones[i].localPosition; }
            copyAnim.enabled = false;
            neckInRoot = Quaternion.Inverse(copyRoot.rotation) * (cNeck.position - copyRoot.position);
            ready = true;
        }
        for (int i = 0; i < copyBones.Length; i++) if (copyBones[i] != null) { copyBones[i].localRotation = tplRot[i]; copyBones[i].localPosition = tplPos[i]; }

        // upper body fixed to the camera: neck at neckOffset, body turned by yaw / lean
        var cam = firstPersonCamera.transform;
        var rootRot = cam.rotation * Quaternion.Euler(bodyLean, bodyYaw, 0f);
        copyRoot.SetPositionAndRotation(cam.TransformPoint(neckOffset) - rootRot * neckInRoot, rootRot);

        // bazooka at the shoulder, along the view
        fpWeapon.localRotation = Quaternion.identity; fpWeapon.localScale = Vector3.one * weaponScale;
        fpWeapon.localPosition = gripOffset - BazookaHoldPose.GripLocal * weaponScale;

        // hands: same grip as pose E (right palm on the grip, left palm under the tube), arms solved with ArmIK
        var wr = fpWeapon.rotation; float s = weaponScale;
        RightTarget = fpWeapon.TransformPoint(BazookaHoldPose.GripLocal) + wr * rightGripOffset;
        var axisPt = new Vector3(0f, BazookaHoldPose.AxisY, leftAlongTube);
        var radial = Quaternion.AngleAxis(-leftAroundTube, Vector3.forward) * Vector3.down;
        LeftTarget = fpWeapon.TransformPoint(axisPt + radial * (BazookaHoldPose.TubeRadius + leftClearance / s));
        Vector3 rPalm = Palm(cRH, cRMid, PalmR), lPalm = Palm(cLH, cLMid, PalmL);
        Vector3 palmOffR = Quaternion.Inverse(cRH.rotation) * (rPalm - cRH.position), palmOffL = Quaternion.Inverse(cLH.rotation) * (lPalm - cLH.position);
        Vector3 fingR = Quaternion.Inverse(cRH.rotation) * (cRMid.position - cRH.position), fingL = Quaternion.Inverse(cLH.rotation) * (cLMid.position - cLH.position);
        var rRot = ArmIK.HandRotation(fingR, PalmR, wr * Vector3.forward, wr * Vector3.left);
        var lRot = ArmIK.HandRotation(fingL, PalmL, wr * (Quaternion.AngleAxis(-leftFingerAngle, Vector3.up) * Vector3.right), (fpWeapon.TransformPoint(axisPt) - LeftTarget).normalized);
        Vector3 Hint(float outDeg, float side) => (-cam.up * Mathf.Cos(outDeg * Mathf.Deg2Rad) + cam.right * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - cam.forward * elbowBack).normalized;
        RightResult = ArmIK.SolveArm(cRU, cRL, cRH, RightTarget - rRot * palmOffR, rRot, Hint(rightElbowOut, 1f), 1f);
        LeftResult = ArmIK.SolveArm(cLU, cLL, cLH, LeftTarget - lRot * palmOffL, lRot, Hint(leftElbowOut, -1f), 1f);

        // shot origin follows the view the player is using
        FirstPersonActive = firstPersonCamera.isActiveAndEnabled && !(thirdPersonCamera != null && thirdPersonCamera.isActiveAndEnabled);
        if (FirstPersonActive && muzzle != null) muzzle.position = FirstPersonMuzzle;
    }

    public Vector3 RightPalmPoint => Palm(cRH, cRMid, PalmR);
    public Vector3 LeftPalmPoint => Palm(cLH, cLMid, PalmL);
    static Vector3 Palm(Transform hand, Transform mid, Vector3 palmLocal) => Vector3.Lerp(hand.position, mid.position, 0.6f) + hand.TransformDirection(palmLocal).normalized * 0.025f;

    void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        if (!ready || srcBody == null) return;
        bool fp = cam == firstPersonCamera;
        srcBody.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : srcBodyShadows;
        for (int i = 0; i < srcWeaponRenderers.Length; i++) if (srcWeaponRenderers[i] != null) srcWeaponRenderers[i].shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : srcWeaponShadows[i];
        copyBody.forceRenderingOff = !fp;
        foreach (var r in fpWeaponRenderers) if (r != null) r.forceRenderingOff = !fp;
    }
}
