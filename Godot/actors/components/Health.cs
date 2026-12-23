namespace Engine.Actors.Components;

/// <summary>How much damage something can still take. It reports when it runs out; its owner decides what follows.</summary>
public sealed class Health
{
    /// <summary>Full health of <paramref name="maximum"/>.</summary>
    /// <param name="maximum">The most it can hold, at least 1, and what it begins with.</param>
    /// <exception cref="ArgumentOutOfRangeException">The maximum is not positive.</exception>
    public Health(int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
        Maximum = maximum;
        Current = maximum;
    }

    /// <summary>The most it can hold.</summary>
    public int Maximum { get; }

    /// <summary>What is left, zero through <see cref="Maximum"/>.</summary>
    public int Current { get; private set; }

    /// <summary>Whether none is left.</summary>
    public bool IsEmpty => Current == 0;

    /// <summary>Whether <paramref name="damage"/> would leave none.</summary>
    /// <param name="damage">The damage asked about; none of it is taken.</param>
    public bool WouldBeEmptiedBy(int damage) => damage >= Current;

    /// <summary>Takes damage off, stopping at zero.</summary>
    /// <param name="damage">How much is taken off, 0 or more; what is past the health left is lost.</param>
    public void Take(int damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        Current = Math.Max(0, Current - damage);
    }

    /// <summary>Gives health back, stopping at the maximum.</summary>
    /// <param name="amount">How much is given back, 0 or more; what there is no room for is lost.</param>
    public void Restore(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        Current = Math.Min(Maximum, Current + amount);
    }
}
