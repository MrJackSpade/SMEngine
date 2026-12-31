namespace Engine.Configuration;

/// <summary>A setting that a <see cref="ConfigurationAttribute"/> made, as a menu needs it.</summary>
/// <param name="Path">Where it is shown: its category and its name, parted by ':'. Where it is kept is no matter of a menu's.</param>
public abstract record ConfiguredSetting(string Path)
{
    /// <summary>The name of the category it is in, as its path gives it.</summary>
    public string Page => Path[..Path.IndexOf(ConfigurationPath.KeyDelimiter, StringComparison.Ordinal)];

    /// <summary>Its own name, the last of its path.</summary>
    public string Name => ConfigurationPath.GetSectionKey(Path);

    /// <summary>Where it stands in the menus: its own place, with no layout, first, then its place in each layout that has one of its own.</summary>
    public IReadOnlyList<SettingPlace> Places { get; init; } = [];

    /// <summary>Whether it changes what happens in play (<see cref="ConfigurationAttribute.ChangesPlay"/>).</summary>
    public bool ChangesPlay { get; init; }

    /// <summary>Whether it is kept as what it leaves out and shown as what there is (<see cref="ConfigurationAttribute.Inverted"/>).</summary>
    public bool Inverted { get; init; }

    /// <summary>Whether it has no row of its own on any page (<see cref="ConfigurationAttribute.Unlisted"/>).</summary>
    public bool Unlisted { get; init; }

    /// <summary>Where it stands in the menu laid out as <paramref name="layout"/>: its place there, or its own where it has none there.</summary>
    /// <param name="layout">The layout, by its name; null for the setting's own place.</param>
    public SettingPlace PlaceIn(string? layout) =>
        Places.FirstOrDefault(place => layout is not null && place.Layout == layout) ?? Places.FirstOrDefault(place => place.Layout is null)
        ?? throw new InvalidOperationException($"The setting \"{Path}\" was made with no place of its own.");
}
