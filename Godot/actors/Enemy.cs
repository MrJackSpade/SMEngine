using Engine.Actors.Components;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// What an enemy is. The base owns what every enemy has: health, reacting to a hit, being hurt and stunned, statuses
/// such as frozen, dying and what it leaves, hurting the player on contact, its timelines and its shots, and being
/// stepped by its room. A particular enemy adds only its own behaviour. A boss is an enemy too: one scene, its parts
/// child nodes with their own hurtboxes.
/// </summary>
/// <remarks>
/// Beside its simple values, an enemy's data file may give:
/// <code>
/// "reactions": [ ... ], "drops": { ... }, "colliders": { ... }, "timelines": { ... },
/// "shots": { "spit": { "damage": 10, "speed": 2, "projectile": { ... } } },
/// "hurt_flash_updates": 8, "stunned_while_hurt": true, "hurt_sound": "cry", "status_sounds": { "frozen": "enemy_frozen" },
/// "dud": { "effect": "effects/dud_shot.json", "sound": "dud_shot:low" },
/// "death": { "effect": "effects/small_explosion.json", "sound": "enemy_killed",
///            "by_kind": { "big_bomb": "effects/other_explosion.json" } },
/// "picture_offset": { "x": -8, "y": -8 }, "standing": "in_front"
/// </code>
/// "standing" names where it stands against the player (<see cref="Engine.Shared.Standing"/>); without it, behind them.
/// "hurt_colours" is a change of its pictures' colours (<see cref="Ui.ColourChange"/>) shown while its hurt flash
/// shows, on each of its visuals; without it the flash is its picture shown brighter. "frozen_colours" is the same
/// for the look of a frozen one; without it a frozen one is shown in a blue tint.
/// "in_front_of_tiles": true has it drawn in front of every tile of the room, the ones in front of the room's things
/// too, and so over the player whatever its standing.
/// "dud" names what a shot that does it no harm leaves where the shot is, in place of the shot's own ending.
/// "death" names the timeline its death plays, which its <see cref="Remains"/> play out before its drop appears;
/// "by_kind" names another for a death by a hit carrying a kind, the first listed that the hit carries.
/// </remarks>
[ModKind("enemy")]
[ModOverridable]
public abstract partial class Enemy : Node2D, IRoomEntity, IHittable, IMeetsShots, ITouchesPlayer, ILaunchesShots, IShowsFrozen, IPlaced, IReadsDefinition, Movement.IMoves, ISoundSource, IHasModCode
{
    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null ? null : (_room.Content, Code.Length > 0 ? Code : _room.Content.CodeOfDefinition(DataFile));

    /// <inheritdoc/>
    Collider Movement.IMoves.MovingBody => RequireBody();

    /// <summary>The name of the status in which an enemy is stopped and can be stood on.</summary>
    public const string Frozen = "frozen";

    /// <summary>The data file its values are read from (<see cref="Values"/>).</summary>
    [Export(PropertyHint.File)]
    public virtual string DataFile { get; set; } = "";

    /// <summary>
    /// The file of a mod's code whose functions take the place of its own, by its path in the mod, given where it is placed:
    /// for this one alone, in place of what its data file names. Empty for what its data file names.
    /// </summary>
    [Export]
    public virtual string Code { get; set; } = "";

    /// <summary>What its data file gave it, read as it enters its room; null until then.</summary>
    private EnemyValues? _values;

    /// <summary>The values its data file gives it, of the class its own kind reads (<see cref="NewValues"/>).</summary>
    public virtual EnemyValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <summary>A set of values of the class its kind reads its data file as: a kind with values of its own makes its own.</summary>
    /// <returns>The values, all as they are where the data file gives none.</returns>
    protected virtual EnemyValues NewValues() => new();

    /// <summary>The condition it is in its room by, asked as the room is set up; none for an enemy that is always there.</summary>
    [Export]
    public virtual Condition? PresentWhen { get; set; }

    /// <summary>The way it faces when its room is set up.</summary>
    [Export]
    public virtual Facing StartsFacing { get; set; } = Facing.Left;

    /// <summary>Whether it goes on behaving however far from the view it is.</summary>
    [Export]
    public virtual bool AlwaysActive { get; set; }

    /// <summary>
    /// Whether another just like it takes its place after it is killed: once what it left behind, its death effect and
    /// its drop, has gone, and a pause after that. Such an enemy is never recorded as gone. Turned off while it lives,
    /// none takes its place (#4502).
    /// </summary>
    [Export]
    public virtual bool RespawnsWhenKilled { get; set; }

    /// <summary>How many updates it flashes for after being hurt.</summary>
    public virtual int HurtFlashUpdates { get; private set; } = 8;

    /// <summary>Whether it stops behaving while it flashes from being hurt.</summary>
    public virtual bool StunnedWhileHurt { get; private set; } = true;

