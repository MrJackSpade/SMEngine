namespace Engine.Values;

/// <summary>A lettering: the letters of a font file, at a size and in the colours they are shown in (#5395).</summary>
[Engine.Json.JsonSerializable]
public sealed partial class LetterFontData
{
    /// <summary>
    /// The font file its letters are drawn from, a TrueType or OpenType file by its path: one file holds one set of letter
    /// shapes, whatever colours they are shown in.
    /// </summary>
    public string Font { get; set; } = "";

    /// <summary>The size the font is drawn at, at which a pixel of its letters is a pixel of the game's.</summary>
    public int Size { get; set; }

    /// <summary>
    /// The colours its letters are shown in, as "rrggbb": the first is the letters' own; the second is their shadow's or
    /// outline's, which the font draws under its feature "ss01"; a third is drawn under "ss02".
    /// </summary>
    public List<string> Colours { get; set; } = [];

    /// <summary>The size of a cell of the grid its words are laid on: a letter the font lacks is as wide as one.</summary>
    public CellSizeData Cell { get; set; } = new();

    /// <summary>How far apart its lines lie; the height of a cell when not given.</summary>
    public int? LineHeight { get; set; }

    /// <summary>Whether each letter is as wide as it is drawn, so that its words do not lie on the grid of cells; they do when not given.</summary>
    public bool? Proportional { get; set; }

    /// <summary>
    /// Whether its letters are drawn smooth, at the display's own resolution, and any letter the font lacks from the
    /// device's own fonts; they are drawn in whole pixels, and only the font's, when not given.
    /// </summary>
    public bool? Smooth { get; set; }

    /// <summary>How heavy its strokes are, of a font whose file holds a range of weights: 400 is regular and 700 bold. The font's own when not given.</summary>
    public int? Weight { get; set; }
}
