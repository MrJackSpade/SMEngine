using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Engine.Mods.Generator;

/// <content>
/// What a class marked <c>[ModOverridable]</c> is given: a class deriving from it, which has a mod's code answer any member
/// the code has a function for and goes on as the class does for every other; and, in the class's own part, what lets code
/// call its members and read and set its fields.
/// </content>
public sealed partial class ModApiGenerator
{
    /// <summary>The full names of the marks of a class mods' code may override, and of what code calls a member by.</summary>
    private const string OverridableAttribute = Space + "ModOverridableAttribute", NameAttribute = Space + "ModNameAttribute";

    /// <summary>What the class deriving from an overridable one is called: this, and then the class's own name.</summary>
    private const string Modded = "Modded";

    /// <summary>The error of a member of an overridable class that is not virtual; given its class, its name and what it is instead.</summary>
    private static readonly DiagnosticDescriptor NotVirtual = new(
        "RM0011", "A member of a class mods may override is not virtual", "{0}.{1} is {2}: everything of a class marked [ModOverridable] is virtual, so that a mod's code may take its place",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of two members or fields code would call by one name; given the class, the later member, the name and the earlier member.</summary>
    private static readonly DiagnosticDescriptor NameTaken = new(
        "RM0012", "Two members of a class mods may override have one name to code", "{0}.{1} is \"{2}\" to code, which {3} is already: give one of them another name, a method or a property with [ModName]",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The error of an overridable class nothing can derive from; given its name.</summary>
    private static readonly DiagnosticDescriptor CannotDerive = new(
        "RM0013", "A class mods may override cannot be derived from", "{0} is marked [ModOverridable], and is sealed, static, within another class, or generic and not abstract",
        "Mods", DiagnosticSeverity.Error, true);

    /// <summary>The interface of whose data names code for what is made for them (<c>INamesModCode</c>).</summary>
    private const string NamesCode = "global::" + Space + "INamesModCode";

    /// <summary>
    /// Whether things of an overridable class are made by its generated <c>Of</c>: one that is no object of Godot's, which no
    /// scene and no data file of its own makes, as a player's state.
    /// </summary>
    /// <param name="type">An overridable class.</param>
    private static bool IsMadeByOf(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? each = type; each is not null; each = each.BaseType)
        {
            if (each.ToDisplayString() == "Godot.GodotObject")
                return false;
        }

        return true;
    }

    /// <summary>The constructors a class declares, in the order its source has them, one that takes the least first.</summary>
    /// <param name="type">An overridable class.</param>
    private static List<IMethodSymbol> Constructors(INamedTypeSymbol type) =>
        [.. type.InstanceConstructors.OrderBy(made => made.Parameters.Length).ThenBy(made => made.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0)];

    /// <summary>What a constructor is given, as it is declared, each with its default.</summary>
    /// <param name="made">The constructor.</param>
    private static string DeclaredBy(IMethodSymbol made) => string.Concat(made.Parameters.Select(each => $", {Name(each.Type)} {Escaped(each.Name)}{(each.HasExplicitDefaultValue ? " = " + Default(each) : "")}"));

    /// <summary>
    /// Writes, within the class's own part, how a thing of it is made: as the class generated from it where the data of whom it
    /// is made for names code for it, and as itself where it does not.
    /// </summary>
    /// <param name="code">The generated file, within the class.</param>
    /// <param name="type">The class (<see cref="IsMadeByOf"/>).</param>
    /// <param name="kind">Its kind's name to code.</param>
    private static void WriteOf(StringBuilder code, INamedTypeSymbol type, string kind)
    {
        foreach (IMethodSymbol made in Constructors(type))
        {
            string passed = string.Join(", ", made.Parameters.Select(each => Escaped(each.Name)));
            code.AppendLine($"    /// <summary>A <see cref=\"{type.Name}\"/> for <paramref name=\"modOwner\"/>: with their mod's code for it, where their data names any.</summary>");
            code.AppendLine($"    public static {type.Name} Of({NamesCode} modOwner{DeclaredBy(made)}) =>");
            code.AppendLine($"        modOwner.CodeFor(\"{kind}\") is {{ }} modCode ? new {Modded}{type.Name}(modCode{(passed.Length > 0 ? ", " + passed : "")}) : new {type.Name}({passed});");
            code.AppendLine();
        }
    }

    /// <summary>Offers code, on whoever names code for what is made for them, the making of each class so made.</summary>
    /// <param name="code">The generated file, within <c>OfferToMods</c>.</param>
    /// <param name="type">The class that names code.</param>
    /// <param name="kinds">Every kind code knows.</param>
    /// <param name="offered">What each function written is added to, for the documents.</param>
    /// <param name="diagnostics">What each constructor that does not cross, or has no comment, is added to.</param>
    private static void OfferMaking(StringBuilder code, INamedTypeSymbol type, List<Kind> kinds, List<Function> offered, List<Diagnostic> diagnostics)
    {
        foreach (Kind kind in kinds.Where(kind => IsOverridable(kind.Type) && !kind.Type.IsAbstract && IsMadeByOf(kind.Type)))
        {
            bool first = true;
            foreach (IMethodSymbol made in Constructors(kind.Type))
            {
                var taken = new Taken(made, kinds);
                foreach (ITypeSymbol refused in taken.Refused)
                    diagnostics.Add(Refused(made, refused));
                if (taken.Refused.Count > 0 || taken.Running)
                    continue;
                string name = $"make_{kind.Name}{(first ? "" : "_with_" + string.Join("_and_", made.Parameters.Select(each => Snake(each.Name))))}";
                first = false;
                Comment comment = made.IsImplicitlyDeclared ? Comment.None : Told(made, diagnostics);
                Crossing result = Cross(kind.Type, kinds, whole: true)!;
                Offer(code, type, name, [.. taken.All.Select(each => (Snake(each.Symbol.Name), each.Cross, each.Symbol.HasExplicitDefaultValue ? Default(each.Symbol) : null))], result,
                    values => $"{Name(kind.Type)}.Of(self{string.Concat(values.Select(value => ", " + value))})");
                offered.Add(new Function(name, $"Makes one, for `change_state` or an answer that wants one: {kind.Summary}",
                    [.. taken.All.Select(each => (Snake(each.Symbol.Name), each.Cross, each.Symbol.HasExplicitDefaultValue, comment.Of(each.Symbol.Name)))], result, "It, not begun."));
            }
        }
    }

    /// <summary>Whether a class is one mods' code may override.</summary>
    /// <param name="type">The class.</param>
    private static bool IsOverridable(INamedTypeSymbol type) => Mark(type, OverridableAttribute) is not null;

    /// <summary>What a member overrides first of all: itself, for one that overrides nothing.</summary>
    /// <param name="member">A method or a property.</param>
    private static ISymbol RootOf(ISymbol member)
    {
        while (true)
        {
            ISymbol? from = member is IMethodSymbol method ? method.OverriddenMethod : (member as IPropertySymbol)?.OverriddenProperty;
            if (from is null)
                return member;
            member = from.OriginalDefinition;
        }
    }

    /// <summary>
    /// The members <paramref name="type"/> brings to what code may override: all it declares, but for what overrides a member
    /// a base of it brought already, or one of Godot's or .NET's, which are called by those and not by the game.
    /// </summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="diagnostics">What each member that is not virtual is added to; null to only list them.</param>
    private static List<ISymbol> Brought(INamedTypeSymbol type, List<Diagnostic>? diagnostics)
    {
        var brought = new List<ISymbol>();
        foreach (ISymbol member in InOrder(type))
        {
            if (member.IsImplicitlyDeclared || member is IPropertySymbol { IsIndexer: true } or IPropertySymbol { ExplicitInterfaceImplementations.Length: > 0 })
                continue;
            string? why = member.IsStatic ? "static" : member.IsSealed ? "sealed" : member.IsVirtual || member.IsAbstract || member.IsOverride ? null : "not virtual";
            if (why is not null)
            {
                diagnostics?.Add(Diagnostic.Create(NotVirtual, member.Locations.FirstOrDefault(), type.Name, member.Name, why));
                continue;
            }

            ISymbol root = RootOf(member);
            if (member.IsOverride && (!SymbolEqualityComparer.Default.Equals(root.ContainingAssembly, type.ContainingAssembly) || IsBroughtByABase(member)))
                continue;
            brought.Add(member);
        }

        return brought;
    }

    /// <summary>Whether what <paramref name="member"/> overrides, at whatever remove, an overridable base of its class has, which brought it.</summary>
    /// <param name="member">A method or a property that overrides another.</param>
    private static bool IsBroughtByABase(ISymbol member)
    {
        for (ISymbol? from = member; from is not null;)
        {
            from = from is IMethodSymbol method ? method.OverriddenMethod?.OriginalDefinition : (from as IPropertySymbol)?.OverriddenProperty?.OriginalDefinition;
            if (from is not null && IsOverridable(from.ContainingType))
                return true;
        }

        return false;
    }

    /// <summary>What code calls a member by: the name it is given, or its own in lower-case words joined by underscores.</summary>
    /// <param name="member">A member of an overridable class.</param>
    private static string CodeName(ISymbol member)
    {
        ISymbol root = RootOf(member);
        foreach (string mark in new[] { NameAttribute, AsksModsAttribute, ForModsAttribute })
        {
            if ((Mark(member, mark) ?? Mark(root, mark)) is { ConstructorArguments: { Length: > 0 } given } && given[0].Value is string name)
                return name;
        }

        return Snake(member.Name);
    }

    /// <summary>A member's comment, or where it only overrides another, that one's; an error where neither says what it is.</summary>
    /// <param name="member">A member of an overridable class.</param>
    /// <param name="diagnostics">What each part left out is added to; null to only read it.</param>
    private static Comment SaidOf(ISymbol member, List<Diagnostic>? diagnostics)
    {
        ISymbol from = SourceOf(member) is null ? RootOf(member) : member;
        List<Diagnostic> heard = diagnostics ?? [];
        Checked(from, heard);
        return from is IMethodSymbol method ? Told(method, heard) : CommentOf(from);
    }

    /// <summary>The fields of <paramref name="type"/> code may read and set: each it declares for a thing of its own.</summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="taken">What has each name to code already: a field whose own name a method or a property has is called by it and "_field".</param>
    private static IEnumerable<(IFieldSymbol Field, string Name)> FieldsOf(INamedTypeSymbol type, Dictionary<string, ISymbol> taken)
    {
        foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>().Where(field => !field.IsStatic && !field.IsConst && !field.IsImplicitlyDeclared && field.AssociatedSymbol is null))
        {
            string name = Snake(field.Name.TrimStart('_'));
            yield return (field, taken.TryGetValue(name, out ISymbol? other) && other is not IFieldSymbol ? name + "_field" : name);
        }
    }

