using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Assets/_Scratch, stage 1 of the great sword): holds the real PF_Sword with both hands on top of the
/// Great Sword Idle / Run animations of the knight. Visual only, no gameplay.
/// Order of the corrections (after the Animator, every LateUpdate):
///  1. right arm: the animated grip is pushed away from the cuirass (offset blended Idle -> Run with the Speed parameter);
///  2. sword: placed in the right fist with a constant grip (hilt axis measured on the Mixamo X Bot), plus a small tilt
///     per state (Run: keeps the blade off the helmet);
///  3. left arm: ArmIK puts the left hand on the lower part of the hilt, fingers wrapped like the right hand.
/// Uses the existing ArmIK (Runtime) without modifying it.
/// Test controls: hold W = run, V = first / third person (same offsets as PlayerCameraMode), C = corrections on/off.
/// </summary>
[DefaultExecutionOrder(300)]
public class GreatSwordGripTest : MonoBehaviour
{
    public Animator animator;
    public Transform sword;                 // PF_Sword instance (prefab space: +Z = towards the tip, +Y = blade width)
    public bool corrections = true;
    public string speedParam = "Speed";

    [Header("Real sword (PF_Sword prefab space, metres along +Z)")]
    public float rightGripZ = 0.035f;       // right fist: upper part of the grip, under the guard (guard 0.12..0.22)
    public float leftGripZ = -0.065f;       // left fist: lower part of the grip, above the pommel (pommel -0.16..-0.10)

    [Header("Grip in the right fist (right-hand space: x finger direction, y knuckle line little->index, z = x cross y)")]
    public Vector3 hiltAxisIdle = new Vector3(0.548f, 0.835f, -0.055f);   // pommel -> tip, measured on the Mixamo X Bot (left fist -> right fist), Idle
    public Vector3 hiltAxisRun = new Vector3(0.20f, 0.93f, -0.30f);   // Run: Mixamo measured (-0.225, 0.939, -0.262), tilted ~26 deg forward so the guard clears the right forearm
    public Vector3 leftHandIdle = new Vector3(20.3f, 70.0f, 343.6f);   // left-hand basis relative to the right-hand basis (Euler), measured on the Mixamo X Bot, Idle
    public Vector3 leftHandRun = new Vector3(355.7f, 86.0f, 343.9f);    // same, Run
    [Range(0f, 1f)] public float leftWrapIdle = 1f;   // 1 = left fist fully wrapped like the Mixamo grip, lower = keeps more of the animated wrist
    [Range(0f, 1f)] public float leftWrapRun = 0.3f;
    public float leftHandRollIdle = 0f;   // degrees: turns the left fist around the hilt (it keeps gripping it), Idle
    public float leftHandRollRun = 0f;    // same, Run
    public float leftAutoRollMaxIdle = 0f; // degrees: the left fist may also turn around the hilt towards its forearm, up to this much, Idle (0 = off)
    public float leftAutoRollMaxRun = 45f;  // same, Run
    [Range(0f, 1f)] public float leftElbowSearchIdle = 0f;   // 0 = animated elbow plane; 1 = elbow placed where the forearm crosses the hilt most squarely (anatomical circle only), Idle
    [Range(0f, 1f)] public float leftElbowSearchRun = 1f;    // same, Run
    public float elbowSearchStay = 1.0f;    // cost of moving the elbow away from its animated place (limits forearm twist)
    public float elbowSearchTorso = 0.30f;   // metres: the elbow is kept at least this far from the spine line (hips -> neck)
    public float bladeRollIdle = 31f;  // degrees around the hilt, Idle (puts the edge in the vertical cutting plane)
    public float bladeRollRun = -30f;   // same, Run
    public Vector3 fistCentreInHand = new Vector3(0.08f, 0f, 0f);

