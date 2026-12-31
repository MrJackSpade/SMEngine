namespace Engine.Mods;

/// <summary>
/// Mods' code may ask for this member, or call it, by <paramref name="name"/>, or by its own name in lower-case words
/// joined by underscores. Its summary is what the makers of mods read.
/// </summary>
/// <remarks>
/// Obsolete (#5944): a class mods' code reaches is marked <see cref="ModOverridableAttribute"/>, which offers code every
/// member of it with no mark on each and lets code take the place of any, and reads its settings through virtual
/// properties marked <see cref="Engine.Configuration.ConfigurationAttribute"/>. What still has this mark is what that cannot make yet.
/// </remarks>
/// <param name="name">What code calls it; null for its own name so written.</param>
[Obsolete("Make the class [ModOverridable], with every member virtual, in place of this attribute: code is then offered every member, and may take the place of any. Read settings through virtual [Configuration] properties and a virtual Configuration.", DiagnosticId = "RMOD0001")]
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public sealed class ForModsAttribute(string? name = null) : Attribute
{
    /// <summary>What code calls it.</summary>
    public string? Name { get; } = name;

    /// <summary>Whether code may set the property too, by its name after <c>set_</c>.</summary>
    public bool Settable { get; init; }
}
