using System.Text;

namespace Engine.Json;

/// <summary>
/// One JSON document made of several laid one over another, as mods are laid over the game's own data (#4860): each
/// key is the first layer's that has it. A key a layer leaves out is looked for in the next layer, and so on to the
/// last; a key a layer gives as <c>null</c> is that layer's answer, null, and no later layer is asked. Where the layer
/// that has a key gives an object, and later layers give objects for it too, they are laid over each other in the same
/// way, key by key, so that a layer changes only the values it names however deep they lie. An array, or any value
/// that is not an object, is taken whole from the first layer that has it.
/// </summary>
/// <remarks>
/// Each value not laid over another is written as it was read, its text unchanged, so that a number keeps every digit
/// its file gives it. Keys stand in the order the last layer puts them in, and those a layer over it adds come
/// after: a layer changes what is beneath it without moving it, where the order of a file's keys means something, as the
/// things of a room take their turns in it.
/// </remarks>
public static class JsonLayers
{
    /// <summary>
    /// The document <paramref name="layers"/> make, the first over the rest, each the text of a JSON document. One layer
    /// is that layer's text, unread.
    /// </summary>
    /// <param name="layers">The documents' texts, the one that wins first and the one beneath them all last.</param>
    /// <exception cref="ArgumentException">No layer is given.</exception>
    /// <exception cref="JsonReadException">A layer is not JSON; the exception names the layer by its place among them.</exception>
    public static string Merge(IReadOnlyList<string> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0)
            throw new ArgumentException("A document is laid from one layer at least.", nameof(layers));
        if (layers.Count == 1)
            return layers[0];
        Node merged = Lay([.. layers.Select((text, at) => Parse(text, at))]);
        var written = new StringBuilder();
        Write(merged, written);
        return written.ToString();
    }

    /// <summary>
    /// The document a file makes of the one it is made from: <paramref name="own"/> without its key
    /// <paramref name="naming"/>, which names that one, laid over <paramref name="beneath"/>, and without the keys that
    /// are then null at its top, which a file gives as null to be without what it is made from has. Each is read once,
    /// and the document written once, each value not laid over another as it was read.
    /// </summary>
    /// <param name="own">The text of the file that is made from another, an object.</param>
    /// <param name="beneath">The text of the one it is made from.</param>
    /// <param name="naming">The key the file names that one by, as "made_from", which the document is without.</param>
    /// <exception cref="JsonReadException">One is not JSON, or <paramref name="own"/> is not an object; the exception names it by its place, 0 for <paramref name="own"/>.</exception>
    public static string MadeFrom(string own, string beneath, string naming)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(beneath);
        if (Parse(own, 0) is not ObjectNode given)
            throw new JsonReadException("", 1, "is not an object") { Layer = 0 };
        var kept = new ObjectNode([.. given.Members.Where(member => member.Key != naming)]);
        Node laid = Lay([kept, Parse(beneath, 1)]);
        if (laid is ObjectNode whole)
            laid = new ObjectNode([.. whole.Members.Where(member => member.Value is not TextNode { Text: "null" })]);
        var written = new StringBuilder();
        Write(laid, written);
        return written.ToString();
    }

    /// <summary>
    /// The layer that makes <paramref name="wanted"/> of <paramref name="beneath"/> laid under it, each the text of an object:
    /// the keys it has otherwise, object by object, those beneath has and it has not given as null.
    /// </summary>
    /// <param name="wanted">What the two are to make together.</param>
    /// <param name="beneath">What the layer is to be laid over.</param>
    /// <returns>The layer's text, laid out to be read, ending in a line feed.</returns>
    /// <exception cref="InvalidDataException">No layer makes it: its keys that are beneath stand in another order there.</exception>
    public static string Difference(string wanted, string beneath)
    {
        JsonValue whole = JsonValue.Parse(wanted);
        JsonObject layer = Difference((JsonObject)whole, (JsonObject)JsonValue.Parse(beneath), "");
        return layer + "\n";
    }

    /// <summary>The layer that makes one object of another beneath it, and so of each object within them; empty where they are the same.</summary>
    /// <param name="wanted">What the object is to be.</param>
    /// <param name="beneath">What it is without the layer.</param>
    /// <param name="at">The keys that lead to it, each ending in a dot, which an error names; empty at the top.</param>
    /// <exception cref="InvalidDataException">The keys they share stand in another order in each.</exception>
    private static JsonObject Difference(JsonObject wanted, JsonObject beneath, string at)
    {
        string[] kept = [.. wanted.Members.Select(member => member.Key).Where(key => beneath[key] is not null)];
        string[] stood = [.. beneath.Members.Select(member => member.Key).Where(key => wanted[key] is not null)];
        for (int index = 0; index < kept.Length; index++)
        {
            if (kept[index] != stood[index])
                throw new InvalidDataException($"\"{at}{kept[index]}\" stands where \"{stood[index]}\" does in the file beneath, and a layer over a file cannot put what it holds in another order.");
        }

        var layer = new JsonObject();
        foreach ((string key, JsonValue value) in beneath.Members)
        {
            if (wanted[key] is not { } now)
                layer.Add(key, new JsonNull());
            else if (now is JsonObject changed && value is JsonObject under)
            {
                JsonObject inside = Difference(changed, under, $"{at}{key}.");
                if (inside.Members.Count > 0)
                    layer.Add(key, inside);
            }
            else if (!now.Same(value))
                layer.Add(key, now);
        }

        foreach ((string key, JsonValue value) in wanted.Members)
        {
            if (beneath[key] is null)
                layer.Add(key, value);
        }

        return layer;
    }

    /// <summary>A value of a document: an object's keys and values in order, or any other value's text as it was written.</summary>
    private abstract record Node;

    /// <summary>An object, which is laid over the objects of the layers beneath it key by key.</summary>
    /// <param name="Members">Its keys and their values, in the order the document gives them.</param>
    private sealed record ObjectNode(List<KeyValuePair<string, Node>> Members) : Node;

    /// <summary>A value that is not an object, null among them: taken whole from the first layer that gives it.</summary>
    /// <param name="Text">It as its document writes it, letter for letter, an array's comments and spaces too.</param>
    private sealed record TextNode(string Text) : Node;

    /// <summary>The value the nodes make, the first over the rest, each a layer's value at the same place.</summary>
    /// <param name="layers">The values of the layers that give one there, the one that wins first; at least one.</param>
    private static Node Lay(IReadOnlyList<Node> layers)
    {
        if (layers[0] is not ObjectNode first)
            return layers[0];
        var objects = new List<ObjectNode> { first };
        foreach (Node below in layers.Skip(1))
        {
            // An object is laid over the objects beneath it until a value that is not one: that value is hidden whole.
            if (below is not ObjectNode next)
                break;
            objects.Add(next);
        }

        var members = new List<KeyValuePair<string, Node>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ObjectNode layer in Enumerable.Reverse(objects))
        {
            foreach ((string key, _) in layer.Members)
            {
                if (!seen.Add(key))
                    continue;
                List<Node> values = [.. objects.Select(each => Find(each, key)).OfType<Node>()];
                members.Add(new(key, Lay(values)));
            }
        }

        return new ObjectNode(members);
    }

    /// <summary>The value <paramref name="layer"/> gives <paramref name="key"/>, or null where it leaves the key out.</summary>
    /// <param name="layer">One layer's object at the place reached.</param>
    /// <param name="key">The key looked for, to the letter; one given as null is found, as a value of its own.</param>
    private static Node? Find(ObjectNode layer, string key)
    {
        foreach ((string name, Node value) in layer.Members)
        {
            if (name == key)
                return value;
        }

        return null;
    }

    /// <summary>Writes a value as JSON with no space of its own: an object's members in order, any other as it was read.</summary>
    /// <param name="node">The value, with all it holds.</param>
    /// <param name="written">What it is added to the end of.</param>
    private static void Write(Node node, StringBuilder written)
    {
        if (node is TextNode text)
        {
            written.Append(text.Text);
            return;
        }

        var members = ((ObjectNode)node).Members;
        written.Append('{');
        for (int at = 0; at < members.Count; at++)
        {
            if (at > 0)
                written.Append(',');
            WriteString(members[at].Key, written);
            written.Append(':');
            Write(members[at].Value, written);
        }

        written.Append('}');
    }

    /// <summary>Writes a key in quotes, its quotes, backslashes and control characters escaped.</summary>
    /// <param name="value">The key as it was read, its own escapes undone.</param>
    /// <param name="written">What it is added to the end of.</param>
    private static void WriteString(string value, StringBuilder written)
    {
        written.Append('"');
        foreach (char each in value)
        {
            switch (each)
            {
                case '"':
                    written.Append("\\\"");
                    break;
                case '\\':
                    written.Append("\\\\");
                    break;
                default:
                    if (each < ' ')
                        written.Append($"\\u{(int)each:x4}");
                    else
                        written.Append(each);
                    break;
            }
        }

        written.Append('"');
    }

    /// <summary>The document <paramref name="text"/>, the layer at <paramref name="layer"/>: its objects read, every other value kept as its text.</summary>
    /// <param name="text">The whole document, comments and all.</param>
    /// <param name="layer">Its place among the layers, the first being 0, which an error of it carries.</param>
    /// <exception cref="JsonReadException">It is not one JSON value.</exception>
    private static Node Parse(string text, int layer)
    {
        var parser = new Parser(text, layer);
        Node node = parser.Value();
        parser.SkipSpace();
        if (!parser.AtEnd)
            throw parser.Fail("has more after its value");
        return node;
    }

    /// <summary>Reads a document's values from its text, a character at a time.</summary>
    /// <param name="text">The whole of one layer's file.</param>
    /// <param name="layer">Its place among the layers, which each failure carries.</param>
    private sealed class Parser(string text, int layer)
    {
        /// <summary>The place reached: the next character to be looked at.</summary>
        private int _at;

        /// <summary>Whether the whole text has been read.</summary>
        public bool AtEnd => _at >= text.Length;

        /// <summary>The failure of the document at the line reached, to be thrown.</summary>
        /// <param name="what">What is wrong, read on after "The JSON", as "ends inside a string".</param>
        public JsonReadException Fail(string what)
        {
            int line = 1 + text.AsSpan(0, Math.Min(_at, text.Length)).Count('\n');
            return new JsonReadException("", line, what) { Layer = layer };
        }

        /// <summary>Passes over space and comments, to the next character that is neither or the end.</summary>
        public void SkipSpace()
        {
            while (_at < text.Length && (char.IsWhiteSpace(text[_at]) || text[_at] == '/'))
            {
                if (text[_at] == '/')
                    SkipComment();
                else
                    _at++;
            }
        }

        /// <summary>Skips the comment at the place reached, to the end of its line or to its close, as <see cref="JsonReader"/> does.</summary>
        private void SkipComment()
        {
            string end = text.AsSpan(_at).StartsWith("//") ? "\n"
                : text.AsSpan(_at).StartsWith("/*") ? "*/"
                : throw Fail("has a '/' that begins no comment");
            int close = text.IndexOf(end, _at + 2, StringComparison.Ordinal);
            if (close < 0 && end == "*/")
                throw Fail("ends inside a comment");
            _at = close < 0 ? text.Length : close + end.Length;
        }

        /// <summary>
        /// Reads the next value: an object's members one by one, any other whole as its text. What is in an array, or a word
        /// that is none of JSON's, is not looked into: whoever reads the document made finds it.
        /// </summary>
        /// <exception cref="JsonReadException">There is no value, or an object, an array or a string of it is not closed.</exception>
        public Node Value()
        {
            SkipSpace();
            if (AtEnd)
                throw Fail("ends where a value is wanted");
            char first = text[_at];
            if (first == '{')
                return Object();
            int start = _at;
            if (first == '[')
                SkipNested();
            else if (first == '"')
                SkipString();
            else
            {
                while (_at < text.Length && text[_at] is not (',' or '}' or ']' or '/') && !char.IsWhiteSpace(text[_at]))
                    _at++;
                if (_at == start)
                    throw Fail($"has \"{first}\" where a value is wanted");
            }

            return new TextNode(text[start.._at]);
        }

        /// <summary>Reads the object whose opening brace is at the place reached, to past its closing one.</summary>
        /// <exception cref="JsonReadException">It is not closed, gives a key twice, or lacks a key, a colon or a comma.</exception>
        private ObjectNode Object()
        {
            _at++;
            var members = new List<KeyValuePair<string, Node>>();
            while (true)
            {
                SkipSpace();
                // An object with nothing in it, or a comma after its last value, which the reader allows.
                if (Peek() == '}')
                {
                    _at++;
                    return new ObjectNode(members);
                }

                if (Peek() != '"')
                    throw Fail("has no key where one is wanted");
                string key = ReadString();
                SkipSpace();
                if (Peek() != ':')
                    throw Fail($"has no ':' after the key \"{key}\"");
                _at++;
                if (members.Any(member => member.Key == key))
                    throw Fail($"gives the key \"{key}\" twice");
                members.Add(new(key, Value()));
                SkipSpace();
                char next = Peek();
                _at++;
                if (next == '}')
                    return new ObjectNode(members);
                if (next != ',')
                    throw Fail("has no ',' or '}' after a value");
            }
        }

        /// <summary>The character at the place reached, within an object, where the text's end is a failure.</summary>
        private char Peek() => AtEnd ? throw Fail("ends inside an object") : text[_at];

        /// <summary>Reads the string at the place reached, its escapes undone.</summary>
        private string ReadString()
        {
            int start = _at;
            SkipString();
            var reader = new JsonReader(text[start.._at]);
            string value = reader.ReadString();
            reader.End();
            return value;
        }

        /// <summary>Passes over the string whose opening quote is at the place reached, to past its closing one.</summary>
        private void SkipString()
        {
            _at++;
            while (true)
            {
                if (AtEnd)
                    throw Fail("ends inside a string");
                char each = text[_at++];
                if (each == '\\')
                    _at++;
                else if (each == '"')
                    return;
            }
        }

        /// <summary>Skips an array, and whatever it holds, whole.</summary>
        private void SkipNested()
        {
            int depth = 0;
            while (true)
            {
                if (AtEnd)
                    throw Fail("ends inside an array");
                char each = text[_at];
                if (each == '"')
                {
                    SkipString();
                    continue;
                }

                if (each == '/')
                {
                    SkipComment();
                    continue;
                }

                _at++;
                if (each is '[' or '{')
                    depth++;
                else if (each is ']' or '}' && --depth == 0)
                    return;
            }
        }
    }
}
