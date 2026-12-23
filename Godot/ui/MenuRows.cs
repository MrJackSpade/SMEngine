using Engine.Input;
using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The rows of a page of a menu, top to bottom, in the lettering of a look the game gives (<see cref="RowsLook"/>): a
/// page's main entries large and an entry's sub-items small under it, a character in; each with what it is set to
/// beside it, where the page has a column for that. The rows stand a slot apart, as many as fit on the screen at once;
/// a page with more shows the stretch of them that holds the row chosen, moved on only as far as that takes. It says
/// which row the pointer stands on, from the same places it stands them in. It holds no settings and acts on nothing.
/// </summary>
public partial class MenuRows : Control
{
    /// <summary>One row: its name, and whether it is a sub-item of the row above it.</summary>
    /// <param name="Name">The row's name.</param>
    /// <param name="Sub">Whether it is a sub-item of the row above it.</param>
    /// <param name="AtFoot">
    /// Whether it stands at the foot of the page, in the last of its slots, apart from the rows above it; only the last rows of a page that shows all of them at once do.
    /// </param>
    public readonly record struct Row(string Name, bool Sub = false, bool AtFoot = false);

    /// <summary>The look the rows are lettered and laid out in.</summary>
    private readonly RowsLook _look;

    /// <summary>The page's rows, top to bottom, shown now or not.</summary>
    private readonly Row[] _rows;

    /// <summary>Where a main entry's name begins across; a sub-item's is a character further.</summary>
    private readonly int _nameX;

    /// <summary>Each row's name as drawn.</summary>
    private readonly Label[] _names;

    /// <summary>What each row is set to, as drawn; null for each where the page has no settings.</summary>
    private readonly Label?[] _values;

    /// <summary>Where the settings stand across; null where the page has none.</summary>
    private readonly Values? _valuesAt;

    /// <summary>Where the slot of the first row shown stands down.</summary>
    private readonly int _firstRowY;

    /// <summary>The line the slots shown all stay above, by which it is told how many fit.</summary>
    private readonly int _bottom;

    /// <summary>The first row shown.</summary>
    private int _top;

    /// <summary>
    /// The rows, their names standing across at <paramref name="nameX"/> (a sub-item's a character further), and what each
    /// is set to where <paramref name="values"/> stands it, or nothing where the page has no settings; the first row shown, its slot at
    /// <paramref name="firstRowY"/> down; the slots shown all above the line <paramref name="bottom"/>.
    /// </summary>
    /// <param name="rows">Top to bottom, those that stand at the page's foot last.</param>
    /// <param name="look">The lettering the rows are written in, and how far apart they stand.</param>
    /// <param name="nameX">In the screen's pixels, the cursor standing left of it.</param>
    /// <param name="values">One column for all, or each after its own name; null for a page with no settings.</param>
    /// <param name="firstRowY">In the screen's pixels.</param>
    /// <param name="bottom">In the screen's pixels; the higher it is, the fewer rows stand on the screen at once.</param>
    public MenuRows(IReadOnlyList<Row> rows, RowsLook look, int nameX, Values? values, int firstRowY, int bottom)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(look);
        _rows = [.. rows];
        _look = look;
        _nameX = nameX;
        _valuesAt = values;
        _firstRowY = firstRowY;
        _bottom = bottom;
        _footFrom = Array.FindIndex(_rows, row => row.AtFoot) is var foot and >= 0 ? foot : _rows.Length;
        if (_rows.Skip(_footFrom).Any(row => !row.AtFoot) || (_footFrom < _rows.Length && _rows.Length > Fitting))
            throw new ArgumentException("Only the last rows of a page that shows all its rows at once stand at its foot.", nameof(rows));
        Name = "Rows";
        MouseFilter = MouseFilterEnum.Ignore;
        _names = new Label[_rows.Length];
        _values = new Label?[_rows.Length];
        for (int index = 0; index < _rows.Length; index++)
        {
            _names[index] = look.Words($"Name{index + 1}", _rows[index].Name, _rows[index].Sub, NameXOf(index), 0);
            AddChild(_names[index]);
            if (values is not null)
            {
                _values[index] = look.Words($"Value{index + 1}", "", small: false, ValueXOf(index), 0);
                AddChild(_values[index]);
            }
        }

