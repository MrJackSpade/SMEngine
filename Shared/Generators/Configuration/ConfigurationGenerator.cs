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
/// Makes the settings that <c>[Configuration("Category:Setting")]</c> properties read. Of every such property in the
/// project together it writes the record of each section they are kept in, with each setting once however many properties
/// read it; the body of each property, which reads its setting from the <c>Configuration</c> its class has; and the list of
/// every setting with its places (<c>ConfiguredSettings.All</c>) and of the places <c>[ConfigurationCategory]</c>s give the
/// categories (<c>ConfiguredSettings.Categories</c>), which menus are made from; and the list of the classes that make rows,
/// each that makes a setting's (<c>[SettingRows]</c>) and each placed row's (<c>[ConfigurationRow]</c>), each made with <c>new</c>
/// (<c>Engine.Ui.SettingsRowClasses</c>). A setting's path says where it is shown, and
/// its key where it is kept: its class's full name and the property's, unless it is given one. A mistake is a compile
/// error, not a guess.
/// </summary>
[Generator]
public sealed partial class ConfigurationGenerator : IIncrementalGenerator
{
    /// <summary>The attribute of a property that reads a setting.</summary>
    private const string Attribute = "Engine.Configuration.ConfigurationAttribute";

    /// <summary>The attribute that places a category of settings.</summary>
    private const string CategoryAttribute = "Engine.Configuration.ConfigurationCategoryAttribute";

    /// <summary>The attribute that places a row that is no setting.</summary>
    private const string RowAttribute = "Engine.Configuration.ConfigurationRowAttribute";

    /// <summary>The attribute, on a class that makes rows, that says whose setting's rows it makes.</summary>
    private const string SettingRowsAttribute = "Engine.Configuration.SettingRowsAttribute";

    /// <summary>What a class that makes rows is.</summary>
    private const string RowsInterface = "Engine.Ui.ISettingsRows";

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

    private static readonly DiagnosticDescriptor CategoryWrong = Error(
        "RCF0009", "A [ConfigurationCategory] is wrong", "\"{0}\": {1}");

    private static readonly DiagnosticDescriptor RowWrong = Error(
        "RCF0010", "A [ConfigurationRow] is wrong", "\"{0}\": {1}");

