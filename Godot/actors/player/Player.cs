using Engine.Actors.Components;
using Engine.Collision;
using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// The engine's player controller: what a metroidvania's player character is. It owns the player's place and speed,
/// facing and aim, what they are doing, their inventory and weapons, and their hurt and invincible state. It turns
/// input into movement and actions, moves with the room's mover, fires, takes hits, collects, and applies to itself
/// what the room reports. It knows no enemy, room object or item by type. A game's player is this, plus what is its own.
/// </summary>
/// <remarks>
/// The player's place is the middle of their body. Their body is as wide as <see cref="Engine.Values.PlayerValues.HalfWidth"/> to each side, and
/// as tall as the half-height of the form it is in above and below.
/// <para>
/// Nothing here must be answered by a game: where its player does a thing its own way, the member that asks has a plain
/// answer, the one a new game would want, and says what it is. A game's player overrides the ones its own differs from.
/// </para>
/// </remarks>
[ModKind("player")]
[ModOverridable]
public abstract partial class Player : Node2D, IRoomEntity, IHittable, IShotOwner, IHasModCode, INamesModCode, IGivesLight
{
    /// <summary>The pixels the light the player carries reaches, about their place (<see cref="PlayerValues.Light"/>); null while they carry none, or have not the ability it needs.</summary>
    public virtual PixelRect? Lit =>
        Values.Light is { } light && (light.Needs is not { Length: > 0 } needs || Inventory.Can(needs)) ? IGivesLight.Box(Position, light) : null;

    /// <inheritdoc/>
    (ContentLibrary Content, string File)? INamesModCode.CodeFor(string kind) =>
        _room is not null && _values?.States is { } states && states.TryGetValue(kind, out string? file) ? (_room.Content, file) : null;

    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null || _values is null ? null : (_room.Content, _values.Code ?? "");

    /// <summary>The name of the upright form.</summary>
    public const string Standing = "standing";

    /// <summary>The name of the crouched form.</summary>
    public const string Crouching = "crouching";

    /// <summary>The name of the low form.</summary>
    public const string Crawling = "crawling";

    /// <summary>The name of the form a jump takes, for a game whose player is not upright in the air; otherwise the upright form is used.</summary>
    public const string Jumping = "jumping";

    /// <summary>The name of the form a fall takes, for a game whose player is not upright in the air; otherwise the upright form is used.</summary>
    public const string Falling = "falling";

    /// <summary>
    /// The name of the form the body takes while the player aims straight down in the air, for a game whose player is
    /// smaller then; otherwise the form of the jump or the fall is kept.
    /// </summary>
    public const string AimingDown = "aiming_down";

    /// <summary>The data file the player's values are read from (<see cref="Values"/>).</summary>
    [Export(PropertyHint.File)]
    public virtual string DataFile { get; set; } = "";

    /// <summary>What the data file gave the player, read as they first enter a room and again when what is laid over the assets changes; null until then.</summary>
    private PlayerValues? _values;

    /// <summary>The values the player's data file gives them, of the class their game reads (<see cref="NewValues"/>).</summary>
    public virtual PlayerValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read their data file.");

    /// <summary>A set of values of the class the game reads the player's data file as: a game with values of its own makes its own.</summary>
    /// <returns>The values, as the class has them before the file is read.</returns>
    protected virtual PlayerValues NewValues() => new();

    /// <summary>Whether the player has a form named <paramref name="form"/>.</summary>
    /// <param name="form">The form's name, as <see cref="AimingDown"/>.</param>
    /// <returns>Whether they have it.</returns>
    public virtual bool HasForm(string form) => Values.Forms.ContainsKey(form);

    /// <summary>How the player moves in each medium, as their values give them. One of them is named "air".</summary>
    public virtual IReadOnlyList<PlayerMedium> Mediums { get; private set; } = [];

    /// <summary>
    /// The pictures of the player's settling after landing on their feet out of <paramref name="from"/>, by how many
    /// updates each is held: those of their landings. A game whose landings differ by what they end says so here.
    /// </summary>
    /// <param name="from">The state the landing ends.</param>
    /// <returns>How many updates each picture is held, in order; none for no settling.</returns>
    public virtual IReadOnlyList<int> SettlingPicturesAfter(PlayerState from) => Values.LandingPictures;

    /// <summary>
    /// Lands the player on their feet out of <paramref name="from"/>, the state they came down in, and stands them
    /// settling for as long as a landing out of it takes (<see cref="SettlingPicturesAfter"/>). Where the
    /// player holds still landing out of it (<see cref="PlayerDecisions.LandingHoldsStill"/>), they hold still on the first update
    /// they settle, their dash kept; their own speed across is brought to rest as any landing brings it, and they land aiming as
    /// the stance they held in the air as the update began (<see cref="PlayerState.AimHeldInAir"/>), as Redux's landing poses
    /// come of it; otherwise they land aiming as this update's input has them.
    /// </summary>
    /// <param name="from">The state the landing ends.</param>
    /// <returns>The state to go on into, which the player has yet to enter.</returns>
    public virtual StandingState Landed(PlayerState from)
    {
        bool holds = Decides(PlayerDecisions.LandingHoldsStill), still = holds && from.MayLandStill(this);
        if (holds && from.AimHeldInAir is { } aim)
            Aim = aim;
        Land(Velocity.Y);
        return StandingState.Of(this, PictureCount.Begin(this, SettlingPicturesAfter(from)), holdsStill: still);
    }

    /// <summary>
    /// Whether a landing with speed across out of <paramref name="from"/> keeps that speed, running on at it in place
    /// of landing and standing (<see cref="AirStance.FallAndLand"/>). None does, unless the game says so.
    /// </summary>
    /// <param name="from">The state of the air the landing ends.</param>
    /// <returns>Whether the speed is kept.</returns>
    public virtual bool KeepsSpeedLanding(PlayerState from) => false;

    /// <summary>
    /// Whether the way behind held with down turns the player in every stance of a fall, those that read up and down
    /// before the way behind among them (<see cref="FallingState.PassesOverBehind"/>).
    /// </summary>
    /// <remarks>Plainly it does not: such a stance reads up and down first.</remarks>
    public virtual bool TurnsFallingWithDownHeld => false;

    /// <summary>
    /// Whether the player holds an aim that a fall with the arm held out level, or aiming straight down, reads before the way
    /// behind, as it reads up (<see cref="FallingState.PassesOverBehind"/>).
    /// </summary>
    /// <remarks>Plainly none but up and down.</remarks>
    public virtual bool HoldsAimReadBeforeBehindFalling => false;

    /// <summary>
    /// Whether the new way held keeps a standing turn going, the player reversing (<see cref="TurningState.Asked"/>); where it
    /// does not, they are steered from the turn's second update.
    /// </summary>
    /// <remarks>Plainly it does.</remarks>
    public virtual bool TurnIsKeptByTheWayHeld => true;

    /// <summary>
    /// How many updates each picture of <paramref name="turn"/> is held: the player's turn pictures
    /// (<see cref="Engine.Values.PlayerValues.TurnPictures"/>), unless the game's rules of movement in force say otherwise.
    /// </summary>
    /// <param name="turn">The turning state being entered, on the ground or in the air.</param>
    /// <returns>How many updates each picture is held, in order.</returns>
    public virtual int[] TurnPicturesFor(PlayerState turn) => Values.TurnPictures;

    /// <summary>The answer to <paramref name="decision"/> as things stand in the player's room (<see cref="DecisionAnswers"/>).</summary>
    /// <param name="decision">The question, one of <see cref="PlayerDecisions"/> or of the game's own.</param>
    /// <returns>The answer.</returns>
    public virtual bool Decides(Decision decision) => Room.Decisions.To(decision, Room);

    /// <summary>Whether the player may take the low form now.</summary>
    public virtual bool MayCrawl => Values.CanCrawl && HasWhatItNeeds(Values.CrawlNeeds);

    /// <summary>Whether the player may jump while in the low form now.</summary>
    public virtual bool MayJumpWhileCrawling => Values.CanJumpWhileCrawling && HasWhatItNeeds(Values.JumpWhileCrawlingNeeds);

    /// <summary>Whether the player's jumps start with their boosted speeds now.</summary>
    public virtual bool JumpsAreBoosted => Values.JumpBoostNeeds.Length > 0 && Inventory.Can(Values.JumpBoostNeeds);

    /// <summary>The state that crouches the player down: the crouch, by way of the change into it where that takes time.</summary>
    /// <returns>The state.</returns>
    public virtual PlayerState Crouch() => Changing(Crouching, CrouchingState.Of(this), Values.CrouchPictures, fallsInAir: false, attacks: true);

    /// <summary>The state that stands the player up from a crouch.</summary>
    /// <returns>The state.</returns>
    public virtual PlayerState StandUp() => Changing(Standing, StandingState.Of(this), Values.StandPictures, fallsInAir: false, attacks: true);

    /// <summary>The state that puts the player into the low form.</summary>
    /// <returns>The state.</returns>
    public virtual PlayerState TakeLowForm() => Changing(Crawling, CrawlingState.Of(this), Values.CrawlEnterPictures, fallsInAir: true, attacks: false);

    /// <summary>The state that brings the player out of the low form, into a crouch.</summary>
    /// <returns>The state.</returns>
    public virtual PlayerState LeaveLowForm() => Changing(Crouching, CrouchingState.Of(this), Values.CrawlLeavePictures, fallsInAir: true, attacks: false);

    /// <summary>
    /// How many updates longer each picture of the player's timed changes is held where they are now: as many as the
    /// medium they are in holds them (<see cref="PlayerMedium.PictureHold"/>), and in a medium that holds them no
    /// longer, as out of any liquid, as many as whatever clings to the player halves their speed
    /// (<see cref="SpeedHalvings"/>). A change asks as each of its pictures begins (<see cref="PictureCount"/>), and
    /// says whether the picture begins the change: a game whose rule differs between the two says so here. A change
    /// of posture asks for its first picture by the medium at the lowest row of the form it takes, once that form has
    /// been fitted (<see cref="MediumBelow"/>), as the game sizes the change by the pose it takes. The medium is the one
    /// their feet are in as the picture is asked for, after whatever they have moved this update, and not the one
    /// their move of the update went by (<see cref="Medium"/>): the cartridge times its pictures after the move
    /// ($90:E73B, after $90:E94B), so a picture begun on the update the feet cross a liquid's surface is held by the
    /// side they have come to.
    /// </summary>
    /// <param name="asChangeBegins">Whether the picture asked for is the first of a change the player now begins.</param>
    /// <param name="inForm">The form the change begun takes, for the first picture of a change of posture; null otherwise.</param>
    /// <returns>How many updates longer; 0 for no longer.</returns>
    public virtual int PictureHold(bool asChangeBegins, string? inForm = null)
    {
        PlayerMedium medium = inForm is null ? MediumAt(Feet) : MediumBelow(inForm);
        return medium.PictureHold > 0 ? medium.PictureHold : SpeedHalvings;
    }

    /// <summary>
    /// The medium at the lowest row of a body in <paramref name="form"/> about the player's middle where it now is:
    /// what a launch in that form is reckoned by, and a change into it once the form has been fitted.
    /// </summary>
    /// <param name="form">The form's name, which need not be the one the player is in.</param>
    /// <returns>The medium.</returns>
    public virtual PlayerMedium MediumBelow(string form) =>
        MediumAt(new PixelPosition(Position.X, Pixels.FromWhole(Position.Y.Whole + HalfHeightOf(form) - 1)));

    /// <summary>A posture's state, by way of the change into it where that takes time: where the game gives it pictures.</summary>
    /// <param name="form">The form the change takes.</param>
    /// <param name="then">The posture's own state.</param>
    /// <param name="pictures">How many updates each picture of the change is held; none for a posture taken at once.</param>
    /// <param name="fallsInAir">Whether a change made in the air goes on rising and falling.</param>
    /// <param name="attacks">Whether the player can attack through the change.</param>
    /// <returns>The change into the posture, or the posture's own state where it takes no time.</returns>
    protected virtual PlayerState Changing(string form, PlayerState then, IReadOnlyList<int> pictures, bool fallsInAir, bool attacks) =>
        pictures.Count > 0 ? ChangingPostureState.Of(this, form, then, pictures, fallsInAir, attacks) : then;

    /// <summary>Whether the player has the ability a mechanic needs; one that needs none is always had.</summary>
    /// <param name="ability">The ability, by its name; empty for a mechanic that needs none.</param>
    /// <returns>Whether they have it.</returns>
    protected virtual bool HasWhatItNeeds(string ability) => ability.Length == 0 || Inventory.Can(ability);

    /// <summary>The room the player is in, or was last in; null until they have entered one.</summary>
    private Room? _room;

    /// <summary>What holds the state the player is in; null until they have entered a room.</summary>
    private StateMachine<Player>? _states;

    /// <summary>What they move through terrain with, their scene's or one made for them; null until they have entered a room.</summary>
    private Collider? _body;

    /// <summary>What hits land on, their scene's or one made for them; null until they have entered a room.</summary>
    private Collider? _hurtbox;

    /// <summary>The input of the update being played, or of the last one played.</summary>
    private GameInput _input = GameInput.None;

    /// <summary>The updates left for which the player cannot be hurt.</summary>
    private Countdown _invincible = Countdown.Over;

    /// <summary>Whether that count is to be given an update more once the next update has counted it down (<see cref="HoldInvincibleAnUpdate"/>).</summary>
    private bool _invincibleHeld;

    /// <summary>The medium settled for this update; null when it is to be asked for afresh (<see cref="Medium"/>).</summary>
    private PlayerMedium? _medium;

    /// <summary>The ongoing damage added this update by what touches the player, in hundredths of a point (<see cref="AddOngoingDamage"/>).</summary>
    private int _addedOngoing;

    /// <summary>The ongoing damage gathered while the state the player is in holds it (<see cref="PlayerState.HoldsOngoingDamage"/>), in hundredths of a point.</summary>
    private int _heldOngoing;

    /// <summary>Whether the player has been set up from their values, which is done once, in the first room they enter.</summary>
    private bool _valuesLoaded;

    /// <summary>How the game reads the player's speed against its limits; null until they have entered a room.</summary>
    private ISpeedReadings? _readings;

    /// <summary>How the game reads which blocks the player's body is in; null until they have entered a room.</summary>
    private IBodyReadings? _bodyReadings;

    /// <summary>How the game reads the player's speed, once they have entered a room.</summary>
    protected virtual ISpeedReadings Readings => _readings ?? throw new InvalidOperationException("The player is not in a room.");

    /// <summary>For each source of ongoing damage, by its name, the abilities any one of which cancels it.</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> _ongoingCancelledBy = new(StringComparer.Ordinal);

    /// <summary>The body powers the game gave the player, active or not (<see cref="AddBodyPower"/>).</summary>
    private readonly List<BodyPower> _bodyPowers = [];

    /// <summary>Where the player is, exactly.</summary>
    public virtual new PixelPosition Position { get; set; }

    /// <summary>
    /// The player's speed, apart from any dash: across, less than nothing leftward; down, less than nothing upward.
    /// Setting it changes the speed and nothing else: their course up or down is as it was. What gives the player a
    /// speed up or down of its own gives it with its course (<see cref="BeGivenSpeed"/>).
    /// </summary>
    public virtual PixelVelocity Velocity
    {
        get => _velocity;
        set => _velocity = value;
    }

    /// <summary>What <see cref="Velocity"/> says.</summary>
    private PixelVelocity _velocity;

    /// <summary>
    /// Gives the player <paramref name="speed"/> outright, as what throws them about or takes hold of them does, and
    /// settles their course up or down by it. An upward speed is a rise. A speed up or down left as it was keeps the
    /// course it had: a rise that gravity has brought to rest, or past it, is still a rise until the state the player
    /// is in turns it into a fall. Any other ends a rise or a drift, and leaves a fall a fall.
    /// </summary>
    /// <param name="speed">Their speed across and down, in pixels an update.</param>
    public virtual void BeGivenSpeed(PixelVelocity speed)
    {
        if (speed.Y.IsNegative)
            Course = Course is Course.Falling or Course.RisingOutOfAFall ? Course.RisingOutOfAFall : Course.Rising;
        else if (speed.Y != _velocity.Y)
            Course = Course is Course.Falling or Course.RisingOutOfAFall ? Course.Falling : Course.AtRest;
        Velocity = speed;
    }

