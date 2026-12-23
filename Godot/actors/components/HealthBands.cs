namespace Engine.Actors.Components;

/// <summary>
/// A table of "with at least this much health, this": the looks an enemy takes as it is worn down, or anything else
/// it settles by the health it has left. The bands are given most health first, and the band of a health is the
/// first it reaches; a health below them all is in the last.
/// </summary>
/// <typeparam name="T">What each band holds: a look's name, colours, speeds.</typeparam>
public sealed class HealthBands<T>
{
    private readonly List<(int Least, T Holds)> _bands = [];

    /// <summary>How many bands there are.</summary>
    public int Count => _bands.Count;

    /// <summary>What every band holds, most health first.</summary>
    public IEnumerable<T> All => _bands.Select(band => band.Holds);

    /// <summary>Forgets every band.</summary>
    public void Clear() => _bands.Clear();

    /// <summary>Adds a band below those already there: with at least <paramref name="least"/> health, <paramref name="holds"/>.</summary>
    /// <exception cref="ArgumentException">The band is not below the one before it.</exception>
    public void Add(int least, T holds)
    {
        if (_bands.Count > 0 && least >= _bands[^1].Least)
            throw new ArgumentException($"A band of at least {least} health is not below the one before it, of at least {_bands[^1].Least}.", nameof(least));
        _bands.Add((least, holds));
    }

    /// <summary>Which band <paramref name="health"/> is in, from 0 for the one of most health.</summary>
    /// <exception cref="InvalidOperationException">There are no bands.</exception>
    public int IndexAt(int health)
    {
        if (_bands.Count == 0)
            throw new InvalidOperationException("There are no bands of health to tell one by.");
        for (int band = 0; band < _bands.Count; band++)
        {
            if (health >= _bands[band].Least)
                return band;
        }

        return _bands.Count - 1;
    }

    /// <summary>What the band <paramref name="health"/> is in holds.</summary>
    public T At(int health) => _bands[IndexAt(health)].Holds;
}
