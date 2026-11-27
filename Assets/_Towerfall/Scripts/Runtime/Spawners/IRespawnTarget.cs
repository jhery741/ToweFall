using Towerfall.Gameplay;
using UnityEngine;

namespace Towerfall.Spawners
{
    /// <summary>
    /// What RespawnService needs from a player: who it is, its team, the volume it occupies, and three
    /// answers. The service calls back; the player never picks a platform itself (with a network, the
    /// server would run the service and these calls would become messages to the owner).
    /// </summary>
    public interface IRespawnTarget
    {
        /// <summary>Stable id (TeamMember.PlayerId), never 0.</summary>
        ulong PlayerId { get; }
        Team Team { get; }
        /// <summary>Root of the player: its own colliders are excluded from the room check; its position is its feet.</summary>
        Transform Root { get; }
        /// <summary>The player's capsule, in its local space: centre, total height and radius (contact skin included).</summary>
        Vector3 CapsuleCenter { get; }
        float CapsuleHeight { get; }
        float CapsuleRadius { get; }

        /// <summary>A platform was reserved and validated: place the player at this pose now.</summary>
        void OnSpawnGranted(Vector3 feet, Quaternion rotation, SpawnPlatform platform);
        /// <summary>No platform for now: the player is queued and will be called back.</summary>
        void OnSpawnWaiting();
        /// <summary>Every platform of the team is lost: no respawn, ever.</summary>
        void OnNoSpawnsLeft();
    }
}
