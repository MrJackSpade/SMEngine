using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Engine.Json.Generator;

/// <summary>
/// Writes, into every class marked <c>[JsonSerializable]</c>, the members that write it as JSON with a
/// <c>JsonWriter</c> and fill it from JSON with a <c>JsonReader</c>: <c>Serialize()</c> and <c>Deserialize(string)</c>,
/// and the <c>WriteJson</c> and <c>ReadJson</c> they and the classes that hold it call. A property whose type it cannot
/// write is a compile error, not a guess.
/// </summary>
[Generator]
public sealed class JsonSerializableGenerator : IIncrementalGenerator
{
    /// <summary>The attribute of a class that is written and read: every class so marked is generated for.</summary>
    private const string Attribute = "Engine.Json.JsonSerializableAttribute";

    /// <summary>The attribute of a property that is neither written nor read.</summary>
    private const string IgnoreAttribute = "Engine.Json.JsonIgnoreAttribute";

    /// <summary>The attribute that gives a property's name in the JSON.</summary>
    private const string NameAttribute = "Engine.Json.JsonNameAttribute";

    /// <summary>The attribute of a class that passes over names it does not have.</summary>
    private const string TolerantAttribute = "Engine.Json.JsonTolerantAttribute";

    /// <summary>The attribute by which a type names what writes and reads it.</summary>
    private const string ConverterAttribute = "Engine.Json.JsonConverterAttribute";

    /// <summary>The attribute that gives the case a class's names are written in.</summary>
    private const string NamingAttribute = "Engine.Json.JsonNamingAttribute";

    /// <summary>The attribute of a class written on one line.</summary>
    private const string LineAttribute = "Engine.Json.JsonLineAttribute";

    /// <summary>The error of a marked class the generator cannot add to, as it or a type about it is not partial; given the class.</summary>
    private static readonly DiagnosticDescriptor NotPartial = new(
        "RJ0001", "A serializable class is not partial", "{0} is marked [JsonSerializable] but it, or a type it is in, is not partial",
        "Json", DiagnosticSeverity.Error, true);

    /// <summary>The error of a property of a type that has no way to be written; given the class, the property, its type and why.</summary>
    private static readonly DiagnosticDescriptor Unsupported = new(
        "RJ0002", "A property cannot be serialized", "{0}.{1} is of type {2}, which [JsonSerializable] does not write: {3}",
        "Json", DiagnosticSeverity.Error, true);

    /// <summary>The error of a property that cannot be set once its object is made, as reading must; given the class and the property.</summary>
    private static readonly DiagnosticDescriptor InitOnly = new(
        "RJ0003", "A serialized property is init-only", "{0}.{1} is init-only; a serialized property needs a setter, which may be private",
        "Json", DiagnosticSeverity.Error, true);

    /// <summary>The error of a marked class with type parameters; given the class.</summary>
    private static readonly DiagnosticDescriptor Generic = new(
        "RJ0004", "A serializable class is generic", "{0} is generic; [JsonSerializable] classes are not",
        "Json", DiagnosticSeverity.Error, true);

    /// <summary>The error of a class marked to be written on one line where the class it derives from settles that; given the two.</summary>
    private static readonly DiagnosticDescriptor DerivedLine = new(
        "RJ0005", "A derived serializable class is marked [JsonLine]", "{0} derives the serializable {1}, and is written as {1} is; [JsonLine] goes on {1}",
        "Json", DiagnosticSeverity.Error, true);

