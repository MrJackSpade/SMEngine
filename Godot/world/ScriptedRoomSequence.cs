using Engine.Core;

namespace Engine.World;

/// <summary>
/// A room's sequence written as a list of steps (<see cref="Sequence"/>): it says its script once, as it starts, and
/// the script is played an update at a time until its last step is over.
/// </summary>
public abstract partial class ScriptedRoomSequence : RoomSequence
{
    private Sequence? _script;

    /// <summary>The steps of the sequence, in order, for <paramref name="room"/>: asked each time it starts.</summary>
    protected abstract Sequence Script(Room room);

    /// <inheritdoc/>
    protected override void OnStarted() => _script = Script(Room);

    /// <inheritdoc/>
    protected sealed override bool Play(Room room, int elapsed) =>
        (_script ?? throw new InvalidOperationException($"The sequence \"{Name}\" is played before it has started.")).PlayUpdate();
}
