using Engine.Shared;
using Engine.Values;

namespace Engine.Actors;

/// <summary>What becomes of a hit that an answer has a rule for.</summary>
public enum HitOutcome
{
    /// <summary>It is answered as the reactions say.</summary>
    AsReactions,

    /// <summary>It takes no notice of what it hit, and goes on.</summary>
    Passes,

    /// <summary>It is spent on what it hit, with no harm and nothing shown.</summary>
    Swallowed,

    /// <summary>It is turned back the way it came.</summary>
    Turned,

    /// <summary>It lands, and does no harm.</summary>
    Nothing,
}

/// <summary>
/// The answers an enemy's parts may give a hit in place of its reactions, each by its name: an armoured side, a shell,
/// a weak point that is shut. A pose gives one to a part ("shots" of the pose) and a state gives one to the whole
/// enemy (<c>Enemy.ShieldedAs</c>). Two are always there: <see cref="Nothing"/> and <see cref="Turns"/>.
/// </summary>
/// <remarks>
/// <code>
/// "answers": { "shell": [ { "kinds": ["bomb"], "outcome": "passes" },
///                         { "kinds": ["beam", "rocket"], "with": ["piercing"], "outcome": "passes" },
///                         { "kinds": ["beam", "rocket"], "outcome": "swallowed" } ],
///              "soft": [ ] }
/// </code>
/// The first rule a hit matches says what becomes of it; one that matches none is answered as the reactions say.
/// </remarks>
public sealed class HitAnswers
{
    /// <summary>The answer of a part that every hit lands on and none harms.</summary>
    public const string Nothing = "nothing";

    /// <summary>The answer of a part that turns back every hit.</summary>
    public const string Turns = "turns";

    private readonly record struct Rule(HitKind[] Any, HitKind[] All, HitOutcome Outcome, bool UnlessHarmed);

    private readonly Dictionary<string, Rule[]> _answers = new(StringComparer.Ordinal)
    {
        [Nothing] = [new Rule([], [], HitOutcome.Nothing, false)],
        [Turns] = [new Rule([], [], HitOutcome.Turned, false)],
    };

    private HitAnswers()
    {
    }

    /// <summary>The two answers that are always there, and no others.</summary>
    public static HitAnswers None { get; } = new();

    /// <summary>The answers <paramref name="data"/> writes, with the two that are always there.</summary>
    /// <exception cref="InvalidDataException">A rule's outcome is not one of the five.</exception>
    public static HitAnswers From(IReadOnlyDictionary<string, List<HitAnswerRuleData>>? data)
    {
        if (data is null || data.Count == 0)
            return None;
        var made = new HitAnswers();
        foreach ((string name, List<HitAnswerRuleData> rules) in data)
        {
            made._answers[name] = [.. rules.Select(rule => new Rule(
                [.. (rule.Kinds ?? []).Select(kind => new HitKind(kind))],
                [.. (rule.With ?? []).Select(kind => new HitKind(kind))],
                rule.Outcome switch
                {
                    "reactions" => HitOutcome.AsReactions,
                    "passes" => HitOutcome.Passes,
                    "swallowed" => HitOutcome.Swallowed,
                    "turned" => HitOutcome.Turned,
                    "nothing" => HitOutcome.Nothing,
                    string other => throw new InvalidDataException($"The answer \"{name}\" has a rule whose outcome is \"{other}\", which is not \"reactions\", \"passes\", \"swallowed\", \"turned\" or \"nothing\"."),
                },
                rule.UnlessHarmed ?? false))];
        }

        return made;
    }

    /// <summary>Whether there is an answer named <paramref name="name"/>.</summary>
    public bool Has(string name) => _answers.ContainsKey(name);

    /// <summary>
    /// What the answer named <paramref name="name"/> makes of <paramref name="hit"/>, and whether that holds only for a
    /// hit that would do no harm. A name there is no answer for makes nothing of any hit: it is its owner's own.
    /// </summary>
    public (HitOutcome Outcome, bool UnlessHarmed) To(string name, Hit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (name.Length == 0 || !_answers.TryGetValue(name, out Rule[]? rules))
            return (HitOutcome.AsReactions, false);
        foreach (Rule rule in rules)
        {
            if ((rule.Any.Length == 0 || hit.CarriesAny(rule.Any)) && rule.All.All(hit.Carries))
                return (rule.Outcome, rule.UnlessHarmed);
        }

        return (HitOutcome.AsReactions, false);
    }
}
