namespace Engine.Configuration;

/// <summary>
/// Says that the class it is on makes the rows of the setting at <see cref="Path"/> where they do more than its kind's
/// (<see cref="Ui.ISettingsRows"/>), made by the generator with <c>new</c>. It is on the class that makes the rows, not on the
/// setting, so that a setting names nothing of the menus: what compiles the settings without the menus, as the diagnostics do,
/// compiles none of their rows either. A place with a <see cref="Layout"/> is the rows of the setting in that layout, and a
/// layout with none of its own takes the setting's.
/// <code>
/// [SettingRows("Hud:Style")]
/// [SettingRows("Hud:Style", Layout = "Modern")]
/// </code>
/// </summary>
/// <param name="path">The setting's path, its category and its name parted by ':'.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class SettingRowsAttribute(string path) : Attribute
{
    /// <summary>The setting's path.</summary>
    public string Path { get; } = path;

    /// <summary>The menu laid out another way whose rows of the setting the class makes, by the name the menu asks by; null for every layout that names none of its own.</summary>
    public string? Layout { get; set; }
}
