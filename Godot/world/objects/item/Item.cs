using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A permanent upgrade lying in a room. It grants its item type once, when the player touches it
/// (<see cref="Player.Reaches"/>: by their body, or by a move of it tried into the item that something beside the item
/// stopped short), in a state that touches what lies in blocks (<see cref="PlayerState.TouchesWhatLiesInBlocks"/>),
/// records that in progress, and asks for its message. An item is just an item: one held in a shell has a barrier around it, and one
/// hidden in the wall is behind a block, and in both cases it cannot be seen or touched until what covers it is gone.
/// While it lies there the block it lies in is a wall to what a way out of the room is a wall to
/// (<see cref="CollisionWorld.HoldBlock"/>): an item's block is solid to every enemy, and only the
/// player passes into it. It is so until the player takes the item.
/// <para>
/// Its pickup ends as its message closes, on the update it was touched: until then it is shown where it lies. Then
/// it tells what it has to tell, shows nothing for one update, and leaves the room on the next, keeping its place
/// in the room until it does.
/// </para>
/// </summary>
[ModOverridable]
public partial class Item : RoomObject, IFinishesAfterMessages, IStruckWithBlocks
{
    /// <summary>How far its pickup has gone since the room was set up; none before it is in a room, where it lies.</summary>
    private StateMachine<Item>? _stage;

    /// <summary>Whether it lies in the room, covered or not, and has not been collected.</summary>
    internal virtual bool LiesUntaken => _stage is null || _stage.Current is Lying;

    /// <summary>Something of the room told as its pickup ends; nothing when it names nothing.</summary>
    [Export]
    public virtual NodePath Tells { get; set; } = new();

    /// <summary>What <see cref="Tells"/> is told.</summary>
    [Export]
    public virtual string TellsWhat { get; set; } = "";

    /// <summary>
    /// The data file of the item type authored here: the template of the world's layout, which play asks what lies here
    /// (<see cref="WorldLayout.ItemAt"/>).
    /// </summary>
    [Export(PropertyHint.File)]
    public virtual string TypeFile { get; set; } = "";

    /// <summary>Its width and height, in pixels; it is centred on where it stands.</summary>
    [Export]
    public virtual Vector2I Size { get; set; } = new(16, 16);

    /// <summary>What it is, by the world's layout and not by <see cref="TypeFile"/>; null before it enters its room.</summary>
    private ItemType? _type;

    /// <summary>The block it holds while it lies in the room; none once it is taken.</summary>
    private PixelRect? _held;

    /// <summary>The item's type.</summary>
    public virtual ItemType Type => _type ?? throw new InvalidOperationException($"The item \"{Name}\" is not in a room.");

    /// <summary>The pixels the item covers, in the room.</summary>
    public virtual PixelRect Area => PixelRect.Around(Position.X.Whole, Position.Y.Whole, Size.X / 2, Size.Y / 2);

    /// <summary>
    /// Whether something covers the item, so that it can be neither seen nor touched: terrain, or a barrier that
    /// stands over it and has not finished opening, however passable the barrier is as it opens.
    /// </summary>
    public virtual bool IsCovered => Room.Terrain.IsSolidIn(Area, SlopeTreatment.Wall)
        || Room.Objects.OfType<ICover>().Any(cover => !cover.HasOpened && cover.Covers(Area));

    /// <summary>
    /// Whether it lies in a shell: a barrier's solid part stands over it, opened or not, as it does over an item held
    /// in a container and over no item in the open or hidden in scenery. It is collected as its type has
    /// one so held (<see cref="ItemType.InShell"/>).
    /// </summary>
    public virtual bool LiesInShell => Room.Objects.OfType<ICover>().Any(cover => cover.Covers(Area));

    /// <summary>
    /// Whether <paramref name="hit"/>, striking the room's blocks in <paramref name="square"/>, strikes it as it strikes the
    /// block it lies in: it lies there untaken and uncovered, the square overlaps it at all, and its type is struck by a
    /// kind the hit carries (<see cref="ItemType.StruckBy"/>).
    /// </summary>
    /// <param name="hit">What strikes, of which only the kinds count.</param>
    /// <param name="square">Where it strikes, in the room's pixels.</param>
    /// <returns>Whether it is struck.</returns>
    public virtual bool IsStruckBy(Hit hit, PixelRect square)
    {
        ArgumentNullException.ThrowIfNull(hit);
        return LiesUntaken && Area.Overlaps(square) && !IsCovered && hit.CarriesAny(Type.StruckBy);
    }

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        if (RememberedAs.Length == 0)
            throw new InvalidOperationException($"The item \"{Name}\" has no name to be remembered by; every item needs one.");
        // What lies here is the world's layout's to say: the type authored here is its template.
        _type = ItemType.Read(Room.Content, Room.Layout.ItemAt(RememberedAs));
        _stage = new StateMachine<Item>(this, new Lying());
        if (IsRemembered)
        {
            Room.MarkGone(Name);
            Room.Remove(this);
            return;
        }

