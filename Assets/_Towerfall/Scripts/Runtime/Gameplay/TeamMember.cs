using System;
using UnityEngine;

namespace Towerfall.Gameplay
{
    /// <summary>
    /// Team of a player (or any team-owned object), and the player's stable identifier.
    ///
    /// PlayerId: unique per player for the whole session, assigned at runtime (never serialized, so
    /// it can never be duplicated by copying a scene object). Locally it comes from a counter; with
    /// Netcode for GameObjects it will be set from the owner's client id (OwnerClientId + 1, so that
    /// 0 stays "no player") through AssignPlayerId before the player first respawns.
    /// </summary>
    public sealed class TeamMember : MonoBehaviour
    {
        [SerializeField] Team team;

        [NonSerialized] ulong playerId;
        static ulong nextLocalId = 1;

        public Team Team
        {
            get => team;
            set => team = value;
        }

        /// <summary>Stable id of this player (never 0).</summary>
        public ulong PlayerId
        {
            get
            {
                if (playerId == 0) playerId = nextLocalId++;
                return playerId;
            }
        }

        /// <summary>
        /// Sets the id from an external authority (e.g. the network owner). Must be called before the
        /// id is first used; 0 is not a valid id.
        /// </summary>
        public void AssignPlayerId(ulong id)
        {
            if (id == 0) throw new ArgumentException("0 is not a valid player id.", nameof(id));
            if (playerId != 0 && playerId != id)
                Debug.LogWarning($"[Towerfall] {name}: player id changed from {playerId} to {id}.", this);
            playerId = id;
        }
    }
}
