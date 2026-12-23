using Engine.Input;
using Engine.Shared;
using Engine.World;

namespace Engine.Core;

/// <summary>
/// The plain passage between rooms, which a game has unless it gives a passage of its own
/// (<see cref="GameDefinition.CreateRoomTransition"/>): a cut. On the update after the player enters a way out, the room
/// it leads to is set up in place of the one left, the player arriving at the way in it leads to, facing as they were and
/// at the speed they had, and play goes on there.
/// </summary>
public partial class RoomPassageMode : GameMode
{
    private readonly PlayingMode _playing;
    private readonly ExitRef _from;

    /// <summary>The passage that follows the player entering <paramref name="exit"/> during <paramref name="playing"/>.</summary>
    public RoomPassageMode(PlayingMode playing, RoomExit exit)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentNullException.ThrowIfNull(exit);

        // The exit is gone with its room as the passage is made: what it says is taken now.
        (_playing, _from) = (playing, new ExitRef(playing.Room.Scene, exit.Name));
    }

    /// <summary>Play is kept through the passage: it goes on in the room arrived in.</summary>
    public override GameMode? Keeps => _playing;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The exit leads nowhere in this world.</exception>
    public override GameMode Step(GameInput input)
    {
        ExitRef to = Session.Layout.LeadsTo(_from)
            ?? throw new InvalidOperationException($"The exit {_from} leads nowhere in this world, and was entered all the same.");
        _playing.ChangeRoom(to.Room, new RoomEntry(to.Exit, Session.Player.Velocity, Session.Player.Facing));
        return _playing;
    }
}
