using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Engine.Configuration.Generator;

/// <summary>
/// Makes the settings that <c>[Configuration("Page:Setting")]</c> properties read. Of every such property in the
/// project together it writes the record of each section they are kept in, with each setting once however many properties
/// read it; the body of each property, which reads its setting from the <c>Configuration</c> its class has; and the list of
/// every setting (<c>ConfiguredSettings.All</c>), which menus are made from. A setting's path says where it is shown, and
/// its key where it is kept: its class's full name and the property's, unless it is given one. A mistake is a compile
/// error, not a guess.
/// </summary>
[Generator]
public sealed partial class ConfigurationGenerator : IIncrementalGenerator
{
    /// <summary>The attribute of a property that reads a setting.</summary>
    private const string Attribute = "Engine.Configuration.ConfigurationAttribute";

    /// <summary>What a class reads its settings from: a member of this name and type, its own or one it is given by a class it is made from.</summary>
    private const string Source = "Configuration", SourceType = "Engine.Configuration.IConfiguration";

    /// <summary>Where the records are written, and how generated code names it.</summary>
    private const string Records = "Engine.Configuration.Generated", Engine = "global::Engine.Configuration";

    private static readonly DiagnosticDescriptor NotPartial = Error(
        "RCF0001", "A [Configuration] property cannot be written",
        "{0} is marked [Configuration] but is not a partial property with a plain getter, and a plain setter or none, in types that are partial");

    private static readonly DiagnosticDescriptor BadPath = Error(
        "RCF0002", "A [Configuration] path or key names no setting", "\"{0}\" is not {1}");

    private static readonly DiagnosticDescriptor Unsupported = Error(
        "RCF0003", "A [Configuration] property is of a type no setting is", "{0} is of type {1}; a setting is a bool, an int, an enum, text, one of those that may be none, or an IReadOnlyDictionary<string, string>");

    private static readonly DiagnosticDescriptor DoesNotFit = Error(
        "RCF0004", "A [Configuration] does not fit its setting", "\"{0}\": {1}");

    private static readonly DiagnosticDescriptor Differs = Error(
        "RCF0005", "Two [Configuration] properties differ on one setting", "\"{0}\" is given {1} {2} here and {3} by {4}");

    private static readonly DiagnosticDescriptor NoSource = Error(
        "RCF0006", "A class has no Configuration", "{0} reads a setting but has no member named Configuration of type IConfiguration to read it from");

    private static readonly DiagnosticDescriptor KeyUnsettled = Error(
        "RCF0007", "Where a setting is kept is not settled", "\"{0}\" {1}");

