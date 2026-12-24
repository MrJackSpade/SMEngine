using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Engine.World;

/// <summary>
/// One room of the game: a scene. It owns its terrain, everything placed in it, its collision, and the lists of what
/// is alive in it. It sets itself up when entered, steps everything in it in a fixed order, and forgets everything
/// when it is left; only facts recorded in progress survive. It holds no enemy's or object's behaviour.
/// </summary>
[ModKind("room")]
public partial class Room : Node2D
{
    /// <summary>
    /// The name of the area the room is in as authored; empty for a room on no map. Play reads where the world's layout
    /// puts the room (<see cref="Place"/>), of which this is the template.
    /// </summary>
    [Export]
    public string Area { get; set; } = "";

    /// <summary>The map cell of the room's top-left corner as authored, the template of <see cref="Place"/>'s.</summary>
    [Export]
    public Vector2I MapCell { get; set; }

    /// <summary>
    /// The cells of its area's map that are the room's own, from <see cref="MapCell"/>: those it is drawn in, which go
    /// with it wherever the world's layout puts it. Empty for a room on no map, or one whose every cell another room
    /// holds, as a room lying over another does.
    /// </summary>
    [Export]
    public Godot.Collections.Array<Vector2I> MapCells { get; set; } = [];

    /// <summary>The width and height of one map cell, in room pixels, of a room that says nothing of it: a screen of the room.</summary>
    internal static readonly Vector2I StandardMapCell = new(Camera.PlainScreen, Camera.PlainScreen);

    /// <summary>The width and height of one map cell, in room pixels.</summary>
    [Export]
    public Vector2I MapCellSize { get; set; } = StandardMapCell;

    /// <summary>The name the world knows the room by: its scene, or for a room made by code, its node's name.</summary>
    [ForMods("path")]
    public string Scene => SceneFilePath.Length > 0 ? SceneFilePath : Name.ToString();

    /// <summary>Where the world's layout puts the room on the maps (<see cref="WorldLayout.PlaceOf"/>).</summary>
    public RoomPlace Place => Session.Layout.PlaceOf(Scene);

    /// <summary>The room's versions, in order; the first whose condition holds is used. Empty for a room with one version.</summary>
    [Export]
    public Godot.Collections.Array<RoomVersion> Versions { get; set; } = [];

    /// <summary>What follows the moments of this room (<see cref="MomentRule"/>), each by its name, in order; after them come the rules of every room (<see cref="GameSession.Rules"/>).</summary>
    [Export]
    public Godot.Collections.Array<MomentRule> Rules { get; set; } = [];

    /// <summary>
    /// Plays each mod's own <c>step</c> (<see cref="Content.ContentLibrary.EventsFile"/>, #4798), given the room, in the order
    /// <see cref="Happens"/> calls a moment's functions in. With no mod's code for it, it costs one look.
    /// </summary>
    private void StepModsCode()
    {
        if (!ModsAnswerMoments)
            return;
        foreach (Mods.ModFunctionOf function in _eventFunctions!.Value.Steps)
            function.Call(function.Things.HandleOf(this));
    }

    /// <summary>
    /// Something has just happened in the room: what its rules, and then those of every room, say follows is done now,
    /// and then each mod's own function for the moment is called (<see cref="Content.ContentLibrary.EventsFile"/>, #5386),
    /// given the room and what the moment is by.
    /// </summary>
    /// <param name="moment">What has happened.</param>
    /// <param name="by">Who or what it is by, by each of the names a rule may name it by.</param>
    internal void Happens(Moment moment, params ReadOnlySpan<string> by)
    {
        foreach (MomentRule rule in _momentRules)
        {
            if (rule.On == moment.Name)
                rule.Answer(this, by);
        }

        if (!ModsAnswerMoments)
            return;
        if (!_eventFunctions!.Value.ByMoment.TryGetValue(moment.Name, out IReadOnlyList<Mods.ModFunctionOf>? functions))
            _eventFunctions.Value.ByMoment[moment.Name] = functions = Mods.ModFunctionOf.OfEvents(Content, "on_" + moment.Name);
        if (functions.Count == 0)
            return;
        string[] names = by.ToArray();
        foreach (Mods.ModFunctionOf function in functions)
            function.Call([function.Things.HandleOf(this), .. names.Select(Engine.Scripting.ModValue.Of)]);
    }

    /// <summary>Whether anything follows any moment here: what has none to name says nothing, as most rooms' cues have not.</summary>
    internal bool AnswersMoments => _momentRules.Length > 0 || ModsAnswerMoments;

    /// <summary>
    /// Whether a mod laid over the assets has code that answers moments or is stepped with the room, read again when what is
    /// laid has changed; the functions found are kept beside it.
    /// </summary>
    private bool ModsAnswerMoments
    {
        get
        {
            if (_eventFunctions is not { } kept || kept.Laying != Content.Layings)
                _eventFunctions = (Content.Layings, Content.LoadEventCode().Count > 0, Mods.ModFunctionOf.OfEvents(Content, "step"), []);
            return _eventFunctions.Value.Any;
        }
    }

    /// <summary>
    /// Whether any mod has code that answers moments or is stepped, each mod's <c>step</c>, and each moment's functions found
    /// so far by its name, with how many times what is laid had changed as they were read; null until first asked.
    /// </summary>
    private (int Laying, bool Any, IReadOnlyList<Mods.ModFunctionOf> Steps, Dictionary<string, IReadOnlyList<Mods.ModFunctionOf>> ByMoment)? _eventFunctions;

    /// <summary>The room's rules and then every room's, as the room was set up.</summary>
    private MomentRule[] _momentRules = [];

    /// <summary>
    /// How many updates a status lasts in this room, by the status's name, in place of what the hit that gave it says.
    /// A status not listed lasts as long as the hit says.
    /// </summary>
    [Export]
    public Godot.Collections.Dictionary<string, int> StatusUpdates { get; set; } = [];

    /// <summary>How many updates a status lasts in this room, when a hit says it lasts <paramref name="updates"/>.</summary>
    /// <param name="status">The status, by its name, as "frozen".</param>
    /// <param name="updates">How long the hit says it lasts, which stands where the room says nothing of the status.</param>
    public int StatusUpdatesFor(string status, int updates) => StatusUpdates.TryGetValue(status, out int inRoom) ? inRoom : updates;

    /// <summary>The session it is played in, from when it begins to be made ready or is set up; null before.</summary>
    private GameSession? _session;

    /// <summary>The player it was made ready or set up for; null before.</summary>
    private Player? _player;

    /// <summary>Whether the player has entered the room, not only been put in it: entering can fail, a mod's values for them unreadable (#5181).</summary>
    private bool _playerEntered;

    /// <summary>Its one terrain, found among its children as it is made ready or set up; null before.</summary>
    private Terrain? _terrain;

    /// <summary>What finds overlaps in it, made anew as it is set up; null before.</summary>
    private CollisionWorld? _world;

    /// <summary>What moves bodies through it, made anew as it is set up; null before.</summary>
    private Mover? _mover;

    /// <summary>The enemies in it, in the order of their turns (<see cref="Enemies"/>); one taken out stays until the update ends.</summary>
    private readonly List<Enemy> _enemies = [];

    /// <summary>
    /// Who takes a turn in the enemies' pass, in the order they joined: the enemies, and the objects that act with
    /// them. One that joins in another's stead takes its turn where that one did (<see cref="GiveTurnOf"/>).
    /// </summary>
    private readonly List<IRoomEntity> _enemyPass = [];

    /// <summary>Where each of those in the enemies' pass stands in it, and where each still to join in another's stead will.</summary>
    private readonly Dictionary<IRoomEntity, long> _turnRanks = new(ReferenceEqualityComparer.Instance);

    /// <summary>The rank the next to join the enemies' pass in nothing's stead is given; it only grows.</summary>
    private long _nextTurnRank;

    /// <summary>
    /// Has <paramref name="successor"/>, when it joins the room, take its turns where <paramref name="of"/> takes
    /// them now, and not after everything that joined meanwhile: as what comes back in the place of an enemy
    /// destroyed does, which keeps that enemy's own turn.
    /// </summary>
    /// <param name="of">What is in the enemies' pass now; where it is not, nothing is done.</param>
    /// <param name="successor">What is to join in its stead, not yet in the room.</param>
    public void GiveTurnOf(IRoomEntity of, IRoomEntity successor)
    {
        ArgumentNullException.ThrowIfNull(of);
        ArgumentNullException.ThrowIfNull(successor);
        if (_turnRanks.TryGetValue(of, out long rank))
            _turnRanks[successor] = rank;
    }

    /// <summary>Puts something into the enemies' pass: where the one it succeeds stood, or last.</summary>
    /// <param name="entity">An enemy, or an object that acts with the enemies, joining the room.</param>
    private void JoinEnemyPass(IRoomEntity entity)
    {
        if (!_turnRanks.TryGetValue(entity, out long rank))
        {
            _turnRanks[entity] = _nextTurnRank++;
            _enemyPass.Add(entity);
            return;
        }

        int before = _enemyPass.FindIndex(other => _turnRanks[other] > rank);
        _enemyPass.Insert(before < 0 ? _enemyPass.Count : before, entity);
    }

    /// <summary>Takes something out of the enemies' pass.</summary>
    /// <param name="entity">What is leaving the room; an object that never was in the pass is passed over.</param>
    private void LeaveEnemyPass(IRoomEntity entity)
    {
        if (_enemyPass.Remove(entity))
            _turnRanks.Remove(entity);
    }

    /// <summary>Every shot in it, the player's and the enemies', in the order they joined; one taken out stays until the update ends.</summary>
    private readonly List<Projectile> _projectiles = [];

    /// <summary>The drops lying in it, in the order they joined; one taken out stays until the update ends.</summary>
    private readonly List<Pickup> _pickups = [];

    /// <summary>The effects playing in it, in the order they joined; one taken out stays until the update ends.</summary>
    private readonly List<Effect> _effects = [];

    /// <summary>The remains of destroyed enemies playing in it, in the order they joined; one taken out stays until the update ends.</summary>
    private readonly List<Remains> _remains = [];

    /// <summary>The keeping of what the enemies launch and leave behind, which decides whether each is made and when it takes its turn.</summary>
    private LaunchedThings _launched = new PlainLaunched();

    /// <summary>The keeping, of as many as are asked for, of the shots that count for none of the room's (<see cref="Projectile.TakesNoPlace"/>): only the order of their turns.</summary>
    private LaunchedThings _uncounted = new PlainLaunched();

    /// <summary>The keeping of what the room's enemies launch and leave behind, as the game's definition gives it.</summary>
    public LaunchedThings Launched => _launched;

    /// <summary>Everything the enemies launched and left that takes its turn so, in the order of their turns: those of the room's count, then the rest.</summary>
    private IEnumerable<IRoomEntity> LaunchedInTurn() => _launched.InTurn().Concat(_uncounted.InTurn());

    /// <summary>Things waiting to be added to the room: each once what it waits for has gone, and then after its count of updates.</summary>
    private readonly List<(Node2D Node, List<Node> After, int Updates)> _arriving = [];

    /// <summary>Its fixtures, in the order they joined, those that act with the enemies among them.</summary>
    private readonly List<RoomObject> _objects = [];

    /// <summary>Its ways out, but for those walled up as the world's layout leads them nowhere.</summary>
    private readonly List<RoomExit> _exits = [];

    /// <summary>The heights the view may be kept above, each asked as the view follows the player whether it is holding.</summary>
    private readonly List<ViewFloor> _viewFloors = [];

    /// <summary>How many pixels from the view's left edge the player is kept now, facing right (X) and facing left (Y): the room's own (<see cref="PlayerInView"/>) until something says otherwise.</summary>
    private Vector2I _playerInView;

    /// <summary>Where the player stood as the update opened, which the view measures how far they moved from.</summary>
    private PixelPosition _playerAtUpdateStart;

    /// <summary>Its regions that tell something a word as the player enters or touches them.</summary>
    private readonly List<Trigger> _triggers = [];

    /// <summary>Its room-wide conditions, those added in play among them, in the order they step.</summary>
    private readonly List<RoomEffect> _roomEffects = [];

    /// <summary>Its scripted sequences, playing or not, in the order they step.</summary>
    private readonly List<RoomSequence> _sequences = [];

    /// <summary>What takes its turn among the enemies and was left to enter later (<see cref="RoomEntry.EnemiesEnterLater"/>), in the order it is placed.</summary>
    private readonly List<IRoomEntity> _enemiesToEnter = [];

    /// <summary>The pictures behind it, its turning floors among them.</summary>
    private readonly List<Backdrop> _backdrops = [];

    /// <summary>What has been taken out during this update: out of play already, and freed as the update ends.</summary>
    private readonly List<IRoomEntity> _leaving = [];

    /// <summary>The changes to its terrain now playing out, each stepped once an update until it is over (<see cref="Play"/>).</summary>
    private readonly List<PatchSequence> _terrainChanges = [];

    /// <summary>
    /// The exit the player arrived at, until they have been in control and clear of it once. It takes no one until
    /// then, so that a player something brings in through it, as an elevator does, is not taken straight back.
    /// </summary>
    private RoomExit? _arrivedAt;

    /// <summary>The names of the placed things that are dead or opened since the room was set up (<see cref="MarkGone"/>).</summary>
    private readonly HashSet<string> _gone = new(StringComparer.Ordinal);

    /// <summary>The enemies hurt since the room was set up, by name.</summary>
    private readonly HashSet<string> _hurt = new(StringComparer.Ordinal);

    /// <summary>The session the room is being played in.</summary>
    public GameSession Session => _session ?? throw NotSetUp();

    /// <summary>Where the room's assets are loaded from.</summary>
    public ContentLibrary Content => _content ?? Session.Content;

    /// <summary>The game's files as this room reads them: with pictures for its own set of graphics.</summary>
    private ContentLibrary? _content;

    /// <summary>The player.</summary>
    [ForMods]
    public Player Player => _player ?? throw NotSetUp();

    /// <summary>The room's terrain.</summary>
    public Terrain Terrain => _terrain ?? throw NotSetUp();

    /// <summary>The places the room's objects share (<see cref="RoomObjectPlaces"/>), made as the room is set up.</summary>
    public RoomObjectPlaces ObjectPlaces { get; private set; } = new(0);

    /// <summary>The room's collision.</summary>
    public CollisionWorld Collision => _world ?? throw NotSetUp();

    /// <summary>The room's mover.</summary>
    public Mover Mover => _mover ?? throw NotSetUp();

    /// <summary>The room's liquid, when it has one.</summary>
    public Liquid? Liquid { get; private set; }

    /// <summary>The version of the room's settings in use.</summary>
    public RoomVersion? Version { get; private set; }

    /// <summary>The version the room's terrain was loaded for as it was made ready (<see cref="PrepareTerrain"/>); none for a room not made ready, or once set up.</summary>
    private RoomVersion? _loadedFor;

    /// <summary>Whether the terrain has been loaded whole ahead of the setup, for the version <see cref="_loadedFor"/> names, which may itself be none.</summary>
    private bool _terrainLoaded;

    /// <summary>
    /// Whether the room's blocks show to an ability that reveals by sight (<see cref="RoomVersion.HidesBlocksFromSight"/>).
    /// What reveals asks before it shows anything of the terrain.
    /// </summary>
    public bool ShowsBlocksToSight => Version is not { HidesBlocksFromSight: true };

    /// <summary>Whether the room is a boss's, as the version of it in place says (<see cref="RoomVersion.HasBoss"/>).</summary>
    public bool HasBoss => Version is { HasBoss: true };

