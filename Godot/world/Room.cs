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
public partial class Room : Node2D, ITriggerTarget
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
    internal static readonly Vector2I StandardMapCell = new(Core.GameSession.StandardScreen.X, Core.GameSession.StandardScreen.X);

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

    /// <summary>The room's layers (<see cref="RoomLayer"/>), each by its name: things and patches of terrain switched together during play. Empty for a room with none.</summary>
    [Export]
    public Godot.Collections.Array<RoomLayer> Layers { get; set; } = [];

    /// <summary>The boss whose fight is under way in the room (<see cref="Boss.IsFought"/>), the first of them in their turn; null while none is fought.</summary>
    public Boss? BossFought => _enemies.OfType<Boss>().FirstOrDefault(boss => boss.IsFought && !boss.IsDead && !_leaving.Contains(boss));

    /// <summary>The thing the player can use where they stand whose prompt is to be shown (<see cref="Trigger.Prompts"/>), the first of them the room has; null while there is none.</summary>
    public Trigger? PromptedBy => _triggers.FirstOrDefault(trigger => trigger.Prompts(this));

    /// <summary>What draws the dark of the room over what its lights do not reach; made the first time the room is shown.</summary>
    private DarkCover? _darkCover;

    /// <summary>What draws the dark of the room over what its lights do not reach (<see cref="DarkCover"/>); null before the room is first shown.</summary>
    public DarkCover? Dark => _darkCover;

    /// <summary>
    /// Whether the room is dark to play: its version says so (<see cref="RoomVersion.Dark"/>), or a layer that is on
    /// darkens it (<see cref="RoomLayer.Darkens"/>). In a dark room a place is lit only within a light.
    /// </summary>
    public bool IsDark => Version is { Dark: true } || Layers.Any(layer => layer.Darkens && _layersOn.Contains(layer.ResourceName));

    /// <summary>
    /// The lights in the room now, each the box of pixels it reaches (<see cref="IGivesLight"/>): the player's, then
    /// those of what has been launched, then those of the room's objects. What is drawn of light may read them.
    /// </summary>
    public IEnumerable<PixelRect> Lights
    {
        get
        {
            IEnumerable<IGivesLight> carriers = [Player, .. _projectiles.Where(shot => !_leaving.Contains(shot)), .. _objects.Where(thing => !_leaving.Contains(thing))];
            return carriers.Select(carrier => carrier.Lit).OfType<PixelRect>().Where(lit => !lit.IsEmpty);
        }
    }

    /// <summary>Whether <paramref name="place"/> is lit: the room is not dark, or the place is within a light something of the room carries.</summary>
    /// <param name="place">A place in the room.</param>
    public bool IsLit(PixelPosition place) => !IsDark || Lights.Any(lit => lit.Contains(place.X.Whole, place.Y.Whole));

    /// <summary>The things of the room's layers, in the order the room's file gives them: each its layer, its name, and what makes it.</summary>
    private readonly List<(string Layer, string Name, Func<Node> Make)> _layerPlaces = [];

    /// <summary>The switches asked for during this update, in the order asked, made as it ends.</summary>
    private readonly List<(RoomLayer Layer, bool On)> _layerTurns = [];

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

    /// <summary>Those of its conditions that shake it, in the order they joined: its own kind, which it makes where it has none.</summary>
    private readonly List<Earthquake> _quakes = [];

    /// <summary>Takes <paramref name="effect"/>, already set up, among the room's conditions.</summary>
    private void Keep(RoomEffect effect)
    {
        _roomEffects.Add(effect);
        if (effect is Earthquake quake)
            _quakes.Add(quake);
    }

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

    /// <summary>
    /// The session the room is being played in. What is in the room works with the room's own members below, each a part
    /// the session handed the room, and is handed the services it takes as it joins (<see cref="GameSession.Hand"/>).
    /// </summary>
    public GameSession Session => _session ?? throw NotSetUp();

    /// <summary>The game the room is of: its rules of play and what it says of its things.</summary>
    public GameDefinition Definition => Session.Definition;

    /// <summary>What the sounds of the room are asked of.</summary>
    public SoundRequests Sounds => Session.Sounds;

    /// <summary>The light the room is shown in.</summary>
    public WorldLight Light => Session.Light;

    /// <summary>How dark the whole screen is.</summary>
    public ScreenDarkness Darkness => Session.Darkness;

    /// <summary>The view of the room that play goes by.</summary>
    public Camera Camera => Session.Camera;

    /// <summary>The part of the room on the display.</summary>
    public ShownView Shown => Session.Shown;

    /// <summary>The cells the view scrolls by.</summary>
    public IScrollCells ScrollCells => Session.ScrollCells;

    /// <summary>What has happened in the game.</summary>
    public Progress Progress => Session.Progress;

    /// <summary>The random numbers of play.</summary>
    public GameRandom Random => Session.Random;

    /// <summary>The clock of play.</summary>
    public GameClock Clock => Session.Clock;

    /// <summary>The weather over the world.</summary>
    public Weather Weather => Session.Weather;

    /// <summary>The words the player reads.</summary>
    public GameText Text => Session.Text;

    /// <summary>How the world's rooms lie and lead to one another.</summary>
    public WorldLayout Layout => Session.Layout;

    /// <summary>The answers to what the game's data decides.</summary>
    public DecisionAnswers Decisions => Session.Decisions;

    /// <summary>What the settings of the room's things are read from.</summary>
    public Engine.Configuration.IConfiguration Configuration => Session.Configuration;

    /// <summary>The mode in control.</summary>
    public GameMode Mode => Session.Mode;

    /// <summary>The rides that outlast a room.</summary>
    public Objects.CarriedRide Rides => Session.Rides;

    /// <summary>The assets as the session loads them, drawn with no room's graphics (<see cref="Content"/> is drawn with this room's).</summary>
    public ContentLibrary PlainContent => Session.Content;

    /// <inheritdoc cref="GameSession.UpdateNumber"/>
    public long UpdateNumber => Session.UpdateNumber;

    /// <inheritdoc cref="GameSession.PlayedUpdates"/>
    public long PlayedUpdates => Session.PlayedUpdates;

    /// <inheritdoc cref="GameSession.PlaySeconds"/>
    public float PlaySeconds => Session.PlaySeconds;

    /// <inheritdoc cref="GameSession.EnemyPasses"/>
    public long EnemyPasses => Session.EnemyPasses;

    /// <inheritdoc cref="GameSession.PlayView"/>
    public PixelRect PlayView => Session.PlayView;

    /// <inheritdoc cref="GameSession.ThingsView"/>
    public PixelRect ThingsView => Session.ThingsView;

    /// <inheritdoc cref="GameSession.AboutPlay"/>
    public PixelRect AboutPlay(PixelRect window) => Session.AboutPlay(window);

    /// <inheritdoc cref="GameSession.RequestMessage"/>
    public void RequestMessage(string message, string fanfare = "", int holdUpdates = 0) => Session.RequestMessage(message, fanfare, holdUpdates);

    /// <inheritdoc cref="GameSession.RequestNotice"/>
    public void RequestNotice(string message) => Session.RequestNotice(message);

    /// <inheritdoc cref="GameSession.DismissNotice"/>
    public void DismissNotice(string message) => Session.DismissNotice(message);

    /// <inheritdoc cref="GameSession.RequestPause"/>
    public void RequestPause(PauseAsker by, Action? whenOver = null) => Session.RequestPause(by, whenOver);

    /// <inheritdoc cref="GameSession.RequestQuestion"/>
    public void RequestQuestion(string message, Action<bool> answered, MessageAfterYes? afterYes = null) => Session.RequestQuestion(message, answered, afterYes);

    /// <inheritdoc cref="GameSession.RequestConversation"/>
    public void RequestConversation(string file) => Session.RequestConversation(file);

    /// <inheritdoc cref="GameSession.RequestSave"/>
    public void RequestSave(string room, string entryPoint) => Session.RequestSave(room, entryPoint);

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
            if (!exit.IsEnteredByPress && exit.Area.Overlaps(area))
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
    /// the room a wall to it as well, and what stands as part of the room, but <paramref name="from"/>'s own, a wall that
    /// stops a shot moving across wherever along its edge it lies, as the cartridge's shootable blocks of a door's cap or a gate do.
    /// </summary>
    /// <param name="edge">The strip the shot leads with, one pixel thick.</param>
    /// <param name="across">Whether the shot is moving across, its strip a column of pixels; otherwise down or up.</param>
    /// <param name="middleX">The column of the shot's middle.</param>
    /// <param name="middleY">The row of the shot's middle.</param>
    /// <param name="from">Whatever fired the shot.</param>
    public ShotEdgeMeeting MeetShotEdge(PixelRect edge, bool across, int middleX, int middleY, ICollisionOwner? from) =>
        Terrain.MeetShotEdge(edge, across, middleX, middleY, (Room: this, From: from),
            static (shot, square) => shot.Room.HasExitOver(square),
            static (shot, square) => shot.Room.HasStandingSolidOver(square, shot.From));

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
        session.Hand(player);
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
        _terrain.KeepPlacesIn(ObjectPlaces);

        // The view takes up the room's screens and how each lets it in.
        int screen = Session.Camera.Screen;
        int columns = Math.Max(1, (_terrain.WidthInPixels + screen - 1) / screen);
        int rows = Math.Max(1, (_terrain.HeightInPixels + screen - 1) / screen);
        ScreenScroll[] screens = Version is { Screens.Length: > 0 }
            ? [.. Version.Screens.Select(screen => (ScreenScroll)screen)]
            : [.. Enumerable.Repeat(ScreenScroll.Open, columns * rows)];
        Session.ScrollCells.Load(columns, rows, screens, Version?.ScrollLayout ?? "", Session.Content);
        // A game whose rooms are of any size keeps the view inside the room's own rectangle, and not by its screens.
        (int, int)? ownSize = Session.Definition.ViewKeptInRoomsOwnEdges ? (_terrain.WidthInPixels, _terrain.HeightInPixels) : null;
        Session.Camera.EnterRoom(Session.ScrollCells, columns, rows, ownSize);
        // A room that holds the view at one place is a framed shot: its view is shown in the display's middle.
        Session.Shown.EnterRoom(Session.ScrollCells, columns, rows, viewOnly: ViewHeld, Session.Definition.ShownRulesOf(this), ownSize);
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

        // The layers whose conditions hold are on from the first: their patches in place, their things entering after the room's own.
        _layersOn.Clear();
        _layerMade.Clear();
        _layerTurns.Clear();
        foreach ((string layer, string thing, _) in _layerPlaces)
        {
            if (!Layers.Any(each => each.ResourceName == layer))
                throw new InvalidOperationException($"\"{thing}\" of the room \"{Name}\" is of the layer \"{layer}\", and the room has no layer of that name.");
        }

        foreach (RoomLayer layer in Layers)
        {
            if (layer.When is { } when && when.IsTrue(this))
                SwitchOn(layer, atSetup: true);
        }

        // In a world joined by where its rooms lie, the room has an exit along each stretch of its edges another room
        // lies against, which no file places.
        if (session.Definition.JoinsRoomsByPlace)
        {
            foreach (JoinedEdge edge in session.WorldIndex.EdgesOf(Scene))
            {
                if (GetNodeOrNull(edge.Ref.Exit) is null)
                {
                    AddChild(new RoomExit
                    {
                        Name = edge.Ref.Exit, Position = new Vector2(edge.Area.Left, edge.Area.Top), Size = new Vector2I(edge.Area.Width, edge.Area.Height),
                        LeadsToRoom = edge.LeadsTo?.Room ?? "", LeadsToExit = edge.LeadsTo?.Exit ?? "",
                    });
                }
            }
        }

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

            // What joins the room is handed its services as it joins (Join); the rest of the room's is handed them here.
            if (child is not IRoomEntity)
                Session.Hand(child);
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
                    Keep(effect);
                    break;
                case RoomSequence sequence:
                    _sequences.Add(sequence);
                    break;
            }
        }

        EnterOnlyLooks(before: null);

        // Where the room's ways out lie is a wall to the enemies' and creatures' own moves, as a doorway's blocks are.
        // One entered by a press is a door behind the room, and stops nothing.
        _world.LeaveBy([.. _exits.Where(exit => !exit.IsEnteredByPress).Select(exit => exit.Area)]);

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

    /// <summary>Takes <paramref name="made"/>, a thing only looked at the room's looks made, into the room's looks where it is a look of the game's own, until it goes out of the room.</summary>
    /// <param name="made">What was made, already in the room; one that is no look is left as it is.</param>
    private void Holds(Node made)
    {
        if (made is not Engine.Looks.ILook look)
            return;
        JoinLook(look);
        made.TreeExiting += () => LeaveLook(look);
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
    /// Takes something out of the room. It is out of play at once, and is gone from the room at the end of the update.
    /// </summary>
    /// <param name="entity">What is to go; it is freed as the update ends. Taken out twice, it goes once.</param>
    public void Remove(IRoomEntity entity)
    {
        if (!_leaving.Contains(entity))
        {
            _leaving.Add(entity);

            // What an object held of the player it holds no longer, out of play.
            (entity as RoomObject)?.LetGoOfAll();
        }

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
    public RoomTurn? ShownTurn { get; private set; }

    /// <summary>Shows the room turned about a place, until it is shown otherwise or set up again.</summary>
    /// <param name="turn">The turn it is shown with; null for none.</param>
    public void ShowTurned(RoomTurn? turn) => ShownTurn = turn;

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
        Hit delivered = hit.Area is null ? hit with { Area = area } : hit;
        foreach (Collider hurtbox in Collision.Overlapping(area, ColliderRole.Hurtbox, except: from))
        {
            ICollisionOwner owner = hurtbox.CollisionOwner;
            if (HittableBy(hurtbox, hit.Side) is not { } target || seen.Contains(owner))
                continue;
            if (skipping is not null && skipping.Contains(target))
                continue;
            if (landsOn is not null && !landsOn(target))
                continue;
            HitResult result = target.TakeHit(delivered, hurtbox);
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
        foreach (IRecolouredWithRoom placed in GetChildren().OfType<IRecolouredWithRoom>())
        {
            foreach (IRecoloured part in placed.RecolouredParts)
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
        foreach (Backdrop backdrop in _backdrops.Where(backdrop => backdrop.LiesBehindRoom))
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
        Session.Hand(effect);
        effect.Setup(this);
        Keep(effect);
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
        foreach (SpokenLine line in _spoken.ToArray())
            Unsay(line);
        _launched.RoomLeft();
        if (_player is not null && _player.GetParent() == this)
        {
            // A player whose entering failed, a mod's values for them unreadable, never entered, and has nothing to
            // leave (#5181).
            if (_playerEntered)
            {
                // Whatever holds the player stays in the room left, and would never let them go.
                _player.BeLetGoByAll();
                _player.Conditions.LetGoAll();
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
        _laterFrom.Clear();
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

        GiveId(entity);

        // The thing enters first, since entering is when it sizes or makes its colliders; then they are registered.
        Session.Hand(entity);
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
                barrier.StandAsHead(head.DataFile, head.RememberedAs, head.PlainOnce);
                if (head.RememberedAs.Length > 0 && barrier.PresentWhen is { Kind: ConditionKind.EnteredAt } entered && entered.About == exit.Name)
                {
                    barrier.BeThereAlways();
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

    /// <summary>How far across the camera could show of the room from where the player can now get.</summary>
    private ViewReach? _reach;

    /// <summary>Whether the update last played held the room still, so that it is shown with nothing thrown by a shake.</summary>
    private bool _shownStill;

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
        Earthquake? quake = _shownStill ? null : _quakes.FirstOrDefault(quake => quake.IsActive);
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

        // The dark of a dark room is drawn over what of it is on the display, but for what its lights reach: the same
        // dark and the same lights play asks of.
        if (_darkCover is null)
        {
            _darkCover = new DarkCover();
            AddChild(_darkCover);
        }

        _darkCover.Cover(IsDark ? DarkCover.Unlit(display, Lights) : [], Session.Definition.DarkRoomColour);

        // What is said over play stands above whoever says it, where they are shown.
        foreach (SpokenLine line in _spoken)
            line.Follow();
    }

    /// <summary>The error for using a room before it is set up.</summary>
    private InvalidOperationException NotSetUp() => new($"The room \"{Name}\" has not been set up.");
}