    /// <summary>
    /// Whether a hurt that stuns it leaves it the rest of the turn the hit lands on, holding it from the turn after: for a
    /// kind that tries the player's shots itself, as the first thing it does, and goes on with its turn once one has
    /// hurt it. The hurt ends when it would have. No enemy does unless its kind says so.
    /// </summary>
    protected virtual bool HurtSparesTheTurnItLandsOn => false;

    /// <summary>The room it is in; null until it has entered one.</summary>
    private Room? _room;

    /// <summary>Its health, full as it enters its room; null until then.</summary>
    private Health? _health;

    /// <summary>How it answers each kind of hit, as its data file lists it ("reactions").</summary>
    private Reactions _reactions = Reactions.None;
    /// <summary>The answers its data gives by name for a part of it, or the whole of it, to give a hit in place of its reactions ("answers").</summary>
    private HitAnswers _answers = HitAnswers.None;

    /// <summary>What it leaves when destroyed, as its data file gives it ("drops"); nothing where it gives none.</summary>
    private DropTable _drops = DropTable.Nothing;

    /// <summary>The updates left for which no hit can land on it, set by the last hit's reaction or by itself.</summary>
    private Countdown _unhittable = Countdown.Over;

    /// <summary>The updates left of its hurt flash.</summary>
    private Countdown _flash = Countdown.Over;

    /// <summary>Whether a hit's hurt still holds it: from the hit until its flash has run down far enough.</summary>
    private bool _hurt;

    /// <summary>What steps the timeline it shows; null until it has shown one.</summary>
    private TimelinePlayer? _animation;

    /// <summary>The shots it launches, by the names its data file gives them ("shots").</summary>
    private readonly Dictionary<string, ShotType> _shots = new(StringComparer.Ordinal);

    /// <summary>The sound asked for as each status begins, by the status's name ("status_sounds").</summary>
    private readonly Dictionary<string, string> _statusSounds = new(StringComparer.Ordinal);

    /// <summary>The sound of its being hurt, by name; empty for none.</summary>
    private string _hurtSound = "";

    /// <summary>The data file of the timeline a harmless shot leaves on it; empty for none.</summary>
    private string _dudEffect = "";

    /// <summary>The sound of a harmless shot on it, by name; empty for none.</summary>
    private string _dudSound = "";

    /// <summary>
    /// The copy of it as it was placed that takes its place once it is killed; null for one that does not come back,
    /// and once the copy has been handed on.
    /// </summary>
    private Enemy? _replacement;

    /// <summary>The data file of the timeline its death plays where no kind of the hit names another; empty for none.</summary>
    private string _deathEffect = "";

    /// <summary>The death timelines for particular kinds of hit, in the order its data lists them: the first the hit carries is played.</summary>
    private readonly List<(HitKind Kind, string Effect)> _deathEffectsByKind = [];

    /// <summary>The hit that emptied its health; null while none has.</summary>
    private Hit? _destroyedBy;

    /// <summary>The sound of its death, by name; empty for none.</summary>
    private string _deathSound = "";

    /// <summary>Where it is, exactly.</summary>
    public new virtual PixelPosition Position { get; set; }

    /// <summary>Its speed.</summary>
    public virtual PixelVelocity Velocity { get; set; }

    /// <summary>The way it faces.</summary>
    public virtual Facing Facing { get; set; }

    /// <summary>The room it is in.</summary>
    public virtual Room Room => _room ?? throw new InvalidOperationException($"The enemy \"{Name}\" is not in a room.");

    /// <summary>
    /// Its id (#5936): 32 bits, the same in every game played with the same mods, so that one game can name it to another. The low
    /// 16 bits are the thing placed in the world it is, or was made from in play; the high 16 which thing made from that it is, 0
    /// for the placed thing itself. -1 while it is in no room, or one of no world.
    /// </summary>
    public virtual long Id => _room?.IdOf(this) ?? WorldIds.None;

    /// <summary>Its health.</summary>
    public virtual Health Health => _health ?? throw new InvalidOperationException($"The enemy \"{Name}\" is not in a room.");

    /// <summary>Whether it is in a status, and which: none until it is first put in one.</summary>
    private StateMachine<Enemy>? _condition;

    /// <summary>In no status.</summary>
    private sealed class Unaffected : State<Enemy>
    {
        /// <inheritdoc/>
        public override State<Enemy> Step(Enemy owner) => this;
    }

    /// <summary>In a status, for a time.</summary>
    /// <param name="status">The status, by its name.</param>
    /// <param name="left">The updates left of it.</param>
    private sealed class Affected(string status, Countdown left) : State<Enemy>
    {
        /// <summary>The status, by its name.</summary>
        public string Status => status;

        /// <summary>The updates left of it; it may be over while the status still waits for the enemy's next turn to end.</summary>
        public Countdown Left { get; private set; } = left;

