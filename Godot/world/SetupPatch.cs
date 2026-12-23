using Godot;

namespace Engine.World;

/// <summary>
/// A patch of the room's terrain applied as the room is set up, where what it starts on holds
/// (<see cref="RoomSequence.StartsWhen"/>): how a room's file says that its rock stands otherwise in a world where
/// something is so. It is done as soon as it has started.
/// </summary>
public partial class SetupPatch : RoomSequence
{
    /// <summary>The patch of the room's terrain, by its name among the terrain's patches.</summary>
    [Export]
    public string Patch { get; set; } = "";

    /// <inheritdoc/>
    protected override void OnStarted() => Room.Terrain.ApplyPatch(Patch);

    /// <inheritdoc/>
    protected override bool Play(Room room, int elapsed) => true;
}
