using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Engine.GodotClasses.Generator;

/// <summary>
/// Lists the Godot classes a game's code names, by the names Godot gives them, for the build profile its Android engine is
/// built with (Tools/AndroidEngine/BuildProfile.cs, the editor's "force detect" field): every class of Godot's own namespace
/// in GodotSharp that the code names, is made from, or has in what it declares or calls. Written only for a project that asks
/// (<c>WritesGodotClasses</c>), as a file of comment lines the build saves (<c>GodotClassesNamed.g.cs</c>, each "//| " and a
/// class), which the tool reads: nothing is loaded or read back from the compiled game, which would be reflection (the
/// owner's order, 2026-12-30).
/// </summary>
[Generator]
public sealed class GodotClassesGenerator : IIncrementalGenerator
{
    /// <summary>The attribute by which GodotSharp names a class Godot calls otherwise.</summary>
    private const string ClassNameAttribute = "Godot.GodotClassNameAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<bool> asked = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.WritesGodotClasses", out string? writes) && writes == "true");
        context.RegisterSourceOutput(context.CompilationProvider.Combine(asked), static (output, given) =>
        {
            if (given.Right)
                output.AddSource("GodotClassesNamed.g.cs", Listed(Named(given.Left, output.CancellationToken)));
        });
    }

    /// <summary>The Godot classes <paramref name="compilation"/>'s code names, by Godot's names, in order.</summary>
    /// <param name="compilation">The game's code.</param>
    /// <param name="cancel">Asks the work to stop.</param>
    private static IReadOnlyList<string> Named(Compilation compilation, CancellationToken cancel)
    {
        var found = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (SyntaxNode node in tree.GetRoot(cancel).DescendantNodes())
            {
                cancel.ThrowIfCancellationRequested();
                ISymbol? symbol = node switch
                {
                    SimpleNameSyntax name => model.GetSymbolInfo(name, cancel).Symbol,
                    BaseTypeDeclarationSyntax declared => model.GetDeclaredSymbol(declared, cancel),
                    MemberDeclarationSyntax member => model.GetDeclaredSymbol(member, cancel),
                    _ => null,
                };
                if (symbol is not null)
                    Take(symbol, found);
            }
        }

        return [.. found.Where(IsGodots).Select(GodotNameOf).Distinct().OrderBy(name => name, System.StringComparer.Ordinal)];
    }

    /// <summary>Takes the types a symbol names: itself, or the type it is in and those of what it holds, takes and gives.</summary>
    /// <param name="symbol">What a name means, or what the code declares.</param>
    /// <param name="found">Where the types are put.</param>
    private static void Take(ISymbol symbol, HashSet<INamedTypeSymbol> found)
    {
        switch (symbol)
        {
            case INamedTypeSymbol type:
                TakeType(type, found);
                if (type.BaseType is { } from)
                    TakeType(from, found);
                foreach (INamedTypeSymbol shown in type.Interfaces)
                    TakeType(shown, found);
                break;
            case IMethodSymbol method:
                TakeType(method.ContainingType, found);
                TakeType(method.ReturnType, found);
                foreach (IParameterSymbol parameter in method.Parameters)
                    TakeType(parameter.Type, found);
                break;
            case IPropertySymbol property:
                TakeType(property.ContainingType, found);
                TakeType(property.Type, found);
                break;
            case IFieldSymbol field:
                TakeType(field.ContainingType, found);
                TakeType(field.Type, found);
                break;
            case IEventSymbol happening:
                TakeType(happening.ContainingType, found);
                TakeType(happening.Type, found);
                break;
        }
    }

    /// <summary>Takes a type, and the types it is made of: its arguments, and what an array or pointer is of.</summary>
    /// <param name="type">The type.</param>
    /// <param name="found">Where the types are put.</param>
    private static void TakeType(ITypeSymbol? type, HashSet<INamedTypeSymbol> found)
    {
        switch (type)
        {
            case INamedTypeSymbol named:
                if (!found.Add(named.OriginalDefinition))
                    return;
                foreach (ITypeSymbol argument in named.TypeArguments)
                    TakeType(argument, found);
                if (named.ContainingType is { } outer)
                    TakeType(outer, found);
                break;
            case IArrayTypeSymbol array:
                TakeType(array.ElementType, found);
                break;
            case IPointerTypeSymbol pointer:
                TakeType(pointer.PointedAtType, found);
                break;
        }
    }

    /// <summary>Whether a type is one of Godot's classes as GodotSharp gives them: declared in Godot's own namespace, in no other type.</summary>
    /// <param name="type">The type.</param>
    private static bool IsGodots(INamedTypeSymbol type) =>
        type.ContainingType is null && type.ContainingNamespace?.ToDisplayString() == "Godot" && type.ContainingAssembly?.Name == "GodotSharp";

    /// <summary>The name Godot gives a class: the one GodotSharp names it by, where it calls it otherwise, or its own.</summary>
    /// <param name="type">The class.</param>
    private static string GodotNameOf(INamedTypeSymbol type) =>
        type.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == ClassNameAttribute)?.ConstructorArguments.FirstOrDefault().Value as string
        ?? type.Name;

    /// <summary>The classes as the build saves them: a line of comment each, "//| " and the class, after a first that says what it is.</summary>
    /// <param name="names">The classes.</param>
    private static string Listed(IReadOnlyList<string> names)
    {
        var code = new StringBuilder("// <auto-generated/> by Engine.GodotClasses.Generator: the Godot classes the game's code names, which Tools/AndroidEngine/BuildProfile.cs reads.\n");
        foreach (string name in names)
            code.Append("//| ").Append(name).Append('\n');
        return code.ToString();
    }
}
