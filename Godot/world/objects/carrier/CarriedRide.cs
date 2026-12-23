using Engine.Core;

namespace Engine.World.Objects;

/// <summary>
/// A ride that outlasts the room it begins in: a <see cref="Carrier"/> that hands the player to a way out starts it,
/// by the name the two carriers of the ride share, and the carrier of that name in the room reached takes the player
/// up as its room is entered and ends it. Every game has it.
/// </summary>
public sealed class CarriedRide : ISessionService
{
    /// <summary>The name of the ride under way; empty while none is.</summary>
    public string UnderWay { get; private set; } = "";

    /// <summary>Whether a ride is under way.</summary>
    public bool IsUnderWay => UnderWay.Length > 0;

    /// <summary>Starts the ride called <paramref name="ride"/>, as its carrier leaves its room with the player.</summary>
    /// <exception cref="InvalidOperationException">A ride is under way already.</exception>
    public void Leave(string ride)
    {
        ArgumentException.ThrowIfNullOrEmpty(ride);
        if (IsUnderWay)
            throw new InvalidOperationException($"The ride \"{ride}\" leaves while the ride \"{UnderWay}\" is under way.");
        UnderWay = ride;
    }

    /// <summary>
    /// Whether the ride called <paramref name="ride"/> is under way, for the carrier that would finish it; if so it is
    /// that carrier's from here, and no longer under way.
    /// </summary>
    public bool Arrives(string ride)
    {
        if (!IsUnderWay || UnderWay != ride)
            return false;
        UnderWay = "";
        return true;
    }

    /// <summary>A game begun again has no ride under way.</summary>
    public void BeginAgain() => UnderWay = "";
}
