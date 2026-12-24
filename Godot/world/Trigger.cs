using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// A region that tells one thing to do one thing when the player enters it, optionally only while a condition holds.
/// One can instead fire as the room is entered at a named entry point. It holds no logic of its own. The player's
/// coming into it is a moment of the room (<see cref="RoomMoments.TriggerEntered"/>, #5386), and one placed for that
/// alone names no target. One can instead be used: it fires each time the player, standing in it, presses the action
/// it names (<see cref="UsedBy"/>), which is how a thing in a room is used by a press. And what one starts may be a
/// conversation, in place of or beside what it tells (<see cref="Says"/>).
/// </summary>
[Tool]
public partial class Trigger : Node2D, IPlaced
{
    /// <summary>The region's width and height, in pixels; its top-left is where this node stands.</summary>
    [Export]
    public Vector2I Size { get; set; } = new(16, 16);

    /// <summary>The thing told; none for a trigger placed only for the moment of the player's coming into it.</summary>
    [Export]
    public NodePath Target { get; set; } = new();

    /// <summary>What it is told to do.</summary>
    [Export]
    public string What { get; set; } = "";

    /// <summary>
    /// Whether it is the player's own place, their middle, that must come inside the region, and not any part of their
    /// body: for something set off by where the player is.
    /// </summary>
    [Export]
    public bool MeetsMiddle { get; set; }

    /// <summary>The condition that must hold for the trigger to fire; null when it always may.</summary>
    [Export]
    public Condition? OnlyWhen { get; set; }

    /// <summary>
    /// Whether it fires on every update the player touches it, and not once, the first time they come into it: for
    /// what must go on holding while the player stays, as a change of the view's limits that another may undo. Such a
    /// one is touched by a move of the player's body tried into it (<see cref="Actors.Player.MovesReached"/>), by the
    /// player's own place lying in it, or by the reach of a state that has one of its own.
    /// </summary>
    [Export]
    public bool WhileTouched { get; set; }

    /// <summary>
    /// Whether what it tells, on each update it fires, is done by a room object it raises then, which takes one of the
    /// room's object places for one turn (<see cref="RoomObjectPlaces"/>): with none free it tells nothing on that
    /// update, and while the room's objects are held still what it tells waits until they are let go. The triggers of
    /// one region that do raise one between them on an update, which tells everything its region changes: for a game
    /// whose triggers do nothing once players have filled the places (#4108).
    /// </summary>
    [Export]
    public bool ActsByRoomObject { get; set; }

    /// <summary>
    /// The entry point of the room whose use fires it, once, as the room is set up: when everything of the room is
    /// in it and before its first view is settled, so that what it tells holds from the room's first picture, as
    /// something a door does to the room it leads into does. Empty for a trigger the player walks into.
    /// </summary>
    [Export]
    public string AtEntry { get; set; } = "";

    /// <summary>
    /// The action whose press uses it, by name: it then fires on every update the player presses that action while in
    /// the region, on the ground and in control, and its condition holds, and never for their coming in. Which action
    /// that is is the game's to say: one of its own, or one of the engine's, as up. The press is the player's too, and
    /// does whatever else it does. Empty for a trigger the player walks into.
    /// </summary>
    [Export]
    public string UsedBy { get; set; } = "";

    /// <summary>
    /// The conversation it starts as it fires, by its data file in the assets tree (<see cref="Core.ConversationMode"/>);
    /// empty for none. Over a character in the room, and used by a press, it is how the player talks to them.
    /// </summary>
    [Export]
    public string Says { get; set; } = "";

    /// <inheritdoc/>
    [Export]
    public Condition? PresentWhen { get; set; }

    /// <summary>Whether the player was inside the region in the update before: for one that fires while touched, whether they touched it and its condition held.</summary>
    private bool _playerWasInside;

    /// <summary>Whether it has fired since the room was set up.</summary>
    private bool _fired;

    /// <summary>Whether it fired while the room's objects were held still, so that what it tells waits for them.</summary>
    private bool _firedWhileHeld;

    /// <summary>The region of the room the trigger covers.</summary>
    public PixelRect Area => Region.Of(this, Size);

    /// <summary>Puts the trigger in its starting state.</summary>
    internal void Setup()
    {
        _playerWasInside = false;
        _fired = false;
        _firedWhileHeld = false;
    }

    /// <summary>
    /// Fires for the entry point the room was entered by, if it is one that does and it may. Returns whether it fired.
    /// </summary>
    /// <param name="room">The room just entered, which knows the entry point used and is asked the trigger's condition.</param>
    internal bool FireOnArrival(Room room)
    {
        if (AtEntry.Length == 0 || room.Entry?.EntryPoint != AtEntry || (OnlyWhen is not null && !OnlyWhen.IsTrue(room)))
            return false;
        Fire(room);
        return true;
    }

