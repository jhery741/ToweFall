using System.Collections.Generic;
using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// TEST ONLY (Assets/_Scratch, great sword stage 2B): first-person presentation of the great sword.
///
/// Two bodies, separated per camera (same method as the bazooka FirstPersonRig test):
///  - The real knight with the approved third-person hold (GreatSwordGripTest, untouched) is what every other camera sees.
///    For the first-person camera it and its sword only cast shadows.
///  - A copy of the knight (FP_KnightUpperBody mesh: torso, shoulders, arms and hands; no head or legs) fixed under the
///    first-person camera, playing the same Idle / Run as the knight, holding a second PF_Sword at its real size in front
///    of the view. Only the first-person camera draws it, without shadows.
/// The sword pose is set in camera space; its sway comes from the copy's own chest motion (so it follows the Idle
/// breathing and the Run steps), smoothed and limited. Both hands keep the two-handed grip measured on the Mixamo grip
/// (GreatSwordGripTest values) and the arms are solved with ArmIK (never stretched). Entering first person raises the
/// sword from below instead of popping it in. Rotations only on the copy's bones; the copy's root is placed so its neck
/// sits at a fixed point under the camera.
/// </summary>
[DefaultExecutionOrder(320)]
public class GreatSwordFirstPerson : MonoBehaviour
{
    [Header("References")]
    public GreatSwordGripTest grip;          // third-person hold: grip constants and the first/third person flag (read only)
    public Camera firstPersonCamera;
    public GameObject swordPrefab;           // PF_Sword
    [Tooltip("Knight mesh without head, neck, hips and legs (FP_KnightUpperBody.asset, generated in the editor; the FBX mesh is not readable at run time).")]
    public Mesh firstPersonMesh;

    [Header("Upper body under the camera (camera space)")]
    public Vector3 neckOffset = new Vector3(0f, -0.18f, 0.14f);

    [Header("Sword in front of the view (camera space, real size)")]
    public Vector3 rightFist = new Vector3(0.15f, -0.05f, 0.38f);        // centre of the right fist on the hilt
    public Vector3 bladeDirection = new Vector3(-0.65f, 0.50f, 0.55f);   // pommel -> tip
    public float bladeRoll = 35f;
    [Tooltip("Fists on the hilt in first person (PF_Sword +Z, metres; grip -0.10..0.12). Wider than in third person so the two fists read as two hands.")]
    public float rightGripZ = 0.07f, leftGripZ = -0.065f;                                         // degrees around the blade: how much of the flat faces the camera

    [Header("Arms")]
    [Tooltip("Elbows: degrees from straight down towards the outside, and backwards (camera axes).")]
    public float rightElbowOut = 55f, leftElbowOut = 40f, elbowBack = 0.3f;
    [Tooltip("Each fist may turn around the hilt towards its forearm up to this many degrees (it keeps gripping the hilt), so the wrists stay natural.")]
    public float handRollMax = 60f;
    [Tooltip("Cost of moving the elbow away from the requested direction (higher = elbows stay where requested, lower = more natural wrists).")]
    public float elbowStay = 0.3f;

    [Header("Motion")]
    [Tooltip("How much of the copy's chest motion (Idle breathing, Run steps) moves the sword.")]
    public float sway = 0.5f;
    public float swayMax = 0.04f;              // metres
    public float swaySmoothing = 0.5f;         // seconds: time constant of the reference the sway is measured from
    public float raiseTime = 0.25f;            // seconds to raise the sword when entering first person
    public Vector3 loweredOffset = new Vector3(0.03f, -0.15f, -0.05f);
    public float loweredPitch = 25f;