        /// <summary>Runs its time out: it ends on the enemy's next turn.</summary>
        public void RunOut() => Left = Countdown.Over;

        /// <summary>Counts one turn of its time down.</summary>
        /// <param name="owner">The enemy.</param>
        /// <returns>Itself: a status ends as the enemy's turn finds its time run out.</returns>
        public override State<Enemy> Step(Enemy owner)
        {
            Left = Left.Stepped();
            return this;
        }
    }

    /// <summary>The status it is in, by name; empty for none.</summary>
    public virtual string Status => (_condition?.Current as Affected)?.Status ?? "";

    /// <summary>The updates left of the status it is in; over when it is in none.</summary>
    protected virtual Countdown StatusLeft => (_condition?.Current as Affected)?.Left ?? Countdown.Over;

    /// <summary>Whether it is frozen.</summary>
    public virtual bool IsFrozen => Status == Frozen;

    /// <summary>How many more updates the enemy's status lasts; none when it is in no status.</summary>
    public virtual int StatusUpdatesLeft => StatusLeft.Remaining;

    /// <summary>Whether it has been destroyed.</summary>
    public virtual bool IsDead { get; private set; }

    /// <summary>Whether it is asleep: it neither behaves, nor can be hit, nor hurts on contact, until it is woken.</summary>
    public virtual bool IsAsleep { get; private set; }

    /// <summary>Puts the enemy to sleep, as a boss is before its fight begins.</summary>
    public virtual void Sleep() => IsAsleep = true;

    /// <summary>Wakes the enemy.</summary>
    public virtual void Wake() => IsAsleep = false;

    /// <summary>
    /// How many turns it has taken while awake before the one it is taking: its first turn reads none. The count moves
    /// on once the turn's behaviour has been played, a hurt's or a frozen turn too, and before its timeline moves on,
    /// so a cue reads the turn counted. Play begun where another left off takes up its count.
    /// </summary>
    public virtual int Updates { get; internal set; }

    /// <summary>Whether it was hurt in this update.</summary>
    public virtual bool WasJustHurt { get; private set; }

    /// <summary>Whether it is flashing from being hurt.</summary>
    public virtual bool IsFlashing => _flash.IsRunning;

    /// <summary>
    /// Whether it is hurt: from a hit that hurt it until its hurt ends, a little before its flash may (the hurt that
    /// holds its behaviour off where its data says it is stunned so). An enemy whose answer to a hit depends on
    /// whether it is hurt already asks this.
    /// </summary>
    protected virtual bool IsHurt => _hurt;

    /// <summary>
    /// How many updates of its hurt's flash are left, none when it is not flashing: for an enemy that shows its hurt
    /// its own way and times that by the flash. Asked once its turn is over, it is what the turn left.
    /// </summary>
    protected virtual int HurtFlashLeft => _flash.Remaining;

    /// <summary>The collider it moves through terrain with, if it has one.</summary>
    protected virtual Collider? Body { get; private set; }

    /// <summary>The collider that blocks and carries the player, if its scene gives it one.</summary>
    protected virtual Collider? Solid { get; private set; }

    /// <summary>
    /// The solid the engine gives an enemy that has no solid of its own, for the one state in which every enemy is
    /// solid: frozen, it blocks and carries by the shape its own size then has (<see cref="OwnSize"/>). It is made as
    /// the enemy freezes and taken away as it thaws, so that it is among the enemy's colliders only while the enemy
    /// does nothing: a class that goes through all its colliders never meets it. It is not the enemy's
    /// <see cref="Solid"/>.
    /// </summary>
    private Collider? _frozenSolid;

    /// <summary>What shows it, if its scene gives it a visual.</summary>
    protected virtual ActorVisual? Visual { get; private set; }

    /// <summary>Where the player is: what most enemies aim at and move toward.</summary>
    protected virtual PixelPosition Target => Room.Player.Position;

    /// <summary>
    /// Whether its place is inside the room's turn window now: the view widened as the game's definition says, and to
    /// either side by its own half-width, whatever else has it take turns (being always active, being frozen).
    /// </summary>
    protected virtual bool IsWithinTurnReach => Room.IsWithinTurnReach(this);

    /// <summary>
    /// The side of it the player is on, by whole pixels: left when the player's whole pixel across is less than its
    /// own, right otherwise, so right when the two are in the same pixel.
    /// </summary>
    protected virtual Facing TowardPlayer => Room.Player.Position.X.Whole < Position.X.Whole ? Facing.Left : Facing.Right;

    /// <summary>The gameplay random generator.</summary>
    protected virtual GameRandom Random => Room.Random;

    /// <summary>
    /// Reads its values as it does when it enters a room, in no room, for what is wrong in them: what an editor asks
    /// of an enemy's data before it lets the enemy be placed.
    /// </summary>
    /// <param name="content">The files they are read from.</param>
    public virtual void TryValues(ContentLibrary content) => ReadDefinition(content);

