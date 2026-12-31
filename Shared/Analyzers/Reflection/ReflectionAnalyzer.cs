using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Engine.Reflection.Analyzer;

/// <summary>
/// Refuses reflection: the owner's order, 2026-12-30, "I wanted ALL reflection banned. Not just private members.
/// Reflection is a fucking accident waiting to happen", and "The only thing that would be allowed to use reflection is
/// other code analyzers". Every name the code writes is resolved to what it means, and the build fails where that is:
/// <list type="bullet">
/// <item>anything of <c>System.Reflection</c> or a namespace in it, the namespace itself among them (a <c>using</c> of it);</item>
/// <item><c>Activator</c>, <c>AssemblyLoadContext</c>, <c>[UnsafeAccessor]</c> and the attributes that keep members for reflection;</item>
/// <item>a member of <c>Type</c> that looks into what a type holds or makes one: everything but its identity and its name;</item>
/// <item>the attributes read while the game runs (<c>Attribute.GetCustomAttribute</c>), a delegate's method or a call through it by its arguments;</item>
/// <item>any member the libraries mark as needing what reflection needs (<c>RequiresUnreferencedCode</c>, <c>RequiresDynamicCode</c>);</item>
/// <item><c>dynamic</c>, which is bound by reflection as the game runs.</item>
/// </list>
/// A project that is itself a compiler extension, one that builds against the compiler, is not looked at: they alone may.
/// Code a generator writes is not looked at either; the generators write none of it.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReflectionAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The one finding: code that uses reflection.</summary>
    private static readonly DiagnosticDescriptor UsesReflection = new(
        "RRF0001",
        "Reflection is not used",
        "{0} is reflection, which no project but a compiler extension may use: call what is meant by its name, or have a generator write the code",
        "Reflection",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Types that are reflection by what they are, outside <c>System.Reflection</c>.</summary>
    private static readonly ImmutableHashSet<string> ReflectionTypes = ImmutableHashSet.Create(
        "System.Activator",
        "System.Runtime.Loader.AssemblyLoadContext",
        "System.Runtime.CompilerServices.UnsafeAccessorAttribute",
        "System.Runtime.CompilerServices.UnsafeAccessorTypeAttribute",
        "System.Runtime.CompilerServices.UnsafeAccessorKind",
        "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute",
        "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes",
        "System.Diagnostics.CodeAnalysis.DynamicDependencyAttribute");

    /// <summary>What of a <c>Type</c> is not reflection: which type it is, and its name, as an error says it.</summary>
    private static readonly ImmutableHashSet<string> TypeIdentity = ImmutableHashSet.Create(
        "Name", "FullName", "Namespace", "ToString", "Equals", "GetHashCode", "op_Equality", "op_Inequality");

    /// <summary>The members of <c>Attribute</c> that read attributes while the game runs.</summary>
    private static readonly ImmutableHashSet<string> AttributeReading = ImmutableHashSet.Create(
        "GetCustomAttribute", "GetCustomAttributes", "IsDefined");

    /// <summary>The members of a delegate that reach its method, or call it by an array of its arguments.</summary>
    private static readonly ImmutableHashSet<string> DelegateReflection = ImmutableHashSet.Create(
        "Method", "DynamicInvoke", "CreateDelegate", "GetMethodInfo");

    /// <summary>The attributes by which the libraries mark a member that needs what reflection needs.</summary>
    private static readonly ImmutableHashSet<string> NeedsReflection = ImmutableHashSet.Create(
        "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute",
        "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(UsesReflection);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // A compiler extension builds against the compiler, and may use reflection.
            if (start.Compilation.ReferencedAssemblyNames.Any(name => name.Name == "Microsoft.CodeAnalysis"))
                return;
            start.RegisterSyntaxNodeAction(Look, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
        });
    }

    /// <summary>Reports a name that means reflection.</summary>
    /// <param name="context">The name, and what it is in.</param>
    private static void Look(SyntaxNodeAnalysisContext context)
    {
        var name = (SimpleNameSyntax)context.Node;
        SymbolInfo info = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken);
        ISymbol? symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        if (symbol is null)
            return;
        if (IsReflection(symbol, name, context.SemanticModel, context.CancellationToken))
            context.ReportDiagnostic(Diagnostic.Create(UsesReflection, name.GetLocation(), Said(symbol)));
    }

    /// <summary>Whether <paramref name="symbol"/>, written as <paramref name="name"/>, is reflection.</summary>
    /// <param name="symbol">What the name means.</param>
    /// <param name="name">The name as written.</param>
    /// <param name="model">What the code means.</param>
    /// <param name="cancellation">Asks the analysis to stop.</param>
    private static bool IsReflection(ISymbol symbol, SimpleNameSyntax name, SemanticModel model, System.Threading.CancellationToken cancellation)
    {
        if (symbol is IDynamicTypeSymbol)
            return true;
        if (symbol is INamespaceSymbol space)
            return IsReflectionNamespace(space);

        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } made)
            symbol = made.ContainingType;
        INamedTypeSymbol? type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
        if (type is null)
            return false;

        // A Type's name, read off a Type: MemberInfo declares it, and it is not reflection.
        if (symbol is IPropertySymbol && TypeIdentity.Contains(symbol.Name) && IsReceiverAType(name, model, cancellation))
            return false;

        if (IsReflectionNamespace(type.ContainingNamespace) || ReflectionTypes.Contains(Full(type)))
            return true;
        if (!ReferenceEquals(symbol, type))
        {
            switch (Full(type))
            {
                case "System.Type":
                    return !TypeIdentity.Contains(symbol.Name);
                case "System.Attribute":
                    return AttributeReading.Contains(symbol.Name);
                case "System.Delegate":
                case "System.MulticastDelegate":
                    return DelegateReflection.Contains(symbol.Name);
            }

            if (symbol is IMethodSymbol method && DelegateReflection.Contains(method.Name) && method.IsExtensionMethod
                && Full(method.ContainingType) == "System.Reflection.RuntimeReflectionExtensions")
                return true;
        }

        return MarkedAsNeedingReflection(symbol);
    }

    /// <summary>Whether a member, or what it is a part of, is marked as needing what reflection needs.</summary>
    /// <param name="symbol">The member.</param>
    private static bool MarkedAsNeedingReflection(ISymbol symbol)
    {
        ISymbol marked = symbol is IMethodSymbol { ReducedFrom: { } reduced } ? reduced : symbol;
        if (marked is IMethodSymbol { OriginalDefinition: { } original })
            marked = original;
        return marked.GetAttributes().Any(attribute => attribute.AttributeClass is { } kind && NeedsReflection.Contains(Full(kind)))
            || (marked is IMethodSymbol { AssociatedSymbol: { } property }
                && property.GetAttributes().Any(attribute => attribute.AttributeClass is { } kind && NeedsReflection.Contains(Full(kind))));
    }

    /// <summary>Whether <paramref name="name"/> is read off something that is a <c>Type</c>.</summary>
    /// <param name="name">The name as written.</param>
    /// <param name="model">What the code means.</param>
    /// <param name="cancellation">Asks the analysis to stop.</param>
    private static bool IsReceiverAType(SimpleNameSyntax name, SemanticModel model, System.Threading.CancellationToken cancellation)
    {
        ExpressionSyntax? receiver = name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            MemberBindingExpressionSyntax binding when binding.Parent?.Parent is ConditionalAccessExpressionSyntax conditional => conditional.Expression,
            _ => null,
        };
        return receiver is not null && model.GetTypeInfo(receiver, cancellation).Type is { } received && Full(received) == "System.Type";
    }

    /// <summary>Whether a namespace is <c>System.Reflection</c> or one within it.</summary>
    /// <param name="space">The namespace.</param>
    private static bool IsReflectionNamespace(INamespaceSymbol? space)
    {
        string full = space?.ToDisplayString() ?? "";
        return full == "System.Reflection" || full.StartsWith("System.Reflection.", System.StringComparison.Ordinal);
    }

    /// <summary>A symbol's full name, with no namespace alias or generic arguments.</summary>
    /// <param name="symbol">The symbol.</param>
    private static string Full(ISymbol symbol) =>
        symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
            .WithGenericsOptions(SymbolDisplayGenericsOptions.None));

    /// <summary>The symbol as the finding names it.</summary>
    /// <param name="symbol">The symbol.</param>
    private static string Said(ISymbol symbol) => symbol switch
    {
        IDynamicTypeSymbol => "dynamic",
        INamespaceSymbol space => space.ToDisplayString(),
        INamedTypeSymbol type => Full(type),
        _ => $"{(symbol.ContainingType is { } owner ? Full(owner) : "")}.{symbol.Name}",
    };
}
