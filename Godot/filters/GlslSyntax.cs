namespace Engine.Filters;

/// <summary>
/// The parts of a GLSL shader as it is read: each part where it was written, and once checked, each expression's
/// type and each name's meaning (<see cref="GlslChecker"/>), from which its Godot shader is written
/// (<see cref="GodotShaderWriter"/>).
/// </summary>
public abstract class GlslNode
{
    /// <summary>The first word of the part, for its errors.</summary>
    public required GlslToken At { get; init; }
}

/// <summary>The words that qualify a declaration, and its layout's settings by name, each with its value if it has one.</summary>
public sealed class GlslQualifiers
{
    /// <summary>The qualifying words: storage, interpolation, precision and the like.</summary>
    public HashSet<string> Words { get; } = [];

    /// <summary>Its layout's settings, such as a location or a binding.</summary>
    public Dictionary<string, string?> Layout { get; } = [];

    /// <summary>Whether it has the word <paramref name="word"/>.</summary>
    /// <param name="word">A qualifying word, as "uniform"; a layout's setting is none.</param>
    public bool Has(string word) => Words.Contains(word);
}

/// <summary>A type as written: its name, a structure declared in place, and the sizes of any arrays it is.</summary>
public sealed class GlslTypeSpec : GlslNode
{
    /// <summary>The type's name: one of GLSL's, or a structure's.</summary>
    public required string Name { get; init; }

    /// <summary>A structure declared where the type is written.</summary>
    public GlslStruct? Struct { get; init; }

    /// <summary>The sizes of the arrays the type is, written with it; null for an array whose size is not written.</summary>
    public List<GlslExpr?> Sizes { get; init; } = [];

    /// <summary>The type it stands for, once checked.</summary>
    public GlslType? Resolved { get; set; }
}

/// <summary>A structure's declaration: its name and its fields.</summary>
public sealed class GlslStruct : GlslNode
{
    /// <summary>Its name; for one written without, a name made up from where it stands.</summary>
    public required string Name { get; init; }

    /// <summary>Its fields as written, each declaration of one type and one or more names.</summary>
    public required List<GlslDeclaration> Fields { get; init; }
}

/// <summary>One name declared: the sizes of the arrays it is, written after it, and what it starts as.</summary>
public sealed class GlslDeclarator : GlslNode
{
    /// <summary>What the shader calls the variable from here on.</summary>
    public required string Name { get; init; }

    /// <summary>The sizes of the arrays it is, written after its name, outermost first; null for one whose size is not written.</summary>
    public List<GlslExpr?> Sizes { get; init; } = [];

    /// <summary>What it starts as, once checked converted to its type; null for one given nothing.</summary>
    public GlslExpr? Initial { get; set; }

    /// <summary>The variable it declares, once checked.</summary>
    public GlslVariable? Variable { get; set; }
}

/// <summary>A part of a shader at its top level.</summary>
public abstract class GlslTopLevel : GlslNode
{
}

/// <summary>Variables declared together: their qualifiers, their type and each name.</summary>
public sealed class GlslDeclaration : GlslTopLevel
{
    /// <summary>The words and layout before the type, which hold for every name.</summary>
    public required GlslQualifiers Qualifiers { get; init; }

    /// <summary>The type, with any array sizes written with it, which hold for every name.</summary>
    public required GlslTypeSpec Type { get; init; }

    /// <summary>The names declared, in order; none for a type written alone.</summary>
    public required List<GlslDeclarator> Names { get; init; }
}

/// <summary>A structure declared at the top level with no variable of it.</summary>
public sealed class GlslStructDeclaration : GlslTopLevel
{
    /// <summary>What is declared: its name and its fields, which all after it may use.</summary>
    public required GlslStruct Struct { get; init; }
}

/// <summary>A block of uniforms: its qualifiers and layout, its name, its members, and the name it is used by if it has one.</summary>
public sealed class GlslBlock : GlslTopLevel
{
    /// <summary>The words and layout before its name; only one with the word "uniform" can be drawn.</summary>
    public required GlslQualifiers Qualifiers { get; init; }

