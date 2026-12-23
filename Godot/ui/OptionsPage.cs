using Engine.Input;

namespace Engine.Ui;

/// <summary>
/// One row of a page of a menu of settings (<see cref="OptionsBook"/>): its name, what it now shows, what a step one way
/// or the other does to it, whether it is held as it is for now, the page it opens by its name, what confirming it does
/// alone, the input of the control scheme whose button it takes, on a page of buttons, whether it is a sub-item of the row above it, whether the
/// picture of the game shows blasts going off while it is chosen; whether it is on, for a row that is on or off;
/// how full it is, from none to one, for a row that is a level; the group it stands in on a page of groups;
/// whether it is the row a page is left by; the glyphs of the message lettering shown in a line under its setting where
/// it has them, in the room before the next row; the words saying why it is held, while it is, where a look says so; and
/// the words saying what it does, where a look says so.
/// </summary>
/// <param name="Name">What it is called, in the player's language.</param>
/// <param name="Shows">Asked for what it is set to each time it is shown; empty for a row with no setting.</param>
/// <param name="Changes">Given 1 for a step on and -1 for one back; null for a row that is not stepped.</param>
/// <param name="Locked">Asked whether it is held now, and so greyed and not to be changed; null for never.</param>
/// <param name="Opens">The page confirming it opens, by its name; null for none.</param>
/// <param name="OnConfirm">What confirming it does, where it is neither stepped nor opens a page; null for nothing.</param>
/// <param name="Binds">The input, by its name, whose button is the next one pressed once it is confirmed; null for a row that takes none.</param>
/// <param name="Sub">Whether it is a sub-item of the row above it.</param>
/// <param name="Blasts">Whether blasts go off in the picture of the game while the cursor is on it.</param>
/// <param name="IsOn">Asked whether it is on; null for a row that is not on or off.</param>
/// <param name="Level">Asked how full it is, from 0 to 1; null for a row that is no level.</param>
/// <param name="Group">The heading of the group it stands in, as shown; null for none.</param>
/// <param name="Leaves">Whether confirming it leaves the page.</param>
/// <param name="Glyphs">Asked for the names of the glyphs under its setting; null for none.</param>
/// <param name="HeldWhy">Said while it is held, in the player's language; null for nothing.</param>
/// <param name="About">Said of what it does, in the player's language; null for nothing.</param>
public sealed record OptionsRow(
    string Name, Func<string> Shows, Action<int>? Changes = null, Func<bool>? Locked = null, string? Opens = null,
    Action? OnConfirm = null, string? Binds = null, bool Sub = false, bool Blasts = false, Func<bool>? IsOn = null,
    Func<float>? Level = null, string? Group = null, bool Leaves = false, Func<IReadOnlyList<string>>? Glyphs = null,
    string? HeldWhy = null, string? About = null)
{
    /// <summary>The mark after the name of a row that opens a page of its own, so that it reads as one: a glyph the game's fonts have for it.</summary>
    public const string OpensMark = ">";

    /// <summary>The row's name as the menu shows it: with <see cref="OpensMark"/> after it where the row opens a page.</summary>
    public string ShownName => Opens is null ? Name : $"{Name} {OpensMark}";

    /// <summary>Whether the row is a setting stepped one way or the other, as left and right step it, and the wheel.</summary>
    public bool Steps => Changes is not null && Binds is null && !Leaves && Opens is null && OnConfirm is null;

    /// <summary>Whether the row only reports how something stands, as a filter's STATUS: nothing is set or done from it.</summary>
    public bool Reports => Changes is null && Binds is null && !Leaves && Opens is null && OnConfirm is null;
}

