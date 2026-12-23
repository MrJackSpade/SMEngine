using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Engine.Filters;

/// <summary>
/// The C-like preprocessor every GLSL shader is run through before it is read: its macros defined and expanded, its
/// conditional lines kept or dropped, the files it includes read in their place. What it gives is the shader's words,
/// every macro expanded; the version, extension, line and pragma lines are dropped, as nothing of them is drawn.
/// </summary>
public sealed class GlslPreprocessor
{
    /// <summary>A macro: its parameters, if it takes any, and the words it stands for.</summary>
    /// <param name="Parameters">The names of its parameters, in order; empty for one written with nothing in its parentheses, and null for one that takes none.</param>
    /// <param name="Body">The words it stands for, its parameters among them by name.</param>
    private sealed record Macro(IReadOnlyList<string>? Parameters, IReadOnlyList<GlslToken> Body);

    /// <summary>One conditional block open: whether the lines now read are kept, and whether any of its branches has been taken.</summary>
    /// <param name="Outer">Whether the lines about it are kept; if not, none of its own are.</param>
    /// <param name="Taken">Whether one of its branches so far has been taken, so that no later one is.</param>
    /// <param name="Keeps">Whether the lines of the branch now read are kept.</param>
    /// <param name="SeenElse">Whether its #else has been read, after which it can have no other branch.</param>
    private sealed record Branch(bool Outer, bool Taken, bool Keeps, bool SeenElse);

    /// <summary>The macros defined as the text stands where it is being read, by name.</summary>
    private readonly Dictionary<string, Macro> _macros = [];

    /// <summary>Reads an included file: given the file that includes it and the path written, its text and its own path.</summary>
    private readonly Func<string, string, (string Text, string File)> _include;

    /// <summary>
    /// A preprocessor with each of <paramref name="defined"/> defined to its words, reading an included file by
    /// <paramref name="include"/>: given the file that includes it and the path written, its text and its own path.
    /// </summary>
    /// <param name="defined">The macros defined before the first line, by name, each with the text it stands for, which may be empty.</param>
    /// <param name="include">What reads an included file; its errors are its own.</param>
    public GlslPreprocessor(IReadOnlyDictionary<string, string> defined, Func<string, string, (string Text, string File)> include)
    {
        ArgumentNullException.ThrowIfNull(defined);
        ArgumentNullException.ThrowIfNull(include);
        _include = include;
        foreach ((string name, string words) in defined)
            _macros[name] = new Macro(null, GlslLexer.Words(words, "(defined)", 0));
    }

    /// <summary>The words of <paramref name="text"/>, written in <paramref name="file"/>, preprocessed.</summary>
    /// <param name="text">The shader as its file has it, comments and directives and all.</param>
    /// <param name="file">The path it was read from, which its words and errors are placed by and its includes are found from.</param>
    /// <exception cref="GlslException">A directive is malformed, a conditional is not closed, or the text calls for an error.</exception>
    public List<GlslToken> Run(string text, string file)
    {
        ArgumentNullException.ThrowIfNull(text);
        var output = new List<GlslToken>();
        Read(text, file, output, depth: 0);
        return output;
    }

