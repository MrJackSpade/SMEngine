namespace Engine.World;

/// <summary>
/// How the world of one game is put together: where each exit leads, what lies at each place an item lies, and where
/// each room lies on the maps (<see cref="PlaceOf"/>). It is
/// a fixed fact of a game, the same for the whole of it: a game's file keeps it, and play asks it, never the rooms'
/// scenes, which are the template it was made from. The authored world (<see cref="WorldIndex.Authored"/>) is one
/// layout; any other is made from the index (<see cref="WorldIndex.Laid"/>), which checks it covers the whole world.
/// A world whose rooms all lie on one map, its areas parts of it rather than maps apart, says where each area's map lies
/// on the whole (<see cref="JoinedAt"/>, #4928); and one whose rooms do not all take the cells of the map their scenes give
/// them says which they take (<see cref="Shapes"/>, #4956); what stands at its exits may be the layout's too (<see cref="Heads"/>),
/// and where a player arriving through one is held across their screen (<see cref="ArrivalClamps"/>, #5242). A world laid out
/// anew may set its game objectives (<see cref="Objectives"/>) and an escape of its own (<see cref="Escape"/>): play reads them
/// here, never what made the layout.
/// </summary>
public sealed class WorldLayout
{
    /// <summary>Where every exit of the world leads; null for nowhere (<see cref="Leads"/>).</summary>
    private readonly IReadOnlyDictionary<ExitRef, ExitRef?> _leads;

    /// <summary>The item type file at every place an item lies, by the name the place is remembered by (<see cref="Items"/>).</summary>
    private readonly IReadOnlyDictionary<string, string> _items;

    /// <summary>Where every room lies on the maps, by its scene (<see cref="Places"/>).</summary>
    private readonly IReadOnlyDictionary<string, RoomPlace> _places;

    /// <summary>How far each area joined in one map is moved there, in map cells, by the area (<see cref="JoinedAt"/>).</summary>
    private readonly IReadOnlyDictionary<string, Godot.Vector2I> _joinedAt;

    /// <summary>The cells of the rooms that take others than authored, by their scenes (<see cref="Shapes"/>).</summary>
    private readonly IReadOnlyDictionary<string, IReadOnlyList<Godot.Vector2I>> _shapes;

    /// <summary>What stands at the exits where it is not the scene's own (<see cref="Heads"/>).</summary>
    private readonly IReadOnlyDictionary<ExitRef, ExitHead> _heads;

    /// <summary>Where across their screen an arriving player is held, for the exits that hold them (<see cref="ArrivalClamps"/>).</summary>
    private readonly IReadOnlyDictionary<ExitRef, ArrivalClamp> _clamps;

    /// <summary>The game's objectives, in their order (<see cref="Objectives"/>).</summary>
    private readonly IReadOnlyList<LayoutObjective> _objectives;

    /// <summary>A layout of what the world's index has checked covers the whole world (<see cref="WorldIndex"/>, which alone makes one); what it is given is kept, not copied.</summary>
    /// <param name="leads">Where every exit leads; null for one that leads nowhere.</param>
    /// <param name="items">The item type file at every place an item lies, by the name the place is remembered by.</param>
    /// <param name="places">Where every room lies on the maps, by its scene.</param>
    /// <param name="joinedAt">How far each area joined in one map is moved there, by the area; empty for areas with maps apart.</param>
    /// <param name="shapes">The cells of the rooms that take others than authored, by their scenes.</param>
    /// <param name="heads">What stands at the exits where it is not the scene's own.</param>
    /// <param name="clamps">Where an arriving player is held across their screen, for the exits that hold them.</param>
    /// <param name="objectives">The game's objectives, in their order; empty for none.</param>
    /// <param name="escape">The world's own escape; null for the game's.</param>
    /// <param name="isAuthored">Whether it is the world as its rooms' files give it.</param>
    internal WorldLayout(
        IReadOnlyDictionary<ExitRef, ExitRef?> leads, IReadOnlyDictionary<string, string> items, IReadOnlyDictionary<string, RoomPlace> places,
        IReadOnlyDictionary<string, Godot.Vector2I> joinedAt, IReadOnlyDictionary<string, IReadOnlyList<Godot.Vector2I>> shapes,
        IReadOnlyDictionary<ExitRef, ExitHead> heads, IReadOnlyDictionary<ExitRef, ArrivalClamp> clamps, IReadOnlyList<LayoutObjective> objectives,
        IReadOnlyDictionary<string, string> added, bool isAuthored)
    {
        (_leads, _items, _places, _joinedAt, _shapes, _heads, _clamps, _objectives, Added, IsAuthored) =
            (leads, items, places, joinedAt, shapes, heads, clamps, objectives, added, isAuthored);
    }

