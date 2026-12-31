using Engine.Configuration;

namespace Engine.Ui;

/// <summary>
/// The classes the attributes name to make rows (<see cref="ISettingsRows"/>), listed by the configuration generator as the
/// game is built: each a setting's (<see cref="ConfigurationAttribute.Row"/>), and each placed row's
/// (<see cref="ConfigurationRowAttribute"/>), with how it is made. Nothing else names them.
/// </summary>
public static partial class SettingsRowClasses
{
    /// <summary>The settings' row classes: for each setting that names one, its own, then the one each layout names, where one does.</summary>
    public static partial IReadOnlyList<NamedRows> Named { get; }

    /// <summary>The placed rows, each place of each.</summary>
    public static partial IReadOnlyList<PlacedRows> Placed { get; }

    /// <summary>
    /// The row class <paramref name="setting"/>'s attribute names for the layout <paramref name="layout"/>: the layout's, or the
    /// setting's own where the layout names none; null where neither names one, and the row is made by the setting's kind.
    /// </summary>
    /// <param name="setting">A setting.</param>
    /// <param name="layout">The layout, by its name; null for the setting's own.</param>
    public static NamedRows? Of(ConfiguredSetting setting, string? layout)
    {
        ArgumentNullException.ThrowIfNull(setting);
        return Named.FirstOrDefault(named => named.Path == setting.Path && layout is not null && named.Layout == layout)
            ?? Named.FirstOrDefault(named => named.Path == setting.Path && named.Layout is null);
    }

    /// <summary>
    /// Each placed row that stands in the layout <paramref name="layout"/>, with its place there: its place in that layout, or
    /// its place for every layout; one placed only in other layouts is not among them.
    /// </summary>
    /// <param name="layout">The layout, by its name; null for the places every layout takes.</param>
    public static IEnumerable<PlacedRows> In(string? layout) =>
        Placed.GroupBy(placed => placed.Path).Select(alike => alike.FirstOrDefault(placed => layout is not null && placed.Place.Layout == layout)
            ?? alike.FirstOrDefault(placed => placed.Place.Layout is null)).OfType<PlacedRows>();
}

/// <summary>A row class a setting's attribute names.</summary>
/// <param name="Path">The setting's path.</param>
/// <param name="Layout">The layout it is named for; null for the setting's own.</param>
/// <param name="Made">Makes one.</param>
public sealed record NamedRows(string Path, string? Layout, Func<ISettingsRows> Made);

/// <summary>A placed row: where it stands, as its <see cref="ConfigurationRowAttribute"/> says, and how its class is made.</summary>
/// <param name="Path">The category it stands in and its name, parted by ':'.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Made">Makes one.</param>
public sealed record PlacedRows(string Path, SettingPlace Place, Func<ISettingsRows> Made);
