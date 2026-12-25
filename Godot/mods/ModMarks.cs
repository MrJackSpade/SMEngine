namespace Engine.Mods;

/// <summary>
/// Things of this class are known to mods' code (#4979), as things of the kind <paramref name="name"/>: whatever of the
/// class and its bases is marked <see cref="ForModsAttribute"/> is theirs. What joins the two is written from the marks by
/// <c>Shared/Generators/Mods</c>, and the types and the reference of it with them.
/// </summary>
/// <param name="name">What code and its reference call the kind, in lower-case words joined by underscores.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModKindAttribute(string name) : Attribute
{
    /// <summary>What code and its reference call the kind.</summary>
    public string Name { get; } = name;

    /// <summary>
    /// Whether things of the kind are a look's (#5311): offered to a look's code alone (<see cref="ModCodeFor.Looks"/>),
    /// which is offered nothing else. What such a kind has gives and takes only things of kinds that are a look's too, so
    /// that a look sees play and cannot touch it; the build fails on one that does otherwise.
    /// </summary>
    public bool ForLooks { get; init; }
}

/// <summary>
/// Values of this record or class cross to mods' code as tables, field by field (#5242): each of its public properties
/// that crosses is a field, by its name in lower-case words joined by underscores, and its type is written out for code
/// as <paramref name="name"/>. A value code gives back is read field by field, and one lacking a field, or giving one
/// of another type, is refused, naming it.
/// </summary>
/// <param name="name">What code and its reference call the record.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModRecordAttribute(string name) : Attribute
{
    /// <summary>What code and its reference call the record.</summary>
    public string Name { get; } = name;
}

/// <summary>
/// What code gives for things of this kind, written out as Luau's own types, for a kind whose code is given and gives tables,
/// which do not cross by themselves (<see cref="ModValues"/>): the class calls it through code of its own.
/// </summary>
/// <param name="luau">The types as Luau writes them, with their comments.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModCodeTypesAttribute(string luau) : Attribute
{
    /// <summary>The types, with their comments.</summary>
    public string Luau { get; } = luau;
}

/// <summary>
/// Mods' code may ask for this member, or call it, by <paramref name="name"/>, or by its own name in lower-case words
/// joined by underscores. Its summary is what the makers of mods read.
/// </summary>
/// <param name="name">What code calls it; null for its own name so written.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public sealed class ForModsAttribute(string? name = null) : Attribute
{
    /// <summary>What code calls it.</summary>
    public string? Name { get; } = name;

    /// <summary>Whether code may set the property too, by its name after <c>set_</c>.</summary>
    public bool Settable { get; init; }
}

/// <summary>
/// The code of a thing that stands in for a mod's (<see cref="ModStandInAttribute"/>) is asked this, by
/// <paramref name="name"/>, or by its own name in lower-case words joined by underscores: code without a function of the
/// name does as the base does. Its summary is what the makers of mods read.
/// </summary>
/// <param name="name">What code calls the function that answers it; null for its own name so written.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public sealed class AsksModsAttribute(string? name = null) : Attribute
{
    /// <summary>What code calls it.</summary>
    public string? Name { get; } = name;
}

/// <summary>
/// Mods' code may take the place of any method or property of this class, a thing at a time (#5731). A class deriving from
/// it is written from this mark by <c>Shared/Generators/Mods</c>, and a thing whose data names <c>code</c> is made as that:
/// each member the code has a function for is the code's, and every other the class's own. Code may also call its members,
/// the game's own of each by its name after <c>base_</c>, and read and set its fields. Everything the class declares is
/// virtual, but for its fields and its constructors, and has a comment, which is what the makers of mods read; the build
/// fails on what is not, and on what does not cross to code.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModOverridableAttribute : Attribute;

/// <summary>Mods' code calls this member of a class it may override (<see cref="ModOverridableAttribute"/>) by <paramref name="name"/>, in place of its own name in lower-case words joined by underscores.</summary>
/// <param name="name">What code calls it.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public sealed class ModNameAttribute(string name) : Attribute
{
    /// <summary>What code calls it.</summary>
    public string Name { get; } = name;
}

/// <summary>
/// This class stands in for what a mod's code is: each member of its bases marked <see cref="AsksModsAttribute"/> is asked
/// of the code, through the class's own <see cref="ModPart"/>, which it names <c>Code</c>; and so is each partial method of
/// its own so marked.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModStandInAttribute : Attribute;

/// <summary>
/// What data and code call things by: a class of named constants, or a choice, told of in the reference under
/// <paramref name="title"/> (#5074), with whatever else has the same one.
/// </summary>
/// <param name="title">The heading the names are listed under in the reference.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum, Inherited = false)]
public sealed class ModNamesAttribute(string title) : Attribute
{
    /// <summary>What the list is headed.</summary>
    public string Title { get; } = title;
}

/// <summary>
/// This names a data file, or with <paramref name="within"/> a folder of them, that mods give (#5074): its summary is what the
/// reference says of it, and <paramref name="written"/> the class it is written as; null where the summary says that.
/// </summary>
/// <param name="written">The class the file is written as; null for none.</param>
/// <param name="within">For a folder, what of it the files are, after its name; empty for a file.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ModFileAttribute(Type? written, string within = "") : Attribute
{
    /// <summary>The class it is written as.</summary>
    public Type? Written { get; } = written;

    /// <summary>For a folder, what of it the files are, after its name.</summary>
    public string Within { get; } = within;
}
