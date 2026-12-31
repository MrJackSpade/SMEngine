using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Engine.Checks.Generator;

/// <summary>
/// Writes the list of every check in the project (<c>Engine.Tests.FoundChecks.All</c>), which the test runner runs: each
/// method marked <c>[Check]</c>, by its class's name and its own, the file it is written in, whether it splits its cases,
/// and a call of it on a new one of its class. Checks are found here, as the project is compiled, and not by reflection as
/// it runs (the owner's order, 2026-12-30, that no code but a compiler extension use reflection). A project with no
/// <c>CheckAttribute</c> is given nothing. A check that cannot be called so is a compile error.
/// </summary>
[Generator]
public sealed class ChecksGenerator : IIncrementalGenerator
{
    /// <summary>The attribute that marks a check.</summary>
    private const string Attribute = "Engine.Tests.CheckAttribute";

    /// <summary>A check the runner cannot call.</summary>
    private static readonly DiagnosticDescriptor CannotRun = new(
        "RCK0001", "A [Check] cannot be run",
        "{0} is marked [Check] but {1}; a check is a public, parameterless method that gives nothing, of a public class that is not abstract or generic and has a public parameterless constructor",
        "Checks", DiagnosticSeverity.Error, true);

    /// <summary>How generated code writes a type: from the global namespace.</summary>
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    /// <summary>One check as it is found.</summary>
    /// <param name="Class">Its class as generated code writes it.</param>
    /// <param name="ClassName">Its class's own name.</param>
    /// <param name="Sorted">Its class's full name, which the checks are ordered by, and then by their names.</param>
    /// <param name="Method">Its name.</param>
    /// <param name="File">The file it is written in.</param>
    /// <param name="SplitsCases">Whether it splits its cases among the processes run side by side.</param>
    /// <param name="Wrong">What stops it being run, with where; null where nothing does.</param>
    private sealed class Found(string @class, string className, string sorted, string method, string file, bool splitsCases, (string What, Location Where)? wrong)
    {
        public string Class { get; } = @class;
        public string ClassName { get; } = className;
        public string Sorted { get; } = sorted;
        public string Method { get; } = method;
        public string File { get; } = file;
        public bool SplitsCases { get; } = splitsCases;
        public (string What, Location Where)? Wrong { get; } = wrong;
    }

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Found> checks = context.SyntaxProvider.ForAttributeWithMetadataName(
            Attribute,
            static (node, _) => true,
            static (attributed, _) => Of((IMethodSymbol)attributed.TargetSymbol, attributed.Attributes[0], attributed.TargetNode));
        IncrementalValueProvider<bool> hasChecks = context.CompilationProvider.Select(static (compilation, _) => compilation.GetTypeByMetadataName(Attribute) is not null);
        context.RegisterSourceOutput(checks.Collect().Combine(hasChecks), static (output, found) => Write(output, found.Left, found.Right));
    }

    /// <summary>The check <paramref name="method"/> is.</summary>
    /// <param name="method">The method marked.</param>
    /// <param name="attribute">Its <c>[Check]</c>.</param>
    /// <param name="node">Where it is written.</param>
    private static Found Of(IMethodSymbol method, AttributeData attribute, SyntaxNode node)
    {
        INamedTypeSymbol type = method.ContainingType;
        bool splits = attribute.NamedArguments.Any(argument => argument.Key == "SplitsCases" && argument.Value.Value is true);
        string? wrong =
            method.DeclaredAccessibility != Accessibility.Public ? "is not public"
            : method.IsStatic ? "is static"
            : method.Parameters.Length > 0 ? "takes arguments"
            : !method.ReturnsVoid ? "gives something"
            : method.IsGenericMethod ? "is generic"
            : type.IsAbstract || type.IsGenericType ? $"{type.Name} is abstract or generic"
            : !IsReachable(type) ? $"{type.Name} is not public"
            : !type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility == Accessibility.Public) ? $"{type.Name} has no public parameterless constructor"
            : null;
        return new Found(
            type.ToDisplayString(TypeFormat), type.Name, type.ToDisplayString(), method.Name, node.SyntaxTree.FilePath, splits,
            wrong is null ? null : (wrong, node.GetLocation()));
    }

    /// <summary>Whether <paramref name="type"/>, and each type it is in, is public.</summary>
    /// <param name="type">The type.</param>
    private static bool IsReachable(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (at.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
                return false;
        }

        return true;
    }

    /// <summary>Writes the list, or reports each check that cannot be run.</summary>
    /// <param name="output">Where it is written.</param>
    /// <param name="found">The checks found.</param>
    /// <param name="hasChecks">Whether the project has checks at all.</param>
    private static void Write(SourceProductionContext output, ImmutableArray<Found> found, bool hasChecks)
    {
        if (!hasChecks)
            return;
        bool fails = false;
        foreach (Found check in found)
        {
            if (check.Wrong is { } wrong)
            {
                output.ReportDiagnostic(Diagnostic.Create(CannotRun, wrong.Where, $"{check.ClassName}.{check.Method}", wrong.What));
                fails = true;
            }
        }

        if (fails)
            return;

        var code = new StringBuilder();
        code.AppendLine("// <auto-generated/> by Engine.Checks.Generator: every check of the project, which the test runner runs.");
        code.AppendLine("#nullable enable");
        code.AppendLine("namespace Engine.Tests;");
        code.AppendLine();
        code.AppendLine("/// <summary>Every check of the project, ordered by its class's full name and then its own.</summary>");
        code.AppendLine("internal static class FoundChecks");
        code.AppendLine("{");
        code.AppendLine("    /// <summary>The checks.</summary>");
        code.AppendLine("    internal static global::System.Collections.Generic.IReadOnlyList<global::Engine.Tests.FoundCheck> All { get; } =");
        code.AppendLine("    [");
        IEnumerable<Found> ordered = found
            .OrderBy(check => check.Sorted, System.StringComparer.Ordinal)
            .ThenBy(check => check.Method, System.StringComparer.Ordinal);
        foreach (Found check in ordered)
        {
            code.AppendLine(
                $"        new(\"{check.ClassName}\", \"{check.Method}\", {Literal(check.File)}, {(check.SplitsCases ? "true" : "false")}, static () => new {check.Class}().{check.Method}()),");
        }

        code.AppendLine("    ];");
        code.AppendLine("}");
        output.AddSource("FoundChecks.g.cs", code.ToString());
    }

    /// <summary>Text as a C# verbatim string.</summary>
    /// <param name="text">The text.</param>
    private static string Literal(string text) => "@\"" + text.Replace("\"", "\"\"") + "\"";
}