    [Header("Corrections (character space: x right, y up, z forward), Idle -> Run")]
    public Vector3 handsOffsetIdle = new Vector3(-0.03f, 0.07f, 0.13f);
    public Vector3 handsOffsetRun = new Vector3(-0.04f, 0.02f, 0.14f);
    public Vector3 swordTiltIdle = Vector3.zero;                 // degrees (pitch back, yaw right, roll) around the fist
    public Vector3 swordTiltRun = new Vector3(0f, 0f, -30f);
    public float runBlendSpeed = 3.3f;
    [Header("Elbow direction for the IK (x = outwards, y = downwards, added to the animated elbow direction), Idle -> Run")]
    public Vector2 rightElbowIdle = new Vector2(0.7f, 0.5f);
    public Vector2 rightElbowRun = Vector2.zero;
    public Vector2 leftElbowIdle = new Vector2(1.2f, 0.3f);
    public Vector2 leftElbowRun = Vector2.zero;

    [Header("Test view")]
    public Camera viewCamera;
    public bool firstPerson;
    public Renderer[] bodyRenderers;
    static readonly Vector3 Pivot = new Vector3(0f, 1.45f, -0.10f), ThirdOffset = new Vector3(0.55f, 0.30f, -2.6f);

    // last solve (read by the test probes)
    public float RunWeight { get; private set; }
    public float LeftHandCorrection { get; private set; }   // how far the left hand had to move to reach the hilt (m)
    public ArmIK.Result LeftResult { get; private set; }
    public ArmIK.Result RightResult { get; private set; }

    Transform hips, neck, rUp, rLo, rHand, rMid, rIdx, rLit, lUp, lLo, lHand, lMid, lIdx, lLit;

    void Awake() => Bind();

    public void Bind()
    {
        if (!animator) return;
        Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
        hips = B(HumanBodyBones.Hips); neck = B(HumanBodyBones.Neck);
        rUp = B(HumanBodyBones.RightUpperArm); rLo = B(HumanBodyBones.RightLowerArm); rHand = B(HumanBodyBones.RightHand);
        rMid = B(HumanBodyBones.RightMiddleProximal); rIdx = B(HumanBodyBones.RightIndexProximal); rLit = B(HumanBodyBones.RightLittleProximal);
        lUp = B(HumanBodyBones.LeftUpperArm); lLo = B(HumanBodyBones.LeftLowerArm); lHand = B(HumanBodyBones.LeftHand);
        lMid = B(HumanBodyBones.LeftMiddleProximal); lIdx = B(HumanBodyBones.LeftIndexProximal); lLit = B(HumanBodyBones.LeftLittleProximal);
    }

    /// <summary>False: the test keys are ignored (remote player in the multiplayer preparation).</summary>
    [System.NonSerialized] public bool readInput = true;

    void Update()
    {
        var kb = Keyboard.current;
        if (!readInput || kb == null || !animator) return;
        animator.SetFloat(speedParam, kb.wKey.isPressed ? 1f : 0f);
        if (kb.vKey.wasPressedThisFrame) firstPerson = !firstPerson;
        if (kb.cKey.wasPressedThisFrame) corrections = !corrections;
    }

    void LateUpdate()
    {
        float target = animator ? Mathf.Clamp01(animator.GetFloat(speedParam)) : 0f;
        RunWeight = Mathf.MoveTowards(RunWeight, target, runBlendSpeed * Time.deltaTime);
        Apply(RunWeight);
        UpdateView();
    }

