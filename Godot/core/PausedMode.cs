using Engine.Input;

namespace Engine.Core;

/// <summary>
/// The game paused, plainly, as a game is unless it gives a pause of its own
/// (<see cref="GameDefinition.CreatePauseMode"/>). Play is kept beneath it and does not run; the pause action hands control
/// back. A game's own pause screen, with its map and equipment, is a mode of the game's that does the same.
/// </summary>
public partial class PausedMode : GameMode
{
    /// <summary>The play beneath, which control goes back to.</summary>
    private readonly PlayingMode _playing;

    /// <summary>A pause laid over <paramref name="playing"/>.</summary>
    /// <param name="playing">The play paused, kept as it is meanwhile.</param>
    public PausedMode(PlayingMode playing)
    {
        ArgumentNullException.ThrowIfNull(playing);
        _playing = playing;
    }

    /// <inheritdoc/>
    public override GameMode? Keeps => _playing;

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        if (!input.WasPressed(GameAction.Pause))
            return this;
        Session.EndPause();
        return _playing;
    }
}
