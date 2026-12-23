using System.Globalization;

namespace Engine.Filters;

/// <summary>Reads a preprocessed GLSL shader's words into its parts (<see cref="GlslNode"/>).</summary>
public sealed class GlslParser
{
    /// <summary>The words that qualify a declaration.</summary>
    private static readonly HashSet<string> QualifierWords =
    [
        "const", "uniform", "in", "out", "inout", "attribute", "varying", "flat", "smooth", "noperspective", "centroid",
        "highp", "mediump", "lowp", "invariant", "precise", "buffer", "shared", "coherent", "volatile", "restrict",
        "readonly", "writeonly", "patch", "sample",
    ];

    /// <summary>The shader's words, preprocessed.</summary>
    private readonly IReadOnlyList<GlslToken> _words;

    /// <summary>The names of the structures declared so far, anywhere in the shader, which are read as types from then on.</summary>
    private readonly HashSet<string> _structs = [];

    /// <summary>The word read next, by its place among <see cref="_words"/>; past the last once all are read.</summary>
    private int _at;

    /// <summary>A parser at the first of a shader's words.</summary>
    /// <param name="words">What is read, from the first word on, with no macro or directive left in it.</param>
    private GlslParser(IReadOnlyList<GlslToken> words) => _words = words;

    /// <summary>The top-level parts of the shader whose words are <paramref name="words"/>.</summary>
    /// <param name="words">The words of one stage, preprocessed (<see cref="GlslPreprocessor.Run"/>).</param>
    /// <exception cref="GlslException">The words are not a shader.</exception>
    public static List<GlslTopLevel> Parse(IReadOnlyList<GlslToken> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var parser = new GlslParser(words);
        var parts = new List<GlslTopLevel>();
        while (!parser.AtEnd)
        {
            if (parser.TakeMark(";"))
                continue;
            if (parser.Peek.IsName("precision"))
            {
                parser.SkipPast(";");
                continue;
            }

            if (parser.TopLevel() is { } part)
                parts.Add(part);
        }

        return parts;
    }

    /// <summary>Whether every word has been read.</summary>
    private bool AtEnd => _at >= _words.Count;

    /// <summary>The next word, not yet read; at the end of the shader, an error.</summary>
    private GlslToken Peek => AtEnd ? throw new GlslException($"{Last.Where}: the shader ends early.") : _words[_at];

    /// <summary>The shader's last word, which an error past the end is placed by; an empty mark for a shader with no words.</summary>
    private GlslToken Last => _words.Count > 0 ? _words[^1] : new GlslToken(GlslTokenKind.Mark, "", "(empty)", 0);

    /// <summary>A word further on, not yet read; past the end, the shader's last.</summary>
    /// <param name="ahead">How many words past the next one, 0 for the next itself.</param>
    private GlslToken PeekAt(int ahead) => _at + ahead < _words.Count ? _words[_at + ahead] : Last;

    /// <summary>Reads the next word, whatever it is.</summary>
    /// <exception cref="GlslException">No word is left.</exception>
    private GlslToken Next()
    {
        GlslToken word = Peek;
        _at++;
        return word;
    }

    /// <summary>Reads the next word if it is a mark, and returns whether it was; any other word is left to be read.</summary>
    /// <param name="mark">What the word must be to be read, as ";" or "[".</param>
    private bool TakeMark(string mark)
    {
        if (!AtEnd && _words[_at].Is(mark))
        {
            _at++;
            return true;
        }

        return false;
    }

    /// <summary>Reads the next word, which must be a mark, and returns it.</summary>
    /// <param name="mark">What the word must be, as ";" or ")", which the error names when it is not.</param>
    /// <exception cref="GlslException">The word is another, or none is left.</exception>
    private GlslToken Expect(string mark)
    {
        GlslToken word = Next();
        return word.Is(mark) ? word : throw GlslException.At(word, $"\"{mark}\" was expected");
    }

    /// <summary>Reads the next word, which must be a name, and returns it.</summary>
    /// <exception cref="GlslException">The word is no name, or none is left.</exception>
    private GlslToken ExpectName()
    {
        GlslToken word = Next();
        return word.Kind == GlslTokenKind.Name ? word : throw GlslException.At(word, "a name was expected");
    }

