using Engine.Input;

namespace Engine.Core;

/// <summary>
/// A mode that lasts one update, on which what play begins from is set up and the mode that follows is made: a slot
/// loaded, a new game begun, a start somewhere given. A game's ways of beginning are built on it.
/// </summary>
public partial class SetUpMode : GameMode
{
    /// <summary>Sets up what is to be set up and makes the mode that follows.</summary>
    private readonly Func<GameSession, GameMode> _makes;

    /// <summary>A mode that sets up and hands over as <paramref name="makes"/> says.</summary>
    /// <param name="makes">Sets up the session it is given and makes the mode that follows.</param>
    public SetUpMode(Func<GameSession, GameMode> makes)
    {
        ArgumentNullException.ThrowIfNull(makes);
        _makes = makes;
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        // The number is drawn before anything is set up, so what is set up reads this update's.
        Session.OpenUpdate();
        return _makes(Session);
    }
}
