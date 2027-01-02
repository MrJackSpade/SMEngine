using Engine.Content;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// Something launched to deliver a hit, living on its own once launched. It moves, hits what it meets, and removes
/// itself. It never decides what its target does about the hit, and never knows what its target is. How it behaves is
/// its <see cref="ProjectileSettings"/>; a projectile with behaviour no setting gives is a class on this one.
/// </summary>
[ModKind("shot")]
[ModOverridable]
public partial class Projectile : Node2D, IRoomEntity, IHittable, IMeetsShots, ITouchesPlayer, IHoldsPlace, Ui.IRecoloured, Core.ISoundSource, Engine.Looks.IDrawnByLook, IHasModCode, World.IGivesLight
{
    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null ? null : (_room.Content, CodeFile);

    /// <summary>The file of a mod's code whose functions take the place of its own, which its kind of shot names; empty for none.</summary>
    internal virtual string CodeFile { get; set; } = "";

    /// <inheritdoc/>
    public override void _ExitTree() => (this as IModded)?.LetGoOfCode();

    /// <summary>The room it is in; null until it has entered one.</summary>
    private Room? _room;

    /// <summary>The hit it delivers, given as it is launched.</summary>
    private Hit? _hit;

    /// <summary>How it behaves, given as it is launched.</summary>
    private ProjectileSettings _settings = new();

    /// <summary>Whatever launched it, which it never hits; null where nothing did.</summary>
    private ICollisionOwner? _launcher;

    /// <summary>What the other side's shots meet of it; null for one they pass by.</summary>
    private Collider? _hurtbox;

    /// <summary>What of it the room's mover moves, shaped as its area is; null until it is first moved so.</summary>
    private Collider? _body;

    /// <summary>How it moves when it stops short of terrain, passing what stands of its launcher's; null until it first moves so.</summary>
    private MoveOptions? _shortOfTerrain;

    /// <summary>
    /// How it moves when it leads with its side and rests against what stops it: tried where the move ends, a move of
    /// no distance too, and left at the start of its pixel. A slope that holds things up by their middle stops it only
    /// under its middle, and only a move up or down, as the cartridge's enemy shots meet sloped ground ($86:874E).
    /// </summary>
    private static readonly MoveOptions AgainstTerrain = new()
    {
        Tries = WayTried.WhereItEnds, Slopes = SlopeTreatment.WallUnderMiddle, StoppedBySolids = false, StoppedByWaysOut = true,
        TriedWhenStill = true, RestsAtPixelStart = true,
    };

    /// <summary>What draws it; null until it is in a room, and for one that shows nothing.</summary>
    private ActorVisual? _visual;

    /// <summary>What steps the timeline it plays; null while it plays none.</summary>
    private TimelinePlayer? _timeline;

    /// <summary>The updates left before it ends of itself, for one whose settings say how long it lasts.</summary>
    private Countdown _left;

    /// <summary>
    /// The way it goes, as its data files are named for it ("{direction}"): the way it was launched, until its own class,
    /// moving it itself, gives it another.
    /// </summary>
    protected virtual string Direction { get; set; } = "right";

    /// <summary>How wide it is now, in pixels.</summary>
    private int _width = 8;

    /// <summary>How tall it is now, in pixels.</summary>
    private int _height = 8;

    /// <summary>Whether it has already shaken the room for a target its hit landed on, which it does once.</summary>
    private bool _shookForTarget;

    /// <summary>The way it was launched along each axis: 1, -1, or 0 for an axis it was not launched along.</summary>
    private int _launchedAcross, _launchedDown;
    /// <summary>Where it was launched from.</summary>
    private PixelPosition _launchedAt;
    /// <summary>The speed it was launched at.</summary>
    private PixelVelocity _launchedWith;

    /// <summary>How many updates it has travelled on its settings' course.</summary>
    private int _flown;

    /// <summary>What its hit is not tried against again: itself, and each target it has hit and gone on through.</summary>
    private readonly HashSet<IHittable> _alreadyHurt = [];

