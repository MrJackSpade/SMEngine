using Godot;

namespace Engine.Ui;

/// <summary>
/// Words in a <see cref="LetterFont"/>, drawn by text nodes (#4829): a <see cref="Label"/> for each line and colour, in the font's
/// lettering (<see cref="LetterFont.Layers"/>), each character in its own cell, line under line. It can show only the
/// first so many characters, for words that are typed out. It holds no words of its own; it is given them.
/// </summary>
/// <remarks>
/// A line ends at a line feed. Characters are counted as the text has them, line feeds included, so the count of
/// those showing is an index into the text. With no font it can hold words but cannot show them.
/// </remarks>
public partial class PixelText : Control
{
    /// <summary>The text nodes of each line, from the top, one for each layer of the font from the lowest; none while there are no words or no font.</summary>
    private readonly List<Label[]> _lines = [];

    /// <summary>What <see cref="Font"/> gives; null until it is given one.</summary>
    private LetterFont? _font;

    /// <summary>What <see cref="Text"/> gives.</summary>
    private string _text = "";

    /// <summary>What <see cref="VisibleCharacters"/> gives: all, until it is told.</summary>
    private int _visibleCharacters = -1;

    /// <summary>What <see cref="HorizontalAlignment"/> gives.</summary>
    private HorizontalAlignment _alignment = HorizontalAlignment.Left;

    /// <summary>The font the words are drawn in.</summary>
    public LetterFont? Font
    {
        get => _font;
        set
        {
            _font = value;
            Refresh();
        }
    }

    /// <summary>The words.</summary>
    public string Text
    {
        get => _text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _text = value;
            Refresh();
        }
    }

    /// <summary>How many of the text's characters show, from its first; less than nought shows them all.</summary>
    public int VisibleCharacters
    {
        get => _visibleCharacters;
        set
        {
            _visibleCharacters = value;
            ShowCharacters();
        }
    }

    /// <summary>
    /// Where each line lies across the node's width: at its left, its middle or its right. A line in the middle
    /// lies on the grid of the font's cells, a half cell to the left when it cannot lie evenly.
    /// </summary>
    public HorizontalAlignment HorizontalAlignment
    {
        get => _alignment;
        set
        {
            _alignment = value;
            PlaceLines();
        }
    }

    /// <summary>The words take no part in what the pointer does.</summary>
    public PixelText()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <inheritdoc/>
    public override Vector2 _GetMinimumSize()
    {
        if (_font is null || _text.Length == 0)
            return Vector2.Zero;
        string[] lines = _text.Split((char)10);
        return new Vector2(lines.Max(_font.WidthOf), (lines.Length - 1) * _font.LineHeight + _font.Cell.Y);
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            PlaceLines();
    }

    /// <summary>Makes a text node for each line of the words, in the font's lettering.</summary>
    private void Refresh()
    {
        foreach (Label line in _lines.SelectMany(layers => layers))
        {
            // Out of the tree, nothing of the engine holds it: it is freed here and now, not left until the frame ends.
            RemoveChild(line);
            line.Free();
        }

        _lines.Clear();
        UpdateMinimumSize();
        if (_text.Length == 0 || _font is not { } font)
            return;
        foreach (char character in _text)
        {
            if (character != (char)10 && !font.Has(character))
                throw new InvalidOperationException($"\"{Name}\" is to show \"{_text}\", and its font has no \"{character}\" (U+{(int)character:X4}).");
        }

        foreach (string words in _text.Split((char)10))
        {
            // A text node for each layer the font draws, the letters' own last and so on top; it keeps the line's plain name.
            IReadOnlyList<LabelSettings> layers = font.Layers;
            var line = new Label[layers.Count];
            for (int layer = 0; layer < line.Length; layer++)
            {
                line[layer] = new Label
                {
                    Name = layer == line.Length - 1 ? $"Line{_lines.Count}" : $"Line{_lines.Count}Under{line.Length - 1 - layer}",
                    Text = words,
                    LabelSettings = layers[layer],
                    VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsBeforeShaping,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                AddChild(line[layer]);
            }

            _lines.Add(line);
        }

        PlaceLines();
        ShowCharacters();
    }

    /// <summary>Lays each line where it lies across the node's width, line under line.</summary>
    private void PlaceLines()
    {
        if (_font is not { } font)
            return;
        for (int row = 0; row < _lines.Count; row++)
        {
            string words = _lines[row][0].Text;
            int length = words.Length, width = font.WidthOf(words);
            float left = _alignment switch
            {
                HorizontalAlignment.Center when font.IsMonospaced => ((int)Size.X / font.Cell.X - length) / 2 * font.Cell.X,
                HorizontalAlignment.Center => ((int)Size.X - width) / 2,
                HorizontalAlignment.Right => Size.X - width,
                _ => 0,
            };
            foreach (Label layer in _lines[row])
                layer.Position = new Vector2(left, row * font.LineHeight);
        }
    }

    /// <summary>Shows as many of each line's characters as the count of those showing reaches.</summary>
    private void ShowCharacters()
    {
        int left = _visibleCharacters < 0 ? int.MaxValue : _visibleCharacters;
        foreach (Label[] line in _lines)
        {
            int length = line[0].Text.Length;
            foreach (Label layer in line)
                layer.VisibleCharacters = left >= length ? -1 : Math.Max(0, left);
            // The line feed that ended the line is a character too.
            left = left == int.MaxValue ? left : left - length - 1;
        }
    }
}
