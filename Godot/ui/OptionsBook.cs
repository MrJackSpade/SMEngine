using Engine.Input;

namespace Engine.Ui;

/// <summary>
/// The pages of a menu of settings, and how the player works the one shown: which page is shown and which row the
/// cursor is on; the row a page is left by, added under its own; pages opened by rows and gone back from to the row that
/// opened them; up and down that pass over the rows the cursor passes; the pointer, its wheel and the tap that flashes
/// before it takes; left, right and confirm stepping a setting, opening a page, doing what a row does or leaving. The
/// pages are made again each time one is shown, as the settings then stand. It shows them by a look
/// (<see cref="IOptionsLook"/>) and is no screen: the screen that holds it says what is asked of it
/// (<see cref="Step"/>) and does the rest.
/// </summary>
/// <param name="look">What the pages are drawn by.</param>
/// <param name="make">Makes the pages as the settings now stand, the first page first.</param>
public sealed class OptionsBook(IOptionsLook look, Func<OptionsPage[]> make)
{
    /// <summary>What the player asked in an update that the book does not do itself.</summary>
    public enum Asked
    {
        /// <summary>Nothing more: nothing was pressed, or the book did what was asked.</summary>
        Nothing,

        /// <summary>To leave the menu: the row a first page is left by was confirmed.</summary>
        Leaves,

        /// <summary>The row the cursor is on (<see cref="Chosen"/>), which takes a button, was confirmed.</summary>
        Binds,

        /// <summary>The row the cursor is on was confirmed and did what it does (<see cref="OptionsRow.OnConfirm"/>).</summary>
        Acted,
    }

    /// <summary>A take a tap asked for, waiting out its flash.</summary>
    private readonly TapTake _tapTake = new();

    /// <summary>The pages as last made.</summary>
    private OptionsPage[] _pages = [];

    /// <summary>The row going back comes to, where a row's change asked on the page shown; null for the row that opened it.</summary>
    private int? _askedFrom;

    /// <summary>What the row a page is left by is called, by the page's place; null for a page with none. None has one where this is not given.</summary>
    public Func<int, string?> LeaveWords { get; init; } = static _ => null;

    /// <summary>Whether a page, by its place, is a first page, which no other opened; only the first where this is not given.</summary>
    public Func<int, bool> IsFirst { get; init; } = static page => page == 0;

    /// <summary>Whether the cursor passes over the rows that only report (<see cref="OptionsRow.Reports"/>).</summary>
    public bool PassesReports { get; init; }

    /// <summary>Whether Start confirms as confirm does.</summary>
    public bool PauseConfirms { get; init; }

    /// <summary>Called as a page is shown, by its place, the pages made again and before the look lays it out; null for nothing.</summary>
    public Action<int>? Shown { get; init; }

    /// <summary>Called as a row's setting is stepped, for what the change is applied by; null for nothing.</summary>
    public Action? Changed { get; init; }

    /// <summary>Called as the cursor moves to another row: for the sound of it.</summary>
    public required Action Moved { get; init; }

    /// <summary>Called as a row is confirmed or stepped: for the sound of it.</summary>
    public required Action Taken { get; init; }

    /// <summary>The pages as last made, the first page first.</summary>
    public IReadOnlyList<OptionsPage> Pages => _pages;

    /// <summary>The place of the page shown among <see cref="Pages"/>.</summary>
    public int Page { get; private set; }

    /// <summary>The row of it the cursor is on, among the page's own and the one it is left by, the first being 0.</summary>
    public int Row { get; private set; }

    /// <summary>The row the cursor is on.</summary>
    public OptionsRow Chosen => Rows[Row];

    /// <summary>The rows of the page shown, and under them the row it is left by where it has one, in the group of the row above it. A page that only tells has none.</summary>
    public OptionsRow[] Rows
    {
        get
        {
            OptionsPage page = _pages[Page];
            if (page.OnlyTells || LeaveWords(Page) is not { } leave)
                return page.Rows;
            return [.. page.Rows, new OptionsRow(page.LeftBy ?? leave, static () => "", Group: page.Rows.Length > 0 ? page.Rows[^1].Group : null, Leaves: true)];
        }
    }

    /// <summary>Makes the pages again as the settings now stand, showing nothing.</summary>
    public void Make() => _pages = make();

    /// <summary>Shows <paramref name="page"/>, the cursor on <paramref name="row"/>.</summary>
    /// <param name="page">Its place among the pages, which are made again first.</param>
    /// <param name="row">Which of its rows, the first being 0.</param>
    public void Show(int page, int row = 0)
    {
        _pages = make();
        Page = page;
        Row = row;
        Shown?.Invoke(page);
        look.Show(_pages[page], Rows, row);
    }

    /// <summary>Shows <paramref name="page"/>, which asks about the row the cursor is on: going back from it comes to that row.</summary>
    /// <param name="page">Its place among the pages.</param>
    public void Ask(int page)
    {
        int asking = Row;
        Show(page);
        _askedFrom = asking;
    }

