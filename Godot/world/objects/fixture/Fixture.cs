using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A thing that stands in a room and is only seen: a statue, a frame, a column, a shaft's lining. It is one thing with a
/// picture of its own, placed in the room as any thing is, and no part of the room's tiles. It
/// shows the timeline of its data file named by <see cref="Look"/>, played from its first step as it enters the room and
/// stepped once an update with the room's objects; a still thing's is one step. Nothing of play reads it: what is solid
/// where it stands is the room's layout's to say.
/// </summary>
/// <remarks>
/// It is set in the room's rock (<see cref="ISetInRock"/>): it shakes with the tiles, as it did when it was made of
/// them. A doorway says which way out it is the doorway of (<see cref="DoorwayOf"/>). Where it is there only while the room's layout is changed, or only until it is (a gate that opens, a door that
/// appears), it says which change (<see cref="ShownWhileChanged"/>, <see cref="HiddenWhileChanged"/>) and is shown or
/// hidden as it is drawn, so that it follows the layout on the update the layout changes. How deep it lies, how it is
/// lit (<c>LitAsOneBody</c> on its visual, a <c>BlocksLight</c> beside it) and how it is turned are its scene's to say.
/// </remarks>
[ModOverridable]
public partial class Fixture : RoomObject, ISetInRock
{
    /// <summary>The timeline of its data file that it shows.</summary>
    [Export]
    public virtual string Look { get; set; } = "idle";

    /// <summary>The change to the room's layout it is shown only while applied, by the change's name; empty for none.</summary>
    [Export]
    public virtual string ShownWhileChanged { get; set; } = "";

    /// <summary>The changes to the room's layout it is hidden while any of is applied, by their names; empty for none.</summary>
    [Export]
    public virtual string[] HiddenWhileChanged { get; set; } = [];

    /// <summary>
    /// The way out of the room, by name, that it is the doorway of; empty for none. Where the world's layout leads that
    /// way nowhere the room walls it up (<see cref="Room"/>), and this goes with it, as the door's cap does.
    /// </summary>
    [Export]
    public virtual string DoorwayOf { get; set; } = "";

    /// <inheritdoc/>
    public override void _Ready() => SetProcess(false);

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        // It asks the room's layout as it is drawn, and there is no layout to ask before it is in a room.
        SetProcess(true);
        ShowLook(TimelineSet.From(DataFile, Values.Timelines).Get(Look));
        ShowWhereTheLayoutSays();
    }

    /// <inheritdoc/>
    protected override void OnStep() => StepLookWithNoCues();

    /// <inheritdoc/>
    public override void _Process(double delta) => ShowWhereTheLayoutSays();

    /// <summary>Shows or hides it by the changes to the room's layout it goes by.</summary>
    protected virtual void ShowWhereTheLayoutSays()
    {
        Terrain terrain = Room.Terrain;
        Visible = (ShownWhileChanged.Length == 0 || terrain.IsPatchApplied(ShownWhileChanged))
            && !HiddenWhileChanged.Any(terrain.IsPatchApplied);
    }
}
