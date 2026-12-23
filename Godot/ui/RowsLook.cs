using Godot;

namespace Engine.Ui;

/// <summary>
/// The look of a menu's rows (<see cref="MenuRows"/>), which the game gives: the lettering its words are written in,
/// large and small, and how its rows are laid. The rows ask it for every word they show and every distance they keep.
/// </summary>
public abstract class RowsLook
{
    /// <summary>How wide a character of either lettering is, in the screen's pixels.</summary>
    public abstract int CellWidth { get; }

    /// <summary>How far apart the rows stand, from the top of one slot to the top of the next.</summary>
    public abstract int RowStep { get; }

    /// <summary>How tall a row's slot is: a large character's height, a small one standing in its middle.</summary>
    public abstract int SlotHeight { get; }

    /// <summary>How far left of a row's name the cursor stands.</summary>
    public abstract int CursorLeft { get; }

    /// <summary>What a greyed row's lettering is tinted.</summary>
    public abstract Color Greyed { get; }

    /// <summary>How tall a character is.</summary>
    /// <param name="small">Whether of the small lettering.</param>
    public abstract int CellHeight(bool small);

    /// <summary>Words in the lettering, the corner of their first character's cell at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    /// <param name="name">What the label's node is called.</param>
    /// <param name="words">The words.</param>
    /// <param name="small">Whether in the small lettering.</param>
    /// <param name="x">How far across.</param>
    /// <param name="y">How far down.</param>
    public abstract Label Words(string name, string words, bool small, int x, int y);

    /// <summary>Where words stand, the corner of their first character's cell at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    /// <param name="small">Whether in the small lettering.</param>
    /// <param name="x">How far across the cell's corner is.</param>
    /// <param name="y">How far down it is.</param>
    public abstract Vector2 PlaceOf(bool small, int x, int y);

    /// <summary>Writes <paramref name="words"/> in place of what <paramref name="label"/>, made by <see cref="Words"/>, says.</summary>
    /// <param name="label">The words to change.</param>
    /// <param name="words">What it says now.</param>
    public abstract void Rewrite(Label label, string words);
}
