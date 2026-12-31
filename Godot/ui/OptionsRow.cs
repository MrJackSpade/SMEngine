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
    /// <summary>Asked whether the setting is other than a new player has it, for a row that can be put back; null for one that cannot.</summary>
    public Func<bool>? Differs { get; init; }

    /// <summary>Puts the setting back as a new player has it; null for a row that cannot be.</summary>
    public Action? Restores { get; init; }

    /// <summary>Whether what the setting does shows in the picture of the game, which a menu laid over it can then be lifted off to show.</summary>
    public bool ShowsInRoom { get; init; }

    /// <summary>What the picture of the game is tried in while the cursor is on the row, as a filter's preset; null for nothing.</summary>
    public string? Tries { get; init; }

    /// <summary>The mark after the name of a row that opens a page of its own, so that it reads as one: a glyph the game's fonts have for it.</summary>
    public const string OpensMark = ">";

    /// <summary>The row's name as the menu shows it: with <see cref="OpensMark"/> after it where the row opens a page.</summary>
    public string ShownName => Opens is null ? Name : $"{Name} {OpensMark}";

    /// <summary>Whether the row is a setting stepped one way or the other, as left and right step it, and the wheel.</summary>
    public bool Steps => Changes is not null && Binds is null && !Leaves && Opens is null && OnConfirm is null;

    /// <summary>Whether the row only reports how something stands, as a filter's STATUS: nothing is set or done from it.</summary>
    public bool Reports => Changes is null && Binds is null && !Leaves && Opens is null && OnConfirm is null;
}
