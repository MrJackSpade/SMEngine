using Engine.Shared;

namespace Engine.Ui;

/// <summary>
/// Named colourings laid in layers on something that is drawn (<see cref="Colourings"/>): each layer shows one
/// colouring, or several laid one over another, or none, and where two change one colour the upper is the one seen.
/// Its owner says what each layer shows, as often as it likes; what draws is asked anew only when that has changed.
/// </summary>
public sealed class ColourLayers
{
    /// <summary>Every colouring there is to show.</summary>
    private readonly Colourings _colourings;

    /// <summary>The name its colours are asked under on what shows them.</summary>
    private readonly string _source;

    /// <summary>The layers from the lowest to the highest, each with what it shows in the order laid, by what each is laid as.</summary>
    private readonly (string Layer, List<(string As, string Colouring)> Laid)[] _layers;

    /// <summary>What each lasting thing was last shown: which change, and the places it showed pictures from.</summary>
    private readonly Dictionary<IRecoloured, (int Change, string Places)> _shownOn = [];

    /// <summary>How many times what is shown has changed.</summary>
    private int _change;

    /// <summary>The change last shown on the things that come and go (<see cref="ShowOnThose"/>); none before the first.</summary>
    private int _shownOnThose = -1;

    /// <summary>Layers of <paramref name="colourings"/>, asked for under <paramref name="source"/> on what shows them.</summary>
    /// <param name="colourings">Every colouring there is to show.</param>
    /// <param name="source">The name, which no other change of the same things' colours may have.</param>
    /// <param name="layers">The layers' names, from the lowest to the highest.</param>
    public ColourLayers(Colourings colourings, string source, params string[] layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentException.ThrowIfNullOrEmpty(source);
        _colourings = colourings ?? throw new ArgumentNullException(nameof(colourings));
        _source = source;
        _layers = [.. layers.Select(layer => (layer, new List<(string, string)>()))];
    }

    /// <summary>The colouring the layer <paramref name="layer"/> shows: the uppermost laid on it; null for none.</summary>
    /// <param name="layer">The layer's name.</param>
    public string? Shown(string layer) => Of(layer) is { Count: > 0 } laid ? laid[^1].Colouring : null;

    /// <summary>Has <paramref name="layer"/> show <paramref name="colouring"/> alone, in place of whatever it showed.</summary>
    /// <param name="layer">The layer's name.</param>
    /// <param name="colouring">The colouring's name; null for none.</param>
    public void Show(string layer, string? colouring)
    {
        List<(string As, string Colouring)> laid = Of(layer);
        string? known = colouring is null ? null : _colourings.Known(colouring);
        if (known is null ? laid.Count == 0 : laid.Count == 1 && laid[0] == ("", known))
            return;
        laid.Clear();
        if (known is not null)
            laid.Add(("", known));
        _change++;
    }

    /// <summary>Lays <paramref name="colouring"/> over what <paramref name="layer"/> shows, in place of whatever was laid there as the same.</summary>
    /// <param name="layer">The layer's name.</param>
    /// <param name="laidAs">What it is laid as: one effect's colourings take each other's place.</param>
    /// <param name="colouring">The colouring's name.</param>
    public void Lay(string layer, string laidAs, string colouring)
    {
        List<(string As, string Colouring)> laid = Of(layer);
        string known = _colourings.Known(colouring);
        if (laid.Count > 0 && laid[^1] == (laidAs, known))
            return;
        laid.RemoveAll(one => one.As == laidAs);
        laid.Add((laidAs, known));
        _change++;
    }

    /// <summary>
    /// Shows the layers on <paramref name="lasting"/>: the colours they change in the pictures of the places it is
    /// showing a picture from. It asks anew only when what is shown or those places have changed.
    /// </summary>
    /// <param name="lasting">Something drawn that lasts as the layers do.</param>
    public void ShowOn(IRecoloured lasting)
    {
        ArgumentNullException.ThrowIfNull(lasting);
        (string Place, ColourSwap[] Swaps)[] shown = ShownOn(lasting);
        string places = string.Join('|', shown.Select(place => place.Place).Distinct());
        if (_shownOn.TryGetValue(lasting, out (int Change, string Places) last) && last == (_change, places))
            return;
        _shownOn[lasting] = (_change, places);
        lasting.Recolour(_source, [.. shown.SelectMany(place => place.Swaps)]);
    }

    /// <summary>
    /// Shows the layers, as they stand, on something that is made and gone again: it is not kept track of, and is shown
    /// them again as they change by whoever knows of it (<see cref="ShowOnThose"/>). One whose pictures they change nothing of is let be.
    /// </summary>
    /// <param name="thing">What is drawn.</param>
    public void ShowOnNew(IRecoloured thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        (string Place, ColourSwap[] Swaps)[] shown = ShownOn(thing);
        if (shown.Length > 0)
            thing.Recolour(_source, [.. shown.SelectMany(place => place.Swaps)]);
    }

    /// <summary>Shows the layers on each of <paramref name="things"/>, which come and go, once what is shown has changed since they were last shown it.</summary>
    /// <param name="things">Every such thing there now is, gone through only where what is shown has changed.</param>
    public void ShowOnThose(IEnumerable<IRecoloured> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        if (_shownOnThose == _change)
            return;
        _shownOnThose = _change;
        foreach (IRecoloured thing in things)
            ShowOnNew(thing);
    }

    /// <summary>Shows the colouring <paramref name="colouring"/> alone on <paramref name="thing"/>, whatever the layers show.</summary>
    /// <param name="colouring">The colouring's name.</param>
    /// <param name="thing">What draws the picture.</param>
    public void ShowAloneOn(string colouring, IRecoloured thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        thing.Recolour(_source, [.. _colourings.Of(colouring).Where(place => thing.ShowsPicturesIn(place.Place)).SelectMany(place => place.Swaps)]);
    }

    /// <summary>What <paramref name="layer"/> shows, in the order laid.</summary>
    /// <param name="layer">The layer's name; one there is not throws.</param>
    private List<(string As, string Colouring)> Of(string layer)
    {
        foreach ((string name, List<(string As, string Colouring)> laid) in _layers)
        {
            if (name == layer)
                return laid;
        }

        throw new ArgumentException($"There is no layer of colours named \"{layer}\".", nameof(layer));
    }

    /// <summary>
    /// The colours the layers change on <paramref name="thing"/>, place by place: the highest layer first and, of one
    /// layer, what was laid last first, so that it is the one shown where two change one colour.
    /// </summary>
    /// <param name="thing">What is drawn, by the places in the assets it shows pictures from.</param>
    private (string Place, ColourSwap[] Swaps)[] ShownOn(IRecoloured thing) =>
    [
        .. _layers.Reverse().SelectMany(layer => ((IEnumerable<(string As, string Colouring)>)layer.Laid).Reverse())
            .SelectMany(laid => _colourings.Of(laid.Colouring)).Where(place => thing.ShowsPicturesIn(place.Place)),
    ];
}