    /// <summary>The exit the player has entered, once they have; the mode in control begins the transition.</summary>
    public RoomExit? ExitEntered { get; private set; }

    /// <summary>
    /// Takes the player to have entered <paramref name="exit"/>, for whoever moves a player whose state keeps them
    /// from meeting exits by themselves. The first exit entered in an update stands.
    /// </summary>
    /// <param name="exit">One of this room's exits.</param>
    /// <exception cref="InvalidOperationException">The exit is not one of this room's.</exception>
    public void EnterExit(RoomExit exit)
    {
        ArgumentNullException.ThrowIfNull(exit);
        if (!_exits.Contains(exit))
            throw new InvalidOperationException($"The exit \"{exit.Name}\" is not one of the room \"{Name}\".");
        ExitEntered ??= exit;
    }

    /// <summary>
    /// The live enemies, in the order they take their turns: the order they joined the room, but for one that came back
    /// in the place of an enemy destroyed, which stands where that enemy stood (<see cref="GiveTurnOf"/>).
    /// </summary>
    public IReadOnlyList<Enemy> Enemies => _enemies;

    /// <summary>
    /// The enemies in the room that are alive and of the group <paramref name="group"/> names
    /// (<see cref="Enemy.Group"/>), in the order they take their turns; none for an empty name. One placed later than
    /// whoever asks has not entered as the asker enters, and is not among them until it has.
    /// </summary>
    public IEnumerable<Enemy> EnemiesInGroup(string group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.Length == 0 ? [] : _enemies.Where(enemy => !enemy.IsDead && enemy.Group == group);
    }

    /// <summary>The live projectiles, in the order they were launched.</summary>
    public IReadOnlyList<Projectile> Projectiles => _projectiles;

    /// <summary>The live pickups, in the order they appeared.</summary>
    public IReadOnlyList<Pickup> Pickups => _pickups;

    /// <summary>The room objects, in the order they joined the room.</summary>
    public IReadOnlyList<RoomObject> Objects => _objects;

    /// <summary>The room's exits.</summary>
    public IReadOnlyList<RoomExit> Exits => _exits;

