using Engine.Input;

namespace Engine.Ui;

/// <summary>
/// The cursor of a page of rows (<see cref="MenuRows"/>), and how the player works it: up and down move it from row to
/// row and round again, the pointer marks the row it moves onto and takes the one it presses, a tap flashes before it
/// takes, confirm and Start take the row the cursor is on, back asks to leave, and left and right are a row's own where
/// it takes them. It says what was asked (<see cref="Step"/>) and acts on nothing: the page that holds it does. A screen
/// that is nothing but such a page is a <see cref="RowsScreen"/>; a page among others holds one of these itself.
/// </summary>
/// <param name="cursor">What points at the row chosen, already added to where it is shown.</param>
/// <param name="moved">Called as the player moves the cursor to another row, before it stands there: for the sound of it.</param>
/// <param name="stood">Called as the cursor comes to stand on a row, as rows are shown and at every move; null for nothing.</param>
public sealed class RowsCursor(CinematicSprite cursor, Action moved, Action<int>? stood = null)
{
    /// <summary>What the player asked of the rows in an update.</summary>
    public enum Asked
    {
        /// <summary>Nothing of the page: nothing was pressed, or the cursor only moved.</summary>
        Nothing,

        /// <summary>The row the cursor is on was taken.</summary>
        Taken,

        /// <summary>To leave the page.</summary>
        Back,

        /// <summary>Left, on a row that takes it.</summary>
        Left,

        /// <summary>Right, on a row that takes it.</summary>
        Right,
    }

    /// <summary>A take a tap asked for, waiting out its flash.</summary>
    private readonly TapTake _tapTake = new();

    /// <summary>The rows the cursor is on; null while none are shown.</summary>
    private MenuRows? _rows;

    /// <summary>Whether a row takes left and right; null where none does.</summary>
    public Func<int, bool>? TakesSides { get; init; }

    /// <summary>The row the cursor is on, the first being 0.</summary>
    public int Row { get; private set; }

    /// <summary>The rows the cursor is on.</summary>
    /// <exception cref="InvalidOperationException">No rows are shown.</exception>
    public MenuRows Rows => _rows ?? throw new InvalidOperationException("The cursor is on no rows.");

    /// <summary>Puts the cursor on <paramref name="rows"/>, on <paramref name="row"/> of them, in place of any it was on.</summary>
    /// <param name="rows">The rows now shown, already added to where they are shown.</param>
    /// <param name="row">The row it stands on, the first being 0.</param>
    public void Show(MenuRows rows, int row)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _rows = rows;
        Stand(row);
    }

    /// <summary>Takes the cursor off its rows, as a page that shows none for a while does; it is on row 0 of none until rows are shown again.</summary>
    public void Leave()
    {
        _rows = null;
        Row = 0;
    }

    /// <summary>Plays the cursor's own picture on by an update.</summary>
    public void Animate() => cursor.Step();

    /// <summary>What the player asks of the rows this update; a move of the cursor is made here.</summary>
    /// <param name="input">The update's input.</param>
    public Asked Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        MenuRows rows = Rows;
        if (input.AsksBack)
            return Asked.Back;

        // The pointer marks the row it is on as it moves onto it, and a press there takes it too.
        (int? pointed, bool taken) = input.Pointer.Asks(rows.RowAt(input.Pointer));
        if (pointed is { } row && row != Row)
        {
            MoveTo(row);
            if (!taken)
                return Asked.Nothing;
        }

        // A tap flashes what it takes, and takes it once the flash has played.
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => rows.Flash(Row));

        // Up wins when both are pressed.
        int move = input.WasAsked(GameAction.MenuUp) ? rows.Count - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move != 0 && !taken)
        {
            MoveTo((Row + move) % rows.Count);
            return Asked.Nothing;
        }

        int side = input.WasAsked(GameAction.MenuRight) ? 1 : input.WasAsked(GameAction.MenuLeft) ? -1 : 0;
        if (side != 0 && !taken && TakesSides?.Invoke(Row) == true)
            return side > 0 ? Asked.Right : Asked.Left;
        return taken || input.WasPressed(GameAction.Confirm) || input.WasPressed(GameAction.Pause) ? Asked.Taken : Asked.Nothing;
    }

    private void MoveTo(int row)
    {
        Row = row;
        moved();
        Stand(row);
    }

    private void Stand(int row)
    {
        Row = row;
        cursor.Place = Rows.Choose(row);
        cursor.ShowPlace();
        stood?.Invoke(row);
    }
}
