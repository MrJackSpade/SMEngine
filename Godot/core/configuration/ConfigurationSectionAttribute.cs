namespace Engine.Configuration;

/// <summary>Names the section a group of settings is kept in, where that is not the name of its record's class.</summary>
/// <param name="path">The section's path from the root.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ConfigurationSectionAttribute(string path) : Attribute
{
    /// <summary>The section's path.</summary>
    public string Path { get; } = path;
}