    /// <summary>
    /// Whether the player is on the way up. Gravity slowing a rise to rest, or past it, does not end it: the state
    /// the player is in does, at the top (<see cref="TurnAtTop"/>), and so does anything that stops them.
    /// </summary>
    public virtual bool IsRising => Course is Course.Rising or Course.RisingOutOfAFall;

    /// <summary>The player's course up or down: at rest, rising, adrift or falling. It is one thing at a time, and is kept apart from the speed.</summary>
    public virtual Course Course { get; private set; }

    /// <summary>Ends a fall, whatever else the player's course is: a rise goes on as a rise.</summary>
    protected virtual void EndFall() =>
        Course = Course switch { Course.Falling => Course.AtRest, Course.RisingOutOfAFall => Course.Rising, _ => Course };

    /// <summary>
    /// Whether the player is adrift: left in the air neither rising nor falling, by something that put them there
    /// without starting a fall. Gravity draws an adrift player down as it wears a rise away, with no fastest fall,
    /// and there is no top for a state to turn into a fall: they are adrift until they land, or until something gives
    /// them a rise, a fall or a speed up or down of its own.
    /// </summary>
    public virtual bool IsAdrift => Course == Course.Adrift;

    /// <summary>
    /// Whether the player is on the way down, at rest too: from a fall from rest (<see cref="FallFromRest"/>) until
    /// they land, are pressed onto the ground, drift or rise. Being on the way down is kept apart from the speed: one
    /// falling from rest is pulled by sand as one who moves, and is not held at its surface as one who stands still.
    /// </summary>
    public virtual bool IsFalling => Course is Course.Falling or Course.RisingOutOfAFall;

    /// <summary>Leaves the player adrift, at rest up and down.</summary>
    public virtual void Drift()
    {
        _velocity = _velocity.WithY(Pixels.Zero);
        Course = Course.Adrift;
    }

    /// <summary>Whether gravity has slowed the player's rise past rest, so that it is due to become a fall.</summary>
    public virtual bool IsPastTop => IsRising && _velocity.Y > Pixels.Zero;

    /// <summary>Starts the player rising at <paramref name="speed"/>.</summary>
    /// <param name="speed">The speed upward, in pixels an update.</param>
    public virtual void Rise(Pixels speed)
    {
        _velocity = _velocity.WithY(-speed);
        Course = Course.Rising;
    }

    /// <summary>
    /// Turns the player's way up or down to down with their speed as it stands, as a game that keeps the way and the speed
    /// apart turns the way alone: a rise becomes a fall as fast, and a speed a rise has been slowed past rest to, or one left
    /// at rest, is turned about with it, as the cartridge's turn of its way alone does ($A0:FF20).
    /// </summary>
    public virtual void TurnWayDown()
    {
        if (Course != Course.Falling)
            _velocity = _velocity.WithY(-_velocity.Y);
        Course = Course.Falling;
    }

    /// <summary>Turns the player's way up or down to down, the size of their speed kept: a rise becomes a fall as fast.</summary>
    public virtual void HeadDown()
    {
        _velocity = _velocity.WithY(_velocity.Y.Abs());
        Course = Course.Falling;
    }

    /// <summary>
    /// Stops the player's speed up and down and leaves them heading as they were: a rise stopped so, by sand, is still
    /// a rise.
    /// </summary>
    protected virtual void StopUpAndDown() => _velocity = _velocity.WithY(Pixels.Zero);

    /// <summary>Puts the player at rest up and down, about to fall.</summary>
    public virtual void FallFromRest()
    {
        _velocity = _velocity.WithY(Pixels.Zero);
        Course = Course.Falling;
    }

    /// <summary>
    /// The speed the player came down onto their feet at on this update, as gravity left it; none when they did not,
    /// or came down in some other way.
    /// </summary>
    public virtual Pixels LandingSpeed { get; private set; }

    /// <summary>The course the player was on as they came down this update, at <see cref="LandingSpeed"/>; at rest when they did not.</summary>
    private Course _courseLanded;

    /// <summary>
    /// The speed this update's landing came down at, kept past its settling for the change of state that answers it; none
    /// when they did not land on this update.
    /// </summary>
    private Pixels _landedThisUpdate;

    /// <summary>
    /// Whether the player's speed up or down reads as at least <paramref name="whole"/> whole pixels an update, as
    /// the game reads speeds on the course they are on (<see cref="ISpeedReadings.ReachesWhole"/>). What asks how fast they rise or fall asks this.
    /// </summary>
    /// <param name="whole">The whole pixels an update it must read as.</param>
    /// <returns>Whether it does.</returns>
    public virtual bool MovesUpOrDownAtLeast(int whole) => Readings.ReachesWhole(_velocity.Y, Course, whole);

    /// <summary>Whether the speed the player came down at this update reads as at least <paramref name="whole"/> whole pixels an update, read the same way, on the course they came down on.</summary>
    /// <param name="whole">The whole pixels an update it must read as.</param>
    /// <returns>Whether it does.</returns>
    public virtual bool LandedAtLeast(int whole) => Readings.ReachesWhole(LandingSpeed, _courseLanded, whole);

    /// <summary>
    /// Lands the player on their feet at <paramref name="speed"/>: they are at rest up and down and across, steered,
    /// and a jump already held may count as pressed afresh on the next update. A dash is left as it is. The rest
    /// across is the landing's own: where something interrupts the player on the same update, and they are put in
    /// its state and not the landing's, it is not taken (<see cref="LeaveLandingUntaken"/>).
    /// With <paramref name="keepsSpeedAcross"/> the speed across is kept, the landing bringing only the fall to rest.
    /// </summary>
    /// <param name="speed">The speed they came down at, downward, in pixels an update.</param>
    /// <param name="keepsSpeedAcross">Whether they run on at the speed they have across.</param>
    public virtual void Land(Pixels speed, bool keepsSpeedAcross = false)
    {
        LandingSpeed = speed;
        _courseLanded = Course;
        _cameDown = true;
        FallFromRest();
        if (keepsSpeedAcross)
            EndFall();
        else
            ComeToRestLanded();
        _landingArmsJump = true;
    }

    /// <summary>
    /// Brings the player's own speed across to rest as a landing does, and notes what it was: the rest is the
    /// landing's own, and is not taken where something interrupts the player on the same update
    /// (<see cref="LeaveLandingUntaken"/>). A state that lands the player in a way of its own, as the low form
    /// does, comes to rest by this.
    /// </summary>
    public virtual void ComeToRestLanded()
    {
        EndFall();
        _restedByLanding = (Velocity.X, Steering);
        ComeToRest();
    }

    /// <summary>
    /// The speed across and the steering a landing brought to rest on this update; none when the player's move
    /// landed them nowhere.
    /// </summary>
    private (Pixels Across, Steering Steering)? _restedByLanding;

    /// <summary>
    /// Leaves this update's landing untaken, an interruption having taken the player in its place: their speed
    /// across and their steering are as their move left them, for the interruption's state to make of what it will.
    /// </summary>
    internal virtual void LeaveLandingUntaken()
    {
        LeaveLandingsJumpUntaken();
        if (_restedByLanding is not { } before)
            return;
        Velocity = Velocity.WithX(before.Across);
        Steering = before.Steering;
        _restedByLanding = null;
    }

    /// <summary>
    /// Leaves the chance of a jump that this update's landing gave untaken, something outranking the landing: a jump
    /// held through it does not count as pressed afresh, and how long it has been held goes on counting, as the
    /// landing's pictures, which alone look for one, never begin.
    /// </summary>
    internal virtual void LeaveLandingsJumpUntaken() => _landingArmsJump = false;

    /// <summary>Turns a rise that gravity has slowed past rest into a fall from rest. Returns whether it did.</summary>
    /// <returns>Whether it did.</returns>
    public virtual bool TurnAtTop()
    {
        if (!IsPastTop)
            return false;
        FallFromRest();
        return true;
    }

    /// <summary>How the player's own speed across stands to the way they face.</summary>
    public virtual Steering Steering { get; set; }

    /// <summary>The way a steered speed carries the player: the way they face, or against it while they are reversing.</summary>
    public virtual Facing Travel => Steering == Steering.Reversing ? Facing.Opposite() : Facing;

    /// <summary>
    /// The way the view leads: the way the player faces, unless they are being carried the other way, by a hit's
    /// throw for as long as it has time to run (whatever state they are thrown in, and not on the update after it,
    /// when a knockback sets them down) or by the speed a turn has not yet spent. A game with other ways of going
    /// backward says so here.
    /// </summary>
    public virtual Facing ViewFacing => Thrown is not null || Steering == Steering.Reversing ? Facing.Opposite() : Facing;

    /// <summary>The speed a dash is adding across, in the way the player is going.</summary>
    public virtual Pixels DashSpeed { get; private set; }

    /// <summary>Whether the player has built momentum by dashing, which keeps their dash speed until it is lost.</summary>
    public virtual bool HasMomentum { get; internal set; }

    /// <summary>The way the player faces.</summary>
    public virtual Facing Facing { get; set; } = Facing.Right;

    /// <summary>The action that asks to go the way the player faces: right or left.</summary>
    public virtual GameAction ActionAhead => Facing == Facing.Right ? GameAction.Right : GameAction.Left;

    /// <summary>The action that asks to go the way behind the player: left or right.</summary>
    public virtual GameAction ActionBehind => Facing == Facing.Right ? GameAction.Left : GameAction.Right;

    /// <summary>Where the player's weapon points.</summary>
    public virtual Aim Aim { get; set; }

    /// <summary>
    /// The aim the player held as this update began, before its input asked for another: what reads the pose they
    /// moved in on this update reads this, as a block that their movement reaches does: their input's change of it
    /// comes after the move.
    /// </summary>
    public virtual Aim AimAsUpdateBegan { get; private set; }

    /// <summary>The form the player's body is in, by name.</summary>
    public virtual string Form { get; private set; } = Standing;

    /// <summary>How far the body reaches above and below its middle right now, in pixels.</summary>
    public virtual int HalfHeight => HalfHeightOf(Form);

    /// <summary>What the player carries.</summary>
    public virtual Inventory Inventory { get; } = new();

    /// <summary>The player's weapons.</summary>
    public virtual Weapons Weapons => _weapons ??= new Weapons(MakeShotPools());

    /// <summary>The player's weapons, once they are first asked for.</summary>
    private Weapons? _weapons;

    /// <summary>
    /// What counts the shots out of each pool the player's weapons share: plainly a count (<see cref="ShotPools"/>).
    /// A game whose count goes another way gives its own. Asked once, as the weapons are first wanted.
    /// </summary>
    /// <returns>The count.</returns>
    protected virtual ShotPools MakeShotPools() => new();

    /// <summary>The player's body powers.</summary>
    public virtual IReadOnlyList<BodyPower> BodyPowers => _bodyPowers;

    /// <summary>The room the player is in.</summary>
    public virtual Room Room => _room ?? throw new InvalidOperationException("The player is not in a room.");

    /// <summary>What the settings a player reads are read from (<see cref="ConfigurationAttribute"/>): the configuration of the game they are in.</summary>
    protected virtual IConfiguration Configuration => Room.Configuration;

    /// <summary>
    /// FLASHING (#5082): what is drawn on some updates and not on others, as the player after a hit, is drawn so. Off, it is
    /// drawn on them all. Only what is seen changes.
    /// </summary>
    [Configuration("Graphics:Flashing", Key = "DisplaySettings:Flashing", Default = true)]
    internal virtual partial bool Flashing { get; }

    /// <summary>The input of the update being played.</summary>
    public virtual GameInput Input => _input;

    /// <summary>
    /// The input of the update before this one on which the player was to be seen in play: an update of their room's,
    /// whether or not they were played in it, or one of whatever shows them between rooms and says so
    /// (<see cref="SeeInput"/>): on one they were played in, the input as they were played with it, and otherwise as it
    /// was given. What takes a press made an update too soon reads it here.
    /// </summary>
    public virtual GameInput InputBefore { get; private set; } = GameInput.None;

    /// <summary>Whether <paramref name="input"/> holds a shot of any kind. Plainly the attack; a game with more than one intent that fires says which.</summary>
    /// <param name="input">What the player is told on an update.</param>
    /// <returns>Whether one is held.</returns>
    public virtual bool IsShotHeld(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.IsHeld(GameAction.Attack);
    }

    /// <summary>Whether a shot of any kind was pressed afresh in <paramref name="input"/>.</summary>
    /// <param name="input">What the player is told on an update.</param>
    /// <returns>Whether one was pressed.</returns>
    public virtual bool IsShotPressed(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.WasPressed(GameAction.Attack);
    }

    /// <summary>Whether a shot pressed on the update before, too soon for it, is asked for on this one. Plainly as <see cref="InputBefore"/> has it.</summary>
    /// <param name="input">What the player is told on this update.</param>
    /// <returns>Whether one is.</returns>
    public virtual bool IsShotKept(GameInput input) => IsShotPressed(InputBefore);

    /// <summary>
    /// Takes <paramref name="input"/> as the input of an update the player was to be seen in play on, once whatever
    /// of that update reads the one before has read it. The room does this on each of its updates; a mode that shows
    /// the player without playing them does on each of its own.
    /// </summary>
    /// <param name="input">The input as it was given; one the player was played with is kept as it was played.</param>
    public virtual void SeeInput(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        InputBefore = _playedNow ? _input : input;
        _playedNow = false;
    }

    /// <summary>
    /// Whether the player has been played on this update (<see cref="BeginUpdate"/>), so that the input they were played
    /// with, as the control scheme settled it (<see cref="Input.ControlScheme.Settle"/>), is the one a later update reads as
    /// the one before: a press of a scheme's own button that play reads as the attack is a press of the attack there too
    /// (#5244).
    /// </summary>
    private bool _playedNow;

    /// <summary>What the player is doing.</summary>
    public virtual PlayerState State => (PlayerState)States.Current;

    /// <summary>The state the one the player is in covers, kept beneath it as it was (<see cref="CoverWith"/>); null when it covers none.</summary>
    public virtual PlayerState? Covered => (PlayerState?)States.Covered;

    /// <summary>Whether the player is dying: their energy is gone, nothing saved them, and the game plays their death.</summary>
    public virtual bool IsDying => State is DyingState;

    /// <summary>Whether something holds the player as they were (<see cref="HeldState"/>).</summary>
    public virtual bool IsHeld => State is HeldState;

    /// <summary>The state the player plays: the one they were held in while something holds them, their own otherwise.</summary>
    public virtual PlayerState StatePlayed => State is HeldState held ? held.Was : State;

    /// <summary>Whether a station has hold of the player (<see cref="UsingStationState"/>).</summary>
    public virtual bool IsUsingStation => State is UsingStationState;

    /// <summary>Whether the player cannot be hurt just now, having just been hurt.</summary>
    public virtual bool IsInvincible => _invincible.IsRunning;

    /// <summary>The collider the player moves through terrain with.</summary>
    public virtual Collider Body => _body ?? throw new InvalidOperationException("The player is not in a room.");

    /// <summary>The collider the player is hit on.</summary>
    public virtual Collider Hurtbox => _hurtbox ?? throw new InvalidOperationException("The player is not in a room.");

    /// <summary>The pixels the player's body covers, in the room.</summary>
    public virtual PixelRect BodyRect => Body.RoomRect;

    /// <summary>The middle of the player's feet: the lowest row of their body.</summary>
    public virtual PixelPosition Feet => new(Position.X, Pixels.FromWhole(Position.Y.Whole + HalfHeight - 1));

    /// <summary>The middle of the top of the player's body.</summary>
    public virtual PixelPosition Head => new(Position.X, Pixels.FromWhole(Position.Y.Whole - HalfHeight));

    /// <summary>
    /// Which way the player is steering: -1 left, 1 right, 0 neither. Left and right held together are no direction of
    /// their own: they are read as neither, or, where the game reads them as one way
    /// (<see cref="PlayerDecisions.BothAcrossReadAsOneWay"/>), as the state the player is in reads them
    /// (<see cref="PlayerState.ReadsBothAcross"/>), one way, the other, or neither. The way behind the player held by itself steers them that way unless the state
    /// they are in passes over it (<see cref="PlayerState.PassesOverBehind"/>).
    /// </summary>
    public virtual int Intent
    {
        get
        {
            bool right = _input.IsHeld(GameAction.Right), left = _input.IsHeld(GameAction.Left);
            if (right == left)
                return right && Decides(PlayerDecisions.BothAcrossReadAsOneWay) ? State.ReadsBothAcross(this) : 0;
            bool behind = right != (Facing == Facing.Right);
            return behind && State.PassesOverBehind(this) ? 0 : right ? 1 : -1;
        }
    }

