namespace Engine.Configuration;

/// <summary>A setting that a <see cref="ConfigurationAttribute"/> made, as a menu needs it.</summary>
/// <param name="Path">Where it is shown: its page and its name, parted by ':'. Where it is kept is no matter of a menu's.</param>
public abstract record ConfiguredSetting(string Path)
{
    /// <summary>The name of the page it is on.</summary>
    public string Page => Path[..Path.IndexOf(ConfigurationPath.KeyDelimiter, StringComparison.Ordinal)];

    /// <summary>Its own name, the last of its path.</summary>
    public string Name => ConfigurationPath.GetSectionKey(Path);
}

/// <summary>A setting that is on or off.</summary>
/// <param name="Path">Its path.</param>
/// <param name="Read">Reads it from a configuration.</param>
/// <param name="Write">Writes it to one.</param>
public sealed record SwitchSetting(string Path, Func<IConfiguration, bool> Read, Action<IConfiguration, bool> Write) : ConfiguredSetting(Path);

/// <summary>A setting that is a whole number between two ends.</summary>
/// <param name="Path">Its path.</param>
/// <param name="Read">Reads it from a configuration.</param>
/// <param name="Write">Writes it to one, kept between its ends.</param>
/// <param name="Min">The least it can be.</param>
/// <param name="Max">The most it can be.</param>
/// <param name="Step">How far one step takes it.</param>
public sealed record LevelSetting(string Path, Func<IConfiguration, int> Read, Action<IConfiguration, int> Write, int Min, int Max, int Step) : ConfiguredSetting(Path);

/// <summary>A setting that is one of a few choices, each by its name.</summary>
/// <param name="Path">Its path.</param>
/// <param name="Read">Reads the name of the one chosen from a configuration.</param>
/// <param name="Write">Writes it to one.</param>
/// <param name="Choices">The names, in the order they are stepped through.</param>
public sealed record ChoiceSetting(string Path, Func<IConfiguration, string> Read, Action<IConfiguration, string> Write, IReadOnlyList<string> Choices) : ConfiguredSetting(Path);

/// <summary>
/// The settings the game's <see cref="ConfigurationAttribute"/>s make that a menu has a row for by what they are, listed as
/// the game is built. Text of any kind, what may be none and values by name are not among them: a game shows those itself.
/// </summary>
public static partial class ConfiguredSettings
{
    /// <summary>The settings, in the order of their paths.</summary>
    public static partial IReadOnlyList<ConfiguredSetting> All { get; }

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
    /// <param name="path">Its page and its name, parted by ':'.</param>
    /// <exception cref="ArgumentException">No property reads a setting of that path.</exception>
    public static ConfiguredSetting At(string path) =>
        All.FirstOrDefault(setting => setting.Path == path) ?? throw new ArgumentException($"No [Configuration] property reads \"{path}\".", nameof(path));
}
