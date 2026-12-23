using Godot;

namespace Engine.Looks;

/// <summary>
/// What every look of a room is given as a frame is drawn (#5311): worked out once a frame, the first time a look asks, and not
/// at all in a frame in which none does, as with no mod's look in the room.
/// </summary>
public readonly struct LookFrame
{
    /// <summary>The room's looks, which work out what they are given; null for a frame of a look that is of no room.</summary>
    private readonly LookHost? _looks;

    /// <summary>What a look that is of no room is given; nothing for a frame of a room's.</summary>
    private readonly LookHost.Given _given;

    /// <summary>The frame being drawn by <paramref name="looks"/>.</summary>
    /// <param name="looks">The room's looks.</param>
    internal LookFrame(LookHost looks) => _looks = looks;

    /// <summary>A frame of a look that is of no room, as a page's of the HUD: it is given <paramref name="given"/> as it stands.</summary>
    /// <param name="given">Its shaders' inputs, the part of the display it draws in, and the whole of it.</param>
    internal LookFrame(LookHost.Given given) => _given = given;

    /// <summary>What every look's shader is given (<see cref="LookPen.Inputs"/>).</summary>
    public LookPen.Inputs Inputs => _looks is null ? _given.Inputs : _looks.InFrame.Inputs;

    /// <summary>The part of the room the display shows, in the room's pixels.</summary>
    public Rect2 View => _looks is null ? _given.View : _looks.InFrame.View;

    /// <summary>The whole room.</summary>
    public Rect2 Room => _looks is null ? _given.Room : _looks.InFrame.Room;

    /// <summary>Where the room is solid, for the pens and passes that read it; none where no look of the room asks for it.</summary>
    public LookSolid? Solid => _looks?.Solid;

    /// <summary>The room's tiles and the picture behind it as they are drawn, for the passes that read them; none where no look of the room asks for them.</summary>
    public LookTiles? Tiles => _looks?.Tiles;
}