    /// <summary>How generated code writes a type: from the global namespace, with the question mark of one that may be null.</summary>
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Output> outputs = context.SyntaxProvider.ForAttributeWithMetadataName(
            Attribute,
            static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax { ClassOrStructKeyword.ValueText: not "struct" },
            static (context, _) => Generate((INamedTypeSymbol)context.TargetSymbol));
        context.RegisterSourceOutput(outputs, static (context, output) =>
        {
            foreach (Diagnostic diagnostic in output.Diagnostics)
                context.ReportDiagnostic(diagnostic);
            if (output.Source is not null)
                context.AddSource(output.HintName, output.Source);
        });
    }

    /// <summary>What was made of one marked class: its generated part, or what is wrong with it.</summary>
    /// <param name="hintName">The generated file's name, which no other class's shares.</param>
    /// <param name="source">The generated file's text; null where the class has a mistake.</param>
    /// <param name="diagnostics">The class's mistakes, reported as errors of the build; empty for none.</param>
    private sealed class Output(string hintName, string? source, ImmutableArray<Diagnostic> diagnostics)
    {
        /// <summary>The generated file's name: the class's full name with <c>.Json.g.cs</c> after it.</summary>
        public string HintName { get; } = hintName;

        /// <summary>The generated file's text; null for a class with a mistake, for which nothing is added.</summary>
        public string? Source { get; } = source;

        /// <summary>The class's mistakes, each to be reported where it stands in the source.</summary>
        public ImmutableArray<Diagnostic> Diagnostics { get; } = diagnostics;
    }

    /// <summary>What a value is, as far as writing and reading it goes.</summary>
    private enum Kind
    {
        /// <summary>True or false.</summary>
        Boolean,

        /// <summary>A whole number of a type that can be below zero, written and read as a <c>long</c>.</summary>
        Signed,

        /// <summary>A whole number of a type that cannot, written and read as a <c>ulong</c>.</summary>
        Unsigned,

        /// <summary>A <c>double</c>.</summary>
        Double,

        /// <summary>A <c>float</c>.</summary>
        Single,

        /// <summary>A <c>decimal</c>, written exactly.</summary>
        Decimal,

        /// <summary>A <c>string</c>, written in quotes.</summary>
        String,

        /// <summary>An enum that is no set of flags, written as its value's name.</summary>
        Enum,

        /// <summary>A class marked as this generator's own are, written by its generated part.</summary>
        Serializable,

        /// <summary>A type that names its converter, written by that whatever else it is.</summary>
        Converter,

        /// <summary>An array of one dimension.</summary>
        Array,

        /// <summary>A list, or an interface a list is given for.</summary>
        List,

        /// <summary>A hash set, or an interface one is given for: an item read twice is an error.</summary>
        Set,

        /// <summary>A dictionary, or an interface one is given for, written as an object with its keys as names.</summary>
        Dictionary
    }

    /// <summary>A value's type as written and read: its kind, whether it may be null, and what it holds.</summary>
    private sealed class Shape
    {
        /// <summary>What it is written and read as.</summary>
        public Kind Kind;

        /// <summary>The type as it was declared, which a variable that holds the value is given.</summary>
        public ITypeSymbol Type = null!;

        /// <summary>The type without its nullable wrapper, for a nullable value type.</summary>
        public ITypeSymbol Underlying = null!;

        /// <summary>Whether it may be null: a property so is left out while it is, and may be missing.</summary>
        public bool Nullable;

        /// <summary>Whether the declared type is a value type, whose value, where it may be null, is asked for by <c>.Value</c>.</summary>
        public bool IsValueType;

        /// <summary>What a collection's items are, or a dictionary's values; null for what is no collection.</summary>
        public Shape? Element;

        /// <summary>What a dictionary's keys are: text, an enum or a whole number; null for anything else.</summary>
        public Shape? Key;

        /// <summary>The full name of the type's converter, for one that names its own; empty otherwise.</summary>
        public string Converter = "";
    }

    /// <summary>Makes the generated part of one marked class, or finds what is wrong with it: every mistake of its properties at once.</summary>
    /// <param name="type">The class, as the compiler knows it.</param>
    private static Output Generate(INamedTypeSymbol type)
    {
        string hint = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "").Replace('<', '_').Replace('>', '_') + ".Json.g.cs";
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        Location location = type.Locations.FirstOrDefault() ?? Location.None;

        if (type.IsGenericType)
        {
            diagnostics.Add(Diagnostic.Create(Generic, location, type.Name));
            return new Output(hint, null, diagnostics.ToImmutable());
        }

        for (INamedTypeSymbol? outer = type; outer is not null; outer = outer.ContainingType)
        {
            bool partial = outer.DeclaringSyntaxReferences.Any(reference =>
                reference.GetSyntax() is TypeDeclarationSyntax declaration && declaration.Modifiers.Any(modifier => modifier.ValueText == "partial"));
            if (!partial)
            {
                diagnostics.Add(Diagnostic.Create(NotPartial, location, type.Name));
                return new Output(hint, null, diagnostics.ToImmutable());
            }
        }

        INamedTypeSymbol? serializableBase = null;
        for (INamedTypeSymbol? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (Has(baseType, Attribute))
            {
                serializableBase = baseType;
                break;
            }
        }

        if (serializableBase is not null && Has(type, LineAttribute))
        {
            diagnostics.Add(Diagnostic.Create(DerivedLine, location, type.Name, serializableBase.Name));
            return new Output(hint, null, diagnostics.ToImmutable());
        }

        // JsonCase.Pascal is 1: names as the code declares them.
        bool pascal = type.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == NamingAttribute)
            ?.ConstructorArguments[0].Value is 1;
        var properties = new List<(IPropertySymbol Property, string Name, Shape Shape)>();
        foreach (IPropertySymbol property in DeclaredProperties(type))
        {
            if (Has(property, IgnoreAttribute))
                continue;
            if (property.SetMethod!.IsInitOnly)
            {
                diagnostics.Add(Diagnostic.Create(InitOnly, property.Locations.FirstOrDefault() ?? location, type.Name, property.Name));
                continue;
            }

            string? problem = null;
            Shape? shape = ShapeOf(property.Type, ref problem);
            if (shape is null)
            {
                diagnostics.Add(Diagnostic.Create(Unsupported, property.Locations.FirstOrDefault() ?? location,
                    type.Name, property.Name, property.Type.ToDisplayString(), problem));
                continue;
            }

            string name = property.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == NameAttribute)
                ?.ConstructorArguments[0].Value as string ?? (pascal ? property.Name : Snake(property.Name));
            properties.Add((property, name, shape));
        }

        if (diagnostics.Count > 0)
            return new Output(hint, null, diagnostics.ToImmutable());

        return new Output(hint, Emit(type, serializableBase is not null, Has(type, TolerantAttribute), Has(type, LineAttribute), pascal, properties), diagnostics.ToImmutable());
    }

    /// <summary>The settable instance properties <paramref name="type"/> declares, in the order its source declares them.</summary>
    /// <param name="type">A marked class; what it inherits is not among them, as the class it derives from writes its own.</param>
    private static IEnumerable<IPropertySymbol> DeclaredProperties(INamedTypeSymbol type) =>
        type.GetMembers().OfType<IPropertySymbol>()
            .Where(property => !property.IsStatic && !property.IsIndexer && !property.IsImplicitlyDeclared
                && property.GetMethod is not null && property.SetMethod is not null && property.ExplicitInterfaceImplementations.IsEmpty)
            .OrderBy(property => property.Locations.FirstOrDefault()?.SourceTree?.FilePath ?? "", StringComparer.Ordinal)
            .ThenBy(property => property.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0);

    /// <summary>Whether a class, a property or an enum is itself marked with an attribute.</summary>
    /// <param name="symbol">What may be marked; a mark on what it derives from does not count.</param>
    /// <param name="attribute">The attribute's full name, as the constants here give theirs.</param>
    private static bool Has(ISymbol symbol, string attribute) =>
        symbol.GetAttributes().Any(each => each.AttributeClass?.ToDisplayString() == attribute);

    /// <summary>How a value of <paramref name="type"/> is written and read, or null with <paramref name="problem"/> saying why it cannot be.</summary>
    /// <param name="type">A property's type, or that of what a collection holds.</param>
    /// <param name="problem">Set to words that finish "which is not written:" where there is no way; left as it was otherwise.</param>
    private static Shape? ShapeOf(ITypeSymbol type, ref string? problem)
    {
        var shape = new Shape { Type = type, Underlying = type, IsValueType = type.IsValueType };
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            shape.Nullable = true;
            shape.Underlying = nullable.TypeArguments[0];
        }
        else if (!type.IsValueType && type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            shape.Nullable = true;
            shape.Underlying = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        }

        ITypeSymbol underlying = shape.Underlying;
        AttributeData? converter = underlying.GetAttributes().FirstOrDefault(each => each.AttributeClass?.ToDisplayString() == ConverterAttribute);
        if (converter is not null)
        {
            if (converter.ConstructorArguments[0].Value is not INamedTypeSymbol converterType)
            {
                problem = "its [JsonConverter] names no type";
                return null;
            }

            shape.Kind = Kind.Converter;
            shape.Converter = converterType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return shape;
        }

        switch (underlying.SpecialType)
        {
            case SpecialType.System_Boolean: shape.Kind = Kind.Boolean; return shape;
            case SpecialType.System_SByte:
            case SpecialType.System_Int16:
            case SpecialType.System_Int32:
            case SpecialType.System_Int64: shape.Kind = Kind.Signed; return shape;
            case SpecialType.System_Byte:
            case SpecialType.System_UInt16:
            case SpecialType.System_UInt32:
            case SpecialType.System_UInt64: shape.Kind = Kind.Unsigned; return shape;
            case SpecialType.System_Double: shape.Kind = Kind.Double; return shape;
            case SpecialType.System_Single: shape.Kind = Kind.Single; return shape;
            case SpecialType.System_Decimal: shape.Kind = Kind.Decimal; return shape;
            case SpecialType.System_String: shape.Kind = Kind.String; return shape;
        }

        if (underlying.TypeKind == TypeKind.Enum)
        {
            if (Has(underlying, "System.FlagsAttribute"))
            {
                problem = "it is a [Flags] enum, which has no single name for a value";
                return null;
            }

            shape.Kind = Kind.Enum;
            return shape;
        }

        if (underlying is IArrayTypeSymbol array)
        {
            if (array.Rank != 1)
            {
                problem = "it is an array of more than one dimension";
                return null;
            }

            shape.Kind = Kind.Array;
            shape.Element = ShapeOf(array.ElementType, ref problem);
            return shape.Element is null ? null : shape;
        }

        if (underlying is INamedTypeSymbol named)
        {
            if (Has(named, Attribute))
            {
                shape.Kind = Kind.Serializable;
                return shape;
            }

            string definition = named.OriginalDefinition.ToDisplayString();
            switch (definition)
            {
                case "System.Collections.Generic.List<T>":
                case "System.Collections.Generic.IList<T>":
                case "System.Collections.Generic.IReadOnlyList<T>":
                case "System.Collections.Generic.ICollection<T>":
                case "System.Collections.Generic.IReadOnlyCollection<T>":
                case "System.Collections.Generic.IEnumerable<T>":
                    shape.Kind = Kind.List;
                    shape.Element = ShapeOf(named.TypeArguments[0], ref problem);
                    return shape.Element is null ? null : shape;
                case "System.Collections.Generic.HashSet<T>":
                case "System.Collections.Generic.ISet<T>":
                case "System.Collections.Generic.IReadOnlySet<T>":
                    shape.Kind = Kind.Set;
                    shape.Element = ShapeOf(named.TypeArguments[0], ref problem);
                    return shape.Element is null ? null : shape;
                case "System.Collections.Generic.Dictionary<TKey, TValue>":
                case "System.Collections.Generic.IDictionary<TKey, TValue>":
                case "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>":
                    shape.Kind = Kind.Dictionary;
                    shape.Key = ShapeOf(named.TypeArguments[0], ref problem);
                    if (shape.Key is null)
                        return null;
                    if (shape.Key.Nullable || shape.Key.Kind is not (Kind.String or Kind.Enum or Kind.Signed or Kind.Unsigned))
                    {
                        problem = "a dictionary's keys are written as names, so they are text, an enum or a whole number";
                        return null;
                    }

                    shape.Element = ShapeOf(named.TypeArguments[1], ref problem);
                    return shape.Element is null ? null : shape;
            }
        }

        problem = "it is not a primitive, text, an enum, a collection of them, a [JsonSerializable] class or a type with a [JsonConverter]";
        return null;
    }

    /// <summary>A name in snake case: <c>PadClosingSound</c> is <c>pad_closing_sound</c>, <c>HUDColour</c> is <c>hud_colour</c>.</summary>
    /// <param name="name">A property's or an enum value's name as the code declares it.</param>
    private static string Snake(string name)
    {
        var snake = new StringBuilder();
        for (int index = 0; index < name.Length; index++)
        {
            char letter = name[index];
            if (char.IsUpper(letter))
            {
                bool afterWord = index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1]));
                bool endsCapitals = index > 0 && char.IsUpper(name[index - 1]) && index + 1 < name.Length && char.IsLower(name[index + 1]);
                if ((afterWord || endsCapitals) && snake.Length > 0 && snake[snake.Length - 1] != '_')
                    snake.Append('_');
                snake.Append(char.ToLowerInvariant(letter));
            }
            else
            {
                snake.Append(letter);
            }
        }

        return snake.ToString();
    }

    /// <summary>A type as generated code writes it (<see cref="TypeFormat"/>).</summary>
    /// <param name="type">Any type the generated code declares a variable of or makes one of.</param>
    private static string TypeName(ITypeSymbol type) => type.ToDisplayString(TypeFormat);

    /// <summary>Writes the generated part of <paramref name="type"/>.</summary>
    /// <param name="type">The marked class, found to have no mistake.</param>
    /// <param name="derived">Whether a class it derives from is marked too, whose members this one's part then overrides.</param>
    /// <param name="tolerant">Whether it passes over names it does not have.</param>
    /// <param name="line">Whether it is written on one line.</param>
    /// <param name="pascal">Whether its enums' values are written as the code declares them, not in snake case.</param>
    /// <param name="properties">Its properties in the order they are written, each with its name in the JSON and how its value is written.</param>
    /// <returns>The generated file's text.</returns>
    private static string Emit(INamedTypeSymbol type, bool derived, bool tolerant, bool line, bool pascal, List<(IPropertySymbol Property, string Name, Shape Shape)> properties)
    {
        var enums = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        var code = new Code();
        code.Line("// <auto-generated/> by Engine.Json.Generator from the class's [JsonSerializable].");
        code.Line("#nullable enable");
        if (!type.ContainingNamespace.IsGlobalNamespace)
            code.Line($"namespace {type.ContainingNamespace.ToDisplayString()};");
        code.Line("");

        var outers = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? outer = type; outer is not null; outer = outer.ContainingType)
            outers.Insert(0, outer);
        foreach (INamedTypeSymbol outer in outers)
        {
            // The class itself, where it derives from no serializable class, is a document (IJsonDocument).
            bool document = SymbolEqualityComparer.Default.Equals(outer, type) && !derived;
            code.Line($"partial {Keyword(outer)} {outer.Name}{(document ? " : global::Engine.Json.IJsonDocument" : "")}");
            code.Open();
        }

        bool sealedRoot = !derived && type.IsSealed;
        string hook = derived ? "protected override" : sealedRoot ? "private" : "protected virtual";

        if (!derived)
        {
            code.Line("/// <summary>This, written as JSON.</summary>");
            code.Line("public string Serialize()");
            code.Open();
            code.Line(line ? "var writer = new global::Engine.Json.JsonWriter(indented: false);" : "var writer = new global::Engine.Json.JsonWriter();");
            code.Line("WriteJson(writer);");
            code.Line("return writer.ToString();");
            code.Close();
            code.Line("");
            code.Line("/// <summary>Fills this from <paramref name=\"json\"/>, as <see cref=\"Serialize\"/> writes it.</summary>");
            code.Line("/// <exception cref=\"global::Engine.Json.JsonReadException\">The JSON is not what this is written as.</exception>");
            code.Line("public void Deserialize(string json)");
            code.Open();
            code.Line("var reader = new global::Engine.Json.JsonReader(json);");
            code.Line("ReadJson(reader);");
            code.Line("reader.End();");
            code.Close();
            code.Line("");
            code.Line("/// <summary>Writes this as a JSON object.</summary>");
            code.Line("public void WriteJson(global::Engine.Json.JsonWriter writer)");
            code.Open();
            code.Line("writer.BeginObject();");
            code.Line("WriteJsonProperties(writer);");
            code.Line("writer.EndObject();");
            code.Close();
            code.Line("");
            code.Line("/// <summary>Fills this from the JSON object the reader is at.</summary>");
            code.Line("public void ReadJson(global::Engine.Json.JsonReader reader)");
            code.Open();
            code.Line("var seen = new global::System.Collections.Generic.HashSet<string>(global::System.StringComparer.Ordinal);");
            code.Line("reader.BeginObject();");
            code.Line("while (reader.NextProperty(out string name))");
            code.Open();
            code.Line("if (ReadJsonProperty(reader, name, seen))");
            code.Line("    continue;");
            code.Line("if (!JsonTolerant)");
            code.Line("    throw reader.Unknown();");
            code.Line("reader.SkipValue();");
            code.Close();
            code.Line("CheckJsonProperties(reader, seen);");
            code.Close();
            code.Line("");
        }

        // The hooks a class that derives from this one overrides: each is documented where it is first declared.
        void Doc(string summary) => code.Line(derived ? "/// <inheritdoc/>" : $"/// <summary>{summary}</summary>");

        if (!derived || tolerant)
        {
            Doc("Whether JSON naming a property this does not have is read, its value skipped, rather than refused.");
            code.Line($"{hook} bool JsonTolerant => {(tolerant ? "true" : "false")};");
            code.Line("");
        }

        // Writing.
        Doc("Writes the properties of this, each with its name, into the object being written.");
        code.Line($"{hook} void WriteJsonProperties(global::Engine.Json.JsonWriter writer)");
        code.Open();
        if (derived)
            code.Line("base.WriteJsonProperties(writer);");
        foreach ((IPropertySymbol property, string name, Shape shape) in properties)
        {
            string access = $"this.{property.Name}";
            if (shape.Nullable)
            {
                code.Line($"if ({access} is not null)");
                code.Open();
                code.Line($"writer.Name({Literal(name)});");
                WriteValue(code, shape, shape.IsValueType ? $"{access}.Value" : access, enums, 0);
                code.Close();
            }
            else
            {
                if (!shape.IsValueType)
                    code.Line($"if ({access} is null) throw new global::System.InvalidOperationException({Literal($"{type.Name}.{property.Name} is null, but it is not nullable.")});");
                code.Line($"writer.Name({Literal(name)});");
                WriteValue(code, shape, access, enums, 0);
            }
        }

        code.Close();
        code.Line("");

        // Reading.
        Doc("Reads the property named <paramref name=\"name\"/> into this, and whether this has one so named.");
        code.Line($"{hook} bool ReadJsonProperty(global::Engine.Json.JsonReader reader, string name, global::System.Collections.Generic.HashSet<string> seen)");
        code.Open();
        code.Line("switch (name)");
        code.Open();
        foreach ((IPropertySymbol property, string name, Shape shape) in properties)
        {
            code.Line($"case {Literal(name)}:");
            code.Open();
            code.Line("if (!seen.Add(name))");
            code.Line("    throw reader.Twice();");
            string value = ReadValue(code, shape, enums, 0);
            code.Line($"this.{property.Name} = {value};");
            code.Line("return true;");
            code.Close();
        }

        code.Line("default:");
        code.Line(derived ? "    return base.ReadJsonProperty(reader, name, seen);" : "    return false;");
        code.Close();
        code.Close();
        code.Line("");

        Doc("Checks that the object read gave every property of this that is not nullable.");
        code.Line($"{hook} void CheckJsonProperties(global::Engine.Json.JsonReader reader, global::System.Collections.Generic.HashSet<string> seen)");
        code.Open();
        if (derived)
            code.Line("base.CheckJsonProperties(reader, seen);");
        foreach ((_, string name, Shape shape) in properties)
        {
            if (!shape.Nullable)
                code.Line($"if (!seen.Contains({Literal(name)})) throw reader.Missing({Literal(name)});");
        }

        code.Close();

        foreach (INamedTypeSymbol enumType in enums.Values.OrderBy(each => each.ToDisplayString(), StringComparer.Ordinal))
            EmitEnum(code, enumType, pascal);

        foreach (INamedTypeSymbol _ in outers)
            code.Close();
        return code.ToString();
    }

    /// <summary>The words a type is declared by, which each part of a partial one must repeat.</summary>
    /// <param name="type">The marked class, or a type it is declared within.</param>
    private static string Keyword(INamedTypeSymbol type) =>
        (type.IsRecord, type.TypeKind) switch
        {
            (true, TypeKind.Struct) => "record struct",
            (true, _) => "record",
            (_, TypeKind.Struct) => "struct",
            (_, TypeKind.Interface) => "interface",
            _ => "class",
        };

    /// <summary>Writes the value of <paramref name="expression"/>, which is not null.</summary>
    /// <param name="code">The code being generated, which the lines that write the value are added to.</param>
    /// <param name="shape">What the value is written as.</param>
    /// <param name="expression">The generated code that gives the value, as <c>this.Name</c> or <c>item0</c>.</param>
    /// <param name="enums">The enums written so far, which one met here joins.</param>
    /// <param name="depth">How many collections the value lies in, which its own variables are numbered by.</param>
    private static void WriteValue(Code code, Shape shape, string expression, Dictionary<string, INamedTypeSymbol> enums, int depth)
    {
        switch (shape.Kind)
        {
            case Kind.Boolean: code.Line($"writer.Boolean({expression});"); break;
            case Kind.Signed: code.Line($"writer.Number((long){expression});"); break;
            case Kind.Unsigned: code.Line($"writer.Number((ulong){expression});"); break;
            case Kind.Double:
            case Kind.Single:
            case Kind.Decimal: code.Line($"writer.Number({expression});"); break;
            case Kind.String: code.Line($"writer.String({expression});"); break;
            case Kind.Enum: code.Line($"writer.String({EnumWriter(shape.Underlying, enums)}({expression}));"); break;
            case Kind.Serializable: code.Line($"{expression}.WriteJson(writer);"); break;
            case Kind.Converter: code.Line($"{shape.Converter}.Write(writer, {expression});"); break;
            case Kind.Array:
            case Kind.List:
            case Kind.Set:
            {
                string item = $"item{depth}";
                code.Line("writer.BeginArray();");
                code.Line($"foreach (var {item} in {expression})");
                code.Open();
                WriteElement(code, shape.Element!, item, enums, depth + 1);
                code.Close();
                code.Line("writer.EndArray();");
                break;
            }

            case Kind.Dictionary:
            {
                string entry = $"entry{depth}";
                code.Line("writer.BeginObject();");
                code.Line($"foreach (var {entry} in {expression})");
                code.Open();
                code.Line($"writer.Name({KeyText(shape.Key!, $"{entry}.Key", enums)});");
                WriteElement(code, shape.Element!, $"{entry}.Value", enums, depth + 1);
                code.Close();
                code.Line("writer.EndObject();");
                break;
            }
        }
    }

    /// <summary>Writes an item of a collection, which may be null if its type is nullable.</summary>
    /// <param name="code">The code being generated, which the lines that write the item are added to.</param>
    /// <param name="shape">What the item is written as; a null of a nullable one is written as null, as its place must be kept.</param>
    /// <param name="expression">The generated code that gives the item.</param>
    /// <param name="enums">The enums written so far, which one met here joins.</param>
    /// <param name="depth">How many collections the item lies in, which its own variables are numbered by.</param>
    private static void WriteElement(Code code, Shape shape, string expression, Dictionary<string, INamedTypeSymbol> enums, int depth)
    {
        if (!shape.Nullable)
        {
            WriteValue(code, shape, expression, enums, depth);
            return;
        }

        code.Line($"if ({expression} is null)");
        code.Line("    writer.Null();");
        code.Line("else");
        code.Open();
        WriteValue(code, shape, shape.IsValueType ? $"{expression}.Value" : expression, enums, depth);
        code.Close();
    }

    /// <summary>The generated expression that gives a dictionary's key as the name it is written under.</summary>
    /// <param name="key">What the keys are: text, an enum or a whole number.</param>
    /// <param name="expression">The generated code that gives the key.</param>
    /// <param name="enums">The enums written so far, which the keys' own joins.</param>
    private static string KeyText(Shape key, string expression, Dictionary<string, INamedTypeSymbol> enums) => key.Kind switch
    {
        Kind.String => expression,
        Kind.Enum => $"{EnumWriter(key.Underlying, enums)}({expression})",
        _ => $"{expression}.ToString(global::System.Globalization.CultureInfo.InvariantCulture)",
    };

    /// <summary>Reads a value as <paramref name="shape"/> into a variable, and gives the variable's name.</summary>
    /// <param name="code">The code being generated, which the variable and the lines that fill it are added to.</param>
    /// <param name="shape">What the value is read as, and whether null is one of its values.</param>
    /// <param name="enums">The enums read so far, which one met here joins.</param>
    /// <param name="depth">How many collections the value lies in, which the variable is numbered by.</param>
    private static string ReadValue(Code code, Shape shape, Dictionary<string, INamedTypeSymbol> enums, int depth)
    {
        string result = $"value{depth}";
        code.Line($"{TypeName(shape.Type)} {result};");
        if (shape.Nullable)
        {
            code.Line($"if (reader.ReadNull())");
            code.Line($"    {result} = null;");
            code.Line("else");
            code.Open();
            code.Line($"{result} = {ReadNotNull(code, shape, enums, depth)};");
            code.Close();
        }
        else
        {
            code.Line($"{result} = {ReadNotNull(code, shape, enums, depth)};");
        }

        return result;
    }

    /// <summary>Reads a value that is not null, and gives an expression of it.</summary>
    /// <param name="code">The code being generated, which whatever must run before the expression is added to: a collection's whole reading.</param>
    /// <param name="shape">What the value is read as.</param>
    /// <param name="enums">The enums read so far, which one met here joins.</param>
    /// <param name="depth">How many collections the value lies in, which its own variables are numbered by.</param>
    private static string ReadNotNull(Code code, Shape shape, Dictionary<string, INamedTypeSymbol> enums, int depth)
    {
        string type = TypeName(shape.Underlying);
        switch (shape.Kind)
        {
            case Kind.Boolean: return "reader.ReadBoolean()";
            case Kind.Signed: return $"({type})reader.ReadInteger({type}.MinValue, {type}.MaxValue)";
            case Kind.Unsigned: return $"({type})reader.ReadUnsigned({type}.MaxValue)";
            case Kind.Double: return "reader.ReadDouble()";
            case Kind.Single: return "reader.ReadSingle()";
            case Kind.Decimal: return "reader.ReadDecimal()";
            case Kind.String: return "reader.ReadString()";
            case Kind.Enum: return $"{EnumReader(shape.Underlying, enums)}(reader, reader.ReadString())";
            case Kind.Converter: return $"{shape.Converter}.Read(reader)";
            case Kind.Serializable:
            {
                string made = $"made{depth}";
                code.Line($"var {made} = new {type}();");
                code.Line($"{made}.ReadJson(reader);");
                return made;
            }

            case Kind.Array:
            case Kind.List:
            case Kind.Set:
            {
                string items = $"items{depth}";
                string element = TypeName(shape.Element!.Type);
                string collection = shape.Kind == Kind.Set ? "HashSet" : "List";
                code.Line($"var {items} = new global::System.Collections.Generic.{collection}<{element}>();");
                code.Line("reader.BeginArray();");
                code.Line("while (reader.NextItem())");
                code.Open();
                string item = ReadValue(code, shape.Element!, enums, depth + 1);
                if (shape.Kind == Kind.Set)
                {
                    code.Line($"if (!{items}.Add({item}))");
                    code.Line("    throw reader.Twice();");
                }
                else
                {
                    code.Line($"{items}.Add({item});");
                }

                code.Close();
                return shape.Kind == Kind.Array ? $"{items}.ToArray()" : items;
            }

            case Kind.Dictionary:
            {
                string entries = $"entries{depth}";
                string keyName = $"key{depth}";
                string keyType = TypeName(shape.Key!.Type);
                code.Line($"var {entries} = new global::System.Collections.Generic.Dictionary<{keyType}, {TypeName(shape.Element!.Type)}>();");
                code.Line("reader.BeginObject();");
                code.Line($"while (reader.NextProperty(out string {keyName}Text))");
                code.Open();
                string key = shape.Key.Kind switch
                {
                    Kind.String => $"{keyName}Text",
                    Kind.Enum => $"{EnumReader(shape.Key.Underlying, enums)}(reader, {keyName}Text)",
                    _ => $"{keyType}.TryParse({keyName}Text, global::System.Globalization.NumberStyles.AllowLeadingSign, global::System.Globalization.CultureInfo.InvariantCulture, out {keyType} {keyName}Number) ? {keyName}Number : throw reader.Fail(\"is named by no whole number\")",
                };
                code.Line($"{keyType} {keyName} = {key};");
                code.Line($"if ({entries}.ContainsKey({keyName}))");
                code.Line("    throw reader.Twice();");
                string value = ReadValue(code, shape.Element!, enums, depth + 1);
                code.Line($"{entries}.Add({keyName}, {value});");
                code.Close();
                return entries;
            }
        }

        throw new InvalidOperationException(shape.Kind.ToString());
    }

    /// <summary>The name of the generated method that gives an enum's value as the name it is written by.</summary>
    /// <param name="type">The enum, which is then generated that method (<see cref="EmitEnum"/>).</param>
    /// <param name="enums">The enums met so far, which it joins.</param>
    private static string EnumWriter(ITypeSymbol type, Dictionary<string, INamedTypeSymbol> enums) => $"JsonEnumName_{Register(type, enums)}";

    /// <summary>The name of the generated method that gives an enum's value by the name it was written by.</summary>
    /// <param name="type">The enum, which is then generated that method (<see cref="EmitEnum"/>).</param>
    /// <param name="enums">The enums met so far, which it joins.</param>
    private static string EnumReader(ITypeSymbol type, Dictionary<string, INamedTypeSymbol> enums) => $"JsonEnumValue_{Register(type, enums)}";

    /// <summary>Has an enum's methods generated with the class, once however many properties use it, and gives what their names end in.</summary>
    /// <param name="type">The enum, without its nullable wrapper.</param>
    /// <param name="enums">The enums met so far, by what their methods' names end in.</param>
    private static string Register(ITypeSymbol type, Dictionary<string, INamedTypeSymbol> enums)
    {
        string key = Mangle(type);
        enums[key] = (INamedTypeSymbol)type;
        return key;
    }

    /// <summary>A type's full name with every mark that is neither letter nor digit made an underscore, so that it can end a method's name.</summary>
    /// <param name="type">The enum the method is of.</param>
    private static string Mangle(ITypeSymbol type)
    {
        var mangled = new StringBuilder();
        foreach (char letter in type.ToDisplayString())
            mangled.Append(char.IsLetterOrDigit(letter) ? letter : '_');
        return mangled.ToString();
    }

    /// <summary>The methods that write an enum's value as its name in snake case and read it back.</summary>
    /// <param name="code">The code being generated, within the class whose property is of the enum.</param>
    /// <param name="type">The enum, whose every named value can be read, and of two names for one value the first is written.</param>
    /// <param name="pascal">Whether the names are written as the code declares them instead, as the class's own are.</param>
    private static void EmitEnum(Code code, INamedTypeSymbol type, bool pascal)
    {
        Func<string, string> named = pascal ? static name => name : Snake;
        string name = TypeName(type);
        string key = Mangle(type);
        var members = type.GetMembers().OfType<IFieldSymbol>().Where(field => field.IsConst).ToList();
        var written = new HashSet<string>(StringComparer.Ordinal);
        code.Line("");
        code.Line($"private static string JsonEnumName_{key}({name} value) => value switch");
        code.Open();
        foreach (IFieldSymbol member in members)
        {
            // Two names for one value write the first.
            if (written.Add(member.ConstantValue?.ToString() ?? member.Name))
                code.Line($"{name}.{member.Name} => {Literal(named(member.Name))},");
        }

        code.Line($"_ => throw new global::System.InvalidOperationException($\"{{value}} is not a value of {type.Name} with a name.\"),");
        code.CloseWith("};");
        code.Line("");
        string names = string.Join(", ", members.Select(member => named(member.Name)));
        code.Line($"private static {name} JsonEnumValue_{key}(global::Engine.Json.JsonReader reader, string text) => text switch");
        code.Open();
        foreach (IFieldSymbol member in members)
            code.Line($"{Literal(named(member.Name))} => {name}.{member.Name},");
        code.Line($"_ => throw reader.Fail($\"is \\\"{{text}}\\\", which is not one of: {names.Replace("\"", "\\\"")}\"),");
        code.CloseWith("};");
    }

    /// <summary>Text as a string of the generated code, in quotes.</summary>
    /// <param name="text">The words themselves, of one line.</param>
    private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>Generated code, indented by its braces.</summary>
    private sealed class Code
    {
        /// <summary>The code so far, each line ended by a line feed.</summary>
        private readonly StringBuilder _text = new();

        /// <summary>How many braces are open, each of which indents a line by four spaces.</summary>
        private int _depth;

        /// <summary>Adds a line, indented as deep as the braces open; an empty one has no spaces.</summary>
        /// <param name="line">One line of code, without its indent or its end.</param>
        public void Line(string line)
        {
            if (line.Length > 0)
                _text.Append(' ', _depth * 4);
            _text.Append(line).Append('\n');
        }

        /// <summary>Opens a brace on a line of its own; what follows is a level deeper.</summary>
        public void Open()
        {
            Line("{");
            _depth++;
        }

        /// <summary>Closes the brace opened last, on a line of its own.</summary>
        public void Close() => CloseWith("}");

        /// <summary>Closes the brace opened last with more after it, as the semicolon of a switch that gives a value.</summary>
        /// <param name="close">The whole of the line: the brace and what follows it.</param>
        public void CloseWith(string close)
        {
            _depth--;
            Line(close);
        }

        /// <summary>The code written, as the generated file's text.</summary>
        public override string ToString() => _text.ToString();
    }
}