        if ((_type.Picture.Length > 0 || _type.Timeline.Length > 0) && !EntityNode.ChildrenOf<ActorVisual>(this).Any())
        {
            var visual = new ActorVisual { Name = "Visual", Picture = _type.Picture, PictureOffset = new Vector2I(-Size.X / 2, -Size.Y / 2) };
            AddChild(visual);
            visual.Bind(Room.Content);
            // An item whose pictures have emission maps glows by them and lights the room about it
            // (#3999); one whose pictures have maps to shine by shines, lighting nothing (#4272).
            AddChild(new Actors.Components.SurfaceEmission { Name = "Glow", GlowsByMap = true });
            AddChild(new Actors.Components.SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });
            // Every item glows faintly all over, but for those, as an enemy does (#4403).
            Actors.Components.SurfaceEmission.AddFaintTo(visual, Room.Definition.ItemGlow);
        }

        if (_type.Timeline.Length > 0)
            ShowLook(FrameTimeline.Read(Room.Content, _type.Timeline));
        else
            ShowNoLook();
        _held = Area;
        Room.Collision.HoldBlock(Area);
    }

    /// <summary>
    /// Each update they touch it as it lies uncovered, the touch takes one of the room's object places for one turn,
    /// and is lost with none free: while the room's objects are held still, players see items passed through fill them,
    /// and one passed through with all of them held never come to them (#4108).
    /// </summary>
    protected override void OnMeetPlayer()
    {
        if (_stage?.Current is Lying lying && !IsCovered && Room.Player.State.TouchesWhatLiesInBlocks && Room.Player.Reaches(Area)
            && Room.ObjectPlaces.TakeForOneTurn())
            lying.BeTouched();
    }

    /// <inheritdoc/>
    protected override void OnStep() => _stage?.Step();

    /// <summary>It lies in the room, covered or not, and has not been collected.</summary>
    private sealed class Lying : State<Item>
    {
        /// <summary>
        /// Whether the player has touched it, uncovered, as it lay: it is collected on its next turn, wherever they are by
        /// then.
        /// </summary>
        private bool _touched;

        /// <summary>Whether something covered it on its turn before, so that its timeline begins again as it is uncovered.</summary>
        private bool _wasCovered;

        /// <summary>Has the player's touch of it be acted on, on its next turn.</summary>
        public void BeTouched() => _touched = true;

        /// <inheritdoc/>
        public override State<Item> Step(Item owner)
        {
            Room room = owner.Room;
            bool covered = owner.IsCovered;

            // Uncovered, it starts its looks again from the first, which shows on that update.
            if (owner.ShownLook is { } look && _wasCovered && !covered)
                owner.ShowLook(look.Timeline);
            else
                owner.StepLookWithNoCues();
            _wasCovered = covered;
            foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(owner))
                visual.SetShown(!covered);

            if (covered || !_touched)
                return this;
            _touched = false;

            ItemType type = owner.Type;
            Inventory inventory = room.Player.Inventory;
            if (type.GrantsEquipment.Length > 0)
                room.Player.CollectEquipment(type.GrantsEquipment);
            foreach (string equipment in type.SwitchesOff)
            {
                if (inventory.Owns(equipment))
                    inventory.Switch(equipment, false);
            }

            if (type.Expands.Length > 0)
            {
                inventory.Expand(type.Expands, type.ExpandsBy);
                if (type.Fills)
                    inventory.Fill(type.Expands);
                else
                    inventory.Add(type.Expands, type.Adds);
            }

            owner.Remember();
            room.MarkGone(owner.Name);
            room.MarkItemTaken();
            if (owner._held is { } block)
            {
                room.Collision.LetBlockGo(block);
                owner._held = null;
            }

            // The block it lay in, broken to reach it, starts its regrowth over where its type says so.
            room.Terrain.TakeFrom(owner.Area);

            // The game says how it is heard and how long its message holds, from its type as it lies.
            ItemAnnouncement announced =
                room.Definition.AnnouncesItem(room.Session, owner.LiesInShell ? type.InShell : type);
            if (!room.Player.AnnouncesItemLater(owner, announced))
            {
                string message = type.Message;
                if (type.FirstMessage.Length > 0 && !room.Progress.Has(type.FirstTakenFact))
                {
                    // The first of its type says more, once.
                    message = type.FirstMessage;
                    room.Progress.Record(type.FirstTakenFact);
                }

                announced.Announce(room.Session, message, from: owner);
            }

            room.Player.OnItemCollected(owner);
            if (room.AnswersMoments)
                room.Happens(RoomMoments.ItemCollected, owner.RememberedAs, owner.TypeFile);

            // It waits for its message from here on, before the room is asked to say when that has been read.
            StateMachine<Item> stage = owner._stage!;
            stage.ChangeTo(new AwaitingMessage());
            room.FinishAfterMessages(owner);
            return stage.Current;
        }
    }

    /// <summary>It has been granted and remembered, and is shown where it lies until its message has been shown.</summary>
    private sealed class AwaitingMessage : State<Item>
    {
        /// <inheritdoc/>
        public override State<Item> Step(Item owner) => this;
    }

    /// <summary>Its pickup has ended: it shows nothing, and leaves the room on its next turn, giving up its place in the room with that.</summary>
    private sealed class Taken : State<Item>
    {
        /// <inheritdoc/>
        public override State<Item> Step(Item owner)
        {
            Room room = owner.Room;
            if (room.TellsLooks)
            {
                PixelRect area = owner.Area;
                room.Signal(Engine.Looks.LookSignals.ItemTaken, PixelPosition.FromWhole(area.Left + area.Width / 2, area.Top + area.Height / 2),
                    new Engine.Looks.ThingFacts(Engine.Looks.LookRect.Of(area), Engine.Looks.LookColour.OfShown(EntityNode.ChildrenOf<ActorVisual>(owner))));
            }

            room.Remove(owner);
            return this;
        }
    }

    /// <summary>Ends its pickup, once every message shown for it has been read.</summary>
    public virtual void FinishAfterMessages()
    {
        foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
            visual.SetShown(false);
        Room.Player.OnItemPickupEnded();
        if (!Tells.IsEmpty)
            this.Tell(Tells, TellsWhat);

        _stage?.ChangeTo(new Taken());
    }
}
