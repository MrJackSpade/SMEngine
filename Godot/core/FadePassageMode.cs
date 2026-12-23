using Engine.Input;
using Engine.Shared;
using Engine.World;

namespace Engine.Core;

/// <summary>
/// A passage between rooms by a fade: the screen darkens a level an update until it is black, the room the way out
/// leads to is set up in place of the one left, and the screen brightens again, after which play goes on there. A
/// game has it by making it in <see cref="GameDefinition.CreateRoomTransition"/>.
/// </summary>
public partial class FadePassageMode : GameMode
{
    private readonly PlayingMode _playing;
    private readonly ExitRef _from;
    private readonly int _waitBeforeEachStep;
    private bool _arrived, _begun;

    /// <summary>
    /// The passage that follows the player entering <paramref name="exit"/> during <paramref name="playing"/>, each
    /// step of its fade waiting <paramref name="waitBeforeEachStep"/> updates.
    /// </summary>
    public FadePassageMode(PlayingMode playing, RoomExit exit, int waitBeforeEachStep = 0)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentNullException.ThrowIfNull(exit);
        ArgumentOutOfRangeException.ThrowIfNegative(waitBeforeEachStep);
        (_playing, _from, _waitBeforeEachStep) = (playing, new ExitRef(playing.Room.Scene, exit.Name), waitBeforeEachStep);
    }

    /// <summary>Play is kept through the passage: it goes on in the room arrived in.</summary>
    public override GameMode? Keeps => _playing;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The exit leads nowhere in this world.</exception>
    public override GameMode Step(GameInput input)
    {
        if (!_begun)
        {
            _begun = true;
            Session.Darkness.SetPace(_waitBeforeEachStep, 0);
        }

        if (_arrived)
            return Session.Darkness.Brighten() ? _playing : this;
        if (!Session.Darkness.Darken())
            return this;
        ExitRef to = Session.Layout.LeadsTo(_from)
            ?? throw new InvalidOperationException($"The exit {_from} leads nowhere in this world, and was entered all the same.");
        _playing.ChangeRoom(to.Room, new RoomEntry(to.Exit, Session.Player.Velocity, Session.Player.Facing));
        _arrived = true;
        return this;
    }
}
