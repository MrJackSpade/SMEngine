namespace Engine.Mods;

/// <summary>
/// This class stands in for what a mod's code is: each member of its bases marked <see cref="AsksModsAttribute"/> is asked
/// of the code, through the class's own <see cref="ModPart"/>, which it names <c>Code</c>; and so is each partial method of
/// its own so marked.
/// </summary>
/// <remarks>
/// Obsolete (#5944): a class mods' code reaches is marked <see cref="ModOverridableAttribute"/> in its place, and the build
/// writes the class deriving from it whose members its code answers; it reads its settings through virtual properties
/// marked <see cref="Engine.Configuration.ConfigurationAttribute"/>. What still has this mark is what that cannot make yet.
/// </remarks>
[Obsolete("Make the class [ModOverridable], with every member virtual, in place of this attribute: code is then offered every member, and may take the place of any. Read settings through virtual [Configuration] properties and a virtual Configuration.", DiagnosticId = "RMOD0001")]
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModStandInAttribute : Attribute;