    /// <summary>Passes over words up to a mark, and over the mark: for a precision statement, which says nothing that is drawn.</summary>
    /// <param name="mark">Where to stop, the ";" that ends the statement; a shader that ends first is an error.</param>
    private void SkipPast(string mark)
    {
        while (!Next().Is(mark))
        {
        }
    }

    /// <summary>Whether <paramref name="word"/> names a type: one of GLSL's, or a structure declared so far.</summary>
    /// <param name="word">Any word; a type Godot has none of counts too, so that it is refused by name when it is checked.</param>
    private bool IsTypeName(GlslToken word) =>
        word.Kind == GlslTokenKind.Name && (GlslType.Named(word.Text) is not null || GlslType.IsUnsupportedName(word.Text) || _structs.Contains(word.Text));

    /// <summary>A part at the top level; none for a layout given to a whole stage, which says nothing that is drawn.</summary>
    private GlslTopLevel? TopLevel()
    {
        GlslToken first = Peek;
        GlslQualifiers qualifiers = Qualifiers();

        // A block: uniform Name { ... } instance;
        if (Peek.Kind == GlslTokenKind.Name && !IsTypeName(Peek) && PeekAt(1).Is("{")
            && (qualifiers.Has("uniform") || qualifiers.Has("buffer") || qualifiers.Has("in") || qualifiers.Has("out")))
        {
            GlslToken name = Next();
            Expect("{");
            var members = new List<GlslDeclaration>();
            while (!TakeMark("}"))
                members.Add(Declaration(Qualifiers(), TypeSpec()));
            string? instance = null;
            if (Peek.Kind == GlslTokenKind.Name)
            {
                instance = Next().Text;
                if (Peek.Is("["))
                    throw GlslException.At(Peek, "an array of blocks cannot be drawn");
            }

            Expect(";");
            return new GlslBlock { At = first, Qualifiers = qualifiers, Name = name.Text, Members = members, Instance = instance };
        }

        if (Peek.Is(";"))
        {
            Next();
            return null;
        }

        GlslTypeSpec type = TypeSpec();
        if (type.Struct is { } declared && Peek.Is(";"))
        {
            Next();
            return new GlslStructDeclaration { At = first, Struct = declared };
        }

        if (Peek.Kind == GlslTokenKind.Name && PeekAt(1).Is("("))
            return Function(type, first);
        return Declaration(qualifiers, type);
    }

    /// <summary>A function from its name on: its parameters, and its body or the semicolon of one declared only.</summary>
    /// <param name="returns">The type it returns, already read.</param>
    /// <param name="first">The first word of the whole, its qualifiers' if it has any.</param>
    private GlslFunction Function(GlslTypeSpec returns, GlslToken first)
    {
        GlslToken name = ExpectName();
        Expect("(");
        var parameters = new List<GlslParameter>();
        if (!TakeMark(")"))
        {
            // f(void) takes nothing.
            if (Peek.IsName("void") && PeekAt(1).Is(")"))
            {
                Next();
                Next();
            }
            else
            {
                do
                {
                    GlslToken at = Peek;
                    GlslQualifiers qualifiers = Qualifiers();
                    GlslTypeSpec type = TypeSpec();
                    string? parameterName = Peek.Kind == GlslTokenKind.Name ? Next().Text : null;
                    parameters.Add(new GlslParameter { At = at, Qualifiers = qualifiers, Type = type, Name = parameterName, Sizes = Sizes() });
                }
                while (TakeMark(","));
                Expect(")");
            }
        }

        GlslBlockStatement? body = null;
        if (!TakeMark(";"))
            body = Block();
        return new GlslFunction { At = first, Returns = returns, Name = name.Text, Parameters = parameters, Body = body };
    }