    /// <summary>What each name means to code on a thing of <paramref name="type"/>: the members and the fields of it and of every class it derives from.</summary>
    /// <param name="type">A class, overridable or not; null for none.</param>
    private static Dictionary<string, ISymbol> NamesOf(INamedTypeSymbol? type)
    {
        if (type is null)
            return new Dictionary<string, ISymbol>(StringComparer.Ordinal);
        Dictionary<string, ISymbol> names = NamesOf(type.BaseType);
        if (!IsOverridable(type))
            return names;
        foreach (ISymbol member in Brought(type, null))
            names[CodeName(member)] = member;
        foreach ((IFieldSymbol field, string name) in FieldsOf(type, names).ToList())
            names[name] = field;
        return names;
    }

    /// <summary>
    /// Writes, within <c>OfferToMods</c> of an overridable class, the offer of every member it brings that no mark offers
    /// already, and of its fields: what code calls goes where the game's own call would, to the mod's function where it has one.
    /// </summary>
    /// <param name="code">The generated file, within <c>OfferToMods</c>.</param>
    /// <param name="type">The class.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <param name="offered">What each function written is added to, for the documents.</param>
    /// <param name="diagnostics">What each member that does not cross, or has no comment, is added to.</param>
    private static void OfferMembers(StringBuilder code, INamedTypeSymbol type, List<Kind> kinds, List<Function> offered, List<Diagnostic> diagnostics)
    {
        Dictionary<string, ISymbol> names = NamesOf(type.BaseType);
        foreach (ISymbol member in Brought(type, diagnostics))
        {
            string name = CodeName(member);
            if (names.TryGetValue(name, out ISymbol? other))
            {
                diagnostics.Add(Diagnostic.Create(NameTaken, member.Locations.FirstOrDefault(), type.Name, member.Name, name, $"{other.ContainingType.Name}.{other.Name}"));
                continue;
            }

            names[name] = member;
            Comment comment = SaidOf(member, diagnostics);
            if (member is IPropertySymbol property)
            {
                if (Cross(property.Type, kinds, whole: true) is not { To: not null } read)
                {
                    diagnostics.Add(Refused(member, property.Type));
                    continue;
                }

                if (Mark(member, ForModsAttribute) is not null)
                    continue;
                if (property.GetMethod is not null)
                {
                    Offer(code, type, name, [], read, _ => $"self.{property.Name}");
                    offered.Add(new Function(name, comment.Summary, [], read));
                }

                if (property.SetMethod is { IsInitOnly: false } && read.From is not null)
                    OfferSetting(code, type, property.Name, name, comment.Summary, read, offered);
                continue;
            }

            var method = (IMethodSymbol)member;
            var taken = new Taken(method, kinds);
            foreach (ITypeSymbol refused in taken.Refused)
                diagnostics.Add(Refused(member, refused));
            Crossing? result = method.ReturnsVoid ? null : Answer(method.ReturnType, kinds);
            if (method.IsGenericMethod || (!method.ReturnsVoid && result is not { To: not null, From: not null }))
            {
                diagnostics.Add(Refused(member, method.ReturnType));
                continue;
            }

            // One given what crosses to code alone, as a hit does, is code's to answer and not to call.
            if (taken.Refused.Count > 0 || taken.Running || Mark(member, ForModsAttribute) is not null)
                continue;
            Offer(code, type, name, [.. taken.All.Select(each => (Snake(each.Symbol.Name), each.Cross, each.Symbol.HasExplicitDefaultValue ? Default(each.Symbol) : null))], result,
                values => $"self.{method.Name}({string.Join(", ", values)})");
            offered.Add(new Function(name, comment.Summary, [.. taken.All.Select(each => (Snake(each.Symbol.Name), each.Cross, each.Symbol.HasExplicitDefaultValue, comment.Of(each.Symbol.Name)))], result, comment.Returns));
        }

        foreach ((IFieldSymbol field, string name) in FieldsOf(type, names))
        {
            if (names.TryGetValue(name, out ISymbol? other))
            {
                diagnostics.Add(Diagnostic.Create(NameTaken, field.Locations.FirstOrDefault(), type.Name, field.Name, name, $"{other.ContainingType.Name}.{other.Name}"));
                continue;
            }

            if (Cross(field.Type, kinds, whole: true) is not { To: not null } read)
            {
                diagnostics.Add(Refused(field, field.Type));
                continue;
            }

            string summary = Checked(field, diagnostics);
            Offer(code, type, name, [], read, _ => $"self.{field.Name}");
            offered.Add(new Function(name, summary, [], read));
            if (!field.IsReadOnly && read.From is not null)
                OfferSetting(code, type, field.Name, name, summary, read, offered);
        }
    }

