namespace Engine.Configuration;

/// <summary>
/// Places a row of a menu of settings that is no setting, on a class that makes it (<see cref="Ui.ISettingsRows"/>): the
/// category whose page it stands on, where among that page's rows, its group and whether it is a sub-item, as a setting's
/// <see cref="ConfigurationAttribute"/> places it. The class's rows stand there in its own order, one placed thing; the
/// generator makes the class with <c>new</c>. A place with a <see cref="Layout"/> is the row's in that layout; a row placed only
/// in named layouts stands in those alone.
/// <code>
/// [ConfigurationRow("Gamepad:Advanced", Order = 50)]
/// </code>
/// </summary>
/// <param name="path">The category it stands in and the row's name, parted by ':'.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class ConfigurationRowAttribute(string path) : Attribute
{
    /// <summary>Where it stands.</summary>
    public string Path { get; } = path;

    /// <summary>The menu laid out another way this places the row in, by the name the menu asks by; null for every layout that has no place of its own for it.</summary>
    public string? Layout { get; set; }

    /// <summary>Where it stands among the rows of its category's page, the least first.</summary>
    public int Order { get; set; }

    /// <summary>The name of the words of the group its rows stand in; null for none.</summary>
    public string? Group { get; set; }

    /// <summary>Whether its first row is a sub-item of the row above it.</summary>
    public bool Sub { get; set; }
}
