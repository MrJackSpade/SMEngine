using Godot;

namespace Engine.Ui;

/// <summary>
/// A screen of words over the whole display, a bar beneath them for how far some work has come: what is
/// shown while something is readied before play, as the shaders are (<see cref="Core.ShaderSetup"/>), and what a
/// diagnostic run shows before and after its play. The words fill the screen above the bar, which
/// lies across its lower part and is shown only while there is a measure to show.
/// </summary>
public partial class StatusScreen : Control
{
    /// <summary>The words, over the upper three quarters of the screen.</summary>
    private readonly Label _lines = new()
    {
        Name = "Words",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        ClipText = true,
        AnchorRight = 1,
        AnchorBottom = 0.75f,
    };

    /// <summary>The bar beneath them; hidden while there is no measure to show.</summary>
    private readonly ProgressBar _bar = new()
    {
        Name = "Bar",
        MinValue = 0,
        MaxValue = 1,
        Step = 0,
        ShowPercentage = false,
        Visible = false,
        AnchorLeft = 0.1f,
        AnchorRight = 0.9f,
        AnchorTop = 0.8f,
        AnchorBottom = 0.85f,
    };

    /// <summary>A screen with nothing said on it yet, named <paramref name="name"/>.</summary>
    /// <param name="name">The node's name in the tree.</param>
    public StatusScreen(string name)
    {
        Name = name;
        _lines.AddThemeFontSizeOverride("font_size", 8);
        AddChild(_lines);
        AddChild(_bar);
    }

    /// <inheritdoc/>
    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    /// <summary>Shows lines of words, a blank line between each two; an empty line is left out.</summary>
    /// <param name="lines">The lines, in the player's language, in place of those shown before.</param>
    public void Say(params string[] lines) => _lines.Text = string.Join("\n\n", lines.Where(line => line.Length > 0));

    /// <summary>Shows the bar at <paramref name="done"/>, from none to all of the work, or hides it for none.</summary>
    /// <param name="done">The share of the work done, from 0 to 1; null for no bar.</param>
    public void Measure(double? done)
    {
        _bar.Visible = done is not null;
        if (done is { } value)
            _bar.Value = value;
    }
}
