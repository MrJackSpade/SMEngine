using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Engine.Configuration;

/// <summary>
/// The typed ways a configuration is read and written (#5253). A group of settings is a record whose properties are the
/// settings, each with its default as its initial value; it is the section named for its class, read whole
/// (<see cref="Get{T}(IConfiguration)"/>) and written whole (<see cref="Set{T}(IConfiguration, T)"/>), a value taking its
/// default where the configuration holds none. A value is written as text: true or false, a whole or other number as
/// written without regard to culture, a choice by its name, and a dictionary as the values beneath its section by their
/// paths from it. A value alone is read with <see cref="GetValue{T}(IConfiguration, string, T)"/>.
/// </summary>
public static class ConfigurationBinder
{
    /// <summary>
    /// What a group of settings must keep of itself to be bound: its parameterless constructor and its public properties. A
    /// generic member that hands its type on to this class's members says it of its own type with this.
    /// </summary>
    public const DynamicallyAccessedMemberTypes Bindable = DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicProperties;

    /// <summary>The group of settings of type <typeparamref name="T"/>: the section named as its class (or as the group it is made from), bound as it.</summary>
    /// <typeparam name="T">The group's record, each of its public properties that is set a setting.</typeparam>
    /// <param name="configuration">The configuration; read from its root, a group is kept until a value is set.</param>
    /// <exception cref="InvalidDataException">A value held is not one its setting can be.</exception>
    public static T Get<[DynamicallyAccessedMembers(Bindable)] T>(this IConfiguration configuration)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // A group already read is given without anything being made: properties ask for theirs many times an update.
        if (configuration is not ConfigurationRoot root)
            return Bind<T>(configuration.GetSection(SectionOf(typeof(T))));
        return root.Kept<T>() ?? root.Keep(Bind<T>(root.GetSection(SectionOf(typeof(T)))));
    }

    /// <summary>
    /// Writes <paramref name="group"/> to the section named as its class: each setting it has otherwise than the
    /// configuration does, so that one never set keeps following its default.
    /// </summary>
    /// <typeparam name="T">The group's record, for whose class its section is named.</typeparam>
    /// <param name="configuration">The configuration written to.</param>
    /// <param name="group">The settings as they are to be from now on.</param>
    public static void Set<[DynamicallyAccessedMembers(Bindable)] T>(this IConfiguration configuration, T group)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(group);
        T held = configuration.Get<T>();
        IConfigurationSection section = configuration.GetSection(SectionOf(typeof(T)));
        foreach (PropertyInfo property in Settings(typeof(T)))
        {
            object? now = property.GetValue(group);
            if (property.PropertyType == typeof(IReadOnlyDictionary<string, string>))
            {
                var was = (IReadOnlyDictionary<string, string>)property.GetValue(held)!;
                var given = (IReadOnlyDictionary<string, string>)now!;
                IConfigurationSection under = section.GetSection(property.Name);
                foreach (string gone in was.Keys.Where(key => !given.ContainsKey(key)))
                    under[gone] = null;
                foreach ((string key, string value) in given)
                    under[key] = value;
                continue;
            }

            if (!Equals(now, property.GetValue(held)))
                section[property.Name] = Written(now);
        }
    }

    /// <summary>Writes the group of type <typeparamref name="T"/> as <paramref name="change"/> makes it of what it is.</summary>
    /// <typeparam name="T">The group's record, for whose class its section is named.</typeparam>
    /// <param name="configuration">The configuration read and written to.</param>
    /// <param name="change">Given the group as it is, answers it as it is to be.</param>
    public static void Update<[DynamicallyAccessedMembers(Bindable)] T>(this IConfiguration configuration, Func<T, T> change)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(change);
        configuration.Set(change(configuration.Get<T>()));
    }

    /// <summary>The value at <paramref name="key"/> as <typeparamref name="T"/>: true or false, a number, a choice or text; <paramref name="defaultValue"/> where none is held.</summary>
    /// <typeparam name="T">Text, a boolean, a whole number, a double or an enumeration; any other type is an error where a value is held.</typeparam>
    /// <param name="configuration">The configuration, or a section of it.</param>
    /// <param name="key">The value's path from there.</param>
    /// <param name="defaultValue">What is answered where none is held.</param>
    /// <exception cref="InvalidDataException">The value held is not a <typeparamref name="T"/>.</exception>
    public static T GetValue<T>(this IConfiguration configuration, string key, T defaultValue)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration[key] is { } text ? (T)Read(typeof(T), text, key)! : defaultValue;
    }

    /// <summary>The group of settings <paramref name="section"/> holds, each setting it does not hold left at its default.</summary>
    /// <typeparam name="T">The group's record.</typeparam>
    /// <param name="section">The section named for the group's class.</param>
    /// <exception cref="InvalidDataException">A value held is not one its setting can be.</exception>
    private static T Bind<[DynamicallyAccessedMembers(Bindable)] T>(IConfigurationSection section)
        where T : class, new()
    {
        var group = new T();
        foreach (PropertyInfo property in Settings(typeof(T)))
        {
            if (property.PropertyType == typeof(IReadOnlyDictionary<string, string>))
            {
                IConfigurationSection under = section.GetSection(property.Name);
                var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
                Gather(under, "", values);
                if (values.Count > 0)
                    Give(group, property, values);
                continue;
            }

            if (section[property.Name] is { } text)
                Give(group, property, Read(property.PropertyType, text, ConfigurationPath.Combine(section.Path, property.Name)));
        }

        return group;
    }

    /// <summary>Sets <paramref name="property"/> of <paramref name="group"/>, what its setter throws thrown as it is: a value it holds is not one it can be.</summary>
    /// <param name="group">The group being read.</param>
    /// <param name="property">The setting's property.</param>
    /// <param name="value">The value, of the property's type.</param>
    private static void Give(object group, PropertyInfo property, object? value)
    {
        try
        {
            property.SetValue(group, value);
        }
        catch (TargetInvocationException thrown) when (thrown.InnerException is { } cause)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
        }
    }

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

    /// <summary>
    /// The path of the section <paramref name="group"/> is bound from: the one it names (<see cref="ConfigurationSectionAttribute"/>), its class's name, or, for a record made from another
    /// group's, that group's, so that a game's own settings are kept beside the ones every game has.
    /// </summary>
    /// <param name="group">The group's record.</param>
    private static string SectionOf(Type group)
    {
        while (group.BaseType is { } from && from != typeof(object))
            group = from;
        return group.GetCustomAttribute<ConfigurationSectionAttribute>()?.Path ?? group.Name;
    }

    /// <summary>The settings of a group: its public properties that are set.</summary>
    /// <param name="group">The group's class.</param>
    private static IEnumerable<PropertyInfo> Settings([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type group) =>
        group.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.CanWrite);

    /// <summary>The value <paramref name="text"/> writes, as a <paramref name="type"/>.</summary>
    /// <param name="type">The setting's type; one that may be null is read as the type beneath it.</param>
    /// <param name="text">The value as the configuration holds it.</param>
    /// <param name="path">The value's path, for what is said where it cannot be read.</param>
    /// <exception cref="InvalidDataException">The text is no value of that type.</exception>
    /// <exception cref="NotSupportedException">The configuration holds no values of that type.</exception>
    private static object? Read(Type type, string text, string path)
    {
        Type value = Nullable.GetUnderlyingType(type) ?? type;
        if (value == typeof(string))
            return text;
        if (value == typeof(bool))
        {
            return text switch
            {
                "true" => true,
                "false" => false,
                _ => throw Wrong(path, text, "neither true nor false"),
            };
        }

        if (value == typeof(int))
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole) ? whole : throw Wrong(path, text, "not a whole number");
        if (value == typeof(double))
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : throw Wrong(path, text, "not a number");
        if (value.IsEnum)
        {
            return Enum.TryParse(value, text, ignoreCase: true, out object? choice) && Enum.IsDefined(value, choice!) && !char.IsDigit(text[0]) && text[0] != '-'
                ? choice
                : throw Wrong(path, text, $"none of {string.Join(", ", Enum.GetNames(value))}");
        }

        throw new NotSupportedException($"The setting \"{path}\" is a {type.Name}, which the configuration does not hold.");
    }

    /// <summary><paramref name="value"/> as the configuration holds it, the same whatever the computer's language; null for null, which takes the value away.</summary>
    /// <param name="value">The setting's value.</param>
    /// <exception cref="NotSupportedException">The configuration holds no values of its type.</exception>
    private static string? Written(object? value) => value switch
    {
        null => null,
        bool flag => flag ? "true" : "false",
        int whole => whole.ToString(CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        Enum choice => choice.ToString(),
        string text => text,
        _ => throw new NotSupportedException($"A {value.GetType().Name} is not a value the configuration holds."),
    };

    /// <summary>The error of a value that is not one its setting can be.</summary>
    /// <param name="path">The value's path.</param>
    /// <param name="text">The value as the configuration holds it.</param>
    /// <param name="what">What is wrong with it, to follow "which is".</param>
    private static InvalidDataException Wrong(string path, string text, string what) =>
        new($"The setting \"{path}\" is \"{text}\", which is {what}.");
}