        Lay();
    }

    /// <summary>How many rows stand on the screen at once.</summary>
    private int Fitting => (_bottom - _look.SlotHeight - _firstRowY) / _look.RowStep + 1;

    /// <summary>How many rows the page has, shown now or not.</summary>
    public int Count => _rows.Length;

    /// <summary>Whether there are more rows than stand on the screen at once, so that the page moves through them.</summary>
    public bool Scrolls => _rows.Length > Fitting;

    /// <summary>
    /// The row shown that <paramref name="pointer"/> stands on, if any: across, from where the cursor stands beside its
    /// name to the end of its name or of what it is set to; down, its slot and half the room between it and the next
    /// either way, so that the rows meet.
    /// </summary>
    /// <param name="pointer">The update's pointer, which may be nowhere.</param>
    /// <returns>The row, the page's first being 0 whichever is shown first; null for none, and while the rows are not seen.</returns>
    public int? RowAt(Pointer pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (!IsVisibleInTree() || pointer.On(this) is not { } at)
            return null;
        for (int row = _top; row < Math.Min(_rows.Length, _top + Fitting); row++)
        {
            if (RowArea(row).HasPoint(at))
                return row;
        }

        return null;
    }

    /// <summary>
    /// Where row <paramref name="row"/> stands, in the rows' own coordinates: across, from where the cursor stands beside
    /// its name to the end of its name or of what it is set to; down, its slot and half the room to the next either way.
    /// </summary>
    /// <param name="row">One of the rows shown, counted from the page's first at 0.</param>
    private Rect2 RowArea(int row)
    {
        float top = SlotY(row) - (_look.RowStep - _look.SlotHeight) / 2f;
        float left = NameXOf(row) - _look.CursorLeft - _look.CellWidth;
        float right = Math.Max(EndOf(_names[row]), _values[row] is { } value ? EndOf(value) : 0);
        return new Rect2(left, top, right - left, _look.RowStep);

        static float EndOf(Label words) => words.Position.X + words.GetMinimumSize().X;
    }

    /// <summary>
    /// Flashes row <paramref name="row"/>, a tap's showing that it was taken: on what the rows stand on, so that
    /// the flash lasts out a page shown in their place.
    /// </summary>
    /// <param name="row">The row tapped, counted from the page's first at 0.</param>
    public void Flash(int row)
    {
        Rect2 area = RowArea(row);
        TapFlash.Over(GetParent(), area with { Position = area.Position + Position });
    }

    /// <summary>Where row <paramref name="row"/>'s setting begins across and the line under its slot down, in the rows' own coordinates.</summary>
    /// <param name="row">Counted from the page's first at 0; of a page with no settings, an error.</param>
    public Vector2I Under(int row) => new(ValueXOf(row), SlotY(row) + _look.SlotHeight);

    /// <summary>Shows what row <paramref name="row"/> is set to.</summary>
    /// <param name="row">Counted from the page's first at 0; of a page with no settings, an error.</param>
    /// <param name="value">The words written beside its name; empty for nothing.</param>
    public void Show(int row, string value) =>
        _look.Rewrite(_values[row] ?? throw new InvalidOperationException("These rows have no settings to show."), value);

    /// <summary>Shows row <paramref name="row"/> greyed out, its name and what it is set to, or not.</summary>
    /// <param name="row">Counted from the page's first at 0.</param>
    /// <param name="greyed">True for a row held as it is, false to show it as the others are.</param>
    public void Grey(int row, bool greyed)
    {
        Color shown = greyed ? _look.Greyed : Colors.White;
        _names[row].Modulate = shown;
        if (_values[row] is { } value)
            value.Modulate = shown;
    }

    /// <summary>
    /// Brings row <paramref name="row"/> onto the screen, moving the rows shown no further than that takes, and says where
    /// the cursor stands beside it: in the middle of its slot, a character left of its name.
    /// </summary>
    /// <param name="row">Counted from the page's first at 0; one the page has not is an error.</param>
    public PixelPosition Choose(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rows.Length);
        _top = Math.Clamp(_top, row - Fitting + 1, row);
        Lay();
        return PixelPosition.FromWhole(NameXOf(row) - _look.CursorLeft, SlotY(row) + _look.SlotHeight / 2);
    }

    /// <summary>Stands each row shown in its slot, and hides the others.</summary>
    private void Lay()
    {
        for (int index = 0; index < _rows.Length; index++)
        {
            bool shown = index >= _top && index < _top + Fitting;
            Stand(_names[index], _rows[index].Sub, NameXOf(index), index, shown);
            if (_values[index] is { } value)
                Stand(value, small: false, ValueXOf(index), index, shown);
        }
    }

    /// <summary>Stands words in row <paramref name="row"/>'s slot, in its middle, at <paramref name="x"/>.</summary>
    /// <param name="label">The words as drawn: a row's name or its setting.</param>
    /// <param name="small">Whether they are in the small lettering, by whose height they are put in the slot's middle.</param>
    /// <param name="x">Where they begin across, in the rows' own coordinates.</param>
    /// <param name="row">Counted from the page's first at 0.</param>
    /// <param name="shown">Whether the row is among those on the screen; the words of one that is not are hidden.</param>
    private void Stand(Label label, bool small, int x, int row, bool shown)
    {
        label.Visible = shown;
        label.Position = _look.PlaceOf(small, x, SlotY(row) + (_look.SlotHeight - _look.CellHeight(small)) / 2);
    }

    /// <summary>The first of the rows that stand at the page's foot, or past the last row where none does.</summary>
    private readonly int _footFrom;

    /// <summary>Where row <paramref name="row"/>'s slot stands down the screen: the rows at the foot in the page's last slots.</summary>
    /// <param name="row">Counted from the page's first at 0; one not shown now is given a place off the page.</param>
    private int SlotY(int row) => _firstRowY + ((row >= _footFrom ? Fitting - (_rows.Length - row) : row) - _top) * _look.RowStep;

    /// <summary>Where a row's name begins across: a character further in for a sub-item.</summary>
    /// <param name="row">Counted from the page's first at 0.</param>
    private int NameXOf(int row) => _nameX + (_rows[row].Sub ? _look.CellWidth : 0);

    /// <summary>Where row <paramref name="row"/>'s setting stands across: in the page's column, or a letter after its name.</summary>
    /// <param name="row">Counted from the page's first at 0; of a page with no settings, an error.</param>
    private int ValueXOf(int row) => _valuesAt switch
    {
        Column column => column.X,
        AfterNames => NameXOf(row) + (_rows[row].Name.Length + 1) * _look.CellWidth,
        _ => throw new InvalidOperationException("A row has a setting and the page no place for it."),
    };

    /// <summary>Where the rows' settings stand across.</summary>
    public abstract record Values;

    /// <summary>All in one column, <paramref name="X"/> across.</summary>
    /// <param name="X">Where every setting begins, in the rows' own coordinates.</param>
    public sealed record Column(int X) : Values;

    /// <summary>Each a letter after its own row's name.</summary>
    public sealed record AfterNames : Values;
}
