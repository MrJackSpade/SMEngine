namespace Engine.Filters;

/// <summary>What kind of word of a shader's text a token is.</summary>
public enum GlslTokenKind
{
    /// <summary>A name: of a type, a variable, a function, a macro or a keyword.</summary>
    Name,

    /// <summary>A number, as written.</summary>
    Number,

    /// <summary>An operator or a mark of punctuation.</summary>
    Mark,

    /// <summary>A string in quotes, met only in the preprocessor's lines.</summary>
    Text,
}

/// <summary>One word of a shader's text: what kind it is, as written, and the file and line it was written on.</summary>
/// <param name="Kind">Whether it is a name, a number, a mark or a string, by which it is told how its text is read.</param>
/// <param name="Text">The word as written; for a string, what is between its quotes.</param>
/// <param name="File">The path of the file it was written in; for a word a macro gave, the file the macro was used in.</param>
/// <param name="Line">The line of that file, counted from one; 0 for a word written in no file.</param>
public sealed record GlslToken(GlslTokenKind Kind, string Text, string File, int Line)
{
    /// <summary>Whether it is the mark <paramref name="mark"/>.</summary>
    /// <param name="mark">The operator or punctuation asked about, whole, as "(" or "&lt;&lt;=".</param>
    public bool Is(string mark) => Kind == GlslTokenKind.Mark && Text == mark;

    /// <summary>Whether it is the name <paramref name="name"/>.</summary>
    /// <param name="name">The name, a keyword's too, in the letters it is written in.</param>
    public bool IsName(string name) => Kind == GlslTokenKind.Name && Text == name;

    /// <summary>Where it was written, for an error.</summary>
    public string Where => $"{File}:{Line}";
}

/// <summary>A shader's text that cannot be read or drawn: where, and why.</summary>
/// <param name="message">The file and line, and what is wrong there.</param>
public sealed class GlslException(string message) : Exception(message)
{
    /// <summary>An error at <paramref name="token"/>.</summary>
    /// <param name="token">The word it is at, whose file, line and text the error tells.</param>
    /// <param name="message">What is wrong, with no full stop.</param>
    public static GlslException At(GlslToken token, string message) => new($"{token.Where}: {message} (at \"{token.Text}\")");
}

/// <summary>Splits a shader's text into its words.</summary>
public static class GlslLexer
{
    /// <summary>The marks, longest first so that each is read whole.</summary>
    private static readonly string[] Marks =
    [
        "<<=", ">>=", "++", "--", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "^^", "+=", "-=", "*=", "/=", "%=",
        "&=", "|=", "^=", "##", "+", "-", "*", "/", "%", "<", ">", "=", "!", "~", "&", "|", "^", "?", ":", ";", ",",
        ".", "(", ")", "{", "}", "[", "]", "#",
    ];

    /// <summary>The words of one line of text, written in <paramref name="file"/> on <paramref name="line"/>, its comments already taken out.</summary>
    /// <param name="text">The line's text, or a part of it.</param>
    /// <param name="file">The path of the file, which each word is marked with.</param>
    /// <param name="line">The line's number, counted from one, which each word is marked with.</param>
    /// <exception cref="GlslException">The line holds a character no word begins with.</exception>
    public static List<GlslToken> Words(string text, string file, int line)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = new List<GlslToken>();
        int at = 0;
        while (at < text.Length)
        {
            char first = text[at];
            if (char.IsWhiteSpace(first))
            {
                at++;
                continue;
            }

            int start = at;
            if (char.IsLetter(first) || first == '_')
            {
                while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '_'))
                    at++;
                words.Add(new GlslToken(GlslTokenKind.Name, text[start..at], file, line));
                continue;
            }

            if (char.IsDigit(first) || (first == '.' && at + 1 < text.Length && char.IsDigit(text[at + 1])))
            {
                at = NumberEnd(text, at);
                words.Add(new GlslToken(GlslTokenKind.Number, text[start..at], file, line));
                continue;
            }

            if (first == '"')
            {
                int close = text.IndexOf('"', at + 1);
                if (close < 0)
                    throw new GlslException($"{file}:{line}: a string is not closed.");
                words.Add(new GlslToken(GlslTokenKind.Text, text[(at + 1)..close], file, line));
                at = close + 1;
                continue;
            }

            string? mark = Marks.FirstOrDefault(each => string.CompareOrdinal(text, at, each, 0, each.Length) == 0);
            if (mark is null)
                throw new GlslException($"{file}:{line}: no word of a shader begins with '{first}'.");
            words.Add(new GlslToken(GlslTokenKind.Mark, mark, file, line));
            at += mark.Length;
        }

        return words;
    }

    /// <summary>Where the number beginning at <paramref name="at"/> ends: a whole number, hexadecimal or not, or a fraction with its exponent, and any suffix.</summary>
    /// <param name="text">The line the number stands in, read on until a character that is no part of it.</param>
    /// <param name="at">The place in it of the number's first character, a digit or a point.</param>
    /// <returns>The place just past its last character.</returns>
    private static int NumberEnd(string text, int at)
    {
        if (text[at] == '0' && at + 1 < text.Length && (text[at + 1] == 'x' || text[at + 1] == 'X'))
        {
            at += 2;
            while (at < text.Length && Uri.IsHexDigit(text[at]))
                at++;
        }
        else
        {
            while (at < text.Length && char.IsDigit(text[at]))
                at++;
            if (at < text.Length && text[at] == '.')
            {
                at++;
                while (at < text.Length && char.IsDigit(text[at]))
                    at++;
            }

            if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
            {
                int exponent = at + 1;
                if (exponent < text.Length && (text[exponent] == '+' || text[exponent] == '-'))
                    exponent++;
                if (exponent < text.Length && char.IsDigit(text[exponent]))
                {
                    at = exponent;
                    while (at < text.Length && char.IsDigit(text[at]))
                        at++;
                }
            }
        }

        while (at < text.Length && "uUfFlLhH".Contains(text[at], StringComparison.Ordinal))
            at++;
        return at;
    }
}
