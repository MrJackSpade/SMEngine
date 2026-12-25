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
public abstract partial class Enemy : Node2D, IRoomEntity, IHittable, IPlaced, IReadsDefinition, Movement.IMoves, ISoundSource, IHasModCode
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

    /// <summary>The updates left of the status it is in; it may be over while the status still waits for its next turn to end.</summary>
    private Countdown _statusLeft = Countdown.Over;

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

    /// <summary>Its health.</summary>
    public virtual Health Health => _health ?? throw new InvalidOperationException($"The enemy \"{Name}\" is not in a room.");

    /// <summary>The status it is in, by name; empty for none.</summary>
    public virtual string Status { get; private set; } = "";

    /// <summary>Whether it is frozen.</summary>
    public virtual bool IsFrozen => Status == Frozen;

    /// <summary>How many more updates the enemy's status lasts; none when it is in no status.</summary>
    public virtual int StatusUpdatesLeft => Status.Length > 0 ? _statusLeft.Remaining : 0;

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

    /// <summary>Its timelines, by name.</summary>
    public virtual TimelineSet Timelines { get; private set; } = TimelineSet.None;

    /// <summary>The name of the timeline it is showing; empty for none.</summary>
    public virtual string Playing { get; private set; } = "";

    /// <summary>Whether its timeline is held where it is rather than moving on each update. An enemy sets this for as long as something keeps it from acting.</summary>
    protected virtual bool HoldsTimeline { get; set; }

    /// <summary>
    /// Ends the step of its timeline it is on, whatever time the step had left (<see cref="TimelinePlayer.EndStep"/>):
    /// what it shows stays, and its timeline's next update is the first of what follows.
    /// </summary>
    protected virtual void EndTimelineStep() => _animation?.EndStep();

    /// <summary>Whether the timeline it is showing, one that does not loop, has played through.</summary>
    public virtual bool AnimationIsOver => _animation is { IsOver: true };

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
    protected virtual GameRandom Random => Room.Session.Random;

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
            SurfaceEmission.AddFaintTo(visual, Room.Session.Definition.EnemyGlow);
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
        bool settlesHits = !unhittableAtStart && (hadTurn || !Room.Session.Definition.PlayRules.EnemyTakesNoHitsOnFirstTurn);
        if (settlesHits && !SettlesHitsAfterActing && !SettleHits())
            return;

        // Pushed back by a blow, it goes that way for as long as the blow says, by its body, whatever else it does.
        if (_knockedBack.IsRunning)
        {
            _knockedBack = _knockedBack.Stepped();
            MoveAcrossBy(_knockedBackBy);
        }

        // A hurt stops its behaviour from the turn the hit lands on, and holds off a status's time meanwhile. A
        // status holds the turn that finds its time run out, or finds that it no longer lasts, and ends with it;
        // on any other turn its time runs down. Being frozen ends the hurt's flash. A freeze whose time runs out on
        // this turn lets its body go at once: it holds the enemy still until it ends, but blocks no more.
        bool heldByHurt = StunnedWhileHurt && _hurt;
        bool heldByStatus = false;
        if (!heldByHurt && Status.Length > 0)
        {
            heldByStatus = IsFrozen;
            if (heldByStatus)
                (_flash, _hurt) = (Countdown.Over, false);
            if (_statusLeft.IsOver || !Room.Session.Definition.StatusLasts(Room.Session, Status))
            {
                EndStatus();
            }
            else
            {
                _statusLeft = _statusLeft.Stepped();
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
        if (_hurt && _flash.Remaining < Math.Max(1, Room.Session.Definition.EnemyHurtEndsAtFlashLeft))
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

    /// <summary>
    /// Whether its hits are settled at the end of its turn, once it has acted and its timeline has moved on, with the
    /// parts that turn has shaped, in place of before it acts: for a kind whose part that touches is shaped by the
    /// enemy's own acting, and is to take the player's shots and touch the player as it has just been left, not as it
    /// was a turn before. No enemy does unless its kind says so.
    /// </summary>
    public virtual bool SettlesHitsAfterActing => false;

    /// <summary>
    /// Settles the hits of its turn: the player's shots are tried against it, then its touch against the player, if
    /// it is not frozen. Returns whether it is still alive after them.
    /// </summary>
    /// <returns>True while it is still alive after them.</returns>
    protected virtual bool SettleHits()
    {
        Room.TryPlayerShotsAgainst(this);
        if (IsDead)
            return false;
        if (!FreezeHolds)
            TouchPlayer();
        return !IsDead;
    }

    /// <summary>This enemy's own behaviour for one update.</summary>
    protected abstract void Behave();

    /// <summary>
    /// Called in its behaviour's place on each turn a hurt holds the behaviour off: what of the enemy goes on while
    /// its body flashes. Nothing, unless the enemy says otherwise.
    /// </summary>
    protected virtual void WhileHurt()
    {
    }

    /// <summary>Shows the timeline named <paramref name="name"/> from its start. Naming the one showing changes nothing unless <paramref name="restart"/> is asked for.</summary>
    /// <param name="name">The timeline, by its name among the definition's <c>timelines</c>.</param>
    /// <param name="restart">Whether it begins again where it is the one showing already; it goes on when not given.</param>
    protected virtual void Play(string name, bool restart = false)
    {
        if (name == Playing && !restart && _animation is not null)
            return;
        Playing = name;
        if (_restTimeline.Length == 0)
            _restTimeline = name;
        _animation = new TimelinePlayer(Timelines.Get(name));
        ShowStep(_animation.Shown);
    }

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the step showing has had its time: the
    /// picture showing stays out its updates, none of the cues left of the timeline it leaves come, and the new
    /// timeline's first cues come as its first step begins. It is the timeline playing from now.
    /// </summary>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    /// <param name="name">The timeline, by its name among the definition's <c>timelines</c>.</param>
    protected virtual void PlayAfterStep(string name)
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowWith(Timelines.Get(name));
    }

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the picture showing has been held
    /// <paramref name="updates"/> more updates, whatever time its step had left: none of the cues left of the
    /// timeline it leaves come. It is the timeline playing from now.
    /// </summary>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    /// <param name="name">The timeline, by its name among the definition's <c>timelines</c>.</param>
    /// <param name="updates">How many more updates the picture showing is held, at least 1.</param>
    protected virtual void PlayAfterHolding(string name, int updates)
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowAfterHolding(Timelines.Get(name), updates);
    }

    /// <summary>
    /// The place its timeline has reached, to pick it up from again later. Asked while a cue is being acted on, that is
    /// just past that cue, with the rest of the step still to come; asked at any other time, it is the start of the
    /// step that follows the one showing.
    /// </summary>
    /// <returns>The place, to be given back to resume the timeline from.</returns>
    /// <exception cref="InvalidOperationException">It shows no timeline, or the one it shows has ended.</exception>
    protected virtual TimelineMark MarkTimeline()
    {
        TimelinePlayer playing = _animation ?? throw new InvalidOperationException($"The enemy \"{Name}\" shows no timeline to mark a place in.");
        if (_cueBeingActedOn >= 0)
            return new TimelineMark(Playing, _cueStep, _cueBeingActedOn + 1);
        if (playing.IsOver)
            throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" has ended and has no place to mark.");
        if (playing.IsAtStepStart || playing.IsFollowed)
            return new TimelineMark(Playing, playing.IsFollowed ? 0 : playing.StepIndex, 0);
        int next = playing.StepIndex + 1 < playing.Timeline.Steps.Count
            ? playing.StepIndex + 1
            : playing.Timeline.LoopsTo ?? throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" ends after the step showing.");
        return new TimelineMark(Playing, next, 0);
    }

    /// <summary>Picks its timeline up again from a place marked earlier.</summary>
    /// <param name="mark">The place, as <see cref="MarkTimeline"/> gave it.</param>
    protected virtual void ResumeTimeline(TimelineMark mark)
    {
        Playing = mark.Name;
        _animation = TimelinePlayer.Resuming(Timelines.Get(mark.Name), mark.Step, mark.CuesPassed);
        ShowStep(_animation.Shown);
    }

    /// <summary>
    /// The picture shown for a step of its timeline. The engine's enemy shows the step's own; an enemy whose pictures
    /// depend on something more, such as what state its body is in, says which here.
    /// </summary>
    /// <param name="step">The step about to be shown.</param>
    /// <returns>The picture's file; empty to show nothing.</returns>
    protected virtual string PictureOf(TimelineStep step) => step.Picture;

    /// <summary>
    /// Shows a step of its timeline on its own visual: the picture it shows for the step, where the step puts its
    /// picture. A timeline that places its own pictures is shown where it places them.
    /// </summary>
    /// <param name="step">The step to show, of its own timeline or of the copy played for the look alone.</param>
    protected virtual void ShowStep(TimelineStep step)
    {
        // A step shown as another picture than its own is shown as that picture, not as the pieces the step has.
        string shown = PictureOf(step);
        Visual?.Show(shown == step.Picture ? step : step with { Picture = shown, Pieces = null });
    }

    /// <summary>
    /// Called for each cue the enemy's timeline reaches that is the enemy's own. The base acts on three itself:
    /// "sound:" and a sound's name asks for that sound, "always_active" makes the enemy go on behaving however far
    /// from the view it is, and "not_always_active" ends that. For an enemy whose colliders have poses
    /// (<see cref="PoseColliders"/>) it acts on a fourth: "pose:" and a pose's name puts them in that pose. And two let
    /// a timeline react: "branch:" with a condition and a timeline goes to that timeline where the condition holds, and
    /// "interrupt:" with the same breaks off for it and comes back (<see cref="ConditionHolds"/>, <see cref="Interrupt"/>).
    /// </summary>
    /// <param name="cue">The cue, as the timeline's step writes it.</param>
    protected virtual void OnCue(string cue)
    {
        if (!TakesAnyCue)
            throw Cue.Unknown(cue, $"The enemy \"{Name}\"");
    }

    /// <summary>
    /// Whether a cue it does not act on is no error: so for a kind whose cues are for code the engine cannot read, as
    /// a mod's enemy's are. For every other kind a cue nothing acts on is a mistake in its data, and stops the game.
    /// </summary>
    protected virtual bool TakesAnyCue => this is IModded;

    private const string PoseCue = "pose:", BranchCue = "branch:", InterruptCue = "interrupt:";

    /// <summary>The place in the timeline it broke off for another (<see cref="Interrupt"/>); none while it has broken off none.</summary>
    private TimelineMark? _interrupted;

    /// <summary>The playing of the timeline it broke off for, which gives way when it has played to its end.</summary>
    private TimelinePlayer? _interrupting;

    /// <summary>
    /// Whether a condition one of its timelines names holds now: asked as the timeline reaches a "branch:" or an
    /// "interrupt:" cue, by the condition's name, as a cue is answered by its name. The timeline's data says what is
    /// shown and asked; the enemy's code says what is so. The engine's enemy knows no condition: one it is asked is an error.
    /// </summary>
    /// <param name="condition">The condition's name, as the timeline's cue has it.</param>
    /// <returns>True where it holds now.</returns>
    /// <exception cref="InvalidOperationException">The enemy does not know the condition.</exception>
    protected virtual bool ConditionHolds(string condition) =>
        throw new InvalidOperationException($"The timeline \"{Playing}\" of the enemy \"{Name}\" asks whether \"{condition}\" holds, which the enemy does not know.");

    /// <summary>
    /// Breaks its timeline off for <paramref name="timeline"/> and comes back: the place it has reached is kept
    /// (<see cref="MarkTimeline"/>), the other plays from its start, and when that has played to its end the first goes on
    /// from the place kept. Something else played meanwhile leaves the place kept, to be come back to by
    /// <see cref="ResumeInterrupted"/>. Breaking off again before coming back keeps only the later place.
    /// </summary>
    /// <param name="timeline">The name of the timeline to play in between.</param>
    protected virtual void Interrupt(string timeline)
    {
        _interrupted = MarkTimeline();
        Play(timeline, restart: true);
        _interrupting = _animation;
    }

    /// <summary>Whether it has broken a timeline off that it has yet to come back to.</summary>
    protected virtual bool HasInterrupted => _interrupted is not null;

    /// <summary>Goes on with the timeline it broke off, from the place kept.</summary>
    /// <exception cref="InvalidOperationException">It has broken none off.</exception>
    protected virtual void ResumeInterrupted()
    {
        TimelineMark mark = _interrupted ?? throw new InvalidOperationException($"The enemy \"{Name}\" has broken off no timeline to go on with.");
        (_interrupted, _interrupting) = (null, null);
        ResumeTimeline(mark);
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

    /// <summary>
    /// The answer the whole of it gives a hit while it is in a state that shields it, by the answer's name; empty
    /// while nothing shields it, and each part answers as its pose says.
    /// </summary>
    protected virtual string ShieldedAs => "";

    /// <summary>Whether <paramref name="name"/> is an answer the kind acts on itself, which its data need give no rules.</summary>
    /// <param name="name">The answer's name, as a pose or a state gives it.</param>
    /// <returns>True for an answer the enemy acts on itself.</returns>
    protected virtual bool HasOwnAnswer(string name) => false;

    /// <summary>
    /// The name of the answer <paramref name="part"/> gives a hit now: what shields the whole of it, or else what its
    /// pose says of the part; empty where neither says. A hitbox named for a hurtbox, with "Touch" after, is the same part.
    /// </summary>
    /// <param name="part">The part a hit landed on.</param>
    /// <returns>The answer's name; empty for a part that answers by its reactions.</returns>
    protected virtual string ShotAnswer(Collider part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return ShieldedAs is { Length: > 0 } shield ? shield : PoseColliders?.ShotAnswer(PartNameOf(part)) ?? "";
    }

    /// <summary>What <paramref name="part"/> does at a touch in its pose, in the kind's own words; empty where the pose says nothing.</summary>
    /// <param name="part">The part the player touches.</param>
    /// <returns>What it does, in the enemy's own words; empty where its pose says nothing.</returns>
    protected virtual string TouchAnswer(Collider part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return PoseColliders?.TouchAnswer(PartNameOf(part)) ?? "";
    }

    /// <summary>The name a pose knows a part by: its collider's own.</summary>
    /// <param name="part">One of its colliders.</param>
    /// <returns>The part's name.</returns>
    protected virtual string PartNameOf(Collider part)
    {
        const string Touch = "Touch";
        string name = part.Name.ToString();
        return name.EndsWith(Touch, StringComparison.Ordinal) ? name[..^Touch.Length] : name;
    }

    /// <summary>Called as a hit is turned back by the answer of <paramref name="part"/>: for what the enemy does besides.</summary>
    /// <param name="hit">The hit turned back.</param>
    /// <param name="part">The part that turned it back.</param>
    protected virtual void OnTurnedBack(Hit hit, Collider part)
    {
    }

    /// <summary>The pose its colliders are in, by name; empty before its first, and for an enemy with none.</summary>
    protected virtual string PoseName => PoseColliders?.Current ?? "";

    /// <summary>Called once a "pose:" cue has put its colliders in the pose <paramref name="pose"/>: for what else of the enemy goes by its pose.</summary>
    /// <param name="pose">The pose's name among those its data gives.</param>
    protected virtual void OnPoseTaken(string pose)
    {
    }

    /// <summary>The shot of the given name from its data file.</summary>
    /// <param name="name">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <returns>The shot, ready to be launched; a name its data has none of is an error.</returns>
    /// <exception cref="InvalidOperationException">The enemy's data gives it no shot of that name.</exception>
    protected virtual ShotType Shot(string name) =>
        _shots.TryGetValue(name, out ShotType? shot) ? shot : throw new InvalidOperationException($"The enemy \"{Name}\" has no shot named \"{name}\".");

    /// <summary>
    /// Launches one of its shots from <paramref name="at"/> at <paramref name="velocity"/>, and returns the
    /// projectile. The shot begins on the whole pixels of the place given, whatever part of a pixel the enemy's own
    /// place lends it, which keeps a shot's path the same wherever the enemy stands within its pixel; with
    /// <paramref name="keepsPartPixel"/> it begins exactly there, part of a pixel and all, for a kind that asks it.
    /// </summary>
    /// <param name="shot">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <param name="at">Where in the room it is launched from.</param>
    /// <param name="velocity">Its speed across and down, in pixels an update.</param>
    /// <param name="keepsPartPixel">Whether it begins exactly there, and not on the whole pixel; on the whole pixel when not given.</param>
    /// <returns>The shot launched. One the room had no place for is in no room: it has ended.</returns>
    protected virtual Projectile Fire(string shot, PixelPosition at, PixelVelocity velocity, bool keepsPartPixel = false)
    {
        ShotType type = Shot(shot);
        Projectile projectile = type.Launch(keepsPartPixel ? at : PixelPosition.FromWhole(at.X.Whole, at.Y.Whole), velocity, HitSide.Enemies, this, this);

        // With no place free in the room the shot is not fired: what is returned is in no room, and is done with.
        if (Room.Spawn(projectile) && type.Sound.Length > 0)
            Room.Session.Sounds.Request(type.Sound, channel: "enemies", from: this);
        return projectile;
    }

    /// <summary>Launches one of its shots from <paramref name="at"/> straight toward <paramref name="target"/> at <paramref name="speed"/>.</summary>
    /// <param name="shot">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <param name="at">Where in the room it is launched from.</param>
    /// <param name="target">Where in the room it is aimed.</param>
    /// <param name="speed">How fast it flies, in pixels an update.</param>
    /// <returns>The shot launched.</returns>
    protected virtual Projectile FireAt(string shot, PixelPosition at, PixelPosition target, Pixels speed) =>
        Fire(shot, at, Heading.Toward(at, target).Velocity(speed));

    /// <summary>
    /// Launches a volley of one of its shots from <paramref name="at"/>, one along each of <paramref name="headings"/>
    /// in the order given, each at <paramref name="speed"/>. Returns the shots launched, in that order.
    /// </summary>
    /// <param name="shot">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <param name="at">Where in the room they are launched from.</param>
    /// <param name="speed">How fast each flies, in pixels an update.</param>
    /// <param name="headings">The way each flies, in the order they are launched.</param>
    /// <returns>The shots launched, in that order.</returns>
    protected virtual IReadOnlyList<Projectile> FireVolley(string shot, PixelPosition at, Pixels speed, IEnumerable<Heading> headings)
    {
        ArgumentNullException.ThrowIfNull(headings);
        return [.. headings.Select(heading => Fire(shot, at, heading.Velocity(speed)))];
    }

    /// <summary>
    /// Launches a fan of <paramref name="count"/> of one of its shots from <paramref name="at"/>, spread evenly about
    /// <paramref name="middle"/> with <paramref name="between"/> of a turn from each to the next
    /// (<see cref="Heading.PerTurn"/> to a whole turn), from the one furthest back round to the one furthest on.
    /// </summary>
    /// <param name="shot">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <param name="at">Where in the room they are launched from.</param>
    /// <param name="speed">How fast each flies, in pixels an update.</param>
    /// <param name="middle">The way the middle of the fan points.</param>
    /// <param name="count">How many shots.</param>
    /// <param name="between">The angle between one and the next, in steps of a turn of 65536.</param>
    /// <returns>The shots launched, from one edge of the fan to the other.</returns>
    protected virtual IReadOnlyList<Projectile> FireFan(string shot, PixelPosition at, Pixels speed, Heading middle, int count, int between)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        Heading first = middle.Turned(-between * (count - 1) / 2);
        return FireVolley(shot, at, speed, Enumerable.Range(0, count).Select(index => first.Turned(between * index)));
    }

    /// <summary>
    /// Launches a ring of <paramref name="count"/> of one of its shots from <paramref name="at"/>, evenly all the way
    /// round, the first along <paramref name="from"/>.
    /// </summary>
    /// <param name="shot">The shot, by its name among the definition's <c>shots</c>.</param>
    /// <param name="at">Where in the room they are launched from.</param>
    /// <param name="speed">How fast each flies, in pixels an update.</param>
    /// <param name="count">How many shots.</param>
    /// <param name="from">The way the first flies; straight right where none is given.</param>
    /// <returns>The shots launched, in turn round the ring.</returns>
    protected virtual IReadOnlyList<Projectile> FireRing(string shot, PixelPosition at, Pixels speed, int count, Heading from = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return FireVolley(shot, at, speed, Enumerable.Range(0, count).Select(index => from.Turned(Heading.PerTurn / count * index)));
    }

    /// <summary>Asks for a sound, with a priority for a name that does not say its own.</summary>
    /// <param name="sound">The sound, by its name: its file is <c>sounds/</c>, the name, and <c>.ogg</c>.</param>
    /// <param name="priority">How readily it gives way where many of the game's own sounds wait; normal when not given.</param>
    protected virtual void Sound(string sound, SoundPriority priority = SoundPriority.Normal)
    {
        if (sound.Length > 0)
            Room.Session.Sounds.Request(sound, channel: "enemies", priority: priority, from: this);
    }

    /// <summary>Whether hits of a side can land on it now: not its own side's, and none while it is dead or asleep.</summary>
    /// <param name="side">Whose hit it is: the player's, the enemies' or the room's.</param>
    /// <returns>True where one can.</returns>
    public virtual bool IsHitBy(HitSide side) => side != HitSide.Enemies && !IsDead && !IsAsleep;

    /// <summary>
    /// Whether it has risen to fight, where it is a boss whose fight has started: most have from the first, and one that lies or sits
    /// a while, or fights first as something else, says when it has. Presentation alone asks.
    /// </summary>
    public virtual bool HasRisenToFight => true;

    /// <summary>An enemy is not part of the room, unless it is a kind that is made of the room's blocks.</summary>
    public virtual bool IsOfTheRoom => false;

    /// <summary>Whether it stops <paramref name="hit"/>, a shot that would go on through it, where the shot met <paramref name="part"/> of it.</summary>
    /// <param name="hit">The hit: the damage it brings, its kinds, and where it came from.</param>
    /// <param name="part">The collider of the enemy's it met, by its name.</param>
    /// <returns>True to stop the shot there, false to let it go on.</returns>
    public virtual bool Stops(Hit hit, Collider part) => false;

    /// <summary>Makes the enemy flash for <paramref name="updates"/> updates, as a hit that hurt it does.</summary>
    /// <param name="updates">For how many updates, sixty to a second.</param>
    protected virtual void FlashFor(int updates)
    {
        _flash = Countdown.Of(updates);
        Room.MarkHurt(Name);
    }

    /// <summary>
    /// Makes the enemy hurt with no hit, flashing for <paramref name="updates"/> updates: whatever a hurt holds off
    /// is held off from its next turn, as after a hit that hurt it.
    /// </summary>
    /// <param name="updates">For how many updates it flashes; with 0 it is hurt for the one turn alone.</param>
    protected virtual void BeHurtFor(int updates)
    {
        FlashFor(updates);
        _hurt = true;
    }

    /// <summary>Makes it one no hit can land on for <paramref name="updates"/> updates, as after a hit whose reaction says so.</summary>
    /// <param name="updates">For how many updates, sixty to a second; 0 ends it.</param>
    protected virtual void BeUnhittableFor(int updates) => _unhittable = Countdown.Of(updates);

    /// <summary>Ends its hurt and its flash at once: its behaviour is held off no longer, from the turn this is called on.</summary>
    protected virtual void EndHurt() => (_flash, _hurt) = (Countdown.Over, false);

    /// <summary>
    /// Has the player's shots tried against the enemy again, each where it stands and the enemy where it now is: for
    /// an enemy a part of which meets shots at a moment of its own turn, and not with the rest of it before it acts.
    /// Its own answer to a hit (<see cref="TakeHit"/>) says which of its parts answer at which of the two moments.
    /// </summary>
    protected virtual void TryPlayerShotsNow() => Room.TryPlayerShotsAgainst(this);

    /// <summary>
    /// The damage <paramref name="hit"/> does to the enemy, by its answer to it (<paramref name="reaction"/>): the damage
    /// the hit brings in this game (<see cref="GameDefinition.DamageToEnemies"/>), lessened or added to by the answer.
    /// </summary>
    /// <param name="reaction">Its answer to the hit, as <see cref="ReactionTo"/> gives it.</param>
    /// <param name="hit">The hit that landed.</param>
    /// <returns>The damage, a whole number.</returns>
    protected virtual int DamageOf(Reaction reaction, Hit hit)
    {
        ArgumentNullException.ThrowIfNull(reaction);
        ArgumentNullException.ThrowIfNull(hit);
        return reaction.DamageFrom(Room.Session.Definition.DamageToEnemies(Room.Session, hit));
    }

    /// <summary>Takes a hit that landed on it: it answers as the part struck does, by its pose or its reactions, and is hurt, frozen, killed or unharmed by it.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">The part of it the hit landed on.</param>
    /// <returns>What became of the hit, which says whether a shot is spent on it.</returns>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        if (IsDead)
            return HitResult.Ignored;

        // A hit its reaction lets pass takes no notice of it, whatever state it is in.
        Reaction reaction = ReactionTo(hit, part);

        // One the part's answer turns is turned back before anything else is made of it.
        if (_answers.To(ShotAnswer(part), hit) is (HitOutcome.Turned, var unlessHarmed) && !(unlessHarmed && DamageOf(reaction, hit) > 0))
        {
            OnTurnedBack(hit, part);
            return HitResult.TurnedBack;
        }

        if (reaction.Passes)
            return HitResult.Ignored;

        // One it swallows does nothing to it and is spent on it, with nothing shown.
        if (reaction.Swallows)
            return HitResult.Dud;
        if (_unhittable.IsRunning)
            return HitResult.Absorbed;

        int damage = DamageOf(reaction, hit);
        Health health = HealthOf(part);
        bool lethal = damage > 0 && health.WouldBeEmptiedBy(damage);
        bool takesStatus = reaction.StatusWhen == StatusWhen.Always ||
            (reaction.StatusWhen == StatusWhen.InsteadOfDying && lethal && !(Status == reaction.Status && _statusLeft.IsRunning));
        bool wasFrozen = IsFrozen;
        if (takesStatus)
        {
            BeginStatus(reaction.Status, Room.StatusUpdatesFor(reaction.Status, reaction.StatusUpdates));
            _unhittable = Countdown.Of(reaction.StatusUnhittableUpdates);
        }

        if (reaction.StatusWhen == StatusWhen.InsteadOfDying && takesStatus)
        {
            // The hit that would have killed it hurts it in everything but its health: it flashes and is heard as
            // from any hit, and the hurt holds off its turns, the status's time with them, for as long.
            BeHurtFor(Math.Max(0, HurtFlashUpdates - hit.FlashFewer));
            if (!wasFrozen && !hit.Quiet)
                Sound(_hurtSound);
            return HitResult.Hurt;
        }
        if (damage == 0)
        {
            if (takesStatus)
                return HitResult.Hurt;
            // One its reaction says it is only struck by shows no dud.
            if (reaction.Touches)
            {
                OnAbsorbed(hit, part);
                return HitResult.Touched;
            }

            HitResult answer = LeaveDud(hit);
            OnAbsorbed(hit, part);
            return answer;
        }

        health.Take(damage);
        if (ReferenceEquals(health, Health))
            TakeFromGroupHealth(damage);
        _unhittable = Countdown.Of(reaction.UnhittableUpdates);
        BeHurtFor(Math.Max(0, HurtFlashUpdates - hit.FlashFewer));
        WasJustHurt = true;
        if (!IsFrozen && !hit.Quiet)
            Sound(_hurtSound);
        if (health.IsEmpty)
        {
            _destroyedBy = hit;
            if (!DiesAtOnce(hit))
                return HitResult.Hurt;
            Die();
            return HitResult.Destroyed;
        }

        // A blow that pushes pushes what it hurts and does not kill, where it has a body to be moved by: the way the
        // blow was going, or away from where it came from.
        if (hit.Knockback is { } knockback && Body is not null)
        {
            bool leftward = hit.Direction.X.IsZero ? hit.From is { } from && from.X > Position.X : hit.Direction.X < Pixels.Zero;
            (_knockedBack, _knockedBackBy) = (Countdown.Of(knockback.Updates), leftward ? Pixels.Zero - knockback.Speed : knockback.Speed);
        }

        OnHurt(hit, part);
        return HitResult.Hurt;
    }

    /// <summary>
    /// Called when a hit has emptied the enemy's health. An enemy whose death plays out over some updates returns
    /// false, takes no more hits, and calls <see cref="Die()"/> itself when it is done.
    /// </summary>
    /// <param name="hit">The hit that emptied it: the damage it brings, its kinds, and where it came from.</param>
    /// <returns>True to die now, false to be dead only once <c>die</c> is called.</returns>
    protected virtual bool DiesAtOnce(Hit hit) => true;

    /// <summary>
    /// The reaction to a hit that landed on <paramref name="part"/>: what its reactions say, as the answer the part
    /// gives (<see cref="ShotAnswer"/>) changes it. An enemy whose parts react differently yet says so here.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">The part it landed on.</param>
    /// <returns>What the hit does to it.</returns>
    protected virtual Reaction ReactionTo(Hit hit, Collider part)
    {
        Reaction reaction = _reactions.To(hit);
        return _answers.To(ShotAnswer(part), hit).Outcome switch
        {
            HitOutcome.Passes => reaction with { Passes = true },
            HitOutcome.Swallowed => reaction with { Swallows = true },
            HitOutcome.Nothing => reaction.TakingNothing(),
            _ => reaction,
        };
    }

    /// <summary>
    /// The health a hit that landed on <paramref name="part"/> is taken from; emptying it destroys the enemy. The
    /// engine's enemy has one health. An enemy whose parts each have health of their own says which here.
    /// </summary>
    /// <param name="part">The collider of the enemy's the hit met.</param>
    /// <returns>The health the hit takes from.</returns>
    protected virtual Health HealthOf(Collider part) => Health;

    /// <summary>What the enemy leaves when it is destroyed, as its data file gives it.</summary>
    protected virtual DropTable Drops => _drops;

    /// <summary>
    /// Leaves what the enemy's data gives for a shot that does it no harm ("dud"), where the shot is, and asks for
    /// the dud's sound. Only a hit that comes of something with a place leaves it, and only an enemy whose data gives
    /// one: the answer is then that the hit was a dud, and otherwise that it was absorbed. An enemy that answers a
    /// hit itself answers a harmless one with this.
    /// </summary>
    /// <param name="hit">The harmless hit; what is left is left where it says it is, and nothing is for one with no place.</param>
    /// <returns>What becomes of the shot: it is spent, and did no harm.</returns>
    protected virtual HitResult LeaveDud(Hit hit)
    {
        if (hit.At is not { } at || (_dudEffect.Length == 0 && _dudSound.Length == 0))
            return HitResult.Absorbed;
        if (_dudEffect.Length > 0)
            LeaveEffect(_dudEffect, at);
        Sound(_dudSound);
        return HitResult.Dud;
    }

    /// <summary>Called when a hit landed on the enemy and did it no damage and gave it no status.</summary>
    /// <param name="hit">The harmless hit.</param>
    /// <param name="part">The collider of the enemy's it met.</param>
    protected virtual void OnAbsorbed(Hit hit, Collider part)
    {
    }

    /// <summary>Called when a hit hurt the enemy without destroying it.</summary>
    /// <param name="hit">The hit: the damage it brings, its kinds, and where it came from.</param>
    /// <param name="part">The collider of the enemy's it met, by its name.</param>
    protected virtual void OnHurt(Hit hit, Collider part)
    {
    }

    /// <summary>
    /// Destroys the enemy: it is recorded as gone and taken out of its room, and it leaves its <see cref="Remains"/>,
    /// which play its death and then leave its drop. One with no death to play leaves its drop at once. The death is
    /// the one its data gives for what destroyed it.
    /// </summary>
    public virtual void Die() => DieOf(DeathEffectFor(_destroyedBy), _destroyedBy);

    /// <summary>
    /// Destroys the enemy in the death its data gives when no hit decides it, whatever hit last emptied its health: for
    /// an end that does not strike it, as a boss whose form ends takes the small enemies it formed with it, one of
    /// which a hit emptied before and which formed again whole since.
    /// </summary>
    protected virtual void DieUnstruck() => DieOf(DeathEffectFor(null), null);

    /// <summary>
    /// Destroys the enemy as <see cref="Die()"/> does, in the death it names itself: <paramref name="death"/>, the
    /// data file of the timeline its remains play, in place of the one its data gives for what destroyed it; empty
    /// for no death to play. For an enemy whose death is settled by something of its own as it dies.
    /// </summary>
    /// <param name="death">The data file of the death's timeline; empty for a death that shows nothing.</param>
    [ModName("die_playing")]
    protected virtual void Die(string death) => DieOf(death, _destroyedBy);

    /// <summary>Destroys the enemy in <paramref name="death"/>, as <see cref="Die(string)"/> does, struck by <paramref name="by"/>, the hit that emptied its health; null for none.</summary>
    /// <param name="death">The data file of the timeline its remains play; empty to leave its drop at once.</param>
    /// <param name="by">The hit that emptied its health, which only the room's looks are told of here; null for none.</param>
    protected virtual void DieOf(string death, Hit? by)
    {
        ArgumentNullException.ThrowIfNull(death);
        if (IsDead)
            return;
        IsDead = true;

        // Dead, it stands in nobody's way from this moment: what moves later on the update it died on, as the
        // player does who stood on it frozen, does not meet it.
        DropFrozenSolid();
        if (Solid is not null)
            Solid.Enabled = false;
        if (CountsAmongKilled)
            Room.CountKilled();
        if (!RespawnsWhenKilled)
            Room.MarkGone(Name);
        Sound(_deathSound);
        // One that no longer comes back leaves its copy unused, and the copy goes with it as it leaves the room.
        Enemy? replacement = RespawnsWhenKilled ? _replacement : null;
        if (replacement is not null)
        {
            _replacement = null;
            // What comes back in its place takes its turns where it took them.
            Room.GiveTurnOf(this, replacement);
            OnReplacedBy(replacement);
        }
        if (death.Length > 0)
        {
            var remains = Remains.Of(FrameTimeline.Read(Room.Content, death), Position, _drops);
            LeftRemains = remains;
            if (replacement is not null)
                remains.ReplaceWith(replacement, Room.Session.Definition.SpentDropUpdates);
            Room.Spawn(remains);
        }
        else
        {
            Pickup? pickup = Drop(_drops, Position);
            if (replacement is not null)
                Room.SpawnLater(replacement, pickup is null ? [] : [pickup], Room.Session.Definition.SpentDropUpdates);
        }

        LetGoOfAll();
        OnDied();
        TellGroupOfDeath(sharedHealthSpent: SharesGroupHealth && Health.IsEmpty);
        if (Room.AnswersMoments)
            Room.Happens(RoomMoments.EnemyDied, Name, DataFile);
        if (Room.TellsLooks)
        {
            Room.Signal(Engine.Looks.LookSignals.EnemyDied, Position, DeathFacts(death, by));
            // The drop its remains leave is told as its own.
            if (LeftRemains is { } left)
                Room.Looks!.KeepRemainsOf(left, Room.Looks.SeenOf(this));
        }

        Room.Remove(this);
    }

    /// <summary>
    /// Its death as a look is told of it (#5311), in <paramref name="death"/>, struck by <paramref name="by"/>, as it is now: its
    /// body, its colours, the handle the room's looks know it by, whether it is frozen, the hit, and each picture it shows.
    /// </summary>
    /// <param name="death">The data file of the death's timeline; empty where it plays none.</param>
    /// <param name="by">The hit that emptied its health; null for a death nothing struck.</param>
    /// <returns>What a look is told of the death.</returns>
    protected virtual Engine.Looks.DeathFacts DeathFacts(string death, Hit? by)
    {
        Engine.Looks.KillingHit? hit = null;
        if (by is not null)
        {
            // Whoever caused it, where that is something with a place that is still there.
            PixelPosition? stood = by.Source is GodotObject gone && !IsInstanceValid(gone) ? null : (by.Source as ICollisionOwner)?.Position;
            hit = new Engine.Looks.KillingHit(by.Direction.X.ToNumber(), by.Direction.Y.ToNumber(), [.. by.Kinds.Select(kind => kind.Name)],
                stood?.X.ToNumber(), stood?.Y.ToNumber());
        }

        Engine.Looks.SeenEnemy seen = Room.Looks!.SeenOf(this);
        return new Engine.Looks.DeathFacts(OwnRect is { } own ? Engine.Looks.LookRect.Of(own) : null, DataFile, death, Engine.Looks.LookColour.OfShown(Visuals),
            seen, IsFrozen, hit, seen.Pictures);
    }

    /// <summary>It as a look is told of it (#5311): its body and the colours of the pictures it shows, as they are now.</summary>
    internal virtual Engine.Looks.ThingFacts LookFacts => new(OwnRect is { } own ? Engine.Looks.LookRect.Of(own) : null, Engine.Looks.LookColour.OfShown(Visuals));

    /// <summary>
    /// Tells the room's looks that it was frozen or thawed, where that is what <paramref name="wasFrozen"/> says has just
    /// happened and it lives on, and any look is told what happens.
    /// </summary>
    /// <param name="wasFrozen">Whether it was frozen before the status it is in now began, or the last one ended.</param>
    protected virtual void TellFreeze(bool wasFrozen)
    {
        if (IsFrozen != wasFrozen && !IsDead && Room.TellsLooks)
            Room.Signal(IsFrozen ? Engine.Looks.LookSignals.EnemyFrozen : Engine.Looks.LookSignals.EnemyThawed, Position, LookFacts);
    }

    /// <summary>What it left where it died, for what shows its death another way; none before it dies, or where its death leaves none.</summary>
    internal virtual Remains? LeftRemains { get; private set; }

    /// <summary>The sound of its death, by name, as its data gives it ("death", "sound"); empty when it has none.</summary>
    protected virtual string SoundOfDeath => _deathSound;

    /// <summary>The timeline of its death by <paramref name="hit"/>; of its death by nothing in particular when that is null.</summary>
    /// <param name="hit">The hit that emptied its health; null for none.</param>
    /// <returns>The timeline's data file; empty for a death that shows nothing.</returns>
    protected virtual string DeathEffectFor(Hit? hit)
    {
        if (hit is { } by)
        {
            foreach ((HitKind kind, string effect) in _deathEffectsByKind)
            {
                if (by.Carries(kind))
                    return effect;
            }
        }

        return _deathEffect;
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // A copy never used, because the enemy left its room alive, goes with it.
        if (_replacement is { } unused && IsInstanceValid(unused))
            unused.Free();
        _replacement = null;
        (this as IModded)?.LetGoOfCode();
    }

    /// <summary>
    /// Leaves an effect in the room at <paramref name="at"/>, by the data file of its timeline; standing where
    /// <paramref name="standing"/> says, or where what is launched and left lies.
    /// </summary>
    /// <param name="file">The timeline's data file, as "effects/dud_shot.json".</param>
    /// <param name="at">Where in the room it is left.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    /// <returns>The effect left.</returns>
    [ModName("leave_effect_standing")]
    protected virtual Effect LeaveEffect(string file, PixelPosition at, Standing? standing = null)
    {
        Effect effect = Effect.Of(FrameTimeline.Read(Room.Content, file), at, standing: standing);
        Room.Spawn(effect);
        return effect;
    }

    /// <summary>
    /// What a hit has left of the enemy, as it stands: for a kind that carries a hit of its own onto another enemy
    /// (<see cref="TakeAftermath"/>).
    /// </summary>
    public virtual HitAftermath AftermathOfHit => new(_shake.Remaining, _unhittable.Remaining, _flash.Remaining, Status, StatusUpdatesLeft);

    /// <summary>
    /// Gives the enemy what a hit left of another, or of a part of another: its shake, the time it cannot be hit, its
    /// hurt flash and its status take those counts in place of their own, a status of none ending the one it has.
    /// It counts them down on its own turns from then. Nothing of its health changes.
    /// </summary>
    /// <param name="left">What the hit left, as the enemy it landed on gives it (<see cref="AftermathOfHit"/>).</param>
    public virtual void TakeAftermath(HitAftermath left)
    {
        if (IsDead)
            return;
        _shake = Countdown.Of(left.ShakeShows);
        _unhittable = Countdown.Of(left.UnhittableUpdates);
        _flash = Countdown.Of(left.FlashUpdates);
        _hurt = left.FlashUpdates > 0;
        if (left.Status.Length > 0)
            BeginStatus(left.Status, left.StatusUpdates);
        else if (Status.Length > 0)
            EndStatus();
    }

    /// <summary>
    /// Takes the enemy out of its room at another's word, with no death: for a kind whose destroyed part deletes
    /// another enemy outright.
    /// </summary>
    public virtual void BeTakenOut() => Vanish();

    /// <summary>The holds it has on the player, each let go as it dies, is frozen or leaves its room.</summary>
    private readonly List<Hold> _holdsOnPlayer = [];

    /// <summary>
    /// Keeps <paramref name="hold"/> as a hold of this enemy's on the player: it is let go, if it holds, as the enemy
    /// dies, is frozen or leaves its room, so that the enemy does not have to remember to. Returns the hold.
    /// </summary>
    /// <param name="hold">The hold, which has not begun.</param>
    /// <returns>The same hold, kept.</returns>
    protected virtual Hold NewHold(Hold hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        _holdsOnPlayer.Add(hold);
        return hold;
    }

    /// <summary>Lets go of every hold it has on the player.</summary>
    protected virtual void LetGoOfAll()
    {
        foreach (Hold hold in _holdsOnPlayer)
            hold.LetGo();
    }

    /// <summary>
    /// Whether the player is safe from being taken by it now. A player still safe from their last hurt is, unless their
    /// body is itself an attack, and that meeting ends their safety. What takes hold of the player on touching them asks
    /// this once, in place of testing it itself.
    /// </summary>
    /// <returns>True while it may not take hold of them.</returns>
    protected virtual bool PlayerIsSafeFromBeingTaken()
    {
        Player player = Room.Player;
        bool bodyIsWeapon = player.BodyPowers.Any(power => power.IsActive);
        if (player.IsInvincible && !bodyIsWeapon)
            return true;
        if (bodyIsWeapon)
            player.BeInvincibleFor(0);
        return false;
    }

    /// <summary>Takes the enemy out of its room with no death: no effect, no drop, and not recorded as gone.</summary>
    protected virtual void Vanish()
    {
        if (IsDead)
            return;
        IsDead = true;
        LetGoOfAll();
        Room.Remove(this);
    }

    /// <summary>Rolls a drop table and leaves what it gives at <paramref name="at"/>. Returns the pickup left, if any.</summary>
    /// <param name="table">The table rolled: its own (<see cref="Drops"/>), or another a kind scatters by.</param>
    /// <param name="at">Where in the room the pickup is left.</param>
    /// <returns>The pickup; none where the roll came to nothing or the room has no place for it.</returns>
    protected virtual Pickup? Drop(DropTable table, PixelPosition at)
    {
        return Pickups.Dropped(Room, table, at, this);
    }

    /// <summary>
    /// Rolls a drop table <paramref name="count"/> times, each drop left where one draw of the play's generator puts it
    /// in <paramref name="about"/>, laid from <paramref name="from"/>: a place is drawn, then that drop is rolled, and
    /// so on in turn.
    /// </summary>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    /// <param name="count">How many times it is rolled.</param>
    /// <param name="about">Where about the middle each may lie.</param>
    /// <param name="from">The middle they are scattered from, in the room.</param>
    protected virtual void DropScattered(DropTable table, int count, Scatter about, PixelPosition from)
    {
        for (int drop = 0; drop < count; drop++)
            Drop(table, from + about.Place(Random.Draw()));
    }

    /// <summary>Called as the enemy is destroyed, before it leaves its room.</summary>
    protected virtual void OnDied()
    {
    }

    /// <summary>
    /// Called as an enemy that is replaced when killed dies, with the copy that will take its place, which has not
    /// yet entered the room. A kind something of which is not set afresh by its setup, and so is found by the next
    /// of its place as the last one left it, hands that on here.
    /// </summary>
    /// <param name="replacement">The copy that will take its place, of the same class as it, in no room yet.</param>
    protected virtual void OnReplacedBy(Enemy replacement)
    {
    }

    /// <summary>
    /// Whether the enemy is solid when it is not frozen, as a platform is: one that is not blocks only while frozen.
    /// </summary>
    public virtual bool IsSolidWhenNotFrozen => _solidWhenNotFrozen;

    /// <summary>
    /// Runs a freeze's time out: the enemy is let go of it on its next turn, as a freeze whose time has run out is.
    /// An enemy that is not frozen is left as it is.
    /// </summary>
    public virtual void Thaw()
    {
        if (IsFrozen)
            _statusLeft = Countdown.Over;
    }

    /// <summary>
    /// Puts the enemy in a status for a number of updates. Frozen, it stops and blocks and carries: by its solid
    /// collider, or, having none, by one the shape of its body.
    /// </summary>
    /// <param name="status">The status, by its name, as "frozen".</param>
    /// <param name="updates">For how many updates, sixty to a second.</param>
    public virtual void BeginStatus(string status, int updates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        bool wasFrozen = IsFrozen;
        Status = status;
        _statusLeft = Countdown.Of(updates);
        if (IsFrozen && Solid is not null)
            Solid.Enabled = true;
        if (IsFrozen && Solid is null && OwnSize is { } own)
        {
            if (_frozenSolid is null)
            {
                _frozenSolid = new Collider { Name = "FrozenSolid", Role = ColliderRole.Solid };
                AddChild(_frozenSolid);
                Room.Collision.Register(_frozenSolid);
            }

            _frozenSolid.Rect = own.Rect;
        }
        else if (!IsFrozen)
        {
            DropFrozenSolid();
        }
        if (IsFrozen != wasFrozen || !wasFrozen)
            Sound(_statusSounds.GetValueOrDefault(status, ""));
        if (IsFrozen)
            LetGoOfAll();
        TellFreeze(wasFrozen);
        OnStatusBegan(status);
        GiveGroupStatus(status, updates);
    }

    /// <summary>Called as the enemy is put in a status.</summary>
    /// <param name="status">The status, by its name.</param>
    protected virtual void OnStatusBegan(string status)
    {
    }

    /// <summary>Called as a status the enemy was in ends.</summary>
    /// <param name="status">The status, by its name.</param>
    protected virtual void OnStatusEnded(string status)
    {
    }

    /// <summary>
    /// Moves the enemy across by its speed and returns what happened. No solid stops an enemy but one that stands as
    /// part of the room, whatever the options say of solids.
    /// </summary>
    /// <summary>
    /// How its moves are tried against the room's blocks, unless a move says otherwise: the way the game's definition
    /// gives for its enemies (<see cref="GameDefinition.EnemyMoves"/>).
    /// </summary>
    protected virtual MoveOptions Moves => Room.Session.Definition.EnemyMoves;

    /// <summary>How its moves across are tried, unless a move says otherwise (<see cref="GameDefinition.EnemyMovesAcross"/>).</summary>
    protected virtual MoveOptions MovesAcross => Room.Session.Definition.EnemyMovesAcross;

    /// <summary>
    /// Moves it across by <paramref name="distance"/>, leftward when less than nothing, and says what stopped it:
    /// tried as its moves across are (<see cref="MovesAcross"/>), or as <paramref name="options"/> say.
    /// </summary>
    /// <param name="distance">How far, in pixels; less than nothing for leftward.</param>
    /// <param name="options">How the move is tried; as the game's enemies move across where none is given.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    protected virtual MoveResult MoveAcrossBy(Pixels distance, MoveOptions? options = null) =>
        Room.Mover.MoveAcross(MovingBody(), distance, options ?? MovesAcross);

    /// <summary>
    /// Moves it down by <paramref name="distance"/>, upward when less than nothing, and says what stopped it: tried
    /// as its moves are (<see cref="Moves"/>), or as <paramref name="options"/> say.
    /// </summary>
    /// <param name="distance">How far, in pixels; less than nothing for upward.</param>
    /// <param name="options">How the move is tried; as the game's enemies move where none is given.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    protected virtual MoveResult MoveDownBy(Pixels distance, MoveOptions? options = null) =>
        Room.Mover.MoveDown(MovingBody(), distance, options ?? Moves);

    /// <summary>Whether it stands on the room's blocks, by the way its moves are tried.</summary>
    [ModName("is_on_ground_as_enemies_move")]
    protected virtual bool IsOnGround => Room.Mover.IsOnGround(MovingBody(), Moves);

    /// <summary>
    /// Settles it on the sloped ground it stands in: a move across of no length, tried as its moves down are, which
    /// brings it to the slope's surface where it has sunk into it.
    /// </summary>
    protected virtual void SettleOnSlope() => Room.Mover.MoveAcross(MovingBody(), Pixels.Zero, Moves);

    /// <summary>Moves it across by its speed, as <paramref name="options"/> say, past any solid that is no part of the room.</summary>
    /// <param name="options">How it takes slopes, blocks and ways out as it moves.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    [ModName("move_across_at_speed")]
    protected virtual MoveResult MoveAcross(MoveOptions options) =>
        Room.Mover.MoveAcross(RequireBody(), Velocity.X, options with { StoppedBySolids = false });

    /// <summary>Moves the enemy down by its speed and returns what happened; as across, no solid but the room's stops it.</summary>
    /// <param name="options">How it takes slopes, blocks and ways out as it moves.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    [ModName("move_down_at_speed")]
    protected virtual MoveResult MoveDown(MoveOptions options) =>
        Room.Mover.MoveDown(RequireBody(), Velocity.Y, options with { StoppedBySolids = false });

    /// <summary>
    /// Whether the player stands on the enemy's solid collider: the two overlap across, the player's feet are no
    /// more than <paramref name="feetAbove"/> pixels over its top, and the middle of the player, reckoned that many
    /// pixels lower, lies above the collider's own. So a rider sunk into the top rides still, until their middle
    /// passes the collider's, and one that close over it rides already. How close is the game's to say, and may be
    /// one enemy's own.
    /// </summary>
    /// <param name="feetAbove">How far above its top the player's feet may be, in pixels, and still be on it.</param>
    /// <returns>True while the player stands on it.</returns>
    protected virtual bool IsRiddenByPlayer(int feetAbove) => Solid is { } solid && Riders.IsRidden(solid, Room.Player, feetAbove);

    /// <summary>
    /// Makes a move of its own and takes whoever stands on it along: it asks whether the player rides it
    /// (<see cref="IsRiddenByPlayer"/>), runs <paramref name="move"/>, and gives the rider the whole pixels it went
    /// (<see cref="ShiftPlayer"/>). The rider is the one who stood on it before it moved, unless
    /// <paramref name="riddenWhereItComes"/> asks for the one who stands on it where it then is.
    /// </summary>
    /// <param name="feetAbove">How far above its top the player's feet may be, in pixels, and still be on it.</param>
    /// <param name="move">What moves the enemy.</param>
    /// <param name="riddenWhereItComes">Whether one who is on it only once it has moved is taken along too.</param>
    protected virtual void MoveWithRider(int feetAbove, Action move, bool riddenWhereItComes = false)
    {
        ArgumentNullException.ThrowIfNull(move);
        bool ridden = !riddenWhereItComes && IsRiddenByPlayer(feetAbove);
        PixelPosition before = Position;
        move();
        if (riddenWhereItComes ? IsRiddenByPlayer(feetAbove) : ridden)
            ShiftPlayer(PixelOffset.FromWhole(Position.X.Whole - before.X.Whole, Position.Y.Whole - before.Y.Whole));
    }

    /// <summary>
    /// Gives the player <paramref name="offset"/> to move by: for an enemy that takes its rider with it, or pushes
    /// whoever it meets. In its own turn, before the player has moved, the offset becomes part of the player's own
    /// move of that update (<see cref="Player.MoveFromOutside"/>), so the enemies whose turns come after meet
    /// the player where they were; given at any other time it moves them at once, as far as terrain lets them go.
    /// </summary>
    /// <param name="offset">How far to move them, in pixels across and down.</param>
    protected virtual void ShiftPlayer(PixelOffset offset) => Riders.Carry(Room.Player, offset);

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

    /// <summary>
    /// Called in each of its turns once its timeline has moved on, or would have: what of the enemy goes by where its
    /// timeline has left it takes its place here, as a part that is an enemy of its own and follows this one, taking
    /// its turn after this one's.
    /// </summary>
    protected virtual void AfterTimeline()
    {
    }

    /// <summary>
    /// Moves its timeline on by one update, acts on the cues reached, going straight on into a timeline a cue starts,
    /// and shows the picture of the step the update fell in. Nothing while its timeline is held.
    /// </summary>
    protected virtual void StepAnimation()
    {
        // A timeline that broke another off and has played to its end gives way to the one it broke off.
        if (_interrupted is not null && _animation is { IsOver: true } && ReferenceEquals(_animation, _interrupting))
            ResumeInterrupted();
        if (_animation is null || HoldsTimeline)
            return;
        // A cue may start another timeline. The rest of the old step's cues are then dropped, and the new timeline's
        // first step begins in this same update, so that nothing is lost between the two.
        for (int switches = 0; ; switches++)
        {
            if (switches > MostTimelineSwitches)
                throw new InvalidOperationException($"The timelines of the enemy \"{Name}\" start one another without end; the last was \"{Playing}\".");
            TimelinePlayer playing = _animation;
            FrameTimeline stepped = playing.Timeline;
            _cueStep = playing.StepIndex;
            IReadOnlyList<string> cues = playing.Step();
            for (int index = 0; index < cues.Count && _animation == playing; index++)
            {
                string cue = cues[index];
                _cueBeingActedOn = stepped.Steps[_cueStep].Cues.Count - cues.Count + index;
                // Three cues mean the same for every enemy; the rest are the enemy's own.
                if (cue.StartsWith("sound:", StringComparison.Ordinal))
                    Sound(cue["sound:".Length..]);
                else if (cue == "always_active")
                    AlwaysActive = true;
                else if (cue == "not_always_active")
                    AlwaysActive = false;
                else
                {
                    // An enemy whose colliders have poses takes the one a "pose:" cue names; a timeline may go to
                    // another, or break off for one, where a condition the enemy answers holds; any other cue is its own.
                    if (PoseColliders is { } poses && cue.StartsWith(PoseCue, StringComparison.Ordinal))
                    {
                        string pose = cue[PoseCue.Length..];
                        poses.Take(pose);
                        OnPoseTaken(pose);
                    }
                    else if (cue.StartsWith(BranchCue, StringComparison.Ordinal))
                    {
                        (string condition, string timeline) = ConditionAndTimeline(cue, BranchCue);
                        if (ConditionHolds(condition))
                            Play(timeline, restart: true);
                    }
                    else if (cue.StartsWith(InterruptCue, StringComparison.Ordinal))
                    {
                        (string condition, string timeline) = ConditionAndTimeline(cue, InterruptCue);
                        if (ConditionHolds(condition))
                            Interrupt(timeline);
                    }
                    else
                        OnCue(cue);
                    if (Room.AnswersMoments)
                        Room.Happens(RoomMoments.CueReached, cue, Name);
                }
                _cueBeingActedOn = -1;
                if (IsDead)
                    return;
            }

            if (_animation == playing)
                break;
        }

        // The picture is that of the step this update fell in: it changes on the update the step's cues come.
        ShowStep(_animation.Shown);
    }

    /// <summary>How many times in one update its timelines may start one another before that is taken for a mistake in them.</summary>
    private const int MostTimelineSwitches = 64;

    /// <summary>The step whose cues are being acted on, and which of them; the latter is below nothing when none is.</summary>
    private int _cueStep;

    /// <summary>Which of the cues of <see cref="_cueStep"/> is being acted on, counted from 0; -1 when none is.</summary>
    private int _cueBeingActedOn = -1;

    /// <summary>
    /// Shows the enemy as it is: frozen, flashing from a hurt, or neither. A look its data gives colours for is its
    /// own pictures in those colours; one it gives none for is a tint of its picture.
    /// </summary>
    protected virtual void ShowLook()
    {
        if (Visual is null)
            return;
        // The hurt flash is asked first, on its own turns, over the enemy's own look: a frozen enemy shows its frozen
        // look only while the flash does not.
        bool flashes = ShowsHurtFlash, frozen = !flashes && ShowsFrozenLook;
        Visual.Tint(flashes && _hurtColours is null ? HurtTint : frozen && _frozenColours is null ? FrozenTint : Colors.White);
        ShowColours(_frozenColours, frozen, FrozenColours, _frozenShownOn);
        ShowColours(_hurtColours, flashes, HurtFlashColours, _flashShownOn);
    }

    /// <summary>
    /// Shows a look's colours on each of the enemy's visuals while the look shows, and takes them back when it does
    /// not: one drawn in parts takes the look whole. A change is worked out for a visual by the pictures it shows, so
    /// one that shows none yet is left until it does, and one that has the look is shown it again each update, since
    /// it may have taken up another set of its pictures.
    /// </summary>
    /// <param name="colours">The look's colours, as the enemy's data gives them; null for a look shown as a tint.</param>
    /// <param name="shows">Whether the look shows on this update.</param>
    /// <param name="name">The name the look's colours are shown under.</param>
    /// <param name="shownOn">The visuals the look's colours are showing on now.</param>
    protected virtual void ShowColours(Ui.ColourChange? colours, bool shows, string name, HashSet<ActorVisual> shownOn)
    {
        if (colours is null || (!shows && shownOn.Count == 0))
            return;
        foreach (ActorVisual visual in Visuals)
        {
            if (visual.Picture.Length == 0 || (!shows && !shownOn.Contains(visual)))
                continue;
            (shows ? colours : Ui.ColourChange.None).ShowOn(visual, name);
            if (shows)
                shownOn.Add(visual);
            else
                shownOn.Remove(visual);
        }
    }

    /// <summary>The name its hurt flash's colours are shown under.</summary>
    private const string HurtFlashColours = "HurtFlash";

    /// <summary>The name its frozen look's colours are shown under.</summary>
    private const string FrozenColours = "Frozen";

    /// <summary>
    /// The colours its pictures are shown in while it shows frozen, as its data gives them ("frozen_colours"); null
    /// for one whose data gives none, which is tinted instead.
    /// </summary>
    private Ui.ColourChange? _frozenColours;

    /// <summary>The visuals of its own its frozen look's colours are showing on now.</summary>
    private readonly HashSet<ActorVisual> _frozenShownOn = [];

    /// <summary>
    /// The colours its pictures are shown in while its hurt flash shows, as its data gives them ("hurt_colours");
    /// null for one whose data gives none, which is shown brighter instead.
    /// </summary>
    private Ui.ColourChange? _hurtColours;

    /// <summary>The visuals of its own its hurt flash's colours are showing on now.</summary>
    private readonly HashSet<ActorVisual> _flashShownOn = [];

    /// <summary>
    /// Whether the picture of this update shows the enemy's hurt flash: while the flash still runs once the turn
    /// has counted it down, on so many updates in turn as the game's definition gives the flash, by the enemies'
    /// passes counted with this one, which every enemy shares, so all that flash at once flash together. An enemy
    /// that shows its hurt its own way, and not by the flash every enemy shares, says so here.
    /// </summary>
    protected virtual bool ShowsHurtFlash
    {
        get
        {
            if (!_flash.IsRunning)
                return false;
            int each = Room.Session.Definition.EnemyFlashUpdatesEachWay;
            // The enemies are drawn once their pass is over, so the pass counted is this one too.
            return each == 0 || (Room.Session.EnemyPasses + 1) / each % 2 == 1;
        }
    }

    /// <summary>
    /// Whether the picture of this update shows the frozen look: steadily while as many updates of the freeze are
    /// left as the game's definition says, and then on so many updates in turn, by the updates left.
    /// </summary>
    public virtual bool ShowsFrozenLook
    {
        get
        {
            if (!IsFrozen)
                return false;
            int each = Room.Session.Definition.FrozenLookBlinkUpdatesEachWay;
            return each == 0 || _statusLeft.Remaining >= Room.Session.Definition.FrozenLookSteadyUpdates
                || _statusLeft.Remaining % (2 * each) >= each;
        }
    }

    /// <summary>The tint of a frozen enemy whose data gives the look no colours.</summary>
    private static readonly Color FrozenTint = new(0.6f, 0.8f, 1.5f);

    /// <summary>The tint of an enemy flashing from a hit whose data gives the flash no colours.</summary>
    private static readonly Color HurtTint = new(2f, 2f, 2f);

    /// <summary>
    /// Takes away the solid the engine made for the enemy's freeze, if it has one. Its freeze goes on: an enemy that no
    /// longer meets the player while it stands frozen, as one that has hidden, gives up the solid it stood as.
    /// </summary>
    protected virtual void DropFrozenSolid()
    {
        if (_frozenSolid is null)
            return;
        Room.Collision.Unregister(_frozenSolid);
        RemoveChild(_frozenSolid);
        _frozenSolid.QueueFree();
        _frozenSolid = null;
    }

    /// <summary>
    /// Called in its behaviour's place on each turn that begins with it frozen and no hurt holding it, as
    /// <see cref="WhileHurt"/> is on a turn a hurt holds it: what of the enemy goes on while its body stands frozen.
    /// The turn that finds the freeze's time run out is one of them: the freeze has ended by the time this is called
    /// on it (<see cref="IsFrozen"/> is false), and its behaviour comes back on the turn after. Nothing, unless the
    /// enemy says otherwise.
    /// </summary>
    protected virtual void WhileFrozen()
    {
    }

    /// <summary>Ends its being frozen at once, as the freeze's time running out does. Nothing for an enemy that is not frozen.</summary>
    protected virtual void EndFreeze()
    {
        if (IsFrozen)
            EndStatus();
    }

    /// <summary>
    /// Whether its death counts it among the room's killed (<see cref="World.Room.EnemiesKilled"/>), which what opens
    /// on so many kills reads. Every enemy's does, but a kind whose death the game leaves out of that count.
    /// </summary>
    protected virtual bool CountsAmongKilled => true;

    /// <summary>
    /// Counts the enemy among the room's killed (<see cref="World.Room.EnemiesKilled"/>) as its death does, for one
    /// that is taken away without dying.
    /// </summary>
    protected virtual void CountAsKilled() => Room.CountKilled();

    /// <summary>
    /// Whether a freeze holds the enemy's body: it is frozen with time of its freeze left. While it does the enemy
    /// blocks and is carried on, and touches no one; once the time has run out it stands still until the freeze ends
    /// on its next turn, but is no block and touches again.
    /// </summary>
    protected virtual bool FreezeHolds => IsFrozen && _statusLeft.IsRunning;

    /// <summary>Lets go of the solid a freeze gave the enemy's body: its own solid goes back to how it is when not frozen.</summary>
    protected virtual void LetGoOfFrozenBody()
    {
        if (Solid is not null)
            Solid.Enabled = _solidWhenNotFrozen;
        DropFrozenSolid();
    }

    /// <summary>Ends the enemy's status.</summary>
    protected virtual void EndStatus()
    {
        bool wasFrozen = IsFrozen;
        if (wasFrozen)
            LetGoOfFrozenBody();
        else
            DropFrozenSolid();
        string ended = Status;
        Status = "";
        TellFreeze(wasFrozen);
        OnStatusEnded(ended);
    }

    /// <summary>Whether the enemy's solid collider is on when it is not frozen.</summary>
    private bool _solidWhenNotFrozen;

    /// <summary>
    /// Lets the enemy touch the player if a part of it overlaps the player's body. A player whose body is itself an
    /// attack is kept safe from no enemy by an earlier hurt: as an enemy that shows a picture takes its turn to
    /// touch, whatever safety a hurt left the player ends, whether or not the two then meet. A player still safe
    /// from a hurt is not touched at all: the touch is not looked for, and nothing the enemy does on touching
    /// them happens.
    /// </summary>
    protected virtual void TouchPlayer()
    {
        if (_animation is { Shown.Picture.Length: > 0 } && !Room.Player.Decides(PlayerDecisions.SafetyOutlastsAttack) && Room.Player.BodyPowers.Any(power => power.IsActive))
            Room.Player.BeInvincibleFor(0);
        if (Room.Player.IsInvincible)
            return;
        if (PartTouchingPlayer() is { } part)
            Touch(part);
    }

    /// <summary>
    /// The collider that is the enemy's own size: the one it moves through the room by, whatever shape its pose gives
    /// what can be hit of it; failing one, as for an enemy that never meets terrain, the solid it stands in the way
    /// by; failing that, its first hurtbox; failing any, its first hitbox. Null where it has none of the four.
    /// </summary>
    protected virtual Collider? OwnSize
    {
        get
        {
            var parts = EntityNode.CollidersOf(this).ToList();
            return parts.FirstOrDefault(collider => collider.Role == ColliderRole.Body)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Solid)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hurtbox)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hitbox);
        }
    }

    /// <summary>Half the width of the enemy's own size (<see cref="OwnSize"/>); nothing where it has none.</summary>
    public virtual int BodyHalfWidth => OwnSize is { } own ? own.RoomRect.Width / 2 : 0;

    /// <summary>
    /// The enemy's own size where it stands, in room pixels (<see cref="OwnSize"/>); null where it has none. What
    /// measures itself against the enemy and not against what its pose gives of it to be hit, as a game's grappling
    /// line may, asks this.
    /// </summary>
    public virtual PixelRect? OwnRect => OwnSize?.RoomRect;

    /// <summary>Whether no hit can land on it for the moment, as for the updates a hit whose reaction says so leaves it so.</summary>
    public virtual bool IsSafeFromHits => _unhittable.IsRunning;

    /// <summary>The part of the enemy that overlaps the player's body, if one does: a hitbox, or failing any hitboxes a hurtbox.</summary>
    /// <returns>The part; none while they do not touch.</returns>
    protected virtual Collider? PartTouchingPlayer()
    {
        // Its hitboxes touch, if it has any enabled; failing them, its hurtboxes do.
        PixelRect player = Room.Player.BodyRect;
        (Collider? hit, bool hasHitbox) = Touching(ColliderRole.Hitbox, player);
        return hasHitbox ? hit : Touching(ColliderRole.Hurtbox, player).Part;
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

    /// <summary>Whether the player is standing on the enemy's solid or pressed against it.</summary>
    /// <returns>True while they stand on it or press against it.</returns>
    protected virtual bool PlayerRestsAgainstIt()
    {
        if (Solid is not { Enabled: true } solid)
            return false;
        PixelRect body = Room.Player.BodyRect;
        var reach = new PixelRect(body.Left - 1, body.Top - 1, body.Width + 2, body.Height + 2);
        return reach.Overlaps(solid.RoomRect);
    }

    /// <summary>
    /// Whether the enemy's touch is a hit on the player though it does no damage: it takes no energy, and leaves them
    /// safe for a while and knocked back as any hit does. An enemy with no contact damage otherwise does nothing by
    /// touching.
    /// </summary>
    protected virtual bool TouchesWithoutDamage => false;

    /// <summary>
    /// Called each update that a part of the enemy touches the player. The engine's enemy hurts the player with its
    /// contact damage; an enemy that does something else to whoever it touches says so here.
    /// </summary>
    /// <param name="part">The collider of the enemy's that touches the player, by its name.</param>
    [ModName("on_touching_player")]
    protected virtual void Touch(Collider part)
    {
        if (Values.ContactDamage > 0 || TouchesWithoutDamage)
            StrikePlayer(Values.ContactDamage);
    }

    /// <summary>
    /// Strikes the player with the enemy's body for <paramref name="damage"/>, as its touch does: they are knocked away
    /// from it, unless they are safe from hits or their own body is an attack, which strikes the enemy. Returns whether
    /// it hurt them.
    /// </summary>
    /// <param name="damage">The energy it takes before the player's suits lessen it, a whole number from 0 up.</param>
    /// <returns>Whether it hurt the player: false where they were safe from hits, or struck the enemy instead.</returns>
    protected virtual bool StrikePlayer(int damage)
    {
        // The player is knocked away from the enemy by where the two stand in whole pixels, to the right when level.
        var direction = new PixelOffset(Pixels.FromWhole(Room.Player.Position.X.Whole >= Position.X.Whole ? 1 : -1), Pixels.Zero);
        Collider hurtbox = Room.Player.Hurtbox;
        HitResult result = Room.Player.TakeHit(
            new Hit(damage, HitSide.Enemies, HitKind.Contact) { Direction = direction, Source = this }, hurtbox);
        if (result is not (HitResult.Hurt or HitResult.Destroyed))
            return false;
        OnTouchedPlayer();
        return true;
    }

    /// <summary>Called when the enemy's touch has hurt the player.</summary>
    protected virtual void OnTouchedPlayer()
    {
    }

    /// <summary>The enemy's body collider, which moving needs.</summary>
    /// <returns>The collider; an enemy with none is an error.</returns>
    protected virtual Collider RequireBody() =>
        Body ?? throw new InvalidOperationException($"The enemy \"{Name}\" has no body collider to move with.");
}
