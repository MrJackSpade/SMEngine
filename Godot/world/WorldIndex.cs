using System.Runtime.CompilerServices;
using Engine.Content;
using Engine.Core;
using Godot;

namespace Engine.World;

/// <summary>
/// The world as its rooms' files give it: every exit as authored, every place an item lies, the place of every room on
/// the maps and its shape there, and the room of every entry point, read from every room's file once (<see cref="RoomOutline"/>). It is the
/// template a game's layout is made from (<see cref="Authored"/>, <see cref="Laid"/>), and what a passage between rooms
/// knows of an exit before its room is made (<see cref="Exit"/>).
/// </summary>
public sealed class WorldIndex
{
    /// <summary>Every exit as authored, by its room and its name there.</summary>
    private readonly Dictionary<ExitRef, AuthoredExit> _exits;

    /// <summary>The item type file authored at each place an item lies, by the name the place is remembered by.</summary>
    private readonly Dictionary<string, string> _itemTypes;

    /// <summary>The scene of the room each place an item lies is in, by the name the place is remembered by.</summary>
    private readonly Dictionary<string, string> _itemRooms;

    /// <summary>Where each room lies on the maps as authored, by its scene: every room of the world is in it.</summary>
    private readonly Dictionary<string, RoomPlace> _places;

    /// <summary>The cells of its map each room takes, from its top-left one, and how many of the room's pixels one of them is, by its scene.</summary>
    private readonly Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)> _shapes;

    /// <summary>The scene of the room that has each entry point, by the entry point's name, which no two rooms share.</summary>
    private readonly Dictionary<string, string> _entryRooms;

    /// <summary>An index of what the rooms were found to say, checked to fit together (<see cref="Of(IEnumerable{RoomOutline}, ContentLibrary)"/>), with the authored layout made of it.</summary>
    /// <param name="exits">Every exit as authored, each leading to another of them or nowhere.</param>
    /// <param name="itemTypes">The item type file at each place an item lies, by the name the place is remembered by.</param>
    /// <param name="places">Where each room lies on the maps, by its scene.</param>
    /// <param name="shapes">The cells each room takes and their size in its pixels, by its scene.</param>
    /// <param name="entryRooms">The scene of the room of each entry point, by the entry point's name.</param>
    /// <param name="itemRooms">The scene of the room each place an item lies is in, by the name the place is remembered by.</param>
    private WorldIndex(
        Dictionary<ExitRef, AuthoredExit> exits, Dictionary<string, string> itemTypes, Dictionary<string, RoomPlace> places,
        Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)> shapes, Dictionary<string, string> entryRooms,
        Dictionary<string, string> itemRooms, Dictionary<string, IReadOnlyList<string>> thingNames)
    {
        (_exits, _itemTypes, _places, _shapes, _entryRooms, _itemRooms, _thingNames) = (exits, itemTypes, places, shapes, entryRooms, itemRooms, thingNames);
        Authored = new WorldLayout(
            exits.Values.ToDictionary(exit => exit.Ref, exit => exit.LeadsTo),
            new Dictionary<string, string>(itemTypes, StringComparer.Ordinal),
            new Dictionary<string, RoomPlace>(places, StringComparer.Ordinal),
            new Dictionary<string, Vector2I>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<Vector2I>>(StringComparer.Ordinal),
            new Dictionary<ExitRef, ExitHead>(),
            new Dictionary<ExitRef, ArrivalClamp>(),
            [],
            new Dictionary<string, string>(StringComparer.Ordinal),
            isAuthored: true);
    }

    /// <summary>The world as its scenes give it.</summary>
    public WorldLayout Authored { get; }

    /// <summary>Every exit of the world, as authored.</summary>
    public IReadOnlyCollection<AuthoredExit> Exits => _exits.Values;

    /// <summary>The item type file authored at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> ItemTypes => _itemTypes;

    /// <summary>
    /// The scene of the room every place an item lies is in, by the name the place is remembered by: a room a mod gives with
    /// its items too, so that whatever counts the world's items counts a mod's.
    /// </summary>
    public IReadOnlyDictionary<string, string> ItemRooms => _itemRooms;

    /// <summary>Every room of the world, by its scene.</summary>
    public IReadOnlyCollection<string> Rooms => _places.Keys;

    /// <summary>The names of every thing each room's file places, by the room's scene (<see cref="RoomOutline.ThingNames"/>).</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> _thingNames;

    /// <summary>How wide and high the room <paramref name="room"/> is, in its pixels: its own cells of the map, each as large as its file says.</summary>
    /// <param name="room">The room's scene.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public Vector2I SizeOf(string room)
    {
        if (!_shapes.TryGetValue(room, out (IReadOnlyList<Vector2I> Cells, Vector2I CellSize) shape))
            throw new InvalidOperationException($"The world has no room {room}.");
        int across = shape.Cells.Count == 0 ? 1 : shape.Cells.Max(static cell => cell.X) + 1;
        int down = shape.Cells.Count == 0 ? 1 : shape.Cells.Max(static cell => cell.Y) + 1;
        return new Vector2I(across * shape.CellSize.X, down * shape.CellSize.Y);
    }

    /// <summary>The names of every thing the file of the room <paramref name="room"/> places, in its order, each thing's parts after it (#5936).</summary>
    /// <param name="room">The room's scene.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public IReadOnlyList<string> ThingNamesOf(string room) =>
        _thingNames.TryGetValue(room, out IReadOnlyList<string>? names) ? names : throw new InvalidOperationException($"The world has no room {room}.");

    /// <summary>The place on the maps of the room of the scene <paramref name="room"/>, as its scene gives it.</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public RoomPlace PlaceOf(string room) =>
        _places.TryGetValue(room, out RoomPlace place)
            ? place
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>
    /// The cells of its map that are the room of the scene <paramref name="room"/>'s own, from its top-left cell
    /// (<see cref="Room.MapCells"/>): none for a room on no map, or one whose every cell another room holds.
    /// </summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public IReadOnlyList<Vector2I> ShapeOf(string room) => Shape(room).Cells;

    /// <summary>The cells the room of the scene <paramref name="room"/> takes in a world of <paramref name="shapes"/> (<see cref="WorldLayout.Shapes"/>): its own where they say nothing of it.</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <param name="shapes">The cells of the rooms a layout draws otherwise than authored, by their scenes.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public IReadOnlyList<Vector2I> ShapeOf(string room, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return shapes.TryGetValue(room, out IReadOnlyList<Vector2I>? cells) ? cells : ShapeOf(room);
    }

    /// <summary>The width and height of one of its map's cells in the room of the scene <paramref name="room"/>, in its pixels (<see cref="Room.MapCellSize"/>).</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public Vector2I CellSizeOf(string room) => Shape(room).CellSize;

    /// <summary>The scene of the room that has the entry point named <paramref name="entryPoint"/>.</summary>
    /// <param name="entryPoint">A name that is one of the whole world's, as a save station's or the start of the game is.</param>
    /// <exception cref="InvalidOperationException">No room of the world has an entry point of that name.</exception>
    public string RoomOfEntry(string entryPoint) =>
        _entryRooms.TryGetValue(entryPoint, out string? room)
            ? room
            : throw new InvalidOperationException($"No room of the world has an entry point named \"{entryPoint}\".");

    /// <summary>Whether the room of the scene <paramref name="room"/> is in the world and has the entry point named <paramref name="entryPoint"/>, as a saved game's may no longer.</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <param name="entryPoint">The entry point's name.</param>
    public bool HasEntry(string room, string entryPoint) => _entryRooms.TryGetValue(entryPoint, out string? holds) && holds == room;

    /// <summary>The exits along the edges of the room of the scene <paramref name="room"/> that where the rooms lie gives it (<see cref="WorldEdges"/>); none in a world not joined so.</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    public IReadOnlyList<JoinedEdge> EdgesOf(string room) => [.. _exits.Values.OfType<JoinedEdge>().Where(edge => edge.Ref.Room == room)];

    /// <summary>The exit <paramref name="exit"/> as authored.</summary>
    /// <param name="exit">The exit, by its room's scene and its name there.</param>
    /// <returns>What its room's file says of it, for a passage to know before the room is made.</returns>
    /// <exception cref="InvalidOperationException">The world has no such exit.</exception>
    public AuthoredExit Exit(ExitRef exit) =>
        _exits.TryGetValue(exit, out AuthoredExit? authored)
            ? authored
            : throw new InvalidOperationException($"The world has no exit {exit}.");

    /// <summary>
    /// The layout in which the exits lead as <paramref name="leads"/> says, null for nowhere, the items lie as
    /// <paramref name="items"/> says and the rooms lie on the maps as <paramref name="places"/> says: it must name
    /// every exit, every place an item lies and every room of the world, and nothing else. <paramref name="joinedAt"/> says
    /// where each area joined in one map of the world lies on it (<see cref="WorldLayout.JoinedAt"/>): none for a world
    /// whose areas each have a map apart. <paramref name="shapes"/> says which cells the rooms take that take others than
    /// their own (<see cref="WorldLayout.Shapes"/>): with none given, each takes its own. <paramref name="heads"/> says what stands at the exits where it
    /// is not what their rooms' scenes put there (<see cref="WorldLayout.Heads"/>).
    /// </summary>
    /// <param name="leads">Where every exit leads; null for one that leads nowhere, whose doorway is walled up.</param>
    /// <param name="items">The item type file at every place an item lies, by the name the place is remembered by.</param>
    /// <param name="places">The area and the map cell of every room, by its scene.</param>
    /// <param name="joinedAt">How far each area's cells are moved on the one map they are joined in, by the area; empty for none joined.</param>
    /// <param name="shapes">The cells of the rooms that take others than authored, by their scenes; null for none.</param>
    /// <param name="heads">What stands at the exits it is said of; null for every exit as its scene has it.</param>
    /// <param name="clamps">Where across their screen a player arriving through an exit is held, for the exits that hold them; null for none.</param>
    /// <param name="objectives">The game's objectives in their order, each in a room of the world; null for none.</param>
    /// <param name="escape">The world's own escape; null for the game's.</param>
    /// <exception cref="InvalidOperationException">
    /// It leaves out or adds an exit, a place or a room, leads to an exit the world has not, joins an area no room of it is in,
    /// or says what stands at an exit or which cells a room takes that the world has not.
    /// </exception>
    public WorldLayout Laid(
        IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, IReadOnlyDictionary<string, RoomPlace> places,
        IReadOnlyDictionary<string, Vector2I> joinedAt, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>>? shapes = null,
        IReadOnlyDictionary<ExitRef, ExitHead>? heads = null, IReadOnlyDictionary<ExitRef, ArrivalClamp>? clamps = null,
        IReadOnlyList<LayoutObjective>? objectives = null, IReadOnlyDictionary<string, string>? added = null)
    {
        ArgumentNullException.ThrowIfNull(leads);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(joinedAt);
        shapes ??= new Dictionary<string, IReadOnlyList<Vector2I>>();
        heads ??= new Dictionary<ExitRef, ExitHead>();
        clamps ??= new Dictionary<ExitRef, ArrivalClamp>();
        objectives ??= [];
        List<string> mistakes = MistakesOf(leads, items, places, joinedAt, shapes, heads, clamps, objectives);
        if (mistakes.Count > 0)
            throw new InvalidOperationException("The layout does not fit the world:\n" + string.Join("\n", mistakes));
        return new WorldLayout(
            new Dictionary<ExitRef, ExitRef?>(leads),
            new Dictionary<string, string>(items, StringComparer.Ordinal),
            new Dictionary<string, RoomPlace>(places, StringComparer.Ordinal),
            new Dictionary<string, Vector2I>(joinedAt, StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<Vector2I>>(shapes, StringComparer.Ordinal),
            new Dictionary<ExitRef, ExitHead>(heads),
            new Dictionary<ExitRef, ArrivalClamp>(clamps),
            [.. objectives],
            new Dictionary<string, string>(added ?? new Dictionary<string, string>(), StringComparer.Ordinal),
            isAuthored: false);
    }

    /// <summary>What keeps a layout of what <see cref="Laid"/> is given from fitting the world, a sentence each; none for one that fits.</summary>
    internal List<string> MistakesOf(
        IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, IReadOnlyDictionary<string, RoomPlace> places,
        IReadOnlyDictionary<string, Vector2I> joinedAt, IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes,
        IReadOnlyDictionary<ExitRef, ExitHead> heads, IReadOnlyDictionary<ExitRef, ArrivalClamp> clamps, IReadOnlyList<LayoutObjective> objectives)
    {
        var mistakes = new List<string>();
        mistakes.AddRange(_exits.Keys.Where(exit => !leads.ContainsKey(exit)).Select(exit => $"It says nothing of the exit {exit}."));
        mistakes.AddRange(leads.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It names {exit}, which the world has not."));
        mistakes.AddRange(leads.Where(lead => lead.Value is { } to && !_exits.ContainsKey(to)).Select(lead => $"{lead.Key} leads to {lead.Value}, which the world has not."));
        mistakes.AddRange(_itemTypes.Keys.Where(place => !items.ContainsKey(place)).Select(place => $"It says nothing of the item at \"{place}\"."));
        mistakes.AddRange(items.Keys.Where(place => !_itemTypes.ContainsKey(place)).Select(place => $"It names an item at \"{place}\", a place the world has not."));
        mistakes.AddRange(items.Where(item => item.Value.Length == 0).Select(item => $"It names no item type at \"{item.Key}\"."));
        mistakes.AddRange(_places.Keys.Where(room => !places.ContainsKey(room)).Select(room => $"It says nothing of the place of the room \"{room}\"."));
        mistakes.AddRange(places.Keys.Where(room => !_places.ContainsKey(room)).Select(room => $"It places the room \"{room}\", which the world has not."));
        mistakes.AddRange(joinedAt.Keys.Where(area => !places.Values.Any(place => place.Area == area)).Select(area => $"It joins the area \"{area}\" in one map, which no room of it is in."));
        mistakes.AddRange(shapes.Keys.Where(room => !_places.ContainsKey(room)).Select(room => $"It shapes the room \"{room}\", which the world has not."));
        mistakes.AddRange(heads.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It says what stands at {exit}, which the world has not."));
        mistakes.AddRange(clamps.Keys.Where(exit => !_exits.ContainsKey(exit)).Select(exit => $"It holds the player arriving through {exit}, which the world has not."));
        mistakes.AddRange(objectives.Where(objective => !_places.ContainsKey(objective.Room)).Select(objective => $"It marks the objective \"{objective.Done}\" in the room \"{objective.Room}\", which the world has not."));
        return mistakes;
    }

    /// <summary>
    /// The world of <paramref name="definition"/>'s rooms (<see cref="GameDefinition.RoomsIn"/>), as
    /// <paramref name="content"/> gives them: read once for a list of rooms and a library, until other mods are laid over it.
    /// Where those laid touch nothing it is read from, it is the assets tree's own, read once for every library of the tree.
    /// </summary>
    /// <param name="definition">The game, which lists its rooms and reads the outline of each.</param>
    /// <param name="content">The files, with the mods laid over them as they are now.</param>
    public static WorldIndex Of(GameDefinition definition, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<string> all = definition.RoomsIn(content);
        string rooms = $"{content.Layings}\n{string.Join("\n", all)}";
        Dictionary<string, WorldIndex> made = Made.GetOrCreateValue(content);
        lock (made)
        {
            if (made.TryGetValue(rooms, out WorldIndex? known))
                return known;
        }

        // Mods that touch no room leave the world as the game has it, which is read already for the game beside this one.
        List<OwnIndex> own = OwnMade.GetOrCreateValue(content.Own);
        WorldIndex? index;
        lock (own)
            index = own.FirstOrDefault(each => each.Rooms.SequenceEqual(all) && each.Rooms.All(content.IsOwn) && each.Definitions.All(content.IsOwn))?.Index;
        if (index is null)
        {
            IEnumerable<RoomOutline> outlines = all.Select(scene => definition.OutlineOf(scene, content));
            index = Of(definition.JoinsRoomsByPlace ? WorldEdges.Join(outlines) : outlines, content);
            string[] definitions = [.. content.DefinitionsRead];
            if (all.All(content.IsOwn) && definitions.All(content.IsOwn))
            {
                lock (own)
                    own.Add(new OwnIndex(all, definitions, index));
            }
        }

        lock (made)
            made[rooms] = index;
        return index;
    }

    /// <summary>What keeps the rooms from fitting together, and the places in their files that may be wrong, the likeliest first.</summary>
    /// <param name="Problem">What is wrong, as a sentence for whoever made the rooms.</param>
    /// <param name="Places">Each place's file, a room's, and where in it the thing or setting is written.</param>
    private sealed record Mistake(string Problem, params (string File, string At)[] Places);

    /// <summary>The world of <paramref name="rooms"/>, whose files <paramref name="content"/> gives.</summary>
    /// <param name="rooms">What each room's file says of its exits, items, entry points and place, each room once.</param>
    /// <param name="content">The files they were read from, asked only which mod gave what is wrong.</param>
    /// <exception cref="ContentException">The rooms do not fit together, and it is of what a mod gives, as it says.</exception>
    /// <exception cref="InvalidOperationException">
    /// An exit leads to an exit the rooms have not, an item has no type or no name to be remembered by, or shares it,
    /// or two rooms have an entry point of one name; and it is of no mod's.
    /// </exception>
    public static WorldIndex Of(IEnumerable<RoomOutline> rooms, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(content);
        var exits = new Dictionary<ExitRef, AuthoredExit>();
        var itemTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        var places = new Dictionary<string, RoomPlace>(StringComparer.Ordinal);
        var shapes = new Dictionary<string, (IReadOnlyList<Vector2I> Cells, Vector2I CellSize)>(StringComparer.Ordinal);
        var entryRooms = new Dictionary<string, string>(StringComparer.Ordinal);
        var itemsAt = new Dictionary<string, (string Room, string At)>(StringComparer.Ordinal);
        var mistakes = new List<Mistake>();
        var takenAway = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var thingNames = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (RoomOutline room in rooms)
        {
            places.Add(room.Scene, room.Place);
            takenAway.Add(room.Scene, room.TakenAway);
            thingNames.Add(room.Scene, room.ThingNames);
            shapes.Add(room.Scene, (room.MapCells, room.MapCellSize));
            foreach (AuthoredExit exit in room.Exits)
                exits.Add(exit.Ref, exit);
            foreach (string entry in room.EntryPoints)
            {
                if (!entryRooms.TryAdd(entry, room.Scene))
                {
                    mistakes.Add(new($"The rooms {entryRooms[entry]} and {room.Scene} both have an entry point named {entry}.",
                        (room.Scene, ThingNamed(entry)), (entryRooms[entry], ThingNamed(entry))));
                }
            }

            foreach (RoomOutline.OutlinedItem item in room.Items)
            {
                if (item.RememberedAs.Length == 0 || item.TypeFile.Length == 0)
                    mistakes.Add(new($"The item {item.Name} in the room {room.Scene} has no name to be remembered by or no item type.", (room.Scene, item.At)));
                else if (itemTypes.TryAdd(item.RememberedAs, item.TypeFile))
                    itemsAt.Add(item.RememberedAs, (room.Scene, item.At));
                else
                {
                    (string otherRoom, string otherAt) = itemsAt[item.RememberedAs];
                    mistakes.Add(new($"The item {item.Name} in the room {room.Scene} is remembered as {item.RememberedAs}, as another item is.",
                        (room.Scene, $"{item.At}.remembered_as"), (otherRoom, $"{otherAt}.remembered_as")));
                }
            }
        }

        // An exit that leads nowhere is of who says where it leads, or of who took away the exit it led to.
        foreach (AuthoredExit exit in exits.Values)
        {
            if (exit.LeadsTo is not { } to || exits.ContainsKey(to))
                continue;
            // The exit led to may have been laid by a thing of another name, which is then what was taken away.
            string at = exit.WrittenAt ?? ThingNamed(exit.Ref.Exit);
            mistakes.Add(new(
                places.ContainsKey(to.Room) ? $"The exit {exit.Ref.Exit} in the room {exit.Ref.Room} leads to the exit {to.Exit} in the room {to.Room}, which has no such exit."
                    : $"The exit {exit.Ref.Exit} in the room {exit.Ref.Room} leads to the room {to.Room}, which does not exist.",
                [(exit.Ref.Room, $"{at}.leads_to_room"), (exit.Ref.Room, $"{at}.leads_to_exit"), (to.Room, ThingNamed(to.Exit)),
                    .. takenAway.GetValueOrDefault(to.Room, []).Select(taken => (to.Room, taken))]));
        }

        if (mistakes.Count > 0)
            throw Unfit(mistakes, content);
        return new WorldIndex(exits, itemTypes, places, shapes, entryRooms,
            itemsAt.ToDictionary(item => item.Key, item => item.Value.Room, StringComparer.Ordinal), thingNames);
    }

    /// <summary>Where a room's file writes the thing named <paramref name="name"/>.</summary>
    /// <param name="name">What the room calls the thing: an exit's or an entry point's name.</param>
    private static string ThingNamed(string name) => $"{RoomBuilder.Things}.{name}";

    /// <summary>The failure <paramref name="mistakes"/> are: the first that is of what a mod gives, for the player to be told of it, with all of them behind it; or else all of them.</summary>
    /// <param name="mistakes">Everything found wrong, at least one, in the order found.</param>
    /// <param name="content">The files, which know which mod gave what stands at a place in one.</param>
    /// <returns>The exception to throw.</returns>
    private static Exception Unfit(List<Mistake> mistakes, ContentLibrary content)
    {
        var all = new InvalidOperationException("The world's rooms do not fit together:\n" + string.Join("\n", mistakes.Select(mistake => mistake.Problem)));
        return mistakes.SelectMany(mistake => mistake.Places.Select(place => content.Wrong(place.File, place.At, mistake.Problem, all)))
            .FirstOrDefault(wrong => wrong.InMod is not null) as Exception ?? all;
    }

    /// <summary>The cells the room of the scene <paramref name="room"/> takes as authored, and their size in its pixels.</summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    private (IReadOnlyList<Vector2I> Cells, Vector2I CellSize) Shape(string room) =>
        _shapes.TryGetValue(room, out (IReadOnlyList<Vector2I> Cells, Vector2I CellSize) shape)
            ? shape
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>The indexes made so far, by the content they were made from and the list of rooms.</summary>
    private static readonly ConditionalWeakTable<ContentLibrary, Dictionary<string, WorldIndex>> Made = [];

    /// <summary>An index read from an assets tree's own files alone: the rooms' and the definitions'.</summary>
    private sealed record OwnIndex(IReadOnlyList<string> Rooms, IReadOnlyList<string> Definitions, WorldIndex Index);

    /// <summary>The indexes made so far from the tree's own files alone, by the tree.</summary>
    private static readonly ConditionalWeakTable<AssetTree, List<OwnIndex>> OwnMade = [];
}
