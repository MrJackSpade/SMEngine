using Engine.Content;
using Engine.Mods;
using Engine.Scripting;

namespace Engine.Input;

/// <summary>
/// The code of a rule of the controls that a mod gives (#5700), laid over whichever scheme is in use: once a played update it is
/// told every intent the player asks for and the player as they stand, and gives the intents to add. What is kept in
/// <c>self</c> is there on the next update.
/// </summary>
/// <remarks>What code is told of the player is the game's to say, as with a scheme's (<see cref="SchemeCode"/>).</remarks>
public abstract class ControlRuleCode : ControlCode
{
    /// <summary>Every intent there is, each of which the code is told of.</summary>
    private readonly IReadOnlyList<GameAction> _all;

    /// <summary>The code in <paramref name="content"/>'s file <paramref name="file"/>, which is told of <paramref name="intents"/> and may add any of them.</summary>
    /// <exception cref="ModCodeException">It cannot be run, or gives no <c>settle</c>.</exception>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="file">The file's path within the content.</param>
    /// <param name="intents">Every intent there is: the engine's, the game's and the mods'.</param>
    protected ControlRuleCode(ContentLibrary content, string file, IReadOnlyList<GameAction> intents)
        : base(content, file, (intents ?? throw new ArgumentNullException(nameof(intents))).Select(intent => intent.Name).ToHashSet(), "settle", "there is no intent")
    {
        _all = intents;
    }

    /// <summary>One played update: what the rule adds to what the player asks for.</summary>
    /// <exception cref="ModCodeException">The code failed, or answered what is no intent.</exception>
    /// <param name="asked">What the player asks for: the schemes' own answer, before the game settles anything of it.</param>
    /// <param name="situation">The player as their update begins.</param>
    /// <param name="scheme">The scheme in use.</param>
    /// <param name="mapping">The player's buttons, by which the code is told which of the scheme's inputs have one.</param>
    /// <param name="added">What the rule adds, written here.</param>
    public void Settle(GameInput asked, SchemeSituation situation, ControlScheme scheme, InputMapping mapping, SchemeIntents added)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(scheme);
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(added);
        Ask(_all.Select(intent =>
        {
            Push push = asked.PushOf(intent);
            return (intent.Name, new InputState(asked.IsHeld(intent), asked.WasPressed(intent), push.X / (float)Push.Reach, push.Y / (float)Push.Reach));
        }), situation,
            scheme.Inputs.Select(input => (input.Name, ModValue.Of(mapping.ButtonsOf(scheme, input.Name).Count > 0))), added);
    }
}
