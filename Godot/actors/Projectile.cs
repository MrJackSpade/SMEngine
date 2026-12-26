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
public partial class Projectile : Node2D, IRoomEntity, IHittable, Ui.IRecoloured, Core.ISoundSource, Engine.Looks.IDrawnByLook, IHasModCode
{
    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null ? null : (_room.Content, CodeFile);

    /// <summary>The file of a mod's code whose functions take the place of its own, which its kind of shot names; empty for none.</summary>
    internal virtual string CodeFile { get; set; } = "";

    /// <inheritdoc/>
    public override void _ExitTree() => (this as IModded)?.LetGoOfCode();

    /// <summary>Shows the pictures of one place in other colours.</summary>
    /// <param name="source">The folder of the pictures, or one picture's path.</param>
    /// <param name="swaps">Each colour changed, with what it is shown as; none to show them as they are.</param>
    public virtual void Recolour(string source, IReadOnlyList<Shared.ColourSwap> swaps) => _visual?.Recolour(source, swaps);

    /// <summary>Whether it shows a picture of a place now.</summary>
    /// <param name="place">The folder of the pictures, or one picture's path.</param>
    /// <returns>True while the picture it shows is one of them.</returns>
    public virtual bool ShowsPicturesIn(string place) => _visual?.ShowsPicturesIn(place) ?? false;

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
    public virtual void Launch(Hit hit, PixelPosition at, PixelVelocity velocity, ProjectileSettings settings, ICollisionOwner? launcher)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(settings);
        _hit = hit;
        Position = at;
        Velocity = velocity;
        _settings = settings;
        _launcher = launcher;
        SetWay(velocity);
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

    /// <summary>Turns its picture from the nearest of the eight ways, which it is drawn as, to its heading; one with no heading is as it is drawn.</summary>
    protected virtual void ShowHeading()
    {
        if (_visual is not null)
            _visual.Rotation = _heading is { } sent ? Heading.Of(sent.Along.NearestOfEight).StepsTo(sent.Along) * MathF.Tau / Heading.PerTurn : 0;
    }

    /// <summary>What <see cref="Lean"/> says.</summary>
    private int _lean;

    /// <summary>
    /// How far its picture is turned about its middle, in degrees clockwise, on the game's own pixels, until it is launched anew:
    /// for one that goes another way than its picture is drawn, as a level beam sent at a slant. What it meets is not turned.
    /// </summary>
    public virtual int Lean
    {
        get => _lean;
        set
        {
            _lean = value;
            if (_visual is not null)
                _visual.Lean = value;
        }
    }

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
    public virtual PixelVelocity Velocity { get; set; }

    /// <summary>The hit it delivers.</summary>
    public virtual Hit Hit => _hit ?? throw new InvalidOperationException("The projectile has no hit.");

    /// <summary>How it behaves.</summary>
    public virtual ProjectileSettings Settings => _settings;

    /// <summary>Whose it is.</summary>
    public virtual HitSide Side => Hit.Side;

    /// <summary>Whatever launched it.</summary>
    public virtual ICollisionOwner? Launcher => _launcher;