    /// <summary>
    /// Whether a way out of the room lies over any of <paramref name="area"/>. A way out is open to whoever leaves
    /// by it, and a wall to a shot that meets terrain by its middle or by the edge it leads with.
    /// </summary>
    /// <param name="area">The part of the room asked about, in its pixels.</param>
    public bool HasExitOver(PixelRect area)
    {
        foreach (RoomExit exit in _exits)
        {
            if (exit.Area.Overlaps(area))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a solid that stands as part of the room, as a door's cap or a gate does, lies over any of
    /// <paramref name="area"/>: other than <paramref name="except"/>'s own. To a shot that meets terrain by its middle
    /// or by the edge it leads with, the square of the room such a thing lies in is a wall.
    /// </summary>
    /// <param name="area">The part of the room asked about, in its pixels.</param>
    /// <param name="except">Whose solids are passed over, as those of the thing that asks; null for no one's.</param>
    public bool HasStandingSolidOver(PixelRect area, ICollisionOwner? except = null) =>
        Collision.FirstOverlapping(area, ColliderRole.Solid, except, 0, static (_, solid) => solid.StandsAsTerrain) is not null;

    /// <summary>
    /// What a shot meets that leads with <paramref name="edge"/>, its middle at <paramref name="middleX"/>,
    /// <paramref name="middleY"/>: the terrain as a shot meets it (<see cref="Terrain.MeetShotEdge"/>), with a way out of
    /// the room and what stands as part of the room, but <paramref name="from"/>'s own, walls to it as well.
    /// </summary>
    /// <param name="edge">The strip the shot leads with, one pixel thick.</param>
    /// <param name="across">Whether the shot is moving across, its strip a column of pixels; otherwise down or up.</param>
    /// <param name="middleX">The column of the shot's middle.</param>
    /// <param name="middleY">The row of the shot's middle.</param>
    /// <param name="from">Whatever fired the shot.</param>
    public ShotEdgeMeeting MeetShotEdge(PixelRect edge, bool across, int middleX, int middleY, ICollisionOwner? from) =>
        Terrain.MeetShotEdge(edge, across, middleX, middleY, (Room: this, From: from),
            static (shot, square) => shot.Room.HasExitOver(square) || shot.Room.HasStandingSolidOver(square, shot.From));

    /// <summary>
    /// Whether <paramref name="target"/> is a thing that stands as part of a room, as a door's cap, a gate or an
    /// item's shell does: one with a solid that stands as terrain. What meets terrain where its move ends meets such
    /// a thing by the squares it lies in, as it meets blocks.
    /// </summary>
    /// <param name="target">What a hit has met.</param>
    public static bool IsStandingThing(IHittable target) =>
        target is Node node && EntityNode.CollidersOf(node).Any(collider => collider.Role == ColliderRole.Solid && collider.StandsAsTerrain);

    /// <summary>How many enemies have been killed in the room since it was set up, counting each time one that comes back is killed.</summary>
    [ForMods]
    public int EnemiesKilled { get; private set; }

    /// <summary>Counts an enemy's death.</summary>
    internal void CountKilled() => EnemiesKilled++;

    /// <summary>Whether any enemy in the room is alive.</summary>
    [ForMods]
    public bool HasLiveEnemies => _enemies.Any(enemy => !enemy.IsDead && !_leaving.Contains(enemy));

    /// <summary>The steps of the room's preparation ahead of its setup (<see cref="BeginPreparing"/>) not yet taken, in order.</summary>
    private readonly Queue<Action> _preparing = new();

    /// <summary>
    /// Begins making the room ready ahead of its setup, as a door's passage begins (#4938), for <paramref name="player"/>'s
    /// arrival at <paramref name="entryPoint"/>. Its steps are taken one an update (<see cref="PrepareNext"/>), so that
    /// none of them makes an update long: its version chosen as things stand and its terrain loaded for it, then its
    /// backdrops' pictures loaded. Its setup does whatever of that is left, and loads the terrain again where the version
    /// it chooses then is another.
    /// </summary>
    /// <param name="session">The session the room is to be played in, whose facts choose its version.</param>
    /// <param name="player">The player who is to arrive.</param>
    /// <param name="entryPoint">The name of the exit or the place they are to arrive at, which a condition may ask for.</param>
    public void BeginPreparing(GameSession session, Player player, string entryPoint)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(player);
        _session = session;
        _player = player;
        Entry = new RoomEntry(entryPoint, PixelVelocity.Zero, Facing.Right);
        _terrain = GetChildren().OfType<Terrain>().SingleOrDefault()
            ?? throw new InvalidOperationException($"The room \"{Name}\" must have exactly one Terrain.");
        _preparing.Clear();
        _preparing.Enqueue(PrepareTerrain);
        _preparing.Enqueue(PrepareBackdrops);
    }

    /// <summary>Takes the next step of the room's preparation (<see cref="BeginPreparing"/>), if one is left.</summary>
    public void PrepareNext()
    {
        if (_preparing.TryDequeue(out Action? step))
            step();
    }

    /// <summary>
    /// Chooses the room's version as things stand, and begins loading its terrain for it, its shadows built on a worker
    /// thread: the first part of the load now, and each of the rest a step of its own, ahead of the steps already waiting
    /// (#5187).
    /// </summary>
    private void PrepareTerrain()
    {
        RoomVersion? version = Versions.FirstOrDefault(version => version.When is null || version.When.IsTrue(this));
        Action[] parts = [.. TerrainToLoad(version).LoadAhead(Session.Content), () => (_loadedFor, _terrainLoaded) = (version, true)];
        parts[0]();
        Action[] waiting = [.. _preparing];
        _preparing.Clear();
        foreach (Action step in parts.Skip(1).Concat(waiting))
            _preparing.Enqueue(step);
    }

    /// <summary>
    /// Loads the pictures of those of the room's backdrops that are there as things stand, drawn with its terrain's
    /// graphics: one of another version of the room need have none in these (#5050).
    /// </summary>
    private void PrepareBackdrops()
    {
        ContentLibrary drawnWith = Session.Content.DrawnWith(Terrain.Graphics);
        foreach (Backdrop backdrop in GetChildren().OfType<Backdrop>().Where(backdrop => backdrop.PresentWhen is null || backdrop.PresentWhen.IsTrue(this)))
            backdrop.LoadPictures(drawnWith);
    }

    /// <summary>
    /// Loads the room's terrain whole, in the layout of <paramref name="version"/> where it gives one; one made ready ahead
    /// is loaded in parts instead (<see cref="PrepareTerrain"/>).
    /// </summary>
    private void LoadTerrain(RoomVersion? version) => TerrainToLoad(version).Load(Session.Content);

    /// <summary>The terrain of <paramref name="version"/>, told how the game has its rock told (<see cref="Core.GameDefinition.RockToldBy"/>), ready to load.</summary>
    private Terrain TerrainToLoad(RoomVersion? version)
    {
        Terrain terrain = TerrainFor(version);
        terrain.RockToldBy = Session.Definition.RockToldBy;
        return terrain;
    }

    /// <summary>The room's terrain, given the layout of <paramref name="version"/>, where it names one.</summary>
    /// <param name="version">The version chosen; null for a room with none, whose terrain keeps its own layout.</param>
    private Terrain TerrainFor(RoomVersion? version)
    {
        Terrain terrain = _terrain ?? throw new InvalidOperationException($"The room \"{Name}\" has no terrain.");
        if (version is not null && version.LayoutFile.Length > 0)
            terrain.LayoutFile = version.LayoutFile;
        return terrain;
    }

    /// <summary>
    /// Sets the room up for the player's arrival: chooses its version, takes its terrain as made ready ahead or loads it,
    /// drops the placed things whose conditions do not hold, places the player and then the view, and has everything else
    /// enter in the order the room's file gives it. The room's looks begin last, once all of it is there. A room set up to
    /// be played asks for its version's music once the version is chosen, before anything of the room enters, so that music
    /// its things ask for as they enter comes after the room's own.
    /// </summary>
    /// <param name="session">The session it is played in, whose facts and layout it is set up by.</param>
    /// <param name="player">The player, taken out of whatever room they were in.</param>
    /// <param name="entry">How they arrive: at which exit or place, how fast, and what of the room is to wait.</param>
    /// <param name="asksForMusic">Whether the room's music is asked for, as in a room set up to be played, before anything in it enters.</param>
    /// <exception cref="InvalidOperationException">It has not exactly one terrain, has no entry point of the entry's name, or places more than it has places for.</exception>
    public void Setup(GameSession session, Player player, RoomEntry entry, bool asksForMusic = false)
    {
        _playerEntered = false;
        // The room before is gone, and what stood in it: mods' code lets go of it.
        ArgumentNullException.ThrowIfNull(session);
        session.Content.LetGoOfGone();
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(entry);
        _session = session;
        _player = player;
        _momentRules = [.. Rules, .. session.Rules];
        _gone.Clear();
        _hurt.Clear();
        ItemWasTaken = false;

        // A room is as dark as the world until something of it darkens it further.
        session.Light.RoomDark = 0;
        _launched = session.Definition.LaunchedIn(session);
        _uncounted = new PlainLaunched();
        EnemiesKilled = 0;
        Entry = entry;
        ShownTurn = null;
        ExitEntered = null;

        _terrain = GetChildren().OfType<Terrain>().SingleOrDefault()
            ?? throw new InvalidOperationException($"The room \"{Name}\" must have exactly one Terrain.");

        // The room's tiles lie behind everything standing in it, wherever the terrain comes among its things.
        _terrain.ZIndex = RoomDepth.Tiles;
        // The conditions that choose a version, and that decide which placed things are present, are asked before the
        // room has any enemies: they are about what has happened, not about what is in the room.
        _world = new CollisionWorld(_terrain);
        _mover = new Mover(_world);
        Version = Versions.FirstOrDefault(version => version.When is null || version.When.IsTrue(this));
        session.Light.RoomLit = Version is { Lit: true };

        // A room made ready ahead has its terrain loaded already, unless the version it chooses now is another (#4938).
        // What is left of its preparation is done here as it is for any room.
        _preparing.Clear();
        if (!_terrainLoaded || _loadedFor != Version)
            LoadTerrain(Version);
        _terrain.Settle();
        (_loadedFor, _terrainLoaded) = (null, false);
        ObjectPlaces = new RoomObjectPlaces(Session.Definition.RoomObjectPlaces);
        _terrain.Places = ObjectPlaces;

        // The view takes up the room's screens and how each lets it in.
        int screen = Session.Camera.Screen;
        int columns = Math.Max(1, (_terrain.WidthInPixels + screen - 1) / screen);
        int rows = Math.Max(1, (_terrain.HeightInPixels + screen - 1) / screen);
        ScreenScroll[] screens = Version is { Screens.Length: > 0 }
            ? [.. Version.Screens.Select(screen => (ScreenScroll)screen)]
            : [.. Enumerable.Repeat(ScreenScroll.Open, columns * rows)];
        Session.ScrollCells.Load(columns, rows, screens, Version?.ScrollLayout ?? "", Session.Content);
        Session.Camera.EnterRoom(Session.ScrollCells, columns, rows);
        // A room that holds the view at one place is a framed shot: its view is shown in the display's middle.
        Session.Shown.EnterRoom(Session.ScrollCells, columns, rows, viewOnly: ViewHeld, Session.Definition.ShownRulesOf(this));
        _reach = new ViewReach(_terrain, Name);
        _playerInView = PlayerInView;
        // What stands in the room is drawn with the graphics the room's layout is drawn with.
        _content = Session.Content.DrawnWith(_terrain.Graphics);

        // The room's looks are made before what stands in it is set up (#5311), and are there from then on, whatever comes
        // into the room and whenever: a look that comes in as the room itself comes onto the stage, set up before it, joins
        // them then, when the room cannot take a child.
        if (Looks is not null)
        {
            RemoveChild(Looks);
            Looks.Free();
        }

        Looks = Engine.Looks.LookHost.Of(this);
        foreach (string patch in Version?.Patches ?? [])
            _terrain.ApplyPatch(patch);
        if (asksForMusic)
            Session.Sounds.EnterRoom(this);

        PutUpHeads();
        foreach (Node child in GetChildren())
        {
            if (child is IPlaced { PresentWhen: { } present } && !present.IsTrue(this))
            {
                RemoveChild(child);
                child.Free();
            }
        }

        // A place of a thing only looked at is there as the thing would be (#5311).
        _onlyLooks.RemoveAll(place => place.PresentWhen is { } present && !present.IsTrue(this));

        WallUpExitsLeadingNowhere();

        if (player.GetParent() != this)
        {
            player.GetParent()?.RemoveChild(player);
            AddChild(player);
        }

        // The player has a depth of their own, so nothing is in front of them or behind them by when it came in.
        player.ZIndex = RoomDepth.Player;
        _playerEntered = false;

        Join(player);
        _playerEntered = true;

        // Said on the console, so that whoever plays can name the room when they report something, and kept by the
        // session for a recording of it to write.
        session.EnteredRoom(Scene, entry.EntryPoint);
        GD.Print($"[update {session.UpdateNumber}] room: {session.LastArrival!.Room}, entered at {(entry.EntryPoint.Length > 0 ? entry.EntryPoint : "a place given")}");
        // The player is put where they arrive before anything else enters, so that what enters finds them there.
        PlacePlayer(entry);
        _playerAtUpdateStart = Player.Position;

        // Whoever brings the player in keeping the view puts the view where it belongs.
        // A place play begins at may say where the view is put; otherwise it is put about the player.
        void PlaceFirstView()
        {
            if (!entry.KeepsView)
            {
                if (entry.ViewAt is { } view)
                    Session.Camera.Place(view.X, view.Y);
                else if (entry.At is null && entry.AtFoundBy is null && GetNodeOrNull(entry.EntryPoint) is EntryPoint { PlacesView: true } begun)
                    Session.Camera.Place(begun.ViewAt.X, begun.ViewAt.Y, keepsFractions: true);
                else
                    Session.Camera.Place(Player.Position.X.Whole - Session.Camera.Width / 2, Player.Position.Y.Whole - Session.Camera.Height / 2);
            }

            if (ViewHeld)
                Session.Camera.MoveTo(ViewHeldAt.X, ViewHeldAt.Y);
        }

        PlaceFirstView();

        // The room's own pictures are ready before anything enters, so that what enters may change their colours.
        foreach (Backdrop backdrop in GetChildren().OfType<Backdrop>())
        {
            // A backdrop lies behind everything else in its room, wherever it comes among the room's things. The
            // depth is the room's to give: a backdrop a screen shows by itself, as the title's floor, has none. One
            // taken from the room's colours lies over the room and all in it, which it darkens.
            backdrop.ZIndex = backdrop.DarkensRoom ? RoomDepth.TakenFromRoom : RoomDepth.Backdrop;
            backdrop.Setup(Content, new Vector2I(_terrain.WidthInPixels, _terrain.HeightInPixels));
            _backdrops.Add(backdrop);

            // A turning floor is a picture of the room's rock, lit as its tiles are.
            if (backdrop is TurningFloor floor)
                _terrain.LightAlso(floor.Lit());
        }

        // The room's liquid is there before anything enters, so that what enters may ask it or act on it, wherever
        // the liquid comes among the room's things.
        foreach (Liquid liquid in GetChildren().OfType<Liquid>())
        {
            liquid.Setup(Content, Session.Definition);
            Liquid = liquid;
        }

        foreach (Node child in GetChildren())
        {
            EnterOnlyLooks(before: child);
            switch (child)
            {
                case global::Engine.Actors.Player:
                case global::Engine.World.Terrain:
                case global::Engine.World.Liquid:
                    break;
                case IRoomEntity entity:
                    if (HoldsPlace(entity) && !PlacesFor(entity).TryAdd(entity))
                        throw new InvalidOperationException($"The room \"{Name}\" places more of what enemies launch and leave than it has places for: \"{child.Name}\" has none.");
                    if (entry.EnemiesEnterLater && entity is Enemy or RoomObject { ActsWithEnemies: true })
                        _enemiesToEnter.Add(entity);
                    else
                        Join(entity);
                    break;
                case RoomExit exit:
                    _exits.Add(exit);
                    break;
                case CameraZone zone:
                    zone.Setup(this);
                    break;
                case ViewFloor floor:
                    floor.Setup();
                    _viewFloors.Add(floor);
                    break;
                case Trigger trigger:
                    trigger.Setup();
                    _triggers.Add(trigger);
                    break;
                case RoomEffect effect:
                    effect.Setup(this);
                    _roomEffects.Add(effect);
                    break;
                case RoomSequence sequence:
                    _sequences.Add(sequence);
                    break;
            }
        }

        EnterOnlyLooks(before: null);

        // Where the room's ways out lie is a wall to the enemies' and creatures' own moves, as a doorway's blocks are.
        _world.WaysOut = [.. _exits.Select(exit => exit.Area)];

        // What the way in changes of the room, it changes now that everything of the room is in it, and the first
        // view is settled again by what it left: a screen it closed or held to its top is so from the first picture.
        bool arrivalChanged = false;
        foreach (Trigger trigger in _triggers)
            arrivalChanged |= trigger.FireOnArrival(this);
        if (arrivalChanged)
            PlaceFirstView();

        foreach (RoomSequence sequence in _sequences)
            sequence.Setup(this);
        _briefStop = Countdown.Over;
        Happens(RoomMoments.RoomEntered, entry.EntryPoint, Scene);
        // Where things are shown finely, what is in the room is drawn between its places of two updates, and nothing
        // else on the screen is (GameLoop).
        PhysicsInterpolationMode = EntityNode.ShownFinely ? PhysicsInterpolationModeEnum.On : PhysicsInterpolationModeEnum.Inherit;
        ShowAll();
        ShownAtOnce();

        // The looks begin once all of the room is in it, to see it as it is (#5311), and each thing only looked at that a look
        // of a mod's may take the place of is made where no look shown does.
        Looks.Begin();
    }

    /// <summary>
    /// A place in the room of a thing only looked at (<see cref="Engine.Looks.IOnlyLook"/>, #5311), and the thing while it is made;
    /// and, where whoever placed it gave it, what a look that takes its place sees of the thing that would be made there.
    /// </summary>
    /// <param name="name">The thing's name in the room's file.</param>
    /// <param name="lookName">What a look's <c>load_</c> function names it by.</param>
    /// <param name="make">Makes the thing, not yet in the room.</param>
    /// <param name="presentWhen">The condition it is there on; null for always.</param>
    /// <param name="following">The names of the things the room's file gives after it, in order.</param>
    /// <param name="see">Makes what a look sees of the thing in its stead; null where the look is only handed its name.</param>
    internal sealed class OnlyLookPlace(string name, string lookName, Func<Node> make, Condition? presentWhen, IReadOnlyList<string> following, Func<object>? see)
    {
        /// <summary>What a look sees of the thing, once asked.</summary>
        private object? _seen;

        /// <summary>When it is there; null for always. A place whose condition is false as the room is set up is no place of it.</summary>
        public Condition? PresentWhen { get; } = presentWhen;

        /// <summary>The names of the things the room's file gives after it, in order: it is made in front of the first of them there is.</summary>
        public IReadOnlyList<string> Following { get; } = following;

        /// <summary>The thing's name in the room.</summary>
        public string Name { get; } = name;

        /// <summary>The name a look takes its place by, after <c>load_</c>.</summary>
        public string LookName { get; } = lookName;

        /// <summary>Makes the thing as the room's file says.</summary>
        public Func<Node> Make { get; } = make;

        /// <summary>The thing while it is made; none while a look takes its place.</summary>
        public Node? Made { get; set; }

        /// <summary>
        /// What a look that takes its place sees of the thing that would be made there, a thing of a kind that is a look's, made the
        /// first time a look asks for it and the same after; none where whoever placed it gave none, and the look is handed the
        /// place's name.
        /// </summary>
        public object? Seen => _seen ??= see?.Invoke();
    }

    /// <summary>The places of things only looked at, in the order the room's file gives them; as the room is set up, those whose condition is false are dropped.</summary>
    private readonly List<OnlyLookPlace> _onlyLooks = [];

    /// <summary>The places of the things only looked at that the room's file gives, which a look may take.</summary>
    internal IReadOnlyList<OnlyLookPlace> OnlyLooks => _onlyLooks;

    /// <summary>
    /// Gives the room the place of a thing only looked at, named <paramref name="name"/>, which a look takes by <c>load_</c> and
    /// <paramref name="lookName"/>, and which <paramref name="make"/> makes where none does; a look that takes it is handed what
    /// <paramref name="see"/> makes, what a look sees of the thing that would be made, made only once a look asks for it, or, with
    /// none, the place's name.
    /// </summary>
    /// <param name="name">The thing's name in the room's file.</param>
    /// <param name="lookName">What a look's <c>load_</c> function names it by.</param>
    /// <param name="make">Makes the thing, not yet in the room.</param>
    /// <param name="presentWhen">The condition it is there on, asked as the room is set up; null for always.</param>
    /// <param name="following">The names of the things the room's file gives after it, in order; null for none.</param>
    /// <param name="see">Makes what a look sees of the thing in its stead; null for a look handed only its name.</param>
    internal void PlaceOnlyLook(string name, string lookName, Func<Node> make, Condition? presentWhen = null, IReadOnlyList<string>? following = null, Func<object>? see = null) =>
        _onlyLooks.Add(new OnlyLookPlace(name, lookName, make, presentWhen, following ?? [], see));

    /// <summary>
    /// The things only looked at that the room's file gives just before <paramref name="before"/> among the room's things, or
    /// after all of them for none, enter the room as those things do, in their turn, so that each reads the room and its chance
    /// as they stand then and is there for the room's first picture: all but those a look of a mod's may take the place of,
    /// which are settled once the looks begin.
    /// </summary>
    /// <param name="before">The child of the room about to enter; null once all have.</param>
    private void EnterOnlyLooks(Node? before)
    {
        foreach (OnlyLookPlace place in _onlyLooks)
        {
            if (place.Made is null && ReferenceEquals(NextAfter(place), before) && !Looks!.MayTake(place.LookName))
                MakeOnlyLook(place);
        }
    }

    /// <summary>The first of the room's things there is that its file gives after <paramref name="place"/>; none where there is none.</summary>
    /// <param name="place">The place of the thing only looked at, which knows what the file gives after it.</param>
    private Node? NextAfter(OnlyLookPlace place)
    {
        foreach (string after in place.Following)
        {
            if (GetNodeOrNull(after) is { } next && next.GetParent() == this)
                return next;
        }

        return null;
    }

    /// <summary>Makes the thing of <paramref name="place"/> and takes it into the room, as no look takes its place now.</summary>
    /// <param name="place">One of the room's places of things only looked at.</param>
    /// <returns>The thing: the one already there, where it had been made.</returns>
    /// <exception cref="InvalidOperationException">It is of a kind no thing only looked at is: it is a look of the room's (a <see cref="RoomEffect"/>) or a picture.</exception>
    internal Node MakeOnlyLook(OnlyLookPlace place)
    {
        if (place.Made is { } already)
            return already;
        Node made = place.Make();
        if (made is IRoomEntity or RoomExit or Trigger or Engine.World.Liquid or Engine.World.Backdrop or RoomSequence)
        {
            made.Free();
            throw new InvalidOperationException($"\"{place.Name}\" is only looked at, and a thing only looked at is a look of the room's or a picture, never a {made.GetType().Name}.");
        }

        // Where the room's file gives it among the room's things, so that it is drawn among them as it was.
        AddChild(made);
        if (NextAfter(place) is { } next)
            MoveChild(made, next.GetIndex());

        if (made is RoomEffect effect)
        {
            effect.Setup(this);
            _roomEffects.Add(effect);
        }

        place.Made = made;
        Holds(made);
        return made;
    }

    /// <summary>Lets go of the thing of <paramref name="place"/>, as a look takes its place now.</summary>
    /// <param name="place">The place, which stays the room's; with nothing made there, nothing is done.</param>
    internal void LetGoOfOnlyLook(OnlyLookPlace place)
    {
        if (place.Made is not { } made)
            return;
        if (made is RoomEffect effect)
            _roomEffects.Remove(effect);
        RemoveChild(made);
        made.Free();
        place.Made = null;
    }

    /// <summary>The looks shown in the room (#5311), made as it is set up; none before it is.</summary>
    internal Engine.Looks.LookHost? Looks { get; private set; }

    /// <summary>The room <paramref name="node"/> is in: the nearest above it; none where it is in none.</summary>
    /// <param name="node">Any node in the scene, at whatever depth beneath the room.</param>
    public static Room? Of(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (Node? above = node.GetParent(); above is not null; above = above.GetParent())
        {
            if (above is Room room)
                return room;
        }

        return null;
    }

    /// <summary>The looks of the game's own the room holds, each joined as it came into the room and gone as it left.</summary>
    private readonly List<Engine.Looks.ILook> _ownLooks = [];

    /// <inheritdoc cref="_ownLooks"/>
    internal IReadOnlyList<Engine.Looks.ILook> OwnLooks => _ownLooks;

    /// <summary>
    /// A look of the game's own comes into the room (#5311), once, as it enters it: it joins the room's looks once they have
    /// begun; before then, they take it up as they begin. Nothing is added to the room for it, so that it may come in
    /// whenever it does, as the room itself comes onto the stage among them.
    /// </summary>
    /// <param name="look">The look, which the room steps and draws with the rest until <see cref="LeaveLook"/>.</param>
    public void JoinLook(Engine.Looks.ILook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        _ownLooks.Add(look);
        if (Looks is { HasBegun: true } looks)
            looks.Join(look);
    }

    /// <summary>A look of the game's own leaves the room (#5311), once, as it goes out of it.</summary>
    /// <param name="look">The look that joined (<see cref="JoinLook"/>).</param>
    public void LeaveLook(Engine.Looks.ILook look)
    {
        _ownLooks.Remove(look);
        Looks?.Leave(look);
    }

    /// <summary>Takes <paramref name="made"/>, a thing only looked at the room's looks made, into the room's looks where it is a look of the game's own, until it goes out of the room.</summary>
    /// <param name="made">What was made, already in the room; one that is no look is left as it is.</param>
    private void Holds(Node made)
    {
        if (made is not Engine.Looks.ILook look)
            return;
        JoinLook(look);
        made.TreeExiting += () => LeaveLook(look);
    }

    /// <summary>
    /// An effect, a projectile or a drop that comes into the room in play is drawn in its place by any look that gives <c>draw_</c>
    /// and its name (#5311), from the next frame shown, until it goes out of the room, its name found once for each data file such
    /// things are made from (<paramref name="file"/>), or for each name where all of a kind share one, as drops do. Where no look
    /// gives it, as with no mod on, nothing is kept of it.
    /// </summary>
    /// <param name="thing">What came into the room.</param>
    /// <param name="file">The data file it was made from, or the name all of its kind share.</param>
    internal void JoinDrawn(Engine.Looks.IDrawnByLook thing, string file) => Looks?.JoinDrawn(thing, file);

    /// <summary>
    /// A part of one of the room's things that comes into it in play, as a great blast's oval, is drawn in its place by
    /// any look that gives <c>draw_</c> and <paramref name="name"/>, the part's own name, as a thing itself is
    /// (<see cref="JoinDrawn(Engine.Looks.IDrawnByLook, string)"/>), until it is let go of (<see cref="LeaveDrawn"/>): then
    /// <paramref name="part"/> makes what a look draws of <paramref name="of"/>. Where no look gives it, as with no mod on,
    /// <paramref name="part"/> is never asked, and nothing is made.
    /// </summary>
    /// <typeparam name="T">The kind of thing the part is of.</typeparam>
    /// <param name="name">The part's own name, which follows <c>draw_</c>.</param>
    /// <param name="of">The thing the part is of, handed to <paramref name="part"/>.</param>
    /// <param name="part">Makes what a look draws, only where one gives the function.</param>
    internal void JoinDrawn<T>(string name, T of, Func<T, Engine.Looks.IDrawnByLook> part) => Looks?.JoinDrawn(name, of, part);

    /// <summary>
    /// A thing joined to be drawn in its place (<see cref="JoinDrawn{T}"/>) that is a part of one of the room's things, not the thing
    /// itself, goes out of the room with its thing: drawn by a look no more. Where none was drawn so, as with no mod on, nothing is done.
    /// </summary>
    /// <param name="thing">The part, as it was made to be drawn.</param>
    internal void LeaveDrawn(Engine.Looks.IDrawnByLook thing) => Looks?.LeaveDrawn(thing);

    /// <summary>
    /// Makes a thing only looked at that the game makes in play (#5311) through the room's looks, as the room's places of
    /// things only looked at are made: the highest look shown that gives <c>load_</c> and <paramref name="name"/> is called in
    /// its place, handed what it is the look of as a look sees it, which <paramref name="see"/> makes of
    /// <paramref name="of"/>; where none gives it, or one asks for it (<c>draw_base()</c>), <paramref name="make"/> makes the
    /// game's own of <paramref name="of"/>, whatever that is: a node in the tree, a part of a scene of its maker's, or the
    /// maker's own look switched on. Where no look gives it, as with no mod on, <paramref name="see"/> is never asked, and
    /// nothing is made but the game's own: both are given all they work from in <paramref name="of"/>, and hold nothing. A look of the game's own it makes joins the
    /// room's looks as it comes into the room (<see cref="JoinLook"/>). Before the room is set up, <paramref name="make"/>
    /// makes it at once. A look's <c>load_</c> is called here, within the update the thing is made in, and
    /// its failure passes to whoever asks: so it is asked for from the game's own code, never from a call of Godot's
    /// (<c>_Ready</c>), which no failure passes out of.
    /// </summary>
    /// <typeparam name="T">The kind of what both makers work from.</typeparam>
    /// <param name="name">What a look's <c>load_</c> function names it by.</param>
    /// <param name="of">All that <paramref name="see"/> and <paramref name="make"/> work from.</param>
    /// <param name="see">Makes what a look sees of it.</param>
    /// <param name="make">Makes the game's own, and puts it wherever it belongs.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    public void LoadLook<T>(string name, T of, Func<T, object> see, Action<T> make)
    {
        ArgumentNullException.ThrowIfNull(see);
        ArgumentNullException.ThrowIfNull(make);
        if (Looks is { } looks)
            looks.Load(name, of, see, make);
        else
            make(of);
    }

    /// <summary>
    /// Makes a part of a thing only looked at that is kept while <paramref name="holder"/> stands (#5311), as a lamp of a liquid,
    /// through the room's looks as a thing made in play is (<see cref="LoadLook"/>), handed what <paramref name="see"/> makes of
    /// <paramref name="of"/>, and keeps it settled as the room's places
    /// of things only looked at are: should the look that took its place stop being shown, as the display changes,
    /// <paramref name="make"/> makes the game's own, and <paramref name="letGo"/> lets go of it again as a look shown takes its
    /// place again, which is loaded anew. Where no look gives <c>load_</c> and <paramref name="name"/>, as with no mod on, the
    /// game's own is made, <paramref name="see"/> is never asked, and nothing is kept. Before the room is set up, <paramref name="make"/> makes it at once.
    /// </summary>
    /// <typeparam name="T">The kind of what the makers work from.</typeparam>
    /// <param name="holder">The thing the part belongs to, which it is kept as long as.</param>
    /// <param name="name">What a look's <c>load_</c> function names it by.</param>
    /// <param name="of">All that the other three work from.</param>
    /// <param name="see">Makes what a look sees of it.</param>
    /// <param name="make">Makes the game's own.</param>
    /// <param name="letGo">Takes the game's own away again.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    public void HoldLook<T>(Node holder, string name, T of, Func<T, object> see, Action<T> make, Action<T> letGo)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(see);
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(letGo);
        if (Looks is { } looks)
            looks.Hold(holder, name, of, see, make, letGo);
        else
            make(of);
    }

