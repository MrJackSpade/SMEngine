using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Engine.Mods.Generator;

/// <summary>
/// Joins mods' code to the game by what the game's classes are marked with, so that what code is offered, what it is asked
/// for and what its makers are told of both are written once. A class with members marked <c>[ForMods]</c> is given
/// <c>OfferToMods</c>, which offers each to code by its name; a class marked <c>[ModStandIn]</c> is given an override of
/// every member of its bases marked <c>[AsksMods]</c>, which asks code for it and does as the base does where the code has
/// none; and <c>ModApi</c> is written over them all, with the description of the whole, the types of it for Luau's own
/// checker, and the reference. Only numbers, true and false, text and handles cross: a place is two numbers, a rectangle
/// four.
/// </summary>
[Generator]
public sealed partial class ModApiGenerator : IIncrementalGenerator
{
    /// <summary>The namespace the marks are in, before each one's name.</summary>
    private const string Space = "Engine.Mods.";

    /// <summary>
    /// The full names of the marks: of a kind of thing code knows, a member code is offered, one code is asked for, a class that
    /// stands in for a mod's code, what a kind's code gives written out as Luau's types, and a record that crosses as a table.
    /// </summary>
    private const string KindAttribute = Space + "ModKindAttribute", ForModsAttribute = Space + "ForModsAttribute",
        AsksModsAttribute = Space + "AsksModsAttribute", StandInAttribute = Space + "ModStandInAttribute",
        CodeTypesAttribute = Space + "ModCodeTypesAttribute", RecordAttribute = Space + "ModRecordAttribute";

    /// <summary>What every kind of thing a look sees is (#5311), whose member marked for mods each of them answers, gone or not.</summary>
    private const string ViewInterface = "Engine.Looks.IViewOf";

