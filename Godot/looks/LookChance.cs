namespace Engine.Looks;

/// <summary>
/// A look's own chance (#5311), apart from play's, which no look draws from: the same each time the look is shown in the
/// same room, as it is begun from the room's name and the look's.
/// </summary>
public sealed class LookChance
{
    /// <summary>What the next number is worked out from: never 0, from which every number would be 0.</summary>
    private ulong _state;

    /// <summary>A chance begun from <paramref name="room"/>, the room's name, and <paramref name="look"/>, the look's.</summary>
    /// <param name="room">The room's file, by its path; for a page of words, the page's name.</param>
    /// <param name="look">The look's data file, by its path.</param>
    public LookChance(string room, string look)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(look);

        // The text's own hash differs from run to run, so its characters are folded in by hand (FNV-1a).
        ulong hash = 14695981039346656037;
        foreach (char character in $"{room}\n{look}")
            hash = (hash ^ character) * 1099511628211;
        _state = hash == 0 ? 1 : hash;
    }

    /// <summary>The next number, from 0 to just under 1.</summary>
    public double Next()
    {
        // xorshift64*: short and quick, and its numbers are as even as a look needs.
        _state ^= _state >> 12;
        _state ^= _state << 25;
        _state ^= _state >> 27;
        return ((_state * 2685821657736338717) >> 11) / (double)(1UL << 53);
    }

    /// <summary>The next whole number from 0 to just under <paramref name="bound"/>.</summary>
    /// <param name="bound">One more than the most it may be.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bound"/> is not more than 0.</exception>
    public int Below(int bound)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bound);
        return (int)(Next() * bound);
    }
}