/// <summary>
/// One page of a menu of settings: its name, by which rows open it and pages are opened from it (the name of its heading's
/// words in the game's text), its heading as shown, its rows, the page it is opened from by its name (none for the first), where a list of
/// its rows stands its settings across (the look's own place where none is given, each a letter after its own row's name
/// where they follow the names), whether it shows the picture of the
/// game beneath its rows where there is one, and a line shown under its heading, where it has one;
/// words shown above its rows, as many lines as they take, and the name of the row it is left by, where it has them; and
/// the row the cursor stands on as it is opened, the first where it gives none; and where a list of its rows stands their
/// names across, where they need more room than the look's own place leaves them; and
/// whether it only tells the player something: it has no row to leave it by, and no press does anything on it but its own
/// rows'.
/// </summary>
/// <param name="Name">The name of its heading's words, the same in every language.</param>
/// <param name="Heading">Those words in the player's language.</param>
/// <param name="Rows">Top to bottom, without the row it is left by, which the menu adds.</param>
/// <param name="Within">The page going back from it leads to, by its name; null for a first page.</param>
/// <param name="Values">How far across a list stands its settings, in the standard screen's pixels; null for the look's own place.</param>
/// <param name="Previews">Whether the picture of the game is shown beneath its rows, where there is one.</param>
/// <param name="Subheading">The line under its heading; null for none.</param>
/// <param name="Notice">The words above its rows, broken into lines by the look; null for none.</param>
/// <param name="LeftBy">What the row it is left by is called; null for the usual BACK or EXIT.</param>
/// <param name="ValuesFollowNames">Whether each setting stands a letter after its own row's name, <paramref name="Values"/> then unread.</param>
/// <param name="OpensAt">Asked, as it is opened, for the row the cursor is on, from 0; null for the first.</param>
/// <param name="Names">How far across a list stands its rows' names, in the standard screen's pixels; null for the look's own place.</param>
/// <param name="OnlyTells">Whether it has no row to leave it by, and only its own rows do anything.</param>
public sealed record OptionsPage(
    string Name, string Heading, OptionsRow[] Rows, string? Within = null, int? Values = null, bool Previews = false, string? Subheading = null,
    string? Notice = null, string? LeftBy = null, bool ValuesFollowNames = false, Func<int>? OpensAt = null,
    int? Names = null, bool OnlyTells = false);

/// <summary>
/// The look a page of a menu of settings is drawn in: the menu decides what is on a page and what the player's presses do,
/// and its look how the page shows. A game gives the looks its menus have.
/// </summary>
public interface IOptionsLook
{
    /// <summary>Lays out <paramref name="page"/> with <paramref name="rows"/>, its rows and the row it is left by, the cursor on <paramref name="row"/>.</summary>
    /// <param name="page">Its heading, its notice and where its rows stand; its own rows are not read from it.</param>
    /// <param name="rows">Every row shown, the one the page is left by last where it has one.</param>
    /// <param name="row">Which of those rows, the first being 0.</param>
    void Show(OptionsPage page, IReadOnlyList<OptionsRow> rows, int row);

    /// <summary>Shows each row's setting as it now stands, and whether it is held.</summary>
    void ShowValues();

    /// <summary>Puts the cursor on <paramref name="row"/>.</summary>
    /// <param name="row">Which of the rows shown, the first being 0; it is brought into view where it is not.</param>
    void Choose(int row);

    /// <summary>Plays one update of the look, with <paramref name="row"/> chosen.</summary>
    /// <param name="row">The row the cursor is on, by which a picture of the game may show what the row changes.</param>
    void Step(int row);

    /// <summary>The row the pointer stands on, of those that show, if any.</summary>
    /// <param name="pointer">The update's pointer, which may be nowhere.</param>
    /// <returns>The row, the page's first being 0; null for none.</returns>
    int? RowAt(Pointer pointer);

    /// <summary>Whether the page has more rows than show at once, so that it moves through them as the cursor does.</summary>
    bool Scrolls { get; }

    /// <summary>Flashes <paramref name="row"/>, a tap's showing that it was taken.</summary>
    /// <param name="row">Which of the rows shown, the first being 0.</param>
    void Flash(int row);
}