    /// <summary>
    /// Which way the player asks to face without moving (#4814): -1 left, 1 right, 0 neither. It is asked by
    /// <see cref="GameAction.FaceLeft"/> or <see cref="GameAction.FaceRight"/> held alone, with no way across held; both
    /// held ask neither.
    /// </summary>
    public virtual int FaceAsked
    {
        get
        {
            if (_input.IsHeld(GameAction.Left) || _input.IsHeld(GameAction.Right))
                return 0;
            bool right = _input.IsHeld(GameAction.FaceRight), left = _input.IsHeld(GameAction.FaceLeft);
            return right == left ? 0 : right ? 1 : -1;
        }
    }

    /// <summary>Whether the player asks to face the way behind them without moving (<see cref="FaceAsked"/>).</summary>
    public virtual bool AsksToFaceBehind => FaceAsked != 0 && (FaceAsked > 0) != (Facing == Facing.Right);

    /// <summary>
    /// How the player's body meets terrain: stopped by terrain and solids, held up by sloped ground under its middle
    /// column where the slope's tile says it holds things so, and climbing such ground as steeply as the player can,
    /// on the ground and in the air alike. Every move and test of the player's body uses it. The game's definition may
    /// say more of how its player's body is moved (<see cref="Core.GameDefinition.BodyMoves"/>).
    /// </summary>
    public virtual MoveOptions BodyMoves =>
        Room.Definition.BodyMoves(
            Room.Session, MoveOptions.Plain with { Slopes = SlopeTreatment.ClimbUnderMiddle, ClimbPerPixel = Values.ClimbPerPixel });

    /// <summary>
    /// The stretches of the room that moves of the player's body reached on this update, made or only tried: for each
    /// move tried only where it ends, the part of the body's leading edge there that came before whatever stopped it
    /// (<see cref="MoveResult.Reached"/>).
    /// </summary>
    private readonly List<PixelRect> _reached = [];

    /// <summary>
    /// Whether a move of the player's body reached a block that stops speed up and down on this update
    /// (<see cref="BlockType.StopsVerticalSpeed"/>): gravity then adds nothing to their speed for the rest of the
    /// update, until their next sets it again.
    /// </summary>
    private bool _gravityStopped;