    // results (read by the test probes)
    public bool Ready { get; private set; }
    public bool FirstPersonActive { get; private set; }
    public float Raise { get; private set; }
    public ArmIK.Result RightResult { get; private set; }
    public ArmIK.Result LeftResult { get; private set; }
    public Transform Copy => copyRoot;
    public Transform Sword => fpSword;
    public SkinnedMeshRenderer CopyRenderer => copyBody;
    public Animator CopyAnimator => copyAnim;
    public Vector3 RightFistPoint => Fist(cRH, cRMid, cRIdx, cRLit);
    public Vector3 LeftFistPoint => Fist(cLH, cLMid, cLIdx, cLLit);
    public Vector3 RightHiltPoint => fpSword.TransformPoint(new Vector3(0f, 0f, rightGripZ));
    public Vector3 LeftHiltPoint => fpSword.TransformPoint(new Vector3(0f, 0f, leftGripZ));

    Transform copyRoot, fpSword, cNeck, cChest, cRU, cRL, cRH, cLU, cLL, cLH, cRMid, cRIdx, cRLit, cLMid, cLIdx, cLLit;
    Animator source, copyAnim; SkinnedMeshRenderer srcBody, copyBody;
    Renderer[] srcSwordRenderers, fpSwordRenderers; ShadowCastingMode srcBodyShadows; ShadowCastingMode[] srcSwordShadows;
    Vector3 neckInRoot, chestRef; bool chestRefSet; Vector3 swayNow;

    void Start()
    {
        if (grip == null || grip.animator == null || firstPersonCamera == null || swordPrefab == null) { Debug.LogWarning("[GreatSwordFirstPerson] Missing references.", this); enabled = false; return; }
        source = grip.animator; srcBody = source.GetComponentInChildren<SkinnedMeshRenderer>();
        if (firstPersonMesh == null || firstPersonMesh.vertexCount != srcBody.sharedMesh.vertexCount) { Debug.LogWarning("[GreatSwordFirstPerson] First-person mesh missing or not matching the knight mesh.", this); enabled = false; return; }

        // copy of the knight (model + Animator with the same controller), scripts removed
        var clone = Instantiate(source.gameObject, source.transform.parent);
        clone.name = source.name + " (primera persona, runtime)"; clone.hideFlags = HideFlags.DontSave;
        foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
        copyRoot = clone.transform; copyAnim = clone.GetComponent<Animator>(); copyAnim.applyRootMotion = false; copyAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        copyBody = clone.GetComponentInChildren<SkinnedMeshRenderer>();
        Transform C(HumanBodyBones b) => copyAnim.GetBoneTransform(b);
        cNeck = C(HumanBodyBones.Neck); cChest = C(HumanBodyBones.Chest) ? C(HumanBodyBones.Chest) : C(HumanBodyBones.Spine);
        cRU = C(HumanBodyBones.RightUpperArm); cRL = C(HumanBodyBones.RightLowerArm); cRH = C(HumanBodyBones.RightHand);
        cLU = C(HumanBodyBones.LeftUpperArm); cLL = C(HumanBodyBones.LeftLowerArm); cLH = C(HumanBodyBones.LeftHand);
        cRMid = C(HumanBodyBones.RightMiddleProximal); cRIdx = C(HumanBodyBones.RightIndexProximal); cRLit = C(HumanBodyBones.RightLittleProximal);
        cLMid = C(HumanBodyBones.LeftMiddleProximal); cLIdx = C(HumanBodyBones.LeftIndexProximal); cLLit = C(HumanBodyBones.LeftLittleProximal);
        copyBody.sharedMesh = firstPersonMesh; copyBody.shadowCastingMode = ShadowCastingMode.Off; copyBody.updateWhenOffscreen = true; copyBody.forceRenderingOff = true;
        neckInRoot = Quaternion.Inverse(copyRoot.rotation) * (cNeck.position - copyRoot.position);

        // second PF_Sword (real size), no colliders or scripts
        var w = Instantiate(swordPrefab);
        w.name = "PF_Sword (primera persona, runtime)"; w.hideFlags = HideFlags.DontSave;
        foreach (var c in w.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var mb in w.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
        fpSword = w.transform; fpSwordRenderers = w.GetComponentsInChildren<Renderer>(true);
        foreach (var r in fpSwordRenderers) { r.shadowCastingMode = ShadowCastingMode.Off; r.forceRenderingOff = true; }

        srcSwordRenderers = grip.sword != null ? grip.sword.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        srcSwordShadows = new ShadowCastingMode[srcSwordRenderers.Length]; for (int i = 0; i < srcSwordRenderers.Length; i++) srcSwordShadows[i] = srcSwordRenderers[i].shadowCastingMode;
        srcBodyShadows = srcBody.shadowCastingMode;
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        Ready = true;
    }

    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        if (srcBody != null) srcBody.shadowCastingMode = srcBodyShadows;
        if (srcSwordRenderers != null) for (int i = 0; i < srcSwordRenderers.Length; i++) if (srcSwordRenderers[i] != null) srcSwordRenderers[i].shadowCastingMode = srcSwordShadows[i];
        if (copyRoot != null) Destroy(copyRoot.gameObject);
        if (fpSword != null) Destroy(fpSword.gameObject);
    }

