using UnityEngine;

namespace Towerfall.Combat
{
    /// <summary>Kind of an explosion: it alone decides the player push (2026-12-06: one configuration per kind).</summary>
    public enum PushKind : byte { Rocket = 0, Bomb = 1, Mine = 2, Meteor = 3 }

    /// <summary>One explosion as given to the Exploded listeners (player health / push on the host).</summary>
    public struct ExplosionInfo
    {
        public Vector3 Center; public float Radius, ImpulseScale, MaxKnockback; public PushKind Push; public Transform Instigator;
    }

    /// <summary>
    /// Player push per explosion kind (velocity change, m/s), the single place that decides it:
    ///   Rocket  the ORIGINAL linear push, maxKnockback * (1 - d / radius), no curve, no caps (as before 2026-12-05)
    ///   Bomb    the distance curve x3 (BombScale), caps x1.5 (2026-12-06)
    ///   Mine    the distance curve x1, caps 24 / 9 m/s (unchanged since 2026-12-05)
    ///   Meteor  the distance curve x1, caps 24 / 9 m/s (unchanged since 2026-12-05)
    /// Every explosion declares its kind when it detonates; nothing shared or global changes another weapon's push.
    /// </summary>
    public static class ExplosionPush
    {
        public const float BombScale = 3f;

        public static Vector3 Velocity(PushKind kind, Vector3 offset, float radius, float maxKnockback) => kind switch
        {
            PushKind.Rocket => Linear(offset, radius, maxKnockback),
            PushKind.Bomb => ExplosionSystem.KnockbackVelocity(offset, radius, maxKnockback, BombScale),
            _ => ExplosionSystem.KnockbackVelocity(offset, radius, maxKnockback, 1f),
        };

        /// <summary>The rocket push as it was originally: linear to the radius, straight away from the blast.</summary>
        public static Vector3 Linear(Vector3 offset, float radius, float maxKnockback)
        {
            float d = offset.magnitude;
            if (radius <= 0f || d >= radius) return Vector3.zero;
            float force = maxKnockback * (1f - d / radius);
            return (d < 0.01f ? Vector3.up : offset / d) * force;
        }
    }
}