    /// <summary>Applies the hold on the current animated pose. runWeight 0 = Idle settings, 1 = Run settings.</summary>
    public void Apply(float runWeight)
    {
        if (!animator || !sword || rHand == null) return;
        RunWeight = runWeight;
        var root = animator.transform;
        runWeight = runWeight * runWeight * (3f - 2f * runWeight);   // ease in/out: no snap when a transition starts
        if (corrections)
        {
            // 1. right arm away from the cuirass (hand keeps its animated orientation)
            var off = root.TransformVector(Vector3.Lerp(handsOffsetIdle, handsOffsetRun, runWeight));
            var hint = ElbowHint(rUp, rLo, rHand, root, Vector2.Lerp(rightElbowIdle, rightElbowRun, runWeight), 1f);
            RightResult = ArmIK.SolveArm(rUp, rLo, rHand, rHand.position + off, rHand.rotation, hint, 1f);
        }
        // 2. sword in the right fist
        var frame = HandBasis(rHand, rMid, rIdx, rLit);
        var axisInHand = HiltAxisInHand(runWeight); var widthInHand = WidthInHand(axisInHand, Mathf.Lerp(bladeRollIdle, bladeRollRun, runWeight));
        Vector3 axis = frame * axisInHand, width = frame * widthInHand;
        var swordRot = Quaternion.LookRotation(axis, width);
        var tiltRot = Quaternion.identity;
        var fist = rHand.position + frame * fistCentreInHand;
        if (corrections)
        {
            var e = Vector3.Lerp(swordTiltIdle, swordTiltRun, runWeight);
            var tilt = Quaternion.AngleAxis(e.y, root.up) * Quaternion.AngleAxis(-e.x, root.right) * Quaternion.AngleAxis(e.z, root.forward);
            swordRot = tilt * swordRot; tiltRot = tilt;
        }
        sword.rotation = swordRot;
        sword.position = fist - swordRot * new Vector3(0f, 0f, rightGripZ);
        if (corrections)
        {
            // the tilt turns the fist with the sword
            var handInSword = Quaternion.Inverse(Quaternion.LookRotation(axis, width)) * rHand.rotation;
            var handPosInSword = Quaternion.Inverse(Quaternion.LookRotation(axis, width)) * (rHand.position - fist);
            var newHandRot = swordRot * handInSword; var newHandPos = fist + swordRot * handPosInSword;
            if ((newHandPos - rHand.position).sqrMagnitude > 1e-8f || Quaternion.Angle(newHandRot, rHand.rotation) > 0.01f)
            {
                var hint = ElbowHint(rUp, rLo, rHand, root, Vector2.Lerp(rightElbowIdle, rightElbowRun, runWeight), 1f);
                RightResult = ArmIK.SolveArm(rUp, rLo, rHand, newHandPos, newHandRot, hint, 1f);
            }
            // 3. left hand on the hilt: same wrap as the right fist (fingers and knuckle line), slid down the hilt
            var lFrame = HandBasis(lHand, lMid, lIdx, lLit);
            var lFist = lHand.position + lFrame * fistCentreInHand;
            var targetFist = sword.position + swordRot * new Vector3(0f, 0f, leftGripZ);
            LeftHandCorrection = (targetFist - lFist).magnitude;
            // left-hand orientation relative to the right fist, as in the Mixamo grip
            var lRel = Quaternion.Slerp(Quaternion.Euler(leftHandIdle), Quaternion.Euler(leftHandRun), runWeight);
            var hiltDir = swordRot * Vector3.forward;
            var lBasisWanted = Quaternion.AngleAxis(Mathf.Lerp(leftHandRollIdle, leftHandRollRun, runWeight), hiltDir) * tiltRot * frame * lRel;
            float autoMax = Mathf.Lerp(leftAutoRollMaxIdle, leftAutoRollMaxRun, runWeight);
            if (autoMax > 0f)
            {   // turn the fist around the hilt so its fingers line up with the forearm (elbow -> fist) as far as allowed
                var forearm = Vector3.ProjectOnPlane(targetFist - lLo.position, hiltDir); var fingers = Vector3.ProjectOnPlane(lBasisWanted * Vector3.right, hiltDir);
                if (forearm.sqrMagnitude > 1e-6f && fingers.sqrMagnitude > 1e-6f)
                    lBasisWanted = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, forearm, hiltDir), -autoMax, autoMax), hiltDir) * lBasisWanted;
            }
            var lHandRot = Quaternion.Slerp(lHand.rotation, lBasisWanted * (Quaternion.Inverse(lFrame) * lHand.rotation), Mathf.Lerp(leftWrapIdle, leftWrapRun, runWeight));
            var lHandPos = targetFist - lHandRot * (Quaternion.Inverse(lHand.rotation) * (lFrame * fistCentreInHand));
            var lHint = ElbowHint(lUp, lLo, lHand, root, Vector2.Lerp(leftElbowIdle, leftElbowRun, runWeight), -1f);
            float search = Mathf.Lerp(leftElbowSearchIdle, leftElbowSearchRun, runWeight);
            if (search > 0f) lHint = Vector3.Slerp(lHint.normalized, SquareElbow(lUp, lLo, lHand, lHandPos, hiltDir, lHint, -root.right, hips.position, neck.position, elbowSearchStay, elbowSearchTorso), search);
            LeftResult = ArmIK.SolveArm(lUp, lLo, lHand, lHandPos, lHandRot, lHint, 1f);
        }
    }

    /// <summary>Direction the elbow bends towards: the animated one, opened outwards (side = +1 right arm, -1 left arm) and downwards.</summary>
    static Vector3 ElbowHint(Transform up, Transform lo, Transform hand, Transform root, Vector2 open, float side)
    {
        var h = (lo.position - Vector3.Lerp(up.position, hand.position, 0.5f)).normalized;
        return h + root.right * (open.x * side) - root.up * open.y;
    }

    /// <summary>
    /// Elbow direction (for ArmIK) chosen on the arm's own circle of possible elbow positions: the forearm should cross the
    /// hilt as squarely as possible (so the wrist does not have to bend), staying close to the animated elbow and never
    /// turning the elbow towards the chest.
    /// </summary>
    static Vector3 SquareElbow(Transform up, Transform lo, Transform hand, Vector3 wristTarget, Vector3 hilt, Vector3 animatedHint, Vector3 outward, Vector3 spineA, Vector3 spineB, float stay, float torso)
    {
        Vector3 U = up.position; float a = (lo.position - U).magnitude, b = (hand.position - lo.position).magnitude;
        Vector3 toT = wristTarget - U; float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * ArmIK.MaxExtension);
        Vector3 ax = toT.normalized; float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 e1 = Vector3.ProjectOnPlane(animatedHint, ax).normalized; if (e1.sqrMagnitude < 1e-6f) return animatedHint;
        Vector3 e2 = Vector3.Cross(ax, e1), best = e1; float bestCost = float.MaxValue;
        for (int i = 0; i < 36; i++)
        {
            float ang = i * 10f * Mathf.Deg2Rad; Vector3 dir = Mathf.Cos(ang) * e1 + Mathf.Sin(ang) * e2;
            Vector3 elbow = U + ax * (a * cosA) + dir * (a * sinA); Vector3 fore = (U + ax * d - elbow).normalized;
            var sp = spineB - spineA; var onSpine = spineA + sp * Mathf.Clamp01(Vector3.Dot(elbow - spineA, sp) / sp.sqrMagnitude);
            float cost = Mathf.Abs(Vector3.Dot(fore, hilt))                         // 0 when the forearm is square to the hilt
                       + stay * (1f - Mathf.Cos(ang))                                // stay near the animated elbow
                       + 1.0f * Mathf.Max(0f, -Vector3.Dot(dir, outward))            // never towards the chest
                       + 10f * Mathf.Max(0f, torso - (elbow - onSpine).magnitude);   // keep the elbow out of the torso
            if (cost < bestCost) { bestCost = cost; best = dir; }
        }
        return best;
    }

    Vector3 HiltAxisInHand(float runWeight) => Vector3.Slerp(hiltAxisIdle.normalized, hiltAxisRun.normalized, runWeight).normalized;
    static Vector3 WidthInHand(Vector3 axisInHand, float roll) => Quaternion.AngleAxis(roll, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;

    /// <summary>Hand basis as a rotation: x = finger direction, y = knuckle line little -> index, z = x cross y.</summary>
    public static Quaternion HandBasis(Transform hand, Transform mid, Transform idx, Transform lit)
    {
        Vector3 x = (mid.position - hand.position).normalized;
        Vector3 y = Vector3.ProjectOnPlane(idx.position - lit.position, x).normalized;
        Vector3 z = Vector3.Cross(x, y);
        return Quaternion.LookRotation(z, y);   // LookRotation(z, y) maps local +Z->z, +Y->y, hence +X->x
    }

    void UpdateView()
    {
        if (!viewCamera || !animator) return;
        var root = animator.transform;
        var pivot = root.TransformPoint(Pivot);
        if (firstPerson) viewCamera.transform.SetPositionAndRotation(pivot, root.rotation);
        else viewCamera.transform.SetPositionAndRotation(pivot + root.rotation * new Vector3(ThirdOffset.x, ThirdOffset.y, 0f) + root.forward * ThirdOffset.z, root.rotation);
        if (bodyRenderers != null) foreach (var r in bodyRenderers) if (r) r.shadowCastingMode = firstPerson ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
    }
}
