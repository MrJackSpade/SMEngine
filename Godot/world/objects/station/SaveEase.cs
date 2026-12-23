namespace Engine.World.Objects;

/// <summary>How a game has its stations' saves made, apart from the plain way.</summary>
[Flags]
public enum SaveEase
{
    /// <summary>Plainly: the station works for its usual span, asks first where it has a question, and tells that it is done in a message.</summary>
    None = 0,

    /// <summary>
    /// The station works for its fast span (<see cref="Station.FastSaveUpdates"/>) in place of its usual one.
    /// </summary>
    Fast = 1,

    /// <summary>
    /// The station asks nothing, and saves as its work ends; a player who presses left, right or jump before then is
    /// let go with nothing saved.
    /// </summary>
    NoPrompt = 2,

    /// <summary>
    /// That the save is done is told in a notice play goes on under (<see cref="Core.GameSession.RequestNotice"/>), not
    /// a message the player must dismiss.
    /// </summary>
    NoPause = 4,

    /// <summary>
    /// A no to the station's question holds until its room is entered again. Without it the no holds only while the
    /// player stays in the station: one who steps out and back in is asked again.
    /// </summary>
    NoHoldsForVisit = 8,
}
