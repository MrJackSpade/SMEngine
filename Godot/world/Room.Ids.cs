using Engine.Actors;
using Godot;

namespace Engine.World;

public partial class Room
{
    /// <summary>The id of each thing that has joined the room (<see cref="WorldIds"/>, #5936), kept while the room is.</summary>
    private readonly Dictionary<IRoomEntity, long> _ids = new(ReferenceEqualityComparer.Instance);

    /// <summary>Each thing that has joined the room, by its id.</summary>
    private readonly Dictionary<long, IRoomEntity> _byId = [];

    /// <summary>What makes the thing joining now in play, as it is spawned; none for what joins as the room's file places it.</summary>
    private (bool Spawned, IRoomEntity? From) _joining;

    /// <summary>What makes each thing waiting to join later (<see cref="SpawnLater"/>), by the thing.</summary>
    private readonly Dictionary<Node, IRoomEntity?> _laterFrom = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The id of <paramref name="entity"/> (#5936): the same in every game played with the same mods. <see cref="WorldIds.None"/>
    /// for a thing that has not joined the room, or one in a room of no world, as the title's, or made by nothing placed in a
    /// room whose file places no terrain.
    /// </summary>
    /// <param name="entity">A thing of the room.</param>
    public long IdOf(IRoomEntity entity) => _ids.TryGetValue(entity, out long id) ? id : WorldIds.None;

    /// <summary>The thing of the room whose id is <paramref name="id"/>, while it is in play; none where none is.</summary>
    /// <param name="id">An id.</param>
    public IRoomEntity? WithId(long id) => _byId.TryGetValue(id, out IRoomEntity? entity) && !IsLeaving(entity) ? entity : null;

    /// <summary>
    /// The id of the block in the tile at <paramref name="column"/>, <paramref name="row"/> of the room (#5937): its terrain's
    /// number, and the tile's place. <see cref="WorldIds.None"/> in a room of no world, or one whose file places no terrain.
    /// </summary>
    /// <param name="column">The tile's column.</param>
    /// <param name="row">The tile's row.</param>
    public long BlockIdAt(int column, int row) =>
        TerrainNumber() is { } terrain ? WorldIds.Block(terrain, row * Terrain.Columns + column) : WorldIds.None;

    /// <summary>The id of the block at the pixel <paramref name="x"/>, <paramref name="y"/> of the room (<see cref="BlockIdAt"/>).</summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <exception cref="ArgumentException">The pixel is outside the room.</exception>
    internal long BlockIdOfPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Terrain.WidthInPixels || y >= Terrain.HeightInPixels)
            throw new ArgumentException($"The pixel {x}, {y} is outside the room, which is {Terrain.WidthInPixels} by {Terrain.HeightInPixels}.");
        return BlockIdAt(x / Terrain.TileSize, y / Terrain.TileSize);
    }

    /// <summary>
    /// Breaks every intact block of the tile whose id is <paramref name="id"/> (#5937), whatever breaks it, as one broken in another
    /// game played with this one (<see cref="Terrain.BreakTile"/>). Gives how many broke: none where the id is of another room's tile.
    /// </summary>
    /// <param name="id">The block's id.</param>
    internal int BreakBlockWithId(long id)
    {
        if (TerrainNumber() is not { } terrain || WorldIds.StaticOf(id) != terrain)
            return 0;
        int tile = WorldIds.InstanceOf(id), columns = Terrain.Columns;
        return Terrain.BreakTile(tile % columns, tile / columns).Count;
    }

    /// <summary>The number of the room's terrain among the world's things; none in a room of no world, or one whose file places none.</summary>
    private int? TerrainNumber() =>
        Session.WorldIndex.Rooms.Contains(Scene) ? Session.Ids.NumberOf(Session.WorldIndex, Scene, WorldIds.TerrainName) : null;

    /// <summary>
    /// Gives <paramref name="entity"/>, joining now, its id: a placed thing's number, or the next instance of the static thing
    /// it was made from in play, or of what that was made from, or of the room's terrain where nothing placed made it.
    /// </summary>
    /// <param name="entity">What joins.</param>
    private void GiveId(IRoomEntity entity)
    {
        (bool spawned, IRoomEntity? from) = _joining;
        _joining = default;
        if (!Session.WorldIndex.Rooms.Contains(Scene))
            return;
        if (!spawned && Session.Ids.NumberOf(Session.WorldIndex, Scene, ((Node)entity).Name) is { } placed)
        {
            Keep(entity, WorldIds.Placed(placed));
            return;
        }

        // A shot is made by what launched it, where nothing else is said.
        from ??= (entity as Projectile)?.Launcher as IRoomEntity;
        int? root = from is not null && _ids.TryGetValue(from, out long made) ? WorldIds.StaticOf(made) : TerrainNumber();
        if (root is { } number)
            Keep(entity, Session.Ids.Made(number));
    }

    /// <summary>Keeps <paramref name="id"/> as <paramref name="entity"/>'s.</summary>
    /// <param name="entity">The thing.</param>
    /// <param name="id">Its id.</param>
    private void Keep(IRoomEntity entity, long id)
    {
        _ids[entity] = id;
        _byId[id] = entity;
    }
}
