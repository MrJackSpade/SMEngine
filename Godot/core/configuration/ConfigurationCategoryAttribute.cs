namespace Engine.Configuration;

/// <summary>
/// Places a category of settings, the page the settings whose paths name it stand on (<see cref="ConfigurationAttribute"/>):
/// on which category's page it is opened from, where among that page's rows, and whether its rows stand there as a group in
/// place of a row that opens it. A category given no place for a layout, nor one for every layout, is a first page of its
/// own, at <see cref="Order"/> 0. Written on any class, as many as there are categories and layouts; the menus are made of
/// them and the settings (<see cref="Ui.OptionRows.CategoryPages"/>).
/// <code>
/// [ConfigurationCategory("Lighting", Within = "Graphics", Order = 10, Grouped = true)]
/// </code>
/// </summary>
/// <param name="name">The category's name, as the settings' paths give it. Its page's words are named for it, <c>menu_</c> and the name in small letters.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class ConfigurationCategoryAttribute(string name) : Attribute
{
    /// <summary>The category's name.</summary>
    public string Name { get; } = name;

    /// <summary>The menu laid out another way this places the category in, by the name the menu asks by; null for every layout that has no place of its own for it.</summary>
    public string? Layout { get; set; }

    /// <summary>The category whose page it is opened from; null for a first page.</summary>
    public string? Within { get; set; }

    /// <summary>Where it stands among the rows of the page it is opened from, or among the first pages, the least first.</summary>
    public int Order { get; set; }

    /// <summary>The name of the words of the group the row that opens it stands in; null for none.</summary>
    public string? Group { get; set; }

    /// <summary>Whether the row that opens it is a sub-item of the row above it.</summary>
    public bool Sub { get; set; }

    /// <summary>Whether its rows stand as a group on the page it is opened from, under its heading, where that page is shown with its groups, in place of a row that opens it.</summary>
    public bool Grouped { get; set; }

    // What follows dresses the category's page, in every layout: it is given on its place for every layout alone.

    /// <summary>Whether what its rows set shows in the picture of the game, which a menu laid over it can be lifted off to show.</summary>
    public bool ShowsInRoom { get; set; }

    /// <summary>The name of the column in the menu's data its page's settings stand at; null for the look's own.</summary>
    public string? Values { get; set; }

    /// <summary>Whether its page names the room played under its heading.</summary>
    public bool NamesRoom { get; set; }

    /// <summary>The name a mod gives a tab of the settings to stand its options on, where this category's page is that tab; null for none. No two categories have one name.</summary>
    public string? ModTab { get; set; }

    /// <summary>Whether its page is shown alone, the only page of the menu opened for it, and is no tab.</summary>
    public bool ShownAlone { get; set; }
}
