using Engine.Actors.Components;
using Engine.Content;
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
[ModOverridable]
public partial class Pickup : Node2D, IRoomEntity, IHoldsPlace, Core.ISoundSource, Engine.Looks.IDrawnByLook, IHasModCode
{
    /// <summary>A pickup holds one of the room's places for what the enemies launch and leave.</summary>
    bool IHoldsPlace.HoldsPlace => true;

    /// <summary>What it gives and how it looks, set as it is made (<see cref="Of"/>).</summary>
    private PickupType? _type;

    /// <summary>The room it lies in; null until it has entered one.</summary>
    private Room? _room;

    /// <summary>
    /// Its id (#5936): 32 bits, the same in every game played with the same mods, so that one game can name it to another. The low
    /// 16 bits are the thing placed in the world it is, or was made from in play; the high 16 which thing made from that it is, 0
    /// for the placed thing itself. -1 while it is in no room, or one of no world.
    /// </summary>
    public virtual long Id => _room?.IdOf(this) ?? WorldIds.None;

    /// <summary>The updates left before its time runs out.</summary>
    private Countdown _left;

    /// <summary>What steps the timeline it is shown by; null for one shown by a lone picture or by none.</summary>
    private TimelinePlayer? _timeline;

    /// <summary>What draws it; null until it is in a room, and for a type that shows nothing.</summary>
    private ActorVisual? _visual;

    /// <summary>Makes it a pickup of <paramref name="type"/> lying centred on <paramref name="at"/>. Called once, before it is spawned into its room.</summary>
    /// <param name="type">What it gives, how long it lies and how it looks.</param>
    /// <param name="at">Its middle, in the room.</param>
    internal virtual void LieAs(PickupType type, PixelPosition at) => (_type, Position) = (type, at);

    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null ? null : (_room.Content, Type.Code);

    /// <inheritdoc/>
    public override void _ExitTree() => (this as IModded)?.LetGoOfCode();

    /// <summary>How many more updates the pickup lies before it is gone.</summary>
    public virtual int UpdatesLeft => _left.Remaining;

    /// <summary>The pickup's type.</summary>
    public virtual PickupType Type => _type ?? throw new InvalidOperationException("The pickup has no type.");

    /// <summary>Where its middle is, exactly.</summary>
    public new virtual PixelPosition Position { get; set; }

    /// <summary>The pixels the pickup covers, in the room.</summary>
    public virtual PixelRect Area => PixelRect.Around(Position.X.Whole, Position.Y.Whole, Type.Size / 2, Type.Size / 2);

