using Engine.Actors;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;

namespace Engine.Looks;

/// <summary>
/// The room a look is shown in, as the look sees it (#5311): it can be asked what is so and changed in nothing. It is the
/// same one each time it is asked for.
/// </summary>
[ModKind("seen_room", ForLooks = true)]
public sealed partial class SeenRoom : IViewOf
{
    /// <summary>The room seen.</summary>
    private readonly Room _room;

    /// <summary>The enemies a look has been handed, each as it sees it, so that it is handed the same one again; those gone are let go of as <see cref="Enemies"/> is asked for.</summary>
    private readonly Dictionary<Enemy, SeenEnemy> _enemies = [];

    /// <summary>The room <paramref name="room"/>, as a look sees it.</summary>
    /// <param name="room">The room, whose player need not be in it yet.</param>
    public SeenRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _room = room;
        Player = new SeenPlayer(room);
    }

    /// <inheritdoc/>
    public Godot.GodotObject Seen => _room;

    /// <summary>The room's file, by its path, as <c>rooms/surface/first_room.room</c>.</summary>
    [ForMods]
    private string Name => _room.Scene;

    /// <summary>The area the room is in, by its name.</summary>
    [ForMods]
    private string Area => _room.Area;

    /// <summary>How wide the room is, in pixels.</summary>
    [ForMods]
    private int Width => _room.Terrain.WidthInPixels;

    /// <summary>How high the room is, in pixels.</summary>
    [ForMods]
    private int Height => _room.Terrain.HeightInPixels;

    /// <summary>The part of the room the display shows.</summary>
    [ForMods]
    private LookRect View => LookRect.Of(_room.Shown.RectOf(_room.Camera));

    /// <summary>The player.</summary>
    [ForMods]
    private SeenPlayer Player { get; }

    /// <summary>The enemies in the room, as they stand in it.</summary>
    [ForMods]
    private IReadOnlyList<SeenEnemy> Enemies
    {
        get
        {
            foreach (Enemy gone in _enemies.Keys.Where(enemy => !Godot.GodotObject.IsInstanceValid(enemy)).ToArray())
                _enemies.Remove(gone);
            return [.. _room.Enemies.Select(Of)];
        }
    }

    /// <summary><paramref name="enemy"/> as a look sees it: the same each time it is asked for, as long as the enemy is in the room.</summary>
    /// <param name="enemy">An enemy of the room's.</param>
    internal SeenEnemy Of(Enemy enemy) => _enemies.TryGetValue(enemy, out SeenEnemy? seen) ? seen : _enemies[enemy] = new SeenEnemy(enemy);

    /// <summary>How far down the room the surface of its liquid lies; nil for a room with no liquid, or one whose liquid lies below it.</summary>
    [ForMods]
    private double? LiquidSurface => _room.Liquid is { LiesBelowRoom: false } liquid ? liquid.Surface.ToNumber() : null;

    /// <summary>
    /// The colours of the tile drawn at a pixel of the room, the most used first, worked out once for each of the room's
    /// pictures: what to throw dust or chips of the ground there in. None outside the room, or where no tile is drawn.
    /// </summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>The colours.</returns>
    [ForMods]
    private IReadOnlyList<LookColour> ColoursAt(double x, double y) => LookColour.Of(_room.Terrain.ColoursShownAt((int)Math.Floor(x), (int)Math.Floor(y)));

    /// <summary>
    /// The colour of a pixel of the room's tiles as they are drawn, as their pictures are kept and never read from the graphics
    /// card: what to throw a chip of the ground there in. Nil outside the room, where no tile is drawn, or where its pixel is
    /// less than half drawn.
    /// </summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>The colour.</returns>
    [ForMods]
    private LookColour? ColourAt(double x, double y) => _room.Terrain.ColourShownAt((int)Math.Floor(x), (int)Math.Floor(y)) is { } colour ? LookColour.Of(colour) : null;

    /// <summary>The id of the block at the pixel <paramref name="x"/>, <paramref name="y"/> of the room (#5937), as a block a look is told broke is named to another game; -1 in a room of no world.</summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>The id.</returns>
    [ForMods]
    private long BlockId(double x, double y) => _room.BlockIdOfPixel((int)Math.Floor(x), (int)Math.Floor(y));

    /// <summary>
    /// The picture the room's tile at a pixel is drawn with now, by its path, a tile's size, which a pen draws as it is
    /// (<c>pen:picture_part</c>): a tile whose pictures turn, as falling sand's do, the one it shows now. Empty outside the room or
    /// where no picture is drawn.
    /// </summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>The picture's path.</returns>
    [ForMods]
    private string TilePictureAt(double x, double y) => _room.Terrain.PictureDrawnAt((int)Math.Floor(x), (int)Math.Floor(y));

    /// <summary>
    /// How the room's terrain pulls down at a pixel, as its sand does, by the block there: falling sand, sand that sinks, and sand
    /// that holds up what stands in it. Nil where nothing pulls down, or outside the room.
    /// </summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>How it pulls there.</returns>
    [ForMods]
    private PullFacts? PullAt(double x, double y) => _room.Terrain.BlockTypeAtPixel((int)Math.Floor(x), (int)Math.Floor(y)) is { Contact: Engine.Shared.BlockContact.PullsDown } type
        ? new PullFacts(type.ContactSpeed.ToNumber(), type.HoldsUp, type.StopsVerticalSpeed)
        : null;

    /// <summary>
    /// How bright the room's colour effect of a name shows now, as its lightning's flash rises and falls: from its dimmest step's
    /// colours (nought) to its brightest's (one), each step's colours taken together. Nil where the room has no colour effect of
    /// the name running.
    /// </summary>
    /// <param name="name">The colour effect's name, as the room's file gives it (<c>effect_name</c>), as
    /// <c>surface_lightning</c>.</param>
    /// <returns>How bright it shows.</returns>
    [ForMods]
    private double? ColourEffectBrightness(string name) =>
        _room.GetChildren().OfType<ColourEffect>().FirstOrDefault(effect => effect.EffectName == name && effect.IsActive)?.Brightness;

    /// <summary>How hard the room shakes now; none while it is still.</summary>
    [ForMods]
    private int Shake => _room.ShakeStrength;

    /// <summary>
    /// The items lying in the room in the open, neither covered nor taken: for each, the rectangle of the room it takes up and
    /// the colours of the picture it shows now, the most used first, worked out as they are asked for.
    /// </summary>
    [ForMods]
    private IReadOnlyList<ThingFacts> ItemsLying =>
        [.. _room.Objects.OfType<Engine.World.Objects.Item>().Where(item => !item.IsCovered && !_room.Progress.Has(item.RememberedAs))
            .Select(item => new ThingFacts(LookRect.Of(item.Area), LookColour.OfShown(EntityNode.ChildrenOf<Engine.Actors.Components.ActorVisual>(item))))];

    /// <summary>
    /// The underside of the room's solid terrain above a pixel's column, between two heights: the first open pixel down
    /// the column below <paramref name="top"/>, and above <paramref name="bottom"/>, with solid terrain just above it (as
    /// <see cref="SolidAt"/> asks); nil where there is none, as under open sky.
    /// </summary>
    /// <param name="x">How far across the room the column is.</param>
    /// <param name="top">How far down the room to look from, the first pixel looked at being the one below it.</param>
    /// <param name="bottom">How far down the room to look to, that pixel not looked at.</param>
    /// <returns>How far down the room that pixel is.</returns>
    [ForMods]
    private double? CeilingBelow(double x, double top, double bottom)
    {
        int across = (int)Math.Floor(x);
        for (int down = (int)Math.Floor(top) + 1; down < bottom; down++)
        {
            if (SolidAt(across, down - 1) && !SolidAt(across, down))
                return down;
        }

        return null;
    }

    /// <summary>Whether the room's terrain is solid at a pixel: a wall, a block, or a slope at that pixel of its surface.</summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>Whether it is solid.</returns>
    [ForMods]
    private bool SolidAt(double x, double y) => _room.Terrain.IsSolidIn(new PixelRect((int)Math.Floor(x), (int)Math.Floor(y), 1, 1), SlopeTreatment.Wall);

    /// <summary>
    /// Whether light meets rock at a pixel of the room, as the room's lights and shadows have it: whatever stops the
    /// player there, whole, but for glass light passes and a secret ledge drawn as nothing, and the rock drawn where
    /// the player passes, an open tile drawn as rock or a slope's rock drawn past its line; past the room's edges is
    /// rock. It is what the game's own lamps stand clear of, which is not always where the terrain is solid (as
    /// <c>solid_at</c> asks).
    /// </summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>Whether light meets rock there.</returns>
    [ForMods]
    private bool StopsLightAt(double x, double y) => _room.Terrain.StopsLightAtPixel((int)Math.Floor(x), (int)Math.Floor(y));
}
