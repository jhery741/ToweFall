using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Assets/_Scratch, great sword stage 3B): normal attack (normal.fbx, two horizontal two-handed slashes).
/// Works on top of the approved holds without modifying them:
///  - GreatSwordGripTest (third person, order 300) keeps doing Idle / Run. Before it runs, the animated arm pose is saved
///    (order 290); after it (order 310) the arms are blended from its hold towards the animated attack pose with the attack
///    weight (Animator transition), and the attack hold is applied: sword in the right fist following the Mixamo grip frame by
///    frame, blade kept off the helmet, left fist on the hilt with ArmIK (turn around the hilt + elbow search, as in stage 2A).
///  - GreatSwordFirstPerson (first person, order 320) keeps the camera-only copy. The copy plays the same attack (same
///    trigger); after it (order 330) the first-person sword is moved in camera space by the copy's own attack motion (same
///    timing, so the same impact frames), kept away from the eye, and both copy hands are put back on the hilt.
/// Impact windows are only marked (frames, normalized time, optional visual marker). No damage, hitboxes or collisions.
/// Test controls: left mouse or F = attack; U = while running, full body (base layer) / upper body (masked layer).
/// </summary>
[DefaultExecutionOrder(310)]
public class GreatSwordAttackTest : MonoBehaviour
{
    [Header("References")]
    public GreatSwordGripTest grip;
    public GreatSwordFirstPerson firstPerson;

    [Header("Animator (AC_GreatSword_Test)")]
    public string attackTrigger = "Attack", upperBodyParam = "UpperBodyAttack", attackState = "Attack";
    public int upperLayer = 1;
    [Tooltip("While running: false = full-body attack (base layer), true = upper-body layer over the running legs.")]
    public bool upperBodyWhileRunning = false;
    public float upperLayerFade = 0.10f;

    [Header("Impact windows (clip frames, 30 fps, 39 frames) - reference only, no combat logic")]
    public Vector2Int firstSlash = new Vector2Int(5, 8);
    public Vector2Int secondSlash = new Vector2Int(18, 22);
    public int clipFrames = 39;
    public bool showImpactMarker = true;

