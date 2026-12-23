namespace Engine.Actors.Components;

/// <summary>
/// A state in which its owner does nothing for a count of updates, and which another then follows: the wait between
/// two things something small does. On the last update of the count it names the state that follows, which is entered
/// then and first runs on the update after.
/// </summary>
/// <typeparam name="TOwner">What the state belongs to.</typeparam>
public sealed class Pause<TOwner> : State<TOwner>
{
    private readonly Func<State<TOwner>> _then;
    private readonly string _name;
    private Engine.Shared.Countdown _left;

    /// <summary>A wait of <paramref name="updates"/> updates, at least one, followed by the state <paramref name="then"/> gives.</summary>
    /// <param name="updates">How many updates the owner does nothing for.</param>
    /// <param name="then">Gives the state that follows, asked once, on the last update of the wait.</param>
    /// <param name="name">What the wait is called while it lasts (<see cref="State{TOwner}.Name"/>).</param>
    public Pause(int updates, Func<State<TOwner>> then, string name = "Pause")
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(updates, 1);
        ArgumentNullException.ThrowIfNull(then);
        ArgumentException.ThrowIfNullOrEmpty(name);
        _left = Engine.Shared.Countdown.Of(updates);
        _then = then;
        _name = name;
    }

    /// <inheritdoc/>
    public override string Name => _name;

    /// <inheritdoc/>
    public override State<TOwner> Step(TOwner owner)
    {
        _left = _left.Stepped();
        return _left.IsOver ? _then() : this;
    }
}
