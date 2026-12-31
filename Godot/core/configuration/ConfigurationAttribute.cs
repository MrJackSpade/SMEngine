namespace Engine.Configuration;

/// <summary>
/// Makes a partial property read a setting of the player's, and is all that a setting needs: the setting and its
/// place in the menus (<see cref="ConfiguredSettings"/>) are written from it as the game is built. The property is read from the <c>Configuration</c> its class has, its own or a base class's, each time it is
/// asked, so it is always as the player last set it.
/// <code>
/// [Configuration("Graphics:Flashing", Default = true, Order = 60)]
/// private partial bool Flashing { get; }
/// </code>
/// Its path says where it is shown, the category its row stands in and its name, and may change freely; where the player's
/// file keeps it is its <see cref="Key"/>. Its <see cref="Order"/>, <see cref="Group"/> and <see cref="Sub"/> say where in
/// that category's page its row stands; the categories are placed by <see cref="ConfigurationCategoryAttribute"/>, and the
/// menus are made of the two (<see cref="Ui.OptionRows.CategoryPages"/>). A menu laid out another way takes the setting's
/// place in that <see cref="Layout"/> where one is given, a second attribute on the same property that gives nothing but its
/// place: <c>[Configuration("Graphics:SoftFlashes", Layout = "Modern", Order = 70)]</c>.
/// Any number of properties may read one setting, by its path, one of them giving its <see cref="Key"/>. What is said of it is said by any one of them, and two that say
/// different things are an error of the build. A setting is a bool; an enum; an int with its <see cref="Max"/> and
/// <see cref="Step"/>, or its <see cref="Choices"/>; text; an int, a bool, an enum or text that may be none; or values by
/// name, an <see cref="IReadOnlyDictionary{TKey, TValue}"/> of text. A property with a setter writes the setting too.
/// Code that is handed a configuration, and has none of its own, reads through a small struct of such properties made of it
/// (<see cref="Settings.StandardSettings"/>).
/// </summary>
/// <param name="path">Where the setting is shown: the category it stands in and its name, parted by ':'. Its words are named for that name.</param>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public sealed class ConfigurationAttribute(string path) : Attribute
{
    /// <summary>Where the setting is shown.</summary>
    public string Path { get; } = path;

    /// <summary>
    /// Where the player's file keeps it: a section and a name, parted by ':'. The full name of the property's class and the
    /// property's own where none is given (<c>Game.Elevator:FastElevators</c>), so that a class or property renamed keeps
    /// what players set only if it is then given the key it had.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>What it is until the player sets it, of the property's type; its type's own default, or a number's least, where none is given.</summary>
    public object? Default { get; set; }

    /// <summary>The least a whole number can be; 0 where none is given.</summary>
    public int Min { get; set; }

    /// <summary>The most a whole number can be.</summary>
    public int Max { get; set; }

    /// <summary>Every value text or a whole number can have, in the order a menu steps through them; any other is an error as it is read.</summary>
    public object[]? Choices { get; set; }

    /// <summary>How far one step of a menu takes a whole number.</summary>
    public int Step { get; set; }

    /// <summary>
    /// The menu laid out another way that this attribute places the setting in, by the name the menu asks by; null for the
    /// setting itself, whose place every layout takes where none is given for it. An attribute with a layout gives nothing but
    /// its path, whose name is the setting's own, its <see cref="Order"/>, its <see cref="Group"/> and its <see cref="Sub"/>.
    /// </summary>
    public string? Layout { get; set; }

    /// <summary>Where its row stands among the rows of its category's page, the least first: the settings' and the categories' opened from it alike.</summary>
    public int Order { get; set; }

    /// <summary>The name of the words of the group its row stands in on its category's page; null for none.</summary>
    public string? Group { get; set; }

    /// <summary>Whether its row is a sub-item of the row above it.</summary>
    public bool Sub { get; set; }

    /// <summary>
    /// Whether it changes what happens in play, and so is set aside while play is held to the game's own
    /// (<see cref="Core.GameDefinition.HoldsPlayToItsOwn"/>), which its row shows. A switch's alone.
    /// </summary>
    public bool ChangesPlay { get; set; }

    /// <summary>
    /// Whether it is a switch kept as what it leaves out, named for that with <c>No</c> first, and shown as what there is:
    /// its row is named without the <c>No</c>, and is on where the setting is off. A switch's alone.
    /// </summary>
    public bool Inverted { get; set; }

    /// <summary>Whether it has no row of its own on any page: what it is is shown by another setting's row.</summary>
    public bool Unlisted { get; set; }

    /// <summary>
    /// The class that makes its rows where they do more than its kind's (<see cref="Ui.ISettingsRows"/>), made by the generator
    /// with <c>new</c>; null for the row of its kind. Given by one declaration of the setting, as its <see cref="Key"/> is; a
    /// place in a <see cref="Layout"/> may give its own, and takes the setting's where it gives none.
    /// </summary>
    public Type? Row { get; set; }
}