    /// <summary>The error of a marked member one of whose types has no way across; given its class, its name and the type.</summary>
    private static readonly DiagnosticDescriptor Unsupported = new(
        "RM0001", "A member marked for mods has a type that does not cross", "{0}.{1} has {2}, which does not cross to a mod's code",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of a marked member that would hand a look's code a thing of play, or play's code a thing of a look's (<see cref="KeptApart"/>).</summary>
    private static readonly DiagnosticDescriptor CrossesApart = new(
        "RM0010", "A member marked for mods joins a look's kind and one of play", "{0}.{1} has {2}, a {3}, where things of the kind {4} are {5}: a look's code and code that plays know no thing of each other's kinds",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of a marked member with no summary; given its class and its name.</summary>
    private static readonly DiagnosticDescriptor Undocumented = new(
        "RM0002", "A member marked for mods has no summary", "{0}.{1} is marked for mods and has no summary, which is what their makers read",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of a marked method that says nothing of one of its parameters; given its class, its name and the parameter.</summary>
    private static readonly DiagnosticDescriptor UndocumentedParameter = new(
        "RM0003", "A member marked for mods has a parameter with no comment", "{0}.{1} is marked for mods and says nothing of what it is given as {2}: give it a <param name=\"{2}\">",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of a marked method that says nothing of what it gives back; given its class and its name.</summary>
    private static readonly DiagnosticDescriptor UndocumentedResult = new(
        "RM0004", "A member marked for mods has a result with no comment", "{0}.{1} is marked for mods and says nothing of what it gives back: give it a <returns>",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>How generated code writes a type: from the global namespace, with the question mark of one that may be null.</summary>
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The reference is written for the editor's builds alone of the project that asks for it (WritesModReference: the
        // game), which are given what it is made of beside the source.
        IncrementalValueProvider<ImmutableArray<(string, string)>> files = context.AdditionalTextsProvider
            .Select(static (file, cancel) => (file.Path, file.GetText(cancel)?.ToString() ?? "")).Collect();
        IncrementalValueProvider<bool> documented = context.ParseOptionsProvider.Select(static (options, _) => options.PreprocessorSymbolNames.Contains("TOOLS"))
            .Combine(context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
                options.GlobalOptions.TryGetValue("build_property.WritesModReference", out string? writes) && writes == "true"))
            .Select(static (given, _) => given.Left && given.Right);
        // The folders res:// names in the Godot project the code is compiled for: the project's own, and its resource
        // folders (its setting filesystem/resource_folders), which the Godot SDK hands to every generator.
        IncrementalValueProvider<IReadOnlyList<(string Resource, string Folder)>> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            ResourceRoots(
                options.GlobalOptions.TryGetValue("build_property.GodotProjectDir", out string? folder) ? folder : "",
                options.GlobalOptions.TryGetValue("build_property.GodotResourceFoldersBase64", out string? folders) ? folders : ""));
        // What the reference is told of the game by the project that writes it: the folders of its assets whose data
        // files have a page of their own, and the assemblies that hold the classes of its data files, each a list parted by commas.
        IncrementalValueProvider<(string OwnPages, string GameValues)> game = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            (options.GlobalOptions.TryGetValue("build_property.ModReferenceOwnPages", out string? pages) ? pages : "",
                options.GlobalOptions.TryGetValue("build_property.ModReferenceGameValues", out string? values) ? values : ""));
        IncrementalValueProvider<Output> output = context.CompilationProvider.Combine(files).Combine(documented).Combine(project).Combine(game)
            .Select(static (given, _) => Generate(given.Left.Left.Left.Left, given.Left.Left.Left.Right, given.Left.Left.Right, given.Left.Right, Listed(given.Right.OwnPages), Listed(given.Right.GameValues)));
        context.RegisterSourceOutput(output, static (context, output) =>
        {
            foreach (Diagnostic diagnostic in output.Diagnostics)
                context.ReportDiagnostic(diagnostic);
            foreach ((string hint, string source) in output.Sources)
                context.AddSource(hint, source);
        });
    }

    /// <summary>The names in a list parted by commas, as a project's property gives one: none for an empty list.</summary>
    /// <param name="list">The property's value.</param>
    private static string[] Listed(string list) => [.. list.Split(',').Select(static name => name.Trim()).Where(static name => name.Length > 0)];

    /// <summary>
    /// Each folder res:// names, with the res:// path it is: the project's resource folders, each by its name, given as
    /// project.godot holds the setting (<paramref name="foldersBase64"/>, Base64), then the project's own folder.
    /// </summary>
    /// <param name="project">The folder of the Godot project the code is compiled for, which is <c>res://</c> itself.</param>
    /// <param name="foldersBase64">The project's setting of its resource folders, as the Godot SDK hands it on; empty for a project with none.</param>
    private static IReadOnlyList<(string Resource, string Folder)> ResourceRoots(string project, string foldersBase64)
    {
        var roots = new List<(string Resource, string Folder)>();
        if (foldersBase64.Length > 0)
        {
            string section = Encoding.UTF8.GetString(Convert.FromBase64String(foldersBase64));
            string setting = section.Substring(section.IndexOf("resource_folders=", StringComparison.Ordinal));
            foreach (Match folder in Regex.Matches(setting, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                roots.Add(($"res://{folder.Groups[1].Value}/", Path.GetFullPath(Path.Combine(project, Regex.Unescape(folder.Groups[2].Value)))));
        }

        roots.Add(("res://", project));
        return roots;
    }

    /// <summary>What was made of the whole project: the files generated, and the mistakes of what it marks.</summary>
    /// <param name="sources">The generated files, each by its name and with its text.</param>
    /// <param name="diagnostics">The mistakes, reported as errors of the build; the files are given all the same.</param>
    private sealed class Output(List<(string, string)> sources, List<Diagnostic> diagnostics)
    {
        /// <summary>The generated files: the name each is added under, which no other shares, and its text.</summary>
        public List<(string Hint, string Source)> Sources { get; } = sources;

        /// <summary>The mistakes found, each to be reported where it stands in the source.</summary>
        public List<Diagnostic> Diagnostics { get; } = diagnostics;
    }

    /// <summary>A kind of thing code knows.</summary>
    /// <param name="name">What code calls the kind.</param>
    /// <param name="type">The class marked as it, or an interface.</param>
    private sealed class Kind(string name, INamedTypeSymbol type)
    {
        /// <summary>What code calls the kind, as "enemy": the name its mark gives.</summary>
        public string Name { get; } = name;

        /// <summary>The class whose things are of the kind, and those of every class that derives from it with no kind of its own.</summary>
        public INamedTypeSymbol Type { get; } = type;

        /// <summary>What the class's comment says it is, on one line, for the documents.</summary>
        public string Summary { get; set; } = "";

        /// <summary>Whether things of it are a look's, offered to a look's code alone.</summary>
        public bool ForLooks { get; set; }

        /// <summary>The kind the class it derives from is, all of whose functions this one has too; null for none.</summary>
        public Kind? Base { get; set; }

        /// <summary>For a kind of thing a look sees, the name code asks it by whether the thing is gone; null for any other.</summary>
        public string? Gone { get; set; }

        /// <summary>What code may call on things of it, its base kind's left out.</summary>
        public List<Function> Offered { get; } = [];

        /// <summary>What code may give for things of it, where a class stands in for code of the kind; empty otherwise.</summary>
        public List<Function> Asked { get; } = [];

        /// <summary>What its code gives where it is written out as Luau's own types; null where it is not.</summary>
        public string? Written { get; set; }

        /// <summary>Whether what it has is offered only once code has a thing of it: the kind of a class mods may override that is marked as no kind of its own.</summary>
        public bool OnFirstUse { get; set; }
    }

    /// <summary>A function one side has for the other, as it is told of.</summary>
    /// <param name="name">What code calls it.</param>
    /// <param name="summary">What its comment says it does, on one line.</param>
    /// <param name="parameters">What it is given, in order: each one's name, how it crosses, whether it may be left out, and what is said of it.</param>
    /// <param name="result">How what it gives back crosses; null for nothing.</param>
    /// <param name="resultSays">What its comment says it gives back.</param>
    private sealed class Function(string name, string summary, List<(string Name, Crossing Type, bool Optional, string Says)> parameters, Crossing? result, string resultSays = "")
    {
        /// <summary>What is said of its result; nothing for a property, whose summary says it.</summary>
        public string ResultSays { get; } = resultSays;

        /// <summary>What code calls it, in lower-case words joined by underscores.</summary>
        public string Name { get; } = name;

        /// <summary>What it does, as its maker's comment says, on one line.</summary>
        public string Summary { get; } = summary;

        /// <summary>What it is given beside the thing it is called on, in order, each with how it crosses, whether it may be left out, and what is said of it.</summary>
        public List<(string Name, Crossing Type, bool Optional, string Says)> Parameters { get; } = parameters;

        /// <summary>How what it gives back crosses; null for one that gives nothing.</summary>
        public Crossing? Result { get; } = result;
    }

    /// <summary>How a value of a type crosses: as how many values, each called and typed so, and the code that takes it across each way.</summary>
    /// <param name="parts">The values it crosses as: what each one's name ends in, its type in Luau, and its type in plain words.</param>
    /// <param name="to">Gives, for a generated expression of the type, those of the values given to code; null for a type only taken from it.</param>
    /// <param name="from">Gives, for generated expressions of the values, that of the type; null for a type only given to code.</param>
    /// <param name="nullable">Whether it may be null, which crosses as nil.</param>
    /// <param name="rest">Whether it is every value from here on, however many.</param>
    /// <param name="handle">Whether it is a thing code knows by its handle, or holds one.</param>
    private sealed class Crossing(IReadOnlyList<(string Suffix, string Luau, string Neutral)> parts, Func<string, IReadOnlyList<string>>? to, Func<IReadOnlyList<string>, string>? from, bool nullable = false, bool rest = false, bool handle = false)
    {
        /// <summary>Every value given from here on, as a last parameter <c>params ModValue[]</c> takes them (#5242).</summary>
        public static Crossing Rest { get; } = new([("", "...any", "any values, as many as are given")], null, null, rest: true);

        /// <summary>Whether it is every value given from here on (<see cref="Rest"/>), which only a last parameter is.</summary>
        public bool IsRest { get; } = rest;

        /// <summary>The values it crosses as, in order: a place is two, across and down, and most types one, whose suffix is empty.</summary>
        public IReadOnlyList<(string Suffix, string Luau, string Neutral)> Parts { get; } = parts;

        /// <summary>The values an expression of it is given to code as; null where it is never given.</summary>
        public Func<string, IReadOnlyList<string>>? To { get; } = to;

        /// <summary>The expression of it taken from the values at places, each an expression of one; null where it is never taken.</summary>
        public Func<IReadOnlyList<string>, string>? From { get; } = from;

        /// <summary>Whether it may be null, which code sees as nil and may give by leaving it out.</summary>
        public bool Nullable { get; } = nullable;

        /// <summary>
        /// Whether it is, or holds, a thing code knows by its handle, which is given to code through what it knows of things
        /// (<c>ModThings.HandleOf</c>): a record that holds one is only given to code, never taken from it.
        /// </summary>
        public bool Handle { get; } = handle;
    }

    /// <summary>
    /// Makes everything the project's marks ask for: what each class offers, what each stand-in asks, the records that cross
    /// and the whole of it (<c>ModApi</c>). A project without the marks' own classes is given nothing.
    /// </summary>
    /// <param name="compilation">The project as the compiler knows it.</param>
    /// <param name="files">The files given to the build beside the source, by path and with their text, which the reference is made of.</param>
    /// <param name="documented">Whether the reference of the data a mod gives is written too.</param>
    /// <param name="roots">The folders <c>res://</c> names, each with the path it is.</param>
    /// <param name="ownPages">The folders of the game's assets whose data files have a page of their own.</param>
    /// <param name="gameValues">The assemblies that hold the classes of the game's data files, by name.</param>
    private static Output Generate(Compilation compilation, ImmutableArray<(string, string)> files, bool documented, IReadOnlyList<(string Resource, string Folder)> roots, IReadOnlyCollection<string> ownPages, IReadOnlyCollection<string> gameValues)
    {
        var sources = new List<(string, string)>();
        var diagnostics = new List<Diagnostic>();
        if (compilation.GetTypeByMetadataName(KindAttribute) is null)
            return new Output(sources, diagnostics);

        // The files that hold a mark, so that the rest of the project is not looked through.
        var types = new List<INamedTypeSymbol>();
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SyntaxNode root = tree.GetRoot();
            if (!root.DescendantNodes().OfType<AttributeSyntax>().Any(IsMark))
                continue;
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (TypeDeclarationSyntax declared in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(declared => declared is ClassDeclarationSyntax or RecordDeclarationSyntax))
            {
                if (model.GetDeclaredSymbol(declared) is { } type && seen.Add(type))
                    types.Add(type);
            }
        }

        types.Sort(static (one, other) => string.CompareOrdinal(one.ToDisplayString(), other.ToDisplayString()));
        var kinds = new List<Kind>();
        foreach (INamedTypeSymbol type in types)
        {
            if (Mark(type, KindAttribute) is { } mark)
                kinds.Add(new Kind((string)mark.ConstructorArguments[0].Value!, type)
                {
                    Summary = Summary(type),
                    ForLooks = mark.NamedArguments.Any(named => named.Key == "ForLooks" && named.Value.Value is true),
                    Written = Mark(type, CodeTypesAttribute) is { } written ? ((string)written.ConstructorArguments[0].Value!).Replace("\r\n", "\n") : null,
                });
        }

        // A class mods' code may override is a kind by its own name where it is marked as none.
        foreach (INamedTypeSymbol type in types.Where(IsOverridable))
        {
            if (type.IsSealed || type.IsStatic || (type.IsGenericType && !type.IsAbstract) || type.ContainingType is not null)
                diagnostics.Add(Diagnostic.Create(CannotDerive, type.Locations.FirstOrDefault(), type.Name));
            else if (Mark(type, KindAttribute) is null)
                kinds.Add(new Kind(Snake(type.Name), type) { Summary = Summary(type), OnFirstUse = true });
        }

        foreach (Kind kind in kinds)
            kind.Base = KindOf(kind.Type.BaseType, kinds);

        // What each class offers of its own, and what its kinds therefore have.
        var offering = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (INamedTypeSymbol type in types)
        {
            if (IsOverridable(type) || type.GetMembers().Any(member => Mark(member, ForModsAttribute) is not null))
                offering.Add(type);
        }

        foreach (INamedTypeSymbol type in types.Where(offering.Contains))
        {
            List<Function> offered = [];
            sources.Add((HintOf(type, "Offers"), Offers(type, offering, kinds, offered, diagnostics)));
            // Said of the kind that is this class, or else of every nearest kind that derives from it.
            foreach (Kind kind in kinds.Where(kind => Derives(kind.Type, type) && (kind.Base is null || !Derives(kind.Base.Type, type))))
                kind.Offered.AddRange(offered);
        }

        // Every kind of thing a look sees answers whether its thing is gone, which asks nothing of the thing and so never fails
        // as everything else asked of a gone thing does.
        if (compilation.GetTypeByMetadataName(ViewInterface) is { } view
            && view.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(member => Mark(member, ForModsAttribute) is not null) is { } gone)
        {
            string name = NameOf(gone, Mark(gone, ForModsAttribute)!);
            string summary = Checked(gone, diagnostics);
            foreach (Kind kind in kinds.Where(kind => kind.ForLooks && kind.Type.AllInterfaces.Contains(view, SymbolEqualityComparer.Default)))
            {
                kind.Gone = name;
                kind.Offered.Add(new Function(name, summary, [], Cross(gone.Type, kinds)));
            }
        }

        foreach (INamedTypeSymbol type in types.Where(type => Mark(type, StandInAttribute) is not null))
        {
            List<Function> asked = [];
            sources.Add((HintOf(type, "Asks"), Asks(type, kinds, asked, diagnostics)));
            KindOf(type, kinds)?.Asked.AddRange(asked);
        }

        foreach (Kind kind in kinds.Where(kind => IsOverridable(kind.Type)))
        {
            kind.Asked.AddRange(AskedOf(kind.Type, kinds));
            sources.Add((HintOf(kind.Type, "Shared"), Shared(kind.Type, kinds)));
            if (!kind.Type.IsAbstract)
                sources.Add((HintOf(kind.Type, "Modded"), Derived(kind.Type, kind, kinds)));
        }

        // A look's kinds and those of play know nothing of each other (#5311).
        foreach (INamedTypeSymbol type in types)
            KeptApart(type, kinds, diagnostics);

        // The records that cross as tables, each with what reads and writes it (#5242).
        List<INamedTypeSymbol> records = [.. types.Where(type => Mark(type, RecordAttribute) is not null)];
        sources.Add(("ModRecords.g.cs", Records(records, kinds, diagnostics)));

        List<(string, string)> pages = documented ? new ModReference(compilation, files, roots, ownPages, gameValues, diagnostics).Write() : [];
        List<(string File, string Text)> documents = DocumentsOf(kinds, records, pages);
        sources.Add(("ModApi.g.cs", Api(kinds, records, offering, documents)));
        // Each document is written out too, as a file of comment lines the build saves (EmitCompilerGeneratedFiles), which
        // Tools/mod-api.ps1 copies into Docs/mod-api: nothing is loaded or run to get them, which would be reflection.
        if (documented)
        {
            foreach ((string file, string text) in documents)
                sources.Add(($"{DocumentHint}{file}.g.cs", WrittenOut(file, text, diagnostics)));
            // The documents there are now, by which the script passes over any saved by an earlier build.
            sources.Add(("ModReference.Documents.g.cs", WrittenOut("the list of the documents", string.Join("\n", documents.Select(document => document.File)), diagnostics)));
        }

        return new Output(sources, diagnostics);
    }

    /// <summary>
    /// Fails the build where a member <paramref name="type"/> marks for mods gives or takes a thing of a kind on the other
    /// side of a look and play from the kinds things of <paramref name="type"/> are (<c>ForLooks</c>).
    /// </summary>
    /// <param name="type">A class with marks, each of whose marked members' types are looked at.</param>
    /// <param name="kinds">Every kind code knows, which say whose side each is on.</param>
    /// <param name="diagnostics">What each member that joins the two is added to.</param>
    private static void KeptApart(INamedTypeSymbol type, List<Kind> kinds, List<Diagnostic> diagnostics)
    {
        Kind[] serves = [.. kinds.Where(kind => Derives(kind.Type, type))];
        if (serves.Length == 0)
            return;
        foreach (ISymbol member in type.GetMembers())
        {
            if (Mark(member, ForModsAttribute) is null && Mark(member, AsksModsAttribute) is null)
                continue;
            IEnumerable<ITypeSymbol> crossing = member switch
            {
                IMethodSymbol method => method.Parameters.Select(parameter => parameter.Type).Append(method.ReturnType),
                IPropertySymbol property => [property.Type],
                _ => [],
            };
            foreach (ITypeSymbol each in crossing)
            {
                ITypeSymbol inner = each is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped ? wrapped.TypeArguments[0] : each;
                inner = ItemsOf(inner) ?? TextKeyedOf(inner) ?? inner;
                if (inner.TypeKind is not (TypeKind.Class or TypeKind.Interface) || KindOf(inner, kinds) is not { } kind)
                    continue;
                foreach (Kind served in serves.Where(served => served.ForLooks != kind.ForLooks))
                {
                    diagnostics.Add(Diagnostic.Create(CrossesApart, member.Locations.FirstOrDefault(), type.Name, member.Name, inner.Name, kind.ForLooks ? "look's" : "thing of play",
                        served.Name, served.ForLooks ? "a look's" : "of play"));
                }
            }
        }
    }

    /// <summary>Whether an attribute may be one of the marks, by its name as it is written alone: what it is is settled later.</summary>
    /// <param name="attribute">The attribute in the source, with or without its namespace.</param>
    private static bool IsMark(AttributeSyntax attribute)
    {
        string name = attribute.Name.ToString();
        name = name.Substring(name.LastIndexOf('.') + 1);
        return name is "ModKind" or "ForMods" or "AsksMods" or "ModStandIn" or "ModRecord" or "ModOverridable";
    }

    /// <summary>A mark on a class or a member, with what it was given; null where it has none.</summary>
    /// <param name="symbol">What may be marked; a mark on what it derives from or overrides does not count.</param>
    /// <param name="attribute">The mark's full name.</param>
    internal static AttributeData? Mark(ISymbol symbol, string attribute) =>
        symbol.GetAttributes().FirstOrDefault(each => each.AttributeClass?.ToDisplayString() == attribute);

    /// <summary>Whether a class is another or derives from it, however far.</summary>
    /// <param name="type">The class looked up from; null is none.</param>
    /// <param name="from">The class looked for; an interface is never found.</param>
    private static bool Derives(ITypeSymbol? type, INamedTypeSymbol from)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, from.OriginalDefinition))
                return true;
        }

        return false;
    }

    /// <summary>The kind things of <paramref name="type"/> are: its own, or that of the nearest class it derives from.</summary>
    /// <param name="type">The class or interface looked up from; null is of no kind.</param>
    /// <param name="kinds">Every kind code knows.</param>
    private static Kind? KindOf(ITypeSymbol? type, List<Kind> kinds)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (kinds.FirstOrDefault(kind => SymbolEqualityComparer.Default.Equals(kind.Type, type.OriginalDefinition)) is { } found)
                return found;
        }

        return null;
    }

    /// <summary>The name of a file generated for one class.</summary>
    /// <param name="type">The class the file adds to.</param>
    /// <param name="what">What the file adds, which tells apart two of one class: "Offers" or "Asks".</param>
    private static string HintOf(INamedTypeSymbol type, string what) => $"{type.ToDisplayString().Replace('<', '(').Replace('>', ')')}.{what}.g.cs";

    /// <summary>The name a member is known to code by: the one its mark gives, or its own in lower-case words joined by underscores.</summary>
    /// <param name="member">The marked member.</param>
    /// <param name="mark">Its mark, whose first argument, where it has one, is the name.</param>
    private static string NameOf(ISymbol member, AttributeData mark) =>
        mark.ConstructorArguments.Length > 0 && mark.ConstructorArguments[0].Value is string given ? given : Snake(member.Name);

    /// <summary>Writes <c>OfferToMods</c> for <paramref name="type"/>: its marked members, then its bases'.</summary>
    /// <param name="type">A class with members marked for mods.</param>
    /// <param name="offering">Every class with such members, by which it is known which of its bases offers next.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <param name="offered">What each function written is added to, for the documents.</param>
    /// <param name="diagnostics">What each member that cannot be offered, or has no comment, is added to.</param>
    /// <returns>The generated file's text.</returns>
    private static string Offers(INamedTypeSymbol type, HashSet<INamedTypeSymbol> offering, List<Kind> kinds, List<Function> offered, List<Diagnostic> diagnostics)
    {
        var code = Begin(type);
        code.AppendLine("    /// <summary>Offers mods' code what things of this class do for it, as methods of things of <paramref name=\"kind\"/>.</summary>");
        bool derived = false;
        for (INamedTypeSymbol? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
            derived |= offering.Contains(baseType.OriginalDefinition);
        code.AppendLine($"    internal static {(derived ? "new " : "")}void OfferToMods(global::Engine.Mods.ModThings mod, string kind)");
        code.AppendLine("    {");
        foreach (ISymbol member in InOrder(type))
        {
            if (Mark(member, ForModsAttribute) is not { } mark)
                continue;
            string summary = Checked(member, diagnostics);
            string name = NameOf(member, mark);
            bool settable = mark.NamedArguments.Any(named => named.Key == "Settable" && named.Value.Value is true);
            if (member is IPropertySymbol property)
            {
                if (Cross(property.Type, kinds) is not { To: not null } read)
                {
                    diagnostics.Add(Refused(member, property.Type));
                    continue;
                }

                Offer(code, type, name, [], read, _ => $"self.{property.Name}");
                offered.Add(new Function(name, summary, [], read));
                if (!settable)
                    continue;
                if (read.From is null)
                {
                    diagnostics.Add(Refused(member, property.Type));
                    continue;
                }

                var value = new List<(string, Crossing, string?)> { (Snake(property.Name), read, null) };
                Offer(code, type, "set_" + name, value, null, given => $"self.{property.Name} = {given[0]}");
                offered.Add(new Function("set_" + name, $"Sets it: {char.ToLowerInvariant(summary[0])}{summary.Substring(1)}", [(read.Parts.Count == 1 ? name : "", read, false, summary)], null));
            }
            else if (member is IMethodSymbol method)
            {
                var parameters = new List<(string Name, Crossing Type, string? Default)>();
                bool crosses = true;
                foreach (IParameterSymbol parameter in method.Parameters)
                {
                    if (parameter.IsParams && parameter.Type is IArrayTypeSymbol { ElementType: var each } && each.ToDisplayString() == "Engine.Scripting.ModValue")
                    {
                        parameters.Add((Snake(parameter.Name), Crossing.Rest, null));
                        continue;
                    }

                    if (Cross(parameter.Type, kinds) is not { From: not null } taken)
                    {
                        diagnostics.Add(Refused(member, parameter.Type));
                        crosses = false;
                        break;
                    }

                    parameters.Add((Snake(parameter.Name), taken, parameter.HasExplicitDefaultValue ? Default(parameter) : null));
                }

                Crossing? result = method.ReturnsVoid ? null : Cross(method.ReturnType, kinds);
                if (!method.ReturnsVoid && result?.To is null)
                {
                    diagnostics.Add(Refused(member, method.ReturnType));
                    crosses = false;
                }

                if (!crosses)
                    continue;
                Comment told = Told(method, diagnostics);
                Offer(code, type, name, parameters, result, given => $"self.{method.Name}({string.Join(", ", given)})");
                offered.Add(new Function(name, summary, [.. parameters.Select((parameter, at) => (parameter.Name, parameter.Type, parameter.Default is not null, told.Of(method.Parameters[at].Name)))], result, told.Returns));
            }
        }

        if (IsOverridable(type))
            OfferMembers(code, type, kinds, offered, diagnostics);
        if (type.Interfaces.Any(each => each.ToDisplayString() == Space + "INamesModCode"))
            OfferMaking(code, type, kinds, offered, diagnostics);

        for (INamedTypeSymbol? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (!offering.Contains(baseType.OriginalDefinition))
                continue;
            code.AppendLine($"        {Name(baseType)}.OfferToMods(mod, kind);");
            break;
        }

        code.AppendLine("    }");
        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>Writes the offering of one function: its arguments taken from what code gave, what it does, and its result given back.</summary>
    /// <param name="code">The generated file, within <c>OfferToMods</c>.</param>
    /// <param name="type">The class the function is of, which the thing it is called on must be.</param>
    /// <param name="name">What code calls it.</param>
    /// <param name="parameters">What it is given: each one's name, how it crosses, and the generated expression of its default, null for one that must be given.</param>
    /// <param name="result">How what it gives back crosses; null for nothing.</param>
    /// <param name="act">Gives the generated expression that does it, from those of what it is given; the thing is <c>self</c>.</param>
    private static void Offer(StringBuilder code, INamedTypeSymbol type, string name, List<(string Name, Crossing Type, string? Default)> parameters, Crossing? result, Func<List<string>, string> act)
    {
        code.AppendLine($"        mod.Offer(kind, \"{name}\", static (mod, given, results) =>");
        code.AppendLine("        {");
        code.AppendLine($"            var self = mod.The<{Name(type)}>(given, 0);");
        int at = 1;
        var taken = new List<string>();
        foreach ((string _, Crossing cross, string? fallback) in parameters)
        {
            int first = at;
            if (cross.IsRest)
            {
                taken.Add($"global::Engine.Mods.ModValues.Rest(given, {first})");
                continue;
            }

            string expression = cross.From!([.. cross.Parts.Select((_, part) => $"global::Engine.Mods.ModValues.At(given, {first + part})")]);
            string absent = $"global::Engine.Mods.ModValues.IsAbsent(given, {first})";
            taken.Add(fallback is not null ? $"{absent} ? {fallback} : {expression}" : cross.Nullable ? $"{absent} ? null : {expression}" : expression);
            at += cross.Parts.Count;
        }

        string does = act(taken);
        if (result is null)
        {
            code.AppendLine($"            {does};");
            code.AppendLine("            return 0;");
        }
        else
        {
            code.AppendLine($"            var value = {does};");
            IReadOnlyList<string> values = result.To!("value");
            for (int part = 0; part < values.Count; part++)
                code.AppendLine($"            results[{part}] = {values[part]};");
            code.AppendLine($"            return {values.Count};");
        }

        code.AppendLine("        });");
    }

    /// <summary>Writes the stand-in <paramref name="type"/>'s part: an override of every marked member of its bases, and the body of every marked member of its own.</summary>
    /// <param name="type">The stand-in, whose own marked members are declared partial and given their bodies here.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <param name="asked">What each function asked for is added to, for the documents.</param>
    /// <param name="diagnostics">What each member that cannot be asked for, or has no comment, is added to.</param>
    /// <returns>The generated file's text.</returns>
    private static string Asks(INamedTypeSymbol type, List<Kind> kinds, List<Function> asked, List<Diagnostic> diagnostics)
    {
        var code = Begin(type);
        var bases = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? each = type; each is not null; each = each.BaseType)
            bases.Insert(0, each);
        foreach (INamedTypeSymbol from in bases)
        {
            bool own = SymbolEqualityComparer.Default.Equals(from, type);
            foreach (ISymbol member in InOrder(from))
            {
                if (Mark(member, AsksModsAttribute) is not { } mark)
                    continue;
                string summary = Checked(member, diagnostics);
                string name = NameOf(member, mark);
                ITypeSymbol returned = member is IMethodSymbol asking ? asking.ReturnType : ((IPropertySymbol)member).Type;
                ImmutableArray<IParameterSymbol> parameters = member is IMethodSymbol called ? called.Parameters : [];
                bool returnsVoid = returned.SpecialType == SpecialType.System_Void;
                Crossing? result = returnsVoid ? null : Cross(returned, kinds);
                if (!returnsVoid && result?.From is null)
                {
                    diagnostics.Add(Refused(member, returned));
                    continue;
                }

                var given = new List<string>();
                Comment comment = member is IMethodSymbol asks ? Told(asks, diagnostics) : CommentOf(member);
                var told = new List<(string, Crossing, bool, string)>();
                bool crosses = true;
                foreach (IParameterSymbol parameter in parameters)
                {
                    if (Cross(parameter.Type, kinds, "Code.Things") is not { To: not null } gives)
                    {
                        diagnostics.Add(Refused(member, parameter.Type));
                        crosses = false;
                        break;
                    }

                    given.AddRange(gives.To!(Escaped(parameter.Name)));
                    told.Add((Snake(parameter.Name), gives, false, comment.Of(parameter.Name)));
                }

                if (!crosses)
                    continue;
                asked.Add(new Function(name, summary, told, result, comment.Returns));
                string arguments = string.Join(", ", parameters.Select(parameter => $"{Name(parameter.Type)} {Escaped(parameter.Name)}"));
                string passed = string.Join(", ", parameters.Select(parameter => Escaped(parameter.Name)));
                string otherwise = own ? result is null ? "" : "default"
                    : member.IsAbstract ? result is null ? "" : $"throw Code.Lacks(\"{name}\")"
                    : member is IMethodSymbol ? $"base.{member.Name}({passed})" : $"base.{member.Name}";
                code.AppendLine(own ? $"    {Access(member)} partial {Name(returned)} {member.Name}({arguments})"
                    : member is IMethodSymbol ? $"    /// <inheritdoc/>\n    {Access(member)} override {Name(returned)} {member.Name}({arguments})"
                    : $"    /// <inheritdoc/>\n    {Access(member)} override {Name(returned)} {member.Name}");
                code.AppendLine("    {");
                string indent = "        ";
                if (member is IPropertySymbol)
                {
                    code.AppendLine("        get");
                    code.AppendLine("        {");
                    indent += "    ";
                }

                code.AppendLine($"{indent}if (Code.Find(\"{name}\") is not {{ }} asked)");
                code.AppendLine($"{indent}{{");
                if (otherwise.StartsWith("throw", StringComparison.Ordinal))
                    code.AppendLine($"{indent}    {otherwise};");
                else if (result is null)
                    code.AppendLine(otherwise.Length == 0 ? $"{indent}    return;" : $"{indent}    {otherwise};\n{indent}    return;");
                else
                    code.AppendLine($"{indent}    return {otherwise};");
                code.AppendLine($"{indent}}}");
                code.AppendLine();
                string list = given.Count == 0 ? "[]" : $"[{string.Join(", ", given)}]";
                if (result is null)
                {
                    code.AppendLine($"{indent}Code.Call(asked, {list});");
                }
                else
                {
                    code.AppendLine($"{indent}global::System.Span<global::Engine.Scripting.ModValue> results = new global::Engine.Scripting.ModValue[{result.Parts.Count}];");
                    code.AppendLine($"{indent}global::System.ReadOnlySpan<global::Engine.Scripting.ModValue> answered = results[..Code.Call(asked, {list}, results)];");
                    string answer = result.From!([.. result.Parts.Select((_, part) => $"global::Engine.Mods.ModValues.At(answered, {part})")]);
                    code.AppendLine($"{indent}var mod = Code.Things;");
                    code.AppendLine(result.Nullable ? $"{indent}return global::Engine.Mods.ModValues.IsAbsent(answered, 0) ? null : {answer};" : $"{indent}return {answer};");
                }

                if (member is IPropertySymbol)
                    code.AppendLine("        }");
                code.AppendLine("    }");
                code.AppendLine();
            }
        }

        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>The words of a member's access, which an override of it must repeat.</summary>
    /// <param name="member">The member overridden or given its body.</param>
    private static string Access(ISymbol member) => member.DeclaredAccessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Protected => "protected",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.Internal => "internal",
        _ => "private",
    };

    /// <summary>A name as code may write it: with an @ before one that is a word of C#'s own.</summary>
    /// <param name="name">A parameter's name, as the compiler gives it without its @.</param>
    private static string Escaped(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    /// <summary>Writes <c>ModApi</c>: every kind offered, which kind a thing is, and, for the editor, what is told of it all.</summary>
    /// <param name="kinds">Every kind, with all it offers and asks.</param>
    /// <param name="records">The records that cross as tables, whose types Luau's checker is told of.</param>
    /// <param name="offering">The classes given an <c>OfferToMods</c>, the nearest of which a kind is offered by.</param>
    /// <param name="documents">Every document of what mods reach, by its file's name (<see cref="DocumentsOf"/>).</param>
    /// <returns>The generated file's text.</returns>
    private static string Api(List<Kind> kinds, List<INamedTypeSymbol> records, HashSet<INamedTypeSymbol> offering, List<(string File, string Text)> documents)
    {
        var code = new StringBuilder();
        code.AppendLine("// <auto-generated/> by Engine.Mods.Generator from what the game's classes mark for mods.");
        code.AppendLine("#nullable enable");
        code.AppendLine("namespace Engine.Mods;");
        code.AppendLine();
        code.AppendLine("/// <summary>All the game offers mods' code and asks of it, by the kinds of thing code knows.</summary>");
        code.AppendLine("public static class ModApi");
        code.AppendLine("{");
        foreach (bool forLooks in new[] { false, true })
        {
            code.AppendLine(forLooks
                ? "    /// <summary>Offers <paramref name=\"mod\"/>, a look's code, what every kind of thing that is a look's does for code, and nothing else.</summary>"
                : "    /// <summary>Offers <paramref name=\"mod\"/> what every kind of thing that is not a look's does for code.</summary>");
            code.AppendLine($"    internal static void {(forLooks ? "OfferToLooks" : "OfferTo")}(ModThings mod)");
            code.AppendLine("    {");
            foreach (Kind kind in kinds.Where(kind => kind.ForLooks == forLooks && !kind.OnFirstUse))
            {
                INamedTypeSymbol? from = kind.Type;
                while (from is not null && !offering.Contains(from.OriginalDefinition))
                    from = from.BaseType;
                code.AppendLine(from is null ? $"        mod.Know(\"{kind.Name}\");" : $"        {Name(from)}.OfferToMods(mod, \"{kind.Name}\");");
                if (kind.Gone is { } gone)
                    code.AppendLine($"        mod.Offer(\"{kind.Name}\", \"{gone}\", static (mod, given, results) => mod.Gone(given, results));");
            }

            code.AppendLine("    }");
            code.AppendLine();
        }

        code.AppendLine("    /// <summary>Whether things of the kind <paramref name=\"kind\"/> are a look's, which a look's code alone knows.</summary>");
        code.AppendLine("    internal static bool IsForLooks(string kind) => kind switch");
        code.AppendLine("    {");
        foreach (Kind kind in kinds.Where(kind => kind.ForLooks))
            code.AppendLine($"        \"{kind.Name}\" => true,");
        code.AppendLine("        _ => false,");
        code.AppendLine("    };");
        code.AppendLine();
        Classes(code, kinds);
        Made(code, kinds);
        code.AppendLine("    /// <summary>The kind <paramref name=\"thing\"/> is to code; null for what code knows nothing of.</summary>");
        code.AppendLine("    internal static string? KindOf(object? thing) => thing switch");
        code.AppendLine("    {");
        code.AppendLine("        IModded modded => modded.ModKind,");
        code.AppendLine("        not null when Overridden.TryGetValue(thing.GetType(), out string? kind) => kind,");
        // A class before those it derives from.
        foreach (Kind kind in kinds.Where(kind => !kind.OnFirstUse).OrderByDescending(kind => Depth(kind.Type)).ThenBy(kind => kind.Name, StringComparer.Ordinal))
            code.AppendLine($"        {Name(kind.Type)} => \"{kind.Name}\",");
        code.AppendLine("        _ => null,");
        code.AppendLine("    };");
        code.AppendLine("#if TOOLS");
        code.AppendLine();
        code.AppendLine("    /// <summary>The whole, in no language's terms: each kind, what it has and what it is asked, as one JSON document.</summary>");
        code.AppendLine($"    public static string Description => {Text(documents.Single(document => document.File == "api.json").Text)};");
        code.AppendLine();
        code.AppendLine("    /// <summary>The types of it, as Luau's own checker and editors read them.</summary>");
        code.AppendLine($"    public static string LuauTypes => {Text(documents.Single(document => document.File == "mods.d.luau").Text)};");
        code.AppendLine();
        code.AppendLine("    /// <summary>The reference of it, for people.</summary>");
        code.AppendLine($"    public static string Reference => {Text(documents.Single(document => document.File == "reference.md").Text)};");
        code.AppendLine();
        code.AppendLine("    /// <summary>Every document of what mods reach (Docs/mod-api), by its file's name.</summary>");
        code.AppendLine("    public static global::System.Collections.Generic.Dictionary<string, string> Documents() => new()");
        code.AppendLine("    {");
        code.AppendLine("        [\"reference.md\"] = Reference, [\"mods.d.luau\"] = LuauTypes, [\"api.json\"] = Description,");
        foreach ((string file, string text) in documents.Where(document => document.File is not ("reference.md" or "mods.d.luau" or "api.json")))
            code.AppendLine($"        [{SymbolDisplay.FormatLiteral(file, quote: true)}] = {Text(text)},");
        code.AppendLine("    };");
        code.AppendLine("#endif");
        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>The beginning of the name of each generated file a document is written out as, which Tools/mod-api.ps1 looks for.</summary>
    private const string DocumentHint = "ModReference.Document.";

    /// <summary>The error of a document that holds a character C# ends a comment's line at, which could not be written out.</summary>
    private static readonly DiagnosticDescriptor DocumentUnwritable = new(
        "RM0014", "A document of what mods reach cannot be written out", "{0} holds a character C# ends a line at (U+{1:X4}) other than a line feed",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>Every document of what mods reach, by its file's name: the reference, Luau's types, the description, each overridable kind's page, and the further pages.</summary>
    /// <param name="kinds">Every kind.</param>
    /// <param name="records">The records that cross as tables.</param>
    /// <param name="pages">The further documents; none where they are not written.</param>
    private static List<(string File, string Text)> DocumentsOf(List<Kind> kinds, List<INamedTypeSymbol> records, List<(string File, string Text)> pages) =>
    [
        ("reference.md", Reference(kinds)), ("mods.d.luau", LuauTypes(kinds, records)), ("api.json", Description(kinds)),
        .. kinds.Where(kind => IsOverridable(kind.Type)).Select(kind => (PageOf(kind), OwnPage(kind))),
        .. pages,
    ];

    /// <summary>
    /// A document as a generated file the build saves: a line of comment for each of its lines, "//| " and the line, after a
    /// first that says what it is. It adds nothing to the program; Tools/mod-api.ps1 reads it back, a line at a time.
    /// </summary>
    /// <param name="file">The document's file's name.</param>
    /// <param name="text">The document.</param>
    /// <param name="diagnostics">Where a document that cannot be written so is told of.</param>
    private static string WrittenOut(string file, string text, List<Diagnostic> diagnostics)
    {
        foreach (char each in text)
        {
            if (each is '\r' or '\u0085' or '\u2028' or '\u2029')
            {
                diagnostics.Add(Diagnostic.Create(DocumentUnwritable, Location.None, file, (int)each));
                return "";
            }
        }

        var code = new StringBuilder();
        code.Append("// <auto-generated/> by Engine.Mods.Generator: Docs/mod-api/").Append(file).Append(", written out by the build (Tools/mod-api.ps1).\n");
        foreach (string line in text.Split('\n'))
            code.Append("//| ").Append(line).Append('\n');
        return code.ToString();
    }

    /// <summary>
    /// The generated expression of a document's text: kept in the program as bytes, as all the text a program holds as text
    /// may be 16 megabytes and the documents together are more.
    /// </summary>
    /// <param name="document">The document.</param>
    private static string Text(string document) => $"global::System.Text.Encoding.UTF8.GetString({SymbolDisplay.FormatLiteral(document, quote: true)}u8)";

    /// <summary>How many classes a class is made of, itself and all it derives from: one deeper is looked for before those it derives from.</summary>
    /// <param name="type">A kind's class.</param>
    private static int Depth(ITypeSymbol type)
    {
        int depth = 0;
        for (ITypeSymbol? each = type; each is not null; each = each.BaseType)
            depth++;
        return depth;
    }

    /// <summary>The values something crosses as, each named: by its name alone where it is one, and otherwise with what each is after it, as <c>at_x</c>.</summary>
    /// <param name="name">What it is called; empty for a result, whose values are named by what each is.</param>
    /// <param name="type">How it crosses.</param>
    private static IEnumerable<(string Name, string Luau, string Neutral)> Parts(string name, Crossing type) =>
        type.Parts.Select(part => (type.Parts.Count == 1 ? name : name.Length == 0 ? part.Suffix : $"{name}_{part.Suffix}", part.Luau, part.Neutral));

    /// <summary>What is said of one of the values something crosses as: of a hit, which is four, what each is; of a place or a speed, which way it is.</summary>
    /// <param name="type">How the whole crosses.</param>
    /// <param name="at">Which of its values it is, counted from 0.</param>
    /// <param name="says">What is said of the whole, which stands for a value that is all of it.</param>
    private static string OfPart(Crossing type, int at, string says) => type.Parts[at].Suffix switch
    {
        "damage" => "How much damage the hit brings, before the enemy's reaction to it lessens it or adds to it.",
        "kinds" => "Every kind the hit carries, with a space between each, as \"beam charged ice\".",
        "from_x" => "How far across the room the hit came from; nil for one that came from nowhere.",
        "from_y" => "How far down the room the hit came from; nil for one that came from nowhere.",
        "x" => $"{says} Across.",
        "y" => $"{says} Down.",
        _ => says,
    };

    /// <summary>All that is offered and asked as one JSON document, in no language's terms, for programs to read (<c>api.json</c>).</summary>
    /// <param name="kinds">Every kind, in the order they are written.</param>
    private static string Description(List<Kind> kinds)
    {
        var json = new StringBuilder("{\n");
        for (int at = 0; at < kinds.Count; at++)
        {
            Kind kind = kinds[at];
            json.Append($"  {Quoted(kind.Name)}: {{\n    \"summary\": {Quoted(kind.Summary)}");
            if (kind.Base is { } from)
                json.Append($",\n    \"is_also\": {Quoted(from.Name)}");
            Functions("has", kind.Offered);
            Functions("is_asked", kind.Asked);
            json.Append($"\n  }}{(at + 1 < kinds.Count ? "," : "")}\n");
        }

        return json.Append("}\n").ToString();

        void Functions(string name, List<Function> functions)
        {
            if (functions.Count == 0)
                return;
            json.Append($",\n    \"{name}\": {{\n");
            for (int at = 0; at < functions.Count; at++)
            {
                Function function = functions[at];
                json.Append($"      {Quoted(function.Name)}: {{ \"summary\": {Quoted(function.Summary)}, \"given\": [");
                json.Append(string.Join(", ", function.Parameters.SelectMany(parameter => Parts(parameter.Name, parameter.Type)
                    .Select((part, at) => $"{{ \"name\": {Quoted(part.Name)}, \"type\": {Quoted(part.Neutral)}{(parameter.Optional || parameter.Type.Nullable ? ", \"optional\": true" : "")}, \"says\": {Quoted(OfPart(parameter.Type, at, parameter.Says))} }}"))));
                json.Append("], \"gives\": [");
                json.Append(string.Join(", ", (function.Result is { } result ? Parts("", result) : []).Select(part => Quoted(part.Neutral + (function.Result!.Nullable ? "?" : "")))));
                json.Append($"]{(function.ResultSays.Length > 0 ? $", \"gives_says\": {Quoted(function.ResultSays)}" : "")} }}{(at + 1 < functions.Count ? "," : "")}\n");
            }

            json.Append("    }");
        }
    }

    /// <summary>Text as JSON writes it, in quotes.</summary>
    /// <param name="text">The words themselves, which may run over lines.</param>
    private static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";

    /// <summary>The types of all that is offered and asked, with what is said of each as comments, for Luau's checker and editors (<c>mods.d.luau</c>).</summary>
    /// <param name="kinds">Every kind: each is a type of its functions, and one more of what its code may give.</param>
    /// <param name="records">The records that cross as tables: each is a type of its fields.</param>
    private static string LuauTypes(List<Kind> kinds, List<INamedTypeSymbol> records)
    {
        var types = new StringBuilder("--!strict\n-- The things of the game a mod's code knows, and the functions it may give for each. Written by tools/mod-api.ps1\n-- from what the game's classes mark for mods; not to be changed by hand.\n");
        foreach (INamedTypeSymbol record in records)
        {
            types.Append($"\n-- {Summary(record)}\nexport type {RecordName(record)} = {{\n");
            foreach ((IPropertySymbol property, Crossing cross) in Fields(record, kinds))
                types.Append($"    -- {Summary(property)}\n    {Snake(property.Name)}: {cross.Parts[0].Luau}{(cross.Nullable ? "?" : "")},\n");
            types.Append("}\n");
        }

        foreach (Kind kind in kinds)
        {
            types.Append($"\n-- {kind.Summary}\nexport type {Pascal(kind.Name)} = ");
            if (kind.Base is { } from)
                types.Append($"{Pascal(from.Name)} & ");
            types.Append("{\n");
            foreach (Function function in kind.Offered)
                types.Append($"{Commented(function)}    {function.Name}: {Signature(kind, function)},\n");
            types.Append("    [string]: any,\n}\n");
            if (kind.Written is { } written)
                types.Append($"\n{written}\n");
            if (kind.Asked.Count == 0)
                continue;
            types.Append($"\n-- What code may give for a thing of the kind \"{kind.Name}\"; each left out does as the game does.\nexport type {Pascal(kind.Name)}Code = {(kind.Base is { Asked.Count: > 0 } also ? $"{Pascal(also.Name)}Code & " : "")}{{\n");
            foreach (Function function in kind.Asked)
                types.Append($"{Commented(function)}    {function.Name}: ({Signature(kind, function)})?,\n");
            types.Append("    [string]: any,\n}\n");
        }

        return types.Append("\nreturn nil\n").ToString();

        static string Commented(Function function) => string.Concat(
            function.Parameters.SelectMany(parameter => Parts(parameter.Name, parameter.Type).Select((part, at) => $"    --   {part.Name}: {OfPart(parameter.Type, at, parameter.Says)}\n"))
                .Prepend($"    -- {function.Summary}\n").Append(function.ResultSays.Length > 0 ? $"    --   Gives: {function.ResultSays}\n" : ""));

        static string Signature(Kind kind, Function function)
        {
            IEnumerable<string> given = function.Parameters.SelectMany(parameter => Parts(parameter.Name, parameter.Type)
                .Select(part => parameter.Type.IsRest ? part.Luau : $"{part.Name}: {part.Luau}{(parameter.Optional || parameter.Type.Nullable ? "?" : "")}"));
            string[] gives = [.. (function.Result is { } result ? Parts("", result) : []).Select(part => part.Luau + (function.Result!.Nullable ? "?" : ""))];
            return $"(self: {Pascal(kind.Name)}{string.Concat(given.Select(each => ", " + each))}) -> {(gives.Length == 1 ? gives[0] : $"({string.Join(", ", gives)})")}";
        }
    }

    /// <summary>The reference of all that is offered and asked, as a page for people (<c>reference.md</c>).</summary>
    /// <param name="kinds">Every kind, each a section in the order given.</param>
    private static string Reference(List<Kind> kinds)
    {
        var text = new StringBuilder("# What the game offers mods' code\n\nWritten by the build from the game's own classes and their comments (`Shared/Generators/Mods`); not to be changed by hand.\n[All of the reference](README.md) · [How mods are made](https://github.com/MrJackSpade/SuperMetroidDecomp/wiki/How-mods-are-made)\n\nA place, a speed and a distance are numbers of the game's pixels, held to a 65536th; right and down are more. Times are in updates, sixty to a second.\n\n`option(id)` says whether an option of the mod's own is on: `option(\"physics\")`. Any file of its code may ask; an id the mod has no option of is an error.\n\n| Thing | What it is |\n| --- | --- |\n");
        foreach (Kind kind in kinds)
            text.Append($"| [{kind.Name}]({LinkTo(kind, within: true)}) | {Cell(kind.Summary)} |\n");
        foreach (Kind kind in kinds.Where(kind => !IsOverridable(kind.Type)))
            Told(text, kind, within: true);
        return text.ToString();
    }

    /// <summary>The file of a kind's own page, for one of the many mods may override.</summary>
    /// <param name="kind">The kind.</param>
    private static string PageOf(Kind kind) => $"code-{kind.Name}.md";

    /// <summary>Where a kind is told of, as a page links to it.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="within">Whether the link is on the page of all the kinds.</param>
    private static string LinkTo(Kind kind, bool within) => IsOverridable(kind.Type) ? PageOf(kind) : $"{(within ? "" : "reference.md")}#{kind.Name}";

    /// <summary>The page of one of the many kinds mods may override.</summary>
    /// <param name="kind">The kind.</param>
    private static string OwnPage(Kind kind)
    {
        var text = new StringBuilder($"# What the game offers mods' code: {kind.Name}\n\nWritten by the build from the game's own classes and their comments (`Shared/Generators/Mods`); not to be changed by hand.\n[All of the code](reference.md) · [All of the reference](README.md)\n");
        Told(text, kind, within: false);
        return text.ToString();
    }

    /// <summary>Writes all that is told of one kind.</summary>
    /// <param name="text">The page.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="within">Whether the page is that of all the kinds.</param>
    private static void Told(StringBuilder text, Kind kind, bool within)
    {
        text.Append($"\n## {kind.Name}\n\n{kind.Summary}\n");
        if (kind.Base is { } from)
            text.Append($"\nIt has all a [{from.Name}]({LinkTo(from, within)}) has.\n");
        if (IsOverridable(kind.Type))
            text.Append("\nA mod's code may take the place of any of what is under \"what your code may give\", for a thing whose data names the code. What it leaves out goes on as the game's own. The game's own of each is called by its name after `base_`, as `self:base_behave()`: given what the function takes, or, where that holds a hit, nothing, as it is given again what your function was. It is for your own thing alone.\n");
        Functions("What you can call", kind, kind.Offered, asked: false);
        Functions("What your code may give", kind, kind.Asked, asked: true);
        if (kind.Written is { } written)
            text.Append($"\n### {kind.Name}: what your code gives\n\n```lua\n{written}\n```\n");

        void Functions(string heading, Kind kind, List<Function> functions, bool asked)
        {
            if (functions.Count == 0)
                return;
            text.Append($"\n### {kind.Name}: {char.ToLowerInvariant(heading[0])}{heading.Substring(1)}\n");
            foreach (Function function in functions)
            {
                List<(string Name, string Type, bool Optional, string Says)> given = [.. function.Parameters.SelectMany(parameter => Parts(parameter.Name, parameter.Type)
                    .Select((part, at) => (part.Name, part.Neutral, parameter.Optional || parameter.Type.Nullable, OfPart(parameter.Type, at, parameter.Says))))];
                string names = string.Join(", ", given.Select(each => each.Name + (each.Optional ? "?" : "")));
                text.Append(asked ? $"\n#### `{function.Name}(self{(names.Length > 0 ? ", " + names : "")})`\n" : $"\n#### `self:{function.Name}({names})`\n");
                text.Append($"\n{function.Summary}\n");
                if (given.Count > 0)
                {
                    text.Append("\n| Given | Written as | What it is |\n| --- | --- | --- |\n");
                    foreach ((string name, string type, bool optional, string says) in given)
                        text.Append($"| `{name}` | {Cell(type)}{(optional ? "; may be left out" : "")} | {Cell(says)} |\n");
                }

                if (function.Result is not { } result)
                    continue;
                string gives = string.Join(", ", Parts("", result).Select(part => (part.Name.Length > 0 ? part.Name + ": " : "") + part.Neutral + (result.Nullable ? " or nil" : "")));
                text.Append($"\n**Gives** {gives}{(function.ResultSays.Length > 0 ? ": " + char.ToLowerInvariant(function.ResultSays[0]) + function.ResultSays.Substring(1) : ".")}\n");
            }
        }
    }

    /// <summary>Text as a cell of a table of a page holds it.</summary>
    /// <param name="text">The words, on one line.</param>
    private static string Cell(string text) => text.Replace("|", "\\|");

    /// <summary>A kind's or a record's name as Luau's types write one, each word begun with a capital.</summary>
    /// <param name="words">The name in lower-case words joined by underscores.</param>
    private static string Pascal(string words) => string.Concat(words.Split('_').Select(word => char.ToUpperInvariant(word[0]) + word.Substring(1)));

    /// <summary>The error of a member that cannot cross for one of its types (<see cref="Unsupported"/>).</summary>
    /// <param name="member">The marked member, where the error is shown.</param>
    /// <param name="type">The type of it, of a parameter or of what it gives back, that does not cross.</param>
    private static Diagnostic Refused(ISymbol member, ITypeSymbol type) =>
        Diagnostic.Create(Unsupported, member.Locations.FirstOrDefault() ?? Location.None, member.ContainingType.Name, member.Name, type.ToDisplayString());

    /// <summary>A marked member's summary, an error where it has none, and then a dash in its stead.</summary>
    /// <param name="member">The marked member.</param>
    /// <param name="diagnostics">What the error is added to.</param>
    private static string Checked(ISymbol member, List<Diagnostic> diagnostics)
    {
        string summary = Summary(member);
        if (summary.Length > 0)
            return summary;
        diagnostics.Add(Diagnostic.Create(Undocumented, member.Locations.FirstOrDefault() ?? Location.None, member.ContainingType.Name, member.Name));
        return "-";
    }

    /// <summary>What a member's comment says: its summary, of each thing it is given by its name, and of what it gives back.</summary>
    /// <param name="summary">Its summary as plain text; empty for none.</param>
    /// <param name="parameters">What it says of each parameter, by the parameter's name in the source.</param>
    /// <param name="returns">What it says is given back; empty for nothing.</param>
    private sealed class Comment(string summary, Dictionary<string, string> parameters, string returns)
    {
        /// <summary>The comment of what has none: every part of it is empty.</summary>
        public static Comment None { get; } = new("", [], "");

        /// <summary>What the member is or does, on one line; empty where its comment does not say.</summary>
        public string Summary { get; } = summary;

        /// <summary>What it gives back, on one line; empty where its comment does not say.</summary>
        public string Returns { get; } = returns;

        /// <summary>What is said of one of the things it is given; empty for nothing.</summary>
        /// <param name="parameter">The parameter's name as the source has it.</param>
        public string Of(string parameter) => parameters.TryGetValue(parameter, out string? says) ? says : "";
    }

    /// <summary>The comment of <paramref name="method"/>, which leaves out none of what it is given and gives back.</summary>
    /// <param name="method">A method marked for mods.</param>
    /// <param name="diagnostics">What an error is added to for each parameter, and for a result, its comment says nothing of.</param>
    private static Comment Told(IMethodSymbol method, List<Diagnostic> diagnostics)
    {
        Comment comment = CommentOf(method);
        Location at = method.Locations.FirstOrDefault() ?? Location.None;
        foreach (IParameterSymbol parameter in method.Parameters.Where(parameter => comment.Of(parameter.Name).Length == 0))
            diagnostics.Add(Diagnostic.Create(UndocumentedParameter, at, method.ContainingType.Name, method.Name, parameter.Name));
        if (!method.ReturnsVoid && comment.Returns.Length == 0)
            diagnostics.Add(Diagnostic.Create(UndocumentedResult, at, method.ContainingType.Name, method.Name));
        return comment;
    }

    /// <summary>What a class or a member is, as the summary of its comment says; empty where it has none.</summary>
    /// <param name="symbol">A class, a record's property or any marked member.</param>
    private static string Summary(ISymbol symbol) => CommentOf(symbol).Summary;

    /// <summary>The comment of <paramref name="symbol"/>, read from its source, each part as plain text on one line.</summary>
    /// <param name="symbol">Something of this project, whose source is at hand; one with no comment gives <see cref="Comment.None"/>.</param>
    private static Comment CommentOf(ISymbol symbol)
    {
        if (SourceOf(symbol) is not { } read)
            return Comment.None;
        var parameters = new Dictionary<string, string>();
        foreach (XElement parameter in read.Elements("param"))
            parameters[parameter.Attribute("name")!.Value] = Plain(parameter);
        return new Comment(Plain(read.Element("summary")), parameters, Plain(read.Element("returns")));
    }

    /// <summary>The comment of <paramref name="symbol"/> as its source has it; null where no part of it has one with a summary.</summary>
    /// <param name="symbol">Something of this project; of a class in several parts, the first part with a summary is read.</param>
    /// <returns>An element that holds the comment's own, its summary among them.</returns>
    internal static XElement? SourceOf(ISymbol symbol)
    {
        foreach (SyntaxReference reference in symbol.DeclaringSyntaxReferences)
        {
            // A constant is declared within the statement its comment stands before.
            SyntaxNode declared = reference.GetSyntax() is VariableDeclaratorSyntax { Parent.Parent: { } field } ? field : reference.GetSyntax();
            string comment = string.Join("\n", declared.GetLeadingTrivia().ToFullString().Split('\n').Select(line => line.Trim())
                .Where(line => line.StartsWith("///", StringComparison.Ordinal)).Select(line => line.Substring(3)));
            if (comment.IndexOf("<summary>", StringComparison.Ordinal) < 0)
                continue;
            return XElement.Parse($"<comment>{comment}</comment>", LoadOptions.PreserveWhitespace);
        }

        return null;
    }

    /// <summary>The text of a part of a comment, on one line: code in backticks, and what it names in the source by its last name, as words or as mods call it.</summary>
    /// <param name="part">One element of a comment, as its summary, with whatever it holds; null for a part the comment has not.</param>
    /// <returns>The text; empty for no part.</returns>
    internal static string Plain(XElement? part)
    {
        if (part is null)
            return "";
        var plain = new StringBuilder();
        Write(part);
        // A ticket's number says nothing to who reads this.
        string text = System.Text.RegularExpressions.Regex.Replace(plain.ToString(), @"\s*\((the owner's, [\d-]+, )?#\d+[^)]*\)", "");
        return string.Join(" ", text.Split([' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

        void Write(XElement element)
        {
            foreach (XNode node in element.Nodes())
            {
                if (node is XText text)
                    plain.Append(text.Value);
                else if (node is not XElement inner)
                    continue;
                else if (inner.Attribute("name") is { } named)
                    plain.Append($"`{Snake(named.Value)}`");
                else if ((inner.Attribute("cref") ?? inner.Attribute("langword")) is { } names && inner.IsEmpty)
                    plain.Append(Snake(names.Value.Split('(')[0].Split('.', ':').Last()).Replace('_', ' '));
                else if (inner.Name == "c" || inner.Name == "code")
                    plain.Append($"`{string.Join(" ", inner.Value.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries))}`");
                else
                    Write(inner);
            }
        }
    }

    /// <summary>A class's own properties and methods in the order its source has them, its parts by their files' paths; a partial method once.</summary>
    /// <param name="type">The class, whose bases' members are not among them.</param>
    private static IEnumerable<ISymbol> InOrder(INamedTypeSymbol type) => type.GetMembers()
        .Where(member => member is IPropertySymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary, PartialDefinitionPart: null })
        .OrderBy(member => member.Locations.FirstOrDefault()?.SourceTree?.FilePath ?? "", StringComparer.Ordinal)
        .ThenBy(member => member.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0);

    /// <summary>A parameter's default as generated code writes it, for code that leaves the parameter out.</summary>
    /// <param name="parameter">A parameter declared with a default.</param>
    private static string Default(IParameterSymbol parameter) => parameter.ExplicitDefaultValue switch
    {
        // Of its own type: a bare default takes the type of the value it stands beside, so an int? left out was 0, not
        // null, and every way to play's chance drawn with no seed (mode:random()) was drawn from the seed 0 (#5269).
        null => $"default({Name(parameter.Type)})",
        _ when parameter.Type.TypeKind == TypeKind.Enum => $"({Name(parameter.Type)}){parameter.ExplicitDefaultValue}",
        bool flag => flag ? "true" : "false",
        string text => SymbolDisplay.FormatLiteral(text, quote: true),
        _ => Convert.ToString(parameter.ExplicitDefaultValue, System.Globalization.CultureInfo.InvariantCulture)!,
    };

    /// <summary>How a value of <paramref name="type"/> crosses, or null where it does not.</summary>
    /// <param name="type">The type of a property, a parameter or a result, or of what a list or a record of them holds.</param>
    /// <param name="kinds">Every kind code knows, one of which a class must be of to cross.</param>
    /// <param name="things">The generated expression of what the code knows of things, through which a thing's handle is found.</param>
    /// <param name="whole">Whether it is of a class mods' code may override, all of which crosses: a class code knows nothing of is then handed to it to keep and give back.</param>
    private static Crossing? Cross(ITypeSymbol type, List<Kind> kinds, string things = "mod", bool whole = false)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped)
        {
            if (Cross(wrapped.TypeArguments[0], kinds, things, whole) is not { } inner)
                return null;
            return new Crossing(inner.Parts,
                inner.To is null ? null : value => [.. inner.To($"{value}.Value").Select(each => $"{value}.HasValue ? {each} : global::Engine.Scripting.ModValue.Nil")],
                inner.From, nullable: true, handle: inner.Handle);
        }

        if (whole && type is INamedTypeSymbol { IsTupleType: true } tuple)
            return Several(tuple, kinds, things);

        const string of = "global::Engine.Scripting.ModValue.Of";
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
                return One("boolean", "boolean", value => $"{of}({value})", from => $"{from}.Boolean");
            case SpecialType.System_Int32:
            case SpecialType.System_Int64:
                string reader = type.SpecialType == SpecialType.System_Int32 ? "WholeNumber" : "LongNumber";
                return One("number", "whole number", value => $"{of}((double){value})", from => $"global::Engine.Mods.ModValues.{reader}({from})");
            case SpecialType.System_UInt32 when whole:
                return One("number", "whole number", value => $"{of}((double){value})", from => $"checked((uint)global::Engine.Mods.ModValues.LongNumber({from}))");
            case SpecialType.System_Double:
                return One("number", "number", value => $"{of}({value})", from => $"{from}.Number");
            case SpecialType.System_Single:
                return One("number", "number", value => $"{of}((double){value})", from => $"(float){from}.Number");
            case SpecialType.System_String:
                bool absent = type.NullableAnnotation == NullableAnnotation.Annotated;
                return new Crossing([("", "string", "text")], value => [absent ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : {of}({value})" : $"{of}({value})"],
                    from => $"{from[0]}.Text", absent);
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            string[] words = [.. type.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue).Select(field => "\"" + Snake(field.Name) + "\"")];
            return One(string.Join(" | ", words), $"one of {string.Join(", ", words)}", value => $"global::Engine.Mods.ModValues.Word({value})", from => $"global::Engine.Mods.ModValues.Choice<{Name(type)}>({from})");
        }

        // A state machine is read by code as the name of the state it is in, as its words are written, and is not set:
        // a state is made with its own data, by the thing whose state it is.
        if (type is INamedTypeSymbol { Name: "StateMachine", IsGenericType: true } machine
            && machine.ContainingNamespace.ToDisplayString() == "Engine.Actors.Components")
        {
            bool unmade = type.NullableAnnotation == NullableAnnotation.Annotated;
            const string named = "global::Engine.Mods.ModValues.StateWord";
            return new Crossing([("", "string", "the name of the state it is in")],
                value => [unmade ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : {named}({value}.Name)" : $"{named}({value}.Name)"],
                null, unmade);
        }

        // A record crosses as a table of its fields (#5242); one that holds a thing code knows by its handle is only given to
        // code, through what that code knows of things.
        if (Mark(type, RecordAttribute) is not null && type is INamedTypeSymbol record)
        {
            string method = RecordMethod(record);
            bool none = type.NullableAnnotation == NullableAnnotation.Annotated;
            bool onlyTold = Fields(record, kinds).Any(field => field.Cross.Handle);
            return new Crossing([("", RecordName(record), $"table, a {RecordName(record)}")],
                value => [none ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : global::Engine.Mods.ModRecords.To{method}({value}, {things})" : $"global::Engine.Mods.ModRecords.To{method}({value}, {things})"],
                onlyTold ? null : from => $"global::Engine.Mods.ModRecords.From{method}({from[0]})", none, handle: onlyTold);
        }

        // A list crosses as a table of its values by 1 to their count; one keyed by text as a table of them by text.
        if (ItemsOf(type) is { } items && (whole ? Tabled(Cross(items, kinds, things, whole)) : Cross(items, kinds, things)) is { Parts.Count: 1, To: not null, From: not null } item)
        {
            bool none = type.NullableAnnotation == NullableAnnotation.Annotated;
            string Listed(string value) => $"global::Engine.Mods.ModValues.Listed({value}, item => {item.To("item")[0]})";
            string array = type is IArrayTypeSymbol ? ".ToArray()" : "";
            return new Crossing([("", $"{{{item.Parts[0].Luau}}}", $"table, a list of {item.Parts[0].Neutral}")],
                value => [none ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : {Listed(value)}" : Listed(value)],
                from => $"global::Engine.Mods.ModValues.ListOf({from[0]}, entry => {item.From(["entry"])}){array}", none, handle: item.Handle);
        }

        // A list of what is only given to code is only given to code.
        if (ItemsOf(type) is { } toldItems && Cross(toldItems, kinds, things, whole) is { Parts.Count: 1, To: not null, From: null, Handle: true } toldItem)
        {
            bool none = type.NullableAnnotation == NullableAnnotation.Annotated;
            string Listed(string value) => $"global::Engine.Mods.ModValues.Listed({value}, item => {toldItem.To("item")[0]})";
            return new Crossing([("", $"{{{toldItem.Parts[0].Luau}}}", $"table, a list of {toldItem.Parts[0].Neutral}")],
                value => [none ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : {Listed(value)}" : Listed(value)], null, none, handle: true);
        }

        if (TextKeyedOf(type) is { } keyed && Cross(keyed, kinds, things, whole) is { Parts.Count: 1, To: not null, From: not null } value)
        {
            bool none = type.NullableAnnotation == NullableAnnotation.Annotated;
            string Keyed(string each) => $"global::Engine.Mods.ModValues.Keyed({each}, item => {value.To("item")[0]})";
            return new Crossing([("", $"{{[string]: {value.Parts[0].Luau}}}", $"table of {value.Parts[0].Neutral} by text")],
                each => [none ? $"{each} is null ? global::Engine.Scripting.ModValue.Nil : {Keyed(each)}" : Keyed(each)],
                from => $"global::Engine.Mods.ModValues.KeyedOf({from[0]}, entry => {value.From(["entry"])})", none);
        }

        static string X(string value) => $"{of}({value}.X.ToNumber())";
        static string Y(string value) => $"{of}({value}.Y.ToNumber())";
        static string Pixels(string from) => $"global::Engine.Shared.Pixels.FromNumber({from}.Number)";
        switch (type.ToDisplayString())
        {
            case "Engine.Scripting.ModValue":
                return One("any", "any value", value => value, from => from);
            case "Engine.Shared.Pixels":
                return One("number", "number", value => $"{of}({value}.ToNumber())", Pixels);
            case "Engine.Shared.PixelPosition":
            case "Engine.Shared.PixelVelocity":
            case "Engine.Shared.PixelOffset":
                return new Crossing([("x", "number", "number"), ("y", "number", "number")], value => [X(value), Y(value)], from => $"new {Name(type)}({Pixels(from[0])}, {Pixels(from[1])})");
            case "Engine.Shared.PixelRect" when whole:
                return new Crossing([("left", "number", "whole number"), ("top", "number", "whole number"), ("width", "number", "whole number"), ("height", "number", "whole number")],
                    value => [$"{of}((double){value}.Left)", $"{of}((double){value}.Top)", $"{of}((double){value}.Width)", $"{of}((double){value}.Height)"],
                    from => $"new {Name(type)}({string.Join(", ", from.Select(each => $"global::Engine.Mods.ModValues.WholeNumber({each})"))})");
            case "Engine.Shared.Countdown" when whole:
                return One("number", "whole number of updates left", value => $"{of}((double){value}.Remaining)", from => $"global::Engine.Shared.Countdown.Of(global::Engine.Mods.ModValues.WholeNumber({from}))");
            case "Godot.Vector2I" when whole:
                return new Crossing([("x", "number", "whole number"), ("y", "number", "whole number")], value => [$"{of}((double){value}.X)", $"{of}((double){value}.Y)"],
                    from => $"new {Name(type)}(global::Engine.Mods.ModValues.WholeNumber({from[0]}), global::Engine.Mods.ModValues.WholeNumber({from[1]}))");
            case "Engine.Shared.Hit":
                return new Crossing([("damage", "number", "whole number"), ("kinds", "string", "text, the hit's kinds with a space between each"),
                    ("from_x", "number?", "number or nil, where it came from"), ("from_y", "number?", "number or nil, where it came from")],
                    value => [$"{of}((double){value}.Damage)", $"{of}(string.Join(' ', {value}.Kinds.Select(static kind => kind.Name)))",
                        $"{value}.From is {{ }} from{value} ? {X("from" + value)} : global::Engine.Scripting.ModValue.Nil", $"{value}.From is {{ }} down{value} ? {Y("down" + value)} : global::Engine.Scripting.ModValue.Nil"], null);
            case "Engine.Collision.Collider" or "Engine.Collision.Collider?" when whole:
                bool noPart = type.NullableAnnotation == NullableAnnotation.Annotated;
                return new Crossing([("", "string", "text, the name of the part")], value => [noPart ? $"{value} is null ? global::Engine.Scripting.ModValue.Nil : {of}({value}.Name.ToString())" : $"{of}({value}.Name.ToString())"],
                    from => $"global::Engine.Mods.ModClass.Part(self, {from[0]})", noPart);
            case "Engine.Collision.Collider":
                return One("string", "text, the name of the part", value => $"{of}({value}.Name.ToString())", null);
            case "Engine.Collision.MoveResult":
                return One("boolean", "boolean, whether it was stopped", value => $"{of}({value}.Blocked)", whole ? from => $"global::Engine.Mods.ModClass.Moved({from})" : null);
            case "Godot.Color" when whole:
                return new Crossing([("red", "number", "number, 0 to 1"), ("green", "number", "number, 0 to 1"), ("blue", "number", "number, 0 to 1"), ("alpha", "number", "number, 0 to 1")],
                    value => [$"{of}((double){value}.R)", $"{of}((double){value}.G)", $"{of}((double){value}.B)", $"{of}((double){value}.A)"],
                    from => $"new {Name(type)}((float){from[0]}.Number, (float){from[1]}.Number, (float){from[2]}.Number, (float){from[3]}.Number)");
            case "Godot.Rect2I" when whole:
                return new Crossing([("left", "number", "whole number"), ("top", "number", "whole number"), ("width", "number", "whole number"), ("height", "number", "whole number")],
                    value => [$"{of}((double){value}.Position.X)", $"{of}((double){value}.Position.Y)", $"{of}((double){value}.Size.X)", $"{of}((double){value}.Size.Y)"],
                    from => $"new {Name(type)}({string.Join(", ", from.Select(each => $"global::Engine.Mods.ModValues.WholeNumber({each})"))})");
        }

        // What else a class mods' code may override has: a set of values of the game's, or something to be run, is code's to keep and to give back.
        if (whole && type is { TypeKind: TypeKind.Struct or TypeKind.Delegate or TypeKind.TypeParameter, IsRefLikeType: false })
            return GamesOwn(type, things);

        if (type.TypeKind is TypeKind.Class or TypeKind.Interface)
        {
            Kind? kind = KindOf(type, kinds);
            bool absent = type.NullableAnnotation == NullableAnnotation.Annotated || kind is null;
            if (kind is null && whole)
                return GamesOwn(type, things);

            if (kind is null && type.TypeKind == TypeKind.Class)
                return null;
            string named = kind is null ? "any" : Pascal(kind.Name);
            return new Crossing([("", named, kind?.Name ?? "a thing of any kind")], value => [$"{things}.HandleOf({value})"],
                kind is null ? null : from => $"mod.The<{Name(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated))}>({from[0]})", absent, handle: true);
        }

        return null;

        static Crossing One(string luau, string neutral, Func<string, string>? to, Func<string, string>? from) =>
            new([("", luau, neutral)], to is null ? null : value => [to(value)], from is null ? null : places => from(places[0]));
    }

    /// <summary>A type as generated code writes it (<see cref="TypeFormat"/>).</summary>
    /// <param name="type">Any type, that of a method that gives nothing among them.</param>
    private static string Name(ITypeSymbol type) => type.SpecialType == SpecialType.System_Void ? "void" : type.ToDisplayString(TypeFormat);

    /// <summary>What code calls a record (<c>[ModRecord]</c>), as its types write it.</summary>
    /// <param name="record">A record so marked, whose mark gives the name.</param>
    private static string RecordName(INamedTypeSymbol record) => Pascal((string)Mark(record, RecordAttribute)!.ConstructorArguments[0].Value!);

    /// <summary>The name of what reads and writes a record (<c>ModRecords.To…</c>, <c>From…</c>): its full name without dots.</summary>
    /// <param name="record">A record marked to cross, or one that may be null, whose methods are the same.</param>
    private static string RecordMethod(INamedTypeSymbol record) => record.ToDisplayString().Replace(".", "").Replace("?", "");

    /// <summary>What a list's values are, for a list, an array or a read-only list of them; null for anything else.</summary>
    /// <param name="type">Any type; text is no list of its letters.</param>
    private static ITypeSymbol? ItemsOf(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return array.ElementType;
        if (type is INamedTypeSymbol { IsGenericType: true } named && named.TypeArguments.Length == 1
            && named.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.List<T>")
            return named.TypeArguments[0];
        return null;
    }

    /// <summary>What a table keyed by text holds, for a dictionary or a read-only one keyed by text; null for anything else.</summary>
    /// <param name="type">Any type; a dictionary with keys of another kind does not cross.</param>
    private static ITypeSymbol? TextKeyedOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true } named && named.TypeArguments.Length == 2 && named.TypeArguments[0].SpecialType == SpecialType.System_String
        && named.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>" or "System.Collections.Generic.Dictionary<TKey, TValue>"
            ? named.TypeArguments[1] : null;

    /// <summary>A record's fields: each public property of it that crosses as one value, in the order it declares them.</summary>
    /// <param name="record">A record marked to cross; a property of it that does not cross is left out here, and is an error elsewhere.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing it holds crosses.</param>
    private static IEnumerable<(IPropertySymbol Property, Crossing Cross)> Fields(INamedTypeSymbol record, List<Kind> kinds) =>
        record.GetMembers().OfType<IPropertySymbol>()
            .Where(property => property.DeclaredAccessibility == Accessibility.Public && !property.IsStatic && !property.IsIndexer && property.Name != "EqualityContract")
            .Select(property => (property, Cross(property.Type, kinds)))
            .Where(field => field.Item2 is { Parts.Count: 1, To: not null } cross && (cross.From is not null || cross.Handle))
            .Select(field => (field.property, field.Item2!));

    /// <summary>
    /// What reads and writes every record (<c>[ModRecord]</c>): each to a table of its fields, and from one, by its
    /// constructor where it has one that takes every field, and otherwise by setting each.
    /// </summary>
    /// <param name="records">The records marked to cross.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing one holds crosses.</param>
    /// <param name="diagnostics">What each public property that does not cross is added to.</param>
    /// <returns>The generated file's text.</returns>
    private static string Records(List<INamedTypeSymbol> records, List<Kind> kinds, List<Diagnostic> diagnostics)
    {
        var code = new StringBuilder();
        code.AppendLine("// <auto-generated/> by Engine.Mods.Generator from what the game's classes mark for mods.");
        code.AppendLine("#nullable enable");
        code.AppendLine("namespace Engine.Mods;");
        code.AppendLine();
        code.AppendLine("/// <summary>Every record that crosses to mods' code as a table, to one and from one, field by field (#5242).</summary>");
        code.AppendLine("internal static class ModRecords");
        code.AppendLine("{");
        foreach (INamedTypeSymbol record in records)
        {
            string method = RecordMethod(record), type = Name(record), name = RecordName(record);
            List<(IPropertySymbol Property, Crossing Cross)> fields = [.. Fields(record, kinds)];
            foreach (IPropertySymbol refused in record.GetMembers().OfType<IPropertySymbol>().Where(property => property.DeclaredAccessibility == Accessibility.Public && !property.IsStatic
                && property.Name != "EqualityContract" && !fields.Any(field => SymbolEqualityComparer.Default.Equals(field.Property, property))))
                diagnostics.Add(Refused(refused, refused.Type));
            code.AppendLine($"    public static global::Engine.Scripting.ModValue To{method}({type} value, global::Engine.Mods.ModThings mod)");
            code.AppendLine("    {");
            code.AppendLine("        var fields = new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<global::Engine.Scripting.ModValue, global::Engine.Scripting.ModValue>>();");
            foreach ((IPropertySymbol property, Crossing cross) in fields)
            {
                string add = $"fields.Add(new(global::Engine.Scripting.ModValue.Of(\"{Snake(property.Name)}\"), {cross.To!($"value.{property.Name}")[0]}));";
                code.AppendLine(cross.Nullable ? $"        if (value.{property.Name} is not null) {add}" : $"        {add}");
            }

            code.AppendLine("        return global::Engine.Scripting.ModValue.Of(fields);");
            code.AppendLine("    }");
            code.AppendLine();

            // One that holds a thing code knows by its handle is only given to code.
            if (fields.Any(field => field.Cross.Handle))
                continue;
            code.AppendLine($"    public static {type} From{method}(global::Engine.Scripting.ModValue table)");
            code.AppendLine("    {");
            code.AppendLine($"        var fields = global::Engine.Mods.ModValues.FieldsOf(table, \"{name}\");");
            string Read((IPropertySymbol Property, Crossing Cross) field)
            {
                string snake = Snake(field.Property.Name);
                string read = field.Cross.From!([$"global::Engine.Mods.ModValues.Field(fields, \"{snake}\", \"{name}\")"]);
                return field.Cross.Nullable ? $"global::Engine.Mods.ModValues.Lacks(fields, \"{snake}\") ? null : {read}" : read;
            }

            IMethodSymbol? whole = record.InstanceConstructors.FirstOrDefault(made => made.Parameters.Length == fields.Count && made.Parameters.All(parameter =>
                fields.Any(field => string.Equals(field.Property.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))));
            if (whole is not null)
            {
                IEnumerable<string> given = whole.Parameters.Select(parameter => Read(fields.First(field => string.Equals(field.Property.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))));
                code.AppendLine($"        return new {type}({string.Join(", ", given)});");
            }
            else
            {
                code.AppendLine($"        return new {type}");
                code.AppendLine("        {");
                foreach ((IPropertySymbol Property, Crossing Cross) field in fields)
                    code.AppendLine($"            {field.Property.Name} = {Read(field)},");
                code.AppendLine("        };");
            }

            code.AppendLine("    }");
            code.AppendLine();
        }

        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>The beginning of another part of <paramref name="type"/>, down to its opening brace.</summary>
    /// <param name="type">The class added to, which is partial and in no other type.</param>
    private static StringBuilder Begin(INamedTypeSymbol type)
    {
        var code = new StringBuilder();
        code.AppendLine("// <auto-generated/> by Engine.Mods.Generator from what the class and its bases mark for mods.");
        code.AppendLine("#nullable enable");
        code.AppendLine("using System.Linq;");
        code.AppendLine();
        code.AppendLine($"namespace {type.ContainingNamespace.ToDisplayString()};");
        code.AppendLine();
        code.AppendLine($"partial class {type.Name}{(type.IsGenericType ? $"<{string.Join(", ", type.TypeParameters.Select(parameter => parameter.Name))}>" : "")}");
        code.AppendLine("{");
        return code;
    }

    /// <summary>A name in lower-case words joined by underscores.</summary>
    /// <param name="name">A name as the source declares it, as "FiresShot"; a run of capitals is one word, its last beginning the next.</param>
    internal static string Snake(string name)
    {
        var snake = new StringBuilder();
        for (int at = 0; at < name.Length; at++)
        {
            char letter = name[at];
            if (char.IsUpper(letter) && at > 0 && (!char.IsUpper(name[at - 1]) || (at + 1 < name.Length && char.IsLower(name[at + 1]))))
                snake.Append('_');
            snake.Append(char.ToLowerInvariant(letter));
        }

        return snake.ToString();
    }
}
