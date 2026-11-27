using UnityEngine;

namespace Towerfall.Player.Visual
{
    /// <summary>
    /// Analytic two-bone IK for a humanoid arm (shoulder -> elbow -> hand), applied on top of the animated
    /// pose. Visual only: it rotates bones, never moves or scales them, and knows nothing about gameplay.
    /// Never stretches: when the target is out of reach the arm stops at 95% of its length and the caller
    /// is told through <see cref="Result.unreachable"/>.
    /// Runtime port of the CharacterFit_Test prototype (same maths, same results).
    /// </summary>
    public static class ArmIK
    {
        public struct Result
        {
            public float reach;        // distance shoulder->target / arm length (>1 = unreachable)
            public bool unreachable;   // target farther than the clamped reach
            public float twistDeg;     // roll of the upper arm around its own axis compared with a pure swing (anatomical check)
            public float elbowDeg;     // final interior elbow angle
        }

        /// <summary>Maximum extension of the arm: a fully locked elbow looks broken.</summary>
        public const float MaxExtension = 0.95f;

        /// <summary>
        /// Puts the hand at <paramref name="targetPos"/> with rotation <paramref name="targetRot"/>. The elbow bends
        /// towards <paramref name="hintDir"/>. Weight 0 leaves the animated pose, 1 applies the full solution
        /// (blended per bone in local space).
        /// </summary>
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

            // law of cosines: elbow position on the plane chosen by the hint
            float cosA = Mathf.Clamp((a * a + dc * dc - b * b) / (2f * a * dc), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 hp = Vector3.ProjectOnPlane(hintDir, axis);
            if (hp.sqrMagnitude < 1e-8f) hp = Vector3.ProjectOnPlane(L - U, axis);
            hp.Normalize();
            Vector3 elbow = U + axis * (a * cosA) + hp * (a * sinA);
            Vector3 tc = U + axis * dc;

            // upper arm: map the animated hinge plane onto the new one (keeps the elbow hinge of the animation)
            Vector3 oldUp = (L - U).normalized, oldFo = (H - L).normalized, oldN = Vector3.Cross(oldUp, oldFo);
            Vector3 newUp = (elbow - U).normalized, newFo = (tc - elbow).normalized, newN = Vector3.Cross(newUp, newFo);
            Quaternion swing = Quaternion.FromToRotation(oldUp, newUp);
            Quaternion rotU = (oldN.sqrMagnitude < 1e-6f || newN.sqrMagnitude < 1e-6f) ? swing
                : Quaternion.LookRotation(newUp, newN) * Quaternion.Inverse(Quaternion.LookRotation(oldUp, oldN));
            upper.rotation = rotU * upper.rotation;
            res.twistDeg = Quaternion.Angle(rotU, swing);
            // forearm: aim at the (clamped) target; hand: requested orientation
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

        /// <summary>Rotation that puts the hand's finger axis and palm normal (both hand-local) onto the requested world directions.</summary>
        public static Quaternion HandRotation(Vector3 fingerLocal, Vector3 palmLocal, Vector3 fingerWorld, Vector3 palmWorld)
        {
            Vector3 pl = Vector3.ProjectOnPlane(palmLocal, fingerLocal).normalized, pw = Vector3.ProjectOnPlane(palmWorld, fingerWorld).normalized;
            return Quaternion.LookRotation(fingerWorld.normalized, pw) * Quaternion.Inverse(Quaternion.LookRotation(fingerLocal.normalized, pl));
        }

        /// <summary>Small additive correction spread evenly over a chain of bones (e.g. spine, chest, upper chest); degrees around the character's axes.</summary>
        public static void Spread(Transform[] bones, Transform root, float yawRight, float pitchBack, float rollLeft) =>
            Spread(bones, root.up, root.right, root.forward, yawRight, pitchBack, rollLeft);

        /// <summary>Same as <see cref="Spread(Transform[], Transform, float, float, float)"/> around explicit axes (e.g. the character's axes pitched by the aim).</summary>
        public static void Spread(Transform[] bones, Vector3 up, Vector3 right, Vector3 forward, float yawRight, float pitchBack, float rollLeft)
        {
            int n = 0; foreach (var t in bones) if (t) n++;
            if (n == 0) return;
            var q = Quaternion.AngleAxis(yawRight / n, up) * Quaternion.AngleAxis(-pitchBack / n, right) * Quaternion.AngleAxis(rollLeft / n, forward);
            foreach (var t in bones) if (t) t.rotation = q * t.rotation;
        }
    }
}