    /// <summary>
    /// Moves the player's body across through the room's mover. Every move of the player's body is made by this or
    /// by <see cref="MoveBodyDown"/>, or tried by <see cref="TryBodyAcross"/> or <see cref="TryBodyDown"/>, whoever
    /// moves it, so that what the move reached is known (<see cref="Reaches"/>).
    /// </summary>
    /// <param name="distance">How far, leftward when less than nothing.</param>
    /// <param name="options">How the body meets terrain and solids, as <see cref="BodyMoves"/>.</param>
    /// <param name="triedAs">The distance the move is tried as, where slopes let it go less far than it is tried; null for the same.</param>
    /// <param name="stillToward">The way a move of no distance feels for solids; null for one that feels for none.</param>
    /// <param name="clearsWay">Whether an active body power first clears the way, as every move of the player's own across does.</param>
    /// <param name="feltToward">The way solids are felt for, where that is not the move's own; null for the move's own.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveBodyAcross(
        Pixels distance, MoveOptions options, Pixels? triedAs = null, Facing? stillToward = null, bool clearsWay = false, Facing? feltToward = null)
    {
        if (clearsWay)
            ClearWay(distance, Pixels.Zero);
        return Noted(Room.Mover.MoveAcross(Body, distance, Tied(options), triedAs, stillToward, feltToward));
    }

    /// <summary>Moves the player's body down through the room's mover, upward when the distance is negative (<see cref="MoveBodyAcross"/>).</summary>
    /// <param name="distance">How far, upward when less than nothing.</param>
    /// <param name="options">How the body meets terrain and solids, as <see cref="BodyMoves"/>.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveBodyDown(Pixels distance, MoveOptions options) => Noted(Room.Mover.MoveDown(Body, distance, Tied(options)));

    /// <summary>
    /// Whether something of the game's keeps the player in the state they are in on this update, whatever their
    /// movement met or their input asked: only the state's own end still takes them out of it. Asked once they have
    /// moved.
    /// </summary>
    /// <remarks>Plainly nothing does.</remarks>
    protected internal virtual bool StaysInStateThisUpdate => false;

    /// <summary>
    /// How the view follows the player slowly on this update, when it does: as the state they are in says
    /// (<see cref="PlayerState.ViewFollowsSlowly"/>), and as a game's player says beside it, for something of theirs
    /// that moves them whatever their state.
    /// </summary>
    public virtual SlowFollowing? ViewFollowsSlowly => State.ViewFollowsSlowly(this);

    /// <summary>Tries a move of the player's body across without making it; what it reached counts as a made move's does.</summary>
    /// <param name="distance">How far the move would go, leftward when less than nothing.</param>
    /// <param name="options">How the body meets terrain and solids.</param>
    /// <param name="clearsWay">
    /// Whether an active body power first clears the way, as a move of the player's own across does: what it breaks
    /// is broken, and stops the try no more.
    /// </param>
    /// <returns>How the move would have gone, and where it would have left the player.</returns>
    public virtual (MoveResult Tried, PixelPosition LeftAt) TryBodyAcross(Pixels distance, MoveOptions options, bool clearsWay = false)
    {
        if (clearsWay)
            ClearWay(distance, Pixels.Zero);

        // Falling, a try across meets a block that stops outright the bearer of an active body power as something solid
        // right beside them, as the surface of quicksand may. Their move across is not stopped so.
        if (IsFalling && IsStoppedOutrightAcross(distance))
            return (Noted(new MoveResult(Pixels.Zero, true, true, null)), Position);

        return (Noted(Room.Mover.TryAcross(Body, distance, Tied(options), out PixelPosition rest)), rest);
    }

    /// <summary>
    /// Whether the stretch a move across by <paramref name="distance"/> would carry the player's leading edge through
    /// holds a block that stops outright the bearer of a body power they have active (<see cref="BlockType.StopsBodyPowers"/>).
    /// </summary>
    /// <param name="distance">The move, leftward when less than nothing; one of nothing reaches no block.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool IsStoppedOutrightAcross(Pixels distance)
    {
        if (distance.IsZero || !_bodyPowers.Any(power => power.IsActive))
            return false;
        PixelRect body = BodyRect;
        int reach = Math.Abs((Position.X + distance).Whole - Position.X.Whole);
        PixelRect stretch = distance.IsNegative
            ? new PixelRect(body.Left - reach, body.Top, reach, body.Height)
            : new PixelRect(body.Right, body.Top, reach, body.Height);
        return Room.Terrain.BlocksIn(stretch).Any(block => _bodyPowers.Any(power => power.IsActive && block.Type.StopsBodyPowers.Contains(power.Name)));
    }

    /// <summary>Tries a move of the player's body down without making it; what it reached counts as a made move's does.</summary>
    /// <param name="distance">How far the move would go, upward when less than nothing.</param>
    /// <param name="options">How the body meets terrain and solids.</param>
    /// <param name="shapedAs">The rectangle the body is taken to have for the try, about the player's place; null for its own.</param>
    /// <param name="stillUp">Whether a try of no distance is tried upward; otherwise downward.</param>
    /// <returns>How the move would have gone, and where it would have left the player.</returns>
    public virtual (MoveResult Tried, PixelPosition LeftAt) TryBodyDown(Pixels distance, MoveOptions options, PixelRect? shapedAs = null, bool stillUp = false)
    {
        // A try of the body they have, while they fall, goes nowhere into a block that stops outright the bearer of an
        // active body power, down or up, whichever way the try goes. At rest or on the way up the try goes on.
        if (shapedAs is null && !distance.IsZero && IsFalling && IsStoppedOutrightBelow(distance))
            return (Noted(new MoveResult(Pixels.Zero, true, true, null)), Position);

        return (Noted(Room.Mover.TryDown(Body, distance, Tied(options), out PixelPosition rest, shapedAs, stillUp)), rest);
    }

    /// <summary>
    /// Where the player's body met blocks on this update: the tile of terrain that stopped each move of the body, made
    /// or only tried, and wherever a state that moves the body a way of its own said it met them (<see cref="MeetBlocksAt"/>).
    /// </summary>
    private readonly List<PixelRect> _met = [];

    /// <summary>
    /// Says that the player's body met whatever block lies at <paramref name="point"/> on this update: for a state
    /// that moves the body a way of its own, not through the room's mover, and feels for blocks point by point as a
    /// swing on a line does. A block there that acts on contact acts as one that stopped a move of the body does.
    /// </summary>
    /// <param name="point">The point, in the room, by its whole pixel.</param>
    public virtual void MeetBlocksAt(PixelPosition point) => _met.Add(new PixelRect(point.X.Whole, point.Y.Whole, 1, 1));

    /// <summary>
    /// Notes what a move of the body reached, and the tile that stopped it. A move reaching a block that stops speed up
    /// and down (<see cref="BlockType.StopsVerticalSpeed"/>), made or only tried and whichever way it went, stops the
    /// player's speed up and down there and then, at each such block it reaches, and leaves them heading as they were:
    /// a move across made before the move down leaves that one only
    /// the pull of the blocks. It stops the update's gravity with it (<see cref="Fall"/>), so that a speed stopped
    /// before the move down is still at rest after it.
    /// </summary>
    /// <param name="result">What the mover reported of the move.</param>
    /// <returns>The same report.</returns>
    protected virtual MoveResult Noted(MoveResult result)
    {
        if (result.Reached is { IsEmpty: false } reached)
        {
            _reached.Add(reached);
            if (Room.Terrain.BlocksIn(reached).Any(block => block.Type.StopsVerticalSpeed && ActsNow(block)))
            {
                StopUpAndDown();
                _gravityStopped = true;
            }
        }
        if (result.StoppedByTile is { } tile)
            _met.Add(tile);
        return result;
    }

    /// <summary>
    /// The blocks the player is in, for what a block does to whoever is in it: those down the middle column of their
    /// body at their feet, their middle and their head, whichever of the three the game counts for a body lying as
    /// theirs does (<see cref="IBodyReadings"/>). A block beside that column, or one the body only lies against, is
    /// not one they are in; nor is a solid block, whatever of the body lies in it: only a block that is not solid acts
    /// on who is in it, and a solid one, a spike's included, acts on whoever meets it
    /// of the room's object places for one turn at each of the three it is found at, and is not one they are in there
    /// when none is free.
    /// </summary>
    /// <returns>The blocks, each once.</returns>
    protected virtual List<Block> BlocksStoodIn()
    {
        IBodyReadings readings = _bodyReadings ?? throw new InvalidOperationException("The player is not in a room.");
        PixelRect body = BodyRect;
        int x = Position.X.Whole;
        var blocks = new List<Block>();
        foreach (int y in readings.HeightsStoodAt(body.Bottom - 1, Position.Y.Whole, body.Top, Room.Terrain.TileSize))
        {
            foreach (Block block in Room.Terrain.BlocksIn(new PixelRect(x, y, 1, 1)))
            {
                if (block.Type.Solid || (block.Type.ActsByRoomObject && !Room.ObjectPlaces.TakeForOneTurn()))
                    continue;
                if (!blocks.Contains(block))
                    blocks.Add(block);
            }
        }

        return blocks;
    }

    /// <summary>
    /// The blocks the player's body met on this update: of each move stopped by terrain, the first tile its leading
    /// edge was stopped by, and what a state said it met. A solid block that acts on contact, as a spike does, acts on
    /// a player who met it so, and on no one who only lies against it.
    /// </summary>
    /// <returns>The blocks, each once.</returns>
    protected virtual List<Block> BlocksMet()
    {
        var blocks = new List<Block>();
        foreach (PixelRect tile in _met)
        {
            foreach (Block block in Room.Terrain.BlocksIn(tile))
            {
                if (!blocks.Contains(block))
                    blocks.Add(block);
            }
        }

        return blocks;
    }

    /// <summary>
    /// Whether the player reaches into <paramref name="area"/>: their body lies in it, or a move of their body on this
    /// update was tried into it, though something beside it stopped them short of it. What is taken by being touched
    /// is touched so: a thing standing on a block is touched by a player who runs against that block.
    /// </summary>
    /// <param name="area">What may be touched, in room pixels.</param>
    /// <returns>Whether they do.</returns>
    public virtual bool Reaches(PixelRect area) => BodyRect.Overlaps(area) || MovesReached(area);

    /// <summary>
    /// Whether a move of the player's body on this update, made or only tried, was tried into <paramref name="area"/>:
    /// whether the body's leading edge, where the move was tried, lay in it before anything stopped the move. A body
    /// that only lies in the area, having moved no edge into it on this update, has not.
    /// </summary>
    /// <param name="area">The area, in room pixels.</param>
    /// <returns>Whether one was.</returns>
    public virtual bool MovesReached(PixelRect area) => _reached.Exists(reached => reached.Overlaps(area));

    /// <summary>Whether the player stands on terrain or a solid.</summary>
    public virtual bool IsOnGround => Room.Mover.IsOnGround(Body, BodyMoves) || StandsInBlockThatHoldsUp();

    /// <summary>
    /// Whether the player stands on terrain or a solid by the shape of the form they are in, where they are: for a
    /// form just taken, whose shape the body has only from their next update on, and whose fitting has already put
    /// them where it stands.
    /// </summary>
    public virtual bool IsOnGroundInForm =>
        !Room.Mover.IsFree(BodyRectFor(Form).At(Position).MovedBy(0, 1), this, BodyMoves) || StandsInBlockThatHoldsUp();

    /// <summary>
    /// Whether the player's feet are in something that holds them up without being solid, as the surface of quicksand
    /// does. A fall asks this once it has moved: with the feet left in such a thing it has landed.
    /// </summary>
    internal virtual bool IsHeldUpWhereTheyStand => StandsInBlockThatHoldsUp();

    /// <summary>Whether the player's feet are in a block that pulls down and yet holds up what stands in it, as quicksand does.</summary>
    /// <returns>Whether they are.</returns>
    protected virtual bool StandsInBlockThatHoldsUp() =>
        Room.Terrain.BlocksIn(FeetRect).Any(block => block.Type.Contact == BlockContact.PullsDown && block.Type.HoldsUp && ActsNow(block));

    /// <summary>
    /// Whether <paramref name="block"/> acts on the player on this update: one that acts by a room object
    /// (<see cref="BlockType.ActsByRoomObject"/>) does not while every one of the room's object places is held and it
    /// took none for them as the update began (<see cref="BlocksStoodIn"/>): with no place free, there is no object to
    /// act.
    /// </summary>
    /// <param name="block">A block the player is in, meets or stands on.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool ActsNow(Block block) => !block.Type.ActsByRoomObject || !Room.ObjectPlaces.IsFull || _stoodIn.Contains(block);

    /// <summary>The bottom row of the player's body.</summary>
    protected virtual PixelRect FeetRect => new(BodyRect.Left, BodyRect.Bottom - 1, BodyRect.Width, 1);

    /// <summary>
    /// The medium the player is moving in: the liquid their feet are in, when it hinders them and they have a medium
    /// of its name, and otherwise air. It is settled as it is first asked in an update, by the feet of the form they
    /// then have, and again whenever their form changes within the update.
    /// </summary>
    public virtual PlayerMedium Medium => _medium ??= FindMedium();

    /// <summary>The rules of the player's amounts that have been applied, each by what it says, with the count it keeps.</summary>
    private readonly Dictionary<AmountRuleData, AmountRule> _amountRules = [];

    /// <summary>
    /// Applies the rules by which the player's amounts drain and fill (<see cref="PlayerValues.AmountRules"/>), each
    /// once, in the order written: as their movement of the update is settled, before the room's ongoing damage is
    /// taken, and not on an update their state holds the room still.
    /// </summary>
    protected virtual void ApplyAmountRules()
    {
        if (Values.AmountRules is not { } rules)
            return;
        foreach (AmountRuleData data in rules)
        {
            if (!_amountRules.TryGetValue(data, out AmountRule? rule))
                _amountRules[data] = rule = new AmountRule(data);
            rule.Step(this);
        }
    }

    /// <summary>
    /// The speed the player last came down onto ground at, for a landing that is not on their feet. A state that
    /// brings the player down some other way than <see cref="Land"/> says so here.
    /// </summary>
    /// <param name="speed">The speed downward, in pixels an update.</param>
    public virtual void CameDownAt(Pixels speed)
    {
        LandingSpeed = speed;
        _courseLanded = Course;
        _cameDown = true;
    }

    /// <summary>
    /// The move values of the state named <paramref name="state"/>, in the medium the player is in: those that stand
    /// while they can do something, where the medium has any for it (<see cref="PlayerMedium.MovesWith"/>).
    /// </summary>
    /// <param name="state">The name of the move values, as <see cref="PlayerState.RunningMoves"/>.</param>
    /// <returns>The values.</returns>
    public virtual MoveValues Moves(string state) => Medium.MovesFor(state, Inventory);

    /// <summary>
    /// The way the ground under the player's feet falls: 1 where it falls away to the right, -1 where it falls away to
    /// the left, and 0 on level ground, in the air, and where no sloped ground lies under them. It is told by the
    /// ground under the two edges of their body, as far above and below their feet as a body of their width climbs.
    /// </summary>
    /// <returns>The way it falls.</returns>
    public virtual int GroundFallsToward()
    {
        PixelRect body = BodyRect;
        int reach = body.Width * Values.ClimbPerPixel;
        if (!Room.Terrain.HasSlopeIn(new PixelRect(body.Left, body.Bottom - reach, body.Width, (2 * reach) + 1)))
            return 0;
        return GroundRowNear(body.Left, body.Bottom, reach) is { } left && GroundRowNear(body.Right - 1, body.Bottom, reach) is { } right ? Math.Sign(right - left) : 0;
    }

    /// <summary>The highest row of solid ground in the column <paramref name="x"/> within <paramref name="reach"/> rows of <paramref name="row"/> that has clear air above it; null for none.</summary>
    /// <param name="x">The column, in the room's pixels.</param>
    /// <param name="row">The row the feet rest above.</param>
    /// <param name="reach">How many rows above and below it are looked at.</param>
    /// <returns>The row; null for none.</returns>
    protected virtual int? GroundRowNear(int x, int row, int reach)
    {
        bool Solid(int y) => Room.Terrain.IsSolidIn(new PixelRect(x, y, 1, 1), SlopeTreatment.Climb);
        for (int y = row - reach; y <= row + reach; y++)
        {
            if (Solid(y) && !Solid(y - 1))
                return y;
        }

        return null;
    }

    /// <summary>
    /// The heading a weapon's shot leaves along, for a player who aims by any angle; none, as a plain player gives, for one
    /// who aims the eight ways of <see cref="AimDirection"/>. A shot fired along it goes at its weapon's own straight speed,
    /// with none of the player's movement added (<see cref="ShotVelocity"/>), so that it goes where it was aimed.
    /// </summary>
    public virtual Heading? FreeHeading => null;

    /// <summary>Which way a shot leaves: one step across and one step down, each -1, 0 or 1.</summary>
    public virtual (int Across, int Down) AimDirection
    {
        get
        {
            int forward = Facing == Facing.Right ? 1 : -1;
            return Aim switch
            {
                Aim.Forward => (forward, 0),
                Aim.DiagonalUp => (forward, -1),
                Aim.Up => (0, -1),
                Aim.DiagonalDown => (forward, 1),
                Aim.Down => (0, 1),
                _ => throw new InvalidOperationException($"Undefined aim {Aim}."),
            };
        }
    }

    /// <summary>Where the player's shots leave them, by stance, facing and aim, as their values give it (<see cref="PlayerValues.Muzzles"/>); none before their values are read.</summary>
    protected virtual AimedPlaces Muzzles { get; private set; } = AimedPlaces.None;

    /// <summary>
    /// Where a shot starts: at the place the player's values give for how they stand (running, or "standing" for all
    /// else), face and aim, and with none given at the edge of the body (<see cref="MuzzleAtBodysEdge"/>).
    /// </summary>
    public virtual PixelPosition MuzzlePoint =>
        Muzzles.At(State is RunningState ? "running" : "standing", Facing, Aim) is { } place ? Position + PixelOffset.FromWhole(place.X, place.Y) : MuzzleAtBodysEdge;

    /// <summary>Where a shot starts with no place given for it: at the edge of the body it leaves from, a third of the way down it.</summary>
    protected virtual PixelPosition MuzzleAtBodysEdge
    {
        get
        {
            (int across, int down) = AimDirection;
            int y = down < 0 ? -HalfHeight : down > 0 ? HalfHeight : -(HalfHeight / 3);
            return Position + PixelOffset.FromWhole(across * Values.HalfWidth, y);
        }
    }

    /// <summary>The player has come into a room: their values are read the first time, and their weapons are reset with the room.</summary>
    /// <param name="room">The room.</param>
    public virtual void EnterRoom(Room room)
    {
        _room = room;
        _medium = null;
        if (!_valuesLoaded)
        {
            _readings = room.Definition.CreateSpeedReadings();
            _bodyReadings = room.Definition.CreateBodyReadings();
            ReadDataFile(room.Content);
            if (Inventory.Capacity(Inventory.Energy) == 0)
            {
                Inventory.SetCapacity(Inventory.Energy, Values.StartingEnergy);
                Inventory.Fill(Inventory.Energy);
            }

            // The other amounts a new game's player can hold, a currency or an item held by count, and the loadout's
            // slots, where the game has them: a player put back from a save holds what it says.
            foreach ((string amount, int capacity) in Values.StartingCapacities ?? [])
            {
                if (Inventory.Capacity(amount) == 0)
                    Inventory.SetCapacity(amount, capacity);
            }

            if (Values.LoadoutSlots is { } slots && Inventory.Slots == 0)
                Inventory.SetSlots(slots);

            _body = EntityNode.ColliderOf(this, ColliderRole.Body) ?? AddCollider("Body", ColliderRole.Body);
            _hurtbox = EntityNode.ColliderOf(this, ColliderRole.Hurtbox) ?? AddCollider("Hurtbox", ColliderRole.Hurtbox);
            ApplyForm(Standing);
            PublishForm();
            _states = new StateMachine<Player>(this, StandingState.Of(this), AdmitAndTell);
            OnReady();
            // Loaded only once all of it is: values a mod could not give are read again on entering the next room (#5181).
            _valuesLoaded = true;
        }

        // The player's pictures are shown in every room: the library keeps them, never reading one again (#4439).
        foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
        {
            visual.KeepsPictures = true;
            visual.Bind(room.Content);
        }

        // The player's shots are reset with the room: places held by nothing come free, and the count of each pool is
        // its places held.
        Weapons.ResetWithRoom();
        OnEnteredRoom(room);
    }

    /// <summary>
    /// Reads the player's values from their data file in <paramref name="content"/>, and what they keep of them, noting
    /// what was laid over the assets as they were read (<see cref="ContentLibrary.Layings"/>).
    /// </summary>
    /// <param name="content">The room's content, the mods played with laid over it.</param>
    /// <exception cref="InvalidOperationException">They give no medium named "air".</exception>
    protected virtual void ReadDataFile(ContentLibrary content)
    {
        PlayerValues values = content.Data(DataFile, NewValues);
        ContentLibrary.Made(DataFile, () =>
        {
            if (values.States?.Keys.FirstOrDefault(state => !ModApi.MadeWithCode.Contains(state)) is { } unknown)
                throw new InvalidDataException($"\"{unknown}\" is no state of the player's: they are {string.Join(", ", ModApi.MadeWithCode)}.");
        });
        _values = values;
        _valuesLaying = content.Layings;
        // Their code is what the values now name, and goes with the player from room to room until they are read again.
        (this as IModded)?.LetGoOfCode();
        _medium = null;
        ContentLibrary.Made(DataFile, () => ReadValues(content));
        if (Mediums.All(medium => medium.MediumName != PlayerMedium.Air))
            throw new InvalidOperationException("The player has no medium named \"air\".");
    }

    /// <summary>What was laid over the assets as the player's values were read, counted as <see cref="ContentLibrary.Layings"/> counts it.</summary>
    private int _valuesLaying;

    /// <summary>The timelines the player is shown by, by name (<see cref="PlayerVisual"/>); none before their values are read.</summary>
    public virtual TimelineSet Timelines { get; private set; } = TimelineSet.None;

    /// <summary>
    /// Takes from the player's values, once they are read, what they keep of them in forms of their own. A game that
    /// keeps more of its own values takes them here too, after its base.
    /// </summary>
    /// <param name="content">The room's content, which the files the values name are read from.</param>
    /// <exception cref="InvalidDataException">The values cannot be used.</exception>
    protected virtual void ReadValues(ContentLibrary content)
    {
        Timelines = TimelineSet.From(DataFile, Values.Timelines);
        Muzzles = AimedPlaces.From(Values.Muzzles);
        if (Values.Armours is { } armours && armours.Any(armour => armour.DividesBy < 1))
            throw new InvalidDataException($"An armour of {Name}'s divides damage by less than 1.");
        _ongoingCancelledBy.Clear();
        foreach ((string source, List<string> equipment) in Values.OngoingDamageCancelledBy ?? [])
            _ongoingCancelledBy[source] = equipment;
        Mediums = Values.Mediums.Count == 0 ? [PlayerMedium.Plain()] : [.. Values.Mediums.Select(medium => PlayerMedium.From(medium.Key, medium.Value))];
    }

    /// <summary>Called once, the first time the player enters a room, after their values are loaded.</summary>
    protected virtual void OnReady()
    {
    }

    /// <summary>Called each time the player enters a room, the first time after <see cref="OnReady"/>.</summary>
    /// <param name="room">The room entered, before the player is put where they arrive in it (<see cref="Arrive"/>).</param>
    /// <remarks>Plainly, the pictures of the child named "Visual" are loaded from the room's content.</remarks>
    protected virtual void OnEnteredRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        GetNodeOrNull<PlayerVisual>("Visual")?.Bind(room.Content);
    }

    /// <summary>
    /// Whether <paramref name="item"/>, just taken, is announced (<paramref name="announced"/>, with its type's message)
    /// only once the player is done taking it, the player then announcing it: its pickup ends at once, and what the
    /// player does on taking it plays out before its sound and message. No by default: the item is announced as it is
    /// taken, and its pickup ends once its message has been shown.
    /// </summary>
    /// <param name="item">The item taken.</param>
    /// <param name="announced">How it is announced.</param>
    /// <returns>Whether the player announces it themselves, later.</returns>
    public virtual bool AnnouncesItemLater(World.Objects.Item item, World.Objects.ItemAnnouncement announced) => false;

    /// <summary>
    /// Takes the equipment an item grants as it is taken. Plainly it is the player's at once; a game whose equipment becomes
    /// its player's later holds it back here.
    /// </summary>
    /// <param name="equipment">The equipment's name.</param>
    public virtual void CollectEquipment(string equipment) => Inventory.Collect(equipment);

    /// <summary>
    /// Called as an item becomes the player's: what it grants is theirs, and its message, if it has one, has yet to
    /// be shown. <paramref name="item"/> is the item taken, still showing; none where nothing in the room was taken.
    /// </summary>
    /// <param name="item">The item taken; null where nothing in the room was.</param>
    public virtual void OnItemCollected(World.Objects.Item? item = null)
    {
    }

    /// <summary>
    /// Called as an item's pickup ends: its message has been shown, and the update it was collected on goes on.
    /// </summary>
    public virtual void OnItemPickupEnded()
    {
    }

    /// <summary>
    /// Asks again for the sounds of what the player is doing, after something cut off every sound: called as play
    /// resumes once the messages that cut them off have handed back, and by a game's own screens that cut them off.
    /// </summary>
    /// <remarks>Plainly nothing: a player with no sound that lasts has none to ask for again.</remarks>
    public virtual void ResumeSoundsAfterSilence()
    {
    }

    /// <summary>
    /// Whether the player is doing what <paramref name="doing"/> names, by one of the game's names for what a look may ask
    /// they are doing (#5311), as running: for a look alone, which nothing of play asks.
    /// </summary>
    /// <param name="doing">The name asked about.</param>
    /// <returns>Whether they are.</returns>
    /// <exception cref="ArgumentException">The game has no such name.</exception>
    public abstract bool IsSeenDoing(string doing);

    /// <summary>
    /// The visual that shows the charge the player's weapon gathers, at its muzzle, the one in front of those that do; none while no
    /// charge shows (#5311): for a look alone, which nothing of play asks.
    /// </summary>
    public abstract Components.ActorVisual? ChargeShown { get; }

    /// <summary>
    /// The visuals of the player's body and of the weapon's charge, in the order they are drawn, those hidden now among
    /// them: what a mod's look is handed the pictures of. None for a player that does not say which are theirs.
    /// </summary>
    public virtual IEnumerable<Components.ActorVisual> Visuals => [];

    /// <summary>Puts the player where they arrive in a room, with the speed and facing they arrive with.</summary>
    /// <param name="place">The middle of their body, in the room.</param>
    /// <param name="velocity">Their speed across and down, in pixels an update.</param>
    /// <param name="facing">The way they face.</param>
    public virtual void Arrive(PixelPosition place, PixelVelocity velocity, Facing facing)
    {
        Position = place;
        BeGivenSpeed(velocity);
        Facing = facing;

        // Arriving is neither a landing nor a crossing of a surface.
        (_wasOnGround, _feetWereInLiquid) = (true, null);
    }

    /// <summary>
    /// Begins an update the player does not play, as one a room's sequence holds them through: what their body reaches
    /// and meets is counted afresh, as on any update, for whatever moves them on it.
    /// </summary>
    public virtual void BeginUnplayedUpdate() => CountMovesAfresh();

    /// <summary>An update of the player's has begun with what they are told in it (<see cref="Input"/>), before anything else of it is played. Plainly nothing.</summary>
    protected virtual void OnUpdateBegun()
    {
    }

    /// <summary>Starts the update's count of what the player's body has reached and met: nothing yet.</summary>
    protected virtual void CountMovesAfresh()
    {
        _reached.Clear();
        _met.Clear();
        _gravityStopped = false;
    }

    /// <summary>
    /// Plays the first part of an update, which comes before the room's enemies act: weapons fire from the state, the
    /// place and the aim the last update left the player in, and then the input is asked what it wants of that state.
    /// </summary>
    /// <param name="input">What the player wants on this update, as the game settled it for play.</param>
    public virtual void BeginUpdate(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        // What is laid over the assets has changed since the player's values were read, as a mod or a setting that lays
        // its own values is switched (#4859): they are read again, as they now are.
        if (Room.Content.Layings != _valuesLaying)
            ReadDataFile(Room.Content);

        // The conditions they are in change what their input asks, and are counted, here and nowhere else.
        _input = Conditions.Applied(input);
        Conditions.Step();
        _playedNow = true;
        OnUpdateBegun();
        AimAsUpdateBegan = Aim;

        // An interruption still waiting as an update begins has waited an update more: one a state held off, one
        // that did not fit, and one asked for only once the player had moved on the update before.
        if (_interruption is not null)
            _interruptionWaited++;
        _medium = null;
        CountMovesAfresh();
        ThrowRanOut = false;
        _restedByLanding = null;
        _landedThisUpdate = Pixels.Zero;
        _invincible = _invincible.Stepped();
        if (_invincibleHeld)
        {
            _invincible = Countdown.Of(_invincible.Remaining + 1);
            _invincibleHeld = false;
        }

        (_asked, _askedOf) = (null, null);

        // The form taken since the last update began gives the body its shape only now.
        PublishForm();

        // What the blocks the player is in do to them is settled now, by the body just published and before they
        // attack, the enemies act or they move: it is part of this update's movement. While their state holds the
        // room still, the blocks do nothing to them.
        SpeedAcrossAsUpdateBegan = Velocity.X;
        TriedToMoveAcross = false;
        _stoodIn = BlocksStoodIn();
        _blockMove = default;
        if (!Stops.HasFlag(World.Stopped.Surroundings))
        {
            NoteBlocksStoodIn();
            TakeHitOfBlocksStoodIn();
        }
        KeepJumpPress();
        TakeJumpBuffer();
        _dashStored = _dashStored.Stepped();
        _ledgeGrace = _ledgeGrace.Stepped();
        _dodgeWait = _dodgeWait.Stepped();
        BeforeState();

        // A state that moves the player before the enemies act moves them now; a throw, or what else moves them in its
        // place, moves them later.
        _movedEarly = Thrown is null && MovedInsteadBy is null && !HoldsOwnMovement && State is { MovesBeforeEnemies: true } early ? (early, early.Move(this)) : null;
        if (AttacksNow)
            Attack(input);
        else
            WaitToAttack();
        PlayerState state = State;
        _asked = AskedOf(state);
        _askedOf = state;

        // A state that gives way to what the input asks before the update's movement is left now: the player is in
        // the state asked for through the rest of the update, and moves as it, having been asked nothing more.
        if (_asked is { } wanted && !ReferenceEquals(wanted, state) && state.GivesWayBeforeMoving(this, wanted))
        {
            ChangeState(EnteringFrom(state, wanted, unasked: false));
            (_asked, _askedOf) = (null, null);
        }

        // From here until the player has moved, what moves them from outside is given to that move.
        _ownMoveToCome = true;
    }

    /// <summary>
    /// Whether the player's own move of this update is still to come: from the end of the update's first part until
    /// their state has moved them. What something outside gives them to move by meanwhile is part of that move.
    /// </summary>
    private bool _ownMoveToCome;

    /// <summary>
    /// Moves the player by <paramref name="offset"/> at the word of something outside them, as an enemy that carries
    /// or pushes them does. While their own move of this update is still to come the offset is given to it
    /// (<see cref="_blockMove"/>): they are not moved now, and what comes between, the enemies that take their turns
    /// later among them, meets them where they were. At any other time, with them not being played or already moved,
    /// they are moved at once, as far as <paramref name="atOnce"/> lets them go. Given to the move to come, each way it
    /// gives takes the place of what was given that way before, a block's carry or another's push: the player has
    /// one such move each way, which the last to set it decides.
    /// </summary>
    /// <param name="offset">How far across and down; a part that is nothing gives nothing that way.</param>
    /// <param name="atOnce">What stops them when they are moved at once; not used when it is given to the move to come.</param>
    public virtual void MoveFromOutside(PixelOffset offset, MoveOptions atOnce)
    {
        ArgumentNullException.ThrowIfNull(atOnce);
        if (_ownMoveToCome)
        {
            _blockMove = new PixelOffset(offset.X.IsZero ? _blockMove.X : offset.X, offset.Y.IsZero ? _blockMove.Y : offset.Y);
            return;
        }

        if (!offset.X.IsZero)
            MoveBodyAcross(offset.X, atOnce);
        if (!offset.Y.IsZero)
            MoveBodyDown(offset.Y, atOnce);
    }

    /// <summary>
    /// Whether this update's attack is played: whether the state the player is in can attack, unless the game's
    /// player says otherwise, as one does that still owes a shot from the state it has just left.
    /// </summary>
    protected virtual bool AttacksNow => State.CanAttack;

    /// <summary>
    /// Whether the game holds the player's own movement still on this update: their state answers their input, its
    /// changes of state and form among it, but its own movement, and another's in its place, does not run, and they
    /// stay where they are with the speeds they have, the state's own time going on as under a throw
    /// (<see cref="PlayerState.WhileMovedInItsPlace"/>). A throw still carries them: what is held still is only their
    /// ordinary movement and not a knockback's. None of the engine's own: a game's player says so, as one may who holds
    /// time still about their own control.
    /// </summary>
    protected internal virtual bool HoldsOwnMovement => false;

    /// <summary>
    /// Plays the rest of an update, which comes after the room's enemies have acted: the player moves as the state
    /// they are in, settles, and whatever change is due takes effect; then active body powers hit what the body touches.
    /// </summary>
    public virtual void FinishUpdate()
    {
        BeforeMoving();
        MovedAs = State;
        States.Step();
        _ownMoveToCome = false;
        DeliverBodyPowers();
        AfterState();
        CountJumpHeld();
    }

    /// <summary>
    /// The state the player last moved as: what they were doing through the latest update's movement, whatever they
    /// have become since. Nothing before their first.
    /// </summary>
    public virtual PlayerState? MovedAs { get; private set; }

    /// <summary>
    /// Whether the latest update's movement left the player with momentum, whatever what their input then asked of
    /// their state has done to it since: what a game times by that movement reads it, as a run may its
    /// stride.
    /// </summary>
    public virtual bool MovedWithMomentum { get; private set; }

    /// <summary>The state that moved the player in the first part of this update, and what its move answered; null when none did.</summary>
    private (PlayerState State, PlayerState? Met)? _movedEarly;

    /// <summary>
    /// What the move <paramref name="state"/> made in the first part of this update answered
    /// (<see cref="PlayerState.MovesBeforeEnemies"/>); null when it answered nothing, or made none because the player
    /// was put in it since.
    /// </summary>
    /// <param name="state">The state whose turn to move them it now is.</param>
    /// <returns>The answer; null for none.</returns>
    internal virtual PlayerState? TakeEarlyMove(PlayerState state)
    {
        (PlayerState State, PlayerState? Met)? moved = _movedEarly;
        _movedEarly = null;
        return moved is { } early && ReferenceEquals(early.State, state) ? early.Met : null;
    }

    /// <summary>What the input asked, in the first part of this update, of the state the player was then in; and that state.</summary>
    private PlayerState? _asked;

    /// <summary>The state that was asked: what was asked counts only while the player is still in it. Null once taken.</summary>
    private PlayerState? _askedOf;

    /// <summary>
    /// What this update's input asked of <paramref name="state"/>, which is about to move the player. A state the
    /// player was put into since the input was asked was asked nothing: it carries on.
    /// </summary>
    /// <param name="state">The state the player is in now.</param>
    /// <returns>Another state, <paramref name="state"/> itself to carry on, or null when the input asked for nothing.</returns>
    internal virtual PlayerState? TakeAsked(PlayerState state)
    {
        PlayerState? asked = ReferenceEquals(_askedOf, state) ? _asked : state;
        (_asked, _askedOf) = (null, null);
        return asked;
    }

    /// <summary>
    /// Settles the player where this update's movement left them, before any change of state takes effect: they stand
    /// on what is under them, land, are moved by the blocks they are in, splash, and take the room's ongoing damage.
    /// A hurt taken here interrupts them on this same update.
    /// </summary>
    internal virtual void SettleAfterMoving()
    {
        MovedWithMomentum = HasMomentum;
        if (State is DyingState)
            return;
        bool onGround = IsOnGround;

        // A body whose moves are tried every pixel of the way stands on the ground it rests on, and has landed when
        // it has come to rest on ground it was not on. One tried only where its moves end may lie on the ground an
        // update before the move that stops on it: that one stands on the terrain that stopped a move down of its
        // own on this update, and has landed when the state it is in says it came down.
        bool triedWhereItEnds = BodyMoves.Tries == WayTried.WhereItEnds;
        if (triedWhereItEnds ? _groundStoppedMove : onGround)
        {
            // Stopped by one tile of the ground, the player stands on that tile alone.
            PixelRect body = BodyRect;
            Room.Terrain.StandOn(triedWhereItEnds && _stoppedOnTile is { } tile ? new PixelRect(tile.Left, body.Top, tile.Width, body.Height) : body);
        }

        // The blocks the player's moves met on this update are met: one a room object holds up takes its place.
        Room.Terrain.Meet(BlocksMet());

        if (triedWhereItEnds ? _cameDown : onGround && !_wasOnGround)
        {
            OnLanded();
            if (Room.TellsLooks)
                Room.Signal(Engine.Looks.LookSignals.PlayerLanded, Feet, new Engine.Looks.LandingFacts(LandingSpeed.ToNumber()));
        }
        _landedThisUpdate = _cameDown ? LandingSpeed : Pixels.Zero;
        (LandingSpeed, _courseLanded) = (Pixels.Zero, Course.AtRest);
        TileStoodOn = triedWhereItEnds && _groundStoppedMove ? _stoppedOnTile : null;
        (_cameDown, _groundStoppedMove, _stoppedOnTile) = (false, false, null);
        _wasOnGround = onGround;

        // While the player's state holds the room still, the room does nothing to them either: its blocks do not
        // carry or pull them, and whatever damage the update gathered for them is let go, not taken.
        bool roomHeldStill = Stops.HasFlag(World.Stopped.Surroundings);
        if (!roomHeldStill && State.MovedFromOutside)
            MoveByWhatBlocksLeft();
        Splash();
        OnMovementSettled();
        if (roomHeldStill)
        {
            _addedOngoing = 0;
        }
        else
        {
            ApplyAmountRules();
            TakeOngoingDamage();
        }
    }

    /// <summary>Whether a state said, on this update, that the player came down onto ground.</summary>
    private bool _cameDown;

    /// <summary>Whether terrain stopped a move down of the player's own on this update, and the tile that last did.</summary>
    private bool _groundStoppedMove;

    /// <summary>The tile that last stopped such a move, in room pixels; null when none has, or it was no single tile.</summary>
    private PixelRect? _stoppedOnTile;

    /// <summary>
    /// The player's speed across as this update began, before the blocks they are in did anything to it: what the input is
    /// weighed against where the game decides a pose by the player's momentum before its blocks take it, as the cartridge's
    /// input handling comes before the reactions of the blocks Samus is in ($90:E90F, $94:9B60).
    /// </summary>
    public virtual Pixels SpeedAcrossAsUpdateBegan { get; private set; }

    /// <summary>
    /// Whether a move of the player's own across on this update set out to go anywhere, what carries them included. One of
    /// nothing, as a player at rest makes, meets no wall beside them: the cartridge tries no collision for a move of nothing
    /// ($94:971E), so what is touched by being run into is not touched by one who stands against it.
    /// </summary>
    public virtual bool TriedToMoveAcross { get; private set; }

    /// <summary>
    /// The one tile of the ground that stopped a move down of the player's own on the latest update, in room pixels: the
    /// first of those under them that the move, tried where it ends, met, from the side its moves are tried from
    /// (<see cref="MoveOptions.TriesFromRight"/>). Null when none did, or it was no single tile. What the player's feet
    /// meet so, and not all they stand over, is what asks this.
    /// </summary>
    public virtual PixelRect? TileStoodOn { get; private set; }

    /// <summary>Whether the player's feet were on the ground, and in the room's liquid, at the end of the last update.</summary>
    private bool _wasOnGround = true;

    /// <summary>Whether the feet were in the room's liquid then; null just after arriving, which crosses no surface.</summary>
    private bool? _feetWereInLiquid;

    /// <summary>
    /// Called as the player comes down onto the ground. The engine's player leaves its landing effect at its feet, if
    /// its scene names one.
    /// </summary>
    protected virtual void OnLanded()
    {
        if (Values.LandEffect.Length > 0)
            Room.Spawn(Effect.Of(FrameTimeline.Read(Room.Content, Values.LandEffect), Feet));
    }

    /// <summary>
    /// Called as the player's movement of the update is settled, once they have splashed and before the room's ongoing
    /// damage and any change of state the movement met: what of the game's player follows from where the movement left
    /// them goes then, as lava may end a boosted run before the fall the run met is taken up.
    /// </summary>
    /// <remarks>Plainly nothing.</remarks>
    protected virtual void OnMovementSettled()
    {
    }

    /// <summary>Called at the start of each update, before weapons fire and the input is asked.</summary>
    protected virtual void BeforeState()
    {
    }

    /// <summary>Called as the second part of each update begins, after the room's enemies have acted and before the player moves.</summary>
    protected virtual void BeforeMoving()
    {
    }

    /// <summary>Called at the end of each update, after the player's state, weapons, body powers and ongoing damage.</summary>
    /// <remarks>Plainly, the player is shown as they now are, by the child named "Visual" where they have one (<see cref="PlayerVisual"/>), once their struggle against a grip has been tried (<see cref="StruggleInGrip"/>) and it has been looked at whether their energy is low (<see cref="NoteLowEnergy"/>). A game whose player does more as an update ends shows them when it has.</remarks>
    protected virtual void AfterState()
    {
        StruggleInGrip();
        NoteLowEnergy();
        GetNodeOrNull<PlayerVisual>("Visual")?.Show(this);
    }

    /// <summary>
    /// Lets a game's player ask for a state of its own. Called at the start of each update, before the player moves,
    /// with the state the player is in; returns the state the input asks for, which is entered once this update's
    /// movement is done unless something outranks it, or null to leave the asking to the state itself.
    /// </summary>
    /// <param name="current">The state the player is in, which is not asked itself where this answers.</param>
    /// <returns>The state asked for; null for none.</returns>
    /// <remarks>Plainly, the jump pressed in the air jumps off a wall or again in the air, where the player's values give them either (<see cref="AirMoveAsked"/>).</remarks>
    protected virtual PlayerState? ChooseState(PlayerState current) => SwingAsked(current) ?? DodgeAsked(current) ?? StoredDashAsked(current) ?? AirMoveAsked(current);

    /// <summary>
    /// For each action a swing is asked by: how many updates it has been held since it was last pressed, this one
    /// counted, and, on the update it is let go, how many it had been held.
    /// </summary>
    private readonly Dictionary<string, (int Held, int LetGoAfter)> _swingActions = [];

    /// <summary>
    /// Called as the player, having moved with nothing ended, interrupting or met, is about to be in
    /// <paramref name="to"/>: the state their input asked for, the state they do unasked, or
    /// <paramref name="from"/> itself when they carry on. A game whose player does something of its own at that moment
    /// does it here, and returns the state to be in.
    /// </summary>
    /// <param name="from">The state the player moved as.</param>
    /// <param name="to">The state they are about to be in.</param>
    /// <param name="unasked">Whether this update's input asked for nothing.</param>
    /// <returns>The state to be in.</returns>
    /// <remarks>Plainly the state they are about to be in is the one they are in next.</remarks>
    protected virtual PlayerState Entering(PlayerState from, PlayerState to, bool unasked) => to;

    /// <summary>
    /// Called once the view has followed the player on an update of play, before the room's sequences play: what a game's
    /// player does after the view has seen where they are, it does here. The view follows from where it saw them on its
    /// next update, as if a move made here had been made on that one.
    /// </summary>
    /// <remarks>Plainly nothing.</remarks>
    protected virtual void AfterView()
    {
    }

    /// <summary>Has the player do what they do once the view has followed them (<see cref="AfterView"/>).</summary>
    internal virtual void StepAfterView() => AfterView();

    /// <summary>Tells the game's player that they are about to be in a state, and gives the state to be in.</summary>
    /// <param name="from">The state the player moved as.</param>
    /// <param name="to">The state they are about to be in.</param>
    /// <param name="unasked">Whether this update's input asked for nothing.</param>
    /// <returns>The state to be in.</returns>
    internal virtual PlayerState EnteringFrom(PlayerState from, PlayerState to, bool unasked) => Entering(from, to, unasked);

    /// <summary>
    /// Called as the player leaves <paramref name="from"/> for <paramref name="to"/>, whatever takes them there: what
    /// their input asked for, what their movement met, or something that interrupts them. The state has been
    /// admitted, and neither has <paramref name="from"/> been left nor <paramref name="to"/> entered. A game does
    /// here what passing between two of its states does to its player however it comes about; what only an asked
    /// change does, and whatever names another state, is <see cref="Entering"/>'s.
    /// </summary>
    /// <param name="from">The state the player is still in.</param>
    /// <param name="to">The state admitted, which they are entered in next.</param>
    protected virtual void Leaving(PlayerState from, PlayerState to)
    {
    }

    /// <summary>Admits a state asked for (<see cref="Admit"/>) and tells the game's player of the change it makes.</summary>
    /// <param name="asked">The state the state machine is about to move to.</param>
    /// <returns>The state to enter; the one the player is in where they stay.</returns>
    protected virtual State<Player> AdmitAndTell(State<Player> asked)
    {
        State<Player> admitted = Admit(asked);
        if (!ReferenceEquals(admitted, States.Current))
        {
            // The wait after a dodge begins as the dodge is left, however it came to be: it is counted down from the
            // update after.
            if (State is DodgingState && Values.DodgeWaitUpdates is > 0 and int wait)
                _dodgeWait = Countdown.Of(wait + 1);
            Leaving(State, (PlayerState)admitted);
        }
        return admitted;
    }

    /// <summary>
    /// Called as a jump from the ground has gathered itself and is about to rise in the stance it began in. A game
    /// whose player does something else at that moment returns the state to be in instead, which takes effect as a
    /// state's own end does; null to jump.
    /// </summary>
    /// <param name="jump">The jump, in the stance it began in.</param>
    /// <returns>The state to be in instead; null to jump.</returns>
    protected virtual PlayerState? JumpGathered(JumpingState jump) => null;

    /// <summary>Tells the game's player that a jump has gathered itself, and gives the state to be in instead, if any.</summary>
    /// <param name="jump">The jump whose gathering is over.</param>
    /// <returns>The state to be in instead; null to jump.</returns>
    internal virtual PlayerState? AfterGathering(JumpingState jump) => JumpGathered(jump);

    /// <summary>
    /// What the player's input asks of <paramref name="state"/>: the game's own answer, and failing that the state's.
    /// While the input is locked from the state (<see cref="IsInputLockedFromState"/>) the state is not asked: it is
    /// kept as it is.
    /// </summary>
    /// <param name="state">The state the player is in.</param>
    /// <returns>The state asked for, the same one to carry on in it, or null where nothing is asked.</returns>
    internal virtual PlayerState? AskedOf(PlayerState state) => ChooseState(state) ?? (IsInputLockedFromState ? state : state.Asked(this));

    /// <summary>
    /// Whether what the player's input asks of the state they are in goes unasked: they go on in it as they are, and it
    /// still moves them by what is held, for something that locks the player's pose against their input. The
    /// lock outlasts what set it, until something lets the input ask again (<see cref="UnlockInputToState"/>): a
    /// throw that runs out, or a jump buffer armed by a landing or a turn's end that is taken, each of which gives
    /// their input back.
    /// </summary>
    public virtual bool IsInputLockedFromState { get; private set; }

    /// <summary>Locks what the player's input asks of their state (<see cref="IsInputLockedFromState"/>).</summary>
    public virtual void LockInputFromState() => IsInputLockedFromState = true;

    /// <summary>Lets the player's input ask of their state again.</summary>
    public virtual void UnlockInputToState() => IsInputLockedFromState = false;

    /// <summary>
    /// What the state this update's input asked for holds still from the asking
    /// (<see cref="PlayerState.StopsAsItIsAsked"/>): nothing when nothing was asked. The room reads it once the
    /// update's first part has been played.
    /// </summary>
    internal virtual World.Stopped StopsAsAsked => _asked?.StopsAsItIsAsked ?? World.Stopped.Nothing;

    /// <summary>
    /// What the player holds still in the room: what the state they are in does (<see cref="PlayerState.Stops"/>),
    /// and whatever a game's player holds still besides, through whatever state they are in.
    /// </summary>
    public virtual World.Stopped Stops => State.Stops;

    /// <summary>
    /// Lets the state the player is in play its part as an update of play begins
    /// (<see cref="PlayerState.AsUpdateBegins"/>), and puts the player in the state it gives way to, if it does.
    /// Play calls this before it decides anything of the update, and so before the update's first part
    /// (<see cref="BeginUpdate"/>). Returns whether the room's opening of this update still waits: a state gave
    /// way that holds it as it does (<see cref="PlayerState.HoldsOpeningAsItGivesWay"/>).
    /// </summary>
    /// <returns>Whether the room's opening still waits on this update.</returns>
    internal virtual bool GiveWayAsUpdateBegins()
    {
        PlayerState from = State;
        if (from.AsUpdateBegins(this) is not { } next || ReferenceEquals(next, from))
            return false;
        ChangeState(next);
        return from.HoldsOpeningAsItGivesWay;
    }

    /// <summary>
    /// The state waiting to interrupt the player, if any, and how many updates it has waited: how many have begun
    /// with it waiting (<see cref="BeginUpdate"/>).
    /// </summary>
    private PlayerState? _interruption;

    /// <summary>How many updates have begun with <see cref="_interruption"/> waiting.</summary>
    private int _interruptionWaited;

    /// <summary>
    /// Interrupts the player with <paramref name="state"/> from outside: they are put into it when they have next
    /// moved as the state they are in, ahead of whatever that movement met and whatever their input asked for. Asked
    /// for before they move on an update, it has waited nothing when it is taken; asked for once they have moved, it
    /// waits for their movement on the next and has waited an update by then.
    /// </summary>
    /// <param name="state">The state to be put in, which takes the place of any other waiting.</param>
    public virtual void Interrupt(PlayerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _interruption = state;
        _interruptionWaited = 0;
    }

    /// <summary>
    /// Withdraws <paramref name="state"/> if it is still waiting to interrupt the player (<see cref="Interrupt"/>):
    /// for whoever asked for it, when what the player does before it is taken undoes the asking. Anything else waiting
    /// stays.
    /// </summary>
    /// <param name="state">The very state that was given to <see cref="Interrupt"/>, not one like it.</param>
    public virtual void WithdrawInterruption(PlayerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (ReferenceEquals(_interruption, state))
            _interruption = null;
    }

    /// <summary>
    /// Takes the state waiting to interrupt the player, who has just moved as <paramref name="from"/>, leaving none
    /// waiting. Null when none was, when <paramref name="from"/> holds it off for another update, when it
    /// interrupts no longer (<see cref="PlayerState.StillInterrupts"/>): it has waited too long, or gives way to
    /// what this update's input asked of <paramref name="from"/>, <paramref name="asked"/>; or when it waits out what
    /// they are doing (<see cref="PlayerState.WaitsOut"/>), which leaves it waiting.
    /// </summary>
    /// <param name="from">The state the player has just moved as.</param>
    /// <param name="asked">What the input asked of it: another state, itself, or null for nothing.</param>
    /// <returns>The state that interrupts; null for none.</returns>
    internal virtual PlayerState? TakeInterruption(PlayerState from, PlayerState? asked)
    {
        if (_interruption is not { } waiting)
            return null;
        if (from.HoldsOffInterruptions)
            return null;

        _interruption = null;
        if (!waiting.StillInterrupts(this, _interruptionWaited, asked))
            return null;
        if (waiting.WaitsOut(this, from))
        {
            _interruption = waiting;
            return null;
        }

        return waiting;
    }

    /// <summary>
    /// Passes an update in a state the player cannot attack in: the wait between their shots counts down all the
    /// same. A game with states in which it stands still says so here.
    /// </summary>
    protected virtual void WaitToAttack() => Weapons.StepCooldown();

    /// <summary>Uses the player's weapons for one update. A game whose player attacks in ways of its own does so here.</summary>
    /// <param name="input">What the player wants on this update.</param>
    protected virtual void Attack(GameInput input) => Weapons.Step(this, input);

    /// <summary>
    /// Puts the player into <paramref name="state"/> now. Whatever was waiting to interrupt them is dropped, and a
    /// throw carrying them, or anything else moving them in their state's place, is over.
    /// </summary>
    /// <param name="state">The state asked for; the form it is entered in is still fitted, so the player may end in another.</param>
    public virtual void ChangeState(PlayerState state)
    {
        _interruption = null;
        Thrown = null;
        MovedInsteadBy = null;
        States.ChangeTo(state);
    }

    /// <summary>Takes hold of the player: they stay where they are put until released.</summary>
    public virtual void Hold() => ChangeState(HeldState.Of(this, State is HeldState held ? held.Was : State));

    /// <summary>The conditions the player is in, made as they are first asked for.</summary>
    private PlayerConditions? _conditions;

    /// <summary>The conditions the player is in: what is done to them that lasts a while and takes something from them.</summary>
    public virtual PlayerConditions Conditions => _conditions ??= new PlayerConditions(this);

    /// <summary>Puts the player in the conditions their values give for the kinds <paramref name="hit"/> carries, as it hurts them.</summary>
    /// <param name="hit">The hit that has hurt them.</param>
    protected virtual void TakeConditionsOf(Hit hit)
    {
        if (Values.HitConditions is not { } given)
            return;
        foreach ((string kind, HitConditionData condition) in given)
        {
            if (hit.Carries(new HitKind(kind)))
                Conditions.Begin(condition.Condition, condition.Updates);
        }
    }

    /// <summary>Holds the player at a station until released.</summary>
    /// <param name="facingOut">Whether the player turns to face out of the screen while held.</param>
    /// <param name="overWhatTheyDo">
    /// Whether the hold is laid over what they were doing, which is kept beneath it and goes on as they are let go
    /// (<see cref="CoverWith"/>); otherwise letting go puts them in the state at rest.
    /// </param>
    public virtual void UseStation(bool facingOut = false, bool overWhatTheyDo = false)
    {
        var held = UsingStationState.Of(this, facingOut);
        if (overWhatTheyDo)
            CoverWith(held);
        else
            ChangeState(held);
    }

    /// <summary>
    /// Turns the player to face out of the screen where they stand, as a station they stand in turns them: into the
    /// game's own body for it, with what that turn does to their place. Let go so, they are at rest as the game has
    /// one facing out (<see cref="StateAtRest"/>).
    /// </summary>
    /// <remarks>Plainly nothing: a player with no body of their own for facing out stays as they are.</remarks>
    public virtual void TurnToFaceOut()
    {
    }

    /// <summary>
    /// Gives the player back control after being held or at a station: in what they were doing, where the hold kept
    /// it (<see cref="HoldAsTheyAre"/>), and otherwise in the state at rest.
    /// </summary>
    public virtual void Release()
    {
        if (!States.Covers)
        {
            ChangeState(StateAtRest());
            return;
        }

        _interruption = null;
        States.Uncover();
    }

    /// <summary>
    /// The state the player is in when nothing else has hold of them: on the ground or in the air, upright or in the
    /// form they are already in.
    /// </summary>
    /// <returns>The state.</returns>
    public virtual PlayerState StateAtRest()
    {
        if (Form == Crawling)
            return CrawlingState.Of(this);
        return IsOnGround ? StandingState.Of(this) : FallingState.Of(this);
    }

    /// <summary>
    /// Changes the player's own speed across for one update on the ground by <paramref name="moves"/>. Steered, the
    /// speed gains, and the top speed replaces a speed that reads as past it. Unsteered or reversing, it slows, and a
    /// speed slowed past rest is at rest and steered again; one slowed exactly to rest keeps its condition for one
    /// update more. The speed then carries the player the way they travel.
    /// </summary>
    /// <param name="moves">The move values of what the player is doing.</param>
    /// <param name="heading">The way the player is headed when that is not the way they face, as walking backwards.</param>
    public virtual void Steer(MoveValues moves, Facing? heading = null)
    {
        ArgumentNullException.ThrowIfNull(moves);
        Pixels speed = Velocity.X.Abs();
        if (moves.ChangesOnSlopes)
            speed = SteeredOverSlopes(speed, moves, WayCarried(heading));
        else if (Steering == Steering.Steered)
            speed = Gained(speed, moves).Speed;
        else
            speed = SlowedToRest(speed, moves);
        CarryAcross(speed, heading);
    }

    /// <summary>
    /// A speed after one update on the ground by move values that a slope changes
    /// (<see cref="MoveValues.ChangesOnSlopes"/>). Steered, it gains up to the top speed, and one already past it loses
    /// the slowing each update until it is there; unsteered or reversing it slows. Then, moving, it gains the slope's
    /// share where the player travels down sloped ground, up to the most a slope gives, and loses it where they travel
    /// up. A player at rest is not set moving by a slope.
    /// </summary>
    /// <param name="speed">The speed's size, in pixels an update.</param>
    /// <param name="moves">The move values of what the player is doing.</param>
    /// <param name="way">The way the speed carries them.</param>
    /// <returns>The speed's size.</returns>
    protected virtual Pixels SteeredOverSlopes(Pixels speed, MoveValues moves, Facing way)
    {
        if (Steering != Steering.Steered)
            speed = SlowedToRest(speed, moves);
        else if (speed <= moves.Top)
            speed = Gained(speed, moves).Speed;
        else
            speed = speed - moves.Loss < moves.Top ? moves.Top : speed - moves.Loss;

        int falls = GroundFallsToward();
        if (falls == 0 || speed.IsZero)
            return speed;
        if ((way == Facing.Right) != (falls > 0))
            return speed > moves.SlopeGain ? speed - moves.SlopeGain : Pixels.Zero;
        if (speed >= moves.SlopeTop)
            return speed;
        return speed + moves.SlopeGain > moves.SlopeTop ? moves.SlopeTop : speed + moves.SlopeGain;
    }

    /// <summary>The way the player's own speed across carries them.</summary>
    /// <param name="heading">The way the player is headed, reversed while they reverse; null for the way they travel.</param>
    /// <returns>The way.</returns>
    protected virtual Facing WayCarried(Facing? heading) =>
        heading is { } headed ? (Steering == Steering.Reversing ? headed.Opposite() : headed) : Travel;

    /// <summary>
    /// Changes the player's own speed across for one update in the air by <paramref name="moves"/>. Only a reversal
    /// slows there: steered or unsteered, the speed gains. Returns whether the top speed replaced it.
    /// </summary>
    /// <param name="moves">The move values of what the player is doing.</param>
    /// <returns>Whether it did.</returns>
    public virtual bool SteerInAir(MoveValues moves)
    {
        ArgumentNullException.ThrowIfNull(moves);
        Pixels speed = Velocity.X.Abs();
        bool capped = false;
        if (Steering == Steering.Reversing)
            speed = SlowedToRest(speed, moves);
        else
            (speed, capped) = Gained(speed, moves);
        CarryAcross(speed, heading: null);
        return capped;
    }

    /// <summary>A speed after one update's gain, the top speed in its place when it reads as past it.</summary>
    /// <param name="speed">The speed's size, in pixels an update.</param>
    /// <param name="moves">What gives the gain and the top speed.</param>
    /// <returns>The speed, and whether the top speed took its place.</returns>
    protected virtual (Pixels Speed, bool Capped) Gained(Pixels speed, MoveValues moves)
    {
        Pixels faster = speed + moves.Gain;
        return Readings.IsPastTop(faster, moves.Top) ? (moves.Top, true) : (faster, false);
    }

    /// <summary>A speed after one update's slowing; slowed past rest, it is at rest and the player is steered again.</summary>
    /// <param name="speed">The speed's size, in pixels an update.</param>
    /// <param name="moves">What gives the slowing.</param>
    /// <returns>The speed's size.</returns>
    protected virtual Pixels SlowedToRest(Pixels speed, MoveValues moves)
    {
        Pixels slower = speed - moves.Loss;
        if (!slower.IsNegative)
            return slower;
        Steering = Steering.Steered;
        return Pixels.Zero;
    }

    /// <summary>Sets the player's own speed across to a size, carried the way they travel.</summary>
    /// <param name="speed">The speed's size, in pixels an update.</param>
    /// <param name="heading">The way the player is headed, reversed while they reverse; null for the way they face.</param>
    protected virtual void CarryAcross(Pixels speed, Facing? heading)
    {
        Velocity = Velocity.WithX(WayCarried(heading).Toward(speed));
    }

    /// <summary>Brings the player's own speed across to rest and makes them steered. A dash is left as it is.</summary>
    public virtual void ComeToRest()
    {
        Velocity = Velocity.WithX(Pixels.Zero);
        Steering = Steering.Steered;
    }

    /// <summary>
    /// Turns the player to face the other way. Their dash's speed is added into their own, which goes on carrying
    /// them the old way, reversing, until it is slowed to rest.
    /// </summary>
    public virtual void TurnAround()
    {
        FoldDash();
        Facing = Facing.Opposite();
        Steering = Steering.Reversing;
    }

    /// <summary>Stops the player's movement across, dash and momentum included, and makes them steered.</summary>
    public virtual void StopAcross()
    {
        ComeToRest();
        LoseMomentum();
    }

    /// <summary>
    /// Brings the player's own speed across to rest, makes them steered and leaves no dash speed. Their momentum is
    /// left as it is, for whatever ends it.
    /// </summary>
    public virtual void ClearSpeedAcross()
    {
        ComeToRest();
        DashSpeed = Pixels.Zero;
    }

    /// <summary>
    /// The dash as a speed across: its speed in the way the player's own speed goes, which at rest is the way they
    /// travel; less than nothing leftward. What carries the player another way carries their dash that way.
    /// </summary>
    public virtual Pixels DashAcross
    {
        get
        {
            if (DashSpeed.IsZero)
                return Pixels.Zero;
            bool leftward = Velocity.X.IsZero ? Travel == Facing.Left : Velocity.X.IsNegative;
            return leftward ? -DashSpeed : DashSpeed;
        }
    }

    /// <summary>How far the player moves across this update: their speed, and their dash on top of it (<see cref="DashAcross"/>).</summary>
    public virtual Pixels SpeedAcross => Velocity.X + DashAcross;

    /// <summary>
    /// Adds the medium's gravity to the player's speed: to a fall, up to the fastest they fall; to a rise, however far
    /// it takes it, which leaves a rise slowed to rest or past it for the state to turn into a fall; and to the speed
    /// of a player adrift as to a rise. Nothing on an update whose moves have reached a block that stops speed up and
    /// down (<see cref="BlockType.StopsVerticalSpeed"/>), after it was reached.
    /// </summary>
    public virtual void Fall()
    {
        if (_gravityStopped)
            return;
        PlayerMedium medium = Medium;
        Pixels down = IsRising || IsAdrift ? _velocity.Y + medium.Gravity : AfterGravity(_velocity.Y, medium);
        _velocity = _velocity.WithY(down);
    }

    /// <summary>
    /// The gravity of the medium the player is in, as a pull an update: nothing once a move of this update has reached
    /// a block that stops speed up and down (<see cref="BlockType.StopsVerticalSpeed"/>), which stops the player's
    /// gravity with their speed. For a movement of a game's own that gathers speed by gravity.
    /// </summary>
    public virtual Pixels GravityNow => _gravityStopped ? Pixels.Zero : Medium.Gravity;

    /// <summary>
    /// The player's speed downward after one update of <paramref name="medium"/>'s gravity: how it gains, and where
    /// the gain stops, is the game's to say.
    /// </summary>
    /// <param name="speed">Their speed downward.</param>
    /// <param name="medium">What they move in.</param>
    /// <returns>The speed downward after it.</returns>
    /// <remarks>Plainly the medium's gravity added, up to its limit of a fall.</remarks>
    protected virtual Pixels AfterGravity(Pixels speed, PlayerMedium medium)
    {
        Pixels limit = medium.FallSpeedLimit;
        Pixels faster = speed + medium.Gravity;
        return faster > limit ? limit : faster;
    }

    /// <summary>
    /// The upward speed a jump from the ground, or off a wall, starts with now, for a body launched in
    /// <paramref name="form"/>. It is that of the medium the lowest row of that body lies in, about the player's
    /// middle, asked afresh: the body a jump is made in is not as tall as the one that stood, so its feet can be clear
    /// of a shallow liquid the standing feet were in, and the jump is then one through air.
    /// </summary>
    /// <param name="offWall">Whether it is a jump off a wall; otherwise from the ground.</param>
    /// <param name="form">The form the body is launched in, by its name.</param>
    /// <returns>The speed, upward more than nothing.</returns>
    public virtual Pixels LaunchSpeed(bool offWall, string form)
    {
        PlayerMedium medium = MediumBelow(form);
        return offWall
            ? (JumpsAreBoosted ? medium.BoostedWallJumpSpeed : medium.WallJumpSpeed)
            : (JumpsAreBoosted ? medium.BoostedJumpSpeed : medium.JumpSpeed);
    }

    /// <summary>
    /// Moves the player across by their speed and dash. On the ground they climb slopes, which take their share of the
    /// move; the state they are in then presses them to the ground (<see cref="PressToGround"/>). Meeting a wall stops
    /// them and ends their momentum.
    /// </summary>
    /// <param name="byDashAlone">Whether only a dash's speed carries the player this update, their own speed left as it is.</param>
    /// <returns>How the move went.</returns>
    [ModName("move_across_by_speed")]
    public virtual MoveResult MoveAcross(bool byDashAlone = false) => MoveAcrossAt(byDashAlone ? Travel.Toward(DashSpeed) : SpeedAcross);

    /// <summary>
    /// Moves the player across by <paramref name="speed"/>, leftward when it is negative, as their own speed and
    /// dash move them (<see cref="MoveAcross"/>): slowed as they are slowed, and stopped at a wall, which ends
    /// their momentum. What carries the player by their speed and dash another way than those would go moves them
    /// so: a throw carries both the way they are thrown.
    /// </summary>
    /// <param name="speed">The speed, in pixels an update, before the liquid and whatever clings to them slow it.</param>
    /// <returns>How the move went.</returns>
    internal virtual MoveResult MoveAcrossAt(Pixels speed)
    {
        MoveResult result = MoveAcrossBy(Slowed(InLiquid(speed)));
        if (result.Blocked)
            StopAcross();
        return result;
    }

    /// <summary>
    /// Moves the player across by a distance, leftward when it is negative, whatever their speed: every move of
    /// their own across is one of these. Slopes ahead take their share of it, an active body power clears the way
    /// first, and the body moves as the game has it move. A state that moves the player by a speed of its own, and
    /// not their speed across, moves them so.
    /// </summary>
    /// <param name="reach">How far they set out to go, before slopes and before what a block carries them by.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveAcrossBy(Pixels reach)
    {
        _reachAcross = reach.Abs();

        // What a block that carries gave the player this update is part of this move, and is taken once.
        Pixels carried = _blockMove.X;
        _blockMove = _blockMove with { X = Pixels.Zero };
        Pixels distance = AtMostAcross(OverSlopes(reach) + carried);
        TriedToMoveAcross |= !(reach + carried).IsZero;

        // The slopes take their share of how far the player goes, not of how far ahead the move is tried, which is
        // capped as the move is: tried further, it could be stopped by what lies behind a wall's face. A move of
        // nothing is tried the way their speed would carry them; and solids are felt for that way however far what
        // carries them sends them the other way.
        Facing ownWay = reach.IsZero ? Travel : reach.IsNegative ? Facing.Left : Facing.Right;
        MoveResult result = MoveBodyAcross(distance, BodyMoves, triedAs: AtMostAcross(reach + carried), stillToward: Travel, clearsWay: true, feltToward: ownWay);
        if (result.PutOnSlope)
            _putOnSlope = true;
        OnBodyMoved(across: true, distance, result.Moved);
        return result;
    }

    /// <summary>
    /// A distance across with no more whole pixels to it, either way, than one move of the player's may have
    /// (<see cref="PlayerValues.MostWholeAcross"/>), its part of a pixel kept: their own speed and what they are given
    /// to move by, together.
    /// </summary>
    /// <param name="distance">How far they would go, leftward when less than nothing.</param>
    /// <returns>The distance capped.</returns>
    protected virtual Pixels AtMostAcross(Pixels distance) =>
        distance.WithWhole(Math.Clamp(distance.Whole, -Values.MostWholeAcross, Values.MostWholeAcross));

    /// <summary>
    /// What is given the player to move by on this update, over and above their own movement: by the blocks they
    /// stood in as it began (across by one that carries, down by one that pulls), and by whatever outside them moves
    /// them before their own move (<see cref="MoveFromOutside"/>), each adding to it. Each part is made part of the
    /// player's own move that way as it is made, once; what their state made no move of is moved by itself once they
    /// have moved.
    /// </summary>
    private PixelOffset _blockMove;

    /// <summary>
    /// The blocks the player was in as this update began (<see cref="BlocksStoodIn"/>), by the body their form had
    /// just given them and before they or anything else moved: it is these that carry, pull and hurt them on this
    /// update, wherever their move then takes them.
    /// </summary>
    private List<Block> _stoodIn = [];

    /// <summary>
    /// Takes what a block that pulls gave the player to go down by this update, to be part of the move being made:
    /// the player's own moves down take it themselves, and a state that moves the player up or down by a distance of
    /// its own adds it to that distance.
    /// </summary>
    /// <returns>How far down it is; 0 for no pull.</returns>
    public virtual Pixels TakeBlockPull()
    {
        Pixels pull = _blockMove.Y;
        _blockMove = _blockMove with { Y = Pixels.Zero };
        return pull;
    }

    /// <summary>
    /// Moves the player by what they were given to move by up or down on this update alone, from rest, for a state in
    /// which that outranks their own speed, as a bouncing low form goes by sand's pull and not by its
    /// rebound: their speed up and down is let go, and a move given downward goes a pixel further, as a press to the
    /// ground does.
    /// </summary>
    /// <returns>How the move went, and whether it was down, so that what stopped it is ground; null when nothing was given that way, and nothing is moved.</returns>
    public virtual (MoveResult Move, bool Downward)? MoveByGivenAlone()
    {
        if (_blockMove.Y.IsZero)
            return null;
        FallFromRest();
        return MoveByGiven();
    }

    /// <summary>
    /// Moves the player by what they were given to move by up or down on this update, and by nothing of their own
    /// speed, which is kept: for an update on which their speed does not move them, as the first of a jump. A move
    /// given downward goes a pixel further, as a press to the ground does.
    /// </summary>
    /// <returns>How the move went, and whether it was down, so that what stopped it is ground; null when nothing was given that way, and nothing is moved.</returns>
    public virtual (MoveResult Move, bool Downward)? MoveByGiven()
    {
        if (_blockMove.Y.IsZero)
            return null;
        Pixels given = TakeBlockPull();
        bool downward = !given.IsNegative;
        return (MoveDownBy(downward ? given + Pixels.FromWhole(1) : given), downward);
    }

    /// <summary>
    /// Called as one of the player's own shots ends where it is, leaving what its ending leaves: stopped by terrain,
    /// spent on what it struck, or run out. One that only leaves the room, or is spent as a dud, is not told. A game
    /// in which that changes something of the player says so here.
    /// </summary>
    /// <param name="shot">The shot, still in the room where it ends.</param>
    public virtual void OnShotEnded(Projectile shot)
    {
    }

    /// <summary>
    /// Something one of the player's shots hit has turned it another way: the player is told
    /// (<see cref="OnShotTurned"/>), and then the shot, which says what becomes of it (<see cref="Projectile.OnTurned"/>).
    /// </summary>
    /// <param name="shot">The shot, where it was turned and not yet sent on.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    public virtual void TurnShot(Projectile shot, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(shot);
        OnShotTurned(shot);
        shot.OnTurned(this, across, down);
    }

    /// <summary>
    /// Called as a shot of <paramref name="weapon"/> has been launched from the player's weapons, with the
    /// projectiles it launched, which count in their pool by now (<see cref="ShotPools"/>) and have not yet had a
    /// turn. A game in which firing changes something of the player, or of the shot as it starts, says so here.
    /// </summary>
    /// <param name="weapon">The weapon fired.</param>
    /// <param name="shots">The projectiles of the one shot, already in the room.</param>
    protected internal virtual void OnFired(WeaponStats weapon, IReadOnlyList<Projectile> shots)
    {
    }

    /// <summary>
    /// Called as something a shot of the player's has hit turns it another way (<see cref="World.ITurnsShots"/>), before
    /// the shot is launched anew that way or says what else becomes of it. A game in which a turned shot sets off
    /// otherwise than a fired one says so here.
    /// </summary>
    /// <param name="shot">The shot, where it was turned and not yet sent on.</param>
    protected internal virtual void OnShotTurned(Projectile shot)
    {
    }

    /// <summary>
    /// Called as the room the player is in is left, before they are taken out of it: their shots are still in it,
    /// and go with it. A game in which something of them outlasts the room says so here.
    /// </summary>
    /// <param name="room">The room being left, still whole.</param>
    protected internal virtual void OnLeavingRoom(Room room)
    {
    }

    /// <summary>
    /// Called each time the player's own movement has moved their body along one axis: how far it set out to go,
    /// negative leftward or upward, and how far it went. A game that keeps a record of their moves keeps it here.
    /// </summary>
    /// <param name="across">Whether the move was across; otherwise up or down.</param>
    /// <param name="asked">How far it set out to go.</param>
    /// <param name="moved">How far it went before anything stopped it.</param>
    protected virtual void OnBodyMoved(bool across, Pixels asked, Pixels moved)
    {
    }

    /// <summary>
    /// The speed a shot of <paramref name="weapon"/> leaves at, fired the way given (-1, 0 or 1 across and down) with
    /// <paramref name="own"/> as its own speed, for a weapon whose shots inherit the player's movement: what a shot
    /// inherits is the game's rule.
    /// </summary>
    /// <param name="weapon">The weapon fired.</param>
    /// <param name="own">The shot's own speed.</param>
    /// <param name="across">The way it is fired across: 1 right, -1 left, 0 neither.</param>
    /// <param name="down">The way it is fired up or down: 1 down, -1 up, 0 neither.</param>
    /// <returns>The speed it leaves at.</returns>
    /// <remarks>Plainly a shot fired the way the player is moving has their speed across added to its own.</remarks>
    public virtual PixelVelocity ShotVelocity(WeaponStats weapon, PixelVelocity own, int across, int down) =>
        across != 0 && !SpeedAcross.IsZero && SpeedAcross.IsNegative == across < 0 ? own.WithX(own.X + SpeedAcross) : own;

    /// <summary>Moves the player down by their speed, upward when it is negative.</summary>
    /// <returns>How the move went.</returns>
    [ModName("move_down_by_speed")]
    public virtual MoveResult MoveDown()
    {
        Pixels distance = InLiquid(Velocity.Y) + TakeBlockPull();
        MoveResult result = MoveDownBy(distance, clearsWay: true);
        if (result.Blocked)
            BeGivenSpeed(Velocity.WithY(Pixels.Zero));
        return result;
    }

    /// <summary>
    /// Moves the player down by a distance, upward when it is negative, whatever their speed: every move of their
    /// own up or down is one of these. A move of some distance that no solid stopped ends the hold sloped ground had
    /// taken of them.
    /// </summary>
    /// <param name="distance">How far, negative upward.</param>
    /// <param name="clearsWay">Whether an active body power first clears the way, as a move by the player's own speed does.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveDownBy(Pixels distance, bool clearsWay = false)
    {
        // A block that stops outright the bearer of an active body power is not entered by a move down, unless they
        // are on the way up, a rise slowed past its top among it: the move goes nowhere, and is stopped as by ground.
        if (distance > Pixels.Zero && !IsRising && IsStoppedOutrightBelow(distance))
        {
            (_groundStoppedMove, _stoppedOnTile) = (true, null);
            OnBodyMoved(across: false, distance, Pixels.Zero);
            return new MoveResult(Pixels.Zero, true, true, null);
        }

        if (clearsWay)
            ClearWay(Pixels.Zero, distance);
        MoveResult result = MoveBodyDown(distance, BodyMoves);
        if (!distance.IsZero && result.BlockedBy is null)
            _putOnSlope = false;
        if (result.PutOnSlope)
            _putOnSlope = true;
        if (result.BlockedByTerrain && !distance.IsNegative)
            (_groundStoppedMove, _stoppedOnTile) = (true, result.StoppedByTile);
        OnBodyMoved(across: false, distance, result.Moved);
        return result;
    }

    /// <summary>How far the player last set out to move across, before any slope took its share.</summary>
    private Pixels _reachAcross;

    /// <summary>
    /// Whether a move across has put the player where sloped ground holds them under their middle, and no move up or
    /// down has been made since. Only a body whose moves are tried where they end is ever put so.
    /// </summary>
    private bool _putOnSlope;

    /// <summary>
    /// Presses a player on the ground down onto it once they have moved across: down by as far as they set out to move
    /// across this update and one pixel more, stopping at ground. Returns whether ground stopped them; when it did not
    /// they have walked off it, and are already that far down. A body power that clears its way clears the press's
    /// too, so ground it breaks does not stop them. A block that pulls takes the place of the press: the
    /// player goes down by what it gave them this update as one standing still does (<see cref="StandingSink"/>),
    /// and is on the ground if that was stopped or the block holds them up. A player standing in something that holds
    /// them up without being solid and gives them no pull is pressed as any player is, and held by it where the press
    /// reaches it, as the cartridge's press meets quicksand's surface ($84:B4C4).
    /// </summary>
    /// <returns>Whether ground stopped them.</returns>
    public virtual bool PressToGround() => Press().OnGround;

    /// <summary>
    /// The press itself (<see cref="PressToGround"/>), saying both whether the player is on the ground after it and
    /// whether the move it made was stopped. The two differ for a player something takes upward: they stand as they
    /// stood, on the ground, and the move up is stopped only by what is above them. What goes by whether the
    /// player's move met anything, as a throw kept low does, asks the second.
    /// </summary>
    /// <returns>Whether they are on the ground after it, and whether the move was stopped.</returns>
    internal virtual (bool OnGround, bool Stopped) Press()
    {
        // Pressed onto the ground, they are on the way down no more.
        (bool OnGround, bool Stopped) pressed = PressOnce();
        if (pressed.OnGround)
            EndFall();
        return pressed;
    }

    /// <summary>The press itself, before what it found is taken as the player's (<see cref="Press"/>).</summary>
    /// <returns>Whether they are on the ground after it, and whether the move was stopped.</returns>
    protected virtual (bool OnGround, bool Stopped) PressOnce()
    {
        if (!_blockMove.Y.IsZero)
        {
            Pixels given = TakeBlockPull();

            // Taken upward, they go up by as much and stand as they stood: nothing is felt for beneath them, so one
            // who rides something rising does not walk off it.
            if (given.IsNegative)
                return (true, MoveDownBy(given).Blocked);

            bool held = MoveDownBy(StandingSink(given)).Blocked | StandsInBlockThatHoldsUp();
            return (held, held);
        }
        // One whom sloped ground has just taken hold of is pressed down one pixel only. The press meets the ground as
        // any move of the body does: a body power that clears its way breaks what it can of the ground it is pressed
        // onto, and a player pressed onto nothing else has walked off it. A press that reaches what holds up what
        // stands in it, as quicksand's surface, lands there.
        Pixels distance = _putOnSlope ? Pixels.FromWhole(1) : _reachAcross + Pixels.FromWhole(1);
        if (PressHeldBySurface(distance) is { } landing)
        {
            MoveDownBy(landing, clearsWay: true);
            return (true, true);
        }

        bool stopped = MoveDownBy(distance, clearsWay: true).Blocked;
        return (stopped, stopped);
    }

    /// <summary>
    /// How far a press down by <paramref name="distance"/> goes when it carries the bottom row of the player's body
    /// into a block that pulls down and yet holds up what stands in it, as quicksand's surface does, though it is not
    /// solid: the press lands there, held to the block's limit for one standing still (<see cref="BlockType.StandingLimit"/>)
    /// and by the whole of it for one on the way up or down, as one a knockback throws is.
    /// Null for a press that reaches no such block.
    /// </summary>
    /// <param name="distance">How far the press would go down; nothing or less reaches no block.</param>
    /// <returns>How far the press goes; null where no such surface holds it.</returns>
    protected virtual Pixels? PressHeldBySurface(Pixels distance)
    {
        if (distance <= Pixels.Zero)
            return null;
        PixelRect body = BodyRect;
        int below = body.Bottom, reached = body.Bottom - 1 + ((Position.Y + distance).Whole - Position.Y.Whole);
        if (reached < below)
            return null;
        Pixels? held = null;
        foreach (Block under in Room.Terrain.BlocksIn(new PixelRect(body.Left, below, body.Width, reached - below + 1)))
        {
            if (under.Type.Contact != BlockContact.PullsDown || !under.Type.HoldsUp || !ActsNow(under))
                continue;
            Pixels limit = under.Type.StandingLimit;
            Pixels landing = !IsFalling && !IsRising && limit > Pixels.Zero && distance > limit ? limit : distance;
            held = held is { } other && other < landing ? other : landing;
        }

        return held;
    }

    /// <summary>
    /// A distance across after the slopes ahead have taken their share of it. A player with no speed up or down, about
    /// to carry the leading edge of their body into sloped ground, moves only the share of the distance each such
    /// slope lets through, at each slope in turn, one that lets the whole of it through among them; where the game's
    /// rules say so the distance is counted in 256ths of a pixel, the finer part dropped
    /// (<see cref="Core.PlayRules.SlopeSharesCountedIn256ths"/>). Every move
    /// of the player's own across takes it (<see cref="MoveAcrossBy"/>), and so does one a game's player makes
    /// besides, by the body they have as it is made.
    /// </summary>
    /// <param name="distance">How far they set out to go, leftward when less than nothing.</param>
    /// <returns>The distance left.</returns>
    protected virtual Pixels OverSlopes(Pixels distance)
    {
        if (distance.IsZero || !Velocity.Y.IsZero)
            return distance;
        PixelRect body = BodyRect;
        int target = (Position.X + distance).Whole;
        int leading = distance.IsNegative ? target - Values.HalfWidth : target + Values.HalfWidth - 1;
        bool coarsely = Room.Definition.PlayRules.SlopeSharesCountedIn256ths;
        foreach (int share in Room.Terrain.GroundSharesIn(leading, body.Top, body.Bottom))
        {
            if (!coarsely)
            {
                distance = distance.IsNegative ? -(-distance).Share(share, SlopeShape.WholeShare) : distance.Share(share, SlopeShape.WholeShare);
                continue;
            }

            long parts = ((long)distance.Whole * 256 + distance.Fraction / 256) * share;
            long whole = Math.DivRem(parts, Pixels.FractionsPerPixel, out long fraction);
            if (fraction < 0)
            {
                whole--;
                fraction += Pixels.FractionsPerPixel;
            }

            distance = Pixels.FromParts((int)whole, (int)fraction);
        }

        return distance;
    }

    /// <summary>
    /// Whether the player's move under gravity (<see cref="MoveDownUnderGravity"/>) would carry them downward now:
    /// by the speed they have and what they were given to go down by this update, together, and at rest too. It is
    /// the way of the move made that says what stops it, and not the player's own speed: ground stops a move
    /// downward, and so lands a player who rises by their own speed while a block pulls them down faster; a ceiling
    /// stops a move upward. A state that lands the player or ends their rise asks this before it moves them.
    /// </summary>
    public virtual bool GoesDownUnderGravity => !(InLiquid(Velocity.Y) + _blockMove.Y).IsNegative;

    /// <summary>
    /// Moves the player down by the speed they have, upward when it is negative, and lets gravity act on that speed
    /// for the next update. Stopped by a floor or a ceiling, their speed up and down is at rest. What holds the body
    /// up without being solid stops no move, but a move down that leaves the feet in it is stopped there all the same,
    /// the move kept, as on quicksand's surface; one on the way up passes through
    /// it, whatever a pull takes them down by.
    /// </summary>
    /// <param name="keepsSpeedWhenStopped">Whether a floor or ceiling that stops the move leaves the speed as gravity left it.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveDownUnderGravity(bool keepsSpeedWhenStopped = false)
    {
        Pixels distance = InLiquid(Velocity.Y) + TakeBlockPull();
        bool rising = IsRising;
        Fall();
        MoveResult result = MoveDownBy(distance, clearsWay: true);
        if (!result.Blocked && !rising && !distance.IsNegative && StandsInBlockThatHoldsUp())
            result = result with { Blocked = true };
        if (result.Blocked && !keepsSpeedWhenStopped)
            FallFromRest();
        return result;
    }

    /// <summary>
    /// Steers the player for one update in the air by <paramref name="moves"/> and moves them across. Steered with
    /// neither direction held, they stop across at once and do not move across this update: no move across is made
    /// at all, so whatever they were given to move by across (<see cref="MoveFromOutside"/>, a block that carries)
    /// is lost with it. Unsteered or reversing, they carry on. Returns the move, or null when there was none.
    /// </summary>
    /// <param name="moves">The move values of what the player is doing.</param>
    /// <returns>How the move across went; null where none was made.</returns>
    public virtual MoveResult? SteerAndMoveInAir(MoveValues moves)
    {
        SteerInAir(moves);
        bool directionHeld = _input.IsHeld(GameAction.Left) || _input.IsHeld(GameAction.Right);
        if (Steering == Steering.Steered && !directionHeld)
        {
            ComeToRest();
            _blockMove = _blockMove with { X = Pixels.Zero };
            return null;
        }

        return MoveAcross();
    }

    /// <summary>
    /// Sets the player's steering afresh as they take up a stance in the air: unsteered while a dash still carries
    /// them, and otherwise steered. Their speed is left as it is.
    /// </summary>
    public virtual void SteerAfresh() => Steering = DashSpeed.IsZero ? Steering.Steered : Steering.Unsteered;

    /// <summary>
    /// Notes what is held on an update the player does not play, as a screen laid over play passes it by: whether
    /// the jump was held is taken from it for their next update of play, and how long it has been held stands as it
    /// was. So a jump held as play is taken up again goes on counting from where it stood, whatever was let go and
    /// pressed meanwhile.
    /// </summary>
    /// <param name="input">What is held on that update.</param>
    public virtual void NoteHeld(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _jumpWasHeld = input.IsHeld(GameAction.Jump);
    }

    /// <summary>
    /// Counts what is held on an update the player is shown and does not play, as a passage between rooms shows them on
    /// its waits and its fades: how long the jump has been held goes on counting, as at the end of an update of play,
    /// and what of the game's player goes on as they are drawn goes on (<see cref="WhileShownUnplayed"/>).
    /// </summary>
    /// <param name="input">What is held on that update.</param>
    public virtual void CountHeldWhileShown(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        CountJumpHeld(input);
        WhileShownUnplayed();
    }

    /// <summary>
    /// Called on each update the player is shown and does not play (<see cref="CountHeldWhileShown"/>): what of the
    /// game's player goes on as they are drawn goes on then too, as the effects of their own that they count down.
    /// </summary>
    /// <remarks>Plainly nothing.</remarks>
    protected virtual void WhileShownUnplayed()
    {
    }

    /// <summary>
    /// Delivers the hit of each body power that clears its way (<see cref="BodyPower.ClearsWay"/>) to the blocks in
    /// the way of a move, before the player makes it: a body that is a weapon breaks what it can as it meets it, and
    /// is not stopped by what it breaks.
    /// </summary>
    /// <param name="across">How far the move goes across, leftward when less than nothing.</param>
    /// <param name="down">How far it goes down, upward when less than nothing.</param>
    protected virtual void ClearWay(Pixels across, Pixels down)
    {
        if (!_bodyPowers.Any(power => power.ClearsWay))
            return;
        int stepsAcross = (Position.X + across).Whole - Position.X.Whole, stepsDown = (Position.Y + down).Whole - Position.Y.Whole;
        if (stepsAcross == 0 && stepsDown == 0)
            return;
        PixelRect body = BodyRect;
        var way = new PixelRect(
            stepsAcross < 0 ? body.Left + stepsAcross : stepsAcross > 0 ? body.Right : body.Left,
            stepsDown < 0 ? body.Top + stepsDown : stepsDown > 0 ? body.Bottom : body.Top,
            stepsAcross != 0 ? Math.Abs(stepsAcross) : body.Width,
            stepsDown != 0 ? Math.Abs(stepsDown) : body.Height);
        foreach (BodyPower power in _bodyPowers)
        {
            if (power.ClearsWay)
                Room.Terrain.TakeHit(power.Hit with { Source = this }, way, atOnce: true, breaks: type => BodyBreaks(power, type));
        }
    }

    /// <summary>
    /// Whether a wall lies within <paramref name="reach"/> pixels of the player's body on the given side. Sloped ground
    /// that holds things up by their middle is no wall.
    /// </summary>
    /// <param name="side">The side of the player the wall would be on.</param>
    /// <param name="reach">How far from the body's edge it may be, in pixels.</param>
    /// <returns>Whether one does.</returns>
    public virtual bool IsWithinReachOfWall(Facing side, int reach)
    {
        PixelRect body = BodyRect;
        var beside = side == Facing.Left
            ? new PixelRect(body.Left - reach, body.Top, reach, body.Height)
            : new PixelRect(body.Right, body.Top, reach, body.Height);
        return !Room.Mover.IsFree(beside, this, MoveOptions.Plain with { Slopes = SlopeTreatment.IgnoreMiddleHeld });
    }

    /// <summary>Whether the input holds anything that aims the weapon. A game with aiming actions of its own counts them here.</summary>
    public virtual bool AimIsHeld => _input.IsHeld(GameAction.Up) || _input.IsHeld(GameAction.Down);

    /// <summary>Sets the player's aim from what is held, by the game's own rule for it.</summary>
    /// <remarks>Plainly up, down in the air, or a diagonal with a way across held, and forward otherwise.</remarks>
    public virtual void AimFromInput()
    {
        bool up = Input.IsHeld(GameAction.Up), down = Input.IsHeld(GameAction.Down) && !IsOnGround;
        Aim = up ? (Intent != 0 ? Aim.DiagonalUp : Aim.Up) : down ? (Intent != 0 ? Aim.DiagonalDown : Aim.Down) : Aim.Forward;
    }

    /// <summary>The state machine, once the player has entered a room.</summary>
    protected virtual StateMachine<Player> States => _states ?? throw new InvalidOperationException("The player is not in a room.");

    /// <summary>
    /// Moves the player by whatever the blocks gave them to move by this update that their state made no move of: a
    /// state that moved them neither across nor down is carried and pulled all the same, by a move of its own, and one
    /// with no speed up or down is pulled as one standing still is.
    /// </summary>
    protected virtual void MoveByWhatBlocksLeft()
    {
        if (!_blockMove.X.IsZero)
        {
            Pixels across = AtMostAcross(_blockMove.X);
            _blockMove = _blockMove with { X = Pixels.Zero };
            OnBodyMoved(across: true, across, MoveBodyAcross(across, BodyMoves).Moved);
        }

        if (!_blockMove.Y.IsZero)
        {
            Pixels pull = TakeBlockPull();
            Pixels down = Velocity.Y.IsZero ? StandingSink(pull) : pull;
            OnBodyMoved(across: false, down, MoveBodyDown(down, BodyMoves).Moved);
        }
    }

    /// <summary>
    /// Notes what the blocks the player is in give them to move by on this update (<see cref="_blockMove"/>): one
    /// that carries, across, and one that pulls, down; of several, the last of them from their feet up, as the
    /// blocks the player is in are asked in turn, each giving them what it gives in place of what the one before gave.
    /// What such a block does to their speed and their momentum it does now.
    /// </summary>
    protected virtual void NoteBlocksStoodIn()
    {
        Pixels across = Pixels.Zero, down = Pixels.Zero;
        foreach (Block block in _stoodIn)
        {
            Pixels speed = block.Type.ContactSpeed;
            if (block.Type.Contact == BlockContact.Carries)
            {
                // Level means slower than a pixel an update up or down, whichever way: a slow rise is still carried.
                if (block.Type.CarriesOnlyLevel && Velocity.Y.Abs().Whole != 0)
                    continue;
                across = speed;
            }
            else if (block.Type.Contact == BlockContact.PullsDown)
            {
                BlockType pulling = block.Type;
                if (pulling.StopsMomentum)
                {
                    // It ends the dash's speed with the momentum, and leaves of the player's own speed across what the
                    // game's player keeps there, which plainly is none.
                    LoseMomentumToBlock();
                    Pixels kept = SpeedKeptWhereMomentumIsTaken(Velocity.X.Abs());
                    Velocity = Velocity.WithX(Velocity.X.IsNegative ? -kept : kept);
                }
                if (pulling.PullsFeetOnly && !block.Rect.Overlaps(FeetRect))
                    continue;
                bool eased = pulling.EasedBy.Count > 0 && Inventory.CanAny(pulling.EasedBy);
                // Moving up or down is having a speed either way, or being on the way up or down though at rest: a low
                // form whose rebound has no speed rises still.
                bool moving = Velocity.Y != Pixels.Zero || IsRising || IsFalling;
                Pixels pull = moving
                    ? (eased ? pulling.Eased.MovingContactSpeed : pulling.MovingContactSpeed)
                    : (eased ? pulling.Eased.ContactSpeed : speed);
                // A rise is held to the limit, as the cartridge's sand weighs it: by its speed in 256ths of a pixel and
                // with no sign, so that one gravity has slowed past rest, its speed below nothing, is past the limit too
                // and rises at the limit, as a low form rising still from its rebound does ($84:B45A).
                Pixels limit = eased ? pulling.Eased.RiseLimit : pulling.RiseLimit;
                Pixels rise = -Velocity.Y;
                if (limit > Pixels.Zero && IsRising && (rise.IsNegative || rise.WithFraction(rise.Fraction & 0xFF00) > limit))
                    BeGivenSpeed(Velocity.WithY(-limit));
                down = pull;
            }
        }

        _blockMove = new PixelOffset(across, down);
    }

    /// <summary>
    /// Whether a move down by <paramref name="distance"/> would leave the bottom row of the player's body, or a move up
    /// its top row, in a block that stops outright the bearer of a body power they have active
    /// (<see cref="BlockType.StopsBodyPowers"/>).
    /// </summary>
    /// <param name="distance">The move, upward when less than nothing.</param>
    /// <returns>Whether it would.</returns>
    protected virtual bool IsStoppedOutrightBelow(Pixels distance)
    {
        if (!_bodyPowers.Any(power => power.IsActive))
            return false;
        PixelRect body = BodyRect;
        int row = (distance.IsNegative ? body.Top : body.Bottom - 1) + ((Position.Y + distance).Whole - Position.Y.Whole);
        foreach (Block under in Room.Terrain.BlocksIn(new PixelRect(body.Left, row, body.Width, 1)))
        {
            if (_bodyPowers.Any(power => power.IsActive && under.Type.StopsBodyPowers.Contains(power.Name)))
                return true;
        }

        return false;
    }
}