    /// <summary>Reads <paramref name="text"/> into <paramref name="output"/>, the files it includes in their places.</summary>
    /// <param name="text">One file's text, whose conditionals must all be closed within it.</param>
    /// <param name="file">The path of that file, which its words and errors are placed by and its includes are found from.</param>
    /// <param name="output">Where its words are added, after those of what was read before it.</param>
    /// <param name="depth">How many files deep it is included, 0 for the shader itself.</param>
    private void Read(string text, string file, List<GlslToken> output, int depth)
    {
        if (depth > 32)
            throw new GlslException($"{file}: files include each other more than 32 deep.");
        var branches = new Stack<Branch>();
        var pending = new List<GlslToken>();
        bool Keeping() => branches.Count == 0 || branches.Peek().Keeps;

        foreach ((string line, int number) in Lines(text))
        {
            string trimmed = line.TrimStart();
            if (!trimmed.StartsWith('#'))
            {
                if (Keeping())
                    pending.AddRange(GlslLexer.Words(line, file, number));
                continue;
            }

            // A directive: the words gathered so far are expanded by the macros as they stand before it.
            output.AddRange(Expand(pending));
            pending.Clear();
            string rest = trimmed[1..].TrimStart();
            int nameEnd = 0;
            while (nameEnd < rest.Length && (char.IsLetter(rest[nameEnd]) || rest[nameEnd] == '_'))
                nameEnd++;
            string directive = rest[..nameEnd];
            string argument = rest[nameEnd..];
            switch (directive)
            {
                case "if":
                    branches.Push(Open(Keeping(), Keeping() && Evaluate(argument, file, number)));
                    break;
                case "ifdef":
                    branches.Push(Open(Keeping(), Keeping() && _macros.ContainsKey(NameIn(argument, file, number))));
                    break;
                case "ifndef":
                    branches.Push(Open(Keeping(), Keeping() && !_macros.ContainsKey(NameIn(argument, file, number))));
                    break;
                case "elif":
                {
                    Branch open = Current(branches, file, number, directive);
                    if (open.SeenElse)
                        throw new GlslException($"{file}:{number}: #elif after #else.");
                    bool takes = open.Outer && !open.Taken && Evaluate(argument, file, number);
                    branches.Pop();
                    branches.Push(open with { Taken = open.Taken || takes, Keeps = takes });
                    break;
                }
                case "else":
                {
                    Branch open = Current(branches, file, number, directive);
                    if (open.SeenElse)
                        throw new GlslException($"{file}:{number}: a second #else.");
                    branches.Pop();
                    branches.Push(open with { Taken = true, Keeps = open.Outer && !open.Taken, SeenElse = true });
                    break;
                }
                case "endif":
                    Current(branches, file, number, directive);
                    branches.Pop();
                    break;
                case "" when argument.Trim().Length == 0:
                    break;
                default:
                    if (Keeping())
                        Directive(directive, argument, file, number, output, depth);
                    break;
            }
        }

        if (branches.Count > 0)
            throw new GlslException($"{file}: a conditional is not closed by #endif.");
        output.AddRange(Expand(pending));
    }

    /// <summary>A conditional opened inside one that keeps its lines or not, taking its first branch or not.</summary>
    /// <param name="outer">Whether the lines about it are kept.</param>
    /// <param name="takes">Whether its first branch is taken; never where the lines about it are not kept.</param>
    private static Branch Open(bool outer, bool takes) => new(outer, takes, takes, SeenElse: false);

    /// <summary>The innermost conditional open, for a directive that goes on with it or ends it.</summary>
    /// <param name="branches">The conditionals open in the file being read, the innermost on top; none is an error.</param>
    /// <param name="file">The path of that file, for the error.</param>
    /// <param name="line">The line the directive is on, for the error.</param>
    /// <param name="directive">The directive's name with no "#", for the error.</param>
    private static Branch Current(Stack<Branch> branches, string file, int line, string directive) =>
        branches.Count > 0 ? branches.Peek() : throw new GlslException($"{file}:{line}: #{directive} with no conditional open.");

    /// <summary>A directive other than a conditional, met where lines are kept.</summary>
    /// <param name="directive">Its name with no "#"; one the preprocessor does not know is an error.</param>
    /// <param name="argument">The rest of its line, which says what is defined, forgotten or included.</param>
    /// <param name="file">The path of the file it is written in, which an included file's is read from.</param>
    /// <param name="line">The number of its line, which its words and errors are placed by.</param>
    /// <param name="output">Where the words of a file it includes are added.</param>
    /// <param name="depth">How many files deep its own file is included.</param>
    private void Directive(string directive, string argument, string file, int line, List<GlslToken> output, int depth)
    {
        switch (directive)
        {
            case "define":
                Define(argument, file, line);
                break;
            case "undef":
                _macros.Remove(NameIn(argument, file, line));
                break;
            case "include":
            {
                List<GlslToken> words = GlslLexer.Words(argument, file, line);
                if (words is not [{ Kind: GlslTokenKind.Text } path])
                    throw new GlslException($"{file}:{line}: #include names no file in quotes.");
                (string text, string included) = _include(file, path.Text);
                Read(text, included, output, depth + 1);
                break;
            }
            case "error":
                throw new GlslException($"{file}:{line}: the shader stops with #error{argument}.");
            case "version":
            case "extension":
            case "line":
            case "pragma":
                break;
            default:
                throw new GlslException($"{file}:{line}: the preprocessor has no directive #{directive}.");
        }
    }

