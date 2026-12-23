namespace Engine.Shared;

/// <summary>A timer measured in updates. It counts down to zero and stays there.</summary>
public readonly record struct Countdown
{
    /// <summary>A countdown with <paramref name="remaining"/> updates left.</summary>
    /// <param name="remaining">The updates left, not less than nothing.</param>
    private Countdown(int remaining) => Remaining = remaining;

    /// <summary>A countdown that has already ended.</summary>
    public static Countdown Over => default;

    /// <summary>A countdown that ends after the given number of updates.</summary>
    /// <param name="updates">How many updates it runs; 0 for one that has ended already.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number of updates is negative.</exception>
    public static Countdown Of(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        return new(updates);
    }

    /// <summary>The updates left before it ends.</summary>
    public int Remaining { get; }

    /// <summary>Whether updates are left.</summary>
    public bool IsRunning => Remaining > 0;

    /// <summary>Whether it has ended.</summary>
    public bool IsOver => Remaining == 0;

    /// <summary>The countdown one update later. One that is over stays over.</summary>
    public Countdown Stepped() => IsOver ? this : new(Remaining - 1);

    /// <summary>
    /// Counts <paramref name="countdown"/> on by one update, and says whether that update is the one it ends on: so only
    /// for one that had updates left and now has none, and never for one already over.
    /// </summary>
    public static bool EndsOnStep(ref Countdown countdown)
    {
        if (countdown.IsOver)
            return false;
        countdown = countdown.Stepped();
        return countdown.IsOver;
    }
}
