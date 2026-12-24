using Engine.Actors.Components;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// A temporary drop lying in a room. It gives itself to the player when they touch it, and is gone when its time runs
/// out; taken or run out, the place it held is held a pause longer (<see cref="Room.HoldPlaceOf"/>). It records nothing in progress; a permanent upgrade is an item, not a pickup.
/// </summary>
[ModKind("pickup")]
public partial class Pickup : Node2D, IRoomEntity, Core.ISoundSource, Engine.Looks.IDrawnByLook
{
    /// <summary>What it gives and how it looks, set as it is made (<see cref="Of"/>).</summary>
    private PickupType? _type;

    /// <summary>The room it lies in; null until it has entered one.</summary>
    private Room? _room;

    /// <summary>The updates left before its time runs out.</summary>
    private Countdown _left;

    /// <summary>What steps the timeline it is shown by; null for one shown by a lone picture or by none.</summary>
    private TimelinePlayer? _timeline;

    /// <summary>What draws it; null until it is in a room, and for a type that shows nothing.</summary>
    private ActorVisual? _visual;

    /// <summary>A pickup of <paramref name="type"/> lying centred on <paramref name="at"/>.</summary>
    /// <param name="type">What it gives, how long it lies and how it looks.</param>
    /// <param name="at">Its middle, in the room.</param>
    public static Pickup Of(PickupType type, PixelPosition at)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new Pickup { _type = type, Position = at, Name = "Pickup" };
    }

    /// <summary>How many more updates the pickup lies before it is gone.</summary>
    public int UpdatesLeft => _left.Remaining;

    /// <summary>The pickup's type.</summary>
    public PickupType Type => _type ?? throw new InvalidOperationException("The pickup has no type.");

    /// <summary>Where its middle is, exactly.</summary>
    [ForMods(Settable = true)]
    public new PixelPosition Position { get; set; }

    /// <summary>The pixels the pickup covers, in the room.</summary>
    public PixelRect Area => PixelRect.Around(Position.X.Whole, Position.Y.Whole, Type.Size / 2, Type.Size / 2);

    /// <inheritdoc/>
    public void EnterRoom(Room room)
    {
        _room = room;

        // A pickup lies in front of every tile of the room, the ones in front of the room's things too: nothing of
        // the room hides what is there to be taken.
        ZIndex = RoomDepth.InFrontOfRoom;
        _left = Countdown.Of(Type.LastsUpdates);
        string picture = Type.Picture;
        if (Type.Timeline.Length > 0)
        {
            _timeline = new TimelinePlayer(FrameTimeline.Read(room.Content, Type.Timeline));
            picture = _timeline.Current.Picture;
        }

        if (picture.Length == 0 && _timeline is null)
            return;
        // A lone picture is centred on the pickup; a timeline's pictures lie where the timeline puts them.
        _visual = new ActorVisual { Name = "Visual", Picture = picture };
        if (_timeline is null)
            _visual.PictureOffset = new Vector2I(-Type.Size / 2, -Type.Size / 2);
        AddChild(_visual);
        _visual.Bind(room.Content);
        // A pickup whose pictures flash by a map shines by it, lighting nothing (the experiment of #3999): a weapon
        // pickup, on the updates it flashes. The map is a pickup's own (FlashMap), so that a pickup may show the picture
        // of something that shines by its own map all the time, as a rocket fired does, without shining with it
        // (#5535).
        AddChild(new Components.SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = FlashMap, Strength = 0 });
        if (_timeline is not null)
            _visual.Show(_timeline.Current);

        // It is drawn by a look that gives draw_pickup, where one does (#5311).
        room.JoinDrawn(this, LookName);
    }

    /// <inheritdoc/>
    /// <remarks>Every drop's is the same, <c>pickup</c>.</remarks>
    public string LookName => "pickup";

    /// <summary>Whether its picture is shown, not made clear for a look drawn in its place.</summary>
    private bool _showsOwn = true;

    /// <summary>Whether its picture is shown, rather than made clear while a look draws in its place (#5311): one a look draws so the game's own looks pass over.</summary>
    internal bool ShowsOwnPicture => _showsOwn;

    /// <summary>Its picture is shown, or made clear, as the look that draws in its place has it (#5311).</summary>
    /// <param name="shown">True to show it; false to make it clear while the look draws in its place.</param>
    public void ShowOwn(bool shown)
    {
        if (_showsOwn == shown)
            return;
        _showsOwn = shown;
        _visual?.Tint(shown ? Colors.White : new Color(1, 1, 1, 0));
    }

    /// <summary>What a look sees of it, once asked.</summary>
    private Engine.Looks.SeenPickup? _seen;

    /// <inheritdoc/>
    public object Seen => _seen ??= new Engine.Looks.SeenPickup(this);

    /// <summary>
    /// The picture it shows now, by its name as it is shown: one laid from a piece of another thing's picture, turned, by the
    /// name of what is laid, so that what draws it by this name draws what is seen (#5535). Empty while it shows none: for
    /// a look drawn in its place.
    /// </summary>
    internal string ShownPicture => _visual is { ShownPicture: not null } visual ? visual.ShownName : "";

    /// <summary>Where the picture it shows now lies in the room, in whole pixels, as it is drawn; none while it shows none: for a look drawn in its place.</summary>
    internal PixelRect? ShownPictureRect
    {
        get
        {
            if (_visual is not { ShownPicture: { } picture } visual)
                return null;
            Vector2I offset = visual.ShownOffset;
            var size = (Vector2I)picture.GetSize();
            return new PixelRect(Position.X.Whole + offset.X, Position.Y.Whole + offset.Y, size.X, size.Y);
        }
    }

    /// <summary>The picture it shows now, as a look is handed one, fixed as it is now; none while it shows none: for a look drawn in its place.</summary>
    internal Engine.Looks.SeenPicture? ShownSeen => _visual is { } visual && _room is { } room ? Engine.Looks.SeenPicture.Of(visual, room) : null;

    /// <summary>Whether the picture it shows now is its flash, a picture with a map to flash by: for a look drawn in its place.</summary>
    internal bool ShowsFlash => _visual?.ShownMap(FlashMap) is not null;

    /// <summary>The name of the map beside a picture that a pickup flashes by: <c>name.flash.png</c> beside <c>name.png</c>.</summary>
    public const string FlashMap = "flash";

    /// <summary>
    /// Rolls <paramref name="table"/> for the player of <paramref name="room"/> and leaves what it gives at
    /// <paramref name="at"/>, as <paramref name="from"/> leaves it where an enemy does. Returns the pickup left, if any.
    /// </summary>
    /// <param name="room">The room it is left in; with none of its places free, nothing is rolled or left.</param>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    /// <param name="at">Where its middle lies in the room.</param>
    /// <param name="from">The enemy that leaves it, which only the room's looks are told of; null where none does.</param>
    public static Pickup? Dropped(Room room, DropTable table, PixelPosition at, Enemy? from = null)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(table);

        // With no place free for it the drop is not made, and not rolled either.
        if (!room.HasFreePlace)
            return null;
        PickupType? drop = Roll(room, table);
        if (drop is null)
        {
            // A drop that comes to nothing still holds the place found for it, for the pause of a spent drop.
            if (room.Session.Definition.SpentDropUpdates > 0)
                room.Spawn(Effect.HoldingPlace(at, room.Session.Definition.SpentDropUpdates));
            return null;
        }

        Pickup pickup = Of(drop, at);
        if (room.Spawn(pickup) && room.TellsLooks)
            pickup.TellMade(room, from is null ? null : room.Looks!.SeenOf(from));
        return pickup;
    }

    /// <summary>
    /// Tells the room's looks that it was left in the room (#5311), by <paramref name="from"/>, the enemy it came from as they
    /// see it, where one did. Asked only where they are told what happens (<see cref="Room.TellsLooks"/>).
    /// </summary>
    /// <param name="room">The room it was left in, whose looks are told.</param>
    /// <param name="from">The enemy it came from; null for a drop of anything else.</param>
    internal void TellMade(Room room, Engine.Looks.SeenEnemy? from) =>
        room.Signal(Engine.Looks.LookSignals.DropMade, Middle, new Engine.Looks.DropFacts((Engine.Looks.SeenPickup)Seen, from));

    /// <summary>
    /// Rolls <paramref name="table"/> for the player of <paramref name="room"/>: the drop it gives, as the game leaves
    /// it (<see cref="Engine.Core.GameDefinition.DropLeft"/>), or none for a roll of nothing.
    /// </summary>
    /// <param name="room">The room, whose session's random numbers are drawn and whose player's needs are gone by.</param>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    public static PickupType? Roll(Room room, DropTable table)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(table);
        Inventory inventory = room.Player.Inventory;
        string? drop = table.Roll(room.Session.Random, inventory, file => PickupType.Read(room.Content, file).IsUsefulTo(inventory),
            room.Session.Definition.PlayRules.DropRollOfNoneDrawnAgain);
        return drop is null ? null : room.Session.Definition.DropLeft(room.Session, PickupType.Read(room.Content, drop));
    }

    /// <summary>Gives the pickup to the player now, as something that reaches out for it does.</summary>
    public void Collect()
    {
        Room room = _room ?? throw new InvalidOperationException("The pickup is not in a room.");
        if (room.IsLeaving(this))
            return;
        Type.GiveTo(room.Player.Inventory);
        if (room.TellsLooks)
            room.Signal(Engine.Looks.LookSignals.DropTaken, Middle, LookFacts);

        if (Type.Sound.Length > 0)
            room.Session.Sounds.Request(Type.Sound, channel: "pickups", from: this);
        room.HoldPlaceOf(this, Position);
    }

    /// <summary>
    /// Plays one update: the pickup ages first, and is gone on the update its time ends, touched or not; otherwise it
    /// is collected if the player touches it.
    /// </summary>
    internal void Step()
    {
        Room room = _room ?? throw new InvalidOperationException("The pickup is not in a room.");
        _left = _left.Stepped();
        if (_left.IsOver)
        {
            if (room.TellsLooks)
                room.Signal(Engine.Looks.LookSignals.DropRanOut, Middle, LookFacts);
            room.HoldPlaceOf(this, Position);
            return;
        }

        if (Area.Overlaps(room.Player.BodyRect))
        {
            Collect();
            return;
        }

        if (_timeline is not null)
        {
            _timeline.Step();
            _visual?.Show(_timeline.Shown);
        }
    }

    /// <summary>The middle of what of the room it takes up, where a look is told it was taken or ran out (#5311).</summary>
    private PixelPosition Middle
    {
        get
        {
            PixelRect area = Area;
            return PixelPosition.FromWhole(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }
    }

    /// <summary>It as a look is told of it as it is taken or runs out (#5311): what of the room it takes up and the colours of the pictures it shows, as they are now.</summary>
    private Engine.Looks.ThingFacts LookFacts => new(Engine.Looks.LookRect.Of(Area), Engine.Looks.LookColour.OfShown(EntityNode.ChildrenOf<ActorVisual>(this)));

    /// <inheritdoc/>
    public void ShowPosition() => EntityNode.Show(this, Position);
}