    [Header("Mixamo grip per frame (measured on the X Bot: hilt axis in the right-hand basis, left-hand basis relative to the right)")]
    public Vector3[] hiltAxisPerFrame = { new Vector3(0.547f, 0.836f, -0.053f), new Vector3(0.556f, 0.830f, -0.050f), new Vector3(0.550f, 0.835f, -0.006f), new Vector3(0.544f, 0.838f, 0.035f), new Vector3(0.527f, 0.849f, 0.039f), new Vector3(0.582f, 0.813f, -0.004f), new Vector3(0.600f, 0.763f, -0.240f), new Vector3(0.369f, 0.679f, -0.634f), new Vector3(0.100f, 0.672f, -0.734f), new Vector3(-0.065f, 0.716f, -0.695f), new Vector3(-0.152f, 0.844f, -0.514f), new Vector3(-0.185f, 0.894f, -0.407f), new Vector3(-0.210f, 0.924f, -0.321f), new Vector3(-0.052f, 0.981f, -0.185f), new Vector3(0.178f, 0.984f, -0.018f), new Vector3(0.368f, 0.926f, 0.080f), new Vector3(0.408f, 0.909f, 0.087f), new Vector3(0.408f, 0.912f, -0.038f), new Vector3(0.395f, 0.909f, -0.133f), new Vector3(0.561f, 0.721f, -0.406f), new Vector3(0.649f, 0.627f, -0.432f), new Vector3(0.625f, 0.671f, -0.398f), new Vector3(0.636f, 0.647f, -0.421f), new Vector3(0.697f, 0.602f, -0.389f), new Vector3(0.725f, 0.597f, -0.343f), new Vector3(0.743f, 0.591f, -0.316f), new Vector3(0.706f, 0.634f, -0.316f), new Vector3(0.687f, 0.689f, -0.232f), new Vector3(0.722f, 0.684f, -0.105f), new Vector3(0.722f, 0.690f, -0.053f), new Vector3(0.704f, 0.710f, -0.010f), new Vector3(0.695f, 0.719f, 0.014f), new Vector3(0.660f, 0.751f, 0.004f), new Vector3(0.630f, 0.776f, 0.021f), new Vector3(0.598f, 0.801f, 0.038f), new Vector3(0.570f, 0.821f, 0.035f), new Vector3(0.559f, 0.829f, 0.004f), new Vector3(0.542f, 0.840f, -0.025f), new Vector3(0.547f, 0.836f, -0.053f) };
    public Quaternion[] leftHandPerFrame = { new Quaternion(0.062f, 0.580f, -0.214f, 0.783f), new Quaternion(0.060f, 0.578f, -0.215f, 0.785f), new Quaternion(0.064f, 0.578f, -0.213f, 0.785f), new Quaternion(0.062f, 0.582f, -0.217f, 0.781f), new Quaternion(0.062f, 0.580f, -0.214f, 0.783f), new Quaternion(0.065f, 0.580f, -0.210f, 0.784f), new Quaternion(0.070f, 0.576f, -0.188f, 0.792f), new Quaternion(0.085f, 0.562f, -0.122f, 0.814f), new Quaternion(0.108f, 0.538f, -0.039f, 0.835f), new Quaternion(0.137f, 0.509f, 0.036f, 0.849f), new Quaternion(0.166f, 0.481f, 0.090f, 0.856f), new Quaternion(0.205f, 0.448f, 0.140f, 0.859f), new Quaternion(0.234f, 0.417f, 0.155f, 0.865f), new Quaternion(0.239f, 0.394f, 0.109f, 0.881f), new Quaternion(0.230f, 0.373f, 0.026f, 0.899f), new Quaternion(0.213f, 0.354f, -0.046f, 0.909f), new Quaternion(0.194f, 0.341f, -0.060f, 0.918f), new Quaternion(0.161f, 0.330f, -0.020f, 0.930f), new Quaternion(0.131f, 0.326f, 0.035f, 0.935f), new Quaternion(0.124f, 0.337f, 0.062f, 0.931f), new Quaternion(0.172f, 0.382f, 0.026f, 0.908f), new Quaternion(0.183f, 0.419f, -0.012f, 0.889f), new Quaternion(0.163f, 0.450f, -0.048f, 0.877f), new Quaternion(0.141f, 0.483f, -0.087f, 0.860f), new Quaternion(0.118f, 0.513f, -0.127f, 0.841f), new Quaternion(0.096f, 0.543f, -0.160f, 0.819f), new Quaternion(0.078f, 0.561f, -0.188f, 0.802f), new Quaternion(0.065f, 0.573f, -0.212f, 0.789f), new Quaternion(0.063f, 0.580f, -0.212f, 0.784f), new Quaternion(0.063f, 0.579f, -0.218f, 0.783f), new Quaternion(0.063f, 0.580f, -0.214f, 0.783f), new Quaternion(0.066f, 0.583f, -0.213f, 0.781f), new Quaternion(0.062f, 0.581f, -0.219f, 0.781f), new Quaternion(0.060f, 0.584f, -0.213f, 0.781f), new Quaternion(0.063f, 0.583f, -0.214f, 0.782f), new Quaternion(0.061f, 0.581f, -0.213f, 0.783f), new Quaternion(0.059f, 0.583f, -0.213f, 0.782f), new Quaternion(0.061f, 0.580f, -0.212f, 0.784f), new Quaternion(0.062f, 0.580f, -0.214f, 0.783f) };

    [Header("Third-person attack hold")]
    public float leftAutoRollMax = 45f;          // the left fist may turn around the hilt towards its forearm
    [Range(0f, 1f)] public float leftElbowSearch = 1f;
    public float elbowSearchStay = 1.0f, elbowSearchTorso = 0.30f;
    [Range(0f, 1f)] public float leftWrap = 1f;
    [Tooltip("The blade and the guard are kept off the helmet and the right arm by turning the sword around the right fist (only as much as needed, up to avoidMax).")]
    public float helmetRadius = 0.20f, armRadius = 0.06f, avoidClearance = 0.02f, avoidMax = 30f;
    [Tooltip("Degrees per second: the avoidance turn changes gradually (no jolt between the slashes).")]
    public float avoidSpeed = 240f;
    [Tooltip("Avoidance turn per clip frame, in the right forearm's space, calibrated offline and smoothed with anticipation (empty = only the live, rate-limited avoidance).")]
    public Quaternion[] avoidPerFrame = new Quaternion[0];
    [Tooltip("Right elbow opened outwards / downwards during the attack (as in the Idle hold), hand unchanged.")]
    public Vector2 rightElbowOpen = Vector2.zero;
    [Tooltip("Whole attack grip moved in character space (x right, y up, z forward) to keep the arms off the cuirass, as in the Idle hold.")]
    public Vector3 attackHandsOffset = Vector3.zero;