    /// <summary>Writes the offer of setting a property or a field, by its name after <c>set_</c>.</summary>
    /// <param name="code">The generated file, within <c>OfferToMods</c>.</param>
    /// <param name="type">The class it is of.</param>
    /// <param name="member">What the source calls it.</param>
    /// <param name="name">What code calls it.</param>
    /// <param name="summary">What its comment says it is.</param>
    /// <param name="value">How its value crosses, both ways.</param>
    /// <param name="offered">What the function is added to, for the documents.</param>
    private static void OfferSetting(StringBuilder code, INamedTypeSymbol type, string member, string name, string summary, Crossing value, List<Function> offered)
    {
        Offer(code, type, "set_" + name, [(name, value, null)], null, given => $"self.{member} = {given[0]}");
        string sets = summary.Length > 0 ? $"Sets it: {char.ToLowerInvariant(summary[0])}{summary.Substring(1)}" : "-";
        offered.Add(new Function("set_" + name, sets, [(value.Parts.Count == 1 ? name : "", value, false, summary)], null));
    }

    /// <summary>The members <paramref name="type"/> brings that cross, each with how.</summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    private static IEnumerable<(ISymbol Member, IMethodSymbol? Method, ITypeSymbol Type, Taken Taken, Crossing? Result)> Crossed(INamedTypeSymbol type, List<Kind> kinds)
    {
        foreach (ISymbol member in Brought(type, null))
        {
            var method = member as IMethodSymbol;
            if (member is IPropertySymbol { GetMethod: null })
                continue;
            ITypeSymbol returned = method?.ReturnType ?? ((IPropertySymbol)member).Type;
            var taken = new Taken(method, kinds);
            bool returnsVoid = returned.SpecialType == SpecialType.System_Void;
            Crossing? result = returnsVoid ? null : method is null ? Cross(returned, kinds, whole: true) : Answer(returned, kinds);
            if (method is { IsGenericMethod: true } || taken.Refused.Count > 0 || (!returnsVoid && (result?.To is null || (method is not null && result.From is null))))
                continue;
            yield return (member, method, returned, taken, result);
        }
    }

