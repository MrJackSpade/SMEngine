using Engine.Core;
using Engine.Input;

namespace Engine.Tests.Looks;

/// <summary>A first mode that hands over to play of the stand-in's room "a" after its one update, so a check can lay a mod before the room is entered.</summary>
public partial class PlayAfterLaying : GameMode
{
    /// <inheritdoc/>
    public override GameMode Step(GameInput input) => new PlayingMode("a", "Start");
}
