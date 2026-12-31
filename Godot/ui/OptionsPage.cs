using Engine.Input;

namespace Engine.Ui;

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
/// rows'; and the row going back from it comes to, where none opens it; and whether its rows stand as a group on the page it
/// is opened from, where that page is shown with its groups.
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
/// <param name="BackTo">The row of the page it goes back to that the cursor is then on, from 0, for a page that no row opens, as one a button does; null where a row opens it.</param>
/// <param name="Grouped">Whether its rows stand as a group under its heading on the page it is opened from, where that page is shown with its groups, in place of the row that opens it.</param>
public sealed record OptionsPage(
    string Name, string Heading, OptionsRow[] Rows, string? Within = null, int? Values = null, bool Previews = false, string? Subheading = null,
    string? Notice = null, string? LeftBy = null, bool ValuesFollowNames = false, Func<int>? OpensAt = null,
    int? Names = null, bool OnlyTells = false, int? BackTo = null, bool Grouped = false)
{
    /// <summary>The category of settings it is the page of (<see cref="Configuration.ConfigurationCategoryAttribute"/>); null for a page that is none.</summary>
    public string? Category { get; init; }

    /// <summary>Whether it is shown alone, the only page of the menu opened for it, and never among the menu's others.</summary>
    public bool ShownAlone { get; init; }

    /// <summary>The name of the column in the menu's data its settings stand at, which the menu gives as <see cref="Values"/>; null for none.</summary>
    public string? ValueColumn { get; init; }
}