    /// <summary>Whether this is the world as its scenes give it.</summary>
    public bool IsAuthored { get; }

    /// <summary>Where every exit leads, by the exit: null for one that leads nowhere.</summary>
    public IReadOnlyDictionary<ExitRef, ExitRef?> Leads => _leads;

    /// <summary>The item type file at every place an item lies, by the name the place is remembered by.</summary>
    public IReadOnlyDictionary<string, string> Items => _items;

    /// <summary>Where every room lies on the maps, by its scene.</summary>
    public IReadOnlyDictionary<string, RoomPlace> Places => _places;

    /// <summary>
    /// Where each area joined in one map of the world lies on it, by the area: how far its own map's cells are moved there
    /// (#4928). Empty for a world whose areas each have a map apart, as the authored world's do.
    /// </summary>
    public IReadOnlyDictionary<string, Godot.Vector2I> JoinedAt => _joinedAt;

    /// <summary>
    /// The cells of the map each room takes, from its top-left one, by its scene, where they are not those its scene gives
    /// it (<see cref="WorldIndex.ShapeOf(string, IReadOnlyDictionary{string, IReadOnlyList{Godot.Vector2I}})"/>): a map laid
    /// with other rooms beside a room than the authored one may have no place for a cell it draws of the way to those (#4956).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<Godot.Vector2I>> Shapes => _shapes;

    /// <summary>What stands at each exit where it is not what its room's scene puts there, by the exit (#4956).</summary>
    public IReadOnlyDictionary<ExitRef, ExitHead> Heads => _heads;

    /// <summary>
    /// The range a player's place across their screen is held into as they arrive through each exit that holds it, by the
    /// exit (<see cref="ArrivalClamp"/>, #5242); the authored world holds none.
    /// </summary>
    public IReadOnlyDictionary<ExitRef, ArrivalClamp> ArrivalClamps => _clamps;

    /// <summary>The objectives of its game, in their order (<see cref="LayoutObjective"/>, #5242); none for a world that sets none, as the authored one.</summary>
    public IReadOnlyList<LayoutObjective> Objectives => _objectives;

    /// <summary>
    /// What the game adds to a layout of its own, each by a name the game gives it and written as the game writes it: the
    /// engine keeps them with the layout, saves them with it, and reads none of them. None for the authored world.
    /// </summary>
    public IReadOnlyDictionary<string, string> Added { get; }

    /// <summary>Whether every objective is done in <paramref name="progress"/>: so it is where there are none.</summary>
    /// <param name="progress">The game's remembered facts, asked for the one each objective is done by.</param>
    public bool ObjectivesDone(Core.Progress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return _objectives.All(objective => progress.Has(objective.Done));
    }

    /// <summary>
    /// Where the room of the scene <paramref name="room"/> lies on the maps: the area whose map draws it, whose
    /// explored cells it marks and whose map station reveals it, and the cell of its top-left corner there.
    /// </summary>
    /// <param name="room">The name the world knows the room by, its file's path.</param>
    /// <exception cref="InvalidOperationException">The world has no such room.</exception>
    public RoomPlace PlaceOf(string room) =>
        _places.TryGetValue(room, out RoomPlace place)
            ? place
            : throw new InvalidOperationException($"The world has no room \"{room}\".");

    /// <summary>The exit <paramref name="from"/> leads to; null when it leads nowhere.</summary>
    /// <param name="from">The exit the player leaves by, by its room's scene and its name there.</param>
    /// <exception cref="InvalidOperationException">The world has no such exit.</exception>
    public ExitRef? LeadsTo(ExitRef from) =>
        _leads.TryGetValue(from, out ExitRef? to)
            ? to
            : throw new InvalidOperationException($"The world has no exit {from}.");

    /// <summary>The item type file of what lies at the place remembered as <paramref name="location"/>.</summary>
    /// <param name="location">The name progress remembers the taking of whatever lies there by, one of the whole world's.</param>
    /// <exception cref="InvalidOperationException">No item lies at a place of that name.</exception>
    public string ItemAt(string location) =>
        _items.TryGetValue(location, out string? type)
            ? type
            : throw new InvalidOperationException($"No item of the world lies at a place remembered as \"{location}\".");
}
