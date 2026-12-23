using System.Globalization;
using System.Text;

namespace Engine.Json;

/// <summary>
/// A JSON value held whole, for what is free in form: the settings of a thing placed in a room, whose names are its
/// kind's, and the values a mod's code gives itself. Whatever has one form is a class the generated code reads instead.
/// </summary>
public abstract class JsonValue
{
    /// <summary>The line of its document it begins on; 0 for one made by the program.</summary>
    public int Line { get; init; }

    /// <summary>The document <paramref name="text"/>, whole.</summary>
    /// <param name="text">One JSON value of any kind, with nothing after it but space and comments.</param>
    /// <exception cref="JsonReadException">It is not JSON, or an object of it gives a key twice.</exception>
    public static JsonValue Parse(string text)
    {
        var reader = new JsonReader(text);
        JsonValue value = reader.ReadValue();
        reader.End();
        return value;
    }

    /// <summary>The same value whatever it was written as: the same text, number, truth or null, or the same of each member in order.</summary>
    /// <param name="other">The value compared with; one of another kind is never the same.</param>
    public abstract bool Same(JsonValue other);

    /// <summary>
    /// The value as JSON laid out to be read and edited by hand: each member of an object on a line of its own, indented
    /// by a space a level, and an array on one line unless it holds objects. The same text for the same value, always.
    /// </summary>
    public override string ToString()
    {
        var text = new StringBuilder();
        Write(text, 0);
        return text.ToString();
    }

    /// <summary>Writes the value as <see cref="ToString"/> lays it out, from wherever the line has got to.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">How many objects and arrays it lies in, which each line of its own is indented by.</param>
    internal abstract void Write(StringBuilder text, int level);

    /// <summary>Begins a new line, indented by a space a level.</summary>
    /// <param name="text">What the line is added to the end of.</param>
    /// <param name="level">How many objects and arrays what comes next on the line lies in.</param>
    internal static void WriteLine(StringBuilder text, int level) => text.Append('\n').Append(' ', level);

    /// <summary>Writes text in quotes with its escapes, as <see cref="JsonWriter"/> does.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="value">The words themselves, or a member's name.</param>
    internal static void WriteText(StringBuilder text, string value)
    {
        var writer = new JsonWriter(indented: false);
        writer.String(value);
        text.Append(writer);
    }
}

/// <summary>An object: its members by name, in the order they were given.</summary>
public sealed class JsonObject : JsonValue
{
    /// <summary>The members in the order they were given, no two of one name.</summary>
    private readonly List<KeyValuePair<string, JsonValue>> _members = [];

    /// <summary>The members, in order.</summary>
    public IReadOnlyList<KeyValuePair<string, JsonValue>> Members => _members;

    /// <summary>The member named <paramref name="name"/>; null where there is none.</summary>
    /// <param name="name">The member's name, to the letter; one given as null is there, and is a <see cref="JsonNull"/>.</param>
    public JsonValue? this[string name]
    {
        get
        {
            foreach ((string key, JsonValue value) in _members)
            {
                if (key == name)
                    return value;
            }

            return null;
        }
    }

    /// <summary>Adds a member, last.</summary>
    /// <param name="name">What the member is called, which none of the object's may be already.</param>
    /// <param name="value">What it is; the object holds it as it is, not a copy.</param>
    /// <returns>This object, so that several may be added one after another.</returns>
    /// <exception cref="ArgumentException">There is one of its name.</exception>
    public JsonObject Add(string name, JsonValue value)
    {
        if (this[name] is not null)
            throw new ArgumentException($"The object has a member \"{name}\" already.", nameof(name));
        _members.Add(new(name, value));
        return this;
    }

    /// <inheritdoc/>
    public override bool Same(JsonValue other) =>
        other is JsonObject same && same._members.Count == _members.Count
        && _members.Zip(same._members).All(pair => pair.First.Key == pair.Second.Key && pair.First.Value.Same(pair.Second.Value));