    /// <summary>Defines the macro <paramref name="argument"/> sets out: a name, its parameters if a parenthesis follows it at once, and its words.</summary>
    /// <param name="argument">What follows #define on its line; a macro of the same name is replaced.</param>
    /// <param name="file">The path of the file it is written in, which its words are placed by.</param>
    /// <param name="line">The number of its line, which the macro's words are marked with until it is used.</param>
    private void Define(string argument, string file, int line)
    {
        string text = argument.TrimStart();
        int end = 0;
        while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
            end++;
        if (end == 0)
            throw new GlslException($"{file}:{line}: #define names no macro.");
        string name = text[..end];
        List<string>? parameters = null;
        string body = text[end..];
        if (body.StartsWith('('))
        {
            int close = body.IndexOf(')', StringComparison.Ordinal);
            if (close < 0)
                throw new GlslException($"{file}:{line}: the parameters of the macro \"{name}\" are not closed.");
            parameters = [.. body[1..close].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
            body = body[(close + 1)..];
        }

        _macros[name] = new Macro(parameters, GlslLexer.Words(body, file, line));
    }

    /// <summary>The one macro's name a directive is given, as #ifdef and #undef are.</summary>
    /// <param name="argument">What follows the directive on its line; anything but one name is an error.</param>
    /// <param name="file">The path of the file it is written in, for the error.</param>
    /// <param name="line">The line it is on, for the error.</param>
    private static string NameIn(string argument, string file, int line)
    {
        List<GlslToken> words = GlslLexer.Words(argument, file, line);
        return words is [{ Kind: GlslTokenKind.Name } name]
            ? name.Text
            : throw new GlslException($"{file}:{line}: a macro's name was expected, not \"{argument.Trim()}\".");
    }

    /// <summary>A word as it is expanded: the macros it came out of, which are not expanded again where it stands.</summary>
    /// <param name="Word">What is written there, a macro's name still to be expanded among them.</param>
    /// <param name="Hidden">The names of those macros; none for a word as the text has it.</param>
    private readonly record struct Marked(GlslToken Word, ImmutableHashSet<string> Hidden);

    /// <summary><paramref name="words"/> with every macro expanded, each expansion read again with what follows it.</summary>
    /// <param name="words">Words as the text has them, up to the next directive.</param>
    private List<GlslToken> Expand(IReadOnlyList<GlslToken> words) =>
        [.. ExpandMarked([.. words.Select(word => new Marked(word, ImmutableHashSet<string>.Empty))]).Select(marked => marked.Word)];

    /// <summary>
    /// Expands every macro among some words: each is put in its name's place, its arguments in its parameters', and read on
    /// from its first word. A macro that takes arguments is left as its name where no parenthesis follows it.
    /// </summary>
    /// <param name="work">The words, with what each hides; the list is used up in the work.</param>
    /// <returns>The words with no macro left to expand, each with what it hides.</returns>
    private List<Marked> ExpandMarked(List<Marked> work)
    {
        var output = new List<Marked>(work.Count);
        int at = 0;
        while (at < work.Count)
        {
            (GlslToken word, ImmutableHashSet<string> hidden) = work[at];
            if (word.Kind != GlslTokenKind.Name || hidden.Contains(word.Text) || !_macros.TryGetValue(word.Text, out Macro? macro))
            {
                output.Add(work[at]);
                at++;
                continue;
            }

            if (macro.Parameters is null)
            {
                ImmutableHashSet<string> inside = hidden.Add(word.Text);
                work.RemoveAt(at);
                work.InsertRange(at, Paste([.. macro.Body.Select(each => new Marked(Retagged(each, word), inside))]));
                continue;
            }

            if (at + 1 >= work.Count || !work[at + 1].Word.Is("("))
            {
                output.Add(work[at]);
                at++;
                continue;
            }

            (List<List<Marked>> arguments, int after) = Arguments(work, at + 1);

            // What the expansion hides is what both the macro's name and the parenthesis closing its arguments hide,
            // and the macro itself (Prosser's rule, as C's preprocessors and GLSL's follow it).
            ImmutableHashSet<string> hides = hidden.Intersect(work[after - 1].Hidden).Add(word.Text);
            if (macro.Parameters.Count == 0 && arguments is [[]])
                arguments.Clear();
            if (arguments.Count != macro.Parameters.Count)
                throw GlslException.At(word, $"the macro takes {macro.Parameters.Count} arguments and is given {arguments.Count}");
            var substituted = new List<Marked>();
            for (int index = 0; index < macro.Body.Count; index++)
            {
                GlslToken part = macro.Body[index];
                int parameter = part.Kind == GlslTokenKind.Name ? IndexOf(macro.Parameters, part.Text) : -1;
                if (parameter < 0)
                {
                    substituted.Add(new Marked(Retagged(part, word), hides));
                    continue;
                }

                // An argument beside ## is pasted as written; any other is expanded first. Its words keep what they hide.
                bool pasted = (index > 0 && macro.Body[index - 1].Is("##")) || (index + 1 < macro.Body.Count && macro.Body[index + 1].Is("##"));
                substituted.AddRange((pasted ? arguments[parameter] : ExpandMarked([.. arguments[parameter]]))
                    .Select(marked => new Marked(Retagged(marked.Word, word), marked.Hidden.Union(hides))));
            }

            work.RemoveRange(at, after - at);
            work.InsertRange(at, Paste(substituted));
        }

        return output;
    }

    /// <summary>The arguments of the call whose parenthesis opens at <paramref name="open"/>, and where the call ends.</summary>
    /// <param name="words">All the words being expanded, which are read on from the parenthesis to the one that closes it.</param>
    /// <param name="open">The place among them of the call's opening parenthesis.</param>
    /// <returns>The words of each argument, one empty argument for a call given nothing, and the place just past the closing parenthesis.</returns>
    private static (List<List<Marked>> Arguments, int After) Arguments(List<Marked> words, int open)
    {
        var arguments = new List<List<Marked>> { new() };
        int depth = 0;
        for (int at = open + 1; at < words.Count; at++)
        {
            GlslToken word = words[at].Word;
            if (word.Is("(") || word.Is("[") || word.Is("{"))
                depth++;
            else if (word.Is(")") && depth == 0)
                return (arguments, at + 1);
            else if (word.Is(")") || word.Is("]") || word.Is("}"))
                depth--;
            else if (word.Is(",") && depth == 0)
            {
                arguments.Add([]);
                continue;
            }

            arguments[^1].Add(words[at]);
        }

        throw GlslException.At(words[open].Word, "a macro's arguments are not closed");
    }

    /// <summary>Joins each pair of words either side of ## into one word, which hides what the word on the left did.</summary>
    /// <param name="words">The words of an expansion, its arguments in place.</param>
    private static List<Marked> Paste(IReadOnlyList<Marked> words)
    {
        var output = new List<Marked>(words.Count);
        for (int at = 0; at < words.Count; at++)
        {
            if (words[at].Word.Is("##") && output.Count > 0 && at + 1 < words.Count)
            {
                GlslToken left = output[^1].Word;
                List<GlslToken> joined = GlslLexer.Words(left.Text + words[at + 1].Word.Text, left.File, left.Line);
                if (joined.Count != 1)
                    throw GlslException.At(left, "## joins two words into more than one");
                output[^1] = output[^1] with { Word = joined[0] };
                at++;
                continue;
            }

            output.Add(words[at]);
        }

        return output;
    }

    /// <summary>A word of an expansion, marked as written where the macro was used.</summary>
    /// <param name="word">The word, from the macro's body or its arguments.</param>
    /// <param name="use">The macro's name where the text uses it, whose file and line the word takes.</param>
    private static GlslToken Retagged(GlslToken word, GlslToken use) => word with { File = use.File, Line = use.Line };

    /// <summary>The place of a name in a list, counted from nought; -1 when it is not there.</summary>
    /// <param name="names">A macro's parameters, whose places are those of the arguments given for them.</param>
    /// <param name="name">A name in the macro's body, which may be one of them.</param>
    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int index = 0; index < names.Count; index++)
        {
            if (names[index] == name)
                return index;
        }