    /// <summary>The block's own name, which the shader's code never uses.</summary>
    public required string Name { get; init; }

    /// <summary>Its members as written, each declaration of one type and one or more names.</summary>
    public required List<GlslDeclaration> Members { get; init; }

    /// <summary>The name its members are used through, as "params.x"; null for a block whose members are used by their names alone.</summary>
    public string? Instance { get; init; }
}

/// <summary>A function's parameter: its qualifiers, type and name.</summary>
public sealed class GlslParameter : GlslNode
{
    /// <summary>The words before its type, "out" and "inout" among them, which say whether it is written.</summary>
    public required GlslQualifiers Qualifiers { get; init; }

    /// <summary>Its type, with any array sizes written with it.</summary>
    public required GlslTypeSpec Type { get; init; }

    /// <summary>Its name; null for one written with a type alone, which the body cannot use.</summary>
    public string? Name { get; init; }

    /// <summary>The sizes of the arrays it is, written after its name, outermost first; null for one whose size is not written.</summary>
    public List<GlslExpr?> Sizes { get; init; } = [];

    /// <summary>The variable it declares, once checked.</summary>
    public GlslVariable? Variable { get; set; }
}

/// <summary>A function: declared only, or defined with its body.</summary>
public sealed class GlslFunction : GlslTopLevel
{
    /// <summary>The type it returns, "void" for nothing.</summary>
    public required GlslTypeSpec Returns { get; init; }

    /// <summary>Its name, which others with other parameters may have too.</summary>
    public required string Name { get; init; }

    /// <summary>Its parameters, in order.</summary>
    public required List<GlslParameter> Parameters { get; init; }

    /// <summary>What it does; null for one declared only.</summary>
    public GlslBlockStatement? Body { get; init; }

    /// <summary>What it is, once checked: the one function every declaration of the same signature stands for.</summary>
    public GlslFunctionSymbol? Symbol { get; set; }
}

/// <summary>A statement.</summary>
public abstract class GlslStatement : GlslNode
{
}

/// <summary>Statements in braces, with a scope of their own.</summary>
public sealed class GlslBlockStatement : GlslStatement
{
    /// <summary>The statements, in order.</summary>
    public required List<GlslStatement> Statements { get; init; }
}

/// <summary>Variables declared inside a function.</summary>
public sealed class GlslDeclarationStatement : GlslStatement
{
    /// <summary>The variables' qualifiers, type and names, each with what it starts as.</summary>
    public required GlslDeclaration Declaration { get; init; }
}

/// <summary>A structure declared inside a function.</summary>
public sealed class GlslStructStatement : GlslStatement
{
    /// <summary>What is declared; in Godot's shader it stands at the top level with the rest.</summary>
    public required GlslStruct Struct { get; init; }
}

/// <summary>An expression worked out for what it does, as an assignment or a call; or a lone semicolon.</summary>
public sealed class GlslExpressionStatement : GlslStatement
{
    /// <summary>The expression; null for a lone semicolon.</summary>
    public GlslExpr? Expression { get; set; }
}

/// <summary>A branch: if, with its else if it has one.</summary>
public sealed class GlslIf : GlslStatement
{
    /// <summary>What chooses between them, a bool.</summary>
    public required GlslExpr Condition { get; set; }

    /// <summary>What is done when it holds.</summary>
    public required GlslStatement Then { get; init; }

    /// <summary>What is done when it does not; null for a branch with no else.</summary>
    public GlslStatement? Else { get; init; }
}

/// <summary>A for loop, any of whose three parts in parentheses may be left out.</summary>
public sealed class GlslFor : GlslStatement
{
    /// <summary>What is done once before it, a declaration or an expression; null for nothing.</summary>
    public GlslStatement? Initial { get; init; }

    /// <summary>What must hold before each turn, a bool; null for a loop that goes on until it is broken out of.</summary>
    public GlslExpr? Condition { get; set; }

    /// <summary>What is worked out after each turn; null for nothing.</summary>
    public GlslExpr? Step { get; set; }