    /// <summary>The qualifying words and layouts that stand here, as many as there are; none at all is no error.</summary>
    private GlslQualifiers Qualifiers()
    {
        var qualifiers = new GlslQualifiers();
        while (!AtEnd)
        {
            GlslToken word = Peek;
            if (word.IsName("layout"))
            {
                Next();
                Expect("(");
                do
                {
                    string key = ExpectName().Text;
                    string? value = null;
                    if (TakeMark("="))
                    {
                        GlslToken given = Next();
                        value = given.Text;
                    }

                    qualifiers.Layout[key] = value;
                }
                while (TakeMark(","));
                Expect(")");
                continue;
            }

            if (word.Kind == GlslTokenKind.Name && QualifierWords.Contains(word.Text))
            {
                Next();
                qualifiers.Words.Add(word.Text);
                continue;
            }

            break;
        }

        return qualifiers;
    }

    /// <summary>
    /// A type as written, with any array sizes that follow it at once: a name, or a structure declared in place, which is
    /// given a name of its own if it has none.
    /// </summary>
    /// <exception cref="GlslException">No type stands here.</exception>
    private GlslTypeSpec TypeSpec()
    {
        GlslToken word = Peek;
        if (word.IsName("struct"))
        {
            Next();
            string name = Peek.Kind == GlslTokenKind.Name ? Next().Text : $"anonymous_{word.Line}_{_at}";
            _structs.Add(name);
            Expect("{");
            var fields = new List<GlslDeclaration>();
            while (!TakeMark("}"))
                fields.Add(Declaration(Qualifiers(), TypeSpec()));
            var declared = new GlslStruct { At = word, Name = name, Fields = fields };
            return new GlslTypeSpec { At = word, Name = name, Struct = declared, Sizes = Sizes() };
        }

        if (!IsTypeName(word))
            throw GlslException.At(word, "a type was expected");
        Next();
        return new GlslTypeSpec { At = word, Name = word.Text, Sizes = Sizes() };
    }

    /// <summary>The sizes of arrays written in brackets, null for a pair of brackets with no size.</summary>
    private List<GlslExpr?> Sizes()
    {
        var sizes = new List<GlslExpr?>();
        while (TakeMark("["))
        {
            if (TakeMark("]"))
            {
                sizes.Add(null);
                continue;
            }

            sizes.Add(Expression());
            Expect("]");
        }

        return sizes;
    }

    /// <summary>The names a declaration declares, each with its array sizes and what it starts as, through its semicolon.</summary>
    /// <param name="qualifiers">What was read before the type, which holds for every name.</param>
    /// <param name="type">The type read before the names, whose first word is where the declaration is said to stand.</param>
    private GlslDeclaration Declaration(GlslQualifiers qualifiers, GlslTypeSpec type)
    {
        var names = new List<GlslDeclarator>();
        if (!Peek.Is(";"))
        {
            do
            {
                GlslToken name = ExpectName();
                List<GlslExpr?> sizes = Sizes();
                GlslExpr? initial = TakeMark("=") ? Initializer() : null;
                names.Add(new GlslDeclarator { At = name, Name = name.Text, Sizes = sizes, Initial = initial });
            }
            while (TakeMark(","));
        }

        Expect(";");
        return new GlslDeclaration { At = type.At, Qualifiers = qualifiers, Type = type, Names = names };
    }

    /// <summary>What a variable starts as, its "=" already read: an expression, or values in braces, which may hold more in braces.</summary>
    private GlslExpr Initializer()
    {
        if (!Peek.Is("{"))
            return Assignment();
        GlslToken open = Next();
        var items = new List<GlslExpr>();
        while (!TakeMark("}"))
        {
            items.Add(Initializer());
            if (!TakeMark(","))
            {
                Expect("}");
                break;
            }
        }

        return new GlslInitializerList { At = open, Items = items };
    }

    /// <summary>Statements in braces, both braces read.</summary>
    private GlslBlockStatement Block()
    {
        GlslToken open = Expect("{");
        var statements = new List<GlslStatement>();
        while (!TakeMark("}"))
            statements.Add(Statement());
        return new GlslBlockStatement { At = open, Statements = statements };
    }

