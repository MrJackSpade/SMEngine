using System.Collections.Concurrent;
using System.Globalization;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// A cue of a timeline's step, read once: its name, and what follows the name between colons, as "move:3:4" is the
/// cue "move" with 3 and 4. Each part is asked for by its place, the name's being 0, and a part that is not there or
/// is not what is asked for is an error that names the cue.
/// </summary>
public sealed class Cue
{
    private static readonly ConcurrentDictionary<string, Cue> Read = new(StringComparer.Ordinal);

    private readonly string[] _parts;
    private readonly int?[] _wholes;

    private Cue(string text)
    {
        Text = text;
        _parts = text.Split(':');
        _wholes = new int?[_parts.Length];
        for (int at = 0; at < _parts.Length; at++)
        {
            if (int.TryParse(_parts[at], NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole))
                _wholes[at] = whole;
        }
    }

    /// <summary>The cue <paramref name="text"/> writes. The same words are read only the first time they are asked for.</summary>
    public static Cue Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Read.GetOrAdd(text, written => new Cue(written));
    }

    /// <summary>The cue as its timeline's step writes it.</summary>
    public string Text { get; }

    /// <summary>Its name: what comes before its first colon.</summary>
    public string Name => _parts[0];

    /// <summary>How many parts it has, its name among them.</summary>
    public int Length => _parts.Length;

    /// <summary>The part at <paramref name="at"/>, as written; its name at 0.</summary>
    public string this[int at] =>
        at >= 0 && at < _parts.Length ? _parts[at] : throw new InvalidOperationException($"The cue \"{Text}\" has no part {at}.");

    /// <summary>The whole number at <paramref name="at"/>.</summary>
    public int Whole(int at) =>
        at >= 0 && at < _parts.Length && _wholes[at] is { } whole
            ? whole
            : throw new InvalidOperationException($"The cue \"{Text}\" has no whole number as its part {at}.");

    /// <summary>The number at <paramref name="at"/>, which may have a part after a point.</summary>
    public double Number(int at) =>
        double.TryParse(this[at], NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? number
            : throw new InvalidOperationException($"The cue \"{Text}\" has no number as its part {at}.");

    /// <summary>The side at <paramref name="at"/>: "left" or "right".</summary>
    public Facing Side(int at) => this[at] switch
    {
        "left" => Facing.Left,
        "right" => Facing.Right,
        _ => throw new InvalidOperationException($"The cue \"{Text}\" has no side as its part {at}."),
    };

    /// <summary>The distance the whole numbers at <paramref name="at"/> and after it give, across then down.</summary>
    public PixelOffset Offset(int at) => PixelOffset.FromWhole(Whole(at), Whole(at + 1));

    /// <summary>The error of <paramref name="owner"/> reaching the cue <paramref name="cue"/>, which it does not know.</summary>
    /// <param name="cue">The cue, as written.</param>
    /// <param name="owner">What reached it, as a sentence begins: "The enemy \"Hopper\"".</param>
    public static InvalidOperationException Unknown(string cue, string owner) =>
        new($"{owner} has a timeline with the cue \"{cue}\", which it does not know.");

    /// <inheritdoc/>
    public override string ToString() => Text;
}
