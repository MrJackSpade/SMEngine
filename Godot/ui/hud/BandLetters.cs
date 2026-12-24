using Engine.Content;
using Engine.Core;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The letters of a size of words on the visor's band, and how they are laid: a lettering, and another with the marks it has
/// not; how wide a space is; and how far one line lies from the next. Their ink lies in their cells where the lettering's
/// capitals stand (<see cref="LetterFont.Capitals"/>).
/// </summary>
/// <param name="Font">The lettering.</param>
/// <param name="Marks">The lettering of the marks it has not; none where it lacks none.</param>
/// <param name="Space">How wide a space is.</param>
/// <param name="LineGap">How far apart a line's letters are from the next line's.</param>
public sealed record BandLetters(LetterFont Font, LetterFont? Marks, int Space, int LineGap)
{
    /// <summary>Where the lettering's capitals stand in their cells.</summary>
    private (int Top, int Height) Capitals => Font.Capitals ?? throw new InvalidOperationException("A lettering of the visor's band does not say where its capitals stand.");

    /// <summary>How far down a cell its letters begin, an accent over them aside.</summary>
    public int InkTop => Capitals.Top;

    /// <summary>How tall its letters are.</summary>
    public int InkHeight => Capitals.Height;

    /// <summary>The lettering a character is drawn in: the marks' for one the lettering has not, where there are marks.</summary>
    /// <param name="character">A letter or a mark of a word, looked for in the lettering first.</param>
    internal LetterFont FontOf(char character) => Marks is { } marks && !Font.Has(character) ? marks : Font;

    /// <summary>How wide <paramref name="word"/> is.</summary>
    /// <param name="word">Letters laid with no break, each as wide as its own lettering has it.</param>
    public int WidthOf(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.Sum(character => FontOf(character).Advance(character));
    }

    /// <summary>
    /// Lays <paramref name="paragraphs"/> on <paramref name="on"/> from <paramref name="at"/>, the top left of the first line's
    /// letters, each broken between its words where <paramref name="width"/> needs, <paramref name="paragraphGap"/> further
    /// between two of them, the words in <paramref name="colour"/>. What is drawn among the words is centred on its line's
    /// letters, and makes the line as tall as it is. Gives each line's place, and adds to <paramref name="pieces"/>, where it is given,
    /// what it laid on each.
    /// </summary>
    /// <param name="on">What the words and what is drawn among them are made children of.</param>
    /// <param name="paragraphs">What is laid, from the top down, each paragraph its pieces in order.</param>
    /// <param name="at">Where on it the first line's letters begin, in its pixels.</param>
    /// <param name="width">The widest a line may be, in pixels.</param>
    /// <param name="paragraphGap">How much further apart than two lines two paragraphs are, in pixels.</param>
    /// <param name="colour">What the words' ink is drawn in; what is drawn among them keeps its own colours.</param>
    /// <param name="pieces">Given a list for each line laid, of what was laid on it; null where nobody asks.</param>
    /// <exception cref="InvalidOperationException">A word is wider than a line.</exception>
    internal List<Rect2I> Lay(Control on, IReadOnlyList<IReadOnlyList<BandPiece>> paragraphs, Vector2I at, int width, int paragraphGap, Color colour, List<List<LaidPiece>>? pieces = null)
    {
        ArgumentNullException.ThrowIfNull(on);
        ArgumentNullException.ThrowIfNull(paragraphs);
        var lines = new List<Rect2I>();
        int y = at.Y;
        foreach (IReadOnlyList<BandPiece> paragraph in paragraphs)
        {
            foreach (List<List<BandPiece>> line in Lines(Words(paragraph), width))
            {
                int tall = Math.Max(InkHeight, line.SelectMany(word => word).Max(piece => piece.Size.Y));
                int x = at.X;
                pieces?.Add([]);
                foreach (List<BandPiece> word in line)
                {
                    for (int index = 0; index < word.Count; index++)
                    {
                        BandPiece piece = word[index];
                        x += index > 0 ? GapBetween(word[index - 1], piece) : 0;
                        Control node = piece.Drawn ?? new BandWord(this, piece.Words, colour);
                        node.Position = new Vector2(x, piece.Drawn is null ? y + (tall - InkHeight) / 2 - InkTop : y + (tall - piece.Size.Y) / 2);
                        on.AddChild(node);
                        pieces?[^1].Add(new LaidPiece(piece, node));
                        x += WidthOf(piece);
                    }

                    x += Space;
                }

                lines.Add(new Rect2I(at.X, y, x - Space - at.X, tall));
                y += tall + LineGap;
            }

            y += paragraphGap;
        }

        return lines;
    }

    /// <summary>How wide a piece of a paragraph is: its letters', or that of what is drawn.</summary>
    /// <param name="piece">Something drawn, or words already parted, so that no space is among them.</param>
    private int WidthOf(BandPiece piece) => piece.Drawn is null ? WidthOf(piece.Words) : piece.Size.X;

    /// <summary>How wide <paramref name="word"/>'s pieces are together, with the gaps between them.</summary>
    private int WidthOf(List<BandPiece> word) => word.Sum(WidthOf) + word.Skip(1).Select((piece, at) => GapBetween(word[at], piece)).Sum();

    /// <summary>
    /// The gap between two pieces of a word: a pixel where something drawn meets words, so a key's edge and a letter's ink at
    /// the edge of its cell (a full stop after a key) do not touch; none between words, or between two things drawn.
    /// </summary>
    internal static int GapBetween(BandPiece before, BandPiece after) => (before.Drawn is null) != (after.Drawn is null) ? 1 : 0;

