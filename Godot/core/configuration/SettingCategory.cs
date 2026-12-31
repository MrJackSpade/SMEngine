namespace Engine.Configuration;

/// <summary>Where a category of settings stands in a menu, as a <see cref="ConfigurationCategoryAttribute"/> says.</summary>
/// <param name="Name">The category's name, as the settings' paths give it.</param>
/// <param name="Layout">The menu laid out another way it is the place in; null for every layout that has none of its own.</param>
/// <param name="Within">The category whose page it is opened from; null for a first page.</param>
/// <param name="Order">Where it stands among the rows of the page it is opened from, or among the first pages, the least first.</param>
/// <param name="Group">The name of the words of the group the row that opens it stands in; null for none.</param>
/// <param name="Sub">Whether the row that opens it is a sub-item of the row above it.</param>
/// <param name="Grouped">Whether its rows stand as a group on the page it is opened from, in place of a row that opens it.</param>
public sealed record SettingCategory(string Name, string? Layout, string? Within, int Order, string? Group, bool Sub, bool Grouped)
{
    /// <summary>Whether what its rows set shows in the picture of the game, which a menu laid over it can be lifted off to show.</summary>
    public bool ShowsInRoom { get; init; }

    /// <summary>The name of the column in the menu's data its page's settings stand at; null for the look's own.</summary>
    public string? Values { get; init; }

    /// <summary>Whether its page names the room played under its heading.</summary>
    public bool NamesRoom { get; init; }

    /// <summary>The name a mod gives a tab of the settings to stand its options on, where this category's page is that tab; null for none.</summary>
    public string? ModTab { get; init; }

    /// <summary>Whether its page is shown alone, the only page of the menu opened for it, and is no tab.</summary>
    public bool ShownAlone { get; init; }
}
