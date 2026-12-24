using Engine.Content;
using Engine.Mods;
using Engine.Json;
using Engine.Scripting;

namespace Engine.World;

/// <summary>
/// The answers the mods laid over the assets give the game's decisions (<see cref="Decision"/>), from the data file the
/// game names (<see cref="Core.GameDefinition.DecisionsFile"/>): each by the decision's name, an answer outright or one
/// that holds under a condition (<see cref="Condition"/>), the other answer standing where it does not:
/// <code>
/// { "spark_costs_nothing": true,
///   "respin": { "when": { "player_collected": "sky_jump" }, "answer": true },
///   "backflip": { "code": "code/backflip.luau" } }
/// </code>
/// A mod's code answers by its function of the decision's name, given the room and the answer it lies over: that of the mod
/// beneath, or the game's own (#4979). The game's own assets answer none: what the game answers itself its definition says. They are worked out once as the mods are laid, so
/// that a decision no mod answers costs one look.
/// </summary>
public sealed class DecisionAnswers
{
    /// <summary>Each decision answered, with its answer as things stand in a room.</summary>
    private readonly Dictionary<string, Func<Room, bool>> _answers = new(StringComparer.Ordinal);

    /// <summary>No answers yet, to be added as the mods' files are read (<see cref="Read"/>).</summary>
    private DecisionAnswers()
    {
    }

    /// <summary>The answers of the file at <paramref name="path"/> to <paramref name="asked"/>, the decisions the game has; none where no mod gives the file.</summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="path">The file's path within the assets tree; empty for a game with no such file.</param>
    /// <param name="asked">Every decision the game has: one not among them may not be answered.</param>
    /// <exception cref="ContentException">The file answers what is not asked, or gives what is no answer.</exception>
    /// <exception cref="ModCodeException">The code that answers one cannot be run, or has no function of its name.</exception>
    /// <param name="content">The assets, with the mods laid over them.</param>
    /// <param name="path">The data file mods answer in.</param>
    /// <param name="asked">The decisions the game has.</param>
    /// <param name="own">The game's own answers, which a mod's answer lies over; one it does not answer is answered the plain way.</param>
    public static DecisionAnswers Read(ContentLibrary content, string path, IEnumerable<Decision> asked, IReadOnlyDictionary<Decision, bool>? own = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(asked);
        var answers = new DecisionAnswers();
        asked = [.. asked];
        HashSet<string> ownYes = [.. asked.Where(decision => own is not null && own.TryGetValue(decision, out bool answer) ? answer : decision.Plainly).Select(decision => decision.Name)];
        foreach (string yes in ownYes)
            answers._answers[yes] = static _ => true;
        if (path.Length == 0 || !content.Has(path))
            return answers;
        HashSet<string> names = [.. asked.Select(decision => decision.Name)];
        content.ReadLayers(path, (given, _) =>
        {
            foreach ((string name, JsonValue answer) in given.Members)
            {
                if (!names.Contains(name))
                    throw new JsonReadException(name, answer.Line, "is no decision of the game's");
                // Null leaves a decision as the game has it, where a mod beneath answers it.
                if (answer is JsonNull && ownYes.Contains(name))
                    answers._answers[name] = static _ => true;
                else if (answer is JsonNull)
                    answers._answers.Remove(name);
                else
                    answers._answers[name] = Answer(content, name, answer, answers._answers.GetValueOrDefault(name, static _ => false));
            }
        });
        return answers;
    }

    /// <summary>The answer one mod's file gives a decision: outright, under a condition, or by the mod's code.</summary>
    /// <param name="content">The library the code is read from.</param>
    /// <param name="name">The decision's name, which the code's function has too.</param>
    /// <param name="given">What the file gives for it.</param>
    /// <param name="beneath">The answer it lies over, a lower mod's or the game's own, which code is given.</param>
    /// <returns>Answers the decision as things stand in the room it is given.</returns>
    /// <exception cref="JsonReadException">What the file gives is no answer.</exception>
    private static Func<Room, bool> Answer(ContentLibrary content, string name, JsonValue given, Func<Room, bool> beneath)
    {
        switch (given)
        {
            case JsonBoolean { Value: bool outright }:
                return _ => outright;
            case JsonObject { Members.Count: 2 } held when held["when"] is { } when && held["answer"] is JsonBoolean { Value: bool answer }:
                Condition condition = PlacedSettings.ConditionOf(when, $"{name}.when");
                return room => condition.IsTrue(room) ? answer : !answer;
            case JsonObject { Members.Count: 1 } held when held["code"] is JsonText { Value: string file }:
                ModFunctionOf asks = ModFunctionOf.Named(content, file, name);
                return room => asks.Answer(asks.Things.HandleOf(room), ModValue.Of(beneath(room)));
            default:
                throw new JsonReadException(name, given.Line, "is neither true nor false, nor an \"answer\" with a \"when\", nor \"code\"");
        }
    }

    /// <summary>The answer to <paramref name="decision"/> as things stand in <paramref name="room"/>.</summary>
    /// <param name="decision">The decision; one no mod answers is answered no.</param>
    /// <param name="room">The room in play.</param>
    public bool To(Decision decision, Room room)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return To(decision.Name, room);
    }

    /// <summary>The answer to the decision named <paramref name="name"/>, which data names, as things stand in <paramref name="room"/>.</summary>
    /// <param name="name">The decision's name; one no mod answers is answered no.</param>
    /// <param name="room">The room in play.</param>
    internal bool To(string name, Room room) => _answers.TryGetValue(name, out Func<Room, bool>? answer) && answer(room);
}
