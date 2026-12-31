namespace Engine.Configuration;

/// <summary>
/// A group of settings, kept as one section (<see cref="ConfigurationBinder"/>). Every group the engine and a game read is
/// one: the records the configuration generator writes for <see cref="ConfigurationAttribute"/> properties, and any record
/// marked <see cref="SettingsGroupAttribute"/>, for which it writes these members. Nothing of a group is found by
/// reflection: these say what it is made of.
/// </summary>
/// <typeparam name="TSelf">The group's record.</typeparam>
public interface ISettingsGroup<TSelf>
    where TSelf : class, ISettingsGroup<TSelf>
{
    /// <summary>
    /// The path of the section the group is kept in: the one it names (<see cref="ConfigurationSectionAttribute"/>), its
    /// record's name, or, for a record made from another group's, that group's, so that a game's own settings are kept beside
    /// the ones every game has.
    /// </summary>
    static abstract string Section { get; }

    /// <summary>
    /// The group <paramref name="section"/> holds: each setting it holds, and each it does not hold left at its default. A value
    /// held that the setting cannot be is passed over (<see cref="IConfigurationSection.PassOver"/>), and the setting left at its
    /// default.
    /// </summary>
    /// <param name="section">The group's section.</param>
    static abstract TSelf ReadFrom(IConfigurationSection section);

    /// <summary>Writes to <paramref name="section"/> each setting this group has otherwise than <paramref name="held"/> does.</summary>
    /// <param name="section">The group's section.</param>
    /// <param name="held">The group as the configuration holds it now.</param>
    void WriteTo(IConfigurationSection section, TSelf held);
}