    /// <summary>
    /// Fires if the trigger may and the player has come into the region for the first time; or, for one that fires
    /// while touched, if the player touches it on this update. <paramref name="raised"/> holds, for this update's pass
    /// over the room's triggers, whether each region whose triggers act by a room object found a place for it.
    /// </summary>
    /// <param name="room">The room being played, asked for its player, its terrain and what of it is held still.</param>
    /// <param name="playerBody">What the player's state has reach the triggers: their body, or a reach of the state's own.</param>
    /// <param name="raised">Empty as the room's pass over its triggers begins, and filled by them as it goes.</param>
    internal void Step(Room room, PixelRect playerBody, Dictionary<PixelRect, bool> raised)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(raised);

        // One that fires for an entry point has fired, or not, as the room was set up.
        if (AtEntry.Length > 0)
            return;

        // What it told while the room's objects were held still is done once they are let go.
        if (_firedWhileHeld && !room.HoldsStill(Stopped.Objects))
        {
            _firedWhileHeld = false;
            Fire(room);
        }

        Actors.Player player = room.Player;
        bool middleInside = Area.Contains(player.Position.X.Whole, player.Position.Y.Whole);
        if (UsedBy.Length > 0)
        {
            // One used by a press fires for the press alone, as often as it is pressed.
            bool at = (MeetsMiddle ? middleInside : Area.Overlaps(playerBody)) && player.State.InControl && player.IsOnGround;
            if (!at || !player.Input.WasPressed(new Input.GameAction(UsedBy)) || (OnlyWhen is not null && !OnlyWhen.IsTrue(room)))
                return;
            FireByRoomObject(room, raised);
            if (room.AnswersMoments)
                room.Happens(RoomMoments.TriggerUsed, Name.ToString());
            return;
        }

        if (WhileTouched)
        {
            // A state that gives the triggers a reach of its own, not the body, touches by that reach alone; in any
            // other the player touches by their own place and by the moves of their body.
            // Open tiles that continue a tile of its area are met as that tile (TileDefinition.Continues).
            bool touched = playerBody != player.BodyRect
                ? Area.Overlaps(playerBody) || room.Terrain.ContinuingInto(Area).Any(cell => cell.Overlaps(playerBody))
                : middleInside || player.MovesReached(Area) || room.Terrain.ContinuingInto(Area).Any(cell
                    => cell.Contains(player.Position.X.Whole, player.Position.Y.Whole) || player.MovesReached(cell));
            bool holds = touched && (OnlyWhen is null || OnlyWhen.IsTrue(room));
            if (holds)
                FireByRoomObject(room, raised);
            bool came = holds && !_playerWasInside;
            _playerWasInside = holds;
            if (came)
                TellOfEntering(room);
            return;
        }

        bool inside = MeetsMiddle ? middleInside : Area.Overlaps(playerBody);
        bool entered = inside && !_playerWasInside;
        _playerWasInside = inside;
        if (!entered || (_fired && !room.AnswersMoments) || (OnlyWhen is not null && !OnlyWhen.IsTrue(room)))
            return;
        if (!_fired)
            FireByRoomObject(room, raised);
        TellOfEntering(room);
    }

    /// <summary>Has the room know the player has come into the region, where anything there answers moments.</summary>
    /// <param name="room">The room being played.</param>
    private void TellOfEntering(Room room)
    {
        if (room.AnswersMoments)
            room.Happens(RoomMoments.TriggerEntered, Name.ToString());
    }

    /// <summary>
    /// Fires, by the room object its region raises on this update if it acts by one (<see cref="ActsByRoomObject"/>):
    /// not at all when that found no place, and only once the room's objects are let go while they are held still.
    /// </summary>
    /// <param name="room">The room whose object places one is taken from, and whose objects may be held still.</param>
    /// <param name="raised">Whether each region already asked for on this update found a place, which its other triggers go by.</param>
    private void FireByRoomObject(Room room, Dictionary<PixelRect, bool> raised)
    {
        if (ActsByRoomObject)
        {
            if (!raised.TryGetValue(Area, out bool placed))
            {
                placed = room.ObjectPlaces.TakeForOneTurn();
                raised[Area] = placed;
            }

            if (!placed)
                return;
            if (room.HoldsStill(Stopped.Objects))
            {
                _firedWhileHeld = true;
                return;
            }
        }

        Fire(room);
    }

    /// <summary>Starts its conversation, where it has one, and tells its target what it has to tell, where it names one.</summary>
    /// <param name="room">The room being played, whose session is asked for the conversation.</param>
    private void Fire(Room room)
    {
        _fired = true;
        if (Says.Length > 0)
            room.Session.RequestConversation(Says);
        if (Target.IsEmpty)
            return;
        Node target = GetNodeOrNull(Target)
            ?? throw new InvalidOperationException($"The trigger \"{Name}\" names no target that exists.");
        if (target is not ITriggerTarget told)
            throw new InvalidOperationException($"The trigger \"{Name}\" targets \"{target.Name}\", which cannot be told to do anything.");
        told.Triggered(What);
    }

    /// <inheritdoc/>
    public override void _Draw() => Region.DrawInEditor(this, Size, Colors.Cyan);
}