    /// <summary>
    /// Whether any of the room's looks shown now answers what happens, a signal or a cue (#5311): asked before anything is worked out for a signal
    /// (<see cref="Signal"/>), so that where none is, as with no mod on, nothing is gathered, made or worked out for one.
    /// </summary>
    internal bool TellsLooks => Looks is { Listens: true };

    /// <summary>
    /// Tells the room's looks, after this update, that the signal <paramref name="name"/> (<see cref="Engine.Looks.LookSignals"/>)
    /// happened at <paramref name="at"/>, with its <paramref name="facts"/> as they are now. Asked only where they are told
    /// what happens (<see cref="TellsLooks"/>).
    /// </summary>
    /// <param name="name">The signal's name, one of <see cref="Engine.Looks.LookSignals"/>.</param>
    /// <param name="at">Where in the room it happened.</param>
    /// <param name="facts">The signal's own record of what happened, fixed now.</param>
    internal void Signal(string name, PixelPosition at, object facts) => Looks!.Tell(new Engine.Looks.LookSignal(name, at.X.ToNumber(), at.Y.ToNumber(), facts, IsCue: false));

    /// <summary>
    /// Plays one update of the room, in a fixed order: the opening, in which the liquid moves, the sequences and
    /// projectiles with a part in it play that part, and then the session services that open an update play
    /// theirs; the room's effects, all but those that step as the update ends, and the liquid's pictures; the first
    /// part of the player's
    /// update, in which their input is read and their weapons fire; the player's own shots; enemies; the rest of the
    /// player's update, in which they move; triggers and exits; each mod's own step, unless what the
    /// enemies launched is held still; every other projectile, pickups and the remains of the destroyed; room objects,
    /// the terrain, the room's sequences and the effects that step as the update ends, as its shaking does. Groups named in
    /// <paramref name="stopped"/> do not run; the services that open the update always do. What the player's state
    /// holds still as it is asked is held from then on, and what the player lets go of as they are asked runs from
    /// then on, unless the room's sequences hold it.
    /// </summary>
    /// <param name="input">The update's input.</param>
    /// <param name="stopped">The groups of things that do not run.</param>
    /// <param name="play">Whoever plays the room and settles what of the update is play's; null for a room stepped by itself.</param>
    /// <param name="opensStill">Whether the room's part of the opening waits though the room is not stopped: its liquid does not move.</param>
    public void Step(GameInput input, Stopped stopped = Stopped.Nothing, IRoomPlay? play = null, bool opensStill = false)
    {
        if (_suspended is not null)
            throw new InvalidOperationException($"The room \"{Name}\" was given a new update while one was still suspended for a message.");
        if (_enemiesToEnter.Count > 0)
            throw new InvalidOperationException($"The room \"{Name}\" is played while {_enemiesToEnter.Count} of its enemies, left to enter later, have not been brought in.");

        // A blow that stops play as it lands holds the player, the enemies, the shots, the objects and their pictures
        // for its few updates, beside whatever else is held.
        if (_briefStop.IsRunning)
        {
            _briefStop = _briefStop.Stepped();
            stopped |= HeldByABlow;
        }
        _play = play;
        _heldStill = stopped;
        _playedOn = Session.UpdateNumber;
        EnergySettled = EmptyEnergy.NotGone;
        _playerAtUpdateStart = Player.Position;
        // A projectile's part in the opening is played whatever is held still: what it does there is no shot's flight,
        // and goes on through held time as a blast already loosed goes on growing.
        OpenUpdate(movesLiquid: !opensStill && !stopped.HasFlag(Stopped.Surroundings), opensProjectiles: true);

        SettleWhoTakesTurns();

        // The room's conditions play on before anyone acts, each unless its group is held still, and then the
        // liquid's pictures: one that is started or told something during an update first shows it in the next. A
        // kind that says it steps as the update ends waits until then.
        foreach (RoomEffect effect in _roomEffects)
        {
            if (!effect.StepsAsUpdateEnds && !stopped.HasFlag(effect.HeldBy))
                effect.Step(this);
        }

        if (!stopped.HasFlag(Stopped.Surroundings))
            Liquid?.Step();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Stopped heldByPlayer = Player.Stops;
            Player.BeginUpdate(Session.Schemes.CommandsOf(input));

            // A state that holds things still from the moment it is asked for holds them through the rest of this
            // update: what was played before the player was asked has been played. And what the player let go of as
            // they were asked is let go for the rest of it, unless the room's sequences hold it: what has played
            // already stays as it played.
            stopped |= Player.StopsAsAsked;
            stopped &= ~(heldByPlayer & ~Player.Stops & ~StoppedBySequences);
            _heldStill = stopped;
        }
        else
        {
            // Held, the player plays nothing; what moves them on this update is counted afresh all the same.
            Player.BeginUnplayedUpdate();
        }

        // Played or held still, the player has now read what they read of the update before: this one's input is seen.
        Player.SeeInput(input);