    /// <summary>Takes its place in a room: it begins to count down its time, and shows its first picture.</summary>
    /// <param name="room">The room it enters, which it is a child of already.</param>
    public virtual void EnterRoom(Room room)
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
        // A pickup whose pictures flash by a map shines by it, lighting nothing (#3999): a weapon
        // pickup, on the updates it flashes. The map is a pickup's own (FlashMap), so that a pickup may show the picture
        // of something that shines by its own map all the time, as a rocket fired does, without that being taken
        // for its flash (#5535).
        AddChild(new Components.SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = FlashMap, Strength = 0 });

        // One that shows the picture of what the player fires or lays shines as that does, by that picture's own maps,
        // lighting nothing.
        AddChild(new Components.SurfaceEmission { Name = "ShotShine", GlowsByMap = true, Map = "shine", Strength = 0 });
        AddChild(new Components.SurfaceEmission { Name = "ShotGlow", GlowsByMap = true, FollowsColours = true, Strength = 0 });
        if (_timeline is not null)
            _visual.Show(_timeline.Current);

        // It is drawn by a look that gives draw_pickup, where one does (#5311).
        room.JoinDrawn(this, LookName);
    }

    /// <summary>What a look draws it by: the same name, <c>pickup</c>, for every drop.</summary>
    /// <remarks>Every drop's is the same, <c>pickup</c>.</remarks>
    public virtual string LookName => "pickup";

    /// <summary>Whether its picture is shown, not made clear for a look drawn in its place.</summary>
    private bool _showsOwn = true;

    /// <summary>Whether its picture is shown, rather than made clear while a look draws in its place (#5311): one a look draws so the game's own looks pass over.</summary>
    internal virtual bool ShowsOwnPicture => _showsOwn;

    /// <summary>Its picture is shown, or made clear, as the look that draws in its place has it (#5311).</summary>
    /// <param name="shown">True to show it; false to make it clear while the look draws in its place.</param>
    public virtual void ShowOwn(bool shown)
    {
        if (_showsOwn == shown)
            return;
        _showsOwn = shown;
        _visual?.Tint(shown ? Colors.White : new Color(1, 1, 1, 0));
    }

    /// <summary>What a look sees of it, once asked.</summary>
    private Engine.Looks.SeenPickup? _seen;

    /// <summary>What a look sees of it.</summary>
    public virtual object Seen => _seen ??= new Engine.Looks.SeenPickup(this);

    /// <summary>
    /// The picture it shows now, by its name as it is shown: one laid from a piece of another thing's picture, turned, by the
    /// name of what is laid, so that what draws it by this name draws what is seen (#5535). Empty while it shows none: for
    /// a look drawn in its place.
    /// </summary>
    internal virtual string ShownPicture => _visual is { ShownPicture: not null } visual ? visual.ShownName : "";

    /// <summary>Where the picture it shows now lies in the room, in whole pixels, as it is drawn; none while it shows none: for a look drawn in its place.</summary>
    internal virtual PixelRect? ShownPictureRect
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
    internal virtual Engine.Looks.SeenPicture? ShownSeen => _visual is { } visual && _room is { } room ? Engine.Looks.SeenPicture.Of(visual, room) : null;

    /// <summary>Whether the picture it shows now is its flash, a picture with a map to flash by: for a look drawn in its place.</summary>
    internal virtual bool ShowsFlash => _visual?.ShownMap(FlashMap) is not null;

    /// <summary>The name of the map beside a picture that a pickup flashes by: <c>name.flash.png</c> beside <c>name.png</c>.</summary>
    public const string FlashMap = "flash";

    /// <summary>
    /// Tells the room's looks that it was left in the room (#5311), by <paramref name="from"/>, the enemy it came from as they
    /// see it, where one did. Asked only where they are told what happens (<see cref="Room.TellsLooks"/>).
    /// </summary>
    /// <param name="room">The room it was left in, whose looks are told.</param>
    /// <param name="from">The enemy it came from; null for a drop of anything else.</param>
    internal virtual void TellMade(Room room, Engine.Looks.SeenEnemy? from) =>
        room.Signal(Engine.Looks.LookSignals.DropMade, Middle, new Engine.Looks.DropFacts((Engine.Looks.SeenPickup)Seen, from));

    /// <summary>Gives the pickup to the player now, as something that reaches out for it does.</summary>
    public virtual void Collect()
    {
        Room room = _room ?? throw new InvalidOperationException("The pickup is not in a room.");
        if (room.IsLeaving(this))
            return;
        Type.GiveTo(room.Player.Inventory);
        if (room.TellsLooks)
            room.Signal(Engine.Looks.LookSignals.DropTaken, Middle, LookFacts);

        if (Type.Sound.Length > 0)
            room.Sounds.Request(Type.Sound, channel: "pickups", from: this);
        room.HoldPlaceOf(this, Position);
    }

    /// <summary>
    /// Plays one update: the pickup ages first, and is gone on the update its time ends, touched or not; otherwise it
    /// is collected if the player touches it.
    /// </summary>
    [ModName("take_turn")]
    internal virtual void Step()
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
    protected virtual PixelPosition Middle
    {
        get
        {
            PixelRect area = Area;
            return PixelPosition.FromWhole(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }
    }

    /// <summary>It as a look is told of it as it is taken or runs out (#5311): what of the room it takes up and the colours of the pictures it shows, as they are now.</summary>
    protected virtual Engine.Looks.ThingFacts LookFacts => new(Engine.Looks.LookRect.Of(Area), Engine.Looks.LookColour.OfShown(EntityNode.ChildrenOf<ActorVisual>(this)));

    /// <summary>Puts its node where it is, so that it is drawn there.</summary>
    public virtual void ShowPosition() => EntityNode.Show(this, Position);
}
