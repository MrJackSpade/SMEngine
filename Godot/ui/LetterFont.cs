using Engine.Content;
using Godot;

namespace Engine.Ui;

/// <summary>
/// A lettering (#5395): the letters of a font file at the size a pixel of theirs is a pixel of the game's, in the colours
/// the lettering shows them in. The font file holds the letters, how wide each is and how each pair is spaced; the
/// lettering's data file names it and says the rest.
/// </summary>
/// <remarks>
/// <code>
/// { "font": "lettering/cut_4.ttf", "size": 8, "colours": ["ffffff"], "cell": { "width": 8, "height": 8 } }
/// </code>
/// <para>
/// One font file is one set of letter shapes, whatever colours they are shown in, so several letterings may name the same
/// file. The first colour is the letters' own. A second is their shadow's or outline's, which the font draws in a
/// letter's place under its feature <c>ss01</c>, and a third is drawn under <c>ss02</c>; a line of words is drawn once for
/// each colour, the letters' own last (<see cref="Layers"/>). A font file with no such feature draws its letters again
/// under themselves, which shows nothing.
/// </para>
/// <para>
/// "cell" is the grid the lettering's words are laid on: a letter the font lacks is a cell wide, and a line set in the
/// middle lies on whole cells unless the lettering is "proportional". "line_height" is how far apart its lines lie, a
/// cell's height when not given.
/// </para>
/// </remarks>
public sealed class LetterFont
{
    /// <summary>The features of a font file that draw, in place of a letter, its shadow or outline and its drawing in a third colour.</summary>
    private static readonly string[] ColourFeatures = ["ss01", "ss02"];

    /// <summary>How far each character asked about so far takes the next (<see cref="Advance"/>).</summary>
    private readonly Dictionary<char, int> _advances = [];

    /// <summary>How much further apart than their widths each pair asked about so far stands (<see cref="Kerned"/>).</summary>
    private readonly Dictionary<(char Before, char After), int> _kerned = [];

    /// <summary>The ink of each character asked for so far (<see cref="InkOf"/>).</summary>
    private readonly Dictionary<char, Rect2I?> _inks = [];

    /// <summary>Whether each letter is as wide as it is drawn, not a cell wide.</summary>
    private readonly bool _proportional;

    /// <summary>A lettering of <paramref name="face"/>'s letters.</summary>
    /// <param name="file">The data file it was read from, by its path.</param>
    /// <param name="face">The font file.</param>
    /// <param name="size">The size the font is drawn at.</param>
    /// <param name="layers">How text nodes draw in it, the lowest first.</param>
    /// <param name="cell">The width and height of a cell, in pixels.</param>
    /// <param name="lineHeight">How far below one line the next begins, in pixels.</param>
    /// <param name="proportional">Whether each letter is as wide as it is drawn.</param>
    private LetterFont(string file, FontFile face, int size, IReadOnlyList<LabelSettings> layers, Vector2I cell, int lineHeight, bool proportional)
    {
        File = file;
        Face = face;
        Size = size;
        Layers = layers;
        Cell = cell;
        LineHeight = lineHeight;
        _proportional = proportional;
    }

    /// <summary>Its data file, a path within the assets tree.</summary>
    public string File { get; }

    /// <summary>The font file its letters are drawn from, which any colour may be given to.</summary>
    public FontFile Face { get; }

    /// <summary>The size the font is drawn at, at which a pixel of its letters is a pixel of the game's.</summary>
    public int Size { get; }

    /// <summary>
    /// How text nodes draw in it, one over another from the first: the font's drawing of each of its colours, the shadow
    /// or outline first and the letters' own last, each in its colour.
    /// </summary>
    public IReadOnlyList<LabelSettings> Layers { get; }

    /// <summary>The width and height of one cell of the grid its words are laid on, in pixels.</summary>
    public Vector2I Cell { get; }

    /// <summary>How far below one line the next begins, in pixels.</summary>
    public int LineHeight { get; }

    /// <summary>Whether every letter is a cell wide, so that words lie on the grid of its cells.</summary>
    public bool IsMonospaced => !_proportional;

    /// <summary>Where its capitals stand in their cells, as its H does: how far down they begin, and how tall they are; none for a lettering with no H.</summary>
    public (int Top, int Height)? Capitals => InkOf('H') is { } ink ? (ink.Position.Y, ink.Size.Y) : null;

