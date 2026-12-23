using Engine.Json;

namespace Engine.Shared;

/// <summary>
/// How much of a hit's damage a reaction lets through: a share of it, <see cref="Times"/> over <see cref="Over"/>.
/// </summary>
/// <remarks>
/// It is written as a word for the shares that have one, "none", "half", "full" and "double", and otherwise as the
/// whole number of times the damage is taken.
/// </remarks>
/// <param name="Times">How many of the parts get through: zero for none of the damage.</param>
/// <param name="Over">How many equal parts the damage is divided into; 1 for a whole number of times.</param>
[JsonConverter(typeof(ReactionDamage))]
public readonly record struct ReactionDamage(int Times, int Over) : IJsonConverter<ReactionDamage>
{
    /// <summary>All of the damage.</summary>
    public static ReactionDamage Full { get; } = new(1, 1);

    /// <summary>Writes the share as its word, or as its whole number of times.</summary>
    /// <param name="writer">Where the word or the number goes, at the place of one value.</param>
    /// <param name="value">The share: half, or a whole number of times, as no other has a written form.</param>
    /// <exception cref="InvalidOperationException">It is another share.</exception>
    public static void Write(JsonWriter writer, ReactionDamage value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        switch (value)
        {
            case (0, 1):
                writer.String("none");
                break;
            case (1, 2):
                writer.String("half");
                break;
            case (1, 1):
                writer.String("full");
                break;
            case (2, 1):
                writer.String("double");
                break;
            case (>= 0, 1):
                writer.Number(value.Times);
                break;
            default:
                throw new InvalidOperationException($"A reaction's damage of {value.Times} over {value.Over} has no written form.");
        }
    }

    /// <summary>Reads a share written as a word or as a whole number of times.</summary>
    /// <param name="reader">The document, at the word or the number; any other word is a failure of it.</param>
    public static ReactionDamage Read(JsonReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (!reader.AtString())
            return new((int)reader.ReadInteger(0, int.MaxValue), 1);
        return reader.ReadString() switch
        {
            "none" => new(0, 1),
            "half" => new(1, 2),
            "full" => new(1, 1),
            "double" => new(2, 1),
            string other => throw reader.Fail($"is \"{other}\", which is not \"none\", \"half\", \"full\", \"double\" or a whole number"),
        };
    }
}
