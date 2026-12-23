using Godot;
using Engine.Json;

namespace Engine.World;

/// <summary>
/// The settings a room's file gives the room or a thing in it, read from the file as they stand, with nothing made of it:
/// what <see cref="PlacedSettings"/> gives a thing that is made. One the file does not give is as the reader says.
/// </summary>
/// <param name="values">The settings, by their names.</param>
/// <param name="at">Where they are written in their file; empty for the room's own.</param>
public sealed class PlacedValues(JsonObject values, string at)
{
    /// <summary>The text <paramref name="name"/>; empty where it is not given.</summary>
    /// <param name="name">The setting's name as the file writes it; it is an error where it is given and is not text.</param>
    public string Text(string name) => values[name] is { } value ? PlacedSettings.Text(value, At(name)) : "";

    /// <summary>The number <paramref name="name"/>; 0 where it is not given.</summary>
    /// <param name="name">The setting's name as the file writes it; it is an error where it is given and is no number.</param>
    public double Number(string name) => values[name] is { } value ? PlacedSettings.Number(value, At(name)) : 0;

    /// <summary>Whether <paramref name="name"/> is true; <paramref name="missing"/> where it is not given.</summary>
    /// <param name="name">The setting's name as the file writes it; it is an error where it is given and is neither true nor false.</param>
    /// <param name="missing">What a thing of the kind has where its file says nothing.</param>
    public bool Flag(string name, bool missing) => values[name] is { } value ? PlacedSettings.Flag(value, At(name)) : missing;

    /// <summary>The whole numbers across and down <paramref name="name"/> is; <paramref name="missing"/> where it is not given.</summary>
    /// <param name="name">The setting's name as the file writes it; it is an error where it is given and is not two whole numbers.</param>
    /// <param name="missing">What a thing of the kind has where its file says nothing.</param>
    public Vector2I Cell(string name, Vector2I missing) => values[name] is { } value ? PlacedSettings.Cell(value, At(name)) : missing;

    /// <summary>The list of whole numbers across and down <paramref name="name"/> is; empty where it is not given.</summary>
    /// <param name="name">The setting's name as the file writes it; it is an error where any of the list is not two whole numbers.</param>
    public IReadOnlyList<Vector2I> Cells(string name) =>
        values[name] is { } value ? [.. PlacedSettings.Items(value, At(name)).Select((item, index) => PlacedSettings.Cell(item, $"{At(name)}[{index}]"))] : [];

    /// <summary>The choice <paramref name="name"/> is, written as its word; the first where it is not given.</summary>
    /// <typeparam name="T">The choices there are, whose names in lower-case words joined by underscores are the words.</typeparam>
    /// <param name="name">The setting's name as the file writes it.</param>
    /// <exception cref="JsonReadException">It is given and is none of the choices' words.</exception>
    public T Choice<T>(string name)
        where T : struct, Enum
    {
        if (values[name] is not { } value)
            return default;
        string word = PlacedSettings.Text(value, At(name));
        foreach (T choice in Enum.GetValues<T>())
        {
            if (PlacedKind.SnakeCase(choice.ToString()) == word)
                return choice;
        }

        throw new JsonReadException(At(name), value.Line, $"is \"{word}\", which is none of {string.Join(", ", Enum.GetNames<T>().Select(choice => $"\"{PlacedKind.SnakeCase(choice)}\""))}");
    }

    /// <summary>Where the thing stands in the room, in its pixels: its top left corner where the file says nothing of it.</summary>
    public Vector2 Place
    {
        get
        {
            if (values[RoomBuilder.At] is not { } value)
                return Vector2.Zero;
            double[] place = PlacedSettings.Numbers(value, 2, At(RoomBuilder.At));
            return new Vector2((float)place[0], (float)place[1]);
        }
    }

    /// <summary>The failure of the thing, or the room, as a whole: that it <paramref name="what"/>.</summary>
    /// <param name="what">What is wrong, read on after the thing's place in the file, as "leads to a room but names no exit there".</param>
    /// <returns>The exception to throw.</returns>
    public JsonReadException Wrong(string what) => new(at, values.Line, what);

    /// <summary>Where in the file the setting <paramref name="name"/> is written, for an error to name.</summary>
    /// <param name="name">The setting's name; one of the room's own has no place before it.</param>
    private string At(string name) => at.Length == 0 ? name : $"{at}.{name}";
}