    [Header("First-person attack (camera space)")]
    public float fpRotationGain = 0.35f, fpPositionGain = 0.2f;
    public float fpMinEyeDistance = 0.22f;       // no sword point closer to the eye than this
    public float fpHandRollMax = 60f, fpElbowStay = 0.3f;
    [Range(0f, 1f)] [Tooltip("How much of the copy's Idle torso is kept during the attack (1 = no attack twist in the view).")]
    public float fpTorsoIdle = 1f;
    [Tooltip("Also return the clavicles to Idle (false = they keep the attack movement, which helps the left hand reach the hilt).")]
    public bool fpTorsoIncludesClavicles = true;
    [Range(0.5f, 0.95f)] [Tooltip("The first-person sword is pulled towards a shoulder whenever its grip point would be beyond this fraction of that arm's reach, so both hands always hold it.")]
    public float fpReach = 0.85f;

    // results (read by the test probes)
    public float AttackWeight { get; private set; }
    public float AttackFrame { get; private set; }      // clip frame (0..clipFrames-1), -1 when not attacking
    public int ImpactWindow { get; private set; }       // 0 none, 1 first slash, 2 second slash
    public bool UpperBodyActive { get; private set; }
    public ArmIK.Result LeftResult { get; private set; }
    public float HelmetTilt { get; private set; }
    public Quaternion AvoidRotation { get; private set; }   // world turn applied this frame (table + live), around the right fist
    public Quaternion LiveAvoidInForearm { get; private set; }   // instant (unlimited) avoidance of this frame in forearm space, for calibration
    public float FpAttackWeight { get; private set; }

    Animator an; Transform root, head, hips, neck;
    Transform[] arm = new Transform[6]; Quaternion[] animArm = new Quaternion[6];   // R upper, lower, hand, L upper, lower, hand
    Transform rMid, rIdx, rLit, lMid, lIdx, lLit;
    float upperWeight; Transform marker; Quaternion avoidQ = Quaternion.identity;
    // first-person copy
    Animator cAn; Transform cRoot, cRU, cRL, cRH, cLU, cLL, cLH, cRMid, cRIdx, cRLit, cLMid, cLIdx, cLLit;
    Vector3 cHandPos, cRefPos; Quaternion cHandRot, cRefRot; bool cRefSet;
    Transform cNeck; Transform[] cTorso; Quaternion[] cTorsoRef;
    bool ready;

