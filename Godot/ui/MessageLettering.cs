using Engine.Content;
using Engine.Core;
using Engine.Input;
using Godot;

namespace Engine.Ui;

/// <summary>
/// What a written message (<see cref="WrittenMessage"/>) is drawn with, and how it is laid out: its title in the title's
/// font, centred on the box's first line; under it, after a line left empty, each paragraph broken into lines between
/// its words, as many as the box's width holds, each centred, a line left empty between paragraphs; a picture or
/// something the game drew among the words lying on the line's foot, and the line as tall as the tallest of them. The box is as wide as the style says and
/// as tall as its words, its edge all round them; its ground is a cell of the box's picture, repeated. Words may name
/// in braces what is drawn in their place (<see cref="Parts"/>), an input among them, which is drawn as the button the
/// player has it on (<see cref="ButtonsOf"/>, <see cref="GlyphOfInput"/>).
/// </summary>
/// <remarks>
/// It is read from the message style's <c>written</c> group: <c>title_font</c> and <c>text_font</c>, the fonts'
/// data files; <c>box</c>, the picture of a cell of the box; <c>width</c>, the box's width, and <c>margin</c>, its edge
/// about the words, in pixels; <c>glyphs</c>, the picture of each control's glyph by the control's name; and
/// <c>icons</c>, the picture of each message's item's icon by the message's name.
/// </remarks>
public sealed class MessageLettering
{
    /// <summary>The picture of each control's glyph, by the control's name.</summary>
    private readonly Dictionary<string, string> _glyphs = [];

    /// <summary>The picture of the icon of each message's item, by the message's name.</summary>
    private readonly Dictionary<string, string> _icons = [];

    /// <summary>A lettering to be filled from its data (<see cref="From"/>).</summary>
    private MessageLettering()
    {
    }

    /// <summary>The title's font's data file.</summary>
    public string TitleFont { get; private init; } = "";

    /// <summary>The words' font's data file.</summary>
    public string TextFont { get; private init; } = "";

    /// <summary>The picture of a cell of the box.</summary>
    public string BoxCell { get; private init; } = "";

    /// <summary>The box's width, in pixels.</summary>
    public int Width { get; private init; }

    /// <summary>The box's edge about its words, in pixels.</summary>
    public int Margin { get; private init; }

    /// <summary>Reads the lettering from its group of the message style.</summary>
    /// <param name="data">The group as the style's data file writes it.</param>
    /// <exception cref="InvalidDataException">The box has no room within its edge for words.</exception>
    public static MessageLettering From(MessageLetteringData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var lettering = new MessageLettering
        {
            TitleFont = data.TitleFont,
            TextFont = data.TextFont,
            BoxCell = data.Box,
            Width = data.Width,
            Margin = data.Margin,
        };
        if (lettering.Margin < 0 || lettering.Width <= 2 * lettering.Margin)
            throw new InvalidDataException("A message box's lettering has a box with no room within its edge for words.");
        foreach ((string control, string picture) in data.Glyphs)
            lettering._glyphs.Add(control, picture);
        foreach ((string message, string picture) in data.Icons)
            lettering._icons.Add(message, picture);
        return lettering;
    }

    /// <summary>The picture of the glyph of <paramref name="control"/>; null for a control the lettering draws none of.</summary>
    /// <param name="control">The control's name.</param>
    public string? GlyphOf(string control) => _glyphs.GetValueOrDefault(control);

    /// <summary>What <paramref name="words"/> name in braces.</summary>
    /// <param name="words">A message's words, of any number of lines.</param>
    public static IEnumerable<string> Named(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return words.Split('{').Skip(1).Select(part => part.Split('}')[0]);
    }

    /// <summary>The parts of a line of <paramref name="message"/>'s words: words, and the name of each thing in braces.</summary>
    /// <param name="message">The message's name, for the error where a brace is not closed.</param>
    /// <param name="line">One line of its words.</param>
    /// <returns>The parts in order, each either words with no name or a name with no words.</returns>
    /// <exception cref="InvalidOperationException">A brace is not closed.</exception>
    public static List<(string Words, string Named)> Parts(string message, string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var parts = new List<(string, string)>();
        for (int at = 0; at < line.Length;)
        {
            int open = line.IndexOf('{', at);
            if (open != at)
                parts.Add((open < 0 ? line[at..] : line[at..open], ""));
            if (open < 0)
                break;
            int close = line.IndexOf('}', open);
            if (close < 0)
                throw new InvalidOperationException($"The words of the message \"{message}\" open a brace they do not close: \"{line}\".");
            parts.Add(("", line[(open + 1)..close]));
            at = close + 1;
        }

        return parts;
    }

