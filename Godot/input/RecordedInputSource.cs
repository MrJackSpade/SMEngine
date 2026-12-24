namespace Engine.Input;

/// <summary>
/// A recording being played: each update it gives the inputs the recording holds for that update, and which of them are
/// newly pressed. Its names are the inputs of the game's first scheme (<see cref="ControlSchemes.IntentsOfRecorded"/>).
/// </summary>
public sealed class RecordedInputSource : IInputSource
{
    /// <summary>The recording played.</summary>
    private readonly DemoRecording _recording;

    /// <summary>The actions held in the update last given by <see cref="Next"/>; none before the first.</summary>
    private IReadOnlyList<GameAction> _heldBefore = [];

    /// <summary>The place in the recording of the update given next, the first being 0.</summary>
    private int _next;

    /// <summary>A source playing <paramref name="recording"/> from its first update.</summary>
    /// <param name="recording">The actions held and pressed in each update, and whether the last are held on after the end.</param>
    public RecordedInputSource(DemoRecording recording)
    {
        ArgumentNullException.ThrowIfNull(recording);
        _recording = recording;
    }

    /// <summary>Whether the recording has been played to its end. One that goes on holding its last actions never is.</summary>
    public bool IsOver => _next >= _recording.Updates.Count && !_recording.HoldsLast;

    /// <inheritdoc/>
    public IReadOnlySet<string> TakeInputsDown(ControlSchemes schemes) => Take().Held.Select(action => action.Name).ToHashSet();

    /// <inheritdoc/>
    /// <remarks>A recording holds actions alone.</remarks>
    public IReadOnlyList<string> TakeButtonsPressed() => [];

    /// <summary>
    /// What is done in the recording's next update: the inputs it holds, and those it says are newly pressed, or, where it
    /// does not say, whatever it holds that it did not hold the update before.
    /// </summary>
    public InputSample Next()
    {
        (IReadOnlyList<GameAction> held, IReadOnlyList<GameAction>? pressed) = Take();
        IReadOnlyList<GameAction> before = _heldBefore;
        _heldBefore = held;
        return InputSample.None with
        {
            Down = held.Select(action => action.Name).ToHashSet(),
            Pressed = (pressed ?? held.Where(action => !before.Contains(action))).Select(action => action.Name).ToHashSet(),
        };
    }

    /// <summary>Takes the recording's next update: nothing once it is over, its last actions for one that holds them.</summary>
    private (IReadOnlyList<GameAction> Held, IReadOnlyList<GameAction>? Pressed) Take()
    {
        if (_next < _recording.Updates.Count)
        {
            int update = _next++;
            return (_recording.Updates[update], _recording.Pressed[update]);
        }

        // Held on past the end, nothing is pressed again.
        return _recording.HoldsLast ? (_recording.Updates[^1], []) : ([], null);
    }
}
