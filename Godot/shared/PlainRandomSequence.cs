
namespace Engine.Shared;

/// <summary>The plain random sequence, which a game has unless it gives its own: a small generator that gives the same numbers for the same seed.</summary>
public sealed class PlainRandomSequence : IRandomSequence
{
    /// <summary>The generator's state, never zero.</summary>
    private uint _state;

    /// <summary>A sequence started from <paramref name="seed"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The seed is zero, from which this generator cannot move.</exception>
    /// <param name="seed">Any number but 0; the same gives the same numbers.</param>
    public PlainRandomSequence(uint seed)
    {
        ArgumentOutOfRangeException.ThrowIfZero(seed);
        _state = seed;
    }

    /// <inheritdoc/>
    public uint Current => _state;

    /// <inheritdoc/>
    public void Restart(uint seed)
    {
        ArgumentOutOfRangeException.ThrowIfZero(seed);
        _state = seed;
    }

    /// <inheritdoc/>
    public uint Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return _state;
    }
}