    void LateUpdate() => Step(Time.deltaTime);

    /// <summary>One frame of the presentation (called by LateUpdate; public so the test probes can drive it frame by frame).</summary>
    public void Step(float dt)
    {
        if (!Ready) return;
        // the copy plays what the knight plays (same controller and parameter)
        copyAnim.SetFloat(grip.speedParam, source.GetFloat(grip.speedParam));
        bool fp = grip.firstPerson;
        Raise = fp ? Mathf.MoveTowards(Raise, 1f, dt / Mathf.Max(0.01f, raiseTime)) : 0f;
        Solve(dt);
        FirstPersonActive = fp;
    }

    /// <summary>Places the copy, the sword and both arms for the current camera and animated pose. Public for the test probes.</summary>
    public void Solve(float dt)
    {
        var cam = firstPersonCamera.transform;
        // upper body fixed to the camera: neck at neckOffset
        copyRoot.SetPositionAndRotation(cam.TransformPoint(neckOffset) - cam.rotation * neckInRoot, cam.rotation);

        // sway from the copy's chest motion (camera space), measured against a slow moving reference
        var chestLocal = copyRoot.InverseTransformPoint(cChest.position);
        if (!chestRefSet || dt <= 0f) { chestRef = chestLocal; chestRefSet = true; }
        else chestRef = Vector3.Lerp(chestRef, chestLocal, 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, swaySmoothing)));
        swayNow = Vector3.ClampMagnitude((chestLocal - chestRef) * sway, swayMax);

        // sword pose in camera space, raised in when entering first person
        float e = Raise * Raise * (3f - 2f * Raise);
        var dir = bladeDirection.normalized;
        var width = Quaternion.AngleAxis(bladeRoll, dir) * Vector3.ProjectOnPlane(Vector3.right, dir).normalized;
        var localRot = Quaternion.AngleAxis(-(1f - e) * loweredPitch, Vector3.right) * Quaternion.LookRotation(dir, width);
        var fistLocal = rightFist + swayNow + (1f - e) * loweredOffset;
        var swordRot = cam.rotation * localRot;
        fpSword.SetPositionAndRotation(cam.TransformPoint(fistLocal) - swordRot * new Vector3(0f, 0f, rightGripZ), swordRot);

        // hands: same two-handed grip as the third-person hold (Idle values), arms with ArmIK
        var axisInHand = grip.hiltAxisIdle.normalized;
        var widthInHand = Quaternion.AngleAxis(grip.bladeRollIdle, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;
        var rBasis = swordRot * Quaternion.Inverse(Quaternion.LookRotation(axisInHand, widthInHand));
        var lBasis = rBasis * Quaternion.Euler(grip.leftHandIdle);
        Vector3 Hint(float outDeg, float side) => (-cam.up * Mathf.Cos(outDeg * Mathf.Deg2Rad) + cam.right * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - cam.forward * elbowBack).normalized;
        var hilt = swordRot * Vector3.forward;
        RightResult = PlaceHand(cRU, cRL, cRH, cRMid, cRIdx, cRLit, rBasis, RightHiltPoint, Hint(rightElbowOut, 1f), hilt, 1f);
        LeftResult = PlaceHand(cLU, cLL, cLH, cLMid, cLIdx, cLLit, lBasis, LeftHiltPoint, Hint(leftElbowOut, -1f), hilt, -1f);
    }

    /// <summary>
    /// Puts one fist on the hilt. The elbow (on the arm's own circle of possible positions, so the arm is never stretched)
    /// and the turn of the fist around the hilt are chosen together so that the hand lines up with its forearm (natural
    /// wrist), staying close to the requested elbow direction, never above the shoulder and never towards the chest.
    /// </summary>
    ArmIK.Result PlaceHand(Transform up, Transform lo, Transform hand, Transform mid, Transform idx, Transform lit, Quaternion wantedBasis, Vector3 hiltPoint, Vector3 hint, Vector3 hilt, float side)
    {
        var cam = firstPersonCamera.transform;
        var handInBasis = Quaternion.Inverse(GreatSwordGripTest.HandBasis(hand, mid, idx, lit)) * hand.rotation;
        Vector3 U = up.position; float a = (lo.position - U).magnitude, b = (hand.position - lo.position).magnitude;
        var wrist0 = hiltPoint - wantedBasis * grip.fistCentreInHand;
        Vector3 toT = wrist0 - U; float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * ArmIK.MaxExtension);
        Vector3 ax = toT.normalized; float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 e1 = Vector3.ProjectOnPlane(hint, ax).normalized, e2 = Vector3.Cross(ax, e1);
        Vector3 bestDir = e1; var bestBasis = wantedBasis; float bestCost = float.MaxValue;
        for (int i = 0; i < 36; i++)
        {
            float ang = i * 10f * Mathf.Deg2Rad; Vector3 dir = Mathf.Cos(ang) * e1 + Mathf.Sin(ang) * e2;
            Vector3 elbow = U + ax * (a * cosA) + dir * (a * sinA); Vector3 f = (U + ax * d - elbow).normalized;
            var basis = wantedBasis;
            var fingers = Vector3.ProjectOnPlane(basis * Vector3.right, hilt); var fp = Vector3.ProjectOnPlane(f, hilt);
            if (handRollMax > 0f && fingers.sqrMagnitude > 1e-6f && fp.sqrMagnitude > 1e-6f)
                basis = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, fp, hilt), -handRollMax, handRollMax), hilt) * basis;
            float flex = Vector3.Angle(f, basis * Vector3.right);
            float cost = flex / 90f
                       + elbowStay * (1f - Mathf.Cos(ang))                                        // near the requested elbow direction
                       + 5f * Mathf.Max(0f, Vector3.Dot(elbow - U, cam.up) - 0.02f)               // not above the shoulder
                       + 2f * Mathf.Max(0f, -Vector3.Dot(dir, cam.right * side));                 // not towards the chest
            if (cost < bestCost) { bestCost = cost; bestDir = dir; bestBasis = basis; }
        }
        var handRot = bestBasis * handInBasis;
        var handPos = hiltPoint - bestBasis * grip.fistCentreInHand;
        return ArmIK.SolveArm(up, lo, hand, handPos, handRot, bestDir, 1f);
    }

    Vector3 Fist(Transform hand, Transform mid, Transform idx, Transform lit) => hand.position + GreatSwordGripTest.HandBasis(hand, mid, idx, lit) * grip.fistCentreInHand;

    void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        if (!Ready || srcBody == null) return;
        bool fpView = FirstPersonActive && cam == firstPersonCamera;
        srcBody.shadowCastingMode = fpView ? ShadowCastingMode.ShadowsOnly : srcBodyShadows;
        for (int i = 0; i < srcSwordRenderers.Length; i++) if (srcSwordRenderers[i] != null) srcSwordRenderers[i].shadowCastingMode = fpView ? ShadowCastingMode.ShadowsOnly : srcSwordShadows[i];
        copyBody.forceRenderingOff = !fpView;
        foreach (var r in fpSwordRenderers) if (r != null) r.forceRenderingOff = !fpView;
    }
}
