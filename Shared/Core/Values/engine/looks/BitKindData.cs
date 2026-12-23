namespace Engine.Values;

/// <summary>
/// A kind of bit a look throws (#5311), <c>looks/&lt;look&gt;/bits/&lt;kind&gt;.json</c>: sparks, dust, drops, embers. Each bit is
/// a small square of whole pixels, a round puff once it has swelled past two across, or a streak along its way, that cools
/// through its colours as it lives, falls, slows, and meets the room's terrain as the engine works it out.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class BitKindData
{
    /// <summary>
    /// The colours it cools through as it lives, from its first to its last, each red, green, blue and how much of it is
    /// drawn, from 0 to 1; a throw may give colours of its own in their place.
    /// </summary>
    public List<List<double>> Palette { get; set; } = [];

    /// <summary>How many updates it lives, where its throw gives no life of its own: it is gone at the end of them.</summary>
    public int Cooling { get; set; }

    /// <summary>
    /// How many updates it holds each of its colours, stepping from one to the next and going out over its last 8 updates
    /// in quarter steps; where it is left out, it blends from one colour to the next over its whole life.
    /// </summary>
    public int? Step { get; set; }

    /// <summary>How big it is as it is thrown, in whole pixels, where its throw gives no size of its own.</summary>
    public double Size { get; set; }

    /// <summary>Where it is drawn: one of [the depths a look draws at](names.md#look-depths).</summary>
    public string Depth { get; set; } = "";

    /// <summary>How much faster it falls each update, in pixels an update; none for a bit that does not fall.</summary>
    public double? Gravity { get; set; }

    /// <summary>The share of its speed it keeps each update, from 0 to 1; all of it where it is left out.</summary>
    public double? Drag { get; set; }

    /// <summary>Whether the room's light falls on it, darkening it as the room is dark; where false it is drawn as it is, as a thing that gives its own light.</summary>
    public bool? Lit { get; set; }

    /// <summary>
    /// The kinds of light that fall on one that is lit, each one of [the kinds there are](names.md#look-light-kinds): the room's
    /// own alone where it is left out, and none for an empty list.
    /// </summary>
    public List<string>? LitBy { get; set; }

    /// <summary>
    /// What it does where it strikes the room's terrain: <c>rest</c>, falling onto it, lies there until its life is out, and
    /// striking it any other way is gone; <c>gone</c> is gone; <c>pass</c>, or left out, passes through it.
    /// </summary>
    public string? Strike { get; set; }

    /// <summary>
    /// A line it is gone below once it falls back past it: <c>liquid</c>, the surface of the room's liquid, as lava heaved up
    /// falls back into it; <c>thrown</c>, the line it was thrown from, as sand thrown up off quicksand. None where it is left out.
    /// </summary>
    public string? Below { get; set; }

    /// <summary>How many whole pixels bigger it grows each update; it keeps its size where it is left out.</summary>
    public double? Swell { get; set; }

    /// <summary>How long a streak it is drawn as, behind it along its way, as a share of its speed; a square where it is left out.</summary>
    public double? Streak { get; set; }

    /// <summary>
    /// How many pixels of tail it draws behind it, back along its way, one whole pixel each, each a step of its colours cooler
    /// than the one before (<see cref="Step"/>, which a kind with a tail gives); none where it is left out, or while it is
    /// all but still.
    /// </summary>
    public int? Tail { get; set; }
}
