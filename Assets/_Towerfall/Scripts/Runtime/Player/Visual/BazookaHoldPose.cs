using UnityEngine;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Two-hand bazooka hold for the Tripo knight ("alternative E" approved in CharacterFit_Test), applied in
    /// LateUpdate on top of the armed Mixamo clips. Visual only: it moves the visual bazooka and rotates bones of
    /// the character; it never touches the CharacterController, the camera, the Muzzle or the Bazooka component,
    /// and the clips are never modified.
    ///
    /// Order every frame (same as the prototype):
    ///   1. weapon: scale 0.6, facing the character's forward; grip contact on the animated right palm plus the
    ///      per-pose offset (blended during Animator transitions);
    ///   2. torso correction spread over Spine / Chest / UpperChest;
    ///   3. head correction, 40% neck / 60% head;
    ///   4. arm IK: right palm on the grip, left palm under the front of the tube (see <see cref="ArmIK"/>).
    ///
    /// Vertical aim (AimPitch, + = up, written by PlayerVisualDriver from the camera pivot): applied once, here.
    /// The torso takes its share of the pitch (spread over Spine / Chest / UpperChest, limited), the bazooka points
    /// along the full pitch, and every correction of pose E (weapon offset, torso, head, elbow hints) is expressed
    /// in the character's axes pitched by the torso share, so the approved pose moves with the aim as one block.
    /// At pitch 0 the result is bit-identical to the approved pose E.
    ///
    /// Lightweight: no mesh baking, no vertex measurements, no allocations per frame.
    /// Requirements: humanoid Animator, culling mode Always Animate (otherwise the correction is skipped while
    /// the character is not rendered, so it never accumulates on bones the Animator did not rewrite).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BazookaHoldPose : MonoBehaviour
    {
        // ---- PF_Bazooka geometry in its own space at scale 1 (measured in CharacterFit_Test)
        public static readonly Vector3 GripLocal = new Vector3(0f, -0.035f, 0f);
        public const float AxisY = 0.263f, TubeRadius = 0.17f, MuzzleZ = 0.753f;
        // ---- Tripo knight hands: palm normals (hand-local) and palm point rule
        static readonly Vector3 PalmR = new Vector3(0.342f, 0.042f, 0.939f), PalmL = new Vector3(-0.081f, 0.043f, -0.996f);
        const float PalmTowardsFingers = 0.6f, PalmDepth = 0.025f;

        /// <summary>Poses approved in CharacterFit_Test: 0 Rifle Idle, 1 Idle Aiming, 2 Firing Rifle. Extra entries (e.g. Run) may be added per instance.</summary>
        public const int PoseCount = 3;

        [Tooltip("Humanoid Animator of the visual character (Tripo knight).")]
        [SerializeField] Animator animator;
        [Tooltip("Visual bazooka (instance of PF_Bazooka). Never the gameplay Bazooka_Model or Muzzle.")]
        [SerializeField] Transform weapon;
        [Tooltip("Disable colliders found under the visual weapon on enable: it must never block aiming or rockets.")]
        [SerializeField] bool disableWeaponColliders = true;

        [Header("Toggles")]
        public bool correctionEnabled = true;
        public bool armIK = true, headCorrection = true, torsoCorrection = true;

        [Header("Weapon (alternative E)")]
        public float weaponScale = 0.6f;
        [Tooltip("Animator state names (short names, layer 0): Rifle Idle, Idle Aiming, Firing Rifle, then optional extra poses. Same order as the offsets.")]
        public string[] poseStates = { "RifleIdle", "IdleAiming", "FiringRifle" };
        [Tooltip("Weapon offset from the grip anchor for each pose (Rifle Idle, Idle Aiming, Firing Rifle, then extras), metres, character axes (x right, y up, z forward). Blended during Animator transitions.")]
        public Vector3[] poseOffsets = { new Vector3(0.08f, 0.03f, 0.08f), new Vector3(0.08f, -0.14f, 0.04f), new Vector3(0.08f, -0.14f, 0.04f) };
        [Tooltip("Pose used while the Animator is in a state not listed above.")]
        public int fallbackPose = 0;

        [Header("Hands")]
        [Range(0, 1)] public float rightWeight = 1f, leftWeight = 1f;
        [Tooltip("Right palm contact point relative to the grip centre, metres, weapon axes (x right, y up, z forward).")]
        public Vector3 rightGripOffset = new Vector3(0.035f, 0f, 0f);
        [Tooltip("Right hand: tilt of the knuckles down (+) / up (-) and roll of the palm, degrees.")]
        public float rightHandPitch = 0f, rightHandRoll = 0f;
        [Tooltip("Left palm along the tube, weapon local z at scale 1 (tube -0.25 rear .. 0.75 muzzle).")]
        public float leftAlongTube = 0.28f;
        [Tooltip("Left palm around the tube, degrees (0 = straight below, + towards the left side).")]
        public float leftAroundTube = 0f;
        [Tooltip("Gap between left palm point and tube surface, metres.")]
        public float leftClearance = 0.01f;
        [Tooltip("Left fingers: 0 = pointing to the right across the tube, 90 = pointing forward along it.")]
        public float leftFingerAngle = 30f;

        [Header("Vertical aim")]
        [Tooltip("Follow AimPitch (camera pitch). Off = horizontal bazooka (approved pose E as validated).")]
        public bool followAimPitch = true;
        [Tooltip("Share of the pitch taken by the torso (the rest is taken by the arms around the grip).")]
        [Range(0, 1)] public float torsoPitchShare = 1f;
        [Tooltip("Limits of the torso pitch, degrees (down, up). Measured: limiting it below the camera range pushes the left hand past 95% when aiming down.")]
        public Vector2 torsoPitchLimits = new Vector2(-85f, 85f);
        [Tooltip("Limits of the bazooka pitch, degrees (down, up). The camera goes from -85 to 85.")]
        public Vector2 weaponPitchLimits = new Vector2(-85f, 85f);

        [Header("Elbows, head, torso")]
        [Tooltip("Elbow direction: degrees from straight down towards the outside, and how much backwards (0..1).")]
        public float rightElbowOut = 70f, leftElbowOut = 70f, elbowBack = 0.3f;
        [Tooltip("Head: up (+), tilt away from the tube to the left (+), turn to the left (+); degrees, 40% neck / 60% head.")]
        public float headUp = 12f, headTilt = 12f, headTurn = 0f;
        [Tooltip("Torso over spine/chest/upper chest: turn right (+), lean back (+), lean left (+); degrees.")]
        public float torsoTurn = 0f, torsoBack = 6f, torsoLean = 6f;

        // ---- read-only results of the last frame (for debugging and for the future Muzzle calibration)
        public ArmIK.Result RightResult { get; private set; }
        public ArmIK.Result LeftResult { get; private set; }
        public Vector3 RightTarget { get; private set; }
        public Vector3 LeftTarget { get; private set; }
        public Vector3 CurrentOffset { get; private set; }
        public bool AppliedThisFrame { get; private set; }
        /// <summary>Vertical aim in degrees (+ = up). Written every frame by PlayerVisualDriver; nothing else applies it.</summary>
        public float AimPitch { get; set; }
        /// <summary>Pitch applied this frame to the bazooka and to the torso (degrees, + = up).</summary>
        public float WeaponPitch { get; private set; }
        public float TorsoPitch { get; private set; }
        public Animator Animator => animator;
        public Transform Weapon => weapon;
        /// <summary>Visual muzzle (front end of the tube axis), world space.</summary>
        public Vector3 VisualMuzzle => weapon != null ? weapon.TransformPoint(new Vector3(0f, AxisY, MuzzleZ)) : Vector3.zero;
        /// <summary>Grip centre of the visual weapon, world space.</summary>
        public Vector3 VisualGrip => weapon != null ? weapon.TransformPoint(GripLocal) : Vector3.zero;

        Vector3 axUp, axRight, axForward;   // character axes pitched by the torso share of the aim (= root axes at pitch 0)
        Transform root, rHand, lHand, rMid, lMid, rUpper, rLower, lUpper, lLower, neck, head;
        Transform[] torso;
        SkinnedMeshRenderer[] renderers;
        int[] poseHashes;
        int lastPose;
        bool ready;

        void OnEnable()
        {
            CacheRig();
            if (disableWeaponColliders && weapon != null)
                foreach (var c in weapon.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }

        void OnValidate() => ready = false;   // re-read bones and state names after an edit

        /// <summary>Re-reads the bones from the Animator (call after changing the Animator or its avatar at runtime).</summary>
        public void CacheRig()
        {
            ready = false;
            if (animator == null || !animator.isHuman) return;
            root = animator.transform;
            Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
            rHand = B(HumanBodyBones.RightHand); lHand = B(HumanBodyBones.LeftHand);
            rMid = B(HumanBodyBones.RightMiddleProximal); lMid = B(HumanBodyBones.LeftMiddleProximal);
            rUpper = B(HumanBodyBones.RightUpperArm); rLower = B(HumanBodyBones.RightLowerArm);
            lUpper = B(HumanBodyBones.LeftUpperArm); lLower = B(HumanBodyBones.LeftLowerArm);
            neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
            torso = new[] { B(HumanBodyBones.Spine), B(HumanBodyBones.Chest), B(HumanBodyBones.UpperChest) };
            renderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            poseHashes = new int[poseStates != null ? poseStates.Length : 0];
            for (int i = 0; i < poseHashes.Length; i++) poseHashes[i] = Animator.StringToHash(poseStates[i]);
            lastPose = Mathf.Clamp(fallbackPose, 0, Mathf.Max(0, PoseSlots - 1));
            ready = rHand && lHand && rMid && lMid && rUpper && rLower && lUpper && lLower && head;
        }

        void LateUpdate()
        {
            AppliedThisFrame = false;
            if (!ready) CacheRig();
            if (!ready || weapon == null || !animator.isActiveAndEnabled || Culled()) return;

            float s = weaponScale;
            // vertical aim: torso first (so the palms below already follow it), then the weapon orientation
            float p = followAimPitch ? Mathf.Clamp(AimPitch, weaponPitchLimits.x, weaponPitchLimits.y) : 0f;
            float tp = Mathf.Clamp(p * torsoPitchShare, torsoPitchLimits.x, torsoPitchLimits.y);
            WeaponPitch = p; TorsoPitch = tp;
            Quaternion aim = Quaternion.identity;
            if (tp != 0f)
            {
                ArmIK.Spread(torso, root, 0f, tp, 0f);
                aim = Quaternion.AngleAxis(-tp, root.right);
                axUp = aim * root.up; axRight = root.right; axForward = aim * root.forward;
            }
            else { axUp = root.up; axRight = root.right; axForward = root.forward; }
            Vector3 rightPalm = Palm(rHand, rMid, PalmR), leftPalm = Palm(lHand, lMid, PalmL);
            var rot = Quaternion.LookRotation(root.forward, root.up);
            if (p != 0f) rot = Quaternion.AngleAxis(-p, root.right) * rot;
            CurrentOffset = BlendedOffset();
            var pos = rightPalm - rot * (GripLocal * s) - rot * rightGripOffset + (tp != 0f ? aim * root.rotation : root.rotation) * CurrentOffset;
            weapon.SetPositionAndRotation(pos, rot);
            float parentScale = weapon.parent != null ? weapon.parent.lossyScale.x : 1f;
            weapon.localScale = Vector3.one * (s / (Mathf.Abs(parentScale) > 1e-6f ? parentScale : 1f));

            CorrectPose(s, rightPalm, leftPalm);
            AppliedThisFrame = true;
        }

        void CorrectPose(float s, Vector3 rightPalm, Vector3 leftPalm)
        {
            RightResult = LeftResult = default;
            var wr = weapon.rotation;
            // targets in weapon space
            RightTarget = weapon.TransformPoint(GripLocal) + wr * rightGripOffset;
            var axisPt = new Vector3(0f, AxisY, leftAlongTube);
            var radial = Quaternion.AngleAxis(-leftAroundTube, Vector3.forward) * Vector3.down;     // + towards the character's left (weapon -x)
            LeftTarget = weapon.TransformPoint(axisPt + radial * (TubeRadius + leftClearance / s));
            if (!correctionEnabled) return;

            // palm point and finger axis in hand-local space, from the animated pose (rigid with the hand)
            Vector3 palmOffR = Quaternion.Inverse(rHand.rotation) * (rightPalm - rHand.position), palmOffL = Quaternion.Inverse(lHand.rotation) * (leftPalm - lHand.position);
            Vector3 fingR = Quaternion.Inverse(rHand.rotation) * (rMid.position - rHand.position);
            Vector3 fingL = Quaternion.Inverse(lHand.rotation) * (lMid.position - lHand.position);

            if (torsoCorrection) ArmIK.Spread(torso, axUp, axRight, axForward, torsoTurn, torsoBack, torsoLean);
            if (headCorrection)
            {
                if (neck) neck.rotation = HeadQ(0.4f) * neck.rotation;
                head.rotation = HeadQ(neck ? 0.6f : 1f) * head.rotation;
            }
            if (!armIK) return;
            // right hand: palm facing the grip from its right side, knuckles forward (handshake grip)
            var rFing = wr * (Quaternion.AngleAxis(rightHandPitch, Vector3.right) * Vector3.forward);
            var rPalmN = wr * (Quaternion.AngleAxis(rightHandRoll, Vector3.forward) * Vector3.left);
            var rRot = ArmIK.HandRotation(fingR, PalmR, rFing, rPalmN);
            // left hand: palm up against the underside of the tube, fingers across it
            var lPalmN = (weapon.TransformPoint(axisPt) - LeftTarget).normalized;
            var lFing = wr * (Quaternion.AngleAxis(-leftFingerAngle, Vector3.up) * Vector3.right);
            var lRot = ArmIK.HandRotation(fingL, PalmL, lFing, lPalmN);
            RightResult = ArmIK.SolveArm(rUpper, rLower, rHand, RightTarget - rRot * palmOffR, rRot, Hint(rightElbowOut, 1f), rightWeight);
            LeftResult = ArmIK.SolveArm(lUpper, lLower, lHand, LeftTarget - lRot * palmOffL, lRot, Hint(leftElbowOut, -1f), leftWeight);
        }

        Quaternion HeadQ(float k) => Quaternion.AngleAxis(-headTurn * k, axUp) * Quaternion.AngleAxis(-headUp * k, axRight) * Quaternion.AngleAxis(headTilt * k, axForward);

        Vector3 Hint(float outDeg, float side) =>
            (-axUp * Mathf.Cos(outDeg * Mathf.Deg2Rad) + axRight * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - axForward * elbowBack).normalized;

        static Vector3 Palm(Transform hand, Transform middleProximal, Vector3 palmLocal) =>
            Vector3.Lerp(hand.position, middleProximal.position, PalmTowardsFingers) + hand.TransformDirection(palmLocal).normalized * PalmDepth;

        /// <summary>Current palm contact points (after the correction when called after LateUpdate).</summary>
        public Vector3 RightPalmPoint => ready ? Palm(rHand, rMid, PalmR) : Vector3.zero;
        public Vector3 LeftPalmPoint => ready ? Palm(lHand, lMid, PalmL) : Vector3.zero;

        int PoseOf(AnimatorStateInfo st)
        {
            for (int i = 0; i < PoseSlots; i++) if (st.shortNameHash == poseHashes[i]) return i;
            return -1;
        }

        int PoseSlots => poseHashes == null ? 0 : Mathf.Min(poseHashes.Length, poseOffsets != null ? poseOffsets.Length : 0);
        /// <summary>Index of the pose used this frame (current state of layer 0, or the last known one).</summary>
        public int CurrentPose => lastPose;

        Vector3 OffsetOf(int pose) => poseOffsets != null && pose >= 0 && pose < poseOffsets.Length ? poseOffsets[pose] : Vector3.zero;

        Vector3 BlendedOffset()
        {
            int cur = PoseOf(animator.GetCurrentAnimatorStateInfo(0));
            if (cur < 0) cur = lastPose;
            lastPose = cur;
            if (!animator.IsInTransition(0)) return OffsetOf(cur);
            int next = PoseOf(animator.GetNextAnimatorStateInfo(0));
            if (next < 0) next = cur;
            return Vector3.Lerp(OffsetOf(cur), OffsetOf(next), animator.GetAnimatorTransitionInfo(0).normalizedTime);
        }

        bool Culled()
        {
            if (animator.cullingMode == AnimatorCullingMode.AlwaysAnimate) return false;
            foreach (var r in renderers) if (r != null && r.isVisible) return false;
            return true;
        }
    }
}
