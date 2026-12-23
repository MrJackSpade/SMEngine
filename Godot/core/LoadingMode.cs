using Engine.Input;

namespace Engine.Core;

/// <summary>
/// Play taken up from what is saved: from the session's save slot, or from the beginning when the slot is empty. It is
/// the plain death, which a game has unless it gives a death of its own (<see cref="GameDefinition.CreateDeathMode"/>).
/// The session's game begins again, the saved game is put into it (<see cref="GameSession.LoadSlot"/>), and play
/// follows in the room the save resumes in.
/// </summary>
public partial class LoadingMode : GameMode
{
    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        return Session.LoadSlot() is { } save
            ? new PlayingMode(save.Room, save.EntryPoint)
            : Session.Definition.CreateModeForNewGame(Session);
    }
}