    /// <summary>
    /// A statement of any kind, with whatever it holds. A lone semicolon is an expression statement with no expression, and a
    /// switch's cases stand among the statements of its body.
    /// </summary>
    private GlslStatement Statement()
    {
        GlslToken word = Peek;
        if (word.Is("{"))
            return Block();
        if (word.Is(";"))
        {
            Next();
            return new GlslExpressionStatement { At = word };
        }

        if (word.Kind == GlslTokenKind.Name)
        {
            switch (word.Text)
            {
                case "if":
                {
                    Next();
                    Expect("(");
                    GlslExpr condition = Expression();
                    Expect(")");
                    GlslStatement then = Statement();
                    GlslStatement? otherwise = null;
                    if (!AtEnd && Peek.IsName("else"))
                    {
                        Next();
                        otherwise = Statement();
                    }

                    return new GlslIf { At = word, Condition = condition, Then = then, Else = otherwise };
                }

                case "for":
                {
                    Next();
                    Expect("(");
                    GlslStatement? initial = Peek.Is(";") ? null : SimpleStatement();
                    if (initial is null)
                        Expect(";");
                    GlslExpr? condition = Peek.Is(";") ? null : Expression();
                    Expect(";");
                    GlslExpr? step = Peek.Is(")") ? null : Expression();
                    Expect(")");
                    return new GlslFor { At = word, Initial = initial, Condition = condition, Step = step, Body = Statement() };
                }

                case "while":
                {
                    Next();
                    Expect("(");
                    GlslExpr condition = Expression();
                    Expect(")");
                    return new GlslWhile { At = word, Condition = condition, Body = Statement() };
                }

                case "do":
                {
                    Next();
                    GlslStatement body = Statement();
                    if (!Next().IsName("while"))
                        throw GlslException.At(word, "a do loop has no while");
                    Expect("(");
                    GlslExpr condition = Expression();
                    Expect(")");
                    Expect(";");
                    return new GlslDoWhile { At = word, Body = body, Condition = condition };
                }

                case "switch":
                {
                    Next();
                    Expect("(");
                    GlslExpr value = Expression();
                    Expect(")");
                    Expect("{");
                    var body = new List<GlslStatement>();
                    while (!TakeMark("}"))
                        body.Add(Statement());
                    return new GlslSwitch { At = word, Value = value, Body = body };
                }

                case "case":
                {
                    Next();
                    GlslExpr value = Expression();
                    Expect(":");
                    return new GlslCase { At = word, Value = value };
                }

                case "default":
                    Next();
                    Expect(":");
                    return new GlslCase { At = word };
                case "return":
                {
                    Next();
                    GlslExpr? value = Peek.Is(";") ? null : Expression();
                    Expect(";");
                    return new GlslReturn { At = word, Value = value };
                }

                case "break":
                case "continue":
                case "discard":
                    Next();
                    Expect(";");
                    return new GlslJump { At = word, Word = word.Text };
            }
        }

        return SimpleStatement();
    }

    /// <summary>A declaration or an expression, ending with its semicolon.</summary>
    private GlslStatement SimpleStatement()
    {
        GlslToken word = Peek;
        if (IsDeclarationAhead())
        {
            GlslQualifiers qualifiers = Qualifiers();
            GlslTypeSpec type = TypeSpec();
            if (type.Struct is { } declared && Peek.Is(";"))
            {
                Next();
                return new GlslStructStatement { At = word, Struct = declared };
            }

            return new GlslDeclarationStatement { At = word, Declaration = Declaration(qualifiers, type) };
        }

        GlslExpr expression = Expression();
        Expect(";");
        return new GlslExpressionStatement { At = word, Expression = expression };
    }

    /// <summary>Whether a declaration begins here: a qualifier, a structure, or a type followed by a name or by an array's brackets and a name.</summary>
    private bool IsDeclarationAhead()
    {
        GlslToken word = Peek;
        if (word.Kind != GlslTokenKind.Name)
            return false;
        if (QualifierWords.Contains(word.Text) || word.Text is "layout" or "struct")
            return true;
        if (!IsTypeName(word))
            return false;
        int ahead = 1;
        while (PeekAt(ahead).Is("["))
        {
            int depth = 0;
            do
            {
                if (PeekAt(ahead).Is("["))
                    depth++;
                else if (PeekAt(ahead).Is("]"))
                    depth--;
                ahead++;
            }
            while (depth > 0 && _at + ahead < _words.Count);
        }

        return PeekAt(ahead).Kind == GlslTokenKind.Name;
    }