    /// <summary>Reads its values from its data file, as <paramref name="content"/> gives it.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    protected virtual void ReadDefinition(ContentLibrary content)
    {
        EnemyValues values = content.Data(DataFile, NewValues);
        _values = values;
        ContentLibrary.Made(DataFile, () => ReadValues(content));
    }

    /// <summary>Takes its place in a room: it reads its data, takes its full health and shows its first picture.</summary>
    /// <param name="room">The room it enters, which it is a child of already.</param>
    public virtual void EnterRoom(Room room)
    {
        // The one that takes its place is a copy of it as it was placed, taken before anything about it changes.
        if (RespawnsWhenKilled)
            _replacement = (Enemy)Duplicate();
        _room = room;
        Position = EntityNode.StartingPlace(this, Position);
        Facing = StartsFacing;
        ReadDefinition(room.Content);
        _health = new Health(Values.MaxHealth);
        Body = EntityNode.ColliderOf(this, ColliderRole.Body);
        Solid = EntityNode.ColliderOf(this, ColliderRole.Solid);
        _solidWhenNotFrozen = Solid is { Enabled: true };
        // Its own visual is the one named "Visual", wherever among its visuals that stands; failing that, the first.
        foreach (ActorVisual visual in Visuals)
        {
            visual.Bind(room.Content);
            if (Visual is null || (visual.Name == "Visual" && Visual.Name != "Visual"))
                Visual = visual;
        }

        // An enemy glows faintly all over, but for what glows of it already, so it can be made out in the dark (#4395).
        if (GlowsFaintly)
            GlowFaintly();
        OnEnterRoom();
    }

    /// <summary>
    /// Gives each of its visuals the faint glow (<see cref="SurfaceEmission.AddFaintTo"/>): as it enters the room, for one
    /// that <see cref="GlowsFaintly"/>, or when it comes to, for one that glows faintly only once it is seen.
    /// </summary>
    protected virtual void GlowFaintly()
    {
        foreach (ActorVisual visual in Visuals.ToArray())
            SurfaceEmission.AddFaintTo(visual, Room.Definition.EnemyGlow);
    }

    /// <summary>
    /// Whether its visuals glow faintly all over, but for what glows of them already (<see
    /// cref="SurfaceEmission.AddFaintTo"/>), so it can be made out in the dark (#4395): every enemy's but what is the
    /// room's rock, as a carved block that wakes or a boss grown into the wall is, and one that glows only once it is
    /// seen, which calls <see cref="GlowFaintly"/> itself then.
    /// </summary>
    protected virtual bool GlowsFaintly => true;

    /// <summary>
    /// The enemy's visuals: those that are its children, and those of a group of its scene that draws its children as
    /// one picture (Godot's <see cref="CanvasGroup"/>). An enemy of several visuals that is to be seen through as a
    /// whole stands them in such a group and sets the group's opacity, so that where one visual lies over another
    /// the one beneath does not show through.
    /// </summary>
    internal virtual IEnumerable<ActorVisual> Visuals => GetChildren().SelectMany(child => child switch
    {
        ActorVisual visual => [visual],
        CanvasGroup group => group.GetChildren().OfType<ActorVisual>(),
        _ => Enumerable.Empty<ActorVisual>(),
    });

    /// <summary>What <see cref="Standing"/> says, behind the player until its data is read.</summary>
    private Standing _standing = Standing.Behind;

    /// <summary>
    /// Where it stands against the player and the rest of what stands in the room: as its data says as it enters, and
    /// as it sets for itself after, where its standing changes in play.
    /// </summary>
    public virtual Standing Standing
    {
        get => _standing;
        set
        {
            _standing = value;
            ShowDepth();
        }
    }

    /// <summary>What <see cref="InFrontOfTiles"/> says.</summary>
    private bool _inFrontOfTiles;

    /// <summary>
    /// Whether its pictures lie in front of every tile of the room, the ones in front of the room's things too, as
    /// its data says ("in_front_of_tiles"). It is then drawn there, over the player as well, whatever its standing:
    /// the room draws in one order, and a thing in front of the tiles the player passes behind is in front of the
    /// player.
    /// </summary>
    public virtual bool InFrontOfTiles
    {
        get => _inFrontOfTiles;
        set
        {
            _inFrontOfTiles = value;
            ShowDepth();
        }
    }

    /// <summary>Draws it at the depth its standing gives it, or in front of the whole room where it is in front of the tiles.</summary>
    protected virtual void ShowDepth()
    {
        RoomDepth.Stand(this, _standing);
        if (_inFrontOfTiles)
            ZIndex = RoomDepth.InFrontOfRoom;
    }

    /// <summary>What a picture's name holds where the word of the look it is shown in goes (<see cref="Look"/>).</summary>
    public const string LookPlaceholder = "{look}";

