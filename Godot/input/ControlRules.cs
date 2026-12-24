using Engine.Content;
using Engine.Json;
using Engine.Mods;

namespace Engine.Input;

/// <summary>
/// The rules of the controls the mods that are on give (#5700): each says which presses, in which state, ask for a thing, under
/// whichever scheme is in use, and adds the intent of it. They are read from one data file, laid mod over mod as the answers
/// to the game's decisions are (<see cref="World.DecisionAnswers"/>):
/// <code>
/// { "quick_morph": { "code": "controls/rules/quick_morph.luau" }, "backflip": null }
/// </code>
/// Each is by its name, with the file of its code (<see cref="ControlRuleCode"/>); null takes away one that a mod beneath gives.
/// </summary>
public sealed class ControlRules
{
    /// <summary>The data file mods give their rules of the controls in.</summary>
    [ModFile(null)]
    public const string File = ControlScheme.Folder + "/rules.json";

    /// <summary>No rules, as with no mod that gives one.</summary>
    public static ControlRules None { get; } = new([]);

    /// <summary>The rules' code, in the order they are laid.</summary>
    private readonly IReadOnlyList<ControlRuleCode> _rules;

    /// <summary>The rules whose code is given.</summary>
    /// <param name="rules">The rules' code, in the order they are laid.</param>
    private ControlRules(IReadOnlyList<ControlRuleCode> rules) => _rules = rules;

    /// <summary>The rules the mods laid over <paramref name="content"/> give.</summary>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="codeOf">A rule's code, as the game has it run, given its file.</param>
    /// <exception cref="ContentException">The file gives what is no rule.</exception>
    /// <exception cref="ModCodeException">A rule's code cannot be run.</exception>
    public static ControlRules Read(ContentLibrary content, Func<string, ControlRuleCode> codeOf)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(codeOf);
        if (!content.Has(File))
            return None;
        var files = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        content.ReadLayers(File, (given, _) =>
        {
            foreach ((string name, JsonValue rule) in given.Members)
            {
                switch (rule)
                {
                    case JsonNull:
                        files.Remove(name);
                        break;
                    case JsonObject { Members.Count: 1 } held when held["code"] is JsonText { Value: string file } && file.StartsWith(ControlScheme.Folder + "/", StringComparison.Ordinal):
                        files[name] = file;
                        break;
                    default:
                        throw new JsonReadException(name, rule.Line, $"is neither null nor a \"code\" in {ControlScheme.Folder}/");
                }
            }
        });
        return files.Count == 0 ? None : new ControlRules([.. files.Values.Select(codeOf)]);
    }

    /// <summary><paramref name="commands"/> with what each rule adds to it, by what was asked and not by what another rule adds.</summary>
    /// <param name="commands">The commands as the scheme has settled them.</param>
    /// <param name="asked">What the player asks for: the schemes' own answer, before anything of it was settled.</param>
    /// <param name="situation">The player as their update begins.</param>
    /// <param name="scheme">The scheme in use.</param>
    /// <param name="mapping">The player's buttons.</param>
    public GameInput AddTo(GameInput commands, GameInput asked, SchemeSituation situation, ControlScheme scheme, InputMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (_rules.Count == 0)
            return commands;
        var added = new SchemeIntents();
        foreach (ControlRuleCode rule in _rules)
            rule.Settle(asked, situation, scheme, mapping, added);
        return commands.With(added);
    }

    /// <summary>The rules are left, and what their code kept with them.</summary>
    public void LetGo()
    {
        foreach (ControlRuleCode rule in _rules)
            rule.LetGo();
    }
}
