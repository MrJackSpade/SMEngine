using Engine.Actors.Components;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// A short-lived visual: an explosion, dust, a splash. It plays its timeline and is gone. It does not collide, deal
/// damage, change anything in play or draw on the gameplay random generator; if it did any of those it would be a
/// projectile or an enemy. A cue of its timeline that is "sound:" and a sound's name asks for that sound; one that
/// is "drift:" and two numbers, pixels across and down an update, makes that its velocity from then on.
/// </summary>
public partial class Effect : Node2D, IRoomEntity, IHoldsPlace, Ui.IRecoloured, Core.ISoundSource, Engine.Looks.IDrawnByLook
{
    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<Shared.ColourSwap> swaps) => _visual?.Recolour(source, swaps);

    /// <inheritdoc/>
    public bool ShowsPicturesIn(string place) => _visual?.ShowsPicturesIn(place) ?? false;

    /// <summary>What it plays, given as it is made (<see cref="Of"/>).</summary>
    private FrameTimeline? _timeline;

    /// <summary>What steps its timeline; null until it is in a room.</summary>
    private TimelinePlayer? _player;

    /// <summary>What draws its picture; null until it is in a room.</summary>
    private ActorVisual? _visual;

    /// <summary>The room it plays in; null until it has entered one.</summary>
    private Room? _room;

    /// <summary>The effect's velocity, for one that drifts or falls.</summary>
    public PixelVelocity Velocity { get; private set; }

    /// <summary>Where each picture's top-left corner lies from the effect's place, in pixels.</summary>
    public Vector2I PictureOffset { get; set; }

    /// <summary>
    /// Whether it holds one of the room's places for what its enemies launch and leave for as long as it plays, as
    /// dust or a sparkle that one of them throws off does where a game counts those: with no place free it is not
    /// made. It is still only looked at. Left in a free place, it plays its first update on its first turn in the order
    /// of the places, as what holds one does: on the update it is left if its place's turn is still to come, and
    /// otherwise on the next. Left in the place of something that leaves it (<see cref="World.Room.SpawnInPlaceOf"/>),
    /// it goes on from that thing, and plays its first update as it is left.
    /// </summary>
    public bool HoldsPlace { get; private init; }

    /// <summary>An effect playing <paramref name="timeline"/> once at <paramref name="at"/>.</summary>
    /// <param name="timeline">What it plays.</param>
    /// <param name="at">Where it is.</param>
    /// <param name="holdsPlace">Whether it holds one of the room's places for what its enemies launch and leave.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    /// <param name="staysWithin">The side of the square from the view's corner it must lie in to go on (<see cref="StaysWithin"/>); null for none.</param>
    public static Effect Of(FrameTimeline timeline, PixelPosition at, bool holdsPlace = false, Standing? standing = null, int? staysWithin = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        if (staysWithin is <= 0)
            throw new ArgumentOutOfRangeException(nameof(staysWithin), staysWithin, "The square an effect must lie in has no side.");
        return new Effect { _timeline = timeline, Position = at, Name = "Effect", HoldsPlace = holdsPlace, Standing = standing, StaysWithin = staysWithin };
    }

    /// <summary>
    /// A piece thrown off something at <paramref name="at"/> with <paramref name="velocity"/>, playing
    /// <paramref name="timeline"/> as it flies as <paramref name="flight"/> says: falling, slowing, spinning, and gone
    /// when its flight or its timeline is over. It is only looked at, as every effect is.
    /// </summary>
    /// <param name="timeline">What it plays; one that loops for a piece that lasts as long as its flight.</param>
    /// <param name="at">Where it is thrown from.</param>
    /// <param name="velocity">The speed it is thrown with.</param>
    /// <param name="flight">How it flies.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    public static Effect Thrown(FrameTimeline timeline, PixelPosition at, PixelVelocity velocity, Flight flight, Standing? standing = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentOutOfRangeException.ThrowIfNegative(flight.LastsUpdates);
        return new Effect { _timeline = timeline, Position = at, Name = "Effect", Standing = standing, Velocity = velocity, Flight = flight };
    }

    /// <summary>
    /// A piece that flies as <see cref="Thrown"/>'s does, but only when whoever left it says (<see cref="Fly"/>): for one whose
    /// mover takes its turn at another point of the update than the effects do. On its own turn it plays its timeline and
    /// nothing else. It may hold one of the room's places.
    /// </summary>
    /// <param name="timeline">What it shows.</param>
    /// <param name="at">Where it starts.</param>
    /// <param name="velocity">Its speed as it is left.</param>
    /// <param name="flight">How it flies.</param>
    /// <param name="holdsPlace">Whether it holds one of the room's places for what enemies launch.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    /// <param name="staysWithin">How far past the view it may lie before it is removed; null for wherever it is.</param>
    public static Effect Carried(FrameTimeline timeline, PixelPosition at, PixelVelocity velocity, Flight flight,
        bool holdsPlace = false, Standing? standing = null, int? staysWithin = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(flight.LastsUpdates);
        ArgumentNullException.ThrowIfNull(timeline);
        if (staysWithin is <= 0)
            throw new ArgumentOutOfRangeException(nameof(staysWithin), staysWithin, "The square an effect must lie in has no side.");
        return new Effect
        {
            _timeline = timeline, Position = at, Name = "Effect", HoldsPlace = holdsPlace, Standing = standing, StaysWithin = staysWithin,
            Velocity = velocity, Flight = flight, _carried = true,
        };
    }

    /// <summary>Whether it flies only when whoever left it says (<see cref="Carried"/>).</summary>
    private bool _carried;

    /// <summary>
    /// Moves a carried piece one update: by its velocity, which its flight then changes, its picture turned by the flight's spin.
    /// </summary>
    /// <returns>True on the move that is its flight's last, where the flight lasts a set number of updates.</returns>
    /// <exception cref="InvalidOperationException">It was not made by <see cref="Carried"/>.</exception>
    public bool Fly()
    {
        if (!_carried || Flight is not { } flight)
            throw new InvalidOperationException("Only a piece made to be carried is flown by whoever left it.");
        Position += Velocity.OverOneUpdate;
        Velocity = flight.After(Velocity);
        _flown++;
        if (_visual is not null)
            _visual.RotationDegrees += flight.SpinDegrees;
        return flight.LastsUpdates > 0 && _flown > flight.LastsUpdates;
    }

    /// <summary>
    /// Throws a set of pieces off <paramref name="at"/> into <paramref name="room"/>, one for each of
    /// <paramref name="velocities"/> in the order given, each as <see cref="Thrown"/> makes one. Returns the pieces.
    /// </summary>
    public static IReadOnlyList<Effect> ThrowAll(
        Room room, FrameTimeline timeline, PixelPosition at, IEnumerable<PixelVelocity> velocities, Flight flight, Standing? standing = null)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(velocities);
        var pieces = new List<Effect>();
        foreach (PixelVelocity velocity in velocities)
        {
            Effect piece = Thrown(timeline, at, velocity, flight, standing);
            room.Spawn(piece);
            pieces.Add(piece);
        }

        return pieces;
    }

    /// <summary>How it flies, for a piece thrown off something (<see cref="Thrown"/>); null for one that only drifts at its velocity.</summary>
    public Flight? Flight { get; private init; }

    /// <summary>How many updates a thrown piece has flown.</summary>
    private int _flown;

    /// <summary>
    /// The side, in pixels, of the square from the view's corner that it must lie in to go on. On any update of its
    /// own that finds its place left of or above the view's corner, or this far or further right of or below it, it
    /// is gone at once, the first such update among them, and a place it held is free. Null for one that plays where
    /// it is whatever the view shows.
    /// </summary>
    public int? StaysWithin { get; private init; }

    /// <summary>
    /// Where it stands against the player among the room's depths; null for where what is launched and left lies
    /// (<see cref="RoomDepth.Launched"/>).
    /// </summary>
    public Standing? Standing { get; private init; }

    /// <summary>
    /// Something that shows nothing for <paramref name="updates"/> updates at <paramref name="at"/> and holds one of
    /// the room's places for what its enemies launch and leave meanwhile: what a spent drop leaves in its place.
    /// </summary>
    /// <param name="at">Where in the room it is.</param>
    /// <param name="updates">How many updates it holds the place for, at least 1.</param>
    public static Effect HoldingPlace(PixelPosition at, int updates) =>
        Of(new FrameTimeline([new TimelineStep("", updates, [])], null), at, holdsPlace: true);

    /// <summary>
    /// Something that shows nothing at <paramref name="at"/> and holds one of the room's places for what its enemies
    /// launch and leave until whoever made it takes it out of the room: the place a part of an enemy or a fitting of
    /// the room holds where a game counts those among them. With no place free it is not made
    /// (<see cref="World.Room.Spawn(Node2D, IRoomEntity)"/> says so), and what it stands for goes without.
    /// </summary>
    /// <param name="at">Where in the room it is.</param>
    public static Effect HoldingPlace(PixelPosition at) =>
        Of(new FrameTimeline([new TimelineStep("", 1, [])], 0), at, holdsPlace: true);

    /// <summary>
    /// Holds a place at <paramref name="at"/> as <see cref="HoldingPlace(PixelPosition)"/> does, and on each of its
    /// turns among the places does <paramref name="onTurn"/> first: for something of the game's that acts on the turn
    /// its place takes, as a turret that is an effect but takes its turns among the enemies' shots goes on its own
    /// turn, after the enemies have had theirs. One that takes itself out of the room so has nothing more of its turn.
    /// </summary>
    /// <param name="at">Where in the room it is.</param>
    /// <param name="onTurn">What is done first on each of its turns.</param>
    public static Effect HoldingPlace(PixelPosition at, Action onTurn)
    {
        ArgumentNullException.ThrowIfNull(onTurn);
        Effect holder = HoldingPlace(at);
        holder._onTurn = onTurn;
        return holder;
    }

    /// <summary>What it does first on each of its turns, for a place held for something that acts then; none for any other.</summary>
    private Action? _onTurn;

    /// <inheritdoc/>
    public new PixelPosition Position { get; set; }

    /// <summary>
    /// Gives its picture a faint glow as strong as <paramref name="glow"/> (<see cref="SurfaceEmission.AddFaintTo"/>):
    /// for one that shows a creature, which glows as an enemy does (<see cref="Core.GameDefinition.EnemyGlow"/>), so it
    /// can be made out in the dark: the brood a boss sends out (#4601). Given once it is in the room.
    /// </summary>
    /// <param name="glow">The glow's strength at the picture's brightest, as a share of its own light.</param>
    /// <exception cref="InvalidOperationException">It is not in a room yet.</exception>
    public void GlowFaintly(float glow) =>
        SurfaceEmission.AddFaintTo(_visual ?? throw new InvalidOperationException("An effect glows faintly only once it is in a room."), glow);

    /// <inheritdoc/>
    public void EnterRoom(Room room)
    {
        _room = room;
        ZIndex = Standing is { } standing ? RoomDepth.Of(standing) : RoomDepth.Launched;
        FrameTimeline timeline = _timeline ?? throw new InvalidOperationException("The effect has no timeline.");
        _player = new TimelinePlayer(timeline);
        _visual = new ActorVisual { Name = "Visual", PictureOffset = PictureOffset };
        AddChild(_visual);
        _visual.Bind(room.Content);

        // It glows, and lights the room about it, by its pictures' emission maps where they have them, or shines
        // lighting nothing by their maps to shine by, as what an enemy launches does: a boss's breath (#4282).
        // A picture with neither shows as it is.
        AddChild(new SurfaceEmission { Name = "Glow", GlowsByMap = true, ShinesPast = true });
        AddChild(new SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });

        // Being left is the first update of its first picture, what comes with that picture coming now, for one that
        // holds no place and one that goes on from what held its place: its next turn is on the next update, though the
        // effects take theirs after it was left on this one. One left in a free place plays it on its first turn among the places.
        if (!HoldsPlace || room.TakesOverPlace(this))
        {
            Play(room, _player);
            _leftOn = room.Session.UpdateNumber;
        }
        _visual.Show(_player.Shown);

        // One played from a data file is drawn by a look of that file's name where one gives it (#5311).
        if (timeline.File.Length > 0)
            room.JoinDrawn(this, timeline.File);
    }

    /// <inheritdoc/>
    /// <remarks>An effect's is its timeline's data file's name, as <c>big_dust_cloud</c> for <c>effects/big_dust_cloud.json</c>; none for one made in code.</remarks>
    public string LookName => Path.GetFileNameWithoutExtension(_timeline?.File ?? "");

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
    private Engine.Looks.SeenEffect? _seen;

    /// <inheritdoc/>
    public object Seen => _seen ??= new Engine.Looks.SeenEffect(this);

    /// <summary>
    /// The middle of the picture it shows now, in the room, mirrored and turned as the picture is; its own place where it shows none:
    /// for a look drawn in its place.
    /// </summary>
    internal (double X, double Y) ShownMiddle => _visual is { } visual
        ? (Position.X.ToNumber() + visual.TurnedMiddle.X, Position.Y.ToNumber() + visual.TurnedMiddle.Y)
        : (Position.X.ToNumber(), Position.Y.ToNumber());

    /// <summary>The colours of the picture it shows now, the most used first; none where it shows none: for a look drawn in its place.</summary>
    internal IReadOnlyList<Engine.Looks.LookColour> ShownColours => _visual is { } visual ? Engine.Looks.LookColour.OfShown([visual]) : [];

    /// <summary>The picture it shows now as a look is handed it (#5311), fixed as it is now; none while it shows none, or before it is in a room.</summary>
    internal Engine.Looks.SeenPicture? ShownSeen => _visual is { } visual && _room is { } room ? Engine.Looks.SeenPicture.Of(visual, room) : null;

    /// <summary>Which step of its timeline it shows now, counted from nought: for a look drawn in its place.</summary>
    /// <summary>The update it was left on and played its first update of, as it came; null for one not yet played.</summary>
    private long? _leftOn;

    internal int ShownStep => (_player ?? throw new InvalidOperationException("The effect is not in a room.")).StepIndex;

    /// <summary>
    /// Plays one update of the effect's timeline. One whose timeline does not loop is gone on the update after its
    /// last picture's last, showing nothing then.
    /// </summary>
    internal void Step()
    {
        Room room = _room ?? throw new InvalidOperationException("The effect is not in a room.");
        TimelinePlayer player = _player ?? throw new InvalidOperationException("The effect is not in a room.");
        if (_leftOn == room.Session.UpdateNumber)
            return;
        if (_onTurn is { } onTurn)
        {
            onTurn();
            if (room.IsLeaving(this))
                return;
        }

        if (!_carried)
            Position += Velocity.OverOneUpdate;
        bool flightOver = false;
        if (!_carried && Flight is { } flight)
        {
            // A thrown piece's speed changes once it has moved, and is felt from the next update.
            Velocity = flight.After(Velocity);
            _flown++;
            if (_visual is not null)
                _visual.RotationDegrees += flight.SpinDegrees;
            flightOver = flight.LastsUpdates > 0 && _flown > flight.LastsUpdates;
        }

        if (player.IsOver || flightOver || LiesOutsideItsSquare(room))
        {
            room.Remove(this);
            return;
        }

        Play(room, player);
        _visual?.Show(player.Shown);
    }

    /// <summary>Whether it is one that must lie in a square of the view to go on (<see cref="StaysWithin"/>), and lies outside it.</summary>
    /// <param name="room">The room it is in, whose camera gives the view's corner.</param>
    private bool LiesOutsideItsSquare(Room room)
    {
        if (StaysWithin is not { } side)
            return false;
        Camera camera = room.Camera;
        int across = Position.X.Whole - camera.Left, down = Position.Y.Whole - camera.Top;
        return across < 0 || across >= side || down < 0 || down >= side;
    }

    /// <summary>Moves its timeline on an update and acts on the cues reached.</summary>
    /// <param name="room">The room it is in, whose session its sounds are asked of.</param>
    /// <param name="player">What steps its timeline.</param>
    private void Play(Room room, TimelinePlayer player)
    {
        foreach (string cue in player.Step())
        {
            if (cue.StartsWith("sound:", StringComparison.Ordinal))
                room.Sounds.Request(cue["sound:".Length..], channel: "effects", from: this);
            else if (cue.StartsWith("drift:", StringComparison.Ordinal))
                Velocity = DriftOf(cue);
            else if (cue != "drop")
                throw Cue.Unknown(cue, "An effect");

            // "drop" is where what dies leaves what it drops (Remains). Its death played only to be looked at drops nothing.
        }
    }

    /// <summary>Reads the velocity a "drift:" cue names.</summary>
    /// <param name="cue">The whole cue: "drift:" and two numbers with a colon between, pixels across and down an update.</param>
    private static PixelVelocity DriftOf(string cue)
    {
        string[] parts = cue.Split(':');
        System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
        if (parts.Length != 3 || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, plain, out double across)
            || !double.TryParse(parts[2], System.Globalization.NumberStyles.Float, plain, out double down))
            throw new InvalidOperationException($"An effect's timeline has the cue \"{cue}\", which is not \"drift:\" and two numbers.");
        return new PixelVelocity(Pixels.FromNumber(across), Pixels.FromNumber(down));
    }

    /// <inheritdoc/>
    public void ShowPosition() => EntityNode.Show(this, Position);
}
