using Engine.Input;
using Godot;

namespace Engine.Ui;

/// <summary>
/// A list of lines to choose from, one of them marked. Up and down move the mark, which goes round at the ends;
/// confirm and cancel are reported to whoever steps it. It holds no words of its own and acts on nothing.
/// </summary>
public partial class ChoiceList : VBoxContainer
{
    /// <summary>The text of each line, in the lines' order.</summary>
    private readonly List<PixelText> _labels = [];

    /// <summary>The lines to choose from, without their mark; none until they are presented.</summary>
    private IReadOnlyList<string> _lines = [];

    /// <summary>The font its lines are drawn in.</summary>
    public LetterFont? Font { get; set; }

    /// <summary>What marks the chosen line, written before it.</summary>
    [Export]
    public string Mark { get; set; } = "> ";

    /// <summary>The tint of the lines that are not chosen; white leaves them as the chosen one is.</summary>
    [Export]
    public Color UnchosenTint { get; set; } = Colors.White;

    /// <summary>Which line is marked, counted from nought.</summary>
    public int Chosen { get; private set; }

    /// <summary>Shows these lines, with the mark on the line numbered <paramref name="chosen"/>.</summary>
    /// <param name="lines">The lines, one at least, in place of whatever was shown.</param>
    /// <param name="chosen">The marked line's number, counted from nought.</param>
    public void Present(IReadOnlyList<string> lines, int chosen = 0)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            throw new ArgumentException("A list to choose from needs at least one line.", nameof(lines));
        ArgumentOutOfRangeException.ThrowIfNegative(chosen);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chosen, lines.Count);
        _lines = lines;
        Chosen = chosen;
        foreach (PixelText label in _labels)
            label.QueueFree();
        _labels.Clear();
        foreach (string _ in lines)
        {
            var label = new PixelText { Font = Font };
            _labels.Add(label);
            AddChild(label);
        }

        ShowLines();
    }

    /// <summary>Writes each line anew: the chosen one after its mark, and the others after as many spaces, in their tint.</summary>
    private void ShowLines()
    {
        string blank = new(' ', Mark.Length);
        for (int line = 0; line < _lines.Count; line++)
        {
            _labels[line].Text = (line == Chosen ? Mark : blank) + _lines[line];
            _labels[line].Modulate = line == Chosen ? Colors.White : UnchosenTint;
        }
    }
}