    /// <summary>
    /// The look it is drawn in where it is placed, for an enemy whose pictures come in one look for some rooms and
    /// another for others: the word its timelines' pictures are named with in place of
    /// <see cref="LookPlaceholder"/>, as they are read. Empty for an enemy every room draws alike.
    /// </summary>
    [Export]
    public virtual string Look { get; set; } = "";

    /// <summary>
    /// Takes from its values, once they are read, what it keeps of them in forms of its own. A kind that keeps more of
    /// its own values takes them here too, after its base.
    /// </summary>
    /// <param name="content">The game's content, which the files its values name are read from.</param>
    /// <exception cref="InvalidDataException">The values cannot be used.</exception>
    protected virtual void ReadValues(ContentLibrary content)
    {
        EnemyValues values = Values;
        _reactions = Reactions.From(values.Reactions);
        _answers = HitAnswers.From(values.Answers);
        _drops = values.Drops is { } drops ? DropTable.From(drops) : DropTable.Nothing;
        Timelines = TimelineSet.From(DataFile, values.Timelines);
        if (Look.Length > 0)
            Timelines = Timelines.WithPictures(picture => picture.Replace(LookPlaceholder, Look, StringComparison.Ordinal));
        EntityNode.SizeColliders(this, values.Colliders);
        HurtFlashUpdates = values.HurtFlashUpdates ?? 8;
        _hurtColours = values.HurtColours is { } hurt ? Ui.ColourChange.From(hurt) : null;
        _frozenColours = values.FrozenColours is { } frozen ? Ui.ColourChange.From(frozen) : null;
        _inFrontOfTiles = values.InFrontOfTiles ?? false;
        Standing = values.Standing ?? Standing.Behind;
        StunnedWhileHurt = values.StunnedWhileHurt ?? true;
        _hurtSound = values.HurtSound ?? "";
        _dudEffect = values.Dud?.Effect ?? "";
        _dudSound = values.Dud?.Sound ?? "";
        _deathEffect = values.Death?.Effect ?? "";
        _deathSound = values.Death?.Sound ?? "";
        _deathEffectsByKind.Clear();
        foreach ((string kind, string effect) in values.Death?.ByKind ?? [])
            _deathEffectsByKind.Add((new HitKind(kind), effect));
        _statusSounds.Clear();
        foreach ((string status, string sound) in values.StatusSounds ?? [])
            _statusSounds[status] = sound;
        _shots.Clear();
        foreach ((string name, ShotData shot) in values.Shots ?? [])
            _shots[name] = ShotType.From(shot, content);
        if (values.PictureOffset is { } offset)
        {
            foreach (ActorVisual visual in Visuals)
                visual.PictureOffset = new Vector2I(offset.X, offset.Y);
        }
    }

    /// <summary>Called once as the enemy enters its room, after its values are loaded.</summary>
    protected virtual void OnEnterRoom()
    {
    }

    /// <summary>
    /// Counts on, for an update the enemies are held still through, the one thing of an enemy that does not stand
    /// still then: the time it cannot be hit for. The room asks it of each enemy whose turn it would have been. The
    /// time counts on only while the settling of hits reaches the enemy (<see cref="UnhittableTimeRuns"/>).
    /// </summary>
    internal virtual void CountWhileHeldStill()
    {
        if (UnhittableTimeRuns)
            _unhittable = _unhittable.Stepped();
        WhileHeldStill();
    }

    /// <summary>
    /// Called on an update the enemies are held still through, when the enemy's turn would have come: for what of it,
    /// besides the time it cannot be hit for, does not stand still then, as a time of that kind one of its parts
    /// keeps for itself.
    /// </summary>
    protected virtual void WhileHeldStill()
    {
    }

    /// <summary>
    /// Whether the time the enemy cannot be hit for counts on this turn. What it is a time of is the settling of
    /// hits, which passes an enemy by while nothing of the player's can reach it: so it runs while the player's side
    /// can hit the enemy at all (<see cref="IsHitBy"/>). An enemy of several parts whose time is one part's says
    /// when that part is in reach, as one whose head is away while the rest of it still takes shots.
    /// </summary>
    protected virtual bool UnhittableTimeRuns => IsHitBy(HitSide.Player);

    /// <summary>Whether it has taken a turn yet.</summary>
    private bool _hadTurn;

    /// <summary>
    /// A copy of the timeline it shows, played for the look alone while it takes no turn but is in sight; dropped as it
    /// next takes a turn.
    /// </summary>
    private TimelinePlayer? _shownOutOfTurn;

