using Engine.Core;
using Engine.Input;

namespace Engine.Looks;

/// <summary>
/// The shaders of the looks of the mods laid now drawn before play (#5311), as a page of mods hands back having laid others:
/// the setup that draws them (<see cref="ShaderSetup.ForLooks"/>) is shown, and the mode <see cref="_then"/> makes takes over
/// once it is done, so that no look's shader is first compiled in a room.
/// </summary>
public partial class LookShadersMode : GameMode
{
    /// <summary>The looks' shaders to draw, each by where it is from and its whole text.</summary>
    private readonly IReadOnlyList<(string From, string Text)> _looks;

    /// <summary>Makes the mode that takes over once they are drawn.</summary>
    private readonly Func<GameMode> _then;

    /// <summary>Whether they have all been drawn.</summary>
    private bool _done;

    /// <summary>What went wrong drawing them, which the next update throws; null while nothing has.</summary>
    private Exception? _failed;

    /// <summary>The mode that draws <paramref name="looks"/> and then has <paramref name="then"/>'s take over.</summary>
    /// <param name="looks">The looks' shaders, each by where it is from and its whole text.</param>
    /// <param name="then">Makes the mode that takes over.</param>
    private LookShadersMode(IReadOnlyList<(string From, string Text)> looks, Func<GameMode> then) => (_looks, _then) = (looks, then);

    /// <summary>
    /// The mode that draws the looks' shaders of the mods <paramref name="session"/> lays now and then has <paramref name="then"/>
    /// take over, where they are to be drawn (<see cref="ShaderSetup.LooksNeeded"/>); otherwise the mode <paramref name="then"/> makes.
    /// </summary>
    /// <param name="session">The session, whose mods' looks are drawn whether or not play is held to the game's own.</param>
    /// <param name="then">Makes the mode that takes over, called once and only then.</param>
    public static GameMode Before(GameSession session, Func<GameMode> then)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(then);
        IReadOnlyList<(string From, string Text)> looks = LookShaders.In(session.Mods.Layers(playHeld: false), session.Definition.AllLookPieces);
        return ShaderSetup.LooksNeeded(looks) ? new LookShadersMode(looks, then) : then();
    }

    /// <inheritdoc/>
    protected override void Enter() =>
        AddChild(ShaderSetup.ForLooks(Session.Text, _looks, () => _done = true, failed => _failed = failed));

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        if (_failed is not null)
            throw new InvalidOperationException("The looks' shaders could not be drawn.", _failed);
        return _done ? _then() : this;
    }
}
