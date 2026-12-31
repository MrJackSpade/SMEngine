using Engine.Configuration;
using Engine.Content;
using Engine.Mods;
using Engine.Scripting;

namespace Engine.Input;

/// <summary>
/// The code of a control scheme that is a mod's (#5088): once an update it is given what each of the scheme's inputs is
/// doing, the player as they stand and the player's settings of the controls, and gives what the player wants. What is
/// kept in <c>self</c> is there on the next update.
/// </summary>
/// <remarks>
/// What code is told of the player and of the settings is the game's to say, and so is the kind code knows a scheme as:
/// a game's own class made from this one is marked as that kind (<see cref="ModKindAttribute"/>), with the types of what
/// code is given written out (<see cref="ModCodeTypesAttribute"/>), and gives the two tables.
/// </remarks>
public abstract class SchemeCode : ControlCode
{
    /// <summary>The code in <paramref name="content"/>'s file <paramref name="file"/>, which may answer any of <paramref name="intents"/>.</summary>
    /// <exception cref="ModCodeException">It cannot be run, or gives no <c>step</c>.</exception>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="file">The file's path within the content.</param>
    /// <param name="intents">The names of the intents there are: the engine's, the game's and the mods'.</param>
    protected SchemeCode(ContentLibrary content, string file, IReadOnlySet<string> intents)
        : base(content, file, intents, "step", "the scheme declares no input")
    {
    }

    /// <summary>
    /// One update: gives the code what each of <paramref name="declared"/> is doing, the player's <paramref name="situation"/> and
    /// the player's settings of the controls in <paramref name="configuration"/>, and answers in <paramref name="intents"/> as it does.
    /// </summary>
    /// <exception cref="ModCodeException">The code failed, or answered what is no intent.</exception>
    /// <param name="declared">The inputs the scheme's data declares.</param>
    /// <param name="inputs">What each input is doing on this update.</param>
    /// <param name="situation">The player as they stand.</param>
    /// <param name="configuration">The player's settings, of which it is given those of the controls.</param>
    /// <param name="intents">What the player wants, which the answer is written into.</param>
    public void Step(IReadOnlyList<SchemeInput> declared, SchemeInputs inputs, SchemeSituation situation, IConfiguration configuration, SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(intents);
        Ask(declared.Select(input => (input.Name, inputs[input.Name])), situation, Told(configuration), intents);
    }

    /// <summary>
    /// What the code says is chosen, by its function <c>shown</c>, for a scheme that keeps a choice of its own beside what the
    /// game has armed, as one whose next item goes round its own items does: the game shows it. Empty for a scheme whose code
    /// has no such function, or that chooses nothing now.
    /// </summary>
    /// <exception cref="ModCodeException">The function failed, or gave what is not a name.</exception>
    public string Shown() => Say("shown");

    /// <summary>The player's settings of the controls as the code is given them: each field's name and its value.</summary>
    /// <param name="configuration">The player's settings as they stand on this update.</param>
    protected abstract IEnumerable<(string Name, ModValue Value)> Told(IConfiguration configuration);
}
