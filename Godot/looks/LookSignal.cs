namespace Engine.Looks;

/// <summary>
/// What a look is told has happened (#5311): a signal (<see cref="LookSignals"/>) or a cue, by its name, and where, with the
/// facts of a signal as they were when it happened, as plain values, since what it happened to may be gone by the time a
/// look is told.
/// </summary>
/// <param name="Name">The signal's or the cue's name.</param>
/// <param name="X">How far across the room it happened.</param>
/// <param name="Y">How far down the room it happened.</param>
/// <param name="Facts">The signal's facts, a record of the kind its name says (<see cref="LookSignals"/>); for a cue, the thing it was shown of (<see cref="ThingFacts"/>), or none.</param>
/// <param name="IsCue">Whether it is a cue, of a name the game or a mod chose, and not one of the signals.</param>
public readonly record struct LookSignal(string Name, double X, double Y, object? Facts, bool IsCue);
