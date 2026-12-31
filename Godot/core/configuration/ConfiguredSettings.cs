namespace Engine.Configuration;

/// <summary>
/// Every setting the game's <see cref="ConfigurationAttribute"/>s make, each with its place in the menus, and the places the
/// <see cref="ConfigurationCategoryAttribute"/>s give the categories, listed as the game is built. A setting a menu has a row
/// for by what it is, a switch, a level or a choice, is listed as that; text of any kind, what may be none and values by name
/// as an <see cref="OwnRowSetting"/>, whose row the game makes.
/// </summary>
public static partial class ConfiguredSettings
{
    /// <summary>The settings, in the order of their paths.</summary>
    public static partial IReadOnlyList<ConfiguredSetting> All { get; }

    /// <summary>The places the categories are given, in the order of their names, each one's place for every layout first.</summary>
    public static partial IReadOnlyList<SettingCategory> Categories { get; }

    /// <summary>
    /// Reads every group of settings there is from <paramref name="configuration"/>, so that each value it holds that its
    /// setting cannot be is found out (<see cref="ConfigurationRoot.PassedOver"/>).
    /// </summary>
    /// <param name="configuration">The configuration read.</param>
    public static partial void ReadAll(IConfiguration configuration);

    /// <summary>
    /// The value of the setting kept by <paramref name="key"/>, as the game reads it from <paramref name="configuration"/> and the
    /// configuration writes it (<see cref="ConfigurationBinder.Written"/>): "true" or "false" for a switch, empty for one that is none.
    /// Every setting but a dictionary is here, by the key players' files keep it by.
    /// </summary>
    /// <param name="configuration">The configuration read.</param>
    /// <param name="key">The setting's key: its section and its name, parted by ':'.</param>
    /// <exception cref="KeyNotFoundException">No setting is kept by the key.</exception>
    internal static partial string ValueKeptAt(IConfiguration configuration, string key);

    /// <summary>The setting at <paramref name="path"/>.</summary>
    /// <param name="path">Its category and its name, parted by ':'.</param>
    /// <exception cref="ArgumentException">No property reads a setting of that path.</exception>
    public static ConfiguredSetting At(string path) =>
        All.FirstOrDefault(setting => setting.Path == path) ?? throw new ArgumentException($"No [Configuration] property reads \"{path}\".", nameof(path));

    /// <summary>
    /// Where the category <paramref name="name"/> stands in the menu laid out as <paramref name="layout"/>: its place there,
    /// or its place for every layout, or, given neither, a first page of its own at order 0; dressed in every layout as its
    /// place for every layout dresses it, the only place that may.
    /// </summary>
    /// <param name="name">The category's name.</param>
    /// <param name="layout">The layout, by its name; null for the place every layout takes.</param>
    public static SettingCategory CategoryIn(string name, string? layout)
    {
        SettingCategory? own = Categories.FirstOrDefault(category => category.Name == name && category.Layout is null);
        SettingCategory placed = Categories.FirstOrDefault(category => category.Name == name && layout is not null && category.Layout == layout)
            ?? own ?? new SettingCategory(name, null, null, 0, null, false, false);
        return own is null ? placed : placed with
        {
            ShowsInRoom = own.ShowsInRoom, Values = own.Values, NamesRoom = own.NamesRoom, ModTab = own.ModTab, ShownAlone = own.ShownAlone,
        };
    }
}
