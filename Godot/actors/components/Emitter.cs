namespace Engine.Actors.Components;

/// <summary>
/// Something left at an interval, at places taken in turn from a list and coming round again: the blasts of a death,
/// the dust of a crumbling. The emitter keeps the count and the turn; its owner asks it each update whether one is due
/// (<see cref="Step"/>), and leaves there what it leaves: an effect, a sound, a shot.
/// </summary>
/// <typeparam name="T">What a place is: a place of the room, or how far from its owner.</typeparam>
public sealed class Emitter<T>
    where T : struct
{
    private readonly IReadOnlyList<T> _places;
    private readonly int _every;
    private int _wait = 1;
    private int _next;

    /// <summary>An emitter of one every <paramref name="every"/> updates, the first on the first update it is stepped, at <paramref name="places"/> in turn.</summary>
    public Emitter(int every, IReadOnlyList<T> places)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(every);
        ArgumentNullException.ThrowIfNull(places);
        (_every, _places) = (every, places);
    }

    /// <summary>Begins again: the first is due on the next update it is stepped, at the first of its places.</summary>
    public void Begin() => (_wait, _next) = (1, 0);

    /// <summary>
    /// Moves it on by one update, and returns the place of what is due on it; null on an update nothing is due, and
    /// where it has no places.
    /// </summary>
    public T? Step()
    {
        if (--_wait > 0)
            return null;
        _wait = _every;
        if (_places.Count == 0)
            return null;
        T at = _places[_next];
        _next = (_next + 1) % _places.Count;
        return at;
    }
}
