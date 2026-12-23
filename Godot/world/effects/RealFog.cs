using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// Fog filling a room, in place of the overlay's tiled fog picture, or a low haze lying
/// over its floors (#4407), in the look of <see cref="HazeLook"/>, on the game's own pixels, anchored in the room so it stays
/// where it is as the view moves. It lies over everything, what a room keeps hidden too, and takes none of the room's
/// lights, whose shadows would show in it. The world's dark darkens fog; a low haze, which lies over dark floors, shows in its
/// own pale colour whatever the dark, and is drawn thicker. With fog switched off (<see cref="Look.InDepth"/>) the overlay's own pictures
/// show, and a low haze, which has no pictures, shows nothing. Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is: drawn once for each frame shown, as
/// 3D EFFECTS has it, drifting by the look clock. A room places it by kind, and a mod's look takes its place, the
/// overlay's pictures with it, by <c>load_real_fog</c>, calling <c>draw_base()</c> to have it made too, and is handed
/// the fog as it sees it (<see cref="SeenFog"/>).
/// </remarks>
public partial class RealFog : OverlayEffect, Engine.Looks.ISeenInItsPlace, Engine.Looks.IDrawnLook
{
    /// <summary>The room it fills; null until it is set up.</summary>
    private Room? _room;

    /// <summary>What it is drawn with, fog's or a low haze's; null until it is set up.</summary>
    private ShaderMaterial? _look;

    /// <summary>Whether it is a low haze lying over the room's floor, not fog through the whole room.</summary>
    [Export]
    public bool Low { get; set; }

    /// <inheritdoc/>
    protected override Look? Own => Look.InDepth;

    /// <summary>A low haze has no pictures of the overlay's: with fog switched off nothing of it shows
    /// (#4629).</summary>
    protected override bool ShowsPictures => !Low;

    /// <inheritdoc/>
    protected override Material? OwnMaterial => _look;

    /// <summary>Over what a room keeps hidden, too: fog reveals nothing of what lies behind the dark that hides it.</summary>
    protected override int OwnDepth => RoomDepth.Fog;

    /// <inheritdoc/>
    protected override void OnSetup(Room room)
    {
        _room = room;
        OverlayLookData look = ReadLook(room.Content, LookFile);
        _look = HazeLook.InRoom(Low ? HazeLook.LowHaze(look, GroundOf(room.Terrain), room.Terrain.TileSize) : HazeLook.Fog(look), Low);
        // It takes no light of the room's (its own light mask is none): a light's shadows fall on all it lights, so a
        // closed door's would show in it as a dark box.
        base.OnSetup(room);
    }

    /// <summary>
    /// Where the ground lies beneath each tile of the room, for a low haze: the top of the first solid tile below it in
    /// its column, or for a solid tile the top of the rock it is part of (the solid tiles above it in its column, and
    /// itself), in the room's pixels, far above the room where there is none (no haze lies over a pit, nor on rock that
    /// reaches the room's top, with no air over it, which a haze lying there drew along the screen's top edge, #5183); a slope's top
    /// as its surface falls across it, so the haze lies along a stair, not in steps a tile wide (#4589); by the room's own collision (its
    /// shadows are not yet built as it is set up). One floor for the whole room, found down its middle, left the haze
    /// of a room of several floors ending in a straight line in the air across it, over the floor its middle stood on
    /// (#4407).
    /// </summary>
    /// <param name="terrain">The room's terrain.</param>
    /// <returns>The picture <see cref="HazeLook.LowHaze"/> takes, a pixel a tile.</returns>
    private static ImageTexture GroundOf(Terrain terrain)
    {
        Vector2[,] grounds = GroundsOf(terrain);
        Image ground = Image.CreateEmpty(grounds.GetLength(0), grounds.GetLength(1), false, Image.Format.Rgf);
        for (int column = 0; column < grounds.GetLength(0); column++)
        {
            for (int row = 0; row < grounds.GetLength(1); row++)
                ground.SetPixel(column, row, new Color(grounds[column, row].X, grounds[column, row].Y, 0));
        }

        return ImageTexture.CreateFromImage(ground);
    }