    /// <summary>Whether it takes none of the room's count of places, as what launched it says (<see cref="Enemy.ShotsTakePlaces"/>).</summary>
    public virtual bool TakesNoPlace => _launcher is Enemy { ShotsTakePlaces: false };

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
            // have them (the experiment of #3999): a fireball, thrown magma; or shines lighting nothing, by their maps
            // to shine by: a thrown blade of light. Nothing else of it glows.
            if (_launcher is Enemy)
            {
                AddChild(new SurfaceEmission { Name = "Glow", GlowsByMap = true, ShinesPast = true });
                AddChild(new SurfaceEmission { Name = "Shine", GlowsByMap = true, Map = "shine", Strength = 0 });
                // And it glows faintly all over, but for those, as its enemy does: the slime a boss spits (#4395).
                SurfaceEmission.AddFaintTo(_visual, room.Session.Definition.LaunchedGlow);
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

    /// <summary>
    /// The data file a look draws it by (#5311): that of the kind of shot it was launched from (<see cref="ShotFile"/>), or its
    /// kind's own, where its kind has one a look may draw it by; none for the rest, which are drawn as they are.
    /// </summary>
    protected virtual string LookFile => ShotFile;

    /// <summary>The data file of the kind of shot it was launched from (<see cref="ShotType.File"/>), as
    /// <c>player/shots/bomb_burst.json</c>; none for one launched otherwise.</summary>
    internal virtual string ShotFile { get; set; } = "";

    /// <summary>What a look draws it by: its data file's name, as <c>bomb_burst</c> for <c>player/shots/bomb_burst.json</c>.</summary>
    /// <remarks>A projectile's is its data file's name (<see cref="LookFile"/>), as <c>bomb_burst</c> for
    /// <c>player/shots/bomb_burst.json</c> or <c>glass_shard</c> for <c>bosses/glass_shard.json</c>; none where it has
    /// none.</remarks>
    public virtual string LookName => Path.GetFileNameWithoutExtension(LookFile);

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
    private Engine.Looks.SeenShot? _seen;

    /// <summary>What a look sees of it.</summary>
    public virtual object Seen => _seen ??= new Engine.Looks.SeenShot(this);

    /// <summary>
    /// The middle of the picture it shows now, in the room, mirrored and turned as the picture is; its own place where it shows none:
    /// for a look drawn in its place.
    /// </summary>
    internal virtual (double X, double Y) ShownMiddle => _visual is { } visual
        ? (Position.X.ToNumber() + visual.TurnedMiddle.X, Position.Y.ToNumber() + visual.TurnedMiddle.Y)
        : (Position.X.ToNumber(), Position.Y.ToNumber());

    /// <summary>Which step of its timeline it shows now, counted from nought; none where it plays none: for a look drawn in its place.</summary>
    internal virtual int? ShownStep => _timeline?.StepIndex;

    /// <summary>The data file of the timeline it plays now; empty where it plays none, or one of no file: for a look drawn in its place.</summary>
    internal virtual string ShownTimeline => _timeline?.Timeline.File ?? "";

    /// <summary>The picture it shows now, as a look is handed one, fixed as it is now; none while it shows none: for a look drawn in its place.</summary>
    internal virtual Engine.Looks.SeenPicture? ShownSeen => _visual is { } visual && _room is { } room ? Engine.Looks.SeenPicture.Of(visual, room) : null;

    /// <summary>The data file of what it leaves behind it, and how many of its updates are left to the next; none for one that leaves nothing.</summary>
    private string _trail = "";

    /// <summary>How many of its updates are left to the next thing it leaves behind it; 0 for one that leaves nothing.</summary>
    private int _trailLeft;

    /// <summary>Counts what it leaves behind it from the first again.</summary>
    protected virtual void RestartTrail() => _trailLeft = _trail.Length > 0 ? ProjectileTrail.Read(Room.Content, Named(_trail)).FirstAfter : 0;

    /// <summary>
    /// Leaves what is due behind it, by the step of its timeline it showed as the update began and where it was then. Each
    /// is an effect that stands where the projectile does, and holds none of the room's places.
    /// </summary>
    /// <param name="room">The room the effects are left in.</param>
    protected virtual void LeaveTrail(Room room)
    {
        if (_trailLeft == 0 || --_trailLeft > 0)
            return;
        ProjectileTrail trail = ProjectileTrail.Read(room.Content, Named(_trail));
        _trailLeft = trail.Every;
        if (_timeline is not { } shown)
            return;
        foreach ((string effect, PixelOffset at) in trail.Steps[shown.StepIndex])
        {
            // What it leaves past the room's edges is not seen either (HidePastEdges), nor so near one that it would show past it.
            PixelPosition stands = Position + at;
            int near = room.Terrain.TileSize / 2;
            Effect left = Effect.Of(FrameTimeline.Read(room.Content, effect), stands, standing: _settings.Standing);
            left.Visible = stands.X.Whole >= near && stands.Y.Whole >= near && stands.X.Whole <= room.Terrain.WidthInPixels - near && stands.Y.Whole <= room.Terrain.HeightInPixels - near;
            room.Spawn(left);
        }
    }

    /// <summary>
    /// A picture's or timeline's name with its placeholders filled in: "{direction}" with the way the projectile was
    /// launched, and "{side}" with "left" or "right", the way across it is going now.
    /// </summary>
    /// <param name="name">The file's path as its settings write it; one with no placeholder comes back as it is.</param>
    /// <returns>The name, with nothing left to fill in.</returns>
    protected virtual string Named(string name) => name
        .Replace("{direction}", Direction, StringComparison.Ordinal)
        .Replace("{side}", Velocity.X.IsNegative ? "left" : "right", StringComparison.Ordinal);

    /// <summary>Starts the projectile on another timeline, by its data file.</summary>
    /// <param name="file">The timeline's data file, by its path, as "effects/dud_shot.json".</param>
    protected virtual void PlayTimeline(string file)
    {
        _timeline = new TimelinePlayer(FrameTimeline.Read(Room.Content, Named(file)));
        _visual?.Show(_timeline.Current);
    }

    /// <summary>Stops showing the projectile and playing its timeline. It goes on being there, unseen.</summary>
    protected virtual void StopShowing()
    {
        _timeline = null;
        _visual?.Show("");
    }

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
    /// Hides what it shows as soon as any of its picture is past an edge of the room it is going out over: a display wider or
    /// taller than the room shows black there, as rock, which a shot that no wall stops would be seen to fly through. One
    /// that comes in over an edge is shown. It goes on as it would, unseen.
    /// </summary>
    protected virtual void HidePastEdges()
    {
        if (_room is not { } room || _visual is not { ShownPicture: { } picture } visual)
            return;
        Vector2 half = picture.GetSize() / 2, middle = new Vector2(Position.X.Whole, Position.Y.Whole) + visual.ShownMiddle;
        bool left = Velocity.X.IsNegative, up = Velocity.Y.IsNegative;
        bool past = (left ? middle.X - half.X < 0 : !Velocity.X.IsZero && middle.X + half.X > room.Terrain.WidthInPixels)
            || (up ? middle.Y - half.Y < 0 : !Velocity.Y.IsZero && middle.Y + half.Y > room.Terrain.HeightInPixels);
        if (past == _pastEdges)
            return;
        _pastEdges = past;
        foreach (Node child in GetChildren())
        {
            if (child is CanvasItem shown)
                shown.Visible = !past;
        }
    }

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

        // One an enemy's answer spent goes now, on its own update, having met the enemies whose turns came after.
        if (_spent != Spent.No)
        {
            SettleSpent(room);
            return;
        }

        // One shot down with no end of its own to play goes now, on its own next update: until here it was still
        // shown, where it was shot, and still held its place among what the room's enemies launch and leave.
        if (_shotDown && _settings.ShotTimeline.Length == 0)
        {
            // One that leaves something when shot down rolls for it as an enemy would.
            if (_settings.Drops is { } drops)
                Pickups.Dropped(room, drops, Position);
            End(room);
            return;
        }

        // One shot down that has played its end out goes on the update after the end's last: its last picture shows
        // its time through, still harming to the touch, and what it leaves it leaves then.
        if (_shotDown && _timeline is { IsOver: true })
        {
            FinishShotDown(room);
            return;
        }

        // One whose timeline is its life goes on the update after the timeline's last: its last picture shows its
        // time through, and through it the projectile still moves and still harms what meets it.
        if (_timeline is { IsOver: true } && !_shotDown && _settings.LastsUpdates == 0)
        {
            End(room);
            return;
        }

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

    /// <summary>The update's move, and what it meets: held still once shot down, waiting while launched, or on its way.</summary>
    /// <param name="room">The room it moves in, whose view it is taken out for leaving where its settings say so.</param>
    protected virtual void MoveForUpdate(Room room)
    {
        // Shot down, it holds still and only meets what is where it lies.
        if (_shotDown)
        {
            Velocity = PixelVelocity.Zero;
            Travel(room);
            return;
        }

        // One that leads with its edge is tried against the terrain where it was launched, before it first moves.
        if (Age == 1 && _settings.MeetsTerrainBy == ProjectileTerrainBy.FrontEdge && MeetTerrainAtLaunch(room))
            return;

        if (Age <= _settings.LaunchDelayUpdates)
        {
            // It waits where it was launched, meeting whatever is there, before it sets off.
            PixelVelocity launched = Velocity;
            Velocity = PixelVelocity.Zero;
            Travel(room);
            if (HasEnded)
                return;
            Velocity = launched;
        }
        else
        {
            BeforeTravel(room);
            if (HasEnded)
                return;
            Steer(room);
            Travel(room);
            if (HasEnded)
                return;
            GainSpeed();
        }

        if (_settings.LastsUpdates > 0)
        {
            _left = _left.Stepped();
            if (_left.IsOver)
            {
                End(room);
                return;
            }
        }

        if (_settings.ViewMargin >= 0)
        {
            PixelRect view = room.Session.PlayView;
            int margin = _settings.ViewMargin;
            int below = _settings.ViewMarginBelow >= 0 ? _settings.ViewMarginBelow : margin;
            var allowed = new PixelRect(view.Left - margin, view.Top - margin, view.Width + margin * 2, view.Height + margin + below);

            // It is its middle that must lie within the margin, however wide or tall it is.
            if (!allowed.Contains(Position.X.Whole, Position.Y.Whole))
                Leave(room);
        }
        else if (_settings.ViewMarginBelow >= 0)
        {
            // It may go anywhere but too far below the view, by its middle.
            PixelRect view = room.Session.PlayView;
            if (Position.Y.Whole >= view.Top + view.Height + _settings.ViewMarginBelow)
                Leave(room);
        }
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

    /// <summary>Called each update before the projectile changes speed and travels. A projectile of its own class acts here.</summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void BeforeTravel(Room room)
    {
    }

    /// <summary>
    /// Whether the projectile's own class moves it (in <see cref="BeforeTravel"/>, as by
    /// <see cref="MoveAgainstTerrain"/>), so that its speed carries it nowhere of itself: it then only meets what is
    /// where its class left it. Its speed is still its speed, for whatever reads it.
    /// </summary>
    protected virtual bool MovesItself => false;

    /// <summary>Whether hits of a side can land on it now, as one that can be shot down is hit by the player's.</summary>
    /// <param name="side">Whose hit it is: the player's, the enemies' or the room's.</param>
    /// <returns>True where one can.</returns>
    public virtual bool IsHitBy(HitSide side) =>
        _settings.MetByShot != ProjectileMetBy.Ignored && side != Side && !HasEnded && (!_shotDown || _meetingShots)
        && _spent == Spent.No;

    /// <summary>How a shot an enemy's answer has spent goes on its next update.</summary>
    protected internal enum Spent
    {
        /// <summary>It is not spent.</summary>
        No,

        /// <summary>It ends, leaving what it leaves.</summary>
        Ends,

        /// <summary>It goes with nothing of its own left behind: its target showed a dud, or was only struck.</summary>
        LeavingNothing,
    }

    /// <summary>
    /// Whether an enemy's answer has spent it, and how it then goes. A shot of the player's is tried against each
    /// enemy in that enemy's turn, and the answer that would end it only spends it: it lies where it is, still
    /// delivering its hit to the enemies whose turns come after and tried against their shots (but for a class
    /// that says otherwise, <see cref="MeetsShotsWhenSpent"/>), until its own next update takes it away. So one shot
    /// harms every enemy it lies on in one pass. The enemy it was spent on meets it again when a part of it meets
    /// shots later in its turn (<see cref="Enemy.TryPlayerShotsNow"/>): that later test does not ask whether the shot
    /// is spent, and the enemy's own answer says which parts answer at which moment.
    /// </summary>
    private Spent _spent;

    /// <summary>
    /// Whether an enemy's answer ended it. What it leaves then is not its own to be counted with it: whoever counts a
    /// projectile as out until what it left is gone too (<see cref="LeftOnEnding"/>) counts this one as gone at once.
    /// </summary>
    public virtual bool EndedOnEnemy { get; private set; }

    /// <summary>Takes a spent shot away as the answer that spent it has it go.</summary>
    /// <param name="room">The room it is taken out of, and in which it leaves its ending where the answer lets it.</param>
    protected virtual void SettleSpent(Room room)
    {
        Spent how = _spent;
        _spent = Spent.No;
        if (how == Spent.LeavingNothing)
        {
            OnEnded(room);
            Leave(room);
            return;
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
        EndedOnEnemy = target is Enemy;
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
        if (_launcher is not Player)
            throw new InvalidOperationException($"\"{Name}\" is turned on the player who launched it, and no player did.");
        _meetsLauncherFrom = room.Session.Clock.Updates + 1;
    }

    /// <summary>Whether it meets the player who launched it on the update numbered <paramref name="update"/>.</summary>
    /// <param name="update">The update, by the session's count.</param>
    /// <returns>True where it does on that update.</returns>
    public virtual bool MeetsLauncherAt(long update) => _meetsLauncherFrom is { } from && update >= from && !HasEnded && _spent == Spent.No;

    /// <summary>Has the shot gone on its next update with nothing of its own left behind, unless something has spent it already.</summary>
    public virtual void GoLeavingNothing() => Spend(Spent.LeavingNothing);

    /// <summary>Spends the shot, unless something has spent it already.</summary>
    /// <param name="how">How it is to go on its next update.</param>
    protected virtual void Spend(Spent how)
    {
        if (_spent == Spent.No)
            _spent = how;
    }

    /// <summary>
    /// Whether the projectile delivers its hit at the moment. Its settings say whether it ever does; a projectile of
    /// its own class that is harmless for part of its life says when here.
    /// </summary>
    protected virtual bool DeliversHitNow => _settings.DeliversHit;

    /// <summary>Whether it was shot down and is playing its end out where it is, or waits to go on its next update.</summary>
    private bool _shotDown;

    /// <summary>
    /// Whether it is in its turn of the room's pass of the player's shots against the enemies', having stopped shots
    /// as its turn began: shot down by one of them, it is met by the rest of them all the same.
    /// </summary>
    private bool _meetingShots;

    /// <summary>Whether it harms what it meets now: shot down, it does, whatever its settings said of it.</summary>
    protected virtual bool HarmsNow => _shotDown || DeliversHitNow;

    /// <summary>
    /// Whether it stays through every touch of its target from here on, whatever its settings say and though it was
    /// shot down: it harms the one it touches again each time that one can be harmed. A kind whose pictures say when
    /// it becomes so sets it, as a cued projectile does on its timeline's cue.
    /// </summary>
    protected virtual bool OutlastsTouch { get; set; }

    /// <summary>How it meets its target now: one that outlasts a touch stays; else, shot down, it ends on it, whatever its settings said of it.</summary>
    protected virtual ProjectileTarget MeetsTargetAs =>
        OutlastsTouch ? ProjectileTarget.PassesThroughAndRehits
        : _shotDown ? ProjectileTarget.Ends
        : _settings.MeetingTarget;

    /// <summary>Takes a hit that landed on it, which shoots it down, is turned back by it or does nothing, as its settings say.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">The part of it the hit landed on.</param>
    /// <returns>What became of the hit.</returns>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        Room room = Room;
        switch (_settings.MetByShot)
        {
            case ProjectileMetBy.Destroyed:
                // Shot down, it stays where it is: it holds still, stops shots no longer, harms what it touches and
                // ends on it. One with an end of its own plays it, from the start again for each shot that strikes
                // it, and leaves what it drops as that end is over, in the place it held; one with none goes on its
                // next update (Step).
                _shotDown = true;
                Velocity = PixelVelocity.Zero;
                if (_settings.ShotTimeline.Length > 0)
                    PlayTimeline(_settings.ShotTimeline);
                return HitResult.Destroyed;
            case ProjectileMetBy.Stops:
                return HitResult.Absorbed;
            default:
                return HitResult.Ignored;
        }
    }

    /// <summary>Puts its node where it is, so that it is drawn there.</summary>
    public virtual void ShowPosition() => EntityNode.Show(this, Position);

    /// <summary>The name of the way a projectile launched at <paramref name="velocity"/> is going, for choosing its picture.</summary>
    /// <param name="velocity">Its speed across and down; only the signs count, and no speed at all reads as "right".</param>
    /// <returns>One of the eight ways, as "up_left" or "down".</returns>
    protected virtual string DirectionName(PixelVelocity velocity)
    {
        int across = velocity.X.IsZero ? 0 : velocity.X.IsNegative ? -1 : 1;
        int down = velocity.Y.IsZero ? 0 : velocity.Y.IsNegative ? -1 : 1;
        return (across, down) switch
        {
            (1, -1) => "up_right",
            (0, -1) => "up",
            (-1, -1) => "up_left",
            (-1, 0) => "left",
            (-1, 1) => "down_left",
            (0, 1) => "down",
            (1, 1) => "down_right",
            _ => "right",
        };
    }

    /// <summary>Sets the way the projectile goes this update, for a motion that decides it before moving.</summary>
    /// <param name="room">The room whose nearest enemy, or whose player, one that homes goes toward.</param>
    protected virtual void Steer(Room room)
    {
        if (_settings.Course is { } course)
        {
            Velocity = course.SpeedFor(new CourseMoment(_flown, Position, Velocity, _launchedAt, _launchedWith, _launcher?.Position));
            _flown++;
        }

        switch (_settings.Motion)
        {
            case ProjectileMoves.Straight:
            case ProjectileMoves.Accelerating:
            case ProjectileMoves.Falling:
                break;
            case ProjectileMoves.Still:
                Velocity = PixelVelocity.Zero;
                break;
            case ProjectileMoves.Homing:
                PixelPosition target = Side == HitSide.Player ? NearestEnemy(room) ?? Position : room.Player.Position;
                Velocity = new PixelVelocity(Toward(Velocity.X, target.X - Position.X), Toward(Velocity.Y, target.Y - Position.Y));
                break;
            default:
                throw new InvalidOperationException($"Undefined projectile motion {_settings.Motion}.");
        }
    }

    /// <summary>
    /// Changes the projectile's speed once it has moved this update, for a motion that gains speed: it leaves at the
    /// speed it was launched with, and the change is felt from the next update.
    /// </summary>
    protected virtual void GainSpeed()
    {
        switch (_settings.Motion)
        {
            // One given another speed since goes on by that, not back to its heading.
            case ProjectileMoves.Accelerating when _heading is { } sent && Velocity == sent.Along.Velocity(sent.Speed):
                _heading = (sent.Along, Limit(sent.Speed + _settings.Acceleration));
                Velocity = sent.Along.Velocity(_heading.Value.Speed);
                break;
            case ProjectileMoves.Accelerating:
                Velocity = new PixelVelocity(Faster(Velocity.X), Faster(Velocity.Y));
                break;
            case ProjectileMoves.Falling:
                bool wasRising = Velocity.Y.IsNegative;
                // The limit is on how fast it falls; however fast it was thrown up, it rises as it was thrown.
                Pixels falling = Velocity.Y + _settings.Acceleration;
                if (!_settings.SpeedLimit.IsZero && falling > _settings.SpeedLimit)
                    falling = _settings.SpeedLimit;
                Velocity = Velocity.WithY(falling);
                if (wasRising && !Velocity.Y.IsNegative && _settings.FallingTimeline.Length > 0 && _visual is not null)
                    PlayTimeline(_settings.FallingTimeline);
                break;
        }
    }

    /// <summary>Moves the projectile for this update a pixel at a time, meeting terrain and targets as it goes.</summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    protected virtual void Travel(Room room)
    {
        // One whose own class moves it goes nowhere here, and only meets what is where it lies.
        PixelOffset offset = MovesItself ? default : Velocity.OverOneUpdate;
        if (LeadsIntoTerrain)
        {
            TravelLeadingWithEdge(room, offset);
            return;
        }

        PixelPosition target = Position + offset;
        int acrossPixels = target.X.Whole - Position.X.Whole, downPixels = target.Y.Whole - Position.Y.Whole;
        int steps = Math.Max(Math.Abs(acrossPixels), Math.Abs(downPixels));
        for (int step = 1; step <= steps; step++)
        {
            var next = new PixelPosition(
                Pixels.FromWhole(Position.X.Whole + Math.Sign(acrossPixels) * (Math.Abs(acrossPixels) * step / steps - Math.Abs(acrossPixels) * (step - 1) / steps)),
                Pixels.FromWhole(Position.Y.Whole + Math.Sign(downPixels) * (Math.Abs(downPixels) * step / steps - Math.Abs(downPixels) * (step - 1) / steps)));
            if (!Advance(room, next))
                return;
        }

        if (steps == 0)
        {
            if (!Advance(room, Position))
                return;
        }

        Position = new PixelPosition(target.X.WithWhole(Position.X.Whole), target.Y.WithWhole(Position.Y.Whole));
    }

    /// <summary>
    /// Moves a projectile that meets terrain where each move ends: the whole of its move across, then, if nothing
    /// stopped it, the whole of its move down. Along each it meets solids and targets a pixel at a time, and the
    /// terrain once, by its leading edge or its middle, where the move ended.
    /// </summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    /// <param name="offset">The update's whole move, across and down.</param>
    protected virtual void TravelLeadingWithEdge(Room room, PixelOffset offset)
    {
        if (offset.X.IsZero && offset.Y.IsZero)
        {
            // Holding still, it only meets what is where it lies.
            Advance(room, Position);
            return;
        }

        if (!offset.X.IsZero && !MoveLeadingWithEdge(room, offset.X, across: true))
            return;
        if (!offset.Y.IsZero)
            MoveLeadingWithEdge(room, offset.Y, across: false);
    }

    /// <summary>Moves the projectile the whole of <paramref name="distance"/> along one axis and tries its leading edge there. Returns whether it carries on.</summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    /// <param name="distance">How far; less than nothing for left or up.</param>
    /// <param name="across">Whether it moves across; otherwise down.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MoveLeadingWithEdge(Room room, Pixels distance, bool across)
    {
        PixelPosition from = Position;
        PixelPosition target = across ? new PixelPosition(from.X + distance, from.Y) : new PixelPosition(from.X, from.Y + distance);
        int pixels = across ? target.X.Whole - from.X.Whole : target.Y.Whole - from.Y.Whole;
        for (int moved = 0; moved < Math.Abs(pixels); moved++)
        {
            PixelPosition next = across
                ? new PixelPosition(Pixels.FromWhole(Position.X.Whole + Math.Sign(pixels)), from.Y)
                : new PixelPosition(from.X, Pixels.FromWhole(Position.Y.Whole + Math.Sign(pixels)));
            if (!Advance(room, next))
                return false;
        }

        if (pixels == 0 && !Advance(room, Position))
            return false;
        Position = target;
        bool carriesOn = _settings.MeetsTerrainBy switch
        {
            ProjectileTerrainBy.FrontEdge => !MeetTerrainWithEdge(room, across, backward: distance.IsNegative),
            ProjectileTerrainBy.Middle => !MeetTerrainAtMiddle(room),
            _ => !MeetTerrainWithSide(room, across, backward: distance.IsNegative, from),
        };
        OnMovedToMeetTerrain(room, across, distance);
        return carriesOn && !HasEnded;
    }

    /// <summary>
    /// Called for a projectile that meets terrain where each move ends, once it has moved the whole of
    /// <paramref name="distance"/> across or down and been tried against the terrain there, whether or not that ended
    /// it; not called for a move that something along its way cut short. A projectile of its own class that tries
    /// more of itself against the terrain than its settings say does so here (<see cref="StrikeTerrainAt"/>).
    /// </summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="across">Whether the move was across; otherwise down.</param>
    /// <param name="distance">How far it moved; less than nothing for left or up.</param>
    protected virtual void OnMovedToMeetTerrain(Room room, bool across, Pixels distance)
    {
    }

    /// <summary>Whether it meets terrain where each move ends, by what it leads with or by its middle, and not along the way.</summary>
    protected virtual bool LeadsIntoTerrain =>
        _settings.MeetsTerrainBy is ProjectileTerrainBy.FrontEdge or ProjectileTerrainBy.LeadingSide
            or ProjectileTerrainBy.Middle;

    /// <summary>
    /// Tries the projectile's middle against the terrain where its move left it. Stopped, it ends there, inside what
    /// it met, and its hit lands on the terrain at that point. Returns whether it was stopped, and so has ended.
    /// </summary>
    /// <param name="room">The room whose terrain it is tried against.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MeetTerrainAtMiddle(Room room)
    {
        if (!StrikeTerrainAt(room, Position))
            return false;
        FeelTerrain(room);
        OnMetTerrain(room);
        End(room);
        return true;
    }

    /// <summary>
    /// Tries the point at <paramref name="point"/> against the terrain as the middle of a projectile that meets
    /// terrain by its middle is tried: the terrain there takes the projectile's hit if it stops the projectile there,
    /// or if the projectile passes through terrain and hits it. Nothing else comes of it here: the projectile neither
    /// moves nor ends, and nothing is told. Returns whether the terrain stops it at that point. For a projectile
    /// whose own class tries a point besides its middle, which says what being stopped there does.
    /// </summary>
    /// <param name="room">The room whose terrain, and what stands as part of it, take the hit.</param>
    /// <param name="point">The point, in the room; its whole pixel is what is tried.</param>
    /// <returns>True where the terrain stops it there.</returns>
    protected virtual bool StrikeTerrainAt(Room room, PixelPosition point)
    {
        ArgumentNullException.ThrowIfNull(room);
        var at = new PixelRect(point.X.Whole, point.Y.Whole, 1, 1);
        bool passes = _settings.MeetingTerrain is ProjectileTerrain.PassesThrough or ProjectileTerrain.PassesThroughAndHits;
        bool hitsTerrain = StrikesTerrainNow;
        // What stands as part of the room, a door's cap or a gate or its switch, is blocks to it: the square of the
        // room the point lies in stops it where such a thing lies over that square, and the thing takes its hit.
        PixelRect square = SquaresOf(room, at);
        bool stopped = !passes && (StopsWithin(room, at) || room.HasStandingSolidOver(square, _launcher));
        if (hitsTerrain && (passes || stopped))
            room.Terrain.TakeHit(Hit, at);
        HitStandingThings(room, square);
        return stopped;
    }

    /// <summary>The strip one pixel thick the projectile leads with, where it stands.</summary>
    /// <param name="across">Whether it goes across, and leads with a side; otherwise with its top or bottom.</param>
    /// <param name="backward">Whether it goes left, or up.</param>
    /// <returns>The strip, in the room's pixels.</returns>
    protected virtual PixelRect LeadingStrip(bool across, bool backward)
    {
        PixelRect area = Area;
        return across
            ? new PixelRect(backward ? area.Left : area.Right - 1, area.Top, 1, area.Height)
            : new PixelRect(area.Left, backward ? area.Top : area.Bottom - 1, area.Width, 1);
    }

    /// <summary>
    /// Tries the side the projectile leads with against the terrain, where its move from <paramref name="from"/> left
    /// it: any tile the side lies in that stops a body stops it, and it rests against that tile on whole pixels,
    /// unless that would put it back behind where the move began. Returns whether it was stopped, and so has ended.
    /// </summary>
    /// <param name="room">The room whose terrain it is tried against.</param>
    /// <param name="across">Whether the move was across; otherwise down.</param>
    /// <param name="backward">Whether it went left, or up.</param>
    /// <param name="from">Where the move began, which it is never put back behind.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MeetTerrainWithSide(Room room, bool across, bool backward, PixelPosition from)
    {
        PixelRect side = LeadingStrip(across, backward);
        int way = backward ? -1 : 1;
        bool passes = _settings.MeetingTerrain is ProjectileTerrain.PassesThrough or ProjectileTerrain.PassesThroughAndHits;
        bool hitsTerrain = StrikesTerrainNow;
        EdgeStop stop = passes ? EdgeStop.None : room.Terrain.StopsEdge(side, across ? way : 0, across ? 0 : way, SlopeTreatment.Wall);
        if (hitsTerrain && (passes || stop.Stopped))
            room.Terrain.TakeHit(Hit, side);
        if (!stop.Stopped)
            return false;

        RestAgainst(stop, across, way, from);
        FeelTerrain(room);
        OnMetTerrain(room);
        End(room);
        return true;
    }

    /// <summary>
    /// Puts the projectile where a tile that stopped its leading side leaves it: against that tile on whole pixels,
    /// its part of a pixel that way dropped, and no further back than where its move began.
    /// </summary>
    /// <param name="stop">What stopped it, with how many pixels back its side then lies, where it says.</param>
    /// <param name="across">Whether the move was across; otherwise down.</param>
    /// <param name="way">1 for a move right or down, -1 for one left or up.</param>
    /// <param name="from">Where the move began.</param>
    protected virtual void RestAgainst(EdgeStop stop, bool across, int way, PixelPosition from)
    {
        int whole = across ? Position.X.Whole : Position.Y.Whole, began = across ? from.X.Whole : from.Y.Whole;
        int rested = stop.Back is { } back ? whole - way * back : whole;
        if (way > 0 ? rested < began : rested > began)
            rested = began;
        Position = across
            ? new PixelPosition(Pixels.FromWhole(rested), Position.Y)
            : new PixelPosition(Position.X, Pixels.FromWhole(rested));
    }

    /// <summary>
    /// Moves the projectile by <paramref name="distance"/>, across or down, and tries the side it then leads with
    /// against the terrain as one that meets terrain by its leading side is tried
    /// (<see cref="ProjectileTerrainBy.LeadingSide"/>): a move of no distance tries the side where it lies.
    /// Stopped, it rests against the tile on whole pixels, no further back than where it began; it does not end, its
    /// hit lands on nothing and nothing is told. What stands as part of the room stops the side as a tile of its
    /// terrain does: a way out of the room, a wall to all but the player who leaves by it, and a solid that stands
    /// as terrain, as a door's cap does. For a projectile whose own class moves it so and says what meeting terrain
    /// then does. Returns whether it was stopped.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for left or up.</param>
    /// <param name="across">Whether it moves across; otherwise down.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MoveAgainstTerrain(Room room, Pixels distance, bool across)
    {
        ArgumentNullException.ThrowIfNull(room);
        PixelPosition from = Position;
        Position = across ? new PixelPosition(Position.X + distance, Position.Y) : new PixelPosition(Position.X, Position.Y + distance);
        int way = distance.IsNegative ? -1 : 1;
        PixelRect side = LeadingStrip(across, distance.IsNegative);
        EdgeStop stop = room.Terrain.StopsEdge(side, across ? way : 0, across ? 0 : way, SlopeTreatment.Wall);
        if (!stop.Stopped)
        {
            PixelRect? standing = room.Collision.OpenToPlayerAloneOver(side)
                ?? room.Collision.Overlapping(side, ColliderRole.Solid).FirstOrDefault(solid => solid.StandsAsTerrain)?.RoomRect;
            if (standing is not { } stopper)
                return false;

            // How far the side lies into what stopped it is how far back it rests, as from a tile.
            int into = across
                ? (way > 0 ? side.Left - stopper.Left + 1 : stopper.Right - side.Left)
                : (way > 0 ? side.Top - stopper.Top + 1 : stopper.Bottom - side.Top);
            stop = new EdgeStop(true, into, false);
        }

        RestAgainst(stop, across, way, from);
        return true;
    }

    /// <summary>
    /// Tries a projectile that leads with its edge against the terrain where it was launched, before it has moved:
    /// across first, if it is launched across, then up or down if that did not stop it, each the way it will go. Where
    /// the game's rules say so (<see cref="Core.PlayRules.ShotAtLaunchTriedGoingRightAndDown"/>), not yet moving it is
    /// tried as one going right and down is, whichever way it will go, but for one launched straight left, which is
    /// tried going left. Returns whether the terrain stopped it.
    /// </summary>
    /// <param name="room">The room it was launched into.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MeetTerrainAtLaunch(Room room)
    {
        bool asRightAndDown = room.Session.Definition.PlayRules.ShotAtLaunchTriedGoingRightAndDown;
        return (_launchedAcross != 0 && MeetTerrainWithEdge(room, across: true, backward: _launchedAcross < 0 && (!asRightAndDown || _launchedDown == 0)))
            || (!HasEnded && _launchedDown != 0 && MeetTerrainWithEdge(room, across: false, backward: !asRightAndDown && _launchedDown < 0));
    }

    /// <summary>
    /// Tries the edge the projectile leads with against the terrain, where it stands: its hit lands on every tile the
    /// edge reached, and the terrain stops it only if every one of them does. Returns whether it was stopped, and so
    /// has ended.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="across">Whether it is going across, and leads with a side; otherwise with its top or bottom.</param>
    /// <param name="backward">Whether it is going left, or up.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MeetTerrainWithEdge(Room room, bool across, bool backward)
    {
        PixelRect edge = LeadingStrip(across, backward);
        // A square of the room a way out lies over stops the edge, and so does one that something standing as part
        // of the room lies in, a door's cap or a gate: such a thing is blocks to the shot, like any others.
        ShotEdgeMeeting met = room.MeetShotEdge(edge, across, Position.X.Whole, Position.Y.Whole, _launcher);
        bool passes = _settings.MeetingTerrain is ProjectileTerrain.PassesThrough or ProjectileTerrain.PassesThroughAndHits;
        StrikeWithEdge(room, edge, across, met.Reached);
        if (passes || !met.Stops)
            return false;

        // It ends where its move left it: what it leaves is put at its front, if its settings say so.
        FeelTerrain(room);
        OnMetTerrain(room);
        End(room);
        return true;
    }

    /// <summary>
    /// Lands the projectile's hit where its front edge, <paramref name="edge"/>, met the terrain on a move across or not
    /// as <paramref name="across"/> says: on the tiles of <paramref name="reached"/>, the part of the edge the room's
    /// scan reached, where it strikes terrain (<see cref="StrikesTerrainNow"/>), and on whatever stands as part of the
    /// room in their squares, as on the tiles there. For a projectile whose own class reads the blocks its edge reaches
    /// some other way, as a game's scan of the blocks may.
    /// </summary>
    /// <param name="room">The room whose terrain, and what stands as part of it, take the hit.</param>
    /// <param name="edge">The whole strip it leads with, one pixel thick, in the room.</param>
    /// <param name="across">Whether the move was across; otherwise down.</param>
    /// <param name="reached">The part of <paramref name="edge"/> the scan reached; empty where it reached none, and nothing is hit.</param>
    protected virtual void StrikeWithEdge(Room room, PixelRect edge, bool across, PixelRect reached)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (reached.IsEmpty)
            return;
        if (StrikesTerrainNow)
            room.Terrain.TakeHit(Hit, reached);
        HitStandingThings(room, SquaresOf(room, reached));
    }

    /// <summary>Whether its hit lands on the terrain it meets now: it harms now, and its settings have it hit what it meets.</summary>
    protected virtual bool StrikesTerrainNow => HarmsNow &&
        _settings.MeetingTerrain is ProjectileTerrain.EndsAndHits or ProjectileTerrain.PassesThroughAndHits;

    /// <summary>
    /// Whether the terrain stops the projectile where it stands, for one that meets it by its body or its middle: its
    /// body by anything solid in it and by the room's edge; its middle by what is solid at that point or a way out of
    /// the room there, and by nothing outside the room.
    /// </summary>
    /// <param name="room">The room it stands in.</param>
    /// <returns>True where it is stopped.</returns>
    protected virtual bool TerrainStops(Room room)
    {
        if (_settings.MeetsTerrainBy == ProjectileTerrainBy.Body)
            return room.Terrain.IsSolidIn(Area, SlopeTreatment.Wall);
        return StopsWithin(room, TerrainArea);
    }

    /// <summary>
    /// Whether the terrain stops within <paramref name="area"/> a projectile that does not meet it by its body: by
    /// what is solid there or a way out of the room there, and by nothing outside the room.
    /// </summary>
    /// <param name="room">The room whose terrain and ways out may stop it.</param>
    /// <param name="area">What of it is tried, in room pixels; one any part of which is outside the room is not stopped.</param>
    /// <returns>True where something there stops it.</returns>
    protected virtual bool StopsWithin(Room room, PixelRect area)
    {
        if (area.Left < 0 || area.Top < 0 || area.Right > room.Terrain.WidthInPixels || area.Bottom > room.Terrain.HeightInPixels)
            return false;
        return room.Terrain.IsSolidIn(area, SlopeTreatment.Wall) || room.HasExitOver(area);
    }

    /// <summary>
    /// Whether it meets the things that stand as part of the room, a door's cap or a gate, as it meets terrain: where
    /// each move ends, by the squares its edge reached or the square its middle lies in, and not at the first pixel
    /// its body touches them. One that leads with its edge does, and one tried by its middle: launched from within
    /// such a thing it flies on if its first move ends clear of it, as from within a block. One that leads with its
    /// side meets them as it moves.
    /// </summary>
    protected virtual bool MeetsStandingThingsAtEnd =>
        _settings.MeetsTerrainBy is ProjectileTerrainBy.FrontEdge or ProjectileTerrainBy.Middle;

    /// <summary>Whether <paramref name="target"/> is a thing that stands as part of the room: one with a solid that stands as terrain.</summary>
    /// <param name="target">Anything its hit may land on.</param>
    /// <returns>True for one that stands so.</returns>
    protected virtual bool StandsAsPartOfRoom(IHittable target) => World.Room.IsStandingThing(target);

    /// <summary>The whole squares of the room's tiles that <paramref name="area"/> lies in.</summary>
    /// <param name="room">The room, whose terrain gives the size of a tile.</param>
    /// <param name="area">What is widened to whole tiles, in room pixels.</param>
    /// <returns>The squares, as one rectangle of the room's pixels.</returns>
    protected virtual PixelRect SquaresOf(Room room, PixelRect area)
    {
        int size = room.Terrain.TileSize;
        int left = (int)Math.Floor(area.Left / (double)size) * size, top = (int)Math.Floor(area.Top / (double)size) * size;
        int right = (int)Math.Ceiling(area.Right / (double)size) * size, bottom = (int)Math.Ceiling(area.Bottom / (double)size) * size;
        return new PixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Lands the hit of a shot of the player's on the things standing as part of the room that lie in
    /// <paramref name="squares"/>, each once, but for one that only refused it: a door's cap or a gate's switch is shot
    /// so. What such a thing answers does not end the shot; the squares it lies in do, as blocks do. A projectile whose own
    /// class reads the squares its edge reaches its own way lands its hit on what stands on them so too
    /// (<see cref="StrikeWithEdge"/>).
    /// </summary>
    /// <param name="room">The room they stand in.</param>
    /// <param name="squares">The whole tiles the shot reached, in room pixels.</param>
    protected virtual void HitStandingThings(Room room, PixelRect squares)
    {
        if (!MeetsStandingThingsAtEnd || !_settings.MeetsRoomThings || !HarmsNow || Side == HitSide.Enemies)
            return;
        _alreadyHurt.Add(this);
        foreach ((IHittable target, Collider _, HitResult result) in room.DeliverHit(
            Hit with { At = Position }, squares, from: _launcher, skipping: _alreadyHurt, landsOn: StandsAsPartOfRoom).ToList())
        {
            OnMetTarget(room, target, result);
            if (result == HitResult.Ignored)
                continue;
            if (!_shookForTarget && _settings.TerrainShake is { } shake)
            {
                _shookForTarget = true;
                shake.Start(room);
            }

            // One that only refused the hit, as a door held shut does, is met again on a later update while the shot
            // lies in its squares, on every update it does.
            if (result != HitResult.Absorbed)
                _alreadyHurt.Add(target);
        }
    }

    /// <summary>
    /// Moves the projectile to <paramref name="next"/> and meets what is there. Returns whether it carries on travelling
    /// this update.
    /// </summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="next">Where it goes, a pixel on from where it is or the same place.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool Advance(Room room, PixelPosition next)
    {
        PixelPosition previous = Position;
        Position = next;
        PixelRect area = Area;
        bool passes = _settings.MeetingTerrain is ProjectileTerrain.PassesThrough or ProjectileTerrain.PassesThroughAndHits;
        bool hitsTerrain = StrikesTerrainNow;

        // One that leads with its edge or its side meets the terrain where its move ends, not along the way.
        if (!LeadsIntoTerrain)
        {
            if (passes && hitsTerrain)
                room.Terrain.TakeHit(Hit, TerrainArea);

            if (!passes && TerrainStops(room))
                return StopAgainst(room, previous, next, hitsTerrain);
        }

        // A solid that stands as part of the room may be the very thing the shot is for, as a door's cap is. So what
        // is there is hit first, and only then does the solid stop the shot.
        // No other solid is a wall to a shot: it is solid to the player alone, and stops a shot only by what it does
        // when the shot hits it.
        // One that meets such things where its move ends, as it meets terrain, neither hits nor is stopped by them here.
        // Any other meets them by what of it meets terrain: its middle point alone, for one tried by its middle.
        PixelRect meetsStanding = TerrainArea;
        bool meetsSolid = !passes && !MeetsStandingThingsAtEnd && StandingSolidIn(room, meetsStanding);

        // An enemy's shot is not tried against what it harms as it moves: the room tries each where it stands once
        // all have moved. The player's shot meets what it comes upon as it moves, but for enemies and their shots:
        // each enemy tries the shots against itself in its own turn, and the room tries them against the enemies'
        // shots once all have moved. An enemy that takes its turn with the room's objects is a fitting of the room
        // and is met as the shot moves, as they are: it may lie within something of the room that stops the shot, as
        // the eye of a door that watches lies within the door, and the shot would be gone before that enemy's turn
        // came.
        if (!HarmsNow || Side == HitSide.Enemies)
            return !meetsSolid || StopAgainst(room, previous, next, hitsTerrain);
        // What belongs to the room is met as its blocks are, a thing that stands as part of it and an enemy that
        // takes its turn with its objects alike. Such an enemy is reached as the shot moves: by its body, by a shot
        // that leads with its edge, and by what of it meets terrain, by any other. A thing that stands as part of
        // the room is reached here only by a shot that does not meet such things where its moves end.
        // One that touches nothing of the room reaches none of them at all.
        bool byTerrainArea = _settings.MeetsTerrainBy != ProjectileTerrainBy.FrontEdge && _settings.MeetsRoomThings;
        if (!MeetTargets(room, area, target => target is not Projectile and not Enemy { ActsWithObjects: false } && !StandsAsPartOfRoom(target)
            && !((byTerrainArea || !_settings.MeetsRoomThings) && target is Enemy)).CarriesOn)
        {
            return false;
        }

        if (byTerrainArea && !MeetTargets(
            room, meetsStanding, target => (!MeetsStandingThingsAtEnd && StandsAsPartOfRoom(target)) || target is Enemy { ActsWithObjects: true }).CarriesOn)
        {
            return false;
        }

        return !meetsSolid || StopAgainst(room, previous, next, hitsTerrain);
    }

    /// <summary>
    /// Tries each of the player's shots against this one of the enemies' shots, in its turn of the room's pass.
    /// Whether it stops shots at all is asked once, as its turn begins: the first of the player's shots to strike it
    /// shoots it down, and the rest that stand in its square on the same update are spent on it all the same, each
    /// starting its end over.
    /// </summary>
    /// <param name="shots">The player's shots in the room, in the order they are tried.</param>
    internal virtual void MeetShots(IEnumerable<Projectile> shots)
    {
        if (!IsHitBy(HitSide.Player))
            return;
        _meetingShots = true;
        foreach (Projectile shot in shots)
            shot.MeetShot(this);
        _meetingShots = false;
    }

    /// <summary>
    /// Tries the player's shot against one of the enemies' shots, where each stands. The room does this for every
    /// pair once all have moved and the enemies' shots have been tried against the player. The two meet when their
    /// areas overlap; or, where the game gives squares for shots to meet in
    /// (<see cref="Engine.Core.GameDefinition.ShotMeetingSquare"/>), when they stand in the same square of the room,
    /// whatever their sizes.
    /// </summary>
    /// <param name="enemyShot">The enemies' shot it is tried against.</param>
    protected virtual void MeetShot(Projectile enemyShot)
    {
        // One an enemy's answer has spent still meets their shots on that update, unless its class says it does not.
        // One spent on a shot of theirs in this same pass is only marked, and shoots down every other of their shots
        // that stands in its square all the same.
        if (HasEnded || enemyShot.HasEnded || !HarmsNow || !MeetsShots || Side != HitSide.Player
            || (_spent != Spent.No && !_spentOnTheirShots && !MeetsShotsWhenSpent))
        {
            return;
        }
        int square = Room.Session.Definition.ShotMeetingSquare;
        bool meet = square <= 0
            ? Area.Overlaps(enemyShot.Area)
            : SquareOf(Position.X.Whole, square) == SquareOf(enemyShot.Position.X.Whole, square)
                && SquareOf(Position.Y.Whole, square) == SquareOf(enemyShot.Position.Y.Whole, square);
        if (meet)
        {
            // It lands on the other where the other stands, whether their shapes or the squares decided that they met.
            // What the other makes of the hit is the other's own. The shot itself is only marked: it goes on its own
            // next step, with nothing left behind. One that passes through what it meets is not even marked.
            _alreadyHurt.Add(this);
            bool landed = false;
            foreach ((IHittable _, Collider _, HitResult result) in Room.DeliverHit(
                         Hit with { At = Position }, enemyShot.Area, from: _launcher, skipping: _alreadyHurt,
                         landsOn: target => ReferenceEquals(target, enemyShot)).ToList())
            {
                landed |= result != HitResult.Ignored;
            }

            if (landed && MeetsTargetAs == ProjectileTarget.Ends)
            {
                _spentOnTheirShots |= _spent == Spent.No;
                Spend(Spent.LeavingNothing);
            }
        }
    }

    /// <summary>Whether what spent it was one of the enemies' shots, met in the room's pass of the player's shots against them.</summary>
    private bool _spentOnTheirShots;

    /// <summary>
    /// Whether the projectile is tried against the other side's shots at all. A projectile of its own class that
    /// never meets them, as a bomb does not, says so here.
    /// </summary>
    protected virtual bool MeetsShots => true;

    /// <summary>
    /// Whether, spent by an enemy's answer, it is still tried against the enemies' shots in the room's pass of that
    /// update. It is: the answer only marks it, and it lies where it is until its own next update takes it away,
    /// shooting down what of theirs stands in its square meanwhile. A class whose shot the answer does take away
    /// says when it is not.
    /// </summary>
    protected virtual bool MeetsShotsWhenSpent => true;

    /// <summary>The square along one axis that holds a whole pixel, counted from the room's corner.</summary>
    /// <param name="pixel">The pixel, along that axis of the room.</param>
    /// <param name="square">The side of a square, in pixels.</param>
    /// <returns>The square's number, less than nothing for one left of or above the room.</returns>
    protected virtual int SquareOf(int pixel, int square) => (int)Math.Floor(pixel / (double)square);

    /// <summary>
    /// Tries the player's shot against one enemy, where the shot stands. The enemy asks, through the room, in its
    /// own turn. An enemy that takes its turn with the room's objects is reached there as it is reached while the
    /// shot moves: by what of the shot meets terrain, for one that meets the room's things as it moves. One that
    /// stands as part of the room (<see cref="World.Room.IsStandingThing"/>) is not reached here at all. Returns
    /// whether the enemy answered the shot at all, by ignoring it too.
    /// </summary>
    /// <param name="enemy">The enemy whose turn it is.</param>
    /// <returns>True where the enemy answered it.</returns>
    internal virtual bool MeetEnemy(Enemy enemy)
    {
        if (HasEnded || !HarmsNow || Side != HitSide.Player)
            return false;

        // An enemy that stands as part of the room is blocks to a shot: the shot's hit lands on it as the shot
        // moves, by the squares it reached, and its squares stop the shot or let it by as blocks do. It is not
        // tried again here, by the shot's body.
        if (StandsAsPartOfRoom(enemy))
            return false;
        PixelRect area = enemy.ActsWithObjects && _settings.MeetsTerrainBy != ProjectileTerrainBy.FrontEdge ? TerrainArea : Area;
        (_, bool answered) = MeetTargets(Room, area, target => ReferenceEquals(target, enemy), spends: true);
        return answered;
    }

    /// <summary>
    /// Tries an enemy's shot against what it harms, where it stands. The room does this for each once all have moved
    /// and the room's objects have played.
    /// </summary>
    internal virtual void MeetTargetsWhereItStands()
    {
        if (!HasEnded && HarmsNow)
            MeetTargets(Room, Area, landsOn: null);
    }

    /// <summary>
    /// Delivers the projectile's hit to what lies in <paramref name="area"/>, of the targets <paramref name="landsOn"/>
    /// lets it be tried against, and does what each answer calls for. Returns whether it carries on travelling this
    /// update. Where <paramref name="spends"/> is asked, as it is of the player's shot tried against one enemy in
    /// that enemy's turn, an answer that would end it only spends it (<see cref="_spent"/>).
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
                    if (target is not ITurnsShots turner || _launcher is not Player player)
                        throw new InvalidOperationException($"\"{(target as Node)?.Name}\" turned back a hit of \"{Name}\", and either does not say which way or the shot is no player's.");
                    (int across, int down) = turner.TurnedWay(Hit);
                    player.OnShotTurned(this);
                    OnTurned(player, across, down);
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

    /// <summary>What of the projectile meets terrain along its way: all it covers, or its middle point alone when its settings say so.</summary>
    protected virtual PixelRect TerrainArea =>
        _settings.MeetsTerrainBy == ProjectileTerrainBy.Middle ? new PixelRect(Position.X.Whole, Position.Y.Whole, 1, 1) : Area;

    /// <summary>
    /// Stops the projectile against terrain or something solid it has met in moving from <paramref name="previous"/>
    /// to <paramref name="next"/>: it bounces off, or it ends there. Always returns false: it travels no further this update.
    /// </summary>
    /// <param name="room">The room whose terrain takes the hit.</param>
    /// <param name="previous">Where it stood before the step, which it is put back to.</param>
    /// <param name="next">Where the step took it, into what stopped it.</param>
    /// <param name="hitsTerrain">Whether its hit lands on the terrain it met.</param>
    /// <returns>True while it carries on, as one that bounces does.</returns>
    protected virtual bool StopAgainst(Room room, PixelPosition previous, PixelPosition next, bool hitsTerrain)
    {
        // One that leads with its edge is stopped here only by something solid that is not terrain, which its
        // hit has already been tried against.
        if (hitsTerrain && !LeadsIntoTerrain)
            room.Terrain.TakeHit(Hit, TerrainArea);
        if (_settings.MeetingTerrain == ProjectileTerrain.Bounces)
        {
            bool acrossBlocked = room.Terrain.IsSolidIn(TerrainArea.MovedBy(0, previous.Y.Whole - next.Y.Whole), SlopeTreatment.Wall);
            Velocity = acrossBlocked ? Velocity.WithX(-Velocity.X) : Velocity.WithY(-Velocity.Y);
            Position = previous;
            return false;
        }

        Position = previous;
        FeelTerrain(room);
        OnMetTerrain(room);
        End(room);
        return false;
    }

    /// <summary>
    /// Moves the projectile across by <paramref name="distance"/> a pixel at a time, stopping short of terrain. For a
    /// projectile of its own class that moves itself and meets terrain its own way. Returns whether terrain stopped it.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for leftward.</param>
    /// <returns>True where terrain stopped it.</returns>
    protected virtual bool MoveAcrossMeetingTerrain(Room room, Pixels distance) => MoveMeetingTerrain(room, new PixelOffset(distance, Pixels.Zero));

    /// <summary>
    /// Moves the projectile down by <paramref name="distance"/>, upward when negative, a pixel at a time, stopping short
    /// of terrain. Returns whether terrain stopped it.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for upward.</param>
    /// <returns>True where terrain stopped it.</returns>
    protected virtual bool MoveDownMeetingTerrain(Room room, Pixels distance) => MoveMeetingTerrain(room, new PixelOffset(Pixels.Zero, distance));

    /// <summary>
    /// Whether a solid that stands as part of the room, as a door's cap does, lies in <paramref name="area"/>. Such a
    /// thing is a wall to a shot as the room's blocks are; the launcher's own is none to its shot.
    /// </summary>
    /// <param name="room">The room whose solids are looked through.</param>
    /// <param name="area">Where one is looked for, in room pixels.</param>
    /// <returns>True where there is one.</returns>
    protected virtual bool StandingSolidIn(Room room, PixelRect area) =>
        room.Collision.Overlapping(area, ColliderRole.Solid, except: _launcher).Any(solid => solid.StandsAsTerrain);

    /// <summary>
    /// Moves the projectile along one axis until terrain is in the way, a solid that stands as part of the room
    /// (<see cref="StandingSolidIn"/>), or what is open to the player alone (<see cref="CollisionWorld.OpenToPlayerAloneOver"/>):
    /// a way out of the room, or the block an item holds. A doorway is a wall to every shot, so a shot that meets the
    /// room this way stops at a doorway as at the wall about it, whether its door is shut or open.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="offset">The move, along one axis only: the other part is nothing.</param>
    /// <returns>Whether something stopped it short.</returns>
    protected virtual bool MoveMeetingTerrain(Room room, PixelOffset offset)
    {
        PixelPosition target = Position + offset;
        int across = target.X.Whole - Position.X.Whole, down = target.Y.Whole - Position.Y.Whole;
        for (int moved = 0; moved < Math.Abs(across) + Math.Abs(down); moved++)
        {
            PixelRect ahead = Area.MovedBy(Math.Sign(across), Math.Sign(down));
            if (room.Terrain.IsSolidIn(ahead, SlopeTreatment.Wall) || StandingSolidIn(room, ahead) || room.Collision.OpenToPlayerAloneOver(ahead) is not null)
            {
                // It rests against what stopped it, with nothing left over.
                Position = PixelPosition.FromWhole(Position.X.Whole, Position.Y.Whole);
                return true;
            }

            Position += PixelOffset.FromWhole(Math.Sign(across), Math.Sign(down));
        }

        Position = new PixelPosition(target.X.WithWhole(Position.X.Whole), target.Y.WithWhole(Position.Y.Whole));
        return false;
    }

    /// <summary>Called as the projectile is stopped by terrain or a solid, before it ends.</summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void OnMetTerrain(Room room)
    {
    }

    /// <summary>
    /// Called when what its hit landed on turned it another way (<see cref="ITurnsShots"/>): -1, 0 or 1 across and
    /// down. A shot of the player's weapons is launched anew that way by them; a projectile of its own class that is
    /// no weapon's shot says here what becomes of it.
    /// </summary>
    /// <param name="player">The player whose shot it is.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    protected virtual void OnTurned(Player player, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.Weapons.LaunchAnew(player, this, across, down);
    }

    /// <summary>Called for each target the projectile's hit landed on, with what the hit did.</summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="target">What the hit landed on.</param>
    /// <param name="result">What the target made of it, ignoring it among the answers.</param>
    protected virtual void OnMetTarget(Room room, IHittable target, HitResult result)
    {
    }

    /// <summary>
    /// Ends a projectile that was shot down, once its end has played out: what it drops is rolled and left where it
    /// lies, and it is gone with nothing else left behind. Its drop is a thing of its own among what the room's
    /// enemies launch and leave: it takes a free place while the projectile still holds its own, and where the room
    /// has none free nothing is rolled and nothing is left. A roll of nothing takes that place all the same, for the
    /// pause of a spent drop.
    /// </summary>
    /// <param name="room">The room its drop is left in.</param>
    protected virtual void FinishShotDown(Room room)
    {
        bool holdsPlace = room.Launched.Has(this);
        if (_settings.Drops is { } drops && (!holdsPlace || room.HasFreePlace))
        {
            if (Pickups.Roll(room, drops) is { } drop)
            {
                Pickup left = Pickups.Of(drop, Position);
                if (room.Spawn(left) && room.TellsLooks)
                    left.TellMade(room, null);
            }
            else if (holdsPlace)
                room.HoldFreePlace(Position);
        }

        OnEnded(room);
        Leave(room);
    }

    /// <summary>Ends the projectile where it is, leaving its ending effect, burst and sound if it has them.</summary>
    /// <param name="room">The room it is taken out of and its ending left in.</param>
    protected virtual void End(Room room)
    {
        if (HasEnded)
            return;

        // The player who launched it is told that their shot ends here.
        (_launcher as Player)?.OnShotEnded(this);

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
            room.Session.Sounds.Request(_settings.EndingSound, from: this);
        if (_settings.EndingRumble is { } rumble)
            room.Session.Sounds.RequestRumble(rumble);
    }

    /// <summary>
    /// Has the projectile burst against terrain at <paramref name="at"/> while it goes on itself: the room shakes as
    /// its settings say terrain met shakes it, and what its ending leaves, its effect, its burst and its sound, is
    /// left there, counted with what it leaves as it ends (<see cref="LeftOnEnding"/>). For a projectile whose own
    /// class tries a point besides its middle (<see cref="StrikeTerrainAt"/>).
    /// </summary>
    /// <param name="room">The room it bursts in.</param>
    /// <param name="at">The point that met the terrain.</param>
    protected virtual void BurstAgainstTerrainAt(Room room, PixelPosition at)
    {
        ArgumentNullException.ThrowIfNull(room);
        FeelTerrain(room);
        LeaveEnding(room, at);
    }

    /// <summary>
    /// What meeting terrain does besides the hit, as its settings say: the room shakes as terrain shakes it, and the
    /// sound of meeting terrain is asked for. A projectile of its own class that strikes terrain at a point of its own
    /// (<see cref="StrikeTerrainAt"/>) feels it so here.
    /// </summary>
    /// <param name="room">The room that shakes, and whose session the sound is asked of.</param>
    protected virtual void FeelTerrain(Room room)
    {
        _settings.TerrainShake?.Start(room);
        if (_settings.TerrainSound.Length > 0)
            room.Session.Sounds.Request(_settings.TerrainSound, from: this);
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

    /// <summary>A speed along one axis, gained on in the direction it already has.</summary>
    /// <param name="speed">The speed, in pixels an update; one of nothing stays nothing.</param>
    /// <returns>The speed gained.</returns>
    protected virtual Pixels Faster(Pixels speed)
    {
        Pixels gain = Direction.Contains('_', StringComparison.Ordinal) ? _settings.DiagonalAcceleration ?? _settings.Acceleration : _settings.Acceleration;
        return speed.IsZero ? speed : Limit(speed.IsNegative ? speed - gain : speed + gain);
    }

    /// <summary>A speed along one axis, steered toward where its target lies along that axis.</summary>
    /// <param name="speed">The speed, in pixels an update.</param>
    /// <param name="toTarget">How far off the target is along the axis; less than nothing for left or up, and at nothing the speed is kept.</param>
    /// <returns>The speed after the steering.</returns>
    protected virtual Pixels Toward(Pixels speed, Pixels toTarget) =>
        toTarget.IsZero ? speed : Limit(toTarget.IsNegative ? speed - _settings.Acceleration : speed + _settings.Acceleration);

    /// <summary>A speed along one axis, held to the settings' limit.</summary>
    /// <param name="speed">The speed, in pixels an update, held as fast either way; a limit of nothing holds none.</param>
    /// <returns>The speed, no faster than the limit.</returns>
    protected virtual Pixels Limit(Pixels speed)
    {
        Pixels limit = _settings.SpeedLimit;
        if (limit.IsZero)
            return speed;
        return speed > limit ? limit : speed < -limit ? -limit : speed;
    }

    /// <summary>Where the nearest live enemy is, or null when there is none.</summary>
    /// <param name="room">The room whose enemies are looked through.</param>
    /// <returns>The place; none where no enemy is alive.</returns>
    protected virtual PixelPosition? NearestEnemy(Room room)
    {
        Enemy? nearest = null;
        long best = long.MaxValue;
        foreach (Enemy enemy in room.Enemies)
        {
            if (enemy.IsDead)
                continue;
            long across = enemy.Position.X.Whole - Position.X.Whole, down = enemy.Position.Y.Whole - Position.Y.Whole;
            long distance = across * across + down * down;
            if (distance < best)
            {
                best = distance;
                nearest = enemy;
            }
        }

        return nearest?.Position;
    }
}