    /// <summary>Where the page named <paramref name="name"/> lies among the pages.</summary>
    /// <param name="name">Its name; one no page made now has is an error.</param>
    public int Named(string name)
    {
        int at = Array.FindIndex(_pages, page => page.Name == name);
        return at >= 0 ? at : throw new InvalidOperationException($"The menu has no page \"{name}\".");
    }

    /// <summary>
    /// Goes back from the page shown to the one it was opened from, the cursor on the row that opened it, or on the row
    /// whose change asked on it.
    /// </summary>
    public void Back()
    {
        OptionsPage shown = _pages[Page];
        int parent = Named(shown.Within ?? throw new InvalidOperationException("The first page has no page to go back to."));
        int row = _askedFrom ?? Array.FindIndex(_pages[parent].Rows, row => row.Opens == shown.Name);
        _askedFrom = null;
        Show(parent, row);
    }

    /// <summary>Works the page shown by an update's input, and says what was asked that the book does not do itself.</summary>
    /// <param name="input">The update's input.</param>
    public Asked Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        OptionsRow[] shown = Rows;

        // The pointer marks the row it moves onto, and the setting its wheel turns over; a press there confirms it too.
        int? over = look.RowAt(input.Pointer);
        bool wheelSteps = input.Pointer.Wheel != 0 && over is { } turned && shown[turned].Steps;
        (int? pointed, bool taken) = input.Pointer.Asks(over);

        // A row the cursor passes takes no tap either: the tap would otherwise confirm the row the cursor is on.
        if (pointed is { } tapped && Passes(shown[tapped]))
            (pointed, taken) = (null, false);
        if ((wheelSteps ? over : pointed) is { } marked && marked != Row && !Passes(shown[marked]))
        {
            MoveTo(marked);
            if (!taken && !wheelSteps)
                return Asked.Nothing;
        }

        // A tap flashes what it takes, and takes it once the flash has played.
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => look.Flash(Row));

        // Up wins when both are pressed. The wheel off a setting moves through a page with more rows than show.
        int move = input.WasAsked(GameAction.MenuUp) ? shown.Length - 1 : input.WasAsked(GameAction.MenuDown) ? 1 : 0;
        if (move == 0 && !wheelSteps && input.Pointer.Wheel != 0 && look.Scrolls)
            move = input.Pointer.Wheel < 0 ? shown.Length - 1 : 1;
        if (move != 0 && !taken && !wheelSteps)
        {
            MoveTo(Next(shown, Row, move));
            return Asked.Nothing;
        }

        // The wheel down steps a setting as right does, up as left.
        bool confirm = taken || input.WasPressed(GameAction.Confirm) || (PauseConfirms && input.WasPressed(GameAction.Pause));
        int by = confirm || input.WasAsked(GameAction.MenuRight) ? 1 : input.WasAsked(GameAction.MenuLeft) ? -1
            : wheelSteps ? Math.Sign(input.Pointer.Wheel) : 0;
        if (by == 0)
            return Asked.Nothing;
        OptionsRow row = shown[Row];

        // A row held as it is, for now, does nothing, whatever it would do.
        if (row.Locked?.Invoke() == true)
            return Asked.Nothing;
        if (row.Binds is not null)
        {
            if (!confirm)
                return Asked.Nothing;
            Taken();
            return Asked.Binds;
        }

        if (row.Leaves)
        {
            if (!confirm)
                return Asked.Nothing;
            Taken();
            if (IsFirst(Page))
                return Asked.Leaves;
            Back();
            return Asked.Nothing;
        }

        if (row.Opens is { } page)
        {
            if (!confirm)
                return Asked.Nothing;
            Taken();
            int opened = Named(page);
            Show(opened, _pages[opened].OpensAt?.Invoke() ?? 0);
            return Asked.Nothing;
        }

        if (row.OnConfirm is { } act)
        {
            if (!confirm)
                return Asked.Nothing;
            Taken();
            act();
            look.ShowValues();
            return Asked.Acted;
        }

        if (row.Changes is not { } changes)
            return Asked.Nothing;
        changes(by);
        Changed?.Invoke();
        Taken();
        look.ShowValues();
        return Asked.Nothing;
    }

    /// <summary>
    /// The row <paramref name="move"/> on from <paramref name="row"/> among <paramref name="shown"/>, round again past
    /// either end, passing over the rows the cursor passes.
    /// </summary>
    /// <param name="shown">The rows of the page shown, the one it is left by among them.</param>
    /// <param name="row">The row the cursor is on.</param>
    /// <param name="move">1 for the row below; one less than there are rows for the row above, as the count goes round.</param>
    private int Next(OptionsRow[] shown, int row, int move)
    {
        int to = row;
        do
            to = (to + move) % shown.Length;
        while (Passes(shown[to]) && to != row);
        return to;
    }

    private bool Passes(OptionsRow row) => PassesReports && row.Reports;

    private void MoveTo(int row)
    {
        Row = row;
        Moved();
        look.Choose(row);
    }
}