    /// <summary>How generated code writes a type: from the global namespace.</summary>
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static DiagnosticDescriptor Error(string id, string title, string message) => new(id, title, message, "Configuration", DiagnosticSeverity.Error, true);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Use> uses = context.SyntaxProvider.ForAttributeWithMetadataName(
            Attribute,
            static (node, _) => node is PropertyDeclarationSyntax,
            static (context, _) => UseOf((IPropertySymbol)context.TargetSymbol, (PropertyDeclarationSyntax)context.TargetNode, context.Attributes[0], context.SemanticModel.Compilation));
        context.RegisterSourceOutput(uses.Collect(), static (context, uses) => Write(context, uses));
        InitializeGroups(context);
    }

    /// <summary>One property that reads a setting, and what its attribute says of the setting.</summary>
    private sealed class Use
    {
        /// <summary>The setting's path, by which it is shown and two properties read one setting; and the key it is kept by where none is given.</summary>
        public string Path = "", OwnKey = "";

        /// <summary>The property, as errors name it.</summary>
        public string Property = "";

        /// <summary>The setting's type, as generated code writes it, and what it is of: a switch, a whole number, an enum, text, or a dictionary; and whether it may be none.</summary>
        public string Type = "";
        public bool IsSwitch, IsEnum, IsNumber, IsText, IsDictionary, MayBeNone;

        /// <summary>Whether the property is set too.</summary>
        public bool IsSet;

        /// <summary>What the attribute gives, each as generated code writes it, by its name: what it does not give is not here.</summary>
        public readonly SortedDictionary<string, string> Given = new(StringComparer.Ordinal);

        /// <summary>The generated file's name for the class it is in, the parts of code about it, and its own declaration up to what it reads.</summary>
        public string Holder = "", Opening = "", Closing = "", Declaration = "";

        /// <summary>Where it stands, by which errors are shown and the uses are put in one order.</summary>
        public Location At = Location.None;

        /// <summary>What is wrong with it alone; null for nothing.</summary>
        public Diagnostic? Problem;
    }

    /// <summary>What is known of one property marked, or what is wrong with it.</summary>
    private static Use UseOf(IPropertySymbol property, PropertyDeclarationSyntax syntax, AttributeData attribute, Compilation compilation)
    {
        INamedTypeSymbol holder = property.ContainingType;
        var use = new Use { Property = $"{holder.Name}.{property.Name}", At = syntax.Identifier.GetLocation() };
        Use Wrong(DiagnosticDescriptor what, params object[] about)
        {
            use.Problem = Diagnostic.Create(what, use.At, about);
            return use;
        }

        if (!syntax.Modifiers.Any(SyntaxKind.PartialKeyword) || syntax.AccessorList is not { Accessors: { Count: 1 or 2 } accessors }
            || !accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration) || (accessors.Count == 2 && !accessors[1].IsKind(SyntaxKind.SetAccessorDeclaration))
            || accessors.Any(accessor => accessor.Body is not null || accessor.ExpressionBody is not null || accessor.Modifiers.Count > 0))
            return Wrong(NotPartial, use.Property);
        use.IsSet = accessors.Count == 2;

        use.Path = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string ?? "" : "";
        string[] names = use.Path.Split(':');
        if (names.Length != 2 || !names.All(name => name.Length > 0 && name.All(char.IsLetterOrDigit)))
            return Wrong(BadPath, use.Path, "a page and a setting, as \"Graphics:Flashing\" is");
        use.OwnKey = $"{holder.ToDisplayString()}:{property.Name}";

        ITypeSymbol type = property.Type;
        use.Type = type.ToDisplayString(TypeFormat);
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped)
            (type, use.MayBeNone) = (wrapped.TypeArguments[0], true);
        else if (type.NullableAnnotation == NullableAnnotation.Annotated)
            use.MayBeNone = true;
        use.IsEnum = type.TypeKind == TypeKind.Enum;
        use.IsNumber = type.SpecialType == SpecialType.System_Int32;
        use.IsText = type.SpecialType == SpecialType.System_String;
        use.IsSwitch = type.SpecialType == SpecialType.System_Boolean;
        use.IsDictionary = !use.MayBeNone && use.Type == "global::System.Collections.Generic.IReadOnlyDictionary<string, string>";
        if (!use.IsEnum && !use.IsNumber && !use.IsText && !use.IsSwitch && !use.IsDictionary)
            return Wrong(Unsupported, use.Property, property.Type.ToDisplayString());

        foreach (KeyValuePair<string, TypedConstant> given in attribute.NamedArguments)
        {
            if (given.Key == "Key")
            {
                string key = given.Value.Value as string ?? "";
                if (key.Split(':') is not { Length: > 1 } parts || parts.Any(string.IsNullOrWhiteSpace))
                    return Wrong(BadPath, key, "a section and a setting, as \"DisplaySettings:Flashing\" is");
                use.Given[given.Key] = key;
                continue;
            }

            if (given.Key == "Choices")
            {
                if ((!use.IsNumber && !use.IsText) || use.MayBeNone)
                    return Wrong(DoesNotFit, use.Path, "Choices are a whole number's or text's alone, and one that is never none");
                if (given.Value.IsNull || given.Value.Values.Length == 0 || given.Value.Values.Any(each => !SymbolEqualityComparer.Default.Equals(each.Type, type)))
                    return Wrong(DoesNotFit, use.Path, $"its Choices are not each a {type.ToDisplayString()}");
                use.Given[given.Key] = string.Join(", ", given.Value.Values.Select(each => Literal(each.Value)));
                continue;
            }

            if (given.Key != "Default")
            {
                if (!use.IsNumber || use.MayBeNone)
                    return Wrong(DoesNotFit, use.Path, $"{given.Key} is a whole number's alone");
                use.Given[given.Key] = Convert.ToString(given.Value.Value, CultureInfo.InvariantCulture)!;
                continue;
            }

            if (!SymbolEqualityComparer.Default.Equals(given.Value.Type, type))
                return Wrong(DoesNotFit, use.Path, $"its Default is no {type.ToDisplayString()}");
            use.Given[given.Key] = use.IsEnum ? $"({type.ToDisplayString(TypeFormat)})({Literal(given.Value.Value)})" : Literal(given.Value.Value);
        }

        if (!HasSource(holder, compilation))
            return Wrong(NoSource, holder.Name);

        var opening = new StringBuilder();
        var closing = new StringBuilder();
        if (!holder.ContainingNamespace.IsGlobalNamespace)
        {
            opening.Append("namespace ").AppendLine(holder.ContainingNamespace.ToDisplayString()).AppendLine("{");
            closing.AppendLine("}");
        }

        foreach (TypeDeclarationSyntax outer in syntax.Ancestors().OfType<TypeDeclarationSyntax>().Reverse())
        {
            if (!outer.Modifiers.Any(SyntaxKind.PartialKeyword))
                return Wrong(NotPartial, use.Property);
            string kind = outer is RecordDeclarationSyntax { ClassOrStructKeyword.ValueText: { Length: > 0 } of } ? $"record {of}" : outer.Keyword.ValueText;
            opening.AppendLine($"partial {kind} {outer.Identifier.Text}{outer.TypeParameterList}").AppendLine("{");
            closing.AppendLine("}");
        }

        use.Holder = holder.ToDisplayString().Replace('<', '_').Replace('>', '_').Replace(',', '_').Replace(" ", "");
        (use.Opening, use.Closing) = (opening.ToString(), closing.ToString());
        use.Declaration = $"{string.Join(" ", syntax.Modifiers.Select(modifier => modifier.Text))} {use.Type} {syntax.Identifier.Text}";
        return use;
    }

    /// <summary>A constant of an attribute as code writes it: true or false, a number, or text.</summary>
    private static string Literal(object? value) => value switch
    {
        bool on => on ? "true" : "false",
        string text => SymbolDisplay.FormatLiteral(text, true),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };

    /// <summary>Whether a class has the configuration its settings are read from: its own, or one of a class it is made from that it can reach.</summary>
    private static bool HasSource(INamedTypeSymbol holder, Compilation compilation)
    {
        for (INamedTypeSymbol? at = holder; at is not null; at = at.BaseType)
        {
            foreach (ISymbol member in at.GetMembers(Source))
            {
                ITypeSymbol? type = (member as IPropertySymbol)?.Type ?? (member as IFieldSymbol)?.Type;
                if (type is not null && compilation.IsSymbolAccessibleWithin(member, holder)
                    && (type.ToDisplayString() == SourceType || type.AllInterfaces.Any(each => each.ToDisplayString() == SourceType)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>One setting, as all the properties that read it say it is.</summary>
    private sealed class Setting(Use first)
    {
        /// <summary>The first property that reads it, which gives its path and its type.</summary>
        public Use First { get; } = first;

        /// <summary>What is given of it, and by which property first, by name.</summary>
        public Dictionary<string, (string Value, Use By)> Given { get; } = new(StringComparer.Ordinal);

        /// <summary>Whether it is one of a few choices given, and whether it is a whole number between two ends.</summary>
        public bool HasChoices => Given.ContainsKey("Choices");

        /// <inheritdoc cref="HasChoices"/>
        public bool IsLevel => First is { IsNumber: true, MayBeNone: false } && !HasChoices;

        /// <summary>What it is until it is set, as generated code writes it.</summary>
        public string Default => Of("Default", IsLevel ? Of("Min", "0") : First.IsDictionary ? "new global::System.Collections.Generic.Dictionary<string, string>()" : First.IsNumber && !First.MayBeNone ? "0" : "default");

        /// <summary>How many properties read it.</summary>
        public int Readers { get; set; }

        /// <summary>The key it is kept by: the one given, or that of the one property that reads it.</summary>
        public string Key => Of("Key", First.OwnKey);

        /// <summary>The section it is kept in, all of its key but the last name, and that name.</summary>
        public string Section => Key.Substring(0, Key.LastIndexOf(':'));

        /// <inheritdoc cref="Section"/>
        public string KeptAs => Key.Substring(Key.LastIndexOf(':') + 1);

        /// <summary>The record of its section, as generated code names it.</summary>
        public string Record => $"global::{Records}.{RecordOf(Section)}";

        /// <summary>What is given of it as <paramref name="name"/>, or <paramref name="otherwise"/>.</summary>
        public string Of(string name, string otherwise) => Given.TryGetValue(name, out (string Value, Use By) given) ? given.Value : otherwise;
    }

    /// <summary>The name of the record of <paramref name="section"/>: its own, with what no name in code can have as an underscore.</summary>
    private static string RecordOf(string section) => new([.. section.Replace("_", "__").Select(each => SyntaxFacts.IsIdentifierPartCharacter(each) ? each : '_')]);

    /// <summary>Writes the records, the properties and the list of the settings; or, where anything is wrong, only the errors of it all.</summary>
    private static void Write(SourceProductionContext context, ImmutableArray<Use> uses)
    {
        bool failed = false;
        void Report(Diagnostic problem)
        {
            context.ReportDiagnostic(problem);
            failed = true;
        }

        var settings = new SortedDictionary<string, Setting>(StringComparer.Ordinal);
        foreach (Use use in uses.OrderBy(use => use.At.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(use => use.At.SourceSpan.Start))
        {
            if (use.Problem is not null)
            {
                Report(use.Problem);
                continue;
            }

            if (!settings.TryGetValue(use.Path, out Setting? setting))
                settings[use.Path] = setting = new Setting(use);
            else if (setting.First.Type != use.Type)
                Report(Diagnostic.Create(Differs, use.At, use.Path, "the type", use.Type, setting.First.Type, setting.First.Property));

            setting.Readers++;
            foreach (KeyValuePair<string, string> given in use.Given)
            {
                if (!setting.Given.TryGetValue(given.Key, out (string Value, Use By) held))
                    setting.Given[given.Key] = (given.Value, use);
                else if (held.Value != given.Value)
                    Report(Diagnostic.Create(Differs, use.At, use.Path, given.Key, given.Value, held.Value, held.By.Property));
            }
        }

        foreach (Setting setting in settings.Values.Where(setting => setting.First is { IsText: true, MayBeNone: false } && !setting.Given.ContainsKey("Default")))
            Report(Diagnostic.Create(DoesNotFit, setting.First.At, setting.First.Path, "text that is never none needs its Default"));
        foreach (Setting setting in settings.Values.Where(setting => setting.HasChoices && !$", {setting.Of("Choices", "")}, ".Contains($", {setting.Default}, ")))
            Report(Diagnostic.Create(DoesNotFit, setting.First.At, setting.First.Path, "its Default is none of its Choices"));
        foreach (Setting setting in settings.Values.Where(setting => setting.IsLevel))
        {
            int Number(string name) => int.Parse(setting.Of(name, "0"), CultureInfo.InvariantCulture);
            string? wrong = !setting.Given.ContainsKey("Max") || !setting.Given.ContainsKey("Step") ? "a whole number needs its Max and its Step, or its Choices, given by one property that reads it"
                : Number("Max") <= Number("Min") ? "its Max is no more than its Min"
                : Number("Step") <= 0 ? "its Step is not above 0"
                : setting.Given.ContainsKey("Default") && (Number("Default") < Number("Min") || Number("Default") > Number("Max")) ? "its Default is not between its Min and its Max"
                : null;
            if (wrong is not null)
                Report(Diagnostic.Create(DoesNotFit, setting.First.At, setting.First.Path, wrong));
        }

        // A setting several properties read is kept by the name of none of them, as any could be moved: one gives its key.
        foreach (Setting setting in settings.Values.Where(setting => setting.Readers > 1 && !setting.Given.ContainsKey("Key")))
            Report(Diagnostic.Create(KeyUnsettled, setting.First.At, setting.First.Path, "is read by more than one property, and none gives its Key"));
        foreach (IGrouping<string, Setting> kept in settings.Values.GroupBy(setting => setting.Key, StringComparer.Ordinal))
        {
            foreach (Setting setting in kept.Skip(1))
                Report(Diagnostic.Create(KeyUnsettled, setting.First.At, setting.First.Path, $"is kept by the key \"{kept.Key}\", which \"{kept.First().First.Path}\" is kept by"));
        }

        if (failed)
            return;

        context.AddSource("ConfigurationRecords.g.cs", RecordsOf(settings.Values));
        context.AddSource("ConfiguredSettings.g.cs", ListOf(settings.Values));
        foreach (IGrouping<string, Use> holder in uses.GroupBy(use => use.Holder, StringComparer.Ordinal))
        {
            var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
            foreach (IGrouping<string, Use> part in holder.GroupBy(use => use.Opening, StringComparer.Ordinal))
            {
                source.Append(part.Key);
                foreach (Use use in part)
                {
                    Setting read = settings[use.Path];
                    source.AppendLine($"{use.Declaration} {{ get => {Engine}.ConfigurationBinder.Get<{read.Record}>({Source}).{read.KeptAs};"
                        + (use.IsSet ? $" set => {Engine}.ConfigurationBinder.Update<{read.Record}>({Source}, group => group with {{ {read.KeptAs} = value }});" : "") + " }");
                }

                source.Append(part.First().Closing);
            }

            context.AddSource($"{holder.Key}.Configuration.g.cs", source.ToString());
        }
    }

    /// <summary>The record of each section, each setting with its default, a whole number kept between its ends.</summary>
    private static string RecordsOf(IEnumerable<Setting> settings)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n").AppendLine($"namespace {Records};");
        foreach (IGrouping<string, Setting> section in settings.GroupBy(setting => setting.Section, StringComparer.Ordinal))
        {
            source.AppendLine().AppendLine($"[{Engine}.ConfigurationSection({SymbolDisplay.FormatLiteral(section.Key, true)})]");
            source.AppendLine($"internal sealed record {RecordOf(section.Key)} : {Engine}.ISettingsGroup<{RecordOf(section.Key)}>").AppendLine("{");
            foreach (Setting setting in section)
            {
                Use use = setting.First;
                string init = setting.IsLevel ? $"init => field = global::System.Math.Clamp(value, {setting.Of("Min", "0")}, {setting.Of("Max", "0")});"
                    : setting.HasChoices ? $"init => field = global::Engine.Shared.Choices.Of(value, {setting.KeptAs}Choices, \"{setting.KeptAs}\");"
                    : "init;";
                if (setting.HasChoices)
                    source.AppendLine($"    private static readonly {use.Type}[] {setting.KeptAs}Choices = [{setting.Of("Choices", "")}];");
                source.AppendLine($"    public {use.Type} {setting.KeptAs} {{ get; {init} }} = {setting.Default};");
            }

            source.AppendLine();
            source.Append(GroupMembers(RecordOf(section.Key), section.Key, section.Select(GroupSettingOf)));
            source.AppendLine("}");
        }

        return source.ToString();
    }

    /// <summary>A setting of a generated record as the group's members read and write it.</summary>
    private static GroupSetting GroupSettingOf(Setting setting)
    {
        Use use = setting.First;
        Kind kind = use.IsDictionary ? Kind.Values : use.IsEnum ? Kind.Choice : use.IsNumber ? Kind.Whole : use.IsText ? Kind.Text : Kind.Flag;
        return new GroupSetting(setting.KeptAs, kind, use.IsEnum ? use.Type.TrimEnd('?') : "");
    }

    /// <summary>The list of the settings that have a row of their own kind, each with how it is read and written, and the reading of every group.</summary>
    private static string ListOf(IEnumerable<Setting> settings)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        source.AppendLine("namespace Engine.Configuration;").AppendLine();
        source.AppendLine("public static partial class ConfiguredSettings").AppendLine("{");
        source.AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<ConfiguredSetting> Listed =").AppendLine("    [");
        foreach (Setting setting in settings.Where(setting => setting.HasChoices || (!setting.First.MayBeNone && setting.First is { IsText: false, IsDictionary: false })))
        {
            Use use = setting.First;
            string read = $"static from => ConfigurationBinder.Get<{setting.Record}>(from).{setting.KeptAs}";
            string Written(string value) => $"static (to, value) => ConfigurationBinder.Update<{setting.Record}>(to, group => group with {{ {setting.KeptAs} = {value} }})";
            string path = SymbolDisplay.FormatLiteral(use.Path, true);
            source.AppendLine("        " + (setting.HasChoices && use.IsNumber
                ? $"new ChoiceSetting({path}, {read}.ToString(global::System.Globalization.CultureInfo.InvariantCulture), {Written("int.Parse(value, global::System.Globalization.CultureInfo.InvariantCulture)")}, [{string.Join(", ", setting.Of("Choices", "").Split([", "], StringSplitOptions.None).Select(each => $"\"{each}\""))}]),"
                : setting.HasChoices
                ? $"new ChoiceSetting({path}, {read}, {Written("value")}, [{setting.Of("Choices", "")}]),"
                : use.IsNumber
                ? $"new LevelSetting({path}, {read}, {Written("value")}, {setting.Of("Min", "0")}, {setting.Of("Max", "0")}, {setting.Of("Step", "0")}),"
                : use.IsEnum
                    ? $"new ChoiceSetting({path}, {read}.ToString(), {Written($"global::System.Enum.Parse<{use.Type}>(value)")}, global::System.Enum.GetNames<{use.Type}>()),"
                    : $"new SwitchSetting({path}, {read}, {Written("value")}),"));
        }

        source.AppendLine("    ];").AppendLine();
        source.AppendLine("    public static partial global::System.Collections.Generic.IReadOnlyList<ConfiguredSetting> All => Listed;").AppendLine();
        source.AppendLine("    public static partial void ReadAll(IConfiguration configuration)").AppendLine("    {");
        foreach (string record in settings.Select(setting => setting.Record).Distinct(StringComparer.Ordinal))
            source.AppendLine($"        _ = ConfigurationBinder.Get<{record}>(configuration);");
        source.AppendLine("    }").AppendLine();
        source.AppendLine("    internal static partial string ValueKeptAt(IConfiguration configuration, string key) => key switch").AppendLine("    {");
        foreach (Setting setting in settings.Where(setting => !setting.First.IsDictionary))
            source.AppendLine($"        {SymbolDisplay.FormatLiteral(setting.Key, true)} => ConfigurationBinder.Written(ConfigurationBinder.Get<{setting.Record}>(configuration).{setting.KeptAs}) ?? \"\",");
        source.AppendLine("        _ => throw new global::System.Collections.Generic.KeyNotFoundException($\"No setting is kept by \\\"{key}\\\".\"),");
        source.AppendLine("    };").AppendLine("}");
        return source.ToString();
    }
}