    /// <summary>
    /// Plays one update of the timeline it shows, for the look alone, on an update it takes no turn but is in sight, as
    /// on a display wider than the camera's view, where it would otherwise stand pinned in one picture. Its own timeline
    /// stays where it stood and the copy's cues never come, so nothing of play changes; it shows its own timeline again
    /// as it next takes a turn. One frozen, asleep, dead or holding its timeline is shown as it is.
    /// </summary>
    internal virtual void AnimateOutOfTurn()
    {
        if (_animation is not { } playing || HoldsTimeline || IsFrozen || IsAsleep || IsDead)
            return;

        // A timeline that does not loop is followed in play by whatever its cue starts, which the copy never hears: once
        // it has played out, the copy plays the enemy's rest from its start instead, and again each time that plays out,
        // so it is never seen held in one picture.
        if (_shownOutOfTurn is null)
            _shownOutOfTurn = playing.IsOver ? Rest() : TimelinePlayer.Resuming(playing.Timeline, playing.StepIndex, playing.Timeline.Steps[playing.StepIndex].Cues.Count);
        else if (_shownOutOfTurn.IsOver)
            _shownOutOfTurn = Rest();
        if (_shownOutOfTurn is null)
            return;
        _shownOutOfTurn.Step();
        ShowStep(_shownOutOfTurn.Shown);
    }

    /// <summary>The timeline it showed first, as it entered the room: its rest.</summary>
    private string _restTimeline = "";

    /// <summary>A copy of its rest from the start, for the look alone.</summary>
    /// <returns>What plays its rest; none for an enemy with no rest.</returns>
    [ModName("copy_of_rest")]
    protected virtual TimelinePlayer? Rest() => _restTimeline.Length > 0 ? new TimelinePlayer(Timelines.Get(_restTimeline)) : null;

    /// <summary>
    /// Plays one update, its turn: its timers move on; its hits are settled, the player's shots tried against it and
    /// then its touch against the player, where it stood before moving; it behaves, unless a status or a hurt stops
    /// it; and its timeline moves on, unless it is frozen.
    /// </summary>
    [ModName("take_turn")]
    internal virtual void Step()
    {
        WasJustHurt = false;

        // What was shown for the look alone gives way to its own timeline, where that stood.
        if (_shownOutOfTurn is not null)
        {
            _shownOutOfTurn = null;
            if (_animation is { } own)
                ShowStep(own.Shown);
        }

        if (IsAsleep)
            return;
        bool unhittableAtStart = _unhittable.IsRunning;

        // The time it cannot be hit for counts on only on a turn the settling of hits reaches it: it passes it by
        // otherwise, and the time stands.
        if (UnhittableTimeRuns)
            _unhittable = _unhittable.Stepped();

        // Its hits are settled in its own turn, before it acts and where it stood before moving: the player's shots
        // are tried against it, then its touch against the player. An enemy that could not be hit as its turn began
        // takes part in neither, on the update that ends that too; nor, where the game's rules say so, does one on the
        // first turn it ever takes, which has shown nothing yet for a shot to land on or a touch to be made with.
        bool hadTurn = _hadTurn;
        _hadTurn = true;
        bool settlesHits = !unhittableAtStart && (hadTurn || !Room.Definition.PlayRules.EnemyTakesNoHitsOnFirstTurn);
        bool hurtAtStart = _hurt;
        if (settlesHits && !SettlesHitsAfterActing && !SettleHits())
            return;

        // Pushed back by a blow, it goes that way for as long as the blow says, by its body, whatever else it does.
        if (_knockedBack.IsRunning)
        {
            _knockedBack = _knockedBack.Stepped();
            MoveAcrossBy(_knockedBackBy);
        }

        // A hurt stops its behaviour from the turn the hit lands on, or the turn after where its kind says so (see
        // HurtSparesTheTurnItLandsOn), and holds off a status's time meanwhile. A
        // status holds the turn that finds its time run out, or finds that it no longer lasts, and ends with it;
        // on any other turn its time runs down. Being frozen ends the hurt's flash. A freeze whose time runs out on
        // this turn lets its body go at once: it holds the enemy still until it ends, but blocks no more.
        bool heldByHurt = StunnedWhileHurt && _hurt && (hurtAtStart || !HurtSparesTheTurnItLandsOn);
        bool heldByStatus = false;
        if (!heldByHurt && Status.Length > 0)
        {
            heldByStatus = IsFrozen;
            if (heldByStatus)
                (_flash, _hurt) = (Countdown.Over, false);
            if (StatusLeft.IsOver || !Room.Definition.StatusLasts(Room.Session, Status))
            {
                EndStatus();
            }
            else
            {
                _condition?.Step();
                if (!FreezeHolds && IsFrozen)
                    LetGoOfFrozenBody();
            }
        }

        // Held off from outside, it does nothing of its own on this turn, hurt or frozen or neither.
        bool heldOff = _heldOff.IsRunning, timelineHeldOff = _timelineHeldOff.IsRunning;
        (_heldOff, _timelineHeldOff) = (_heldOff.Stepped(), _timelineHeldOff.Stepped());
        bool behaves = !heldByHurt && !heldByStatus && !IsFrozen;
        if (heldOff)
            WhileHeldOff();
        else if (heldByHurt)
            WhileHurt();
        else if (behaves)
            Behave();
        else
            WhileFrozen();

        // Its own count moves on once the turn has been acted, whatever held it, and before its timeline does. The
        // timeline moves on through a hurt, whose hold is on the behaviour alone; only being frozen stops it, or a
        // hold from outside that says so.
        Updates++;
        if (!IsFrozen && !IsDead && !timelineHeldOff)
            StepAnimation();

        if (IsDead)
            return;
        AfterTimeline();

        // One whose hits are settled after it acts settles them here, with the parts its turn has just shaped.
        if (settlesHits && SettlesHitsAfterActing && !SettleHits())
            return;

        // The flash runs down once the turn has been played, and the hurt ends while some of it is left. A hurt with
        // no flash at all ends with the turn it began on.
        if (_flash.IsRunning)
            _flash = _flash.Stepped();
        if (_hurt && _flash.Remaining < Math.Max(1, Room.Definition.PlayRules.EnemyHurtEndsAtFlashLeft))
            _hurt = false;

        // It is shown as it stands once its turn is over.
        ShowLook();
    }