    /// <summary>The buttons that give the input named <paramref name="input"/>, of the scheme played with or of the menus'.</summary>
    /// <param name="session">The game, whose schemes and the player's mapping of them are read.</param>
    /// <param name="input">The input's name; one the scheme played with has is that scheme's, any other the menus'.</param>
    public static IReadOnlyList<string> ButtonsOf(GameSession session, string input)
    {
        ArgumentNullException.ThrowIfNull(session);
        ControlSchemes schemes = session.Schemes;
        return schemes.Play.Has(input) ? schemes.Mapping.ButtonsOf(schemes.Play, input) : schemes.Mapping.MenuButtonsOf(schemes.Play, schemes.Menus, input);
    }

    /// <summary>
    /// The glyph a message draws for the input named <paramref name="input"/>. A direction is always its arrow, however
    /// it is given: a pad's way, a stick's, or a key. Played on a controller, it is that of the controller button bound
    /// to it as the controller played on prints it (<see cref="FaceButtons.GlyphOf"/>), Back and the shoulders as the
    /// glyphs named <c>select</c>, <c>l</c> and <c>r</c> whatever the controller, and none where no button the lettering
    /// has a glyph for is bound. Without a controller, and where the input has a face button bound before #4896
    /// (<see cref="Options.IsOldFaceButton"/>) and none since, it is what <paramref name="without"/> answers. Confirming
    /// is not bound to a controller's button: its glyph is of the button the menus confirm on
    /// (<see cref="FaceButtons.MenuButton"/>), whatever an options file from before #4896 binds it to.
    /// </summary>
    /// <param name="session">The game, whose schemes and bindings say which button the input is on.</param>
    /// <param name="input">The input's name, as the words have it in braces.</param>
    /// <param name="without">Asked for the glyph's picture where no controller's button names one; null for none.</param>
    /// <returns>The path of the glyph's picture; null where there is none to draw.</returns>
    public string? GlyphOfInput(GameSession session, string input, Func<string?> without)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(without);
        if (GameAction.Directions.Any(direction => direction.Name == input))
            return GlyphOf(input);
        if (Controllers.Played is not int controller)
            return without();
        FaceLabels labels = ControllerInput.LabelsOf(session.Options, controller);
        IReadOnlyList<string> buttons = FaceButtons.MenuButton(new GameAction(input), labels) is { } menu ? [menu] : ButtonsOf(session, input);
        if (buttons.Any(Options.IsOldFaceButton) && !buttons.Any(button => Options.FacePlaceOf(button) is not null))
            return without();
        return buttons
            .Select(button => ControllerNumberOf(button) is int number
                ? FaceButtons.GlyphOf(labels, number) ?? number switch { 4 => "select", 9 => "l", 10 => "r", _ => null }
                : null)
            .Select(name => name is null ? null : GlyphOf(name))
            .FirstOrDefault(glyph => glyph is not null);
    }

    /// <summary>
    /// The controller button <paramref name="button"/> binds, where it lies: a face button's place, or any other
    /// button's number; none for a key, an axis or a face button bound before #4896.
    /// </summary>
    /// <param name="button">The button as a binding writes it, its kind before a colon.</param>
    private static int? ControllerNumberOf(string button) =>
        Options.FacePlaceOf(button) ?? (button.StartsWith("pad:", StringComparison.Ordinal) && !Options.IsOldFaceButton(button)
            && int.TryParse(button["pad:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : null);

    /// <summary>The picture of the icon of the item <paramref name="message"/> announces.</summary>
    /// <param name="message">The message's name.</param>
    /// <exception cref="InvalidOperationException">The lettering has no icon for the message.</exception>
    public string IconOf(string message) =>
        _icons.TryGetValue(message, out string? icon) ? icon : throw new InvalidOperationException($"The lettering has no icon for the message \"{message}\".");

    /// <summary>
    /// Lays <paramref name="message"/> out in its box: the box, its size its own, with the words and pictures in it.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="content">Where the fonts and the pictures are loaded from.</param>
    /// <exception cref="InvalidOperationException">A word, or a picture with the words joined to it, is wider than the box's line.</exception>
    public Control Lay(WrittenMessage message, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(content);
        LetterFont title = LetterFont.Read(content, TitleFont), text = LetterFont.Read(content, TextFont);
        int line = Width - 2 * Margin;
        var placed = new List<(Control Node, Vector2I At)>();
        int y = Margin;

        var titleText = new PixelText { Font = title, Text = message.Title };
        placed.Add((titleText, new Vector2I((Width - message.Title.Length * title.Cell.X) / 2, y)));
        y += title.Cell.Y;
        foreach (IReadOnlyList<WrittenPiece> paragraph in message.Lines)
        {
            // A line left empty before each paragraph.
            y += text.Cell.Y;
            foreach (List<Word> row in Rows(Words(paragraph, text, content), line, text.Cell.X))
            {
                int width = row.Sum(word => word.Width) + (row.Count - 1) * text.Cell.X;
                int height = row.SelectMany(word => word.Pieces).Max(piece => piece.Height);
                int x = Margin + (line - width) / 2;
                foreach (Word word in row)
                {
                    foreach (Piece piece in word.Pieces)
                    {
                        placed.Add((piece.Node, new Vector2I(x, y + height - piece.Height)));
                        x += piece.Width;
                    }

                    x += text.Cell.X;
                }

                y += height;
            }
        }

        y += Margin;
        var box = new Control { Name = "WrittenMessage", Size = new Vector2(Width, y), MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        box.AddChild(new TextureRect
        {
            Name = "Box", Texture = content.LoadTexture(BoxCell), StretchMode = TextureRect.StretchModeEnum.Tile, Size = box.Size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        foreach ((Control node, Vector2I at) in placed)
        {
            node.Position = at;
            box.AddChild(node);
        }

        return box;
    }

    /// <summary>A piece of a line as it is drawn: its node, its width and its height.</summary>
    /// <param name="Node">What draws it, not placed yet.</param>
    /// <param name="Width">How wide it is, in pixels.</param>
    /// <param name="Height">How high it is, in pixels.</param>
    private sealed record Piece(Control Node, int Width, int Height);

    /// <summary>A word: pieces with no space between them (words and the pictures joined to them), and its width.</summary>
    /// <param name="Pieces">The pieces, from its left.</param>
    private sealed record Word(List<Piece> Pieces)
    {
        /// <summary>How wide it is, in pixels: its pieces' widths together.</summary>
        public int Width => Pieces.Sum(piece => piece.Width);
    }

    /// <summary>The words of <paramref name="paragraph"/>, broken at its spaces; a picture, or something the game drew, is joined to the words beside it with none between.</summary>
    /// <param name="paragraph">The paragraph's words, pictures and what the game drew, in order.</param>
    /// <param name="font">The font the words are drawn in.</param>
    /// <param name="content">The library the pictures are loaded from.</param>
    private static List<Word> Words(IReadOnlyList<WrittenPiece> paragraph, LetterFont font, ContentLibrary content)
    {
        var words = new List<Word>();
        Word? current = null;
        void Add(Piece piece)
        {
            current ??= new Word([]);
            current.Pieces.Add(piece);
        }

        void End()
        {
            if (current is { Pieces.Count: > 0 })
                words.Add(current);
            current = null;
        }

        foreach (WrittenPiece piece in paragraph)
        {
            if (piece.Drawn is { } drawn)
            {
                Add(new Piece(drawn, piece.Size.X, piece.Size.Y));
                continue;
            }

            if (piece.Picture.Length > 0)
            {
                Texture2D picture = content.LoadTexture(piece.Picture);
                Add(new Piece(new TextureRect { Texture = picture, MouseFilter = Control.MouseFilterEnum.Ignore }, picture.GetWidth(), picture.GetHeight()));
                continue;
            }

            string[] parts = piece.Words.Split(' ');
            for (int index = 0; index < parts.Length; index++)
            {
                if (index > 0)
                    End();
                if (parts[index].Length > 0)
                    Add(new Piece(new PixelText { Font = font, Text = parts[index] }, parts[index].Length * font.Cell.X, font.Cell.Y));
            }
        }

        End();
        return words;
    }

    /// <summary>The words laid in rows as wide as <paramref name="line"/>, a space of <paramref name="space"/> between each two of a row.</summary>
    /// <param name="words">The words, in order; one wider than a row is an error.</param>
    /// <param name="line">How wide a row may be, in pixels.</param>
    /// <param name="space">How wide a space is, in pixels.</param>
    private static List<List<Word>> Rows(List<Word> words, int line, int space)
    {
        var rows = new List<List<Word>>();
        var row = new List<Word>();
        int width = 0;
        foreach (Word word in words)
        {
            if (word.Width > line)
                throw new InvalidOperationException($"A word of a written message is {word.Width} pixels wide, wider than its box's line of {line}.");
            if (row.Count > 0 && width + space + word.Width > line)
            {
                rows.Add(row);
                (row, width) = ([], 0);
            }

            width += (row.Count > 0 ? space : 0) + word.Width;
            row.Add(word);
        }

        if (row.Count > 0)
            rows.Add(row);
        return rows;
    }
}