    /// <summary>An expression, commas included.</summary>
    private GlslExpr Expression()
    {
        GlslExpr first = Assignment();
        if (AtEnd || !Peek.Is(","))
            return first;
        var items = new List<GlslExpr> { first };
        while (TakeMark(","))
            items.Add(Assignment());
        return new GlslSequence { At = first.At, Items = items };
    }

    /// <summary>The marks that assign: the plain one, and those that work a value into what the target holds.</summary>
    private static readonly HashSet<string> AssignmentMarks = ["=", "+=", "-=", "*=", "/=", "%=", "<<=", ">>=", "&=", "|=", "^="];

    /// <summary>An expression with no comma outside parentheses: an assignment, the rightmost first, or what stands in one's place.</summary>
    private GlslExpr Assignment()
    {
        GlslExpr target = Conditional();
        if (!AtEnd && Peek.Kind == GlslTokenKind.Mark && AssignmentMarks.Contains(Peek.Text))
        {
            GlslToken mark = Next();
            return new GlslAssign { At = mark, Operator = mark.Text, Target = target, Value = Assignment() };
        }

        return target;
    }

    /// <summary>A choice of two values by ?:, or with no question mark what would be its condition.</summary>
    private GlslExpr Conditional()
    {
        GlslExpr condition = Binary(0);
        if (AtEnd || !Peek.Is("?"))
            return condition;
        GlslToken mark = Next();
        GlslExpr then = Expression();
        Expect(":");
        GlslExpr otherwise = Assignment();
        return new GlslConditional { At = mark, Condition = condition, Then = then, Else = otherwise };
    }

    /// <summary>The operators of two operands, by how tightly they bind, the loosest first.</summary>
    private static readonly string[][] Levels =
    [
        ["||"], ["^^"], ["&&"], ["|"], ["^"], ["&"], ["==", "!="], ["<", ">", "<=", ">="], ["<<", ">>"], ["+", "-"], ["*", "/", "%"],
    ];

    /// <summary>Operators of one level and whatever binds tighter, those of the same level grouped from the left.</summary>
    /// <param name="level">The level, by its place among <see cref="Levels"/>; past the last, an expression with no operator of two operands.</param>
    private GlslExpr Binary(int level)
    {
        if (level == Levels.Length)
            return Unary();
        GlslExpr left = Binary(level + 1);
        while (!AtEnd && Peek.Kind == GlslTokenKind.Mark && Levels[level].Contains(Peek.Text))
        {
            GlslToken mark = Next();
            left = new GlslBinary { At = mark, Operator = mark.Text, Left = left, Right = Binary(level + 1) };
        }

        return left;
    }

    /// <summary>An operator written before its operand, as many as stand there, or a value with what follows it.</summary>
    private GlslExpr Unary()
    {
        GlslToken word = Peek;
        if (word.Kind == GlslTokenKind.Mark && word.Text is "++" or "--" or "+" or "-" or "!" or "~")
        {
            Next();
            return new GlslUnary { At = word, Operator = word.Text, Operand = Unary() };
        }

        return Postfix(Primary());
    }

    /// <summary>A value with whatever is written after it: indices, members, an array's length() and ++ or --, one round another.</summary>
    /// <param name="value">What was read before them, which the first of them is applied to; given back alone where none follows.</param>
    private GlslExpr Postfix(GlslExpr value)
    {
        while (!AtEnd)
        {
            GlslToken word = Peek;
            if (word.Is("["))
            {
                Next();
                GlslExpr index = Expression();
                Expect("]");
                value = new GlslIndex { At = word, Base = value, Index = index };
            }
            else if (word.Is("."))
            {
                Next();
                GlslToken member = ExpectName();
                if (member.Text == "length" && Peek.Is("("))
                {
                    Next();
                    Expect(")");
                    value = new GlslLength { At = member, Base = value };
                }
                else
                {
                    value = new GlslMember { At = member, Base = value, Name = member.Text };
                }
            }
            else if (word.Is("++") || word.Is("--"))
            {
                Next();
                value = new GlslUnary { At = word, Operator = word.Text, Operand = value, After = true };
            }
            else
            {
                break;
            }
        }

        return value;
    }

