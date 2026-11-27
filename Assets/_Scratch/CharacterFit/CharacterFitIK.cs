using UnityEngine;

// TEST ONLY (CharacterFit_Test). Analytic two-bone IK for a humanoid arm, applied on top of the animated pose in LateUpdate.
// Never stretches bones: if the target is out of reach the arm stops fully extended (95% of length) and the caller is told.
public static class CharacterFitIK
{
    public struct Result
    {
        public float reach;        // distance shoulder->target / arm length (>1 = unreachable)
        public bool unreachable;   // target farther than the clamped reach
        public float twistDeg;     // roll of the upper arm around its own axis compared with a pure swing (anatomical check)
        public float elbowDeg;     // final interior elbow angle
    }

    const float MaxExtension = 0.95f;   // keep a little bend: a fully locked elbow looks broken

    public static Result SolveArm(Transform upper, Transform lower, Transform hand, Vector3 targetPos, Quaternion targetRot, Vector3 hintDir, float weight)
    {
        var res = new Result();
        weight = Mathf.Clamp01(weight);
        if (weight <= 0f) return res;
        Quaternion u0 = upper.localRotation, l0 = lower.localRotation, h0 = hand.localRotation;
        Vector3 U = upper.position, L = lower.position, H = hand.position;
        float a = (L - U).magnitude, b = (H - L).magnitude;
        Vector3 toT = targetPos - U; float d = toT.magnitude;
        res.reach = d / (a + b);
        float dMax = (a + b) * MaxExtension, dMin = Mathf.Abs(a - b) + 0.01f;
        res.unreachable = d > dMax;
        float dc = Mathf.Clamp(d, dMin, dMax);
        Vector3 axis = d > 1e-5f ? toT / d : (L - U).normalized;

        float cosA = Mathf.Clamp((a * a + dc * dc - b * b) / (2f * a * dc), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 hp = Vector3.ProjectOnPlane(hintDir, axis);
        if (hp.sqrMagnitude < 1e-8f) hp = Vector3.ProjectOnPlane(L - U, axis);
        hp.Normalize();
        Vector3 elbow = U + axis * (a * cosA) + hp * (a * sinA);
        Vector3 tc = U + axis * dc;

        Vector3 oldUp = (L - U).normalized, oldFo = (H - L).normalized, oldN = Vector3.Cross(oldUp, oldFo);
        Vector3 newUp = (elbow - U).normalized, newFo = (tc - elbow).normalized, newN = Vector3.Cross(newUp, newFo);
        Quaternion swing = Quaternion.FromToRotation(oldUp, newUp);
        Quaternion rotU = (oldN.sqrMagnitude < 1e-6f || newN.sqrMagnitude < 1e-6f) ? swing
            : Quaternion.LookRotation(newUp, newN) * Quaternion.Inverse(Quaternion.LookRotation(oldUp, oldN));   // keeps the elbow hinge of the animation
        upper.rotation = rotU * upper.rotation;
        res.twistDeg = Quaternion.Angle(rotU, swing);
        Vector3 curFo = (hand.position - lower.position).normalized;
        lower.rotation = Quaternion.FromToRotation(curFo, (tc - lower.position).normalized) * lower.rotation;
        hand.rotation = targetRot;
        res.elbowDeg = Vector3.Angle(upper.position - lower.position, hand.position - lower.position);

        if (weight < 1f)
        {
            Quaternion u1 = upper.localRotation, l1 = lower.localRotation, h1 = hand.localRotation;
            upper.localRotation = Quaternion.Slerp(u0, u1, weight); lower.localRotation = Quaternion.Slerp(l0, l1, weight); hand.localRotation = Quaternion.Slerp(h0, h1, weight);
        }
        return res;
    }

    // Rotation that puts the hand's finger axis and palm normal (both in hand-local space) onto the requested world directions.
    public static Quaternion HandRotation(Vector3 fingerLocal, Vector3 palmLocal, Vector3 fingerWorld, Vector3 palmWorld)
    {
        Vector3 pl = Vector3.ProjectOnPlane(palmLocal, fingerLocal).normalized, pw = Vector3.ProjectOnPlane(palmWorld, fingerWorld).normalized;
        return Quaternion.LookRotation(fingerWorld.normalized, pw) * Quaternion.Inverse(Quaternion.LookRotation(fingerLocal.normalized, pl));
    }

    // Small additive correction spread over a chain of bones (e.g. spine, chest, upper chest), angles in degrees around the character's axes.
    public static void Spread(Transform[] bones, Transform root, float yawRight, float pitchBack, float rollLeft)
    {
        int n = 0; foreach (var t in bones) if (t) n++;
        if (n == 0) return;
        var q = Quaternion.AngleAxis(yawRight / n, root.up) * Quaternion.AngleAxis(-pitchBack / n, root.right) * Quaternion.AngleAxis(rollLeft / n, root.forward);
        foreach (var t in bones) if (t) t.rotation = q * t.rotation;
    }
}