    /// <summary>
    /// Whether it takes its whole turn with the room's objects, after the player and the projectiles and once the
    /// room's objects have had theirs, wherever the view is, in place of a turn in the enemies' pass: a kind that
    /// takes hits and acts as an enemy does but belongs to the room's fittings. The player's shots meet it as they
    /// move, as they meet the room's objects, since it may lie within one that stops them; one still standing on it
    /// is tried against it in that turn, and it touches the player there. No enemy does unless its kind says so.
    /// </summary>
    public virtual bool ActsWithObjects => false;

    /// <summary>
    /// Whether what it launches takes the room's places for what enemies launch and leave, and is not launched with none
    /// free.
    /// </summary>
    public virtual bool ShotsTakePlaces => true;

    /// <summary>What an enemy launches glows by its pictures' maps.</summary>
    bool ILaunchesShots.ShotsGlow => true;

    /// <summary>A shot meets it as the shot moves where it is a fitting of the room (<see cref="ActsWithObjects"/>), and otherwise once all the shots have moved.</summary>
    bool IMeetsShots.MetAsShotsMove => ActsWithObjects;

    /// <summary>A shot that ends on an enemy's answer is no longer counted while what it leaves plays out.</summary>
    bool IMeetsShots.FreesShotsEndedOnIt => true;

    /// <summary>An enemy's touch on a player whose body is an attack is the player's attack on it, whatever it makes of the hit.</summary>
    bool ITouchesPlayer.TouchIsPlayersAttack => true;

    /// <summary>This enemy's own behaviour for one update.</summary>
    protected abstract void Behave();

    /// <summary>
    /// Called in its behaviour's place on each turn a hurt holds the behaviour off: what of the enemy goes on while
    /// its body flashes. Nothing, unless the enemy says otherwise.
    /// </summary>
    protected virtual void WhileHurt()
    {
    }