    /// <summary>What a member is given, as it is declared.</summary>
    /// <param name="taken">What it is given.</param>
    private static string Declared(Taken taken) => string.Join(", ", taken.All.Select(each => $"{Name(each.Symbol.Type)} {Escaped(each.Symbol.Name)}"));

    /// <summary>
    /// Writes, in the overridable class's own part, all of what its generated class and those of every class deriving from it
    /// have in common, once for them all: how code is asked for each member the class brings, and the offer of the game's own of each.
    /// </summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <returns>The generated file's text.</returns>
    private static string Shared(INamedTypeSymbol type, List<Kind> kinds)
    {
        var code = Begin(type);
        var offers = new StringBuilder();
        foreach ((ISymbol member, IMethodSymbol? method, ITypeSymbol returned, Taken taken, Crossing? result) in Crossed(type, kinds))
        {
            string name = CodeName(member), gives = Name(returned);
            bool returnsVoid = returned.SpecialType == SpecialType.System_Void;

            // A property that crosses to code alone has no answer of code's to take.
            if (returnsVoid || result!.From is not null)
            {
                string given = taken.All.Count == 0 ? "" : ", " + Declared(taken);
                code.AppendLine($"    /// <summary>Has code answer <see cref=\"{member.Name}\"/> by its function <paramref name=\"modAsked\"/>.</summary>");
                code.AppendLine($"    protected internal static {gives} Ask_{name}(global::Engine.Mods.ModPart modPart, int modAsked, {TypeName(type)} self{given})");
                code.AppendLine("    {");
                code.AppendLine("        global::Engine.Mods.ModThings mod = modPart.Things;");
                string indent = "        ";
                if (taken.Running)
                {
                    code.AppendLine($"        object?[]? modBefore = modPart.Run(\"{name}\", [{string.Join(", ", taken.All.Select(each => Escaped(each.Symbol.Name)))}]);");
                    code.AppendLine("        try");
                    code.AppendLine("        {");
                    indent += "    ";
                }

                string list = $"[{string.Join(", ", taken.All.SelectMany(each => each.Cross.To!(Escaped(each.Symbol.Name))))}]";
                if (result is null)
                {
                    code.AppendLine($"{indent}modPart.Call(modAsked, {list});");
                }
                else
                {
                    code.AppendLine($"{indent}global::System.Span<global::Engine.Scripting.ModValue> modResults = new global::Engine.Scripting.ModValue[{result.Parts.Count}];");
                    code.AppendLine($"{indent}global::System.ReadOnlySpan<global::Engine.Scripting.ModValue> modAnswered = modResults[..modPart.Call(modAsked, {list}, modResults)];");
                    string answer = result.From!([.. result.Parts.Select((_, at) => $"global::Engine.Mods.ModValues.At(modAnswered, {at})")]);
                    code.AppendLine(result.Nullable ? $"{indent}return global::Engine.Mods.ModValues.IsAbsent(modAnswered, 0) ? null : {answer};" : $"{indent}return {answer};");
                }

                if (taken.Running)
                {
                    code.AppendLine("        }");
                    code.AppendLine("        finally");
                    code.AppendLine("        {");
                    code.AppendLine($"            modPart.Run(\"{name}\", modBefore);");
                    code.AppendLine("        }");
                }

                code.AppendLine("    }");
                code.AppendLine();
            }

            offers.AppendLine($"        mod.Offer(kind, \"base_{name}\", static (mod, given, results) =>");
            offers.AppendLine("        {");
            offers.AppendLine($"            var self = mod.The<{TypeName(type)}>(given, 0);");
            var again = new List<string>();
            if (taken.Running)
            {
                offers.AppendLine($"            object?[] running = (self as global::Engine.Mods.IModded)?.Code?.Running(\"{name}\") ?? throw new global::System.InvalidOperationException(\"base_{name} is only for the code answering {name}, whose own values it is given again.\");");
                again.AddRange(taken.All.Select((each, at) => $"({Name(each.Symbol.Type)})running[{at}]!"));
            }
            else
            {
                int at = 1;
                foreach ((IParameterSymbol symbol, Crossing cross) in taken.All)
                {
                    int first = at;
                    string value = cross.From!([.. cross.Parts.Select((_, part) => $"global::Engine.Mods.ModValues.At(given, {first + part})")]);
                    string absent = $"global::Engine.Mods.ModValues.IsAbsent(given, {first})";
                    again.Add(symbol.HasExplicitDefaultValue ? $"{absent} ? {Default(symbol)} : {value}" : cross.Nullable ? $"{absent} ? null : {value}" : value);
                    at += cross.Parts.Count;
                }
            }

            // The next call of it is the game's own to answer: the call here, which asks before it does anything else.
            string call = method is null ? $"self.{member.Name}" : $"self.{member.Name}({string.Join(", ", again)})";
            if (again.Count > 0)
            {
                offers.AppendLine($"            {string.Join("\n            ", again.Select((value, at) => $"{Name(taken.All[at].Symbol.Type)} given{at} = {value};"))}");
                call = $"self.{member.Name}({string.Join(", ", again.Select((_, at) => $"given{at}"))})";
            }

            if (returnsVoid || result!.From is not null)
                offers.AppendLine($"            (self as global::Engine.Mods.IModded)?.Code?.AnswerItself(\"{name}\");");
            if (result is null)
            {
                offers.AppendLine($"            {call};");
                offers.AppendLine("            return 0;");
            }
            else
            {
                offers.AppendLine($"            var value = {call};");
                IReadOnlyList<string> values = result.To!("value");
                for (int part = 0; part < values.Count; part++)
                    offers.AppendLine($"            results[{part}] = {values[part]};");
                offers.AppendLine($"            return {values.Count};");
            }

            offers.AppendLine("        });");
        }

        if (!type.IsAbstract && IsMadeByOf(type))
            WriteOf(code, type, KindOf(type, kinds)!.Name);
        INamedTypeSymbol? from = OverridableBase(type);
        code.AppendLine("    /// <summary>Offers mods' code the game's own of each member of things of <paramref name=\"kind\"/>, by its name after <c>base_</c>.</summary>");
        code.AppendLine($"    internal static {(from is null ? "" : "new ")}void OfferOwnToMods(global::Engine.Mods.ModThings mod, string kind)");
        code.AppendLine("    {");
        code.Append(offers);
        if (from is not null)
            code.AppendLine($"        {Name(from)}.OfferOwnToMods(mod, kind);");
        code.AppendLine("    }");
        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>The nearest class <paramref name="type"/> derives from that is overridable too; null for none.</summary>
    /// <param name="type">An overridable class.</param>
    private static INamedTypeSymbol? OverridableBase(INamedTypeSymbol type)
    {
        INamedTypeSymbol? from = type.BaseType;
        while (from is not null && !IsOverridable(from))
            from = from.BaseType;
        return from;
    }

    /// <summary>A class as its own part names it, with its type parameters.</summary>
    /// <param name="type">The class.</param>
    private static string TypeName(INamedTypeSymbol type) => type.IsGenericType ? $"{type.Name}<{string.Join(", ", type.TypeParameters.Select(parameter => parameter.Name))}>" : type.Name;

    /// <summary>
    /// Writes the class deriving from <paramref name="type"/> that a thing whose data names code is made as: an override of
    /// every member the class and its bases bring, each a line that has what they share (<see cref="Shared"/>) ask the code.
    /// </summary>
    /// <param name="type">An overridable class that is not abstract.</param>
    /// <param name="kind">The kind things of it are to code.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <returns>The generated file's text.</returns>
    private static string Derived(INamedTypeSymbol type, Kind kind, List<Kind> kinds)
    {
        var bases = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? each = type; each is not null; each = OverridableBase(each))
            bases.Insert(0, each);
        var code = new StringBuilder();
        code.AppendLine("// <auto-generated/> by Engine.Mods.Generator: the class with its members answered by a mod's code.");
        code.AppendLine("#nullable enable");
        code.AppendLine($"namespace {type.ContainingNamespace.ToDisplayString()};");
        code.AppendLine();
        code.AppendLine($"/// <summary>A <see cref=\"{type.Name}\"/> each of whose members is a mod's code's where the code has a function of its name.</summary>");
        code.AppendLine($"internal sealed partial class {Modded}{type.Name} : {Name(type)}, global::Engine.Mods.IModded{(IsMadeByOf(type) ? ", global::Engine.Mods.IHasModCode" : "")}");
        code.AppendLine("{");
        code.AppendLine("    /// <summary>Its side of the mod's code.</summary>");
        code.AppendLine("    private global::Engine.Mods.ModSide _modSide;");
        code.AppendLine();
        code.AppendLine("    /// <inheritdoc/>");
        code.AppendLine($"    string global::Engine.Mods.IModded.ModKind => \"{kind.Name}\";");
        code.AppendLine();
        code.AppendLine("    /// <inheritdoc/>");
        code.AppendLine($"    string global::Engine.Mods.IModded.OverriddenName => \"{type.Name}\";");
        code.AppendLine();
        code.AppendLine("    /// <inheritdoc/>");
        code.AppendLine("    global::Engine.Mods.ModPart? global::Engine.Mods.IModded.Code => _modSide.Part;");
        code.AppendLine();
        code.AppendLine("    /// <inheritdoc/>");
        code.AppendLine("    void global::Engine.Mods.IModded.LetGoOfCode() => _modSide.LetGo();");
        code.AppendLine();
        if (IsMadeByOf(type))
        {
            const string named = "(global::Engine.Content.ContentLibrary Content, string File)";
            code.AppendLine("    /// <summary>The code it is made with, what it is read from and its file.</summary>");
            code.AppendLine($"    private readonly {named} _modCode;");
            code.AppendLine();
            code.AppendLine("    /// <inheritdoc/>");
            code.AppendLine($"    {named}? global::Engine.Mods.IHasModCode.ModCode => _modCode;");
            code.AppendLine();
            foreach (IMethodSymbol made in Constructors(type))
            {
                code.AppendLine($"    /// <summary>One made with <paramref name=\"modCode\"/>.</summary>");
                code.AppendLine($"    public {Modded}{type.Name}({named} modCode{DeclaredBy(made)})");
                code.AppendLine($"        : base({string.Join(", ", made.Parameters.Select(each => Escaped(each.Name)))}) => _modCode = modCode;");
                code.AppendLine();
            }
        }

        foreach (INamedTypeSymbol from in bases)
        {
            foreach ((ISymbol member, IMethodSymbol? method, ITypeSymbol returned, Taken taken, Crossing? result) in Crossed(from, kinds))
            {
                string name = CodeName(member), passed = string.Join(", ", taken.All.Select(each => Escaped(each.Symbol.Name)));
                string own = method is null ? $"base.{member.Name}" : $"base.{member.Name}({passed})";
                bool returnsVoid = returned.SpecialType == SpecialType.System_Void;
                if (!returnsVoid && result!.From is null)
                    continue;

                // The last override of it may give a narrower type.
                ISymbol last = LastOf(type, member);
                ITypeSymbol narrow = (last as IMethodSymbol)?.ReturnType ?? ((IPropertySymbol)last).Type;
                string cast = SymbolEqualityComparer.Default.Equals(narrow, returned) ? "" : $"({Name(narrow)})";
                string ask = $"{Name(from)}.Ask_{name}(modPart, modAsked, this{(passed.Length > 0 ? ", " + passed : "")})";

                // One it gives a thing always, where the member it overrides may give none, has code give one too.
                if (narrow is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.NotAnnotated } && returned.NullableAnnotation == NullableAnnotation.Annotated)
                    ask = $"({ask} ?? throw new global::System.InvalidOperationException(\"{name} gives nothing, and is to give a {narrow.Name}.\"))";
                string asks = $"_modSide.Asks(this, \"{name}\", out global::Engine.Mods.ModPart? modPart, out int modAsked)";
                code.AppendLine($"    /// <inheritdoc/>");
                if (returnsVoid)
                {
                    code.AppendLine($"    {Access(member)} override void {member.Name}({Declared(taken)})");
                    code.AppendLine("    {");
                    code.AppendLine($"        if ({asks})");
                    code.AppendLine($"            {ask};");
                    code.AppendLine("        else");
                    code.AppendLine($"            {own};");
                    code.AppendLine("    }");
                }
                else if (method is null)
                {
                    code.AppendLine($"    {Access(member)} override {Name(narrow)} {member.Name}");
                    code.AppendLine("    {");
                    code.AppendLine($"        get => {asks} ? {cast}{ask} : {own};");
                    code.AppendLine("    }");
                }
                else
                {
                    code.AppendLine($"    {Access(member)} override {Name(narrow)} {member.Name}({Declared(taken)}) => {asks} ? {cast}{ask} : {own};");
                }

                code.AppendLine();
            }
        }

