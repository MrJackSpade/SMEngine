using Engine.Actors.Components;
using Engine.Content;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// What a destroyed enemy leaves where it died. The timeline of its death plays; what the enemy drops appears when
/// the timeline says, or as it ends; and the enemy that takes its place, if one does, comes once the drop is gone.
/// Unlike an effect it is part of play: it decides the drop, and it places what it scatters by the gameplay random
/// generator.
/// </summary>
/// <remarks>
/// Its timeline's cues: "sound:" and a sound's name asks for that sound. "drop" leaves the drop, after which the
/// remains show nothing. "scatter:", the data file of an effect's timeline, ":" and a reach in pixels leaves that
/// effect near by, as far as the reach to either side and above or below. One number is drawn for each: its lowest
/// digits settle how far across and its second eight how far down. The reach is a power of two.
/// <code>
/// { "steps": [ { "updates": 8, "cues": ["scatter:effects/small_explosion.json:16", "sound:enemy_small_explosion"] },
///              { "updates": 1, "cues": ["drop"] } ] }
/// </code>
/// Remains whose death is played from a data file are drawn by a look that gives <c>draw_</c> and that file's name, as
/// <c>draw_enemy_death_small</c> for <c>effects/enemy_death_small.json</c> (#5311). Whether their pictures are shown is theirs
/// alone to write: made clear while a look draws in their place, or while the game shows the death another way, crumbling to
/// dust (<see cref="CrumbleHides"/>).
/// </remarks>
public partial class Remains : Node2D, IRoomEntity, IHoldsPlace, Core.ISoundSource, Engine.Looks.IDrawnByLook
{
    /// <summary>The remains of the destroyed hold one of the room's places for what the enemies launch and leave.</summary>
    bool IHoldsPlace.HoldsPlace => true;

    /// <summary>The death they play, given as they are made (<see cref="Of"/>).</summary>
    private FrameTimeline? _timeline;

    /// <summary>What steps the death; null until they are in a room.</summary>
    private TimelinePlayer? _player;

    /// <summary>What draws them; null until they are in a room.</summary>
    private ActorVisual? _visual;

    /// <summary>The room they lie in; null until they have entered one.</summary>
    private Room? _room;

    /// <summary>What is rolled for the drop.</summary>
    private DropTable _drops = DropTable.Nothing;

    /// <summary>What takes the destroyed thing's place, held here until the drop is left; null where nothing does.</summary>
    private Node2D? _replacement;

    /// <summary>How many updates after the drop is gone the replacement joins the room.</summary>
    private int _replacementUpdates;

    /// <summary>Whether the drop has been rolled for, after which they show nothing.</summary>
    private bool _dropped;

