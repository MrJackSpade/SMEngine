namespace Engine.Core;

/// <summary>
/// A scripted sequence: steps in order, played once an update, each saying when it is over. A step that takes time
/// holds the sequence until its last update; a step that takes none, as telling something a word does, gives way to
/// the next within the same update. A room's sequence, a cinematic or a thing in a room may each be written as one,
/// in code, from the steps of <see cref="Steps"/> and steps of its own.
/// </summary>
/// <remarks>
/// A sequence is itself a step, so one may be a step of another, or one of several played side by side
/// (<see cref="Steps.Together"/>).
/// </remarks>
public sealed class Sequence : SequenceStep
{
    private readonly IReadOnlyList<SequenceStep> _steps;
    private bool _begun;

    /// <summary>A sequence of <paramref name="steps"/>, in order.</summary>
    public Sequence(params SequenceStep[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = [.. steps];
    }

    /// <summary>Which of its steps is its step now, counted from none; the count of them once it is over.</summary>
    public int At { get; private set; }

    /// <summary>Whether every step is over.</summary>
    public bool IsOver => At >= _steps.Count;

    /// <summary>Plays one update, and returns whether the sequence is over after it.</summary>
    public bool PlayUpdate()
    {
        Play();
        return IsOver;
    }

    /// <inheritdoc/>
    public override StepState Play()
    {
        while (!IsOver)
        {
            if (!_begun)
            {
                _steps[At].Begin();
                _begun = true;
            }

            StepState state = _steps[At].Play();
            if (state == StepState.Going)
                return StepState.Going;
            At++;
            _begun = false;
            if (state == StepState.Over)
                return IsOver ? StepState.Over : StepState.Going;
        }

        return StepState.Passed;
    }
}