    /// <summary>
    /// Gives a projectile made from a scene, or by a class of its own, what <see cref="Projectiles.Of"/> gives a plain one. Called
    /// once, before it is spawned into its room.
    /// </summary>
    /// <param name="hit">The hit it delivers.</param>
    /// <param name="at">Its centre as it is launched.</param>
    /// <param name="velocity">Its launch speed, which its direction is told by.</param>
    /// <param name="settings">How it behaves.</param>
    /// <param name="launcher">Whatever launched it, which it never hits; null for nothing.</param>
    /// <param name="fired">
    /// The way it was fired, across and down, each -1, 0 or 1, which a motion that gains speed gains along (<see cref="Faster"/>);
    /// null for the way its launch speed goes. A shot that took on some of its launcher's movement may set off another way
    /// than it was fired, and still gains speed the way it was fired, as the cartridge's missile does by the direction it was
    /// fired in ($90:B329).
    /// </param>
    public virtual void Launch(Hit hit, PixelPosition at, PixelVelocity velocity, ProjectileSettings settings, ICollisionOwner? launcher, (int Across, int Down)? fired = null)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(settings);
        _hit = hit;
        Position = at;
        Velocity = velocity;
        _settings = settings;
        _launcher = launcher;
        SetWay(velocity);
        _fired = fired ?? (_launchedAcross, _launchedDown);
        (_width, _height) = (settings.Width, settings.Height);
        (_launchedAt, _launchedWith, _flown) = (at, velocity, 0);
        _heading = null;
        Lean = 0;
        ShowHeading();
    }

    /// <summary>
    /// The heading it was sent along (<see cref="Head"/>) and its speed along that, which an accelerating motion gains on;
    /// null for one launched by its speeds across and down.
    /// </summary>
    private (Heading Along, Pixels Speed)? _heading;

    /// <summary>
    /// Sends a projectile just launched (<see cref="Launch"/>) along any heading, not one of the eight ways alone. Its data
    /// files are named for the nearest of the eight, its picture is turned the rest of the way, and it meets the terrain as
    /// one launched that nearest way does. A motion that gains speed gains it along the heading, so its line stays straight.
    /// </summary>
    /// <param name="heading">The way it goes.</param>
    /// <param name="speed">How far it goes along that in an update.</param>
    public virtual void Head(Heading heading, Pixels speed)
    {
        _heading = (heading, speed);
        Velocity = heading.Velocity(speed);
        _launchedWith = Velocity;
        _hit = Hit with { Direction = Velocity.OverOneUpdate };
        SetWay(Heading.Of(heading.NearestOfEight).Velocity(Pixels.FromWhole(1)));
        ShowHeading();
    }

    /// <summary>Has it be named for, and meet the terrain as, one launched at <paramref name="velocity"/>.</summary>
    /// <param name="velocity">A speed across and down, of which only the signs count.</param>
    protected virtual void SetWay(PixelVelocity velocity)
    {
        Direction = DirectionName(velocity);
        (_launchedAcross, _launchedDown) = (velocity.X.IsZero ? 0 : velocity.X.IsNegative ? -1 : 1, velocity.Y.IsZero ? 0 : velocity.Y.IsNegative ? -1 : 1);
    }

    /// <summary>What <see cref="Lean"/> says.</summary>
    private int _lean;

    /// <summary>The way it was fired, across and down, which a motion that gains speed gains along (<see cref="Launch"/>).</summary>
    private (int Across, int Down) _fired;

    /// <summary>
    /// Sends the projectile off anew at <paramref name="velocity"/> from where it is: its hit travels that way, and
    /// it is of the size, in the picture or timeline and at the start of the weave that its settings give one
    /// launched that way. Whose it is, what it delivers and how it otherwise behaves stay.
    /// </summary>
    /// <param name="velocity">Its new speed across and down, in pixels an update.</param>
    internal virtual void LaunchAnew(PixelVelocity velocity)
    {
        Launch(Hit with { Direction = velocity.OverOneUpdate, Damage = WeaponsOwnDamage ?? Hit.Damage }, Position, velocity, _settings, _launcher);
        if (_hurtbox is not null)
            _hurtbox.Rect = new PixelRect(-_width / 2, -_height / 2, _width, _height);
        if (_settings.Timeline.Length > 0)
            PlayTimeline(_settings.Timeline);
        else if (_settings.Picture.Length > 0)
            _visual?.Show(Named(_settings.Picture));
    }

    /// <summary>
    /// The damage its weapon gives a shot of its kind, for one launched with another (<c>Weapons.LaunchFrom</c>); null
    /// for one that has its weapon's own. Launched anew, by what turned it another way, it does this damage: a turned
    /// shot's damage is read from its weapon again (#5472).
    /// </summary>
    internal virtual int? WeaponsOwnDamage { get; set; }

    /// <summary>Where it is, exactly.</summary>
    public new virtual PixelPosition Position { get; set; }

    /// <summary>Its speed.</summary>
    public virtual PixelVelocity Velocity { get; protected set; }

    /// <summary>Sends the projectile on at a speed, as what launched it does once it is in the room.</summary>
    /// <param name="speed">The speed it goes on at.</param>
    public virtual void BeSentAt(PixelVelocity speed) => Velocity = speed;

    /// <summary>The hit it delivers.</summary>
    public virtual Hit Hit => _hit ?? throw new InvalidOperationException("The projectile has no hit.");

    /// <summary>How it behaves.</summary>
    public virtual ProjectileSettings Settings => _settings;

    /// <summary>Whose it is.</summary>
    public virtual HitSide Side => Hit.Side;

    /// <summary>Whatever launched it.</summary>
    public virtual ICollisionOwner? Launcher => _launcher;

    /// <summary>
    /// Its id (#5936): 32 bits, the same in every game played with the same mods, so that one game can name it to another. The low
    /// 16 bits are the thing placed in the world it is, or was made from in play; the high 16 which thing made from that it is, 0
    /// for the placed thing itself. -1 while it is in no room, or one of no world.
    /// </summary>
    public virtual long Id => _room?.IdOf(this) ?? WorldIds.None;

    /// <summary>Whether it takes none of the room's count of places, as what launched it says (<see cref="ILaunchesShots.ShotsTakePlaces"/>).</summary>
    public virtual bool TakesNoPlace => _launcher is ILaunchesShots { ShotsTakePlaces: false };

    /// <summary>A shot that is not the player's holds one of the room's places for what the enemies launch and leave.</summary>
    bool IHoldsPlace.HoldsPlace => Side != HitSide.Player;

    /// <inheritdoc/>
    bool IHoldsPlace.IsUncounted => TakesNoPlace;

    /// <summary>A shot meets another once all the shots have moved.</summary>
    bool IMeetsShots.MetAsShotsMove => false;

    /// <summary>A shot that ends on another is counted on while what it leaves plays out.</summary>
    bool IMeetsShots.FreesShotsEndedOnIt => false;

    /// <summary>A shot's touch on a player whose body is an attack does nothing only when the attack hurt or destroyed it.</summary>
    bool ITouchesPlayer.TouchIsPlayersAttack => false;

    /// <summary>The room it is in.</summary>
    protected virtual Room Room => _room ?? throw new InvalidOperationException("The projectile is not in a room.");

    /// <summary>The pixels it covers, in the room.</summary>
    public virtual PixelRect Area => PixelRect.Around(Position.X.Whole, Position.Y.Whole, _width / 2, _height / 2);

    /// <summary>Whether it has ended.</summary>
    public virtual bool HasEnded { get; private set; }

    /// <summary>How many updates it has been in its room.</summary>
    public virtual int Age { get; private set; }

    /// <summary>
    /// Leaves it no more than <paramref name="updates"/> updates still to last, as a game's rule that ends it sooner
    /// than its settings say does.
    /// </summary>
    /// <param name="updates">The most updates it may still last; one with fewer left keeps those.</param>
    /// <exception cref="InvalidOperationException">It lasts for as long as it goes on, with no count of updates to shorten.</exception>
    public virtual void EndsWithin(int updates)
    {
        if (_settings.LastsUpdates <= 0)
            throw new InvalidOperationException("A projectile that lasts for as long as it goes on has no count of updates to shorten.");
        if (_left.Remaining > updates)
            _left = Countdown.Of(updates);
    }

    /// <summary>
    /// How many updates it has still to last, the one under way among them, however a game's rule has shortened it
    /// (<see cref="EndsWithin"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">It lasts for as long as it goes on, with no count of updates.</exception>
    public virtual int UpdatesLeft => _settings.LastsUpdates > 0
        ? _left.Remaining
        : throw new InvalidOperationException("A projectile that lasts for as long as it goes on has no count of updates left.");

    /// <summary>Takes its place in a room as it is launched into it: it shows its first picture and meets the terrain it was launched against.</summary>
    /// <param name="room">The room it enters, which it is a child of already.</param>
    public virtual void EnterRoom(Room room)
    {
        _room = room;
        ZIndex = _settings.Standing is { } standing ? RoomDepth.Of(standing) : RoomDepth.Launched;
        _left = Countdown.Of(_settings.LastsUpdates);
        if (_settings.MetByShot != ProjectileMetBy.Ignored)
        {
            _hurtbox = new Collider
            {
                Name = "Hurtbox",
                Role = ColliderRole.Hurtbox,
                Rect = new PixelRect(-_width / 2, -_height / 2, _width, _height),
            };
            AddChild(_hurtbox);
            room.Collision.Register(_hurtbox);
        }

        string picture = Named(_settings.Picture);
        if (_settings.Timeline.Length > 0)
        {
            _timeline = new TimelinePlayer(FrameTimeline.Read(room.Content, Named(_settings.Timeline)));
            picture = _timeline.Current.Picture;
        }

        if (picture.Length > 0 || _timeline is not null)
        {
            // A lone picture is centred on the projectile unless its settings say where it lies. A timeline's pictures
            // lie where the timeline puts them, and its settings' offset, if they give one, is added to that.
            (int x, int y) = _settings.PictureOffset ?? (_timeline is null ? (-_settings.Width / 2, -_settings.Height / 2) : (0, 0));
            _visual = new ActorVisual { Name = "Visual", Picture = picture, PictureOffset = new Vector2I(x, y), Lean = _lean };
            AddChild(_visual);
            _visual.Bind(room.Content);
            ShowHeading();
            if (_timeline is not null)
                _visual.Show(_timeline.Current);

            // What an enemy launches glows, and lights the room about it, by its pictures' emission maps where they
            // have them (#3999): a fireball, thrown magma; or shines lighting nothing, by their maps
            // to shine by: a thrown blade of light. Nothing else of it glows.
            if (_launcher is ILaunchesShots { ShotsGlow: true })
            {
                AddChild(new SurfaceEmission { Name = "Glow", GlowsByMap = true, ShinesPast = true });
                AddChild(new SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });
                // And it glows faintly all over, but for those, as its enemy does: the slime a boss spits (#4395).
                SurfaceEmission.AddFaintTo(_visual, room.Definition.LaunchedGlow);
            }
            else
            {
                // What the player fires shines where its pictures have maps to shine by, lighting nothing: a rocket's
                // coloured head (#4425).
                AddChild(new SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });
            }
        }

        _trail = _settings.Trail;
        RestartTrail();
        BeforeLaunched(room);
        OnLaunched(room);

        // One of a kind with a data file of its own is drawn by a look of that file's name where one gives it (#5311).
        if (!HasEnded && LookFile.Length > 0)
            room.JoinDrawn(this, LookFile);
    }

    /// <summary>Whether its picture is shown, not made clear for a look drawn in its place.</summary>
    private bool _showsOwn = true;

    /// <summary>What a look sees of it, once asked.</summary>
    private Engine.Looks.SeenShot? _seen;

    /// <summary>
    /// The middle of the picture it shows now, in the room, mirrored and turned as the picture is; its own place where it shows none:
    /// for a look drawn in its place.
    /// </summary>
    internal virtual (double X, double Y) ShownMiddle => _visual is { } visual
        ? (Position.X.ToNumber() + visual.TurnedMiddle.X, Position.Y.ToNumber() + visual.TurnedMiddle.Y)
        : (Position.X.ToNumber(), Position.Y.ToNumber());

    /// <summary>The data file of what it leaves behind it, and how many of its updates are left to the next; none for one that leaves nothing.</summary>
    private string _trail = "";

    /// <summary>How many of its updates are left to the next thing it leaves behind it; 0 for one that leaves nothing.</summary>
    private int _trailLeft;

    /// <summary>
    /// A picture's or timeline's name with its placeholders filled in: "{direction}" with the way the projectile was
    /// launched, and "{side}" with "left" or "right", the way across it is going now.
    /// </summary>
    /// <param name="name">The file's path as its settings write it; one with no placeholder comes back as it is.</param>
    /// <returns>The name, with nothing left to fill in.</returns>
    protected virtual string Named(string name) => name
        .Replace("{direction}", Direction, StringComparison.Ordinal)
        .Replace("{side}", Velocity.X.IsNegative ? "left" : "right", StringComparison.Ordinal);

    /// <summary>
    /// Called as it is launched, just before <see cref="OnLaunched"/>: where a base several kinds share does what all of
    /// them need done before any is told it is launched, as reading their values (<see cref="ValuedProjectile{TValues}"/>).
    /// </summary>
    /// <param name="room">The room it is launched into.</param>
    protected virtual void BeforeLaunched(Room room)
    {
    }

    /// <summary>Called once as the projectile enters its room.</summary>
    /// <param name="room">The room it enters.</param>
    protected virtual void OnLaunched(Room room)
    {
    }

    /// <summary>
    /// Plays one update: the projectile changes speed as its motion says, moves, and meets what is in its way. A size
    /// a step of its timeline gave it on this update is its own once it has moved.
    /// </summary>
    [ModName("take_turn")]
    internal virtual void Step()
    {
        _sizeToCome = null;
        PlayUpdate();
        if (_sizeToCome is { } size && !HasEnded)
            TakeSize(size.Width, size.Height);
        _sizeToCome = null;
        HidePastEdges();
    }

    /// <summary>Whether what it shows is hidden, as it has gone out over an edge of the room.</summary>
    private bool _pastEdges;

    /// <summary>
    /// The size a step of its timeline gave it on this update, which it has yet to take: the update's move is made,
    /// and the terrain met, by the size it had as the update began.
    /// </summary>
    private (int Width, int Height)? _sizeToCome;

    /// <summary>Plays the update itself: its timeline's step, its move and what it meets.</summary>
    protected virtual void PlayUpdate()
    {
        Room room = Room;
        if (HasEnded)
            return;

        Stage.Of(this).Step();
    }

    /// <summary>
    /// Plays the update of one still in play: it ages, leaves its trail, moves and plays its timeline's step.
    /// </summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void PlayOn(Room room)
    {
        Age++;
        LeaveTrail(room);

        // The order of its two parts goes by whose it is, as the enemies' projectiles and the player's are run apart.
        // One of the enemies' moves and then plays its timeline's step: the cues of a step come once it has moved, and
        // a timeline its move turns it to begins on this same update. One of the player's plays its step and then
        // moves; a timeline its move turns it to begins on this same update all the same.
        if (Side == HitSide.Enemies)
        {
            MoveForUpdate(room);
            if (!HasEnded)
                StepTimeline(room);
        }
        else if (StepTimeline(room))
        {
            TimelinePlayer? stepped = _timeline;
            MoveForUpdate(room);
            if (!HasEnded && _timeline is not null && !ReferenceEquals(_timeline, stepped))
                StepTimeline(room);
        }
    }

    /// <summary>
    /// Plays one update of its timeline: the step's cues, and the step's picture. A cue that turns it to another
    /// timeline leaves the rest of its step's cues behind, and the first update of the timeline it turns to is this
    /// one: it goes on from where it was sent at once. Returns false when a cue ended it.
    /// </summary>
    /// <param name="room">The room it is in, handed on with each cue.</param>
    /// <returns>True while it is still in play after its cues.</returns>
    protected virtual bool StepTimeline(Room room)
    {
        TimelinePlayer? played = null;
        while (_timeline is { } playing && !ReferenceEquals(playing, played))
        {
            played = playing;
            foreach (string cue in playing.Step())
            {
                if (!Resize(cue))
                    OnCue(room, cue);
                if (HasEnded)
                    return false;
                if (!ReferenceEquals(_timeline, playing))
                    break;
            }
        }

        // The picture is that of the step this update fell in: it changes on the update the step's cues come.
        if (_timeline is { } shown)
            _visual?.Show(shown.Shown);
        return true;
    }

    /// <summary>
    /// Takes the size a cue gives: "size:&lt;width&gt;:&lt;height&gt;" makes the projectile that many pixels wide and tall, as
    /// a shot that swells or spreads as its timeline plays is. On its first update the size is its own at once, as
    /// the size it is launched with; on any later one it is its own once that update's move is made
    /// (<see cref="_sizeToCome"/>), since a shot of the player's plays its step before it moves, and the size its step
    /// gives is for the next move. Returns whether the cue was one.
    /// </summary>
    /// <param name="cue">Any cue of its timeline's; one that begins "size:" and gives no usable size is an error.</param>
    /// <returns>True for a cue that gives a size.</returns>
    protected virtual bool Resize(string cue)
    {
        const string size = "size:";
        if (!cue.StartsWith(size, StringComparison.Ordinal))
            return false;
        string[] parts = cue[size.Length..].Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int width) || !int.TryParse(parts[1], out int height) || width <= 0 || height <= 0)
            throw new InvalidOperationException($"A projectile's timeline gives the size cue \"{cue}\", which is not two whole numbers above nothing.");
        if (Age == 1)
            TakeSize(width, height);
        else
            _sizeToCome = (width, height);
        return true;
    }

    /// <summary>Makes the projectile so many pixels wide and tall from now on.</summary>
    /// <param name="width">Its width, in pixels, half of it to either side of its middle.</param>
    /// <param name="height">Its height, in pixels, half of it above its middle and half below.</param>
    protected virtual void TakeSize(int width, int height)
    {
        (_width, _height) = (width, height);
        if (_hurtbox is not null)
            _hurtbox.Rect = new PixelRect(-width / 2, -height / 2, width, height);
    }

    /// <summary>Has the projectile's hit carry <paramref name="kind"/> too, beside the kinds it carries.</summary>
    /// <param name="kind">The kind of damage added, which what it meets from now on reacts to as well.</param>
    public virtual void AlsoCarry(HitKind kind) => _hit = Hit with { Kinds = Hit.Kinds.Add(kind) };

    /// <summary>
    /// Makes the projectile a shot of another type from now on, where it is and going as it goes: its hit's damage
    /// and kinds, its size and its timeline or picture become that type's. Its side, whoever launched it and how it
    /// otherwise behaves stay. A size its old timeline gave it on this update, still to be taken, is not taken: the new
    /// type's is its size from now.
    /// </summary>
    /// <param name="type">The type whose damage, kinds, size, pictures and trail it takes.</param>
    protected virtual void BecomeShotOf(ShotType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        _hit = new Hit(type.Damage, Hit.Side, [.. type.Kinds]) { Source = Hit.Source, Direction = Hit.Direction };
        _sizeToCome = null;
        (_width, _height) = (type.Settings.Width, type.Settings.Height);
        if (_hurtbox is not null)
            _hurtbox.Rect = new PixelRect(-_width / 2, -_height / 2, _width, _height);
        if (type.Settings.Timeline.Length > 0)
            PlayTimeline(type.Settings.Timeline);
        else if (type.Settings.Picture.Length > 0)
            _visual?.Show(Named(type.Settings.Picture));
        _trail = type.Settings.Trail;
        RestartTrail();
    }

    /// <summary>
    /// Called for each cue the projectile's timeline reaches, but a cue of its size, which the projectile takes itself.
    /// A projectile of its own class acts on its cues here.
    /// </summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="cue">The cue, as the timeline's step writes it.</param>
    protected virtual void OnCue(Room room, string cue)
    {
        if (!TakesAnyCue)
            throw Cue.Unknown(cue, $"The shot \"{Name}\"");
    }

    /// <summary>
    /// Whether a cue it does not act on is no error: so for a kind whose cues are for code the engine cannot read, as
    /// a mod's shot's are. For every other kind a cue nothing acts on is a mistake in its data, and stops the game.
    /// </summary>
    protected virtual bool TakesAnyCue => this is IModded;

    /// <summary>How a shot an enemy's answer has spent goes on its next update.</summary>
    protected internal enum Spent
    {
        /// <summary>It ends, leaving what it leaves.</summary>
        Ends,

        /// <summary>It goes with nothing of its own left behind: its target showed a dud, or was only struck.</summary>
        LeavingNothing,
    }

    /// <summary>What has become of it: on its way, shot down, or spent; none until it is first asked, while it is on its way.</summary>
    private Components.StateMachine<Projectile>? _fate;

    /// <summary>What has become of a projectile, each stage saying how its update is played.</summary>
    private abstract class Stage : Components.State<Projectile>
    {
        /// <summary>The stages of a projectile, which begins on its way.</summary>
        /// <param name="owner">The projectile.</param>
        public static Components.StateMachine<Projectile> Of(Projectile owner) =>
            owner._fate ??= new Components.StateMachine<Projectile>(owner, new OnItsWay());
    }

    /// <summary>On its way: it moves and meets what it meets.</summary>
    private sealed class OnItsWay : Stage
    {
        /// <inheritdoc/>
        public override Components.State<Projectile> Step(Projectile owner)
        {
            Room room = owner.Room;
            // One whose timeline is its life goes on the update after the timeline's last: its last picture shows its
            // time through, and through it the projectile still moves and still harms what meets it.
            if (owner._timeline is { IsOver: true } && owner._settings.LastsUpdates == 0)
                owner.End(room);
            else
                owner.PlayOn(room);
            return Of(owner).Current;
        }
    }

    /// <summary>Shot down, and playing its end out where it is, or waiting to go on its next update.</summary>
    private sealed class ShotDown : Stage
    {
        /// <inheritdoc/>
        public override Components.State<Projectile> Step(Projectile owner)
        {
            Room room = owner.Room;
            if (owner._settings.ShotTimeline.Length == 0)
            {
                // One shot down with no end of its own to play goes now, on its own next update: until here it was still
                // shown, where it was shot, and still held its place among what the room's enemies launch and leave.
                // One that leaves something when shot down rolls for it as an enemy would.
                if (owner._settings.Drops is { } drops)
                    Pickups.Dropped(room, drops, owner.Position);
                owner.End(room);
            }
            else if (owner._timeline is { IsOver: true })
            {
                // One shot down that has played its end out goes on the update after the end's last: its last picture shows
                // its time through, still harming to the touch, and what it leaves it leaves then.
                owner.FinishShotDown(room);
            }
            else
            {
                owner.PlayOn(room);
            }

            return Of(owner).Current;
        }
    }

    /// <summary>
    /// Spent by an enemy's answer, or on a shot of theirs: it goes on its own next update. A shot of the player's is
    /// tried against each enemy in that enemy's turn, and the answer that would end it only spends it: it lies where
    /// it is, still delivering its hit to the enemies whose turns come after and tried against their shots (but for a
    /// class that says otherwise, <see cref="MeetsShotsWhenSpent"/>), until its own next update takes it away. So one
    /// shot harms every enemy it lies on in one pass. The enemy it was spent on meets it again when a part of it meets
    /// shots later in its turn (<see cref="Enemy.TryPlayerShotsNow"/>): that later test does not ask whether the shot
    /// is spent, and the enemy's own answer says which parts answer at which moment.
    /// </summary>
    /// <param name="how">How it then goes.</param>
    /// <param name="shotDown">Whether it had been shot down before it was spent.</param>
    private sealed class BeingSpent(Spent how, bool shotDown) : Stage
    {
        /// <summary>How it goes on its next update.</summary>
        public Spent How => how;

        /// <summary>Whether it was shot down, before it was spent or since.</summary>
        public bool WasShotDown { get; set; } = shotDown;

        /// <summary>Whether what spent it was one of the enemies' shots, met in the room's pass of the player's shots against them.</summary>
        public bool OnTheirShots { get; set; }

        /// <inheritdoc/>
        public override Components.State<Projectile> Step(Projectile owner)
        {
            // One an enemy's answer spent goes now, on its own update, having met the enemies whose turns came after.
            owner.SettleSpent(owner.Room);
            return Of(owner).Current;
        }
    }

    /// <summary>Whether it was shot down and is playing its end out where it is, or waits to go on its next update.</summary>
    protected virtual bool IsShotDown => _fate?.Current is ShotDown or BeingSpent { WasShotDown: true };

    /// <summary>Whether an enemy's answer, or a shot of theirs, has spent it, so that it goes on its next update.</summary>
    protected virtual bool IsSpent => _fate?.Current is BeingSpent;

    /// <summary>
    /// Whether an enemy's answer ended it. What it leaves then is not its own to be counted with it: whoever counts a
    /// projectile as out until what it left is gone too (<see cref="LeftOnEnding"/>) counts this one as gone at once.
    /// </summary>
    public virtual bool EndedOnEnemy { get; private set; }

    /// <summary>Takes a spent shot away as the answer that spent it has it go.</summary>
    /// <param name="room">The room it is taken out of, and in which it leaves its ending where the answer lets it.</param>
    protected virtual void SettleSpent(Room room)
    {
        Components.StateMachine<Projectile> stage = Stage.Of(this);
        if (stage.Current is BeingSpent spent)
        {
            // It is spent no longer, whatever becomes of it.
            stage.ChangeTo(spent.WasShotDown ? new ShotDown() : new OnItsWay());
            if (spent.How == Spent.LeavingNothing)
            {
                OnEnded(room);
                Leave(room);
                return;
            }
        }

        // Only an enemy's answer, in that enemy's turn, spends a shot.
        EndedOnEnemy = true;
        End(room);
    }

    /// <summary>Ends the projectile on the answer of <paramref name="target"/>, which its hit landed on as it moved.</summary>
    /// <param name="room">The room it ends in.</param>
    /// <param name="target">What answered; only an enemy makes what is left not counted with the shot (<see cref="EndedOnEnemy"/>).</param>
    protected virtual void EndOn(Room room, IHittable target)
    {
        EndedOnEnemy = target is IMeetsShots { FreesShotsEndedOnIt: true };
        End(room);
    }

    /// <summary>
    /// The update from which it meets the player who launched it; none while it never does, as a player's shot does not
    /// until something turns it on them.
    /// </summary>
    private long? _meetsLauncherFrom;

    /// <summary>
    /// Turns a shot of a player's on that player: from the next update it meets them as it meets what it is fired at
    /// (<see cref="Player.MeetOwnShots"/>), and goes on meeting everything else as before. For what sends a shot back
    /// at whoever fired it, and for a shot of the player's that something else lets loose.
    /// </summary>
    /// <param name="room">The room it is in, by whose count of updates the next one is told.</param>
    /// <exception cref="InvalidOperationException">It is no player's shot.</exception>
    public virtual void TurnOnLauncher(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (_launcher is not IShotOwner)
            throw new InvalidOperationException($"\"{Name}\" is turned on the player who launched it, and no player did.");
        _meetsLauncherFrom = room.Clock.Updates + 1;
    }

    /// <summary>Whether it meets the player who launched it on the update numbered <paramref name="update"/>.</summary>
    /// <param name="update">The update, by the session's count.</param>
    /// <returns>True where it does on that update.</returns>
    public virtual bool MeetsLauncherAt(long update) => _meetsLauncherFrom is { } from && update >= from && !HasEnded && !IsSpent;

    /// <summary>Has the shot gone on its next update with nothing of its own left behind, unless something has spent it already.</summary>
    public virtual void GoLeavingNothing() => Spend(Spent.LeavingNothing);

    /// <summary>Spends the shot, unless something has spent it already.</summary>
    /// <param name="how">How it is to go on its next update.</param>
    protected virtual void Spend(Spent how)
    {
        Components.StateMachine<Projectile> stage = Stage.Of(this);
        if (stage.Current is not BeingSpent)
            stage.ChangeTo(new BeingSpent(how, shotDown: stage.Current is ShotDown));
    }

    /// <summary>
    /// Whether it is in its turn of the room's pass of the player's shots against the enemies', having stopped shots
    /// as its turn began: shot down by one of them, it is met by the rest of them all the same.
    /// </summary>
    private bool _meetingShots;

    /// <summary>
    /// Delivers the projectile's hit to what lies in <paramref name="area"/>, of the targets <paramref name="landsOn"/>
    /// lets it be tried against, and does what each answer calls for. Returns whether it carries on travelling this
    /// update. Where <paramref name="spends"/> is asked, as it is of the player's shot tried against one enemy in
    /// that enemy's turn, an answer that would end it only spends it (<see cref="IsSpent"/>).
    /// </summary>
    /// <param name="room">The room its hit is delivered in.</param>
    /// <param name="area">What of the projectile meets them, in room pixels.</param>
    /// <param name="landsOn">Which targets are tried; null for every one.</param>
    /// <param name="spends">Whether an answer that would end it marks it to go on its next update instead.</param>
    /// <returns>Whether it carries on travelling this update, and whether anything answered its hit, by ignoring it too.</returns>
    protected virtual (bool CarriesOn, bool Answered) MeetTargets(Room room, PixelRect area, Func<IHittable, bool>? landsOn, bool spends = false)
    {
        bool answered = false;
        if (_settings.HitsEachUpdate)
            _alreadyHurt.Clear();
        _alreadyHurt.Add(this);
        foreach ((IHittable target, Collider part, HitResult result) in room.DeliverHit(Hit with { At = Position }, area, from: _launcher, skipping: _alreadyHurt, landsOn: landsOn).ToList())
        {
            answered = true;
            OnMetTarget(room, target, result);
            // A thing of the room its hit lands on, a door's cap or a gate, is part of the room as its blocks are, and
            // is felt as terrain is, shaken and sounded; anything else, an enemy, shakes it as a target does.
            if (result != HitResult.Ignored && !_shookForTarget)
            {
                if (target.IsOfTheRoom)
                {
                    _shookForTarget = true;
                    FeelTerrain(room);
                }
                else if (_settings.TargetShake is { } shake)
                {
                    _shookForTarget = true;
                    shake.Start(room);
                }
            }

            if (_settings.HitsEachUpdate)
            {
                _alreadyHurt.Add(target);
                continue;
            }

            bool stays = MeetsTargetAs == ProjectileTarget.StaysThroughAll;
            switch (result)
            {
                case HitResult.Ignored:
                    break;
                case HitResult.TurnedBack:
                    // Its target sends it another way, and the player whose shot it is launches it anew that way:
                    // it is still theirs, and meets nothing more this update.
                    if (target is not ITurnsShots turner || _launcher is not IShotOwner owner)
                        throw new InvalidOperationException($"\"{(target as Node)?.Name}\" turned back a hit of \"{Name}\", and either does not say which way or the shot is no player's.");
                    (int across, int down) = turner.TurnedWay(Hit);
                    owner.TurnShot(this, across, down);
                    if (turner.TurnsShotsOnTheirOwner && !HasEnded)
                        TurnOnLauncher(room);
                    return (false, answered);
                case HitResult.Absorbed:
                    if (stays)
                        break;
                    if (spends)
                    {
                        Spend(Spent.Ends);
                        return (false, answered);
                    }

                    EndOn(room, target);
                    return (false, answered);
                case HitResult.Dud:
                    // One that stays through all plays on, and its target shows the dud again each time it is met.
                    if (stays)
                        break;

                    if (spends)
                    {
                        Spend(Spent.LeavingNothing);
                        return (false, answered);
                    }

                    // Its target has shown the dud: it is gone with nothing of its own left behind.
                    OnEnded(room);
                    Leave(room);
                    return (false, answered);
                case HitResult.Touched:
                    // Struck without harm or a dud, its target is gone through as one it hurts would be, by one that
                    // goes through those; any other is gone as from a dud, with nothing of its own left behind.
                    if (stays)
                        break;
                    if (MeetsTargetAs is ProjectileTarget.PassesThrough or ProjectileTarget.PassesThroughAndRehits
                        && !target.Stops(Hit, part))
                    {
                        if (MeetsTargetAs == ProjectileTarget.PassesThrough)
                            _alreadyHurt.Add(target);
                        break;
                    }

                    if (spends)
                    {
                        Spend(Spent.LeavingNothing);
                        return (false, answered);
                    }

                    OnEnded(room);
                    Leave(room);
                    return (false, answered);
                case HitResult.Hurt:
                case HitResult.Destroyed:
                    if (!stays && (MeetsTargetAs == ProjectileTarget.Ends || target.Stops(Hit, part)))
                    {
                        if (spends)
                        {
                            Spend(Spent.Ends);
                            return (false, answered);
                        }

                        EndOn(room, target);
                        return (false, answered);
                    }

                    if (MeetsTargetAs == ProjectileTarget.PassesThrough)
                        _alreadyHurt.Add(target);
                    break;
                default:
                    throw new InvalidOperationException($"Undefined hit result {result}.");
            }
        }

        return (true, answered);
    }

    /// <summary>Ends the projectile where it is, leaving its ending effect, burst and sound if it has them.</summary>
    /// <param name="room">The room it is taken out of and its ending left in.</param>
    protected virtual void End(Room room)
    {
        if (HasEnded)
            return;

        // The player who launched it is told that their shot ends here.
        (_launcher as IShotOwner)?.OnShotEnded(this);

        // What it leaves lies at its middle, or at its front: half its size on along each way it was launched.
        PixelPosition at = _settings.EndsAtFront
            ? Position + PixelOffset.FromWhole(_launchedAcross * (_width / 2), _launchedDown * (_height / 2))
            : Position;

        // An effect that holds a place is made once the projectile is out of play, so the place it held is free
        // for it; with none free it is not made.
        if (_settings.EndingEffect.Length > 0 && _settings.EndingEffectHoldsPlace)
            room.Remove(this);
        LeaveEnding(room, at);
        OnEnded(room);
        Leave(room);
    }

    /// <summary>Leaves at <paramref name="at"/> what the projectile's settings say its ending leaves: its effect, its burst, its sound and its rumble.</summary>
    /// <param name="room">The room it is left in.</param>
    /// <param name="at">Where the effect and the burst lie.</param>
    protected virtual void LeaveEnding(Room room, PixelPosition at)
    {
        if (_settings.EndingEffect.Length > 0)
        {
            Effect effect = Effect.Of(
                FrameTimeline.Read(room.Content, _settings.EndingEffect), at, _settings.EndingEffectHoldsPlace, _settings.EndingEffectStanding,
                _settings.EndingEffectStaysWithin);
            if (room.Spawn(effect))
                LeftOnEnding?.Invoke(effect);
        }

        if (_settings.EndingBurst.Length > 0)
        {
            Projectile burst = ShotType.Read(room.Content, _settings.EndingBurst).Launch(at, PixelVelocity.Zero, Side, _launcher, Hit.Source);
            GoOnInto(room, burst, LeftOnEnding);
        }

        if (_settings.EndingSound.Length > 0)
            room.Sounds.Request(_settings.EndingSound, from: this);
        if (_settings.EndingRumble is { } rumble)
            room.Sounds.RequestRumble(rumble);
    }

    /// <summary>
    /// Told of each thing the projectile leaves in the room as it ends, its effect and its burst: for whoever counts
    /// the projectile as out until what it left is gone too, or shows what it left in colours of their own.
    /// </summary>
    public event Action<Node>? LeftOnEnding;

    /// <summary>
    /// Puts <paramref name="next"/> in the room as what this projectile goes on into, as its burst is. Where it is
    /// given the very place whose turn is under way, or holds no place at all, as the player's shots do not, the update
    /// that ends the one is the first the other plays, in the same turn, as if the place went on with it. Given another
    /// place, it plays in that place's turn: later in this update for a place whose turn is still to come, and from the
    /// next for one whose turn has passed, as the first free place may be. <paramref name="first"/> is told of it once
    /// it is in the room and
    /// before it plays. Returns whether it was put in the room: with no place free it is not.
    /// </summary>
    /// <param name="room">The room it is put in.</param>
    /// <param name="next">What the projectile goes on into, launched and in no room yet.</param>
    /// <param name="first">What is told of it before it plays; null for nobody.</param>
    /// <returns>True where the room had a place for it.</returns>
    protected virtual bool GoOnInto(Room room, Projectile next, Action<Node>? first = null)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(next);
        if (!room.Spawn(next))
            return false;
        first?.Invoke(next);
        if (!room.Launched.Has(next) || room.TakesOverPlace(next))
            next.Step();
        return true;
    }

    /// <summary>Called as the projectile ends, after it has left what its settings say it leaves.</summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void OnEnded(Room room)
    {
    }

    /// <summary>Takes the projectile out of the room with no ending.</summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void Leave(Room room)
    {
        HasEnded = true;
        room.Remove(this);
    }
}
