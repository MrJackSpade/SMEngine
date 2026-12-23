using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Colourings by name: each a change of the colours of the pictures of some places in the assets
/// (<see cref="ColourChange"/>), as a data file lists them. What shows them lays them in layers
/// (<see cref="ColourLayers"/>).
/// </summary>
/// <remarks>
/// <code>
/// { "suit_power_0": { "player/body": { "5a5a00": "734200" } } }
/// </code>
/// </remarks>
public sealed class Colourings
{
    /// <summary>The path of the data file they were read from, which an error in it is reported against.</summary>
    private readonly string _file;

    /// <summary>Every colouring, by name: for the pictures of each place in the assets, the colours it changes.</summary>
    private readonly Dictionary<string, (string Place, ColourSwap[] Swaps)[]> _named = new(StringComparer.Ordinal);

    /// <summary>The colour each colouring gives a light, made once; null for one that changes no colour.</summary>
    private readonly Dictionary<string, Color?> _tints = new(StringComparer.Ordinal);

    /// <summary>The colourings <paramref name="named"/> lists, of the data file at <paramref name="file"/>.</summary>
    /// <param name="named">Each colouring by its name: for the pictures of each place, the colours it changes.</param>
    /// <param name="file">The file's path, for errors.</param>
    public Colourings(IReadOnlyDictionary<string, ColourChangeData> named, string file)
    {
        ArgumentNullException.ThrowIfNull(named);
        _file = file;
        foreach ((string name, ColourChangeData places) in named)
            _named[name] = [.. places.Select(place => (place.Key, ColourChange.SwapsFrom(place.Value)))];
    }

    /// <summary>The name of a colouring there is, or an error naming one there is not.</summary>
    /// <exception cref="ContentException">The file lists no colouring of the name.</exception>
    /// <param name="name">The name looked for, given back where it is found.</param>
    public string Known(string name) => _named.ContainsKey(name)
        ? name
        : throw new ContentException(_file, $"names the colouring \"{name}\", which it does not list");

    /// <summary>The colours the colouring <paramref name="name"/> changes, place by place.</summary>
    /// <exception cref="ContentException">The file lists no colouring of the name.</exception>
    /// <param name="name">The colouring's name.</param>
    public IReadOnlyList<(string Place, ColourSwap[] Swaps)> Of(string name) => _named[Known(name)];

    /// <summary>
    /// The colour a colouring gives, as a light takes it: the mean of the colours it changes others to, at full
    /// brightness; null for a colouring that changes none.
    /// </summary>
    /// <exception cref="ContentException">The file lists no colouring of the name.</exception>
    /// <param name="name">The colouring's name, shown or not.</param>
    public Color? Tint(string name)
    {
        if (_tints.TryGetValue(name, out Color? made))
            return made;
        ColourSwap[] swaps = [.. _named[Known(name)].SelectMany(place => place.Swaps)];
        if (swaps.Length == 0)
            return _tints[name] = null;
        float red = swaps.Average(swap => swap.To.R), green = swaps.Average(swap => swap.To.G), blue = swaps.Average(swap => swap.To.B);
        float top = Math.Max(red, Math.Max(green, blue));
        return _tints[name] = top > 0 ? new Color(red / top, green / top, blue / top) : new Color(0, 0, 0);
    }
}
