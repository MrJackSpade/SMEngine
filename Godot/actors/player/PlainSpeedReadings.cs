using Engine.Shared;

namespace Engine.Actors;

/// <summary>The plain reading of the player's speed against its limits, which a game has unless it gives its own: one number compared with another.</summary>
public sealed class PlainSpeedReadings : ISpeedReadings
{
    /// <inheritdoc/>
    public bool IsPastTop(Pixels speed, Pixels top) => speed > top;

    /// <inheritdoc/>
    public bool IsAtCap(Pixels dash, Pixels cap) => dash >= cap;

    /// <summary>However the player is held to be going, it is how fast they move that is compared.</summary>
    /// <param name="size">The speed, in pixels an update, either way.</param>
    /// <param name="whole">How many whole pixels an update are to be reached.</param>
    public bool ReachesWhole(Pixels size, int whole) => size.Abs().Whole >= whole;
}