    /// <summary>
    /// The remains of something destroyed at <paramref name="at"/>, whose death plays <paramref name="timeline"/> and
    /// which drops from <paramref name="drops"/>.
    /// </summary>
    /// <param name="timeline">The death's timeline, whose cues they act on.</param>
    /// <param name="at">Where in the room they lie, and where the drop is left.</param>
    /// <param name="drops">What is rolled as the drop is due.</param>
    public static Remains Of(FrameTimeline timeline, PixelPosition at, DropTable drops)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(drops);
        return new Remains { _timeline = timeline, _drops = drops, Position = at, Name = "Remains" };
    }

    /// <summary>
    /// Gives the remains what takes the destroyed thing's place: it joins the room <paramref name="updates"/> updates
    /// after the drop is gone, or after the death has played when nothing is dropped.
    /// </summary>
    /// <param name="replacement">What takes the place, in no room yet; it is freed with the remains if the room is left first.</param>
    /// <param name="updates">The pause before it joins the room, 0 or more.</param>
    public void ReplaceWith(Node2D replacement, int updates)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        _replacement = replacement;
        _replacementUpdates = updates;
    }

    /// <inheritdoc/>
    public new PixelPosition Position { get; set; }

    /// <inheritdoc/>
    public void EnterRoom(Room room)
    {
        _room = room;
        ZIndex = RoomDepth.Launched;
        FrameTimeline timeline = _timeline ?? throw new InvalidOperationException("The remains have no timeline.");
        _player = new TimelinePlayer(timeline);
        _visual = new ActorVisual();
        AddChild(_visual);
        _visual.Bind(room.Content);
        _visual.Show(_player.Current);

        // One whose death is played from a data file is drawn by a look of that file's name where one gives it (#5311).
        if (timeline.File.Length > 0)
            room.JoinDrawn(this, timeline.File);
    }

    /// <inheritdoc/>
    /// <remarks>Remains' is their death's data file's name, as <c>enemy_death_small</c> for <c>effects/enemy_death_small.json</c>; none for one made in code.</remarks>
    public string LookName => Path.GetFileNameWithoutExtension(_timeline?.File ?? "");

    /// <summary>Whether their pictures are shown, not made clear for a look drawn in their place.</summary>
    private bool _showsOwn = true;

    /// <summary>Whether the game shows their death another way, crumbling to dust, so their pictures are made clear.</summary>
    private bool _crumbles;

    /// <summary>Whether their pictures are shown, rather than made clear while a look draws in their place (#5311): remains a look draws so the game's own looks pass over.</summary>
    internal bool ShowsOwnPicture => _showsOwn;

    /// <summary>Whether the game shows their death crumbling to dust in their place (<see cref="CrumbleHides"/>): for a look, which sees it.</summary>
    internal bool Crumbles => _crumbles;

    /// <summary>Their pictures are shown, or made clear, as the look that draws in their place has it (#5311).</summary>
    /// <param name="shown">True to show them; false to make them clear while the look draws in their place.</param>
    public void ShowOwn(bool shown)
    {
        if (_showsOwn == shown)
            return;
        _showsOwn = shown;
        Tint();
    }

    /// <summary>
    /// Whether the game shows their death another way, crumbling to dust, in place of their pictures, which are made clear while
    /// it does; with the effects in depth switched off, it does not.
    /// </summary>
    /// <param name="hides">Whether the crumbling is drawn in their place now.</param>
    internal void CrumbleHides(bool hides)
    {
        if (_crumbles == hides)
            return;
        _crumbles = hides;
        Tint();
    }

    /// <summary>Their pictures shown where neither a look nor a crumbling shows the death in their place, and made clear where either does.</summary>
    private void Tint() => _visual?.Tint(_showsOwn && !_crumbles ? Colors.White : new Color(1, 1, 1, 0));

    /// <summary>What a look sees of them, once asked.</summary>
    private Engine.Looks.SeenRemains? _seen;

    /// <inheritdoc/>
    public object Seen => _seen ??= new Engine.Looks.SeenRemains(this);

    /// <summary>The middle of the picture they show now, in the room, mirrored as the picture is; their own place where they show none: for a look drawn in their place.</summary>
    internal (double X, double Y) ShownMiddle => _visual is { ShownPicture: not null } visual
        ? (Position.X.ToNumber() + visual.ShownMiddle.X, Position.Y.ToNumber() + visual.ShownMiddle.Y)
        : (Position.X.ToNumber(), Position.Y.ToNumber());

    /// <summary>Plays one update of the death; as it ends, the drop appears and the remains are gone.</summary>
    internal void Step()
    {
        Room room = _room ?? throw new InvalidOperationException("The remains are not in a room.");
        TimelinePlayer player = _player ?? throw new InvalidOperationException("The remains are not in a room.");
        foreach (string cue in player.Step())
        {
            if (cue.StartsWith("sound:", StringComparison.Ordinal))
                room.Sounds.Request(cue["sound:".Length..], channel: "enemies", from: this);
            else if (cue == "drop")
                LeaveDrop(room);
            else if (cue.StartsWith("scatter:", StringComparison.Ordinal))
                Scatter(room, cue["scatter:".Length..]);
            else
                throw new InvalidOperationException($"The timeline of a death gives the cue \"{cue}\", which a death does not know.");
        }

        if (!player.IsOver)
        {
            if (!_dropped)
                _visual?.Show(player.Shown);
            return;
        }

        LeaveDrop(room);
        if (!room.IsLeaving(this))
            room.Remove(this);
    }

    /// <summary>Leaves the drop, once, and hands what takes the destroyed thing's place to the room.</summary>
    /// <param name="room">The room they lie in.</param>
    private void LeaveDrop(Room room)
    {
        if (_dropped)
            return;
        _dropped = true;
        _visual?.Show("");

        // The drop is rolled wherever the remains lie, and the pickup takes the place they held. Remains the game
        // says leave no drop have rolled for nothing.
        PickupType? drop = Pickups.Roll(room, _drops);
        Pickup? pickup = null;
        // The enemy they came from, where the room's looks were told its death, forgotten by them now (#5311).
        Engine.Looks.SeenEnemy? leftBy = room.Looks?.LeftBy(this);
        if (drop is not null && room.Definition.RemainsLeaveDrop(room, this))
        {
            pickup = Pickups.Of(drop, Position);
            room.SpawnInPlaceOf(this, pickup);
            if (room.TellsLooks)
                pickup.TellMade(room, leftBy);
        }
        else
        {
            // Remains that leave nothing go on holding their place for the pause of a spent drop.
            room.HoldPlaceOf(this, Position);
        }

        if (_replacement is { } replacement)
        {
            _replacement = null;
            room.SpawnLater(replacement, pickup is null ? [] : [pickup], _replacementUpdates, from: this);
        }
    }

    /// <summary>Leaves an effect near by, as a "scatter:" cue asks.</summary>
    /// <param name="room">The room they lie in, whose session's random numbers place the effect.</param>
    /// <param name="asked">What follows "scatter:" in the cue: the effect's data file, a colon, and the reach in pixels, a power of two up to 128.</param>
    private void Scatter(Room room, string asked)
    {
        int split = asked.LastIndexOf(':');
        if (split <= 0 || !int.TryParse(asked[(split + 1)..], out int reach) || reach < 1 || !int.IsPow2(reach))
            throw new InvalidOperationException($"The cue \"scatter:{asked}\" does not name an effect and a reach that is a power of two.");
        // Twice the reach is the width of the span it may land in; the digits that count it are one more than the reach's.
        int digits = int.Log2(reach) + 1;
        if (digits > 8)
            throw new InvalidOperationException($"The cue \"scatter:{asked}\" reaches further than one draw settles.");
        RandomDraw draw = room.Random.Draw();
        PixelPosition at = Position + PixelOffset.FromWhole(draw.Part(0, digits) - reach, draw.Part(8, digits) - reach);
        room.Spawn(Effect.Of(FrameTimeline.Read(room.Content, asked[..split]), at));
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // What was to take the destroyed thing's place goes with the remains when the room is left first.
        if (_replacement is { } unused && IsInstanceValid(unused))
            unused.Free();
        _replacement = null;
    }

    /// <inheritdoc/>
    public void ShowPosition() => EntityNode.Show(this, Position);
}