    void Start()
    {
        if (grip == null || grip.animator == null || grip.sword == null) { Debug.LogWarning("[GreatSwordAttackTest] Missing references.", this); enabled = false; return; }
        an = grip.animator; root = an.transform;
        Transform B(HumanBodyBones b) => an.GetBoneTransform(b);
        head = B(HumanBodyBones.Head); hips = B(HumanBodyBones.Hips); neck = B(HumanBodyBones.Neck);
        arm[0] = B(HumanBodyBones.RightUpperArm); arm[1] = B(HumanBodyBones.RightLowerArm); arm[2] = B(HumanBodyBones.RightHand);
        arm[3] = B(HumanBodyBones.LeftUpperArm); arm[4] = B(HumanBodyBones.LeftLowerArm); arm[5] = B(HumanBodyBones.LeftHand);
        rMid = B(HumanBodyBones.RightMiddleProximal); rIdx = B(HumanBodyBones.RightIndexProximal); rLit = B(HumanBodyBones.RightLittleProximal);
        lMid = B(HumanBodyBones.LeftMiddleProximal); lIdx = B(HumanBodyBones.LeftIndexProximal); lLit = B(HumanBodyBones.LeftLittleProximal);
        gameObject.AddComponent<GreatSwordAttackBefore>().owner = this;
        gameObject.AddComponent<GreatSwordAttackAfterFirstPerson>().owner = this;
        // Debug marker only. Shader.Find returns null in a player build when no material uses the shader (it is
        // stripped): without this guard the exception aborted Start before "ready", so the attack never worked there.
        if (showImpactMarker && Shader.Find("Universal Render Pipeline/Unlit") != null)
        {
            var m = GameObject.CreatePrimitive(PrimitiveType.Sphere); m.name = "Ventana de impacto (marcador visual)"; m.hideFlags = HideFlags.DontSave;
            Destroy(m.GetComponent<Collider>()); m.transform.localScale = Vector3.one * 0.07f;
            var r = m.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.15f, 0.1f) }; r.sharedMaterial = mat;
            marker = m.transform; m.SetActive(false);
        }
        ready = true;
    }

    void OnDestroy() { if (marker) Destroy(marker.gameObject); }

    /// <summary>False: the test keys / mouse are ignored (remote player in the multiplayer preparation).</summary>
    [System.NonSerialized] public bool readInput = true;

    void Update()
    {
        if (ready && upperBodyWhileRunning) SwitchToUpperBodyIfMoving();
        if (!ready || !readInput) return;
        var kb = Keyboard.current; var mouse = Mouse.current;
        if (kb != null && kb.uKey.wasPressedThisFrame) upperBodyWhileRunning = !upperBodyWhileRunning;
        if ((mouse != null && mouse.leftButton.wasPressedThisFrame) || (kb != null && kb.fKey.wasPressedThisFrame)) Attack();
    }

    /// <summary>
    /// 2026-12-12 (user: the feet stood still while advancing during the attack): a full-body attack that started standing
    /// moves to the upper-body layer, at the same moment of the swing, as soon as the player walks; the base layer crossfades
    /// to the walk / run so the legs keep stepping. The swing, its frames and the hit timing do not change.
    /// </summary>
    void SwitchToUpperBodyIfMoving()
    {
        if (an == null || an.layerCount <= upperLayer || an.GetFloat(grip.speedParam) < 0.5f) return;
        float t;
        var cur = an.GetCurrentAnimatorStateInfo(0);
        if (an.IsInTransition(0)) { var nxt = an.GetNextAnimatorStateInfo(0); if (!nxt.IsName(attackState)) return; t = nxt.normalizedTime; }
        else if (cur.IsName(attackState)) t = cur.normalizedTime;
        else return;
        if (t >= 0.97f) return;
        an.Play(attackState, upperLayer, t);
        upperWeight = 1f; an.SetLayerWeight(upperLayer, 1f);
        an.CrossFade("Run", 0.15f, 0);
        SwitchedToUpper++;
    }
    public int SwitchedToUpper { get; private set; }

    /// <summary>Starts the normal attack (test input; public for the probes).</summary>
    public void Attack()
    {
        bool running = an.GetFloat(grip.speedParam) > 0.5f;
        an.SetBool(upperBodyParam, upperBodyWhileRunning && running);
        an.SetTrigger(attackTrigger);
        var copy = CopyAnimator();
        if (copy != null) { copy.SetBool(upperBodyParam, false); copy.SetTrigger(attackTrigger); }   // the first-person copy always plays the full-body attack
    }

    Animator CopyAnimator() => firstPerson != null && firstPerson.Ready ? firstPerson.CopyAnimator : null;

    // ---------- order 290: animated pose, before GreatSwordGripTest ----------
    internal void BeforeHolds()
    {
        if (!ready) return;
        for (int i = 0; i < 6; i++) animArm[i] = arm[i].localRotation;
        // upper-body layer weight (only while its Attack state plays)
        if (an.layerCount > upperLayer)
        {
            var cur = an.GetCurrentAnimatorStateInfo(upperLayer); var nxt = an.GetNextAnimatorStateInfo(upperLayer); bool tr = an.IsInTransition(upperLayer);
            bool playing = cur.IsName(attackState) || (tr && nxt.IsName(attackState));
            bool ending = cur.IsName(attackState) && cur.normalizedTime > 1f - upperLayerFade / Mathf.Max(0.2f, cur.length);   // real state length (speed included)
            float target = playing && !ending ? 1f : 0f;
            upperWeight = Mathf.MoveTowards(upperWeight, target, Time.deltaTime / Mathf.Max(0.01f, upperLayerFade));
            an.SetLayerWeight(upperLayer, upperWeight);
        }
        // first-person copy: its animated right hand in camera space (before GreatSwordFirstPerson re-solves the arms)
        var copy = CopyAnimator();
        if (copy != null)
        {
            if (cAn != copy) BindCopy(copy);
            cHandPos = cRoot.InverseTransformPoint(cRH.position); cHandRot = Quaternion.Inverse(cRoot.rotation) * cRH.rotation;
            var ci = copy.GetCurrentAnimatorStateInfo(0);
            if (ci.IsName("Idle") && !copy.IsInTransition(0))
            {   // reference: Idle = first frame of the attack (right hand, and the torso the first-person view was designed with)
                cRefPos = cHandPos; cRefRot = cHandRot; cRefSet = true;
                for (int i = 0; i < cTorso.Length; i++) if (cTorso[i]) cTorsoRef[i] = cTorso[i].localRotation;
            }
        }
    }

    void BindCopy(Animator copy)
    {
        cAn = copy; cRoot = copy.transform;
        Transform C(HumanBodyBones b) => copy.GetBoneTransform(b);
        cNeck = C(HumanBodyBones.Neck);
        cTorso = new[] { C(HumanBodyBones.Hips), C(HumanBodyBones.Spine), C(HumanBodyBones.Chest), C(HumanBodyBones.UpperChest), C(HumanBodyBones.Neck), C(HumanBodyBones.LeftShoulder), C(HumanBodyBones.RightShoulder) };
        cTorsoRef = new Quaternion[cTorso.Length];
        cRU = C(HumanBodyBones.RightUpperArm); cRL = C(HumanBodyBones.RightLowerArm); cRH = C(HumanBodyBones.RightHand);
        cLU = C(HumanBodyBones.LeftUpperArm); cLL = C(HumanBodyBones.LeftLowerArm); cLH = C(HumanBodyBones.LeftHand);
        cRMid = C(HumanBodyBones.RightMiddleProximal); cRIdx = C(HumanBodyBones.RightIndexProximal); cRLit = C(HumanBodyBones.RightLittleProximal);
        cLMid = C(HumanBodyBones.LeftMiddleProximal); cLIdx = C(HumanBodyBones.LeftIndexProximal); cLLit = C(HumanBodyBones.LeftLittleProximal);
    }

    /// <summary>Attack weight (0..1) and normalized time of the attack state in one layer.</summary>
    static float Weight(Animator a, int layer, string state, out float t)
    {
        t = 0f; var cur = a.GetCurrentAnimatorStateInfo(layer);
        if (a.IsInTransition(layer))
        {
            var nxt = a.GetNextAnimatorStateInfo(layer); float p = a.GetAnimatorTransitionInfo(layer).normalizedTime;
            if (nxt.IsName(state)) { t = nxt.normalizedTime; return p; }
            if (cur.IsName(state)) { t = cur.normalizedTime; return 1f - p; }
            return 0f;
        }
        if (cur.IsName(state)) { t = cur.normalizedTime; return 1f; }
        return 0f;
    }

    // ---------- order 310: third-person attack hold, after GreatSwordGripTest ----------
    void LateUpdate()
    {
        if (!ready) return;
        float wBase = Weight(an, 0, attackState, out float tBase), tUp = 0f;
        float wUp = an.layerCount > upperLayer ? Weight(an, upperLayer, attackState, out tUp) * an.GetLayerWeight(upperLayer) : 0f;
        UpperBodyActive = wUp > wBase;
        float a = Mathf.Max(wBase, wUp), t = UpperBodyActive ? tUp : tBase;
        AttackWeight = a;
        if (a <= 0f) { AttackFrame = -1f; ImpactWindow = 0; avoidQ = Quaternion.identity; if (marker) marker.gameObject.SetActive(false); return; }
        AttackFrame = Mathf.Clamp01(t) * (clipFrames - 1);
        ImpactWindow = AttackFrame >= firstSlash.x && AttackFrame <= firstSlash.y ? 1 : AttackFrame >= secondSlash.x && AttackFrame <= secondSlash.y ? 2 : 0;
        ApplyAttackHold(a, AttackFrame);
        if (marker) { marker.gameObject.SetActive(ImpactWindow != 0 && !grip.firstPerson); marker.position = grip.sword.TransformPoint(new Vector3(0f, 0f, 0.48f)); }
    }

    /// <summary>Third-person attack hold on the current (animated + grip) pose; public for the probes.</summary>
    public void ApplyAttackHold(float a, float frame)
    {
        var sw = grip.sword;
        var holdPos = sw.position; var holdRot = sw.rotation;                       // where GreatSwordGripTest put the sword
        for (int i = 0; i < 6; i++) arm[i].localRotation = Quaternion.Slerp(arm[i].localRotation, animArm[i], a);   // towards the animated attack arms
        // sword in the right fist, Mixamo grip of this frame
        var axisInHand = Sample(hiltAxisPerFrame, frame).normalized;
        var widthInHand = Quaternion.AngleAxis(grip.bladeRollIdle, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;
        var rBasis = GreatSwordGripTest.HandBasis(arm[2], rMid, rIdx, rLit);
        var atkRot = Quaternion.LookRotation(rBasis * axisInHand, rBasis * widthInHand);
        var fist = arm[2].position + rBasis * grip.fistCentreInHand + root.TransformVector(attackHandsOffset) * a;
        // keep blade and guard off the helmet and the right arm: turn the sword around the fist, away from the deepest contact
        HelmetTilt = 0f; var noAvoid = atkRot;
        // anticipated turn from the calibrated table (forearm space), then the live check on top of it
        var tableQ = Quaternion.identity;
        if (avoidPerFrame != null && avoidPerFrame.Length > 0) { var q = Sample(avoidPerFrame, frame); tableQ = arm[1].rotation * q * Quaternion.Inverse(arm[1].rotation); }
        atkRot = tableQ * atkRot; var withTable = atkRot;
        var hc = head.position + root.up * 0.10f;
        for (int k = 0; k < 12 && HelmetTilt < avoidMax; k++)
        {
            float worst = 0f; Vector3 worstPt = Vector3.zero, worstAway = Vector3.zero;
            var dir = atkRot * Vector3.forward; var wid = atkRot * Vector3.up;
            var g = fist + dir * (0.17f - grip.rightGripZ);
            // sword parts as segments with a radius: blade core, guard bar
            var parts = new (Vector3 a, Vector3 b, float r)[] { (fist + dir * (0.22f - grip.rightGripZ), fist + dir * (0.74f - grip.rightGripZ), 0.05f), (g - wid * 0.155f, g + wid * 0.155f, 0.03f) };
            var obstacles = new (Vector3 a, Vector3 b, float r)[] { (hc, hc, helmetRadius), (arm[1].position, Vector3.Lerp(arm[1].position, arm[2].position, 0.8f), armRadius), (arm[0].position, arm[1].position, armRadius) };
            foreach (var pt in parts) foreach (var ob in obstacles)
            {
                ClosestPoints(pt.a, pt.b, ob.a, ob.b, out var sp, out var op);
                float pen = pt.r + ob.r + avoidClearance - (sp - op).magnitude;
                if (pen > worst) { worst = pen; worstPt = sp; worstAway = sp - op; }
            }
            if (worst <= 0f) break;
            var axis = Vector3.Cross(worstPt - fist, worstAway); if (axis.sqrMagnitude < 1e-10f) break;
            atkRot = Quaternion.AngleAxis(3f, axis.normalized) * atkRot; HelmetTilt += 3f;
        }
        // the turn is applied gradually (rate-limited) so it never jolts the sword
        var live = atkRot * Quaternion.Inverse(withTable);
        LiveAvoidInForearm = Quaternion.Inverse(arm[1].rotation) * (live * tableQ) * arm[1].rotation;
        avoidQ = Quaternion.RotateTowards(avoidQ, live, avoidSpeed * Time.deltaTime);
        atkRot = avoidQ * withTable; AvoidRotation = avoidQ * tableQ; HelmetTilt = Quaternion.Angle(Quaternion.identity, AvoidRotation);
        var atkPos = fist - atkRot * new Vector3(0f, 0f, grip.rightGripZ);
        var rot = Quaternion.Slerp(holdRot, atkRot, a); var pos = Vector3.Lerp(holdPos, atkPos, a);
        // right fist follows the sword (exactly when a = 1 and no helmet turn, by IK otherwise)
        var handInSword = Quaternion.Inverse(Quaternion.LookRotation(rBasis * axisInHand, rBasis * widthInHand)) * arm[2].rotation;
        sw.SetPositionAndRotation(pos, rot);
        var wantFist = sw.TransformPoint(new Vector3(0f, 0f, grip.rightGripZ));
        var newHandRot = rot * handInSword; var newHandPos = wantFist + (newHandRot * Quaternion.Inverse(arm[2].rotation)) * (arm[2].position - (arm[2].position + rBasis * grip.fistCentreInHand));
        var rHint = (arm[1].position - Vector3.Lerp(arm[0].position, arm[2].position, 0.5f)).normalized + (root.right * rightElbowOpen.x - root.up * rightElbowOpen.y) * a;
        if ((newHandPos - arm[2].position).sqrMagnitude > 1e-8f || Quaternion.Angle(newHandRot, arm[2].rotation) > 0.05f || rightElbowOpen != Vector2.zero || attackHandsOffset != Vector3.zero)
            ArmIK.SolveArm(arm[0], arm[1], arm[2], newHandPos, newHandRot, rHint, 1f);
        // left fist on the hilt: Mixamo relation to the right fist, turned around the hilt towards its forearm, elbow searched
        var rB = GreatSwordGripTest.HandBasis(arm[2], rMid, rIdx, rLit);
        var lBasis = rB * Sample(leftHandPerFrame, frame);
        var hilt = sw.forward; var target = sw.TransformPoint(new Vector3(0f, 0f, grip.leftGripZ));
        var lFrame = GreatSwordGripTest.HandBasis(arm[5], lMid, lIdx, lLit);
        if (leftAutoRollMax > 0f)
        {
            var fore = Vector3.ProjectOnPlane(target - arm[4].position, hilt); var fingers = Vector3.ProjectOnPlane(lBasis * Vector3.right, hilt);
            if (fore.sqrMagnitude > 1e-6f && fingers.sqrMagnitude > 1e-6f) lBasis = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, fore, hilt), -leftAutoRollMax, leftAutoRollMax), hilt) * lBasis;
        }
        var lRot = Quaternion.Slerp(arm[5].rotation, lBasis * (Quaternion.Inverse(lFrame) * arm[5].rotation), leftWrap);
        var lPos = target - lRot * (Quaternion.Inverse(arm[5].rotation) * (lFrame * grip.fistCentreInHand));
        var lHint = arm[4].position - Vector3.Lerp(arm[3].position, arm[5].position, 0.5f);
        if (leftElbowSearch > 0f) lHint = Vector3.Slerp(lHint.normalized, SquareElbow(arm[3], arm[4], arm[5], lPos, hilt, lHint, -root.right, hips.position, neck.position, elbowSearchStay, elbowSearchTorso), leftElbowSearch);
        LeftResult = ArmIK.SolveArm(arm[3], arm[4], arm[5], lPos, lRot, lHint, 1f);
    }

    static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), s, t;
        if (a < 1e-9f && e < 1e-9f) { c1 = p1; c2 = p2; return; }
        if (a < 1e-9f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e < 1e-9f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else { float b = Vector3.Dot(d1, d2), den = a * e - b * b; s = den > 1e-9f ? Mathf.Clamp01((b * f - c * e) / den) : 0f; t = (b * s + f) / e; if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); } else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); } }
        }
        c1 = p1 + d1 * s; c2 = p2 + d2 * t;
    }

    static Vector3 Sample(Vector3[] v, float f) { int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, v.Length - 1), j = Mathf.Min(i + 1, v.Length - 1); return Vector3.Slerp(v[i], v[j], f - i); }
    static Quaternion Sample(Quaternion[] v, float f) { int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, v.Length - 1), j = Mathf.Min(i + 1, v.Length - 1); return Quaternion.Slerp(v[i], v[j], f - i); }

    /// <summary>Elbow direction on the arm's own circle: forearm square to the hilt, near the animated elbow, out of the torso (same rule as stage 2A).</summary>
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
            float cost = Mathf.Abs(Vector3.Dot(fore, hilt)) + stay * (1f - Mathf.Cos(ang)) + Mathf.Max(0f, -Vector3.Dot(dir, outward)) + 10f * Mathf.Max(0f, torso - (elbow - onSpine).magnitude);
            if (cost < bestCost) { bestCost = cost; best = dir; }
        }
        return best;
    }

    // ---------- order 330: first-person attack, after GreatSwordFirstPerson ----------
    internal void AfterFirstPerson()
    {
        FpAttackWeight = 0f;
        if (!ready || firstPerson == null || !firstPerson.Ready || cAn == null || !cRefSet) return;
        float a = Weight(cAn, 0, attackState, out _); FpAttackWeight = a;
        if (a <= 0f) return;
        var cam = firstPerson.firstPersonCamera.transform; var sw = firstPerson.Sword;
        // the copy's torso keeps its Idle pose (in first person the arms follow the sword; the attack's torso twist would bring
        // the scarf and the shoulder pads into the view). The neck stays at the same point under the camera.
        var neckBefore = cNeck.position;
        for (int i = 0; i < cTorso.Length; i++) if (cTorso[i] && (fpTorsoIncludesClavicles || i < 5)) cTorso[i].localRotation = Quaternion.Slerp(cTorso[i].localRotation, cTorsoRef[i], a * fpTorsoIdle);
        cRoot.position += neckBefore - cNeck.position;
        // the copy's own attack motion (its animated right hand relative to Idle, in camera space), applied to the first-person sword around its right fist
        var dRot = cHandRot * Quaternion.Inverse(cRefRot); var dPos = cHandPos - cRefPos;
        var fistW = firstPerson.RightHiltPoint; var baseRot = sw.rotation;
        var rotCam = Quaternion.Slerp(Quaternion.identity, dRot, fpRotationGain * a);
        var newRot = cam.rotation * rotCam * Quaternion.Inverse(cam.rotation) * baseRot;
        var newFist = fistW + cam.rotation * (dPos * fpPositionGain * a);
        var swPos = newFist - newRot * new Vector3(0f, 0f, firstPerson.rightGripZ);
        // keep every point of the sword away from the eye (push along the view)
        float nearest = float.MaxValue;
        for (int s = 0; s <= 12; s++) nearest = Mathf.Min(nearest, (swPos + newRot * new Vector3(0f, 0f, Mathf.Lerp(-0.16f, 0.74f, s / 12f)) - cam.position).magnitude);
        if (nearest < fpMinEyeDistance) swPos += cam.forward * (fpMinEyeDistance - nearest);
        // both hands must reach their grip points: pull the sword towards a shoulder when needed
        for (int it = 0; it < 3; it++)
        {
            bool moved = false;
            foreach (var (up, lo, hd, z) in new[] { (cRU, cRL, cRH, firstPerson.rightGripZ), (cLU, cLL, cLH, firstPerson.leftGripZ) })
            {
                float reach = ((lo.position - up.position).magnitude + (hd.position - lo.position).magnitude) * fpReach;
                var gripPt = swPos + newRot * new Vector3(0f, 0f, z);
                var wristGuess = gripPt - (gripPt - up.position).normalized * grip.fistCentreInHand.x;   // the wrist sits a little before the fist centre
                var d = wristGuess - up.position; float over = d.magnitude - reach;
                if (over > 0.001f) { swPos -= d.normalized * over; moved = true; }
            }
            if (!moved) break;
        }
        sw.SetPositionAndRotation(swPos, newRot);
        // copy hands back on the hilt (same grip relation as GreatSwordFirstPerson)
        var axisInHand = grip.hiltAxisIdle.normalized;
        var widthInHand = Quaternion.AngleAxis(grip.bladeRollIdle, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;
        var rBasis = newRot * Quaternion.Inverse(Quaternion.LookRotation(axisInHand, widthInHand));
        var lBasis = rBasis * Quaternion.Euler(grip.leftHandIdle);
        var hilt = newRot * Vector3.forward;
        PlaceCopyHand(cRU, cRL, cRH, cRMid, cRIdx, cRLit, rBasis, firstPerson.RightHiltPoint, Hint(cam, firstPerson.rightElbowOut, 1f), hilt, 1f, cam);
        PlaceCopyHand(cLU, cLL, cLH, cLMid, cLIdx, cLLit, lBasis, firstPerson.LeftHiltPoint, Hint(cam, firstPerson.leftElbowOut, -1f), hilt, -1f, cam);
    }

    Vector3 Hint(Transform cam, float outDeg, float side) => (-cam.up * Mathf.Cos(outDeg * Mathf.Deg2Rad) + cam.right * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - cam.forward * firstPerson.elbowBack).normalized;

    void PlaceCopyHand(Transform up, Transform lo, Transform hand, Transform mid, Transform idx, Transform lit, Quaternion wantedBasis, Vector3 hiltPoint, Vector3 hint, Vector3 hilt, float side, Transform cam)
    {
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
            var basis = wantedBasis; var fingers = Vector3.ProjectOnPlane(basis * Vector3.right, hilt); var fp = Vector3.ProjectOnPlane(f, hilt);
            if (fpHandRollMax > 0f && fingers.sqrMagnitude > 1e-6f && fp.sqrMagnitude > 1e-6f) basis = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, fp, hilt), -fpHandRollMax, fpHandRollMax), hilt) * basis;
            float cost = Vector3.Angle(f, basis * Vector3.right) / 90f + fpElbowStay * (1f - Mathf.Cos(ang)) + 5f * Mathf.Max(0f, Vector3.Dot(elbow - U, cam.up) - 0.02f) + 2f * Mathf.Max(0f, -Vector3.Dot(dir, cam.right * side));
            if (cost < bestCost) { bestCost = cost; bestDir = dir; bestBasis = basis; }
        }
        var handRot = bestBasis * handInBasis; var handPos = hiltPoint - bestBasis * grip.fistCentreInHand;
        ArmIK.SolveArm(up, lo, hand, handPos, handRot, bestDir, 1f);
    }
}

/// <summary>Runs before GreatSwordGripTest: saves the animated arm pose (added at run time by GreatSwordAttackTest).</summary>
[DefaultExecutionOrder(290)]
public class GreatSwordAttackBefore : MonoBehaviour
{
    public GreatSwordAttackTest owner;
    void LateUpdate() { if (owner) owner.BeforeHolds(); }
}

/// <summary>Runs after GreatSwordFirstPerson: first-person attack (added at run time by GreatSwordAttackTest).</summary>
[DefaultExecutionOrder(330)]
public class GreatSwordAttackAfterFirstPerson : MonoBehaviour
{
    public GreatSwordAttackTest owner;
    void LateUpdate() { if (owner) owner.AfterFirstPerson(); }
}
