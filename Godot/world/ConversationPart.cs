using Engine.Content;
using Godot;

namespace Engine.World;

/// <summary>
/// One thing a character may say, held as data: the lines of it, in order, who is pictured as they are said, the
/// condition under which it is this they say, and the facts recorded once it has all been said. A conversation's file
/// holds several, each by a name, so that a mod adds one beside the others, and the first whose condition holds is
/// what is said:
/// <code>
/// {
///   "again": { "when": { "fact_recorded": "met_smith" }, "lines": ["smith_again"], "portrait": "portraits/smith.png" },
///   "first": { "lines": ["smith_hello", "smith_offer"], "portrait": "portraits/smith.png", "records": ["met_smith"] }
/// }
/// </code>
/// </summary>
[Tool]
[GlobalClass]
public partial class ConversationPart : Resource
{
    /// <summary>The condition under which it is said; null for always.</summary>
    [Export]
    public Condition? When { get; set; }

    /// <summary>
    /// Its lines, each the name of words in the game's languages, said one after another. The words may hold tags
    /// (<see cref="Ui.TaggedWords"/>): the typing's own, and <c>[portrait path]</c>, which pictures another from there.
    /// </summary>
    [Export]
    public string[] Lines { get; set; } = [];

    /// <summary>The picture of the one speaking as it begins, by its path in the assets tree; empty for none.</summary>
    [Export]
    public string Portrait { get; set; } = "";

    /// <summary>The facts recorded once its last line has been said.</summary>
    [Export]
    public string[] Records { get; set; } = [];

    /// <summary>What the conversation in <paramref name="file"/> has said in <paramref name="room"/> now: the first of its parts whose condition holds, or null where none does.</summary>
    /// <param name="content">The library, the mods played with laid over the game's own assets.</param>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    /// <param name="room">The room being played, which the conditions are asked of.</param>
    /// <exception cref="ContentException">A part has no lines.</exception>
    public static ConversationPart? ChosenOf(ContentLibrary content, string file, Room room)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(room);
        List<ConversationPart> parts = content.Read(file, static text => PlacedSettings.Named<ConversationPart>(Json.JsonValue.Parse(text), ""));
        if (parts.FirstOrDefault(part => part.Lines.Length == 0) is { } empty)
            throw new ContentException(file, $"has \"{empty.ResourceName}\", which says nothing: it has no lines.");
        return parts.FirstOrDefault(part => part.When is null || part.When.IsTrue(room));
    }
}
