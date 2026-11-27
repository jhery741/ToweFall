using Towerfall.Player.Visual;
using UnityEngine;

// TEST ONLY (CharacterFit_PlayerTest, stage 3A). Extra head/torso correction applied ONLY while the Animator plays the
// Run state, weighted by how much Run is in the pose (0 in Idle / Aim / Fire, blended during the transitions).
// Runs in LateUpdate BEFORE BazookaHoldPose (order -50 < 0), so pose E then places the bazooka on the corrected palm,
// applies its own approved head/torso values and solves the arms with ArmIK as usual. Rotations only: no bone is
// moved or scaled. Pose E (BazookaHoldPose) is not modified.
[DefaultExecutionOrder(-50)]
public class RunPoseCorrectionTest : MonoBehaviour
{
    public Animator animator;
    public string runState = "Run";
    [Tooltip("Degrees at full Run weight. Neck: extension (+ = head up and back). Head: + = look up.")]
    public float neckUp = 0f, headUp = 0f;
    [Tooltip("Degrees at full Run weight, + = head tilted to the character's left (away from the tube).")]
    public float headTiltLeft = 0f;
    [Tooltip("Degrees at full Run weight, spread over Spine / Chest / UpperChest. + = lean back / lean left.")]
    public float torsoBack = 0f, torsoLeanLeft = 0f;

    public float RunWeight { get; private set; }

    Transform[] torso; Transform neck, head, root; int runHash; bool ready;

    void OnEnable() { ready = false; }

    void Cache()
    {
        if (animator == null || !animator.isHuman) return;
        root = animator.transform; runHash = Animator.StringToHash(runState);
        torso = new[] { animator.GetBoneTransform(HumanBodyBones.Spine), animator.GetBoneTransform(HumanBodyBones.Chest), animator.GetBoneTransform(HumanBodyBones.UpperChest) };
        neck = animator.GetBoneTransform(HumanBodyBones.Neck); head = animator.GetBoneTransform(HumanBodyBones.Head);
        ready = head != null;
    }

    float Weight()
    {
        var cur = animator.GetCurrentAnimatorStateInfo(0);
        if (!animator.IsInTransition(0)) return cur.shortNameHash == runHash ? 1f : 0f;
        float t = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime);
        return (cur.shortNameHash == runHash ? 1f - t : 0f) + (animator.GetNextAnimatorStateInfo(0).shortNameHash == runHash ? t : 0f);
    }

    void LateUpdate()
    {
        if (!ready) Cache();
        RunWeight = 0f;
        if (!ready || !animator.isActiveAndEnabled) return;
        float w = RunWeight = Weight();
        if (w <= 0f) return;                                   // Idle, Aim, Fire: nothing at all
        if (torsoBack != 0f || torsoLeanLeft != 0f) ArmIK.Spread(torso, root, 0f, torsoBack * w, torsoLeanLeft * w);
        if (neck != null && neckUp != 0f) neck.rotation = Quaternion.AngleAxis(-neckUp * w, root.right) * neck.rotation;
        if (headUp != 0f || headTiltLeft != 0f) head.rotation = Quaternion.AngleAxis(-headUp * w, root.right) * Quaternion.AngleAxis(headTiltLeft * w, root.forward) * head.rotation;
    }
}