    /// <summary>The condition and the timeline a cue of <paramref name="kind"/> names, a colon between them.</summary>
    /// <param name="cue">The whole cue.</param>
    /// <param name="kind">What the cue begins with, as "branch".</param>
    /// <returns>The condition's name, and the timeline's.</returns>
    protected virtual (string Condition, string Timeline) ConditionAndTimeline(string cue, string kind)
    {
        string[] parts = cue[kind.Length..].Split(':');
        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0
            ? (parts[0], parts[1])
            : throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" gives the cue \"{cue}\", which is not \"{kind}\" with a condition and a timeline.");
    }

    /// <summary>
    /// Where its colliders are in each pose it takes, by the pose's name; none for an enemy whose colliders stay as its
    /// scene has them. A kind with poses sets it as it reads its values, and a "pose:" cue of its timeline then takes one.
    /// </summary>
    protected virtual Engine.Collision.ColliderPoses? PoseColliders
    {
        get;
        set
        {
            foreach (string answer in value?.ShotAnswers ?? [])
            {
                if (!_answers.Has(answer) && !HasOwnAnswer(answer))
                    throw new InvalidDataException($"A pose of the enemy \"{Name}\" has a part answer a hit as \"{answer}\", which is none of its answers.");
            }

            field = value;
        }
    }

    /// <summary>The pose its colliders are in, by name; empty before its first, and for an enemy with none.</summary>
    protected virtual string PoseName => PoseColliders?.Current ?? "";

    /// <summary>Called once a "pose:" cue has put its colliders in the pose <paramref name="pose"/>: for what else of the enemy goes by its pose.</summary>
    /// <param name="pose">The pose's name among those its data gives.</param>
    protected virtual void OnPoseTaken(string pose)
    {
    }

    /// <summary>Asks for a sound, with a priority for a name that does not say its own.</summary>
    /// <param name="sound">The sound, by its name: its file is <c>sounds/</c>, the name, and <c>.ogg</c>.</param>
    /// <param name="priority">How readily it gives way where many of the game's own sounds wait; normal when not given.</param>
    protected virtual void Sound(string sound, SoundPriority priority = SoundPriority.Normal)
    {
        if (sound.Length > 0)
            Room.Sounds.Request(sound, channel: "enemies", priority: priority, from: this);
    }

    /// <summary>It as a look is told of it (#5311): its body and the colours of the pictures it shows, as they are now.</summary>
    internal virtual Engine.Looks.ThingFacts LookFacts => new(OwnRect is { } own ? Engine.Looks.LookRect.Of(own) : null, Engine.Looks.LookColour.OfShown(Visuals));

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // A copy never used, because the enemy left its room alive, goes with it.
        if (_replacement is { } unused && IsInstanceValid(unused))
            unused.Free();
        _replacement = null;
        (this as IModded)?.LetGoOfCode();
    }

    /// <summary>Puts its node where it is, so that it is drawn there.</summary>
    public virtual void ShowPosition()
    {
        if (!_shake.IsRunning)
        {
            EntityNode.Show(this, Position);
            return;
        }

        // Shaken, it is shown a pixel to one side, two of its turns each way by its own count; where it is stays.
        EntityNode.Show(this, Position + PixelOffset.FromWhole(Updates % 4 >= 2 ? -1 : 1, 0));
        _shake = _shake.Stepped();
    }

    /// <summary>The updates left for which it is shown shaken.</summary>
    private Countdown _shake = Countdown.Over;

    /// <summary>
    /// Shakes the enemy where it is shown: for the next <paramref name="shows"/> updates it is shown a pixel to the
    /// right or to the left by turns, by its own count of turns. Only what is seen moves: it is met where it is.
    /// </summary>
    /// <param name="shows">For how many updates, sixty to a second.</param>
    public virtual void ShakeFor(int shows) => _shake = Countdown.Of(shows);

    /// <summary>
    /// Holds the enemy off what it does of its own, from outside, for its next <paramref name="turns"/> turns: it
    /// takes them, its hits are settled and its count moves on, but it does not behave; and for the first
    /// <paramref name="timelineTurns"/> of them its timeline stands as well. A game whose player can stop an enemy
    /// short without hurting it, as with a line whose end catches hold of it, asks it here.
    /// </summary>
    /// <param name="turns">How many of its turns it does not behave on, from its next; 0 lets it go.</param>
    /// <param name="timelineTurns">How many of those, from the first, its timeline stands through; no more than <paramref name="turns"/>.</param>
    public virtual void HoldOff(int turns, int timelineTurns = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(turns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timelineTurns, turns);
        (_heldOff, _timelineHeldOff) = (Countdown.Of(turns), Countdown.Of(timelineTurns));
    }

    /// <summary>The turns it is still held off its behaviour for, and those of them its timeline stands through.</summary>
    private Countdown _heldOff = Countdown.Over, _timelineHeldOff = Countdown.Over;

    /// <summary>The turns it is still pushed back for by a blow that pushes (<see cref="Hit.Knockback"/>), and how far across on each.</summary>
    private Countdown _knockedBack = Countdown.Over;

    /// <summary>How far across it is pushed on each of those turns; leftward below nought.</summary>
    private Pixels _knockedBackBy;

    /// <summary>Whether a blow is still pushing it back.</summary>
    public virtual bool IsKnockedBack => _knockedBack.IsRunning;

    /// <summary>
    /// Called on a turn the enemy is held off from outside (<see cref="HoldOff"/>), in place of its behaviour: for
    /// what of it is a thing of its own and goes on meanwhile. The engine's enemy does nothing.
    /// </summary>
    protected virtual void WhileHeldOff()
    {
    }

    /// <summary>The first of its enabled colliders of <paramref name="role"/> that overlaps <paramref name="player"/>; whether it has any enabled.</summary>
    /// <param name="role">The part colliders play that are tried.</param>
    /// <param name="player">The player's body, in room pixels.</param>
    /// <returns>The collider that overlaps the player, null for none; and whether it has any enabled collider of that role, whether or not one overlaps the player.</returns>
    protected virtual (Collider? Part, bool HasAny) Touching(ColliderRole role, PixelRect player)
    {
        bool hasAny = false;
        foreach (Collider collider in EntityNode.CollidersOf(this))
        {
            if (!collider.Enabled || collider.Role != role)
                continue;
            hasAny = true;
            if (collider.RoomRect.Overlaps(player))
                return (collider, true);
        }

        return (null, hasAny);
    }

    /// <summary>The enemy's body collider, which moving needs.</summary>
    /// <returns>The collider; an enemy with none is an error.</returns>
    protected virtual Collider RequireBody() =>
        Body ?? throw new InvalidOperationException($"The enemy \"{Name}\" has no body collider to move with.");
}