    private static readonly DiagnosticDescriptor SettingRowsWrong = Error(
        "RCF0011", "A [SettingRows] is wrong", "\"{0}\": {1}");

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
            static (context, _) => UseOf((IPropertySymbol)context.TargetSymbol, (PropertyDeclarationSyntax)context.TargetNode, context.Attributes, context.SemanticModel.Compilation));
        IncrementalValuesProvider<CategoryUse> categories = context.SyntaxProvider.ForAttributeWithMetadataName(
            CategoryAttribute,
            static (node, _) => node is TypeDeclarationSyntax,
            static (context, _) => CategoriesOf(context.Attributes, context.TargetNode)).SelectMany(static (each, _) => each);
        IncrementalValuesProvider<RowUse> rows = context.SyntaxProvider.ForAttributeWithMetadataName(
            RowAttribute,
            static (node, _) => node is TypeDeclarationSyntax,
            static (context, _) => RowsOf(context.Attributes, context.TargetSymbol, context.TargetNode)).SelectMany(static (each, _) => each);
        IncrementalValuesProvider<SettingRowsUse> settingRows = context.SyntaxProvider.ForAttributeWithMetadataName(
            SettingRowsAttribute,
            static (node, _) => node is TypeDeclarationSyntax,
            static (context, _) => SettingRowsOf(context.Attributes, context.TargetSymbol, context.TargetNode)).SelectMany(static (each, _) => each);
        context.RegisterSourceOutput(uses.Collect().Combine(categories.Collect()).Combine(rows.Collect()).Combine(settingRows.Collect()),
            static (context, all) => Write(context, all.Left.Left.Left, all.Left.Left.Right, all.Left.Right, all.Right));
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

        /// <summary>Its places in the layouts its other attributes name, by the layout.</summary>
        public readonly SortedDictionary<string, Place> Elsewhere = new(StringComparer.Ordinal);

        /// <summary>The generated file's name for the class it is in, the parts of code about it, and its own declaration up to what it reads.</summary>
        public string Holder = "", Opening = "", Closing = "", Declaration = "";

        /// <summary>Where it stands, by which errors are shown and the uses are put in one order.</summary>
        public Location At = Location.None;

        /// <summary>What is wrong with it alone; null for nothing.</summary>
        public Diagnostic? Problem;
    }

    /// <summary>A setting's place in a layout, as generated code makes it.</summary>
    /// <param name="layout">The layout's name.</param>
    /// <param name="category">The category's name.</param>
    /// <param name="order">Where it stands among the category's rows, as code writes it.</param>
    /// <param name="group">The name of its group's words as code writes it, or null.</param>
    /// <param name="sub">Whether it is a sub-item, as code writes it.</param>
    private sealed class Place(string layout, string category, string order, string group, string sub)
    {
        /// <summary>The layout's name.</summary>
        public string Layout { get; } = layout;

        /// <summary>The place as generated code makes it.</summary>
        public string Made { get; } = $"new SettingPlace({Literal(layout)}, {Literal(category)}, {order}, {group}, {sub})";

        /// <summary>What two places that are the same have the same of.</summary>
        public string Same => Made;
    }

    /// <summary>
    /// What is wrong with <paramref name="type"/> as a class that makes rows (<c>Engine.Ui.ISettingsRows</c>), which the
    /// generated code makes with <c>new</c>; null for nothing.
    /// </summary>
    private static string? RowClassWrong(ITypeSymbol? type) =>
        type is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } named ? "names no class that can be made"
        : !named.AllInterfaces.Any(each => each.ToDisplayString() == RowsInterface) ? $"names {named.ToDisplayString()}, which makes no rows: it is no {RowsInterface}"
        : !named.InstanceConstructors.Any(each => each.Parameters.Length == 0 && each.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
            ? $"names {named.ToDisplayString()}, which has no constructor that takes nothing"
        : null;

    /// <summary>Whether <paramref name="name"/> is a category's or a setting's name: letters and digits, at least one.</summary>
    private static bool IsName(string? name) => name is { Length: > 0 } && name.All(char.IsLetterOrDigit);

    /// <summary>What is known of one property marked, or what is wrong with it.</summary>
    private static Use UseOf(IPropertySymbol property, PropertyDeclarationSyntax syntax, ImmutableArray<AttributeData> attributes, Compilation compilation)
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

        AttributeData[] own = [.. attributes.Where(each => !each.NamedArguments.Any(given => given.Key == "Layout"))];
        if (own.Length != 1)
            return Wrong(DoesNotFit, use.Property, own.Length == 0 ? "it has no [Configuration] of its own, without a Layout" : "it has more than one [Configuration] without a Layout");
        AttributeData attribute = own[0];
        use.Path = PathOf(attribute);
        string[] names = use.Path.Split(':');
        if (names.Length != 2 || !names.All(IsName))
            return Wrong(BadPath, use.Path, "a category and a setting, as \"Graphics:Flashing\" is");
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

            if (given.Key == "Order")
            {
                use.Given[given.Key] = Convert.ToString(given.Value.Value, CultureInfo.InvariantCulture)!;
                continue;
            }

            if (given.Key == "Group")
            {
                if (given.Value.Value is not string { Length: > 0 } group)
                    return Wrong(DoesNotFit, use.Path, "its Group names no words");
                use.Given[given.Key] = Literal(group);
                continue;
            }

            if (given.Key is "Sub" or "Unlisted")
            {
                use.Given[given.Key] = Literal(given.Value.Value);
                continue;
            }

            if (given.Key is "ChangesPlay" or "Inverted")
            {
                if (!use.IsSwitch || use.MayBeNone)
                    return Wrong(DoesNotFit, use.Path, $"{given.Key} is a switch's alone");
                if (given.Key == "Inverted" && given.Value.Value is true && !(names[1].Length > 2 && names[1].StartsWith("No", StringComparison.Ordinal) && char.IsUpper(names[1][2])))
                    return Wrong(DoesNotFit, use.Path, "an Inverted setting is named for what it leaves out, with No first, as \"Gameplay:NoItemFanfare\" is");
                use.Given[given.Key] = Literal(given.Value.Value);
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

        foreach (AttributeData elsewhere in attributes.Where(each => !ReferenceEquals(each, attribute)))
        {
            string path = PathOf(elsewhere);
            string[] parts = path.Split(':');
            if (parts.Length != 2 || !parts.All(IsName))
                return Wrong(BadPath, path, "a category and a setting, as \"Graphics:Flashing\" is");
            if (parts[1] != names[1])
                return Wrong(DoesNotFit, use.Path, $"its place in a layout, \"{path}\", is not named as the setting is");
            string layout = "", order = "0", group = "null", sub = "false";
            foreach (KeyValuePair<string, TypedConstant> given in elsewhere.NamedArguments)
            {
                switch (given.Key)
                {
                    case "Layout" when given.Value.Value is string { Length: > 0 } named:
                        layout = named;
                        break;
                    case "Order":
                        order = Convert.ToString(given.Value.Value, CultureInfo.InvariantCulture)!;
                        break;
                    case "Group" when given.Value.Value is string { Length: > 0 } words:
                        group = Literal(words);
                        break;
                    case "Sub":
                        sub = Literal(given.Value.Value);
                        break;
                    default:
                        return Wrong(DoesNotFit, use.Path, $"its place in a layout gives {given.Key} as it may not: a place gives a Layout that is a name, and its Order, its Group and its Sub alone");
                }
            }

            if (use.Elsewhere.ContainsKey(layout))
                return Wrong(DoesNotFit, use.Path, $"it is placed in the layout \"{layout}\" twice");
            use.Elsewhere[layout] = new Place(layout, parts[0], order, group, sub);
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

    /// <summary>The path an attribute gives first.</summary>
    private static string PathOf(AttributeData attribute) => attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string ?? "" : "";

    /// <summary>One place a <c>[ConfigurationCategory]</c> gives a category, each part as generated code writes it, or what is wrong with it.</summary>
    private sealed class CategoryUse
    {
        /// <summary>The category's name, and the layout it is the place in, empty for every layout.</summary>
        public string Name = "", Layout = "";

        /// <summary>The rest of what it gives, as generated code writes it.</summary>
        public string Within = "null", Order = "0", Group = "null", Sub = "false", Grouped = "false";

        /// <summary>How it dresses the category's page, as generated code writes it; given on a place for every layout alone.</summary>
        public string ShowsInRoom = "false", Values = "null", NamesRoom = "false", ModTab = "null", ShownAlone = "false";

        /// <summary>The name a mod gives the tab this category's page is, as given; null for none.</summary>
        public string? ModTabName;

        /// <summary>Whether it gives anything of the page's dress.</summary>
        public bool Dresses;

        /// <summary>The category it is opened from, as it is named; null for a first page.</summary>
        public string? WithinName;

        /// <summary>Where it stands, by which errors are shown.</summary>
        public Location At = Location.None;

        /// <summary>What is wrong with it alone; null for nothing.</summary>
        public Diagnostic? Problem;
    }

    /// <summary>What each <c>[ConfigurationCategory]</c> on a class gives, or what is wrong with it.</summary>
    private static ImmutableArray<CategoryUse> CategoriesOf(ImmutableArray<AttributeData> attributes, SyntaxNode node)
    {
        ImmutableArray<CategoryUse>.Builder all = ImmutableArray.CreateBuilder<CategoryUse>();
        foreach (AttributeData attribute in attributes)
        {
            var use = new CategoryUse { Name = PathOf(attribute), At = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? node.GetLocation() };
            all.Add(use);
            void Wrong(string what) => use.Problem ??= Diagnostic.Create(CategoryWrong, use.At, use.Name, what);
            if (!IsName(use.Name))
                Wrong("a category's name is letters and digits");
            foreach (KeyValuePair<string, TypedConstant> given in attribute.NamedArguments)
            {
                switch (given.Key)
                {
                    case "Layout" when given.Value.Value is string { Length: > 0 } layout:
                        use.Layout = layout;
                        break;
                    case "Within" when IsName(given.Value.Value as string):
                        use.WithinName = (string)given.Value.Value!;
                        use.Within = Literal(use.WithinName);
                        break;
                    case "Order":
                        use.Order = Convert.ToString(given.Value.Value, CultureInfo.InvariantCulture)!;
                        break;
                    case "Group" when given.Value.Value is string { Length: > 0 } group:
                        use.Group = Literal(group);
                        break;
                    case "Sub":
                        use.Sub = Literal(given.Value.Value);
                        break;
                    case "Grouped":
                        use.Grouped = Literal(given.Value.Value);
                        break;
                    case "ShowsInRoom":
                        (use.ShowsInRoom, use.Dresses) = (Literal(given.Value.Value), true);
                        break;
                    case "NamesRoom":
                        (use.NamesRoom, use.Dresses) = (Literal(given.Value.Value), true);
                        break;
                    case "ShownAlone":
                        (use.ShownAlone, use.Dresses) = (Literal(given.Value.Value), true);
                        break;
                    case "Values" when given.Value.Value is string { Length: > 0 } values:
                        (use.Values, use.Dresses) = (Literal(values), true);
                        break;
                    case "ModTab" when given.Value.Value is string { Length: > 0 } tab:
                        (use.ModTab, use.ModTabName, use.Dresses) = (Literal(tab), tab, true);
                        break;
                    default:
                        Wrong($"its {given.Key} is not one a category is given");
                        break;
                }
            }

            if (use.Dresses && use.Layout.Length > 0)
                Wrong($"its place in the layout \"{use.Layout}\" dresses its page, which its place for every layout alone does, in every layout");
        }

        return all.ToImmutable();
    }

    /// <summary>One place a <c>[ConfigurationRow]</c> gives a row, each part as generated code writes it, or what is wrong with it.</summary>
    private sealed class RowUse
    {
        /// <summary>The row's path, and the layout it is the place in, empty for every layout.</summary>
        public string Path = "", Layout = "";

        /// <summary>The category it stands in, its order, its group and whether it is a sub-item, as generated code writes them.</summary>
        public string Category = "", Order = "0", Group = "null", Sub = "false";

        /// <summary>The class that makes it, as generated code writes it.</summary>
        public string Class = "";

        /// <summary>Where it stands, by which errors are shown.</summary>
        public Location At = Location.None;

        /// <summary>What is wrong with it alone; null for nothing.</summary>
        public Diagnostic? Problem;
    }

    /// <summary>What each <c>[ConfigurationRow]</c> on a class gives, or what is wrong with it.</summary>
    private static ImmutableArray<RowUse> RowsOf(ImmutableArray<AttributeData> attributes, ISymbol symbol, SyntaxNode node)
    {
        ImmutableArray<RowUse>.Builder all = ImmutableArray.CreateBuilder<RowUse>();
        foreach (AttributeData attribute in attributes)
        {
            var use = new RowUse { Path = PathOf(attribute), At = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? node.GetLocation() };
            all.Add(use);
            void Wrong(string what) => use.Problem ??= Diagnostic.Create(RowWrong, use.At, use.Path, what);
            string[] parts = use.Path.Split(':');
            if (parts.Length != 2 || !parts.All(IsName))
                Wrong("a row's path is a category and its name, as \"Gamepad:Advanced\" is");
            else
                use.Category = Literal(parts[0]);
            if (RowClassWrong(symbol as ITypeSymbol) is { } wrongClass)
                Wrong($"it is on a class that {wrongClass.Substring("names ".Length)}");
            else
                use.Class = ((ITypeSymbol)symbol).ToDisplayString(TypeFormat);
            foreach (KeyValuePair<string, TypedConstant> given in attribute.NamedArguments)
            {
                switch (given.Key)
                {
                    case "Layout" when given.Value.Value is string { Length: > 0 } layout:
                        use.Layout = layout;
                        break;
                    case "Order":
                        use.Order = Convert.ToString(given.Value.Value, CultureInfo.InvariantCulture)!;
                        break;
                    case "Group" when given.Value.Value is string { Length: > 0 } group:
                        use.Group = Literal(group);
                        break;
                    case "Sub":
                        use.Sub = Literal(given.Value.Value);
                        break;
                    default:
                        Wrong($"its {given.Key} is not one a row is given");
                        break;
                }
            }
        }

        return all.ToImmutable();
    }

    /// <summary>One <c>[SettingRows]</c>: the setting whose rows a class makes, in a layout or every one, or what is wrong with it.</summary>
    private sealed class SettingRowsUse
    {
        /// <summary>The setting's path, and the layout, empty for every layout that names none of its own.</summary>
        public string Path = "", Layout = "";

        /// <summary>The class that makes the rows, as generated code writes it.</summary>
        public string Class = "";

        /// <summary>Where it stands, by which errors are shown.</summary>
        public Location At = Location.None;

        /// <summary>What is wrong with it alone; null for nothing.</summary>
        public Diagnostic? Problem;
    }

    /// <summary>What each <c>[SettingRows]</c> on a class gives, or what is wrong with it.</summary>
    private static ImmutableArray<SettingRowsUse> SettingRowsOf(ImmutableArray<AttributeData> attributes, ISymbol symbol, SyntaxNode node)
    {
        ImmutableArray<SettingRowsUse>.Builder all = ImmutableArray.CreateBuilder<SettingRowsUse>();
        foreach (AttributeData attribute in attributes)
        {
            var use = new SettingRowsUse { Path = PathOf(attribute), At = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? node.GetLocation() };
            all.Add(use);
            if (RowClassWrong(symbol as ITypeSymbol) is { } wrongClass)
                use.Problem = Diagnostic.Create(SettingRowsWrong, use.At, use.Path, $"it is on a class that {wrongClass.Substring("names ".Length)}");
            else
                use.Class = ((ITypeSymbol)symbol).ToDisplayString(TypeFormat);
            foreach (KeyValuePair<string, TypedConstant> given in attribute.NamedArguments)
            {
                if (given.Key == "Layout" && given.Value.Value is string { Length: > 0 } layout)
                    use.Layout = layout;
                else if (given.Key != "Layout")
                    use.Problem ??= Diagnostic.Create(SettingRowsWrong, use.At, use.Path, $"its {given.Key} is not one a setting's rows are given");
            }
        }

        return all.ToImmutable();
    }

    /// <summary>
    /// What is wrong with the places the categories are given, reported: a category placed twice in one layout, or one that is
    /// opened, through others, from itself in some layout. Whether anything was.
    /// </summary>
    private static bool CategoriesWrong(ImmutableArray<CategoryUse> categories, Action<Diagnostic> report)
    {
        bool wrong = false;
        foreach (CategoryUse category in categories.Where(category => category.Problem is not null))
        {
            report(category.Problem!);
            wrong = true;
        }

        foreach (IGrouping<(string Name, string Layout), CategoryUse> twice in categories.GroupBy(category => (category.Name, category.Layout)).Where(alike => alike.Count() > 1))
        {
            foreach (CategoryUse category in twice.Skip(1))
                report(Diagnostic.Create(CategoryWrong, category.At, category.Name, $"it is placed twice{(category.Layout.Length > 0 ? $" in the layout \"{category.Layout}\"" : "")}"));
            wrong = true;
        }

        foreach (IGrouping<string, CategoryUse> shared in categories.Where(category => category.ModTabName is not null).GroupBy(category => category.ModTabName!, StringComparer.Ordinal).Where(alike => alike.Count() > 1))
        {
            foreach (CategoryUse category in shared.Skip(1))
                report(Diagnostic.Create(CategoryWrong, category.At, category.Name, $"its ModTab \"{shared.Key}\" is {shared.First().Name}'s too"));
            wrong = true;
        }

        if (wrong)
            return true;

        // In each layout a category is opened from the one its place there names, or its place for every layout does.
        foreach (string layout in categories.Select(category => category.Layout).Where(layout => layout.Length > 0).Distinct(StringComparer.Ordinal).Prepend(""))
        {
            string? WithinOf(string name) => (categories.FirstOrDefault(category => category.Name == name && layout.Length > 0 && category.Layout == layout)
                ?? categories.FirstOrDefault(category => category.Name == name && category.Layout.Length == 0))?.WithinName;
            foreach (CategoryUse category in categories.Where(category => category.Layout == layout || category.Layout.Length == 0))
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { category.Name };
                for (string? above = WithinOf(category.Name); above is not null; above = WithinOf(above))
                {
                    if (!seen.Add(above))
                    {
                        report(Diagnostic.Create(CategoryWrong, category.At, category.Name, $"it is opened, through {string.Join(", ", seen)}, from itself{(layout.Length > 0 ? $" in the layout \"{layout}\"" : "")}"));
                        wrong = true;
                        break;
                    }
                }
            }
        }

        return wrong;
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

        /// <summary>Its places in the layouts that have one of their own, and the property that gives each, by the layout.</summary>
        public SortedDictionary<string, (Place Place, Use By)> Elsewhere { get; } = new(StringComparer.Ordinal);

        /// <summary>Whether a menu has a row for it by what it is: a switch, a level or a choice; and not text of any kind, what may be none or values by name.</summary>
        public bool HasOwnKind => HasChoices || (!First.MayBeNone && First is { IsText: false, IsDictionary: false });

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
    private static void Write(SourceProductionContext context, ImmutableArray<Use> uses, ImmutableArray<CategoryUse> categories, ImmutableArray<RowUse> rows, ImmutableArray<SettingRowsUse> settingRows)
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

            foreach (KeyValuePair<string, Place> place in use.Elsewhere)
            {
                if (!setting.Elsewhere.TryGetValue(place.Key, out (Place Place, Use By) held))
                    setting.Elsewhere[place.Key] = (place.Value, use);
                else if (held.Place.Same != place.Value.Same)
                    Report(Diagnostic.Create(Differs, use.At, use.Path, "the place in the layout", place.Key, $"another", held.By.Property));
            }
        }

        if (CategoriesWrong(categories, Report))
            failed = true;
        foreach (RowUse row in rows.Where(row => row.Problem is not null))
            Report(row.Problem!);
        foreach (IGrouping<(string Path, string Layout), RowUse> twice in rows.GroupBy(row => (row.Path, row.Layout)).Where(alike => alike.Count() > 1))
        {
            foreach (RowUse row in twice.Skip(1))
                Report(Diagnostic.Create(RowWrong, row.At, row.Path, $"it is placed twice{(row.Layout.Length > 0 ? $" in the layout \"{row.Layout}\"" : "")}"));
        }

        foreach (SettingRowsUse made in settingRows)
        {
            if (made.Problem is not null)
                Report(made.Problem);
            else if (!settings.TryGetValue(made.Path, out Setting? setting))
                Report(Diagnostic.Create(SettingRowsWrong, made.At, made.Path, "it names no setting"));
            else if (made.Layout.Length > 0 && !setting.Elsewhere.ContainsKey(made.Layout))
                Report(Diagnostic.Create(SettingRowsWrong, made.At, made.Path, $"the setting has no place in the layout \"{made.Layout}\""));
        }

        foreach (IGrouping<(string Path, string Layout), SettingRowsUse> twice in settingRows.GroupBy(made => (made.Path, made.Layout)).Where(alike => alike.Count() > 1))
        {
            foreach (SettingRowsUse made in twice.Skip(1))
                Report(Diagnostic.Create(SettingRowsWrong, made.At, made.Path, $"its rows are made by two classes{(made.Layout.Length > 0 ? $" in the layout \"{made.Layout}\"" : "")}"));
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
        context.AddSource("ConfiguredSettings.g.cs", ListOf(settings.Values, categories));
        context.AddSource("SettingsRowClasses.g.cs", RowClassesOf(settingRows, rows));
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

    /// <summary>
    /// The list of the settings, each with its places, and with how it is read and written where a menu has a row for it by
    /// what it is; the list of the places the categories are given; and the reading of every group.
    /// </summary>
    private static string ListOf(IEnumerable<Setting> settings, ImmutableArray<CategoryUse> categories)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        source.AppendLine("namespace Engine.Configuration;").AppendLine();
        source.AppendLine("public static partial class ConfiguredSettings").AppendLine("{");
        source.AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<ConfiguredSetting> Listed =").AppendLine("    [");
        foreach (Setting setting in settings)
        {
            Use use = setting.First;
            string read = $"static from => ConfigurationBinder.Get<{setting.Record}>(from).{setting.KeptAs}";
            string Written(string value) => $"static (to, value) => ConfigurationBinder.Update<{setting.Record}>(to, group => group with {{ {setting.KeptAs} = {value} }})";
            string path = SymbolDisplay.FormatLiteral(use.Path, true);
            string made = !setting.HasOwnKind
                ? $"new OwnRowSetting({path})"
                : setting.HasChoices && use.IsNumber
                ? $"new ChoiceSetting({path}, {read}.ToString(global::System.Globalization.CultureInfo.InvariantCulture), {Written("int.Parse(value, global::System.Globalization.CultureInfo.InvariantCulture)")}, [{string.Join(", ", setting.Of("Choices", "").Split([", "], StringSplitOptions.None).Select(each => $"\"{each}\""))}])"
                : setting.HasChoices
                ? $"new ChoiceSetting({path}, {read}, {Written("value")}, [{setting.Of("Choices", "")}])"
                : use.IsNumber
                ? $"new LevelSetting({path}, {read}, {Written("value")}, {setting.Of("Min", "0")}, {setting.Of("Max", "0")}, {setting.Of("Step", "0")})"
                : use.IsEnum
                    ? $"new ChoiceSetting({path}, {read}.ToString(), {Written($"global::System.Enum.Parse<{use.Type}>(value)")}, global::System.Enum.GetNames<{use.Type}>())"
                    : $"new SwitchSetting({path}, {read}, {Written("value")})";
            string category = Literal(use.Path.Substring(0, use.Path.IndexOf(':')));
            string[] places =
            [
                $"new SettingPlace(null, {category}, {setting.Of("Order", "0")}, {setting.Of("Group", "null")}, {setting.Of("Sub", "false")})",
                .. setting.Elsewhere.Values.Select(each => each.Place.Made),
            ];
            source.AppendLine($"        {made} {{ Places = [{string.Join(", ", places)}], ChangesPlay = {setting.Of("ChangesPlay", "false")}, Inverted = {setting.Of("Inverted", "false")}, Unlisted = {setting.Of("Unlisted", "false")} }},");
        }

        source.AppendLine("    ];").AppendLine();
        source.AppendLine("    public static partial global::System.Collections.Generic.IReadOnlyList<ConfiguredSetting> All => Listed;").AppendLine();
        source.AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<SettingCategory> Placed =").AppendLine("    [");
        foreach (CategoryUse category in categories.OrderBy(category => category.Name, StringComparer.Ordinal).ThenBy(category => category.Layout, StringComparer.Ordinal))
        {
            string layout = category.Layout.Length > 0 ? Literal(category.Layout) : "null";
            source.AppendLine($"        new SettingCategory({Literal(category.Name)}, {layout}, {category.Within}, {category.Order}, {category.Group}, {category.Sub}, {category.Grouped})"
                + $" {{ ShowsInRoom = {category.ShowsInRoom}, Values = {category.Values}, NamesRoom = {category.NamesRoom}, ModTab = {category.ModTab}, ShownAlone = {category.ShownAlone} }},");
        }

        source.AppendLine("    ];").AppendLine();
        source.AppendLine("    public static partial global::System.Collections.Generic.IReadOnlyList<SettingCategory> Categories => Placed;").AppendLine();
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

    /// <summary>
    /// The list of the classes that make rows: each that makes a setting's (<c>[SettingRows]</c>), by the setting and the layout,
    /// and each placed row's with its place, each made with <c>new</c>.
    /// </summary>
    private static string RowClassesOf(ImmutableArray<SettingRowsUse> settingRows, ImmutableArray<RowUse> rows)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        source.AppendLine("namespace Engine.Ui;").AppendLine();
        source.AppendLine("public static partial class SettingsRowClasses").AppendLine("{");
        source.AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<NamedRows> NamedList =").AppendLine("    [");
        foreach (SettingRowsUse made in settingRows.OrderBy(made => made.Path, StringComparer.Ordinal).ThenBy(made => made.Layout, StringComparer.Ordinal))
            source.AppendLine($"        new NamedRows({Literal(made.Path)}, {(made.Layout.Length > 0 ? Literal(made.Layout) : "null")}, static () => new {made.Class}()),");

        source.AppendLine("    ];").AppendLine();
        source.AppendLine("    public static partial global::System.Collections.Generic.IReadOnlyList<NamedRows> Named => NamedList;").AppendLine();
        source.AppendLine("    private static readonly global::System.Collections.Generic.IReadOnlyList<PlacedRows> PlacedList =").AppendLine("    [");
        foreach (RowUse row in rows.OrderBy(row => row.Path, StringComparer.Ordinal).ThenBy(row => row.Layout, StringComparer.Ordinal))
        {
            string layout = row.Layout.Length > 0 ? Literal(row.Layout) : "null";
            source.AppendLine($"        new PlacedRows({Literal(row.Path)}, new global::Engine.Configuration.SettingPlace({layout}, {row.Category}, {row.Order}, {row.Group}, {row.Sub}), static () => new {row.Class}()),");
        }

        source.AppendLine("    ];").AppendLine();
        source.AppendLine("    public static partial global::System.Collections.Generic.IReadOnlyList<PlacedRows> Placed => PlacedList;").AppendLine("}");
        return source.ToString();
    }
}