        code.AppendLine("}");
        return code.ToString();
    }

    /// <summary>How something code knows nothing of crosses: as what it keeps and gives back.</summary>
    /// <param name="type">Its type.</param>
    /// <param name="things">The generated expression of what the code knows of things.</param>
    private static Crossing GamesOwn(ITypeSymbol type, string things) =>
        new([("", "any", "something of the game's own, to keep and to give back")], value => [$"{things}.Held({value})"],
            from => $"{things}.Kept<{Name(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated))}>({from[0]})", type.NullableAnnotation == NullableAnnotation.Annotated, handle: true);

    /// <summary>How a tuple crosses: as the values of each of its parts, one after another; null where one does not.</summary>
    /// <param name="tuple">The tuple's type.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    /// <param name="things">The generated expression of what the code knows of things.</param>
    private static Crossing? Several(INamedTypeSymbol tuple, List<Kind> kinds, string things)
    {
        var each = new List<(string Name, Crossing Cross)>();
        foreach (IFieldSymbol element in tuple.TupleElements)
        {
            if (Cross(element.Type, kinds, things, whole: true) is not { To: not null, From: not null } cross)
                return null;
            each.Add((element.Name, cross));
        }

        return new Crossing([.. each.SelectMany(element => element.Cross.Parts.Select(part => (Snake(element.Name) + (part.Suffix.Length > 0 ? "_" + part.Suffix : ""), part.Luau + (element.Cross.Nullable ? "?" : ""), part.Neutral)))],
            value => [.. each.SelectMany(element => element.Cross.To!($"{value}.{element.Name}"))],
            from =>
            {
                int at = 0;
                var parts = new List<string>();
                foreach ((string _, Crossing cross) in each)
                {
                    string[] own = [.. from.Skip(at).Take(cross.Parts.Count)];
                    parts.Add(cross.Nullable ? $"{own[0]}.Kind == global::Engine.Scripting.ModValueKind.Nil ? null : {cross.From!(own)}" : cross.From!(own));
                    at += cross.Parts.Count;
                }

                return $"({string.Join(", ", parts)})";
            }, handle: each.Any(element => element.Cross.Handle));
    }

    /// <summary>What crosses as several values as one instead, a table of them by their names, as a list of such holds each.</summary>
    /// <param name="cross">How one crosses by itself; null for what does not.</param>
    private static Crossing? Tabled(Crossing? cross)
    {
        if (cross is not { Parts.Count: > 1, To: not null, From: not null })
            return cross;
        return new Crossing([("", $"{{{string.Join(", ", cross.Parts.Select(part => $"{part.Suffix}: {part.Luau}"))}}}", $"table of {string.Join(", ", cross.Parts.Select(part => $"`{part.Suffix}`"))}")],
            value => [$"global::Engine.Mods.ModValues.Fields({string.Join(", ", cross.To(value).Select((part, at) => $"(\"{cross.Parts[at].Suffix}\", {part})"))})"],
            from => cross.From([.. cross.Parts.Select(part => $"global::Engine.Mods.ModValues.Field(global::Engine.Mods.ModValues.FieldsOf({from[0]}, \"table\"), \"{part.Suffix}\", \"table\")")]), handle: cross.Handle);
    }

    /// <summary>How what a member gives back crosses: as its type does, and a hit, which else crosses to code alone, as one the thing does itself.</summary>
    /// <param name="type">What it gives back.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    private static Crossing? Answer(ITypeSymbol type, List<Kind> kinds)
    {
        Crossing? cross = Cross(type, kinds, whole: true);
        return type.ToDisplayString() == "Engine.Shared.Hit" && cross is { To: not null }
            ? new Crossing([.. cross.Parts.Take(2)], value => [.. cross.To(value).Take(2)], from => $"global::Engine.Mods.ModClass.HitOf(self, {from[0]}, {from[1]})")
            : cross is { To: not null, From: null } ? GamesOwn(type, "mod") : cross;
    }

    /// <summary>What <paramref name="type"/> has of <paramref name="member"/>: the last override of it, whose type may be narrower.</summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="member">A member the class or a base of it brings.</param>
    private static ISymbol LastOf(INamedTypeSymbol type, ISymbol member)
    {
        ISymbol root = RootOf(member);
        for (INamedTypeSymbol? each = type; each is not null; each = each.BaseType)
        {
            foreach (ISymbol own in each.GetMembers(member.Name))
            {
                if (SymbolEqualityComparer.Default.Equals(RootOf(own).OriginalDefinition, root.OriginalDefinition))
                    return own;
            }
        }

        return member;
    }

    /// <summary>What a method is given, each with how it crosses to code.</summary>
    private sealed class Taken
    {
        /// <summary>What <paramref name="method"/> is given; nothing for a property, which is no method.</summary>
        /// <param name="method">The method; null for a property.</param>
        /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
        public Taken(IMethodSymbol? method, List<Kind> kinds)
        {
            foreach (IParameterSymbol parameter in method is null ? [] : method.Parameters)
            {
                if (parameter.RefKind != RefKind.None || ModApiGenerator.Cross(parameter.Type, kinds, whole: true) is not { To: not null } cross)
                {
                    Refused.Add(parameter.Type);
                    continue;
                }

                All.Add((parameter, cross));
                Running |= cross.From is null;
            }
        }

        /// <summary>Each that crosses, in order.</summary>
        public List<(IParameterSymbol Symbol, Crossing Cross)> All { get; } = [];

        /// <summary>The types of those that do not cross.</summary>
        public List<ITypeSymbol> Refused { get; } = [];

        /// <summary>Whether one crosses to code and not back, so that the game's own of the member is given again what the call under way was.</summary>
        public bool Running { get; }
    }

    /// <summary>What code may give for a thing of <paramref name="type"/>, of the members the class brings itself, for the documents.</summary>
    /// <param name="type">An overridable class.</param>
    /// <param name="kinds">Every kind code knows, which say how a thing crosses.</param>
    private static IEnumerable<Function> AskedOf(INamedTypeSymbol type, List<Kind> kinds)
    {
        foreach (ISymbol member in Brought(type, null))
        {
            var method = member as IMethodSymbol;
            ITypeSymbol returned = method?.ReturnType ?? ((IPropertySymbol)member).Type;
            var taken = new Taken(method, kinds);
            Crossing? result = returned.SpecialType == SpecialType.System_Void ? null : method is null ? Cross(returned, kinds, whole: true) : Answer(returned, kinds);
            if (taken.Refused.Count > 0 || (returned.SpecialType != SpecialType.System_Void && result?.From is null))
                continue;
            Comment comment = SaidOf(member, null);
            yield return new Function(CodeName(member), comment.Summary, [.. taken.All.Select(each => (Snake(each.Symbol.Name), each.Cross, false, comment.Of(each.Symbol.Name)))], result, comment.Returns);
        }
    }

    /// <summary>Writes, within <c>ModApi</c>, the kinds offered only once code has a thing of one, and the class each overridable one is made as.</summary>
    /// <param name="code">The generated <c>ModApi</c>, within the class.</param>
    /// <param name="kinds">Every kind.</param>
    private static void Classes(StringBuilder code, List<Kind> kinds)
    {
        code.AppendLine("    /// <summary>Offers <paramref name=\"mod\"/> what things of a kind mods' code may override do for it, as it is first given one; nothing for any other kind.</summary>");
        code.AppendLine("    internal static void OfferOverridable(ModThings mod, string kind)");
        code.AppendLine("    {");
        code.AppendLine("        switch (kind)");
        code.AppendLine("        {");
        foreach (Kind kind in kinds.Where(kind => IsOverridable(kind.Type) && !kind.Type.IsAbstract))
        {
            code.AppendLine($"            case \"{kind.Name}\":");
            if (kind.OnFirstUse)
                code.AppendLine($"                {Name(kind.Type)}.OfferToMods(mod, kind);");
            code.AppendLine($"                {Name(kind.Type)}.OfferOwnToMods(mod, kind);");
            code.AppendLine("                break;");
        }

        code.AppendLine("        }");
        code.AppendLine("    }");
        code.AppendLine();
        code.AppendLine("    /// <summary>The kind each class mods' code may override is to code, where no mark gives it one.</summary>");
        code.AppendLine("    private static readonly global::System.Collections.Generic.Dictionary<global::System.Type, string> Overridden = new()");
        code.AppendLine("    {");
        foreach (Kind kind in kinds.Where(kind => kind.OnFirstUse && !kind.Type.IsAbstract))
            code.AppendLine($"        [typeof({Name(kind.Type)})] = \"{kind.Name}\",");
        code.AppendLine("    };");
        code.AppendLine();
        code.AppendLine("    /// <summary>The class a thing of <paramref name=\"type\"/> whose data names code is made as; null for one mods' code cannot override.</summary>");
        code.AppendLine("    internal static ModClass? ClassFor(global::System.Type type) => global::System.Collections.Generic.CollectionExtensions.GetValueOrDefault(Overriding, type);");
        code.AppendLine();
        code.AppendLine("    /// <summary>The class each class mods' code may override is made as where its data names code.</summary>");
        code.AppendLine("    private static readonly global::System.Collections.Generic.Dictionary<global::System.Type, ModClass> Overriding = new()");
        code.AppendLine("    {");
        foreach (Kind kind in kinds.Where(kind => IsOverridable(kind.Type) && !kind.Type.IsAbstract && !IsMadeByOf(kind.Type)))
            code.AppendLine($"        [typeof({Name(kind.Type)})] = ModClass.Of<{DerivedName(kind.Type)}>(),");
        code.AppendLine("    };");
        code.AppendLine();
    }

    /// <summary>Writes, within <c>ModApi</c>, which kinds are made for whoever's data names code for them (<see cref="IsMadeByOf"/>).</summary>
    /// <param name="code">The generated <c>ModApi</c>, within the class.</param>
    /// <param name="kinds">Every kind.</param>
    private static void Made(StringBuilder code, List<Kind> kinds)
    {
        Kind[] made = [.. kinds.Where(kind => IsOverridable(kind.Type) && IsMadeByOf(kind.Type))];
        code.AppendLine("    /// <summary>The kinds made for whoever's data names code for them (<see cref=\"INamesModCode\"/>).</summary>");
        code.AppendLine($"    internal static global::System.Collections.Generic.IReadOnlyList<string> MadeWithCode {{ get; }} = [{string.Join(", ", made.Where(kind => !kind.Type.IsAbstract).Select(kind => $"\"{kind.Name}\""))}];");
        code.AppendLine();
        string[] lent = [.. made.Where(kind => OverridableBase(kind.Type) is null).Select(kind => Name(kind.Type)), "global::Engine.Looks.SeenPicture", "global::Engine.Looks.LookPicture"];
        code.AppendLine("    /// <summary>Whether <paramref name=\"thing\"/> comes and goes with none told of it, and is code's to hold, and not known for as long as the code runs.</summary>");
        code.AppendLine($"    internal static bool IsLent(object thing) => thing is {string.Join(" or ", lent)};");
        code.AppendLine();
    }

    /// <summary>The full name of the class generated from an overridable one.</summary>
    /// <param name="type">The overridable class.</param>
    private static string DerivedName(INamedTypeSymbol type) => $"global::{type.ContainingNamespace.ToDisplayString()}.{Modded}{type.Name}";
}
