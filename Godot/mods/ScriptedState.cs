using Engine.Actors;

namespace Engine.Mods;

/// <summary>
/// A state of the player's that is a mod's code (#4979), the file <paramref name="file"/>, which other code puts the player
/// in: nothing moves them in it but what the code does, until it is finished with and they are at rest again.
/// </summary>
/// <param name="file">The file of code, by its path in the mod.</param>
[ModKind("state")]
[ModStandIn]
public sealed partial class ScriptedState(string file) : PlayerState, IPlayerLook
{
    /// <summary>What <see cref="Code"/> gives; null until it is first asked for, and once the player has left the state.</summary>
    private ModPart? _code;

    /// <summary>The player in the state; null while none is.</summary>
    private Player? _owner;

    /// <summary>Whether its code has finished with it, so that it ends as the update does.</summary>
    private bool _finished;

    /// <summary>The state's code, opened the first time it is asked for with the player in it.</summary>
    private ModPart Code => _code ??= new ModPart(Player.Room.Content, file, this);

    /// <summary>The player.</summary>
    [ForMods]
    private Player Player => _owner ?? throw new InvalidOperationException("No player is in the state.");

    /// <summary>The look the player is shown in, by the name of one of the looks their pictures have; standing, until code says otherwise.</summary>
    [ForMods(Settable = true)]
    public string Look { get; set; } = "standing";

    /// <summary>Ends the state as the update ends: the player is at rest, standing or falling, from the next.</summary>
    [ForMods]
    private void Finish() => _finished = true;

    /// <summary>The player has come into the state.</summary>
    [AsksMods("enter")]
    private partial void Entered();

    /// <summary>One update of the state: what moves the player in it.</summary>
    [AsksMods("move")]
    private partial void Moves();

    /// <summary>The player is leaving the state, finished with or thrown out of it by a hurt.</summary>
    [AsksMods("exit")]
    private partial void Left();

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        (_owner, _finished) = (owner, false);
        Entered();
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        Moves();
        return null;
    }

    /// <inheritdoc/>
    public override PlayerState? Ended(Player owner) => _finished ? owner.StateAtRest() : null;

    /// <summary>What the player asks for does not take them out of it: only its code ends it.</summary>
    /// <param name="owner">The player in the state.</param>
    public override PlayerState? Asked(Player owner) => this;

    /// <inheritdoc/>
    public override void Exit(Player owner)
    {
        Left();
        _code?.LetGo();
        (_code, _owner) = (null, null);
    }
}