        return -1;
    }

    /// <summary>Whether the condition of an #if or #elif holds.</summary>
    /// <param name="condition">What follows the directive on its line: a whole-number expression, which holds unless it is nought.</param>
    /// <param name="file">The path of the file it is written in, for its errors.</param>
    /// <param name="line">The line it is on, for its errors.</param>
    private bool Evaluate(string condition, string file, int line)
    {
        List<GlslToken> words = GlslLexer.Words(condition, file, line);

        // defined NAME and defined(NAME) are answered before anything is expanded.
        var answered = new List<GlslToken>();
        for (int at = 0; at < words.Count; at++)
        {
            if (!words[at].IsName("defined"))
            {
                answered.Add(words[at]);
                continue;
            }

            bool parenthesised = at + 1 < words.Count && words[at + 1].Is("(");
            int nameAt = parenthesised ? at + 2 : at + 1;
            if (nameAt >= words.Count || words[nameAt].Kind != GlslTokenKind.Name)
                throw new GlslException($"{file}:{line}: \"defined\" names no macro.");
            answered.Add(new GlslToken(GlslTokenKind.Number, _macros.ContainsKey(words[nameAt].Text) ? "1" : "0", file, line));
            at = parenthesised ? nameAt + 1 : nameAt;
        }

        List<GlslToken> expanded = Expand(answered);
        var reader = new ConditionReader(expanded, file, line);
        long value = reader.Read();
        return value != 0;
    }

    /// <summary>The lines of <paramref name="text"/>, numbered from one, comments taken out and continued lines joined.</summary>
    /// <param name="text">The text of one file, its lines ended in any of the usual ways.</param>
    /// <returns>Each line, with the number of the line it starts on.</returns>
    private static IEnumerable<(string Line, int Number)> Lines(string text)
    {
        string uncommented = WithoutComments(text);
        string[] lines = uncommented.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var joined = new StringBuilder();
        int startedOn = 0;
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            if (joined.Length == 0)
                startedOn = index + 1;
            if (line.EndsWith('\\'))
            {
                joined.Append(line, 0, line.Length - 1).Append(' ');
                continue;
            }

            joined.Append(line);
            yield return (joined.ToString(), startedOn);
            joined.Clear();
        }

        if (joined.Length > 0)
            yield return (joined.ToString(), startedOn);
    }

    /// <summary><paramref name="text"/> with its comments made spaces, each line kept where it was.</summary>
    /// <param name="text">The text of one file; a comment not closed runs to its end.</param>
    private static string WithoutComments(string text)
    {
        var output = new StringBuilder(text.Length);
        int at = 0;
        while (at < text.Length)
        {
            if (text[at] == '/' && at + 1 < text.Length && text[at + 1] == '/')
            {
                while (at < text.Length && text[at] != '\n' && text[at] != '\r')
                    at++;
                output.Append(' ');
                continue;
            }

            if (text[at] == '/' && at + 1 < text.Length && text[at + 1] == '*')
            {
                int close = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
                int end = close < 0 ? text.Length : close + 2;
                output.Append(' ');
                foreach (char each in text.AsSpan(at, end - at))
                {
                    if (each == '\n')
                        output.Append('\n');
                }

                at = end;
                continue;
            }

            output.Append(text[at]);
            at++;
        }

        return output.ToString();
    }

    /// <summary>Reads the whole-number expression of an #if: C's operators, any name left a zero.</summary>
    /// <param name="words">The condition's words, its macros expanded and "defined" answered.</param>
    /// <param name="file">The path of the file it is written in, for its errors.</param>
    /// <param name="line">The line it is on, for its errors.</param>
    private sealed class ConditionReader(IReadOnlyList<GlslToken> words, string file, int line)
    {
        /// <summary>The word read next, by its place among the condition's.</summary>
        private int _at;

        /// <summary>The value of the whole condition; words left over after it are an error.</summary>
        public long Read()
        {
            long value = Conditional();
            if (_at != words.Count)
                throw new GlslException($"{file}:{line}: the condition does not end at \"{words[_at].Text}\".");
            return value;
        }

        /// <summary>The next word, not yet read; null at the condition's end.</summary>
        private GlslToken? Peek => _at < words.Count ? words[_at] : null;

        /// <summary>Reads the next word if it is a mark, and returns whether it was; any other word is left to be read.</summary>
        /// <param name="mark">What the word must be to be read, as "(" or "?".</param>
        private bool Take(string mark)
        {
            if (Peek is { } next && next.Is(mark))
            {
                _at++;
                return true;
            }

            return false;
        }

        /// <summary>The value of a choice by ?:, or with no question mark of what would be its condition; both of its values are read either way.</summary>
        private long Conditional()
        {
            long condition = Binary(0);
            if (!Take("?"))
                return condition;
            long then = Conditional();
            if (!Take(":"))
                throw new GlslException($"{file}:{line}: a ? in the condition has no :.");
            long otherwise = Conditional();
            return condition != 0 ? then : otherwise;
        }

        /// <summary>The operators of two operands, by how tightly they bind, the loosest first.</summary>
        private static readonly string[][] Levels =
        [
            ["||"], ["&&"], ["|"], ["^"], ["&"], ["==", "!="], ["<", ">", "<=", ">="], ["<<", ">>"], ["+", "-"], ["*", "/", "%"],
        ];

        /// <summary>
        /// The value of operators of one level and whatever binds tighter, from the left. What is true is 1 and what is not
        /// is 0; both sides are read and worked out whatever the first comes to.
        /// </summary>
        /// <param name="level">The level, by its place among <see cref="Levels"/>; past the last, a value with no operator of two operands.</param>
        private long Binary(int level)
        {
            if (level == Levels.Length)
                return Unary();
            long left = Binary(level + 1);
            while (Peek is { Kind: GlslTokenKind.Mark } next && Levels[level].Contains(next.Text))
            {
                _at++;
                long right = Binary(level + 1);
                left = next.Text switch
                {
                    "||" => left != 0 || right != 0 ? 1 : 0,
                    "&&" => left != 0 && right != 0 ? 1 : 0,
                    "|" => left | right,
                    "^" => left ^ right,
                    "&" => left & right,
                    "==" => left == right ? 1 : 0,
                    "!=" => left != right ? 1 : 0,
                    "<" => left < right ? 1 : 0,
                    ">" => left > right ? 1 : 0,
                    "<=" => left <= right ? 1 : 0,
                    ">=" => left >= right ? 1 : 0,
                    "<<" => left << (int)right,
                    ">>" => left >> (int)right,
                    "+" => left + right,
                    "-" => left - right,
                    "*" => left * right,
                    "/" => right == 0 ? throw new GlslException($"{file}:{line}: the condition divides by zero.") : left / right,
                    _ => right == 0 ? throw new GlslException($"{file}:{line}: the condition divides by zero.") : left % right,
                };
            }

            return left;
        }

        /// <summary>The value of a number, of a name, which is nought, or of one in parentheses, with any operators written before it.</summary>
        private long Unary()
        {
            if (Take("!"))
                return Unary() == 0 ? 1 : 0;
            if (Take("-"))
                return -Unary();
            if (Take("+"))
                return Unary();
            if (Take("~"))
                return ~Unary();
            if (Take("("))
            {
                long inner = Conditional();
                if (!Take(")"))
                    throw new GlslException($"{file}:{line}: a parenthesis in the condition is not closed.");
                return inner;
            }

            GlslToken word = Peek ?? throw new GlslException($"{file}:{line}: the condition ends early.");
            _at++;
            return word.Kind switch
            {
                GlslTokenKind.Name => 0,
                GlslTokenKind.Number => ParseNumber(word),
                _ => throw new GlslException($"{file}:{line}: \"{word.Text}\" has no place in a condition."),
            };
        }

        /// <summary>The value of a number as written: hexadecimal, decimal, or a fraction, whose part below one is dropped.</summary>
        /// <param name="word">The number's word, its suffix with it.</param>
        private long ParseNumber(GlslToken word)
        {
            string digits = word.Text.TrimEnd('u', 'U', 'l', 'L');
            if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return long.Parse(digits[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long whole))
                return whole;
            return (long)double.Parse(digits.TrimEnd('f', 'F'), CultureInfo.InvariantCulture);
        }
    }
}
