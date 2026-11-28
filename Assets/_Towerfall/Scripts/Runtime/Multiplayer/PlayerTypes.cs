namespace Towerfall.Multiplayer
{
    /// <summary>Who drives a player on this machine.</summary>
    public enum PlayerControl : byte
    {
        /// <summary>Driven by this machine's keyboard and mouse; owns the camera, audio listener and HUD.</summary>
        Local = 0,
        /// <summary>Driven from elsewhere (another player, later the network): no input, no camera, no audio listener.</summary>
        Remote = 1,
    }

    /// <summary>Life-cycle of a player in the match (presentation-friendly, independent of the controller type).</summary>
    public enum PlayerPresence : byte
    {
        Joining = 0,
        Active = 1,
        WaitingForSpawn = 2,
        NoSpawnsLeft = 3,
        Left = 4,
    }

    /// <summary>
    /// Implemented by components that read this machine's keyboard / mouse directly (outside the player controller).
    /// <see cref="LocalPlayerControl"/> switches them off for remote players.
    /// </summary>
    public interface ILocalInputConsumer
    {
        void SetLocalInputEnabled(bool enabled);
    }
}