    /// <summary>What each turn does.</summary>
    public required GlslStatement Body { get; init; }
}

/// <summary>A while loop, which may take no turn at all.</summary>
public sealed class GlslWhile : GlslStatement
{
    /// <summary>What must hold before each turn, a bool.</summary>
    public required GlslExpr Condition { get; set; }

    /// <summary>What each turn does.</summary>
    public required GlslStatement Body { get; init; }
}

/// <summary>A do loop, whose first turn is always taken.</summary>
public sealed class GlslDoWhile : GlslStatement
{
    /// <summary>What each turn does.</summary>
    public required GlslStatement Body { get; init; }

    /// <summary>What must hold after a turn for another to follow, a bool.</summary>
    public required GlslExpr Condition { get; set; }
}

/// <summary>A switch, which goes on from the case of its value, or from its default.</summary>
public sealed class GlslSwitch : GlslStatement
{
    /// <summary>The whole number it chooses by.</summary>
    public required GlslExpr Value { get; set; }

    /// <summary>All between its braces, in order: its cases, each a statement of its own (<see cref="GlslCase"/>), and what stands after each.</summary>
    public required List<GlslStatement> Body { get; init; }
}

/// <summary>A case of a switch; with no value, its default.</summary>
public sealed class GlslCase : GlslStatement
{
    /// <summary>The value the case is for; null for the default.</summary>
    public GlslExpr? Value { get; set; }
}

/// <summary>A return from a function.</summary>
public sealed class GlslReturn : GlslStatement
{
    /// <summary>What it returns, once checked converted to what the function returns; null for nothing.</summary>
    public GlslExpr? Value { get; set; }
}

/// <summary>A break, continue or discard.</summary>
public sealed class GlslJump : GlslStatement
{
    /// <summary>Which of them it is, as written.</summary>
    public required string Word { get; init; }
}

/// <summary>An expression: once checked, its type.</summary>
public abstract class GlslExpr : GlslNode
{
    /// <summary>The type of its value; null until it is checked.</summary>
    public GlslType? Type { get; set; }
}

/// <summary>What kind of value one written out is.</summary>
public enum GlslLiteralKind
{
    /// <summary>A whole number with no suffix.</summary>
    Int,

    /// <summary>A whole number with the suffix u.</summary>
    Uint,

    /// <summary>A fraction: a number with a point, an exponent or the suffix f.</summary>
    Float,

    /// <summary>True or false.</summary>
    Bool,
}

/// <summary>A value written out: a number, or true or false.</summary>
public sealed class GlslLiteral : GlslExpr
{
    /// <summary>What kind of value it is.</summary>
    public required GlslLiteralKind Kind { get; init; }

    /// <summary>Its value as written, with no suffix: a whole number in decimal, or a fraction.</summary>
    public required string Value { get; init; }
}

/// <summary>A variable, used by its name.</summary>
public sealed class GlslName : GlslExpr
{
    /// <summary>The name, as written.</summary>
    public required string Name { get; init; }

    /// <summary>The variable it names, once checked.</summary>
    public GlslVariable? Variable { get; set; }
}

/// <summary>An operator with one operand.</summary>
public sealed class GlslUnary : GlslExpr
{
    /// <summary>The operator's mark: "+", "-", "!", "~", "++" or "--".</summary>
    public required string Operator { get; init; }

    /// <summary>What it is applied to.</summary>
    public required GlslExpr Operand { get; set; }

    /// <summary>Whether it is written after its operand: x++ or x--.</summary>
    public bool After { get; init; }
}

/// <summary>An operator with an operand on either side, but one that assigns.</summary>
public sealed class GlslBinary : GlslExpr
{
    /// <summary>The operator's mark, as "*" or "&lt;=".</summary>
    public required string Operator { get; init; }

    /// <summary>The operand before it, once checked converted to what the operator takes.</summary>
    public required GlslExpr Left { get; set; }

    /// <summary>The operand after it, once checked converted to what the operator takes.</summary>
    public required GlslExpr Right { get; set; }
}