    /// <summary>The smallest expression: a number, true or false, one in parentheses, a constructor, a call or a name.</summary>
    /// <exception cref="GlslException">None of them stands here.</exception>
    private GlslExpr Primary()
    {
        GlslToken word = Next();
        switch (word.Kind)
        {
            case GlslTokenKind.Number:
                return Number(word);
            case GlslTokenKind.Mark when word.Text == "(":
            {
                GlslExpr inner = Expression();
                Expect(")");
                return inner;
            }

            case GlslTokenKind.Name when word.Text is "true" or "false":
                return new GlslLiteral { At = word, Kind = GlslLiteralKind.Bool, Value = word.Text };
            case GlslTokenKind.Name when IsTypeName(word):
            {
                // A constructor: of a type, or of an array of it.
                _at--;
                GlslTypeSpec type = TypeSpec();
                Expect("(");
                return new GlslCall { At = word, Callee = word.Text, Constructs = type, Arguments = Arguments() };
            }

            case GlslTokenKind.Name when !AtEnd && Peek.Is("("):
                Next();
                return new GlslCall { At = word, Callee = word.Text, Arguments = Arguments() };
            case GlslTokenKind.Name:
                return new GlslName { At = word, Name = word.Text };
            default:
                throw GlslException.At(word, "an expression was expected");
        }
    }

    /// <summary>A call's arguments, its opening parenthesis already read.</summary>
    private List<GlslExpr> Arguments()
    {
        var arguments = new List<GlslExpr>();
        if (TakeMark(")"))
            return arguments;

        // f(void) is given nothing.
        if (Peek.IsName("void") && PeekAt(1).Is(")"))
        {
            Next();
            Next();
            return arguments;
        }

        do
        {
            arguments.Add(Assignment());
        }
        while (TakeMark(","));
        Expect(")");
        return arguments;
    }

    /// <summary>A number as written: a whole number in decimal, octal or hexadecimal, unsigned or not, or a fraction, read into its value.</summary>
    /// <param name="word">The number's word, its suffix with it.</param>
    private static GlslLiteral Number(GlslToken word)
    {
        string text = word.Text;
        bool fraction = !text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && (text.Contains('.', StringComparison.Ordinal) || text.Contains('e', StringComparison.OrdinalIgnoreCase)
                || text.EndsWith('f') || text.EndsWith('F') || text.EndsWith("lf", StringComparison.OrdinalIgnoreCase));
        if (fraction)
        {
            string digits = text.TrimEnd('f', 'F', 'l', 'L', 'h', 'H');
            double value = double.Parse(digits, NumberStyles.Float, CultureInfo.InvariantCulture);
            return new GlslLiteral { At = word, Kind = GlslLiteralKind.Float, Value = value.ToString("R", CultureInfo.InvariantCulture) };
        }

        bool unsigned = text.EndsWith('u') || text.EndsWith('U');
        string whole = text.TrimEnd('u', 'U');
        ulong number;
        if (whole.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            number = ulong.Parse(whole[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        else if (whole.Length > 1 && whole[0] == '0')
            number = Convert.ToUInt64(whole, 8);
        else
            number = ulong.Parse(whole, NumberStyles.None, CultureInfo.InvariantCulture);
        if (!unsigned && number > int.MaxValue)
        {
            // A whole number too large for an int is read as GLSL reads it: the same bits.
            return new GlslLiteral { At = word, Kind = GlslLiteralKind.Int, Value = unchecked((int)(uint)number).ToString(CultureInfo.InvariantCulture) };
        }

        return new GlslLiteral
        {
            At = word,
            Kind = unsigned ? GlslLiteralKind.Uint : GlslLiteralKind.Int,
            Value = number.ToString(CultureInfo.InvariantCulture),
        };
    }
}
