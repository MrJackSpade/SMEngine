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
///   "first": { "lines": ["smith_hello", "smith_offer"], "portrait": "portraits/smith.png", "records": ["met_smith"],
///              "answers": ["buy", "leave"] },
///   "buy":   { "answer": "smith_yes", "lines": ["smith_wares"], "tells": "shop" },
///   "leave": { "answer": "smith_no", "lines": ["smith_bye"], "does": "effects/parting_gift.json" }
/// }
/// </code>
/// A part may end in answers for the player to choose among (<see cref="Answers"/>): each is another part of the
/// file, offered by its own words (<see cref="Answer"/>) while its condition holds, and said when it is chosen. A part
/// that is an answer is never what a conversation opens with. A part may instead go straight on to another
/// (<see cref="Then"/>). And as its last line is gone on from, a part does what it says: its facts are recorded, an
/// item's effect is done (<see cref="Does"/>), and a word is told to the game (<see cref="Tells"/>), in that order,
/// before any answers are offered.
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

    /// <summary>
    /// Who says each line, one for each of <see cref="Lines"/> in their order, by their name among the speakers of the
    /// game's style for conversations (<see cref="Engine.Values.ConversationStyleData"/>), and after it, where they are not
    /// pictured as they are at rest, the name of the picture: <c>["smith", "keeper", "smith angry"]</c>. Each is seated
    /// as they first speak, and the one speaking stands out from the others. None for lines with one portrait and no names.
    /// </summary>
    [Export]
    public string[] SaidBy { get; set; } = [];

    /// <summary>The picture of the one speaking as it begins, by its path in the assets tree; empty for none.</summary>
    [Export]
    public string Portrait { get; set; } = "";

    /// <summary>The facts recorded once its last line has been said.</summary>
    [Export]
    public string[] Records { get; set; } = [];

    /// <summary>
    /// The words by which it is offered as an answer, by their name in the game's languages; empty for a part that is
    /// no answer. One that is an answer is said only when it is chosen.
    /// </summary>
    [Export]
    public string Answer { get; set; } = "";

    /// <summary>
    /// The answers offered once its last line has been gone on from, each the name of a part of the same file that is
    /// an answer (<see cref="Answer"/>), in the order they are listed; one whose condition does not hold is not
    /// offered. None for a part that asks nothing.
    /// </summary>
    [Export]
    public string[] Answers { get; set; } = [];

    /// <summary>The part of the same file said next, where no answer is offered, by its name; empty for none.</summary>
    [Export]
    public string Then { get; set; } = "";

    /// <summary>
    /// What it does to what the player carries as its last line is gone on from, by the data file of an item's effect
    /// (<see cref="Engine.Values.ItemEffectData"/>): amounts raised and added to, equipment given, facts recorded.
    /// Empty for nothing.
    /// </summary>
    [Export]
    public string Does { get; set; } = "";

    /// <summary>
    /// A word told to the game as its last line is gone on from (<see cref="Core.GameDefinition.ConversationTold"/>),
    /// for what is the game's own to do: its shop's screen, say. Empty for none.
    /// </summary>
    [Export]
    public string Tells { get; set; } = "";

    /// <summary>Whether it is an answer, said only when chosen.</summary>
    public bool IsAnswer => Answer.Length > 0;

    /// <summary>Every part of the conversation in <paramref name="file"/>, in the file's order.</summary>
    /// <param name="content">The library, the mods played with laid over the game's own assets.</param>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    /// <exception cref="ContentException">A part has no lines, or names a part the file has none of, or offers as an answer a part that is none.</exception>
    public static List<ConversationPart> AllOf(ContentLibrary content, string file)
    {
        ArgumentNullException.ThrowIfNull(content);
        List<ConversationPart> parts = content.Read(file, static text => PlacedSettings.Named<ConversationPart>(Json.JsonValue.Parse(text), ""));
        if (parts.FirstOrDefault(part => part.Lines.Length == 0) is { } empty)
            throw new ContentException(file, $"has \"{empty.ResourceName}\", which says nothing: it has no lines.");
        if (parts.Find(part => part.SaidBy.Length > 0 && part.SaidBy.Length != part.Lines.Length) is { } uneven)
            throw new ContentException(file, $"has \"{uneven.ResourceName}\", whose {uneven.Lines.Length} lines are said by {uneven.SaidBy.Length}: each line has one who says it (said_by).");
        foreach (ConversationPart part in parts)
        {
            foreach (string named in part.Then.Length > 0 ? [.. part.Answers, part.Then] : part.Answers)
            {
                if (!parts.Exists(other => other.ResourceName == named))
                    throw new ContentException(file, $"has \"{part.ResourceName}\", which names the part \"{named}\": the file has none of that name.");
            }

            if (part.Answers.FirstOrDefault(named => !parts.Find(other => other.ResourceName == named)!.IsAnswer) is { } plain)
                throw new ContentException(file, $"has \"{part.ResourceName}\", which offers \"{plain}\" as an answer: that part has no words to be offered by (answer).");
        }

        return parts;
    }

    /// <summary>What the conversation in <paramref name="file"/> has said in <paramref name="room"/> now: the first of its parts that is no answer and whose condition holds, or null where none does.</summary>
    /// <param name="content">The library, the mods played with laid over the game's own assets.</param>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    /// <param name="room">The room being played, which the conditions are asked of.</param>
    /// <exception cref="ContentException">A part has no lines, or names a part the file has none of.</exception>
    public static ConversationPart? ChosenOf(ContentLibrary content, string file, Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return AllOf(content, file).FirstOrDefault(part => !part.IsAnswer && (part.When is null || part.When.IsTrue(room)));
    }
}
