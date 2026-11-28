using System;
using Towerfall.Gameplay;
using Towerfall.Player;
using UnityEngine;

namespace Towerfall.Multiplayer
{
    /// <summary>
    /// Who a player is: unique id, team, presence and whether this machine controls it.
    ///
    /// The id is the one the respawn system already uses (<see cref="TeamMember.PlayerId"/>), so there is a single id per
    /// player. Offline it is the provisional local id TeamMember hands out (1, 2, 3...); the network layer will later
    /// give the definitive id through <see cref="TeamMember.AssignPlayerId"/> before the player is used. The team is the
    /// TeamMember's team. Presence follows the player controller for players simulated on this machine and is set from
    /// outside (<see cref="SetRemotePresence"/>) for players simulated elsewhere.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TeamMember))]
    public sealed class PlayerIdentity : MonoBehaviour
    {
        [SerializeField] string displayName = "";
        [SerializeField] PlayerControl control = PlayerControl.Local;

        TeamMember teamMember;
        PrototypePlayerController controller;
        PlayerPresence remotePresence = PlayerPresence.Active;

        public ulong PlayerId => Member.PlayerId;
        public Team Team { get => Member.Team; set => Member.Team = value; }
        public string DisplayName => string.IsNullOrEmpty(displayName) ? $"Player {PlayerId}" : displayName;
        public PlayerControl Control => control;
        public bool IsLocal => control == PlayerControl.Local;
        public TeamMember TeamMember => Member;
        public PrototypePlayerController Controller => controller != null ? controller : controller = GetComponent<PrototypePlayerController>();

        /// <summary>Presence: from the controller while this machine simulates the player, otherwise the value set remotely.</summary>
        public PlayerPresence Presence
        {
            get
            {
                if (!isActiveAndEnabled) return PlayerPresence.Left;
                var c = Controller;
                if (control == PlayerControl.Local && c != null)
                    return c.State switch
                    {
                        PrototypePlayerController.LifeState.WaitingForSpawn => PlayerPresence.WaitingForSpawn,
                        PrototypePlayerController.LifeState.NoSpawnsLeft => PlayerPresence.NoSpawnsLeft,
                        _ => PlayerPresence.Active,
                    };
                return remotePresence;
            }
        }

        /// <summary>Raised after <see cref="Control"/> changes (LocalPlayerControl applies it).</summary>
        public event Action<PlayerIdentity> ControlChanged;

        TeamMember Member => teamMember != null ? teamMember : teamMember = GetComponent<TeamMember>();

        void Awake() { teamMember = GetComponent<TeamMember>(); controller = GetComponent<PrototypePlayerController>(); }
        void OnEnable() => PlayerRegistry.Register(this);
        void OnDisable() => PlayerRegistry.Unregister(this);

        public void SetDisplayName(string value) => displayName = value ?? "";

        public void SetControl(PlayerControl value)
        {
            if (value == control) return;
            control = value;
            ControlChanged?.Invoke(this);
            PlayerRegistry.NotifyControlChanged(this);
        }

        /// <summary>Presence of a player simulated elsewhere (ignored while this machine controls the player).</summary>
        public void SetRemotePresence(PlayerPresence value) => remotePresence = value;
    }
}
