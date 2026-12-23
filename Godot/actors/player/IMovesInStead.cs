namespace Engine.Actors;

/// <summary>
/// A movement of a game's that moves the player in place of the state they are in, as a throw does
/// (<see cref="Throw"/>), while that state goes on otherwise: it is asked its input, and may give way to another, which
/// this goes on moving in place of, until the game takes it away (<see cref="Player.MovedInsteadBy"/>).
/// </summary>
public interface IMovesInStead
{
    /// <summary>
    /// Moves the player through one update in place of <paramref name="state"/>'s own movement. Returns null while it
    /// goes on; otherwise the state its movement puts them in.
    /// </summary>
    /// <param name="owner">The player who is moved.</param>
    /// <param name="state">The state they are in, whose own movement is not played.</param>
    PlayerState? Move(Player owner, PlayerState state);
}
