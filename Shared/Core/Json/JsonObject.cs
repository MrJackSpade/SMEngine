using System.Globalization;
using System.Text;

namespace Engine.Json;

/// <summary>An object: its members by name, in the order they were given.</summary>
public sealed class JsonObject : JsonValue
{
    /// <summary>The members in the order they were given, no two of one name.</summary>
    private readonly List<KeyValuePair<string, JsonValue>> _members = [];

    /// <summary>The members by name, kept once there are more than a few: a list of names is looked through for each asked, and for each added.</summary>
    private Dictionary<string, JsonValue>? _byName;

    /// <summary>How many members an object has before they are kept by name as well.</summary>
    private const int Few = 8;

    /// <summary>The members, in order.</summary>
    public IReadOnlyList<KeyValuePair<string, JsonValue>> Members => _members;

    /// <summary>The member named <paramref name="name"/>; null where there is none.</summary>
    /// <param name="name">The member's name, to the letter; one given as null is there, and is a <see cref="JsonNull"/>.</param>
    public JsonValue? this[string name]
    {
        get
        {
            if (_byName is not null)
                return _byName.GetValueOrDefault(name);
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
        if (_byName is not null)
            _byName.Add(name, value);
        else if (_members.Count > Few)
            _byName = new(_members, StringComparer.Ordinal);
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