    /// <summary>Reads the lettering in the data file at <paramref name="file"/>, a path within the assets tree.</summary>
    /// <param name="content">The library the file and its font are read from.</param>
    /// <param name="file">The data file's path.</param>
    /// <exception cref="ContentException">The file is missing something, gives a size that is not positive, or more colours than a font draws; or there is no such font file.</exception>
    public static LetterFont Read(ContentLibrary content, string file)
    {
        ArgumentNullException.ThrowIfNull(content);
        LetterFontData data = content.Data<LetterFontData>(file);
        var cell = new Vector2I(data.Cell.Width, data.Cell.Height);
        if (cell.X <= 0 || cell.Y <= 0)
            throw new ContentException(file, "gives a cell that is not a positive number of pixels each way.");
        if (data.Size <= 0)
            throw new ContentException(file, "gives a size that is not a positive number of pixels.");
        if (data.Colours.Count == 0 || data.Colours.Count > ColourFeatures.Length + 1)
            throw new ContentException(file, $"gives {data.Colours.Count} colours; a lettering is shown in one to {ColourFeatures.Length + 1}.");
        int lineHeight = data.LineHeight ?? cell.Y;
        if (lineHeight <= 0)
            throw new ContentException(file, "gives a line height that is not a positive number of pixels.");
        FontFile face = content.LoadFont(data.Font, data.Smooth == true ? FontDrawing.Smooth : FontDrawing.Hard);
        var layers = new List<LabelSettings>();
        for (int colour = data.Colours.Count - 1; colour > 0; colour--)
        {
            var drawn = new FontVariation
            {
                BaseFont = face,
                OpentypeFeatures = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag(ColourFeatures[colour - 1])] = 1 },
            };
            layers.Add(new LabelSettings { Font = drawn, FontSize = data.Size, FontColor = Color.FromHtml(data.Colours[colour]) });
        }

        Font own = data.Weight is { } weight
            ? new FontVariation { BaseFont = face, VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = weight } }
            : face;
        layers.Add(new LabelSettings { Font = own, FontSize = data.Size, FontColor = Color.FromHtml(data.Colours[0]) });
        return new LetterFont(file, face, data.Size, layers, cell, lineHeight, data.Proportional ?? false);
    }

    /// <summary>Whether it can show <paramref name="character"/>: its font has it, it is a space, or the letters it lacks are the device's (<see cref="FontDrawing.Smooth"/>).</summary>
    /// <param name="character">The character, a capital and its small letter being two.</param>
    public bool Has(char character) => character == ' ' || Face.AllowSystemFallback || Face.HasChar(character);

    /// <summary>How far along a line <paramref name="character"/> takes the next one: its width in the font, or a cell's.</summary>
    /// <param name="character">The character; one the font has not takes a cell's width.</param>
    public int Advance(char character)
    {
        if (_advances.TryGetValue(character, out int known))
            return known;
        int advance = Cell.X;
        if (Face.HasChar(character))
        {
            TextServer server = TextServerManager.GetPrimaryInterface();
            Rid font = Face.GetRids()[0];
            advance = Mathf.RoundToInt(server.FontGetGlyphAdvance(font, Size, server.FontGetGlyphIndex(font, Size, character, 0)).X);
        }

        _advances[character] = advance;
        return advance;
    }

    /// <summary>How much further from <paramref name="before"/> than its advance <paramref name="character"/> stands, after it in a line.</summary>
    /// <param name="before">The character before it in the line.</param>
    /// <param name="character">The one after it, which is moved.</param>
    /// <returns>The distance in pixels; less than nothing for nearer, 0 for a pair the font does not kern.</returns>
    public int Kerned(char before, char character)
    {
        if (_kerned.TryGetValue((before, character), out int known))
            return known;
        int kerned = 0;
        if (Face.HasChar(before) && Face.HasChar(character))
        {
            float together = Face.GetStringSize(new string([before, character]), HorizontalAlignment.Left, -1, Size).X;
            kerned = Mathf.RoundToInt(together) - Advance(before) - Advance(character);
        }

        _kerned[(before, character)] = kerned;
        return kerned;
    }

    /// <summary>How wide <paramref name="line"/> is, in pixels.</summary>
    /// <param name="line">One line of words, with no line feed.</param>
    public int WidthOf(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        // Smooth letters stand where the font has them, not each at a whole pixel.
        if (Face.AllowSystemFallback)
            return Mathf.CeilToInt(Layers[^1].Font.GetStringSize(line, HorizontalAlignment.Left, -1, Size).X);
        int width = 0;
        for (int index = 0; index < line.Length; index++)
        {
            width += Advance(line[index]);
            if (index > 0)
                width += Kerned(line[index - 1], line[index]);
        }

        return width;
    }

    /// <summary>
    /// <paramref name="words"/> with each line wider than <paramref name="width"/> gone on with under itself, a line feed
    /// put in place of the last space that fits: no character is added or moved. A word wider than that stands as it is.
    /// </summary>
    /// <param name="words">The words, their lines parted by line feeds.</param>
    /// <param name="width">The widest a line may be, in pixels.</param>
    public string Wrapped(string words, int width)
    {
        ArgumentNullException.ThrowIfNull(words);
        char[] wrapped = words.ToCharArray();
        int line = 0, space = -1;
        for (int index = 0; index <= wrapped.Length; index++)
        {
            bool ends = index == wrapped.Length || wrapped[index] == '\n';
            if (!ends && wrapped[index] != ' ')
                continue;
            if (space >= 0 && WidthOf(new string(wrapped, line, index - line)) > width)
            {
                wrapped[space] = '\n';
                line = space + 1;
            }

            space = ends ? -1 : index;
            if (ends)
                line = index + 1;
        }

        return new string(wrapped);
    }

    /// <summary>
    /// The part of <paramref name="character"/>'s cell its drawing fills, every colour of it together, from the cell's
    /// corner, as the font file draws it.
    /// </summary>
    /// <param name="character">The character, a capital and its small letter being two.</param>
    /// <returns>The rectangle in pixels; null for a space, a character it has not, or one that draws nothing.</returns>
    public Rect2I? InkOf(char character)
    {
        if (_inks.TryGetValue(character, out Rect2I? known))
            return known;
        Rect2I? ink = character != ' ' && Face.HasChar(character) ? FontInk(character) : null;
        _inks[character] = ink;
        return ink;
    }

    /// <summary>The ink of <paramref name="character"/> as the font file draws it, in each of its colours.</summary>
    private Rect2I? FontInk(char character)
    {
        TextServer server = TextServerManager.GetPrimaryInterface();
        Rid font = Face.GetRids()[0];
        var size = new Vector2I(Size, 0);
        int ascent = (int)server.FontGetAscent(font, Size);
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (LabelSettings layer in Layers)
        {
            Rid shaped = server.CreateShapedText();
            server.ShapedTextAddString(shaped, character.ToString(), layer.Font.GetRids(), layer.FontSize, layer.Font.GetOpentypeFeatures());
            Godot.Collections.Dictionary[] glyphs = [.. server.ShapedTextGetGlyphs(shaped)];
            server.FreeRid(shaped);
            foreach (long glyph in glyphs.Select(each => (long)each["index"]))
            {
                server.FontRenderGlyph(font, size, glyph);
                long texture = server.FontGetGlyphTextureIdx(font, size, glyph);
                var place = (Rect2I)server.FontGetGlyphUVRect(font, size, glyph);
                if (texture < 0 || place.Size.X <= 0 || place.Size.Y <= 0)
                    continue;
                Image drawn = server.FontGetTextureImage(font, size, texture);
                var offset = (Vector2I)server.FontGetGlyphOffset(font, size, glyph);
                for (int y = 0; y < place.Size.Y; y++)
                {
                    for (int x = 0; x < place.Size.X; x++)
                    {
                        if (drawn.GetPixel(place.Position.X + x, place.Position.Y + y).A == 0)
                            continue;
                        (int across, int down) = (offset.X + x, ascent + offset.Y + y);
                        (left, top, right, bottom) = (Math.Min(left, across), Math.Min(top, down), Math.Max(right, across + 1), Math.Max(bottom, down + 1));
                    }
                }
            }
        }

        return right == int.MinValue ? null : new Rect2I(left, top, right - left, bottom - top);
    }
}