    /// <summary>
    /// The row under the lowest its letters' ink can reach on <paramref name="line"/>, a line <see cref="Lay"/> gave: the foot
    /// of their cells, which a comma's tail reaches below the letters; or the line's own foot, where that is lower.
    /// </summary>
    /// <param name="line">Where the line lies, in the pixels of what it was laid on, as the row given back is.</param>
    public int InkFoot(Rect2I line) =>
        Math.Max(line.End.Y, line.Position.Y + (line.Size.Y - InkHeight) / 2 - InkTop + Math.Max(Font.Cell.Y, Marks?.Cell.Y ?? 0));

    /// <summary><paramref name="paragraph"/>'s words, broken at its spaces, each its pieces: what is drawn is joined to the words beside it with none between.</summary>
    /// <param name="paragraph">Its pieces in order, any of which may hold several words or end within one.</param>
    private static List<List<BandPiece>> Words(IReadOnlyList<BandPiece> paragraph)
    {
        var words = new List<List<BandPiece>>();
        bool open = false;
        void Add(BandPiece piece)
        {
            if (!open)
                words.Add([]);
            words[^1].Add(piece);
            open = true;
        }

        foreach (BandPiece piece in paragraph)
        {
            if (piece.Drawn is not null)
            {
                Add(piece);
                continue;
            }

            string[] parts = piece.Words.Split(' ');
            for (int part = 0; part < parts.Length; part++)
            {
                open &= part == 0;
                if (parts[part].Length > 0)
                    Add(new BandPiece(parts[part]));
            }
        }

        return words;
    }

    /// <summary>Words parted into lines, as many to each as it holds with a space between them.</summary>
    /// <param name="words">A paragraph's words in order, each its pieces, which are never parted.</param>
    /// <param name="width">The widest a line may be, in pixels; a word wider than it is an error.</param>
    private List<List<List<BandPiece>>> Lines(List<List<BandPiece>> words, int width)
    {
        var lines = new List<List<List<BandPiece>>>();
        int x = 0;
        foreach (List<BandPiece> word in words)
        {
            int wide = WidthOf(word);
            if (wide > width)
                throw new InvalidOperationException($"A word of a message on the visor is {wide} pixels wide, wider than its line of {width}.");
            if (lines.Count == 0 || x + Space + wide > width)
            {
                lines.Add([]);
                x = -Space;
            }

            lines[^1].Add(word);
            x += Space + wide;
        }

        return lines;
    }

    /// <summary>Where the ink of each letter of <paramref name="word"/> lies, from its first letter's cell's corner, accents and all.</summary>
    /// <param name="word">The letters measured, in order; one with no ink, as one the lettering has not, gives no place.</param>
    internal IEnumerable<Rect2I> Inked(string word)
    {
        int x = 0;
        foreach (char character in word)
        {
            LetterFont font = FontOf(character);
            if (font.InkOf(character) is { } used)
                yield return new Rect2I(used.Position + new Vector2I(x, 0), used.Size);

            x += font.Advance(character);
        }
    }
}

/// <summary>A piece of a paragraph laid on the visor's band, and what draws it there, whose place is from the corner of the words.</summary>
internal readonly record struct LaidPiece(BandPiece Piece, Control Node);

/// <summary>A word on the visor's band, every letter's ink in one colour, whatever colours its lettering has.</summary>
public sealed partial class BandWord : Control
{
    /// <summary>The shader that draws every pixel of the letters in one colour, as clear as the lettering has it.</summary>
    private const string InkCode = """
        shader_type canvas_item;
        uniform vec4 ink : source_color;
        void fragment() { COLOR = vec4(ink.rgb, texture(TEXTURE, UV).a); }
        """;

    /// <summary>The letterings it is drawn from, which also say where its ink lies.</summary>
    private readonly BandLetters _letters;

    /// <summary>The letters it draws, with no space among them.</summary>
    private readonly string _word;

    /// <summary>Its own material of the ink shader, which holds the colour of its ink.</summary>
    private readonly ShaderMaterial _look = new() { Shader = KeptShaders.Of(InkCode) };

    /// <summary><paramref name="word"/> in <paramref name="letters"/>.</summary>
    /// <param name="letters">The letterings it is drawn from, which give it its size.</param>
    /// <param name="word">What it says, drawn on one line.</param>
    /// <param name="colour">What its ink begins as; <see cref="Ink"/> changes it after.</param>
    public BandWord(BandLetters letters, string word, Color colour)
    {
        ArgumentNullException.ThrowIfNull(letters);
        (_letters, _word, Material, MouseFilter) = (letters, word, _look, MouseFilterEnum.Ignore);
        Size = new Vector2(letters.WidthOf(word), letters.Font.Cell.Y);
        Ink = colour;

        // A text node for each letter, in its own lettering and as far along as the letters before it take it; each is
        // drawn with the word's material, which gives its ink the word's colour.
        int x = 0;
        foreach (char character in word)
        {
            LetterFont font = letters.FontOf(character);
            if (character != ' ' && font.Has(character))
            {
                var letter = new PixelText { Name = $"Letter{GetChildCount()}", Font = font, Text = character.ToString(), Position = new Vector2(x, 0), UseParentMaterial = true };
                foreach (CanvasItem drawn in letter.GetChildren().OfType<CanvasItem>())
                    drawn.UseParentMaterial = true;
                AddChild(letter);
            }

            x += font.Advance(character);
        }
    }

    /// <summary>The colour of its ink.</summary>
    public Color Ink
    {
        get => _look.GetShaderParameter("ink").AsColor();
        set => _look.SetShaderParameter("ink", value);
    }

    /// <summary>Where the ink of each of its letters lies, from its corner.</summary>
    internal IEnumerable<Rect2I> Inked => _letters.Inked(_word);
}