    /// <summary>Writes the object with each member on a line of its own, or as an empty pair of braces.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">How many objects and arrays it lies in: its members stand a level further in, its closing brace at this one.</param>
    internal override void Write(StringBuilder text, int level)
    {
        if (_members.Count == 0)
        {
            text.Append("{}");
            return;
        }

        text.Append('{');
        for (int at = 0; at < _members.Count; at++)
        {
            if (at > 0)
                text.Append(',');
            WriteLine(text, level + 1);
            WriteText(text, _members[at].Key);
            text.Append(": ");
            _members[at].Value.Write(text, level + 1);
        }

        WriteLine(text, level);
        text.Append('}');
    }
}

/// <summary>An array.</summary>
/// <param name="items">Its values, in order, of any kinds; held as they are, not copied.</param>
public sealed class JsonArray(IReadOnlyList<JsonValue> items) : JsonValue
{
    /// <summary>Its items, in order.</summary>
    public IReadOnlyList<JsonValue> Items { get; } = items ?? throw new ArgumentNullException(nameof(items));

    /// <inheritdoc/>
    public override bool Same(JsonValue other) =>
        other is JsonArray same && same.Items.Count == Items.Count && Items.Zip(same.Items).All(pair => pair.First.Same(pair.Second));

    /// <summary>Writes the array on one line; or, where it holds objects, with each item on a line of its own.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">How many objects and arrays it lies in: its items stand a level further in.</param>
    internal override void Write(StringBuilder text, int level)
    {
        bool lines = Items.Any(static item => item is JsonObject);
        text.Append('[');
        for (int at = 0; at < Items.Count; at++)
        {
            if (at > 0)
                text.Append(lines ? "," : ", ");
            if (lines)
                WriteLine(text, level + 1);
            Items[at].Write(text, level + 1);
        }

        if (lines)
            WriteLine(text, level);
        text.Append(']');
    }
}

/// <summary>Text.</summary>
/// <param name="value">The words themselves, without quotes or escapes.</param>
public sealed class JsonText(string value) : JsonValue
{
    /// <summary>The text.</summary>
    public string Value { get; } = value ?? throw new ArgumentNullException(nameof(value));

    /// <inheritdoc/>
    public override bool Same(JsonValue other) => other is JsonText same && same.Value == Value;

    /// <summary>Writes the text in quotes, with its escapes.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">Passed over: text begins no line.</param>
    internal override void Write(StringBuilder text, int level) => WriteText(text, Value);
}

/// <summary>A number, every digit of it as it was written.</summary>
public sealed class JsonNumber : JsonValue
{
    /// <summary>The number as JSON writes it, which it is written out as again.</summary>
    private readonly string _written;

    /// <summary>A number read from a document.</summary>
    /// <param name="written">Its text there, already found to be a number.</param>
    internal JsonNumber(string written) => _written = written;

    /// <summary>The number <paramref name="value"/>, written in as few digits as give it back exactly.</summary>
    /// <param name="value">A finite number: JSON has no way to write another.</param>
    public JsonNumber(double value) => _written = value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The number.</summary>
    public double Value => double.Parse(_written, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public override bool Same(JsonValue other) => other is JsonNumber same && same.Value.Equals(Value);

    /// <summary>Writes the number just as it was written.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">Passed over: a number begins no line.</param>
    internal override void Write(StringBuilder text, int level) => text.Append(_written);
}

/// <summary>True or false.</summary>
/// <param name="value">Which of the two it is.</param>
public sealed class JsonBoolean(bool value) : JsonValue
{
    /// <summary>Which it is.</summary>
    public bool Value { get; } = value;

    /// <inheritdoc/>
    public override bool Same(JsonValue other) => other is JsonBoolean same && same.Value == Value;

    /// <summary>Writes the word it is.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">Passed over: a word begins no line.</param>
    internal override void Write(StringBuilder text, int level) => text.Append(Value ? "true" : "false");
}

/// <summary>Null.</summary>
public sealed class JsonNull : JsonValue
{
    /// <inheritdoc/>
    public override bool Same(JsonValue other) => other is JsonNull;

    /// <summary>Writes the word null.</summary>
    /// <param name="text">What it is added to the end of.</param>
    /// <param name="level">Passed over: a word begins no line.</param>
    internal override void Write(StringBuilder text, int level) => text.Append("null");
}
