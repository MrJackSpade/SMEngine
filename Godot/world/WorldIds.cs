namespace Engine.World;

/// <summary>
/// The ids of the world's things (#5936, #5937), the same in every game played with the same mods, so that one game can name a
/// thing to another, as a game played online with others does. An id is 32 bits: the low 16 the static thing, the number of a
/// thing placed in the world, counted across every room in the order of the rooms' files' paths and in each room in the
/// order its file places its things, each thing's parts after it; the high 16 the instance, 0 for the placed thing itself
/// and counted from 1 for each thing made in play from it, or from what it made, rolling over past 65535 and never counted
/// afresh as a room is entered again. What is made in play by nothing placed is counted from its room's terrain. A block's
/// id is its room's terrain's number, with the place of its tile in the room as the high 16 bits.
/// </summary>
public sealed class WorldIds
{
    /// <summary>What no thing's id is: of a thing in no room of the world.</summary>
    public const long None = -1;

    /// <summary>The most static things or tiles there may be: the 16 bits each is given.</summary>
    private const int Most = 1 << 16;

    /// <summary>The name a room's file gives the room's terrain by.</summary>
    public const string TerrainName = "Terrain";

    /// <summary>The world the static things were numbered from; none before they first are.</summary>
    private WorldIndex? _numberedFrom;

    /// <summary>The number of each placed thing, by its room's scene and its name in the room.</summary>
    private readonly Dictionary<(string Room, string Thing), int> _numbers = [];

    /// <summary>The instances made from each static thing so far, by its number.</summary>
    private readonly Dictionary<int, int> _made = [];

    /// <summary>
    /// The number of the thing placed in <paramref name="room"/> as <paramref name="thing"/>, numbered from <paramref name="world"/>
    /// as it is first asked, and again where the world has changed since, as mods are laid; none where the room's file places
    /// no such thing, or the room is in no world.
    /// </summary>
    /// <param name="world">The world, with the mods laid over it.</param>
    /// <param name="room">The room's scene.</param>
    /// <param name="thing">The thing's name in the room.</param>
    /// <exception cref="InvalidOperationException">The world places more things than an id can number.</exception>
    public int? NumberOf(WorldIndex world, string room, string thing)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!ReferenceEquals(world, _numberedFrom))
            Number(world);
        return _numbers.TryGetValue((room, thing), out int number) ? number : null;
    }

    /// <summary>The id of the next thing made in play from the static thing <paramref name="number"/>: its instance counted on from those made before.</summary>
    /// <param name="number">The static thing's number.</param>
    public long Made(int number)
    {
        int instance = _made.GetValueOrDefault(number) % (Most - 1) + 1;
        _made[number] = instance;
        return ((long)instance << 16) | (uint)number;
    }

    /// <summary>The id of a placed thing itself: its number, instance 0.</summary>
    /// <param name="number">The thing's number.</param>
    public static long Placed(int number) => number;

    /// <summary>The id of the block in the tile <paramref name="tile"/> of a room whose terrain is numbered <paramref name="terrain"/>.</summary>
    /// <param name="terrain">The number of the room's terrain.</param>
    /// <param name="tile">The tile's place in the room: its row times the room's columns, and its column.</param>
    /// <exception cref="InvalidOperationException">The room has more tiles than an id can number.</exception>
    public static long Block(int terrain, int tile) =>
        tile is >= 0 and < Most ? ((long)tile << 16) | (uint)terrain : throw new InvalidOperationException($"A tile's place {tile} is more than an id can number.");

    /// <summary>The static thing's number of an id: its low 16 bits.</summary>
    /// <param name="id">An id.</param>
    public static int StaticOf(long id) => (int)(id & (Most - 1));

    /// <summary>The instance of an id, or the tile of a block's: its high 16 bits.</summary>
    /// <param name="id">An id.</param>
    public static int InstanceOf(long id) => (int)((id >> 16) & (Most - 1));

    /// <summary>Numbers every thing placed in <paramref name="world"/>, in place of what was numbered before.</summary>
    /// <param name="world">The world.</param>
    /// <exception cref="InvalidOperationException">It places more things than an id can number.</exception>
    private void Number(WorldIndex world)
    {
        _numbers.Clear();
        int next = 0;
        foreach (string room in world.Rooms.Order(StringComparer.Ordinal))
        {
            foreach (string thing in world.ThingNamesOf(room))
            {
                if (next == Most)
                    throw new InvalidOperationException($"The world places more than {Most} things, which ids cannot number.");
                _numbers.TryAdd((room, thing), next++);
            }
        }

        _numberedFrom = world;
    }
}
