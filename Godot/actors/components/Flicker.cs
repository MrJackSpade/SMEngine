using Engine.Shared;

namespace Engine.Actors.Components;

/// <summary>
/// Something flickering into being: steps, each so many updates long, some of which show it. Its owner begins it,
/// steps it once an update, and shows its visual when told to (<see cref="Step"/>); what the owner does while it
/// runs, and when it hides the visual again, are the owner's.
/// </summary>
public sealed class Flicker
{
    private readonly (int Updates, bool Shows)[] _steps;
    private Countdown _wait;
    private int _next;

    /// <summary>A flicker of <paramref name="steps"/>, in order: how long each lasts, and whether it is shown as the step begins.</summary>
    public Flicker(IEnumerable<(int Updates, bool Shows)> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = [.. steps];
    }

    /// <summary>Whether a step of it is still running.</summary>
    public bool IsRunning => _wait.IsRunning;

    /// <summary>Begins it: its first step begins on the next update.</summary>
    public void Begin() => (_wait, _next) = (Countdown.Of(1), 0);

    /// <summary>
    /// Moves it on by one update, and returns whether what flickers is to be shown now: as a step that shows it
    /// begins, and on every update once its last step has run out.
    /// </summary>
    public bool Step()
    {
        if (_wait.IsRunning)
        {
            _wait = _wait.Stepped();
            if (_wait.IsRunning || _next >= _steps.Length)
                return false;
            (int updates, bool shows) = _steps[_next++];
            _wait = Countdown.Of(updates);
            if (!shows)
                return false;
        }

        return true;
    }
}
