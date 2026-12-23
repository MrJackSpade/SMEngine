using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// How the player's speed is read against its limits, and against what asks how fast they move up or down. The engine has no
/// reading of its own: the game supplies one through its <see cref="Core.GameDefinition"/>.
/// </summary>
public interface ISpeedReadings
{
    /// <summary>Whether a speed that has just gained is past the top speed, so that the top speed replaces it.</summary>
    /// <param name="speed">The speed across as the gain has left it, in pixels an update.</param>
    /// <param name="top">The top speed of the move values the player goes by.</param>
    bool IsPastTop(Pixels speed, Pixels top);

    /// <summary>Whether a dash has reached its cap, so that the cap holds it and it gains no more.</summary>
    /// <param name="dash">The dash's speed, which is added to the player's own, in pixels an update.</param>
    /// <param name="cap">The most a dash may add.</param>
    bool IsAtCap(Pixels dash, Pixels cap);

    /// <summary>
    /// Whether a speed up or down reads as at least <paramref name="whole"/> whole pixels an update.
    /// <paramref name="size"/> is the speed's size the way the player is held to be going
    /// (<see cref="Player.HeldSpeedUpOrDown"/>), which is less than nothing once gravity has worn the speed of a
    /// rise, or of a player adrift, past rest and they come down.
    /// </summary>
    /// <param name="size">The speed's size, in pixels an update.</param>
    /// <param name="whole">The whole pixels it must read as.</param>
    bool ReachesWhole(Pixels size, int whole);
}