    /// <summary>
    /// Where the ground lies beneath each tile of the room, by column and row, as a low haze is drawn over it (<see cref="GroundOf"/>):
    /// the ground's height at the tile's first pixel across, <see cref="HazeLook.NoGround"/> where there is none, and how far it
    /// falls for each pixel across.
    /// </summary>
    /// <param name="terrain">The room's terrain, whose collision says what is solid.</param>
    /// <returns>The tiles, by column and then row: the ground's height as the vector's X, and its fall as its Y.</returns>
    internal static Vector2[,] GroundsOf(Terrain terrain)
    {
        int size = terrain.TileSize, columns = terrain.WidthInPixels / size, rows = terrain.HeightInPixels / size;
        var ground = new Vector2[columns, rows];
        var none = new Vector2(HazeLook.NoGround, 0);
        for (int column = 0; column < columns; column++)
        {
            var solid = new bool[rows];
            for (int row = 0; row < rows; row++)
                solid[row] = terrain.IsSolidIn(new PixelRect(column * size, row * size, size, size), Engine.Collision.SlopeTreatment.Climb);

            // The top of a tile of rock: where it lies at the tile's first pixel across, and how far it falls for each
            // pixel across, along a floor slope's surface, level at the tile's top elsewhere.
            Vector2 TopOf(int row)
            {
                int first = column * size, last = first + size - 1;
                return terrain.SlopeRestRow(first, row * size, ceiling: false) is int left && terrain.SlopeRestRow(last, row * size, ceiling: false) is int right
                    ? new Vector2(left + 1, (right - left) / (float)(size - 1))
                    : new Vector2(row * size, 0);
            }

            // Rock takes the top of the rock it is part of: a tile buried in the floor is no ground of its own, and rock
            // that reaches the room's top has no top within it.
            Vector2 top = none;
            for (int row = 0; row < rows; row++)
            {
                if (solid[row])
                {
                    if (row > 0 && !solid[row - 1])
                        top = TopOf(row);
                    ground[column, row] = top;
                }
            }

            // The open takes the top of the first rock below it.
            Vector2 below = none;
            for (int row = rows - 1; row >= 0; row--)
            {
                if (solid[row])
                    below = row == 0 || !solid[row - 1] ? TopOf(row) : below;
                else
                    ground[column, row] = below;
            }
        }

        return ground;
    }

    /// <summary>What a look that takes its place sees of it in <paramref name="room"/>: whether it is a low haze, how it drifts, and where the ground lies beneath it.</summary>
    /// <param name="room">The room it is placed in.</param>
    public object SeenIn(Room room) => new SeenFog(Low, HazeLook.DriftOf(ReadLook(room.Content, LookFile)), room);

    /// <summary>A mod's look takes its place by <c>load_real_fog</c>.</summary>
    public string LookName => "real_fog";

    /// <inheritdoc/>
    public int Rank => Engine.Looks.ILook.GamesOwn;

    /// <summary>It is shown while fog's look is (3D EFFECTS); with it off, the overlay's own pictures show, but for a low haze's.</summary>
    public bool IsShown => ShowsOwn;

    /// <summary>It gives no function in the place of another's.</summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public Engine.Looks.LookFunction? Gives(string name) => null;

    /// <summary>A frame is about to be shown: it is drawn again over what the display shows of the room now.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in Engine.Looks.LookFrame frame)
    {
        if (Low && _look is { } look && _room is { } room)
            HazeLook.Shine(look, room.Session.Light.Shining);
        QueueRedraw();
    }

    /// <summary>It writes nothing of itself as a frame settles: whether its own look or the overlay's pictures show is the overlay's, as the display has it.</summary>
    /// <param name="shown">Whether it is shown, not used.</param>
    public void SettleLook(bool shown)
    {
    }

    /// <inheritdoc/>
    protected override void DrawOwn()
    {
        if (_room is not { } room || !IsActive)
            return;
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        Rect2 area = new(shown.Left, shown.Top, shown.Width, shown.Height);
        // A low haze lies within the room, not over the dark about it.
        if (Low)
            area = area.Intersection(room.DrawnArea);
        DrawRect(new Rect2(area.Position.X - Position.X, area.Position.Y - Position.Y, area.Size.X, area.Size.Y), Colors.White);
    }
}
