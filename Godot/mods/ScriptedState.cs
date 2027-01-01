using Engine.Actors;

namespace Engine.Mods;

/// <summary>
/// A state of the player's that is a mod's code (#4979), which other code puts the player in (<c>enter_state</c>): nothing
/// moves them in it but what the code does, until it is finished with and they are at rest again. The code takes the place of
/// any member it has a function for: <c>enter</c>, <c>move</c> and <c>exit</c> are the state's own, given the player.
/// </summary>
[ModKind("state")]
[ModOverridable]
public partial class ScriptedState : PlayerState, IPlayerLook
{
    /// <summary>The player.</summary>
    private readonly Player _player;

    /// <summary>Whether its code has finished with it, so that it ends as the update does.</summary>
    private bool _finished;

    /// <summary>A state of <paramref name="player"/>'s.</summary>
    /// <param name="player">The player it is made for, whom other code puts in it.</param>
    public ScriptedState(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        _player = player;
    }

    /// <summary>The look the player is shown in, by the name of one of the looks their pictures have; standing, until code says otherwise.</summary>
    public virtual string Look { get; set; } = "standing";

    /// <summary>Ends the state as the update ends: the player is at rest, standing or falling, from the next.</summary>
    protected virtual void Finish() => _finished = true;

    /// <summary>One update of the state: what moves the player in it is its code's, and nothing takes them out of it.</summary>
    /// <param name="owner">The player in the state.</param>
    /// <returns>No other state.</returns>
    public override PlayerState? Move(Player owner) => null;

    /// <inheritdoc/>
    public override PlayerState? Ended(Player owner) => _finished ? owner.StateAtRest() : null;

    /// <summary>What the player asks for does not take them out of it: only its code ends it.</summary>
    /// <param name="owner">The player in the state.</param>
    public override PlayerState? Asked(Player owner) => this;
}
