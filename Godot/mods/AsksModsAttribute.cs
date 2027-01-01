namespace Engine.Mods;

/// <summary>
/// The code of a thing that stands in for a mod's (<see cref="ModStandInAttribute"/>) is asked this, by
/// <paramref name="name"/>, or by its own name in lower-case words joined by underscores: code without a function of the
/// name does as the base does. Its summary is what the makers of mods read.
/// </summary>
/// <remarks>
/// Obsolete (#5944): a class mods' code reaches is marked <see cref="ModOverridableAttribute"/>, whose every member is
/// virtual and is answered by code that has a function of its name, with no mark on each; it reads its settings through
/// virtual properties marked <see cref="Engine.Configuration.ConfigurationAttribute"/>. What still has this mark is what that cannot make yet.
/// </remarks>
/// <param name="name">What code calls the function that answers it; null for its own name so written.</param>
[Obsolete("Make the class [ModOverridable], with every member virtual, in place of this attribute: code is then offered every member, and may take the place of any. Read settings through virtual [Configuration] properties and a virtual Configuration.", DiagnosticId = "RMOD0001")]
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public sealed class AsksModsAttribute(string? name = null) : Attribute
{
    /// <summary>What code calls it.</summary>
    public string? Name { get; } = name;
}