/// <summary>An assignment, whose value is what was assigned.</summary>
public sealed class GlslAssign : GlslExpr
{
    /// <summary>"=" or a compound assignment such as "+=".</summary>
    public required string Operator { get; init; }

    /// <summary>What is assigned to: a variable, or an element, a field or a swizzle of one.</summary>
    public required GlslExpr Target { get; set; }

    /// <summary>What is assigned, or worked into what the target holds.</summary>
    public required GlslExpr Value { get; set; }
}

/// <summary>A choice of two values: a ? b : c.</summary>
public sealed class GlslConditional : GlslExpr
{
    /// <summary>What chooses between them, a bool.</summary>
    public required GlslExpr Condition { get; set; }

    /// <summary>The value when it holds.</summary>
    public required GlslExpr Then { get; set; }

    /// <summary>The value when it does not.</summary>
    public required GlslExpr Else { get; set; }
}

/// <summary>What a call turned out to call, once checked.</summary>
public enum GlslCallKind
{
    /// <summary>It has not been checked.</summary>
    Unresolved,

    /// <summary>One of the shader's own functions.</summary>
    Function,

    /// <summary>One of GLSL's built-in functions.</summary>
    Builtin,

    /// <summary>A type, constructed from the arguments.</summary>
    Constructor,
}

/// <summary>A call: of a function by name, or of a type, to construct it.</summary>
public sealed class GlslCall : GlslExpr
{
    /// <summary>The function's name, or the type's.</summary>
    public required string Callee { get; init; }

    /// <summary>The type constructed, when the callee is a type: with array sizes, for an array's constructor.</summary>
    public GlslTypeSpec? Constructs { get; init; }

    /// <summary>What it is given, in order, once checked converted to what the callee takes.</summary>
    public required List<GlslExpr> Arguments { get; init; }

    /// <summary>What it calls: a constructor, or a function of one sort or the other.</summary>
    public GlslCallKind Kind { get; set; }

    /// <summary>The function called, for a call of one of the shader's own.</summary>
    public GlslFunctionSymbol? Function { get; set; }

    /// <summary>The built-in signature called, for a call of a built-in.</summary>
    public GlslBuiltin? Builtin { get; set; }
}

/// <summary>An element of an array, a component of a vector, or a column of a matrix, by its number.</summary>
public sealed class GlslIndex : GlslExpr
{
    /// <summary>The array, vector or matrix.</summary>
    public required GlslExpr Base { get; set; }

    /// <summary>The number, counted from nought.</summary>
    public required GlslExpr Index { get; set; }
}

/// <summary>A field of a structure, or a swizzle of a vector or a scalar.</summary>
public sealed class GlslMember : GlslExpr
{
    /// <summary>What it is a member of; as read, a block's own name may stand here, which checking takes away.</summary>
    public required GlslExpr Base { get; set; }

    /// <summary>The field's name, or the swizzle's letters, as "xy" or "rgb".</summary>
    public required string Name { get; init; }
}

/// <summary>An array's length: a.length().</summary>
public sealed class GlslLength : GlslExpr
{
    /// <summary>What is counted, which must be an array; of an array of arrays, the outermost's elements are.</summary>
    public required GlslExpr Base { get; set; }
}

/// <summary>Expressions with commas between them: each evaluated in turn, the last its value.</summary>
public sealed class GlslSequence : GlslExpr
{
    /// <summary>The expressions, in order, two at least.</summary>
    public required List<GlslExpr> Items { get; init; }
}

/// <summary>Values in braces, starting a variable.</summary>
public sealed class GlslInitializerList : GlslExpr
{
    /// <summary>The values, in order, any of which may be values in braces too.</summary>
    public required List<GlslExpr> Items { get; init; }
}

/// <summary>A value converted to another type, put in where GLSL converts on its own and Godot does not.</summary>
public sealed class GlslConvert : GlslExpr
{
    /// <summary>The value, of the type it had; the type it is converted to is this expression's own.</summary>
    public required GlslExpr Value { get; init; }
}
