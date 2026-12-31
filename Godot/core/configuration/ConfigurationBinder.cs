using System.Globalization;

namespace Engine.Configuration;

/// <summary>
/// The typed ways a configuration is read and written (#5253). A group of settings is a record whose properties are the
/// settings, each with its default as its initial value (<see cref="ISettingsGroup{TSelf}"/>); it is its section, read whole
/// (<see cref="Get{T}(IConfiguration)"/>) and written whole (<see cref="Set{T}(IConfiguration, T)"/>), a value taking its
/// default where the configuration holds none, and where it holds one the setting cannot be, which is passed over
/// (<see cref="IConfigurationSection.PassOver"/>): the player's file may hold anything. What a group is made of, the
/// configuration generator writes into it, and nothing of it is found by reflection. A value is written as text: true or
/// false, a whole or other number as written without regard to culture, a choice by its name, and a dictionary as the
/// values beneath its section by their paths from it. A value alone is read with
/// <see cref="GetValue{T}(IConfiguration, string, T)"/>.
/// </summary>
public static class ConfigurationBinder
{
    /// <summary>The group of settings of type <typeparamref name="T"/>, read from its section.</summary>
    /// <typeparam name="T">The group's record.</typeparam>
    /// <param name="configuration">The configuration; read from its root, a group is kept until a value is set.</param>
    public static T Get<T>(this IConfiguration configuration)
        where T : class, ISettingsGroup<T>
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // A group already read is given without anything being made: properties ask for theirs many times an update.
        if (configuration is not ConfigurationRoot root)
            return T.ReadFrom(configuration.GetSection(T.Section));
        return root.Kept<T>() ?? root.Keep(T.ReadFrom(root.GetSection(T.Section)));
    }

    /// <summary>
    /// Writes <paramref name="group"/> to its section: each setting it has otherwise than the configuration does, so that one
    /// never set keeps following its default.
    /// </summary>
    /// <typeparam name="T">The group's record.</typeparam>
    /// <param name="configuration">The configuration written to.</param>
    /// <param name="group">The settings as they are to be from now on.</param>
    public static void Set<T>(this IConfiguration configuration, T group)
        where T : class, ISettingsGroup<T>
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(group);
        T held = configuration.Get<T>();
        group.WriteTo(configuration.GetSection(T.Section), held);
    }

    /// <summary>Writes the group of type <typeparamref name="T"/> as <paramref name="change"/> makes it of what it is.</summary>
    /// <typeparam name="T">The group's record.</typeparam>
    /// <param name="configuration">The configuration read and written to.</param>
    /// <param name="change">Given the group as it is, answers it as it is to be.</param>
    public static void Update<T>(this IConfiguration configuration, Func<T, T> change)
        where T : class, ISettingsGroup<T>
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(change);
        configuration.Set(change(configuration.Get<T>()));
    }

    /// <summary>The value at <paramref name="key"/> as <typeparamref name="T"/>: true or false, a number or text; <paramref name="defaultValue"/> where none is held.</summary>
    /// <typeparam name="T">Text, a boolean, a whole number or a double; any other type is an error where a value is held.</typeparam>
    /// <param name="configuration">The configuration, or a section of it.</param>
    /// <param name="key">The value's path from there.</param>
    /// <param name="defaultValue">What is answered where none is held.</param>
    /// <exception cref="InvalidDataException">The value held is not a <typeparamref name="T"/>.</exception>
    /// <exception cref="NotSupportedException">The configuration holds no values of that type.</exception>
    public static T GetValue<T>(this IConfiguration configuration, string key, T defaultValue)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration[key] is not { } text)
            return defaultValue;
        object value =
            typeof(T) == typeof(string) ? text
            : typeof(T) == typeof(bool) ? (object)ReadFlag(text, key)
            : typeof(T) == typeof(int) ? (object)ReadWhole(text, key)
            : typeof(T) == typeof(double) ? (object)ReadNumber(text, key)
            : throw new NotSupportedException($"The setting \"{key}\" is read as a {typeof(T).Name}, which the configuration does not hold alone.");
        return (T)value;
    }

    /// <summary>
    /// Reads the setting <paramref name="name"/> of a group into it, by what <paramref name="read"/> makes of the text the
    /// section holds for it: the group as it was where it holds none, and where it holds one the setting cannot be, which
    /// <paramref name="read"/> or the setting's own setter refuses, the value is passed over and the setting left at its default.
    /// </summary>
    /// <typeparam name="T">The group's record.</typeparam>
    /// <param name="section">The group's section.</param>
    /// <param name="name">The setting's name in it.</param>
    /// <param name="group">The group as read so far.</param>
    /// <param name="read">Makes the group with the setting read from its text, given the text and the value's path.</param>
    /// <param name="written">The setting's default as the configuration writes it, which a value passed over leaves.</param>
    /// <returns>The group with the setting read.</returns>
    public static T ReadSetting<T>(IConfigurationSection section, string name, T group, Func<T, string, string, T> read, string? written)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(read);
        if (section[name] is not { } text)
            return group;
        try
        {
            return read(group, text, ConfigurationPath.Combine(section.Path, name));
        }
        catch (InvalidDataException wrong)
        {
            section.PassOver(name, written, wrong);
            return group;
        }
    }

    /// <summary>Every value beneath the section of a dictionary setting, by its path from it; null where it holds none, which leaves the setting at its default.</summary>
    /// <param name="section">The dictionary's section.</param>
    public static IReadOnlyDictionary<string, string>? ReadValues(IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        Gather(section, "", values);
        return values.Count > 0 ? values : null;
    }

    /// <summary>Writes a dictionary setting to its section: each value it holds, and each the configuration held that it does not, taken away.</summary>
    /// <param name="section">The dictionary's section.</param>
    /// <param name="held">The dictionary as the configuration holds it.</param>
    /// <param name="given">The dictionary as it is to be.</param>
    public static void WriteValues(IConfigurationSection section, IReadOnlyDictionary<string, string> held, IReadOnlyDictionary<string, string> given)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(given);
        foreach (string gone in held.Keys.Where(key => !given.ContainsKey(key)))
            section[gone] = null;
        foreach ((string key, string value) in given)
            section[key] = value;
    }

    /// <summary>A setting's value as the configuration holds it, true or false.</summary>
    /// <param name="text">The value as held.</param>
    /// <param name="path">The value's path, for what is said where it cannot be read.</param>
    /// <exception cref="InvalidDataException">The text is neither.</exception>
    public static bool ReadFlag(string text, string path) => text switch
    {
        "true" => true,
        "false" => false,
        _ => throw Wrong(path, text, "neither true nor false"),
    };

    /// <summary>A setting's value as the configuration holds it, a whole number.</summary>
    /// <param name="text">The value as held.</param>
    /// <param name="path">The value's path, for what is said where it cannot be read.</param>
    /// <exception cref="InvalidDataException">The text is no whole number.</exception>
    public static int ReadWhole(string text, string path) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole) ? whole : throw Wrong(path, text, "not a whole number");

    /// <summary>A setting's value as the configuration holds it, a number.</summary>
    /// <param name="text">The value as held.</param>
    /// <param name="path">The value's path, for what is said where it cannot be read.</param>
    /// <exception cref="InvalidDataException">The text is no number.</exception>
    public static double ReadNumber(string text, string path) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : throw Wrong(path, text, "not a number");

    /// <summary>A setting's value as the configuration holds it, a choice by its name, in any case; never by a number.</summary>
    /// <typeparam name="TChoice">The choices.</typeparam>
    /// <param name="text">The value as held.</param>
    /// <param name="path">The value's path, for what is said where it cannot be read.</param>
    /// <exception cref="InvalidDataException">The text names none of the choices.</exception>
    public static TChoice ReadChoice<TChoice>(string text, string path)
        where TChoice : struct, Enum =>
        Enum.TryParse(text, ignoreCase: true, out TChoice choice) && Enum.IsDefined(choice) && !char.IsDigit(text[0]) && text[0] != '-'
            ? choice
            : throw Wrong(path, text, $"none of {string.Join(", ", Enum.GetNames<TChoice>())}");

    /// <summary><paramref name="value"/> as the configuration holds it, the same whatever the computer's language; null for null, which takes the value away.</summary>
    /// <param name="value">The setting's value.</param>
    /// <exception cref="NotSupportedException">The configuration holds no values of its type.</exception>
    public static string? Written(object? value) => value switch
    {
        null => null,
        bool flag => flag ? "true" : "false",
        int whole => whole.ToString(CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        Enum choice => choice.ToString(),
        string text => text,
        _ => throw new NotSupportedException($"A {value.GetType().Name} is not a value the configuration holds."),
    };

    /// <summary>Every value beneath <paramref name="section"/>, by its path from where the dictionary's section is.</summary>
    /// <param name="section">The section looked beneath, and beneath each of its own.</param>
    /// <param name="from">The section's path from the dictionary's; empty for the dictionary's own.</param>
    /// <param name="values">Where the values are put.</param>
    private static void Gather(IConfigurationSection section, string from, SortedDictionary<string, string> values)
    {
        foreach (IConfigurationSection child in section.GetChildren())
        {
            string path = ConfigurationPath.Combine(from, child.Key);
            if (child.Value is { } value)
                values[path] = value;
            Gather(child, path, values);
        }
    }

    /// <summary>The error of a value that is not one its setting can be.</summary>
    /// <param name="path">The value's path.</param>
    /// <param name="text">The value as the configuration holds it.</param>
    /// <param name="what">What is wrong with it, to follow "which is".</param>
    private static InvalidDataException Wrong(string path, string text, string what) =>
        new($"The setting \"{path}\" is \"{text}\", which is {what}.");
}