        // The player's shots move, and hit, before the enemies act; a shot fired this update among them.
        if (!stopped.HasFlag(Stopped.PlayerShots))
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile.Side == HitSide.Player && !_leaving.Contains(projectile))
                    projectile.Step();
            }

            // The barriers take the last hit the shots left each of them, unless the room's objects are held still.
            if (!stopped.HasFlag(Stopped.Objects))
            {
                foreach (Objects.Barrier barrier in _objects.OfType<Objects.Barrier>().ToList())
                    barrier.TakeLastHit();
            }

            // A shot of the player's that has been turned on them meets them now: it has moved this update, and they
            // stand where the last one left them.
            MeetPlayerWithOwnShots();
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            StepEnemyPass();
            AnimateEnemiesOutOfTurn();

            // What has been left to be seen takes its turn as the enemies' pass ends, and stands still when they do.
            // An effect left later in the update first takes a turn on the next.
            StepEffects();
        }
        else
        {
            // Held still, the enemies whose turn it would have been do nothing but count on the time they cannot be
            // hit for: the pass still goes through them while time is frozen, and counts that alone.
            foreach (Enemy enemy in _enemyPass.OfType<Enemy>().ToList())
            {
                if (_takingTurns.Contains(enemy) && !_leaving.Contains(enemy))
                    enemy.CountWhileHeldStill();
            }
        }

        // The pass is counted whether or not the enemies were held still through it.
        Session.CountEnemyPass();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Player.FinishUpdate();
            if (Player.State.TriggerReach(Player) is { } reach)
            {
                var raised = new Dictionary<PixelRect, bool>();
                foreach (Trigger trigger in _triggers.ToList())
                    trigger.Step(this, reach, raised);
            }

            MeetExits();
        }

        // Mods' code steps once the player has moved and before the drops take their turns, so that a drop it moves is
        // taken where it now is on this same update (#4798).
        if (!stopped.HasFlag(Stopped.Launched))
        {
            StepModsCode();
            StepWhatEnemiesLaunched();
        }

        // What the player has done to the room's objects is found first, held still or not: the touch is found at
        // once, and what follows from it waits for the object's turn. Then the room's objects and the terrain's
        // changes, then its animations: each group unless it is held still.
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.MeetPlayer();
        }

        if (!stopped.HasFlag(Stopped.Objects))
        {
            ObjectPlaces.TakeTurn();
            StepObjects();
            foreach (PatchSequence change in _terrainChanges.ToList())
                change.Step(this);
            _terrainChanges.RemoveAll(change => change.IsOver);
        }

        if (!stopped.HasFlag(Stopped.Animations))
            Terrain.StepAnimations();
        if (!stopped.HasFlag(Stopped.Objects))
            Terrain.StepChanges();
        if (!stopped.HasFlag(Stopped.Animations))
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
        }

        if (!stopped.HasFlag(Stopped.Objects))
            TakeWhatBroke();

        // A message asked for by now is shown before the update goes on: the rest of the update waits for it.
        if (Session.HasMessageWaiting)
        {
            _suspended = stopped;
            return;
        }

        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>
    /// Tests the player against the room's exits, as each update does once the player has moved: an exit takes a
    /// player who reaches into it (<see cref="Player.Reaches"/>), by their body or by a move of it tried into the exit
    /// that something beside the exit stopped short, as a jump at a doorway that the wall under it stops. The exit
    /// they arrived by does not take them until their body has left it in control of themselves, and a state that
    /// meets no exits is taken by none. For whoever moves the player later in an update than their own movement.
    /// </summary>
    public void MeetExits()
    {
        PixelRect body = Player.BodyRect;
        if (_arrivedAt is not null && Player.State.InControl && !_arrivedAt.Area.Overlaps(body))
            _arrivedAt = null;
        if (Player.State.MeetsExits)
            ExitEntered ??= _exits.FirstOrDefault(exit => exit != _arrivedAt && Player.Reaches(exit.Area));
    }

    /// <summary>What the room's playing sequences hold still between them.</summary>
    public Stopped StoppedBySequences =>
        _sequences.Where(sequence => sequence.IsRunning).Aggregate(Stopped.Nothing, (all, sequence) => all | sequence.Stops);

    /// <summary>What was stopped in the update that is suspended for a message; null when none is.</summary>
    private Stopped? _suspended;

    /// <summary>Whoever plays the room on the update being played, if anyone does.</summary>
    private IRoomPlay? _play;

    /// <summary>What the update being played, or the last one played, holds still, as far as it has gone (<see cref="HoldsStill"/>).</summary>
    private Stopped _heldStill;

    /// <summary>
    /// Whether the update being played holds <paramref name="group"/> still from where it has got to, or the last
    /// update played did: for something told now that can act only in its group's turns.
    /// </summary>
    /// <param name="group">The group or groups asked about; of several, all must be held.</param>
    public bool HoldsStill(Stopped group) => (_heldStill & group) == group;

    /// <summary>The number of the session's update the room was last played on (<see cref="Step"/>); none before it was.</summary>
    private long _playedOn = -1;

    /// <summary>Whether the room was played on the session's update numbered <paramref name="update"/>, as play plays it, and not only kept on screen or stepped for a passage: what the look clock counts (<see cref="GameSession.PlayedUpdates"/>).</summary>
    /// <param name="update">The update, by the session's count (<see cref="GameSession.UpdateNumber"/>).</param>
    internal bool WasPlayedOn(long update) => _playedOn == update;

    /// <summary>What the update last played to its end settled about the player's energy running out.</summary>
    public EmptyEnergy EnergySettled { get; private set; }

    /// <summary>
    /// Whether the update last begun stopped after the room's objects because a message had been asked for: the rest
    /// of it, the shaking, the room's sequences, the effects, what leaves and arrives, and the view, has yet to be
    /// played.
    /// </summary>
    public bool UpdateIsSuspended => _suspended is not null;

    /// <summary>Plays the rest of the update that was suspended for a message.</summary>
    public void FinishSuspendedUpdate()
    {
        Stopped stopped = _suspended ?? throw new InvalidOperationException($"The room \"{Name}\" has no suspended update to finish.");
        _suspended = null;
        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>What has asked to finish once this update's messages have been shown, in the order it asked.</summary>
    private readonly List<IFinishesAfterMessages> _finishing = [];

    /// <summary>
    /// Has something of the room finish what it began this update once every message asked for by the time the
    /// room's objects have played has been shown: as this same update goes on, before its end, whether a message was
    /// shown or none was asked for.
    /// </summary>
    /// <param name="who">What is to finish, asked once, on this update alone.</param>
    public void FinishAfterMessages(IFinishesAfterMessages who)
    {
        ArgumentNullException.ThrowIfNull(who);
        _finishing.Add(who);
    }

    /// <summary>Has each thing that asked to (<see cref="FinishAfterMessages"/>) finish now; one that asks again as it does so waits for the next update's.</summary>
    private void FinishWhatWaited()
    {
        IFinishesAfterMessages[] waited = [.. _finishing];
        _finishing.Clear();
        foreach (IFinishesAfterMessages one in waited)
            one.FinishAfterMessages();
    }

    /// <summary>The end of an update, after the room's objects and its terrain.</summary>
    /// <param name="stopped">What the update holds still, as it stood when its first half ended.</param>
    private void Finish(Stopped stopped)
    {
        // The enemies' shots are tried against the player only now, each once where it stands: all have moved, and
        // the room's objects have played. The player says first whether any is tried at all.
        // While the enemies themselves are held still, what they launched strikes no one, though it may go on moving;
        // held still itself, it still strikes where it stands.
        if (!stopped.HasFlag(Stopped.Enemies) && Player.BeginEnemyShots())
        {
            foreach (Projectile projectile in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(projectile))
                    projectile.MeetTargetsWhereItStands();
            }

            Player.EndEnemyShots();
        }

        // Then the player's shots against the enemies' shots, each of the enemies' in turn against each of the
        // player's, whether or not any was tried against the player.
        if ((stopped & (Stopped.PlayerShots | Stopped.Enemies)) == 0 && !Player.IsDying)
        {
            List<Projectile> shots = PlayerShotsInPlaceOrder();
            foreach (Projectile enemyShot in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(enemyShot))
                    enemyShot.MeetShots(shots.Where(shot => !_leaving.Contains(shot)));
            }
        }

        // Then whatever a projectile has left for the end of the update, and then whatever an enemy has.
        if (!stopped.HasFlag(Stopped.PlayerShots) && !Player.IsDying)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IClosingStep closing && !_leaving.Contains(projectile))
                    closing.StepClosing(this);
            }
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            foreach (Enemy enemy in _enemies.ToList())
            {
                if (enemy is IClosingStep closing && !_leaving.Contains(enemy) && !enemy.IsAsleep && _takingTurns.Contains(enemy))
                    closing.StepClosing(this);
            }
        }

        // The view follows the player before the room's sequences play, so they see where it now is; the shaking
        // comes after them, once all that may start it has run.
        // A sequence that moves the player for the view to follow plays first.
        if (!stopped.HasFlag(Stopped.Surroundings))
        {
            foreach (RoomSequence sequence in _sequences)
            {
                if (sequence.PlaysBeforeView)
                    sequence.Step(this);
            }
        }

        Follow(frozen: stopped.HasFlag(Stopped.Surroundings));

        // Play's own part of the update that comes here: whatever lasts beyond the room plays its update.
        _play?.AfterView(this);
        foreach (RoomSequence sequence in _sequences)
        {
            // Held still, the room's sequences do not move on; each plays only what it keeps going through that.
            if (stopped.HasFlag(Stopped.Surroundings))
                sequence.StepHeld(this);
            else if (!sequence.PlaysBeforeView)
                sequence.Step(this);
        }

        // Only now is a player with no energy left asked what follows: they die, unless the update has also taken
        // them into an exit or play says the update leads elsewhere, or are saved. Being saved forgets an exit
        // entered on this update; and the room does not shake on the update either begins.
        (bool mayDie, bool mayBeSaved) = _play?.EmptyEnergyTerms(this) ?? (true, true);
        EnergySettled = Player.SettleEmptyEnergy(mayDie && ExitEntered is null, mayBeSaved);
        bool energyGone = EnergySettled is EmptyEnergy.Saved or EmptyEnergy.Dying;
        if (EnergySettled == EmptyEnergy.Saved)
            ExitEntered = null;
        // Held still, the room is shown still: a shake neither counts on nor throws anything on such an update.
        _shownStill = stopped.HasFlag(Stopped.Surroundings);
        bool shakesEnemies = false, throwsRock = false;
        if (!energyGone)
        {
            foreach (RoomEffect effect in _roomEffects)
            {
                if (!effect.StepsAsUpdateEnds || stopped.HasFlag(effect.HeldBy))
                    continue;

                // A shake with updates left throws the room on this step of it.
                shakesEnemies |= effect is Earthquake { IsShaking: true, ThrowsThings: true };
                throwsRock |= effect is Earthquake { IsShaking: true, ThrowsTiles: true };
                effect.Step(this);
            }
        }

        RemoveLeaving();
        CountArriving(counts: !stopped.HasFlag(Stopped.Launched));
        MarkExplored();
        _launchedHidden = stopped.HasFlag(Stopped.Launched);
        ShowAll();

        // A shake that reaches what the enemies have launched does not throw the enemies: it starts the own shake of
        // each that took its turn over, once they have been shown, so that they are shown shaken from the next update
        // and for their shake's length after the room's last. One set in the room's rock (a carved block that wakes,
        // ISetInRock) is thrown with the rock by a shake that throws it, and takes no shake of its own as well: the two
        // together cancelled across, and it shook up and down alone, then sideways alone once the rock was still
        // (#4402).
        if (shakesEnemies)
        {
            foreach (Enemy enemy in _takingTurns.Where(enemy => !(throwsRock && enemy is ISetInRock)))
                enemy.ShakeFor(Session.Definition.ShakenEnemyShows);
        }
    }

    /// <summary>
    /// Opens an update of the room without playing it: the liquid moves and the sequences and projectiles with a part
    /// in the opening play that part, unless told not to, and then the session's services that open an update play
    /// theirs, unless told that the session's update is not opening. <see cref="Step"/> opens its own update; this
    /// is for a mode that plays only some of a room's update, as a passage between rooms does.
    /// </summary>
    /// <param name="movesLiquid">Whether the liquid moves and the sequences play their part.</param>
    /// <param name="opensProjectiles">Whether the projectiles with a part in the opening play it.</param>
    /// <param name="opensSession">Whether the session's services that open an update play theirs.</param>
    public void OpenUpdate(bool movesLiquid = true, bool opensProjectiles = true, bool opensSession = true)
    {
        if (movesLiquid)
        {
            if (Liquid is { } liquid)
            {
                // Its first move after the room is set up only begins its motion, and is told to no one.
                if (liquid.Move())
                {
                    foreach (ILiquidWatcher watcher in Session.Services.OfType<ILiquidWatcher>())
                        watcher.LiquidMoved(Session, liquid);
                }
            }

            foreach (RoomSequence sequence in _sequences)
                sequence.OpenUpdate(this);
        }

        if (opensProjectiles)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IOpeningStep opening && !_leaving.Contains(projectile))
                    opening.StepOpening(this);
            }
        }

        if (opensSession)
            Session.OpenUpdate();
    }

    /// <summary>
    /// Plays the parts of an update a passage between rooms asks for, with the player and the view left where they
    /// are: the terrain's own changes, the enemies, the enemies' projectiles, the room's objects, each only when
    /// asked. The effects go on with the enemies, and those that hold a place with the enemies' projectiles. What
    /// left or arrived is settled and everything is shown where it stands. What the player holds still
    /// (<see cref="Player.Stops"/>) is held through the passage too: the terrain's changes and the objects with the
    /// room's objects, its moving tiles with its animations, and the enemies' projectiles with what they launch.
    /// </summary>
    /// <param name="terrain">Whether the terrain's changes and moving tiles, the backdrops and the sequences' blocks play.</param>
    /// <param name="enemies">Whether the enemies take their turns, and the effects that hold no place.</param>
    /// <param name="enemyProjectiles">Whether the enemies' shots play, and the effects that hold a place among them.</param>
    /// <param name="objects">Whether the room's objects play.</param>
    public void StepForTransition(bool terrain = false, bool enemies = false, bool enemyProjectiles = false, bool objects = false)
    {
        Stopped held = Player.Stops;
        bool animates = terrain && !held.HasFlag(Stopped.Animations), changes = terrain && !held.HasFlag(Stopped.Objects);
        if (animates)
        {
            Terrain.StepAnimations();
        }

        if (changes)
            Terrain.StepChanges();
        if (animates)
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
            foreach (RoomSequence sequence in _sequences)
                sequence.StepBlocks(this);
        }

        if (changes)
            TakeWhatBroke();

        if (enemies)
        {
            // Through a door the list of who takes a turn is made as the pass begins.
            SettleWhoTakesTurns();
            StepEnemyPass();
            Session.CountEnemyPass();
        }

        bool launches = enemyProjectiles && !held.HasFlag(Stopped.Launched);
        if (launches)
            StepWhatEnemiesLaunched(shotsOnly: true);

        // What has been left to be seen plays on with the enemies; an effect that holds one of the places of what
        // the enemies launch has had its turn among their projectiles.
        if (enemies)
            StepEffects();

        if (objects && !held.HasFlag(Stopped.Objects))
            StepObjects();
        RemoveLeaving();
        CountArriving(counts: launches);
        _launchedHidden = held.HasFlag(Stopped.Launched);
        ShowAll();
    }

    /// <summary>
    /// The effects that hold no place take their turns, in the order they were left. One that holds a place takes
    /// its turn in the order of the places, with everything else that holds one.
    /// </summary>
    private void StepEffects()
    {
        foreach (Effect effect in _effects.ToList())
        {
            if (!effect.HoldsPlace && !_leaving.Contains(effect))
                effect.Step();
        }
    }

    /// <summary>
    /// Has each enemy that took no turn but is in sight on the display play its timeline for the look alone, so a
    /// display wider than the camera's view shows it moving as it would, not pinned in one picture: nothing of play
    /// changes (<see cref="Enemy.AnimateOutOfTurn"/>).
    /// </summary>
    private void AnimateEnemiesOutOfTurn()
    {
        PixelRect shown = Session.Shown.RectOf(Session.Camera);
        int margin = Session.Camera.Screen / 4;
        foreach (Enemy enemy in _enemies)
        {
            int x = enemy.Position.X.Whole, y = enemy.Position.Y.Whole;
            if (!_takingTurns.Contains(enemy) && !_leaving.Contains(enemy)
                && x >= shown.Left - margin && x < shown.Right + margin && y >= shown.Top - margin && y < shown.Bottom + margin)
                enemy.AnimateOutOfTurn();
        }
    }

    /// <summary>
    /// The enemies' pass: each enemy settled to take a turn on this update takes it (<see cref="SettleWhoTakesTurns"/>), and
    /// each object that acts with the enemies, all in the order of their ranks. One that acts with the room's objects waits
    /// for theirs.
    /// </summary>
    private void StepEnemyPass()
    {
        foreach (IRoomEntity entity in _enemyPass.ToList())
        {
            if (_leaving.Contains(entity))
                continue;
            if (entity is Enemy enemy)
            {
                // One that acts with the room's objects takes its turn with them.
                if (!enemy.ActsWithObjects && _takingTurns.Contains(enemy))
                    enemy.Step();
            }
            else
            {
                // An object that takes its turn only in view takes none outside the window, as an enemy does not.
                var roomObject = (RoomObject)entity;
                if (!roomObject.TurnsOnlyInView || _objectsInView.Contains(roomObject))
                    roomObject.Step();
            }
        }
    }

    /// <summary>
    /// What the enemies have launched and left takes its turns: first every projectile not the player's that holds no
    /// place, in the order launched, and then whatever holds a place, their shots, the remains of the destroyed, the
    /// pickups and the effects left to hold one, in the order of the places. What takes the place of something that
    /// has just had its turn, as a pickup takes that of the remains that leave it, waits for the next update.
    /// </summary>
    /// <param name="shotsOnly">Whether only the projectiles, and the effects that hold a place as they do, take a turn.</param>
    private void StepWhatEnemiesLaunched(bool shotsOnly = false)
    {
        // What took a place over since the last turns were taken has waited its update.
        _takenOver.Clear();
        var turned = new HashSet<IRoomEntity>();
        _launched.TakeTurns(TakeTurn);
        _uncounted.TakeTurns(TakeTurn);

        void TakeTurn(IRoomEntity thing)
        {
            if (_leaving.Contains(thing) || _takenOver.Contains(thing) || !turned.Add(thing))
                return;
            switch (thing)
            {
                case Projectile projectile:
                    projectile.Step();
                    break;
                case Pickup pickup when !shotsOnly:
                    pickup.Step();
                    break;
                case Remains remains when !shotsOnly:
                    remains.Step();
                    break;
                case Effect effect:
                    effect.Step();
                    break;
            }
        }

        _takenOver.Clear();
        JoinArrived();
    }

    /// <summary>What has taken over a place during the turns being taken, and so waits for the next update's.</summary>
    private readonly HashSet<IRoomEntity> _takenOver = [];

    /// <summary>
    /// Whether <paramref name="entity"/> has just taken over the place of something that left it, since the turns were
    /// last taken: in its place (<see cref="SpawnInPlaceOf"/>), or given the place whose turn was being taken (<see cref="Spawn(Node2D)"/>).
    /// </summary>
    /// <param name="entity">What has just come into the room.</param>
    public bool TakesOverPlace(IRoomEntity entity) => _takenOver.Contains(entity);

    /// <summary>
    /// Whether something holds one of the room's places for what the enemies launch and leave: a pickup, the remains
    /// of the destroyed, a projectile that is not the player's, and an effect whose leaver said so.
    /// </summary>
    /// <param name="entity">Anything that lives in a room, in it or about to be.</param>
    private static bool HoldsPlace(IRoomEntity entity) =>
        entity is Pickup or Remains or Projectile { Side: not HitSide.Player } or Effect { HoldsPlace: true };

    /// <summary>Where something the enemies launched or left is kept: among the room's count, or uncounted.</summary>
    private LaunchedThings PlacesFor(IRoomEntity entity) => entity is Projectile { TakesNoPlace: true } ? _uncounted : _launched;

    /// <summary>Whether the room has room for something more the enemies launch or leave.</summary>
    public bool HasFreePlace => _launched.HasRoom;

    /// <summary>Everything counted among what the room's enemies launch and leave, in the order of their turns.</summary>
    public IReadOnlyList<IRoomEntity> PlaceHolders => _launched.InTurn();

    /// <summary>The enemies' projectiles in the order they are tried: that of their places.</summary>
    private List<Projectile> EnemyShotsInTurn() =>
        [.. LaunchedInTurn().OfType<Projectile>().Where(projectile => projectile.Side == HitSide.Enemies)];

    /// <summary>The room's objects take their turns, all but those that act with the enemies.</summary>
    private void StepObjects()
    {
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.Step();
        }

        // An enemy that acts with the room's objects takes its whole turn after them, wherever the view is.
        foreach (Enemy enemy in _enemies.ToList())
        {
            if (enemy.ActsWithObjects && !_leaving.Contains(enemy))
                enemy.Step();
        }
    }

    /// <summary>What a blow that stops play holds still (<see cref="StopBriefly"/>): all that acts, and not the room's surroundings, nor what was launched, which is hidden while it is held.</summary>
    public const Stopped HeldByABlow = Stopped.Player | Stopped.Enemies | Stopped.PlayerShots | Stopped.Objects | Stopped.Animations;

    /// <summary>The updates play is still stopped for by a blow.</summary>
    private Countdown _briefStop = Countdown.Over;

    /// <summary>Whether a blow is holding play stopped.</summary>
    public bool IsStoppedBriefly => _briefStop.IsRunning;

    /// <summary>
    /// Stops play for a few updates from the next, as a blow lands: what acts is held still (<see cref="HeldByABlow"/>)
    /// and then goes on from where it was. Asked again while play is stopped, the longer of the two is kept.
    /// </summary>
    /// <param name="updates">How many updates, 0 or more.</param>
    public void StopBriefly(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (updates > _briefStop.Remaining)
            _briefStop = Countdown.Of(updates);
    }

    /// <summary>Shows everything where it stands, with the room where the view has it: for whoever has moved the view or the player outside an update.</summary>
    public void ShowNow()
    {
        ShowAll();
        ShownAtOnce();
    }

    /// <summary>
    /// Where things are shown finely, has everything of the room drawn where it now is, and not between that and where
    /// it was: it was put there outside an update, as a room is set up or a passage moves the view, and went no way
    /// between the two.
    /// </summary>
    private void ShownAtOnce()
    {
        if (EntityNode.ShownFinely && IsInsideTree())
            ResetPhysicsInterpolation();
    }

    /// <summary>
    /// Adds something to the room later: once everything in <paramref name="after"/> has left the room, and then
    /// <paramref name="updates"/> updates on, counting only those on which what the enemies launch plays. The room owns it until then, and frees it if the room is left first.
    /// It joins as what the enemies launch and leave take their turns on the update it is due, after them: what plays
    /// later in that update, as a great blast does, finds it there.
    /// </summary>
    /// <param name="node">What is to join, already set as it is to begin.</param>
    /// <param name="after">What must have left the room before the count begins; empty for nothing.</param>
    /// <param name="updates">How many updates it waits after that; zero for none.</param>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public void SpawnLater(Node2D node, IEnumerable<Node> after, int updates)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (node is not IRoomEntity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _arriving.Add((node, [.. after], updates));
    }

    /// <summary>
    /// Counts down what is waiting to be added to the room, as the update ends. The wait after what it waited on has
    /// gone is held by a spent drop, one of what the enemies launch and leave: it is counted only when
    /// <paramref name="counts"/> says those play on this update.
    /// </summary>
    /// <param name="counts">Whether what the enemies launch and leave plays on this update.</param>
    private void CountArriving(bool counts)
    {
        if (!counts)
            return;
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) == 0 && updates > 0)
                _arriving[index] = (node, after, updates - 1);
        }
    }

    /// <summary>
    /// Adds what is due of what waits to be added: as if each were one of them waiting out its count, at
    /// the end of its count, among what the enemies launch and leave, so it is in the room for the rest of the update.
    /// </summary>
    private void JoinArrived()
    {
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) > 0 || updates > 0)
                continue;
            _arriving.RemoveAt(index);
            Spawn(node);
        }
    }

    /// <summary>How many of what something waits for are still in the room, forgetting those that have left.</summary>
    /// <param name="after">What it waits for; those that have left are taken out of the list.</param>
    private int LeftToWaitFor(List<Node> after)
    {
        after.RemoveAll(waited => !IsInstanceValid(waited) || waited.GetParent() != this);
        return after.Count;
    }

    /// <summary>
    /// Adds something to the room while it is being played. It first takes part in the phase after the one it was added
    /// in. Something that holds one of the places of what the enemies launch and leave is not added when the room has
    /// none free: it is done with, and this returns false. One the keeping says has the turn under way
    /// (<see cref="LaunchedThings.HasTurnUnderWay"/>) takes that turn over (<see cref="TakesOverPlace"/>).
    /// </summary>
    /// <param name="node">What is to join, already set as it is to begin; it is freed when there is no place for it.</param>
    /// <returns>Whether it joined the room.</returns>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public bool Spawn(Node2D node)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        if (HoldsPlace(entity))
        {
            if (!PlacesFor(entity).TryAdd(entity))
            {
                node.QueueFree();
                return false;
            }

            if (_launched.HasTurnUnderWay(entity))
                _takenOver.Add(entity);
        }

        AddChild(node);
        Join(entity);
        return true;
    }

    /// <summary>
    /// Adds something to the room in the place of <paramref name="leaving"/>, which is taken out of the room: what is
    /// added holds the place the other held, and waits for the next update for its first turn.
    /// </summary>
    /// <param name="leaving">What holds one of the room's places now.</param>
    /// <param name="node">What is to join in its stead, already set as it is to begin.</param>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public void SpawnInPlaceOf(IRoomEntity leaving, Node2D node)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _launched.Replace(leaving, entity);
        _takenOver.Add(entity);
        Remove(leaving);
        AddChild(node);
        Join(entity);
    }

    /// <summary>
    /// Has a free place of the room held, for the pause of a spent drop (<see cref="GameDefinition.SpentDropUpdates"/>),
    /// by something that shows nothing at <paramref name="at"/>: what a drop that rolled nothing leaves where it was
    /// to be a thing of its own. With no pause, or no place free, nothing is held.
    /// </summary>
    /// <param name="at">Where the drop would have lain, which the place is left with for its next holder.</param>
    public void HoldFreePlace(PixelPosition at)
    {
        int updates = Session.Definition.SpentDropUpdates;
        if (updates > 0)
            Spawn(Effect.HoldingPlace(at, updates));
    }

    /// <summary>
    /// Takes a spent drop out of the room and has the place it held go on being held, for the pause the game's
    /// definition gives (<see cref="GameDefinition.SpentDropUpdates"/>), by something that shows nothing. With no
    /// pause it is only taken out.
    /// </summary>
    /// <param name="spent">The drop, taken or run out; one that holds no place is only taken out.</param>
    /// <param name="at">Where what holds its place on stands, showing nothing.</param>
    public void HoldPlaceOf(IRoomEntity spent, PixelPosition at)
    {
        int updates = Session.Definition.SpentDropUpdates;
        if (updates > 0 && _launched.Has(spent))
            SpawnInPlaceOf(spent, Effect.HoldingPlace(at, updates));
        else
            Remove(spent);
    }

    /// <summary>
    /// Takes something out of the room. It is out of play at once, and is gone from the room at the end of the update.
    /// </summary>
    /// <param name="entity">What is to go; it is freed as the update ends. Taken out twice, it goes once.</param>
    public void Remove(IRoomEntity entity)
    {
        if (!_leaving.Contains(entity))
            _leaving.Add(entity);

        // The place it held is free at once, for whatever is made next.
        PlacesFor(entity).Remove(entity);
    }

    /// <summary>Whether something has been taken out of the room during this update.</summary>
    /// <param name="entity">Something still listed in the room.</param>
    public bool IsLeaving(IRoomEntity entity) => _leaving.Contains(entity);

    /// <summary>How the room was entered this time.</summary>
    public RoomEntry? Entry { get; private set; }

    /// <summary>
    /// The turn the room is shown with, or null while it is level. The player and the room's objects are drawn where
    /// the turn puts them; where they are, and everything that acts on it, is unchanged.
    /// </summary>
    public RoomTurn? ShownTurn { get; set; }

    /// <summary>Records that the thing placed in the room under <paramref name="name"/> is gone: dead, or opened.</summary>
    /// <param name="name">The thing's name in the room's file. It is remembered until the room is next set up.</param>
    public void MarkGone(string name) => _gone.Add(name);

    /// <summary>Whether the thing placed in the room under <paramref name="name"/> is gone.</summary>
    /// <param name="name">The thing's name in the room's file.</param>
    public bool IsGone(string name) => _gone.Contains(name);

    /// <summary>Records that the enemy placed in the room under <paramref name="name"/> has been hurt.</summary>
    /// <param name="name">The enemy's name in the room's file. It is remembered until the room is next set up.</param>
    public void MarkHurt(string name) => _hurt.Add(name);

    /// <summary>Whether the enemy placed in the room under <paramref name="name"/> has been hurt since the room was set up.</summary>
    /// <param name="name">The enemy's name in the room's file.</param>
    public bool WasHurt(string name) => _hurt.Contains(name);

    /// <summary>Records that the player has taken an item in the room.</summary>
    public void MarkItemTaken() => ItemWasTaken = true;

    /// <summary>Whether the player has taken an item in the room since it was set up.</summary>
    public bool ItemWasTaken { get; private set; }

    /// <summary>
    /// The owner of <paramref name="hurtbox"/> where a hit from <paramref name="side"/> can land on it: one that takes hits
    /// from that side and is not leaving the room; none otherwise. Nothing is hit by asking.
    /// </summary>
    /// <param name="hurtbox">The hurtbox.</param>
    /// <param name="side">The side the hit would be from.</param>
    public IHittable? HittableBy(Collider hurtbox, HitSide side) =>
        hurtbox.CollisionOwner is IHittable target && target.IsHitBy(side) && !(target is IRoomEntity entity && _leaving.Contains(entity)) ? target : null;

    /// <summary>
    /// Lands a hit on everything that can be hit within <paramref name="area"/>: each owner of a hurtbox there that
    /// takes hits from the hit's side, once, in the order the hurtboxes were registered. Each decides what the hit
    /// does to it. An owner whose part takes no notice of the hit (<see cref="HitResult.Ignored"/>) is tried again by
    /// its next part there: the hit has not landed on it yet. Each is given back with the part the hit landed on and
    /// its answer.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="area">Where it lands, in room pixels.</param>
    /// <param name="from">Whatever delivers the hit, which it never lands on.</param>
    /// <param name="skipping">Targets the hit passes over, such as those a piercing shot has already hurt.</param>
    /// <param name="landsOn">Which targets the hit is tried against at all; every one, when null.</param>
    public IReadOnlyList<(IHittable Target, Collider Part, HitResult Result)> DeliverHit(
        Hit hit, PixelRect area, ICollisionOwner? from = null, IReadOnlySet<IHittable>? skipping = null, Func<IHittable, bool>? landsOn = null)
    {
        var results = new List<(IHittable, Collider, HitResult)>();
        var seen = new HashSet<ICollisionOwner>();
        foreach (Collider hurtbox in Collision.Overlapping(area, ColliderRole.Hurtbox, except: from))
        {
            ICollisionOwner owner = hurtbox.CollisionOwner;
            if (HittableBy(hurtbox, hit.Side) is not { } target || seen.Contains(owner))
                continue;
            if (skipping is not null && skipping.Contains(target))
                continue;
            if (landsOn is not null && !landsOn(target))
                continue;
            HitResult result = target.TakeHit(hit, hurtbox);
            if (result != HitResult.Ignored)
                seen.Add(owner);
            results.Add((target, hurtbox, result));
        }

        return results;
    }

    /// <summary>
    /// Tries the player's shots against one enemy, each where it stands, in the order they are in the room: every
    /// one, or, where the game's enemies answer one shot on a turn (<see cref="Core.PlayRules.EnemyAnswersOneShotATurn"/>),
    /// until one is answered, by being ignored too, the shots after it not tried against it then. An enemy asks
    /// this in its own turn, before it acts: the player's shots do not hit enemies as they move.
    /// </summary>
    /// <param name="enemy">The enemy whose turn it is.</param>
    internal void TryPlayerShotsAgainst(Enemy enemy)
    {
        // They are tried in the order of their places; where the game's enemies answer one shot a turn, the first that
        // meets the enemy is the only one this turn.
        bool oneATurn = Session.Definition.PlayRules.EnemyAnswersOneShotATurn;
        foreach (Projectile projectile in PlayerShotsInPlaceOrder())
        {
            if (!_leaving.Contains(projectile) && projectile.MeetEnemy(enemy) && oneATurn)
                return;
        }
    }

    /// <summary>The player's shots, in the order they are tried (<see cref="ShotPools.InOrderTried"/>).</summary>
    private List<Projectile> PlayerShotsInPlaceOrder() =>
        [.. Player.Weapons.Pools.InOrderTried(_projectiles.Where(projectile => projectile.Side == HitSide.Player))];

    /// <summary>
    /// Plays a change to the terrain that takes some updates. The room steps it once an update until it is over,
    /// whatever becomes of whoever set it off.
    /// </summary>
    /// <param name="change">The change, at its start; the room holds it until it is over.</param>
    public void Play(PatchSequence change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _terrainChanges.Add(change);
    }

    /// <summary>
    /// The ongoing damage the room does at <paramref name="point"/> this update, each amount with its source's name:
    /// none from what <paramref name="held"/> holds still.
    /// </summary>
    /// <param name="point">The place asked about, which the liquid hurts only under its surface.</param>
    /// <param name="held">The groups held still on this update.</param>
    /// <returns>The name of each source and what it takes this update, in hundredths of a point of energy: the effects' first, then the liquid's.</returns>
    public IEnumerable<(string Source, int Hundredths)> OngoingDamageAt(PixelPosition point, Stopped held)
    {
        // The room's effects first, which take their turn before anything in the room acts, and then its liquid.
        foreach (RoomEffect effect in _roomEffects)
        {
            if (effect.IsActive && effect.DamageHundredths > 0 && !held.HasFlag(effect.HeldBy))
                yield return (effect.EffectName, effect.DamageHundredths);
        }

        if (Liquid is not null && Liquid.Type.DamageHundredths > 0 && !held.HasFlag(Stopped.Surroundings) && Liquid.IsSubmerged(point))
            yield return (Liquid.Type.Name, Liquid.Type.DamageHundredths);
    }

    /// <summary>How hard the room is shaking right now; zero when it is still.</summary>
    public int ShakeStrength => _roomEffects.OfType<Earthquake>().FirstOrDefault(quake => quake.IsShaking)?.Strength ?? 0;

    /// <summary>
    /// Whether the room has just begun to shake as <paramref name="shake"/> says: a shake of that strength, length,
    /// way and reach was started on this update and has not yet taken an update of its own. For what answers one kind of
    /// shake, as it starts, and no other.
    /// </summary>
    /// <param name="shake">The one kind of shake asked about, which must agree in all four.</param>
    public bool HasJustBegunShaking(RoomShake shake)
    {
        ArgumentNullException.ThrowIfNull(shake);
        return _roomEffects.OfType<Earthquake>().Any(quake =>
            quake.HasJustBegun && quake.Strength == shake.Strength && quake.Updates == shake.Updates && quake.Way == shake.Way
            && quake.Reach == shake.Reach);
    }

    /// <summary>
    /// Starts the room shaking: so hard, for so long, thrown which way, and what of it is thrown (its tiles, its
    /// backdrops, what its enemies have launched and left). A room with no earthquake of its own is given one.
    /// </summary>
    /// <param name="strength">How hard, in pixels it is thrown.</param>
    /// <param name="updates">For how many updates, sixty to a second.</param>
    /// <param name="way">Which way it is thrown.</param>
    /// <param name="reach">What of the room is thrown.</param>
    [ForMods]
    public void Shake(int strength, int updates, ShakeWay way, ShakeReach reach) => OwnEarthquake().Shake(strength, updates, way, reach);

    /// <summary>
    /// Hands the player those of their own shots that meet them this update (<see cref="Projectile.TurnOnLauncher"/>),
    /// where there are any.
    /// </summary>
    private void MeetPlayerWithOwnShots()
    {
        long now = Session.Clock.Updates;
        List<Projectile>? turned = null;
        foreach (Projectile projectile in _projectiles)
        {
            if (projectile.Side == HitSide.Player && ReferenceEquals(projectile.Launcher, Player) && !_leaving.Contains(projectile)
                && projectile.MeetsLauncherAt(now))
            {
                (turned ??= []).Add(projectile);
            }
        }

        if (turned is not null)
            Player.MeetOwnShots(turned);
    }

    /// <summary>
    /// Keeps the room shaking for at least so many updates more without starting its shake over
    /// (<see cref="Earthquake.Sustain"/>). A room with no earthquake of its own is given one.
    /// </summary>
    /// <param name="strength">How many pixels to either side what it reaches is thrown.</param>
    /// <param name="atLeast">The least updates it goes on after this one is asked, a power of two.</param>
    /// <param name="way">Whether things are thrown across, down or both.</param>
    /// <param name="reach">What of the room is thrown.</param>
    public void SustainShake(int strength, int atLeast, ShakeWay way, ShakeReach reach) =>
        OwnEarthquake().Sustain(strength, atLeast, way, reach, Session.Definition.PlayRules.ShakeSustainedInRounds);

    /// <summary>
    /// Changes the look of the room's shake, leaving its run (<see cref="Earthquake.Change"/>): what is running goes
    /// on with it, and a still room keeps it for whatever next runs its shake. A room with no earthquake of its own
    /// is given one.
    /// </summary>
    /// <param name="strength">How many pixels to either side what it reaches is thrown.</param>
    /// <param name="way">Whether things are thrown across, down or both.</param>
    /// <param name="reach">What of the room is thrown.</param>
    public void ChangeShake(int strength, ShakeWay way, ShakeReach reach) => OwnEarthquake().Change(strength, way, reach);

    /// <summary>
    /// Runs the room's shake for so many updates with the look it has (<see cref="Earthquake.RunFor"/>); none stills
    /// the room, its look kept. A room with no earthquake of its own is given one.
    /// </summary>
    /// <param name="updates">How long it goes on from now, in place of whatever was left of it; zero stills the room.</param>
    public void RunShake(int updates) => OwnEarthquake().RunFor(updates);

    /// <summary>
    /// Runs the room's shake with the look it has and no length, until something gives it one
    /// (<see cref="Earthquake.RunOn"/>). A room with no earthquake of its own is given one.
    /// </summary>
    public void RunShakeOn() => OwnEarthquake().RunOn();

    /// <summary>
    /// Takes its length from the room's shake, which goes on from where it is until something gives it one
    /// (<see cref="Earthquake.KeepOn"/>). A room with no earthquake of its own is given one.
    /// </summary>
    public void KeepShakeOn() => OwnEarthquake().KeepOn();

    /// <summary>The room's earthquake, made where it has none.</summary>
    private Earthquake OwnEarthquake()
    {
        Earthquake? quake = _roomEffects.OfType<Earthquake>().FirstOrDefault();
        if (quake is null)
        {
            quake = new Earthquake { Name = "Earthquake", EffectName = "earthquake", StartsActive = false };
            AddChild(quake);
            quake.Setup(this);
            _roomEffects.Add(quake);
        }

        return quake;
    }

    /// <summary>
    /// Shows a change of colours on the room's own pictures, its terrain, its backdrops and the things that are part
    /// of it (<see cref="Objects.Fixture"/>: a statue, a tank, a doorway, each a piece of the room drawn as one thing), at
    /// once, in place of whatever <paramref name="source"/> last asked for there: what something does to the room's
    /// colours in its own turn, or as the room is set up, shown on the update it is done. Each is changed only by what
    /// the change lists for the places its pictures lie in. <see cref="ColourChange.None"/> takes back what the source
    /// asked for.
    /// </summary>
    /// <param name="source">What asks, by a name of its own, so that the changes of several stand beside each other.</param>
    /// <param name="change">The change of colours it asks for now.</param>
    public void Recolour(string source, ColourChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        change.ShowOn(Terrain, source);
        foreach (Backdrop backdrop in _backdrops)
            change.ShowOn(backdrop, source);
        foreach (Objects.Fixture fixture in GetChildren().OfType<Objects.Fixture>())
        {
            foreach (IRecoloured part in fixture.FindChildren("*", owned: false).OfType<IRecoloured>())
                change.ShowOn(part, source);
        }
    }

    /// <summary>
    /// Shows or hides the pictures behind the room (its backdrops): a player's scope that sees through the room hides
    /// them while it looks, what it reveals shown in their place. A floor (<see cref="TurningFloor"/>) is the picture
    /// of the room's rock, not its background: it stays (#4688, where a whole lift shaft went, floor and all).
    /// </summary>
    /// <param name="shown">True to show them, false to hide them.</param>
    [ForMods]
    public void ShowBackdrops(bool shown)
    {
        foreach (Backdrop backdrop in _backdrops.Where(backdrop => backdrop is not TurningFloor))
            backdrop.Visible = shown;
    }

    /// <summary>
    /// The parts within <paramref name="area"/> (the room's pixels) of its backdrops that scroll with it, each where it
    /// lies in the room and where it is taken from in its picture: the rock of a room drawn behind it, for a scope that
    /// sees it (<see cref="Backdrop.PartsScrollingWithRoom"/>).
    /// </summary>
    /// <param name="area">The part of the room asked about, in its pixels.</param>
    public IEnumerable<(Texture2D Picture, Rect2 To, Rect2 From)> BackdropPartsScrollingWithRoom(Rect2 area) =>
        _backdrops.Where(backdrop => backdrop is not TurningFloor).SelectMany(backdrop => backdrop.PartsScrollingWithRoom(area));

    /// <summary>
    /// Adds a room-wide condition to the room while it is being played: whatever starts one that the room's scene does
    /// not place. It is the room's from then on, set up at once and stepped with the room's other effects from the
    /// next update that steps them.
    /// </summary>
    /// <param name="effect">The condition, in no scene yet and not set up.</param>
    public void AddEffect(RoomEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        AddChild(effect);
        effect.Setup(this);
        _roomEffects.Add(effect);
    }

    /// <summary>
    /// Gives the room's terrain up as the room is left, to whoever goes on showing it: a door's passage keeps the
    /// screen of the room left in sight while the next scrolls in. The terrain is taken out of the room and is the
    /// taker's to place and to free. The room is done with after this: it is taken down and freed, and nothing more
    /// is asked of it.
    /// </summary>
    public Terrain ReleaseTerrain()
    {
        Terrain terrain = Terrain;
        RemoveChild(terrain);
        return terrain;
    }

    /// <summary>
    /// Takes the room down as it is left: the player is taken out of it to go on to the next room, and everything else
    /// goes with the room.
    /// </summary>
    public void Teardown()
    {
        _launched.RoomLeft();
        if (_player is not null && _player.GetParent() == this)
        {
            // A player whose entering failed, a mod's values for them unreadable, never entered, and has nothing to
            // leave (#5181).
            if (_playerEntered)
            {
                _player.OnLeavingRoom(this);
                foreach (Collider collider in EntityNode.CollidersOf(_player))
                    Collision.Unregister(collider);
            }

            RemoveChild(_player);
        }

        _playerEntered = false;

        foreach ((Node2D node, _, _) in _arriving)
            node.Free();
        _arriving.Clear();
    }

    /// <summary>
    /// The enemies that take a turn on the update being played. It is settled once, as the update opens and before
    /// the player's input, from where each enemy stands, whether it is frozen and where the view lies then: an enemy
    /// that something moves across the edge of the view's
    /// reach later in the update is not asked again until the next.
    /// </summary>
    private readonly HashSet<Enemy> _takingTurns = [];

    /// <summary>
    /// The objects that take their turn only in view (<see cref="RoomObject.TurnsOnlyInView"/>) and lie within the
    /// window on the update being played, settled with the enemies.
    /// </summary>
    private readonly HashSet<RoomObject> _objectsInView = [];

    /// <summary>Settles which enemies, and which objects that take their turn only in view, take a turn on this update.</summary>
    private void SettleWhoTakesTurns()
    {
        _takingTurns.Clear();
        foreach (Enemy enemy in _enemies)
        {
            if (IsActive(enemy))
                _takingTurns.Add(enemy);
        }

        _objectsInView.Clear();
        foreach (RoomObject roomObject in _objects)
        {
            if (roomObject.TurnsOnlyInView && IsWithinTurnReach(roomObject.Position, roomObject.TurnHalfWidth))
                _objectsInView.Add(roomObject);
        }
    }

    /// <summary>
    /// Whether the terrain leaves a clear line from one place to another: no pixel of the straight line between them,
    /// its two ends among them, lies in solid terrain. Sloped ground is solid only where its shape is. Solids that are
    /// no part of the room do not count.
    /// </summary>
    public bool HasClearLine(PixelPosition from, PixelPosition to)
    {
        ITerrainShape terrain = Collision.Terrain;
        int x = from.X.Whole, y = from.Y.Whole, endX = to.X.Whole, endY = to.Y.Whole;
        int across = Math.Abs(endX - x), down = -Math.Abs(endY - y);
        int stepX = x < endX ? 1 : -1, stepY = y < endY ? 1 : -1;
        int error = across + down;
        while (true)
        {
            if (terrain.IsSolidIn(new PixelRect(x, y, 1, 1), SlopeTreatment.Climb))
                return false;
            if (x == endX && y == endY)
                return true;
            int twice = 2 * error;
            if (twice >= down)
            {
                error += down;
                x += stepX;
            }

            if (twice <= across)
            {
                error += across;
                y += stepY;
            }
        }
    }

    /// <summary>
    /// Whether the point lies in view (<see cref="GameSession.ThingsView"/>), the view widened by
    /// <paramref name="margin"/> pixels on every side. The edges count as within, the right and the bottom too.
    /// </summary>
    public bool IsInView(int x, int y, int margin = 0)
    {
        PixelRect view = Session.ThingsView;
        return x >= view.Left - margin && x <= view.Right + margin && y >= view.Top - margin && y <= view.Bottom + margin;
    }

    /// <summary>Whether <paramref name="place"/> lies in view, the view widened by <paramref name="margin"/> pixels on every side.</summary>
    public bool IsInView(PixelPosition place, int margin = 0) => IsInView(place.X.Whole, place.Y.Whole, margin);

    /// <summary>
    /// Whether any of <paramref name="rect"/> lies in view, the view widened by <paramref name="margin"/> pixels on
    /// every side. One that only touches the view's edge counts as within.
    /// </summary>
    public bool IsInView(PixelRect rect, int margin = 0)
    {
        PixelRect view = Session.ThingsView;
        return rect.Right >= view.Left - margin && rect.Left <= view.Right + margin && rect.Bottom >= view.Top - margin && rect.Top <= view.Bottom + margin;
    }

    /// <summary>
    /// Whether an enemy takes its turn this update: one that is always active or frozen does, and otherwise one whose
    /// middle lies within the view of play (<see cref="GameSession.PlayView"/>) widened as the game's definition says, and to either side by the enemy's own
    /// half-width besides. The edges count as within.
    /// </summary>
    /// <param name="enemy">An enemy of the room's, as it stands now.</param>
    private bool IsActive(Enemy enemy) => enemy.AlwaysActive || enemy.IsFrozen || IsWithinTurnReach(enemy);

    /// <summary>
    /// Whether an enemy's middle lies within the window in which enemies take their turns: the view widened as the
    /// game's definition says, and to either side by the enemy's own half-width besides. The edges count as within.
    /// </summary>
    /// <param name="enemy">An enemy of the room's, as it stands now.</param>
    internal bool IsWithinTurnReach(Enemy enemy) => IsWithinTurnReach(enemy.Position, enemy.BodyHalfWidth);

    /// <summary>
    /// Whether <paramref name="place"/> lies within the window in which enemies take their turns, widened to either
    /// side by <paramref name="halfWidth"/>. The edges count as within.
    /// </summary>
    /// <param name="place">A place in the room, of which only the whole pixels count.</param>
    /// <param name="halfWidth">How many pixels further to either side the window reaches for what stands there.</param>
    private bool IsWithinTurnReach(PixelPosition place, int halfWidth)
    {
        PixelRect view = Session.PlayView;
        GameDefinition game = Session.Definition;
        int across = halfWidth + game.EnemyTurnMarginAcross;
        int x = place.X.Whole, y = place.Y.Whole;
        return x >= view.Left - across && x <= view.Left + view.Width + across &&
            y >= view.Top - game.EnemyTurnMarginAbove && y <= view.Top + view.Height + game.EnemyTurnMarginBelow;
    }

    /// <summary>
    /// Brings in what a way in left to enter later (<see cref="RoomEntry.EnemiesEnterLater"/>): each enters now, in
    /// the order it is placed. With nothing left to enter it does nothing.
    /// </summary>
    public void BringInEnemies()
    {
        foreach (IRoomEntity entity in _enemiesToEnter)
            Join(entity);
        _enemiesToEnter.Clear();
    }

    /// <summary>Makes something part of the room: registers its colliders, lists it, and tells it it has entered.</summary>
    /// <param name="entity">What joins: a node already beneath the room in the scene, holding a place already if it is of a kind that does.</param>
    private void Join(IRoomEntity entity)
    {
        switch (entity)
        {
            case Enemy enemy:
                JoinEnemyPass(enemy);
                long rank = _turnRanks[enemy];
                int before = _enemies.FindIndex(other => _turnRanks[other] > rank);
                _enemies.Insert(before < 0 ? _enemies.Count : before, enemy);
                break;
            case Projectile projectile:
                _projectiles.Add(projectile);
                break;
            case Pickup pickup:
                _pickups.Add(pickup);
                break;
            case Effect effect:
                _effects.Add(effect);
                break;
            case Remains remains:
                _remains.Add(remains);
                break;
            case RoomObject roomObject:
                _objects.Add(roomObject);
                if (roomObject.ActsWithEnemies)
                    JoinEnemyPass(roomObject);
                break;
        }

        // The thing enters first, since entering is when it sizes or makes its colliders; then they are registered.
        entity.EnterRoom(this);
        foreach (Collider collider in EntityNode.CollidersOf((Node)entity))
            Collision.Register(collider);
    }

    /// <summary>Puts the player where their way in says.</summary>
    /// <param name="entry">Their way in: a place of its own, or the name of an exit or another thing of the room to arrive at.</param>
    /// <exception cref="InvalidOperationException">The room has nothing of that name, or what it has stands nowhere.</exception>
    private void PlacePlayer(RoomEntry entry)
    {
        if ((entry.At ?? entry.AtFoundBy?.Invoke(this)) is { } at)
        {
            // Put at a place of their own, the player has still come in by the exit the entry names, if it names one.
            _arrivedAt = entry.EntryPoint.Length > 0 ? GetNodeOrNull(entry.EntryPoint) as RoomExit : null;
            Player.Arrive(at, entry.Velocity, entry.Facing);
            return;
        }

        Node point = GetNodeOrNull(entry.EntryPoint)
            ?? throw new InvalidOperationException($"The room \"{Name}\" has no entry point named \"{entry.EntryPoint}\".");
        _arrivedAt = point as RoomExit;
        PixelPosition place = point switch
        {
            RoomExit exit => exit.ArrivalPoint,
            IRoomEntity entity and Node2D placed => EntityNode.StartingPlace(placed, entity.Position),
            Node2D node => EntityNode.PlaceOf(node),
            _ => throw new InvalidOperationException($"The entry point \"{entry.EntryPoint}\" has no place in the room."),
        };
        Player.Arrive(place, entry.Velocity, entry.Facing);
    }

    /// <summary>Takes everything that left during the update out of the room for good.</summary>
    private void RemoveLeaving()
    {
        foreach (IRoomEntity entity in _leaving)
        {
            var node = (Node)entity;
            foreach (Collider collider in EntityNode.CollidersOf(node))
                Collision.Unregister(collider);
            switch (entity)
            {
                case Enemy enemy:
                    _enemies.Remove(enemy);
                    LeaveEnemyPass(enemy);
                    break;
                case Projectile projectile:
                    _projectiles.Remove(projectile);
                    Looks?.LeaveDrawn(projectile);
                    break;
                case Pickup pickup:
                    _pickups.Remove(pickup);
                    Looks?.LeaveDrawn(pickup);
                    break;
                case Effect effect:
                    _effects.Remove(effect);
                    Looks?.LeaveDrawn(effect);
                    break;
                case Remains remains:
                    _remains.Remove(remains);
                    Looks?.LeaveDrawn(remains);
                    break;
                case RoomObject roomObject:
                    _objects.Remove(roomObject);
                    LeaveEnemyPass(roomObject);
                    if (roomObject is Engine.Looks.IDrawnByLook drawn)
                        Looks?.LeavePlaced(drawn);
                    break;
            }

            RemoveChild(node);
            node.Free();
        }

        _leaving.Clear();
    }

    /// <summary>
    /// Whether the room's map is shown and explored. The version of the room in place may say it is not for as long
    /// as the room lasts (<see cref="RoomVersion.HidesMap"/>), as a boss's room does; the cell the player is in is
    /// then not marked explored.
    /// </summary>
    public bool MapShown => Version is not { HidesMap: true };

    /// <summary>Asks for the sounds of the blocks that have broken since last asked, and records the facts their breaking records.</summary>
    private void TakeWhatBroke()
    {
        foreach ((string sound, Block from) in Terrain.TakeBreakSounds())
            Session.Sounds.Request(sound, channel: "room", from: from);
        foreach (string fact in Terrain.TakeBrokenFacts())
            Session.Progress.Record(fact);
    }

    /// <summary>
    /// Puts up at each exit what the world's layout says stands there (<see cref="WorldLayout.Heads"/>, #4956): its barriers
    /// (<see cref="RoomExit.HeadsOf"/>) are made of that kind, held shut and open by nothing, each there when it was:
    /// a room of two halves has each half's barriers only while the player is in that half. One that was there only as the
    /// player came in by its own exit is there always, beside the doorway, where it is one to be opened and remembered. One
    /// its scene holds (<see cref="ExitHead.SceneHolds"/>) stands as the scene has it.
    /// </summary>
    private void PutUpHeads()
    {
        foreach (RoomExit exit in GetChildren().OfType<RoomExit>())
        {
            if (!Session.Layout.Heads.TryGetValue(new ExitRef(Scene, exit.Name), out ExitHead? head) || head.SceneHolds)
                continue;
            List<Objects.Barrier> barriers = exit.HeadsOf(GetChildren().OfType<Objects.Barrier>(), _terrain!.TileSize);
            foreach (Objects.Barrier barrier in barriers)
            {
                (barrier.DataFile, barrier.RememberedAs, barrier.PlainOnce) = (head.DataFile, head.RememberedAs, head.PlainOnce);
                (barrier.HeldShutBy, barrier.HeldOpenBy, barrier.Remembered) = (null, null, World.Objects.Barrier.RememberedAsWhat.Plain);
                if (head.RememberedAs.Length > 0 && barrier.PresentWhen is { Kind: ConditionKind.EnteredAt } entered && entered.About == exit.Name)
                {
                    barrier.PresentWhen = null;
                    exit.PutBeside(barrier, _terrain.TileSize);
                }
            }
        }
    }

    /// <summary>
    /// Walls up every exit the world's layout leads nowhere that its scene leads somewhere (#4886), as a world laid out
    /// anew leaves a door no room meets: its doorway takes the tile above it (<see cref="Terrain.WallUp"/>), its head,
    /// a barrier whose corner lies within a tile of the doorway across it, is not there, its tiles as large as the
    /// doorway from the barrier's corner empty air (<see cref="Terrain.ClearToAir"/>), a fixture that is its doorway
    /// (<see cref="Objects.Fixture.DoorwayOf"/>) is not there, and it is no exit of the room.
    /// </summary>
    private void WallUpExitsLeadingNowhere()
    {
        List<RoomExit> walled = [.. GetChildren().OfType<RoomExit>()
            .Where(exit => exit.LeadsToRoom.Length > 0 && Session.Layout.LeadsTo(new ExitRef(Scene, exit.Name)) is null)];
        int size = _terrain!.TileSize;
        foreach (RoomExit exit in walled)
        {
            PixelRect doorway = exit.Area;
            _terrain.WallUp(new Rect2I(doorway.Left / size, doorway.Top / size, doorway.Width / size, doorway.Height / size));
            foreach (Objects.Barrier barrier in GetChildren().OfType<Objects.Barrier>().Where(barrier => RoomExit.StandsAt(exit.Area, PlacedBarrier.Of(barrier), size)).ToList())
            {
                var corner = new Vector2I(Mathf.RoundToInt(((Node2D)barrier).Position.X) / size, Mathf.RoundToInt(((Node2D)barrier).Position.Y) / size);
                _terrain.ClearToAir(new Rect2I(corner, doorway.Width / size, doorway.Height / size));
                RemoveChild(barrier);
                barrier.Free();
            }

            foreach (Objects.Fixture doorwayOfIt in GetChildren().OfType<Objects.Fixture>().Where(fixture => fixture.DoorwayOf == exit.Name.ToString()).ToList())
            {
                RemoveChild(doorwayOfIt);
                doorwayOfIt.Free();
            }

            RemoveChild(exit);
            exit.Free();
        }
    }

    /// <summary>
    /// Records the map cell the player is in as explored, and the cell above it where the area's map says theirs
    /// explores that one too (<see cref="AreaCell"/>), as the lower piece of a sloped hallway does, whose upper corner
    /// is no place to stand in. Nothing is recorded while the player's place lies outside the room's blocks: beyond an
    /// edge they are in no cell of the room's.
    /// </summary>
    private void MarkExplored()
    {
        // A room on no map as authored is on none however the world is laid out, and may be no room of the world at all,
        // as a cinematic's is: its place is not asked for.
        if (Area.Length == 0 || !MapShown)
            return;
        RoomPlace place = Place;
        int x = Player.Position.X.Whole, y = Player.Position.Y.Whole;
        if (x < 0 || y < 0 || x >= Terrain.WidthInPixels || y >= Terrain.HeightInPixels)
            return;
        int column = place.MapCell.X + x / MapCellSize.X, row = place.MapCell.Y + y / MapCellSize.Y;
        Session.Progress.MarkExplored(place.Area, column, row);
        string maps = Session.Definition.AreasFolder;
        if (row > 0 && maps.Length > 0 && AreaMaps.Of(Session, maps, place.Area).CellAt(column, row) is { ExploresAbove: true })
            Session.Progress.MarkExplored(place.Area, column, row - 1);
    }

    /// <summary>
    /// Where in the view the player is kept: how many pixels from its left edge while they face right, and while they
    /// face left. The room's own until something says otherwise for a while (<see cref="KeepPlayerInViewAt"/>).
    /// </summary>
    [Export]
    public Vector2I PlayerInView { get; set; } = new(128, 128);

    /// <summary>How many pixels above the player the view's top makes for while they move up.</summary>
    [Export]
    public int ViewAboveWhileRising { get; set; } = 112;

    /// <summary>How many pixels above the player the view's top makes for while they move any other way.</summary>
    [Export]
    public int ViewAboveOtherwise { get; set; } = 112;

    /// <summary>Whether the view stays where the room holds it and does not follow the player.</summary>
    [Export]
    public bool ViewHeld { get; set; }

    /// <summary>Where the view's top-left corner stands in a room that holds it.</summary>
    [Export]
    public Vector2I ViewHeldAt { get; set; }

    /// <summary>Keeps the player elsewhere in the view until the room is next set up or this is called again: what a boss that fills the view asks for.</summary>
    /// <param name="facingRight">How many pixels from the view's left edge they are kept while they face right.</param>
    /// <param name="facingLeft">How many pixels from the view's left edge they are kept while they face left.</param>
    public void KeepPlayerInViewAt(int facingRight, int facingLeft) => _playerInView = new Vector2I(facingRight, facingLeft);

    /// <summary>Moves the view to follow the player, as far as the room's screens let it, and brings it down to any floor that holds it.</summary>
    /// <param name="frozen">Whether the room's surroundings are held still on this update, which the camera is told as it tracks.</param>
    private void Follow(bool frozen)
    {
        if (ViewHeld)
        {
            Session.Camera.MoveTo(ViewHeldAt.X, ViewHeldAt.Y);
            return;
        }

        if (Player.State is DyingState)
            return;
        if (Player.ViewFollowsSlowly is { } slowly)
        {
            Session.Camera.TrackSlowly(Player.Position, slowly.Step, slowly.Middle, frozen);
        }
        else
        {
            // The view leads a player on the way up, which a rise gravity has slowed to rest or past it still is
            // until their state turns it into a fall: by their own word for it, not by the sign of their speed.
            var tracking = new ViewTracking(
                Player.ViewFacing == Facing.Right ? _playerInView.X : _playerInView.Y,
                Player.IsRising, ViewAboveWhileRising, ViewAboveOtherwise);
            Session.Camera.Track(_playerAtUpdateStart, Player.Position, tracking, frozen);
        }

        foreach (ViewFloor floor in _viewFloors)
        {
            if (floor.IsHolding)
                Session.Camera.KeepAtOrBelow(floor.LowestTop);
        }
    }

    /// <summary>
    /// The area the room is drawn over, in its own pixels: its terrain, and whatever its turning floors cover as they
    /// are now turned, where a floor reaches past the terrain (a tilting shaft's is a plane far wider than its
    /// terrain). What lies behind the room and what is laid over it are drawn only within it; its liquid is drawn
    /// across all the display shows (<see cref="LiquidArea"/>). It is asked each frame, and makes nothing.
    /// </summary>
    public Rect2 DrawnArea
    {
        get
        {
            // A floor cut at the room adds nothing to it.
            var area = new Rect2(0, 0, Terrain.WidthInPixels, Terrain.HeightInPixels);
            foreach (Backdrop backdrop in _backdrops)
            {
                if (backdrop is TurningFloor { Visible: true, CutAtRoom: false, Covers: { } covers })
                    area = area.Merge(covers);
            }

            return area;
        }
    }

    /// <summary>How far across the camera could show of the room from where the player can now get.</summary>
    private ViewReach? _reach;

    /// <summary>Whether the update last played held the room still, so that it is shown with nothing thrown by a shake.</summary>
    private bool _shownStill;

    /// <summary>Whether what the enemies have launched and left was held still on the update last played, and so is not shown.</summary>
    private bool _launchedHidden;

    /// <summary>What was hidden for being held still when the room was last shown, which is shown again once it is not.</summary>
    private readonly HashSet<Node2D> _hiddenLaunched = [];

    /// <summary>
    /// Shows what holds one of the room's places, or hides it while it is held still (<see cref="Stopped.Launched"/>):
    /// what was hidden and is no longer held still, or no longer holds a place, is shown again.
    /// </summary>
    private void ShowLaunched()
    {
        foreach (Node2D shown in _hiddenLaunched)
        {
            if (IsInstanceValid(shown))
                shown.Visible = true;
        }

        _hiddenLaunched.Clear();
        if (!_launchedHidden)
            return;
        foreach (Node2D held in LaunchedInTurn().OfType<Node2D>())
        {
            held.Visible = false;
            _hiddenLaunched.Add(held);
        }
    }

    /// <summary>
    /// The area the room's liquid is drawn across, and any look drawn in its place, in the room's own pixels: all the
    /// display shows, past the room's edges too, so that a liquid's level fills the view however wide it is (#4505).
    /// </summary>
    public PixelRect LiquidArea => Session.Shown.RectOf(Session.Camera);

    /// <summary>Puts every node where its exact place says, with the room where the display has it.</summary>
    private void ShowAll()
    {
        // The tiles changed this update are drawn and lit again, all at once (#4582).
        Terrain.ShowChanges();
        Camera camera = Session.Camera;
        ShownView shown = Session.Shown;
        ViewReach reach = _reach ?? throw NotSetUp();
        reach.Update(Player.Position, _playerInView.X, _playerInView.Y, ViewAboveWhileRising, ViewAboveOtherwise);

        // The reach is what a camera following the player could show: a camera moved by a door's passage, or held by
        // the room, is checked against nothing.
        if (!shown.IsHeld && !ViewHeld)
            reach.Check(camera.View);
        shown.Follow(camera, reach);

        // What lies behind the room and what is laid over it are drawn only within the room's area: of the display,
        // only the part the room covers. Its liquid is drawn across the whole display.
        Rect2 area = DrawnArea;
        PixelRect display = shown.RectOf(camera);
        int left = Math.Max(display.Left, Mathf.FloorToInt(area.Position.X)), top = Math.Max(display.Top, Mathf.FloorToInt(area.Position.Y));
        var onDisplay = new PixelRect(left, top,
            Math.Max(0, Math.Min(display.Right, Mathf.CeilToInt(area.End.X)) - left), Math.Max(0, Math.Min(display.Bottom, Mathf.CeilToInt(area.End.Y)) - top));

        // The room is put on screen where the display has it, the camera's view among it. A shake throws about what
        // it reaches of the room: its tiles, its backdrops, what its enemies have launched and left. The player and the
        // enemies themselves are never thrown, but for what is set in its rock (a carved block that wakes, a door's
        // cap: ISetInRock), shown wherever its tiles are shown: thrown with them, and shifted with them where a wall
        // rattles (Terrain.ShownShift); and on an update the room is held still nothing is thrown.
        Earthquake? quake = _shownStill ? null : _roomEffects.OfType<Earthquake>().FirstOrDefault(quake => quake.IsActive);
        Vector2I thrown = quake?.Thrown ?? Vector2I.Zero;
        Vector2I corner = shown.CornerOf(camera);
        // The room itself is drawn between pixels where things are shown finely; what is placed by the view is placed
        // by its whole corner either way.
        Position = EntityNode.ShownFinely ? -shown.DrawnCornerOf(camera) : new Vector2(-corner.X, -corner.Y);
        Terrain.Thrown = quake is { ThrowsTiles: true } ? thrown : Vector2I.Zero;
        // The room's rock shown turned, where light stops turns with it.
        Terrain.TurnLight(ShownTurn is { } turning
            ? new Transform2D((float)turning.Radians, new Vector2(turning.Centre.X.Whole, turning.Centre.Y.Whole)) * new Transform2D(0, new Vector2(-turning.Centre.X.Whole, -turning.Centre.Y.Whole))
            : Transform2D.Identity);
        // What scrolls more slowly than the room scrolls as the display does, not as the camera does: where the
        // display stands still against the room, so does all of it. Where the camera's view is in the display's
        // middle the two are the same.
        var screenAt = new PixelRect(corner.X, corner.Y, camera.Width, camera.Height);
        BackdropWaveEffect? waver = _roomEffects.OfType<BackdropWaveEffect>().FirstOrDefault(effect => effect.IsActive);
        foreach (Backdrop backdrop in _backdrops)
        {
            backdrop.Follow(corner, quake is { ThrowsBackdrops: true } ? thrown : Vector2I.Zero, area);

            // What lies behind the room wavers as the room's effect for that says, row by row of the screen.
            backdrop.ShowWave(waver?.WaveOver(this, corner.Y, Mathf.FloorToInt(backdrop.Position.Y)));
        }
        foreach (OverlayEffect overlay in _roomEffects.OfType<OverlayEffect>())
            overlay.Follow(screenAt, onDisplay, display);
        Liquid?.Follow(display);
        EntityNode.Show(Player, ShownTurn is { } turn ? turn.Turned(Player.Position) : Player.Position);
        foreach (Enemy enemy in _enemies)
        {
            enemy.ShowPosition();
            if (enemy is ISetInRock)
                ((Node2D)enemy).Position += Terrain.Position;
        }
        foreach (Projectile projectile in _projectiles)
        {
            projectile.ShowPosition();
            // What the player launches is shown with them where the room is shown turned.
            if (ShownTurn is { } launchedTurn && ReferenceEquals(projectile.Launcher, Player))
                EntityNode.Show(projectile, launchedTurn.Turned(projectile.Position));
        }
        foreach (Pickup pickup in _pickups)
            pickup.ShowPosition();
        foreach (Effect effect in _effects)
            effect.ShowPosition();
        foreach (Remains remains in _remains)
            remains.ShowPosition();

        // What the enemies have launched and left, each of which holds one of the room's places, is shown thrown by a
        // shake that reaches it; and while it is held still it is not shown at all.
        if (quake is { ThrowsThings: true })
        {
            foreach (Node2D held in LaunchedInTurn().OfType<Node2D>())
                held.Position += thrown;
        }

        ShowLaunched();
        foreach (RoomObject roomObject in _objects)
        {
            roomObject.ShowPosition();
            if (roomObject is ISetInRock)
                ((Node2D)roomObject).Position += Terrain.Position;
            if (ShownTurn is { } turned && turned.Turns(roomObject))
                EntityNode.Show(roomObject, turned.Turned(roomObject.Position));
        }
    }

    /// <summary>The error for using a room before it is set up.</summary>
    private InvalidOperationException NotSetUp() => new($"The room \"{Name}\" has not been set up.");
}
