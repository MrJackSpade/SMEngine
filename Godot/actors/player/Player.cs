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
public abstract partial class Player : Node2D, IRoomEntity, IHittable, IHasModCode, INamesModCode
{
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
    /// player holds still landing out of it (<see cref="PlayerDecisions.LandingHoldsStill"/>), their speed across is not brought
    /// to rest, and they hold still while they settle.
    /// </summary>
    /// <param name="from">The state the landing ends.</param>
    /// <returns>The state to go on into, which the player has yet to enter.</returns>
    public virtual StandingState Landed(PlayerState from)
    {
        bool still = Decides(PlayerDecisions.LandingHoldsStill) && from.MayLandStill(this);
        Land(Velocity.Y, keepsSpeedAcross: still);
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
    /// How many updates each picture of <paramref name="turn"/> is held: the player's turn pictures
    /// (<see cref="Engine.Values.PlayerValues.TurnPictures"/>), unless the game's rules of movement in force say otherwise.
    /// </summary>
    /// <param name="turn">The turning state being entered, on the ground or in the air.</param>
    /// <returns>How many updates each picture is held, in order.</returns>
    public virtual int[] TurnPicturesFor(PlayerState turn) => Values.TurnPictures;

    /// <summary>The answer to <paramref name="decision"/> as things stand in the player's room (<see cref="DecisionAnswers"/>).</summary>
    /// <param name="decision">The question, one of <see cref="PlayerDecisions"/> or of the game's own.</param>
    /// <returns>The answer.</returns>
    public virtual bool Decides(Decision decision) => Room.Session.Decisions.To(decision, Room);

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
    /// been fitted (<see cref="MediumBelow"/>), as the game sizes the change by the pose it takes.
    /// </summary>
    /// <param name="asChangeBegins">Whether the picture asked for is the first of a change the player now begins.</param>
    /// <param name="inForm">The form the change begun takes, for the first picture of a change of posture; null otherwise.</param>
    /// <returns>How many updates longer; 0 for no longer.</returns>
    public virtual int PictureHold(bool asChangeBegins, string? inForm = null)
    {
        PlayerMedium medium = inForm is null ? Medium : MediumBelow(inForm);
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
    /// The player's speed, apart from any dash. Across, a state that steers keeps it as a size carried the way the
    /// player travels (<see cref="Steer"/>); a state that throws the player about sets it outright.
    /// </summary>
    public virtual PixelVelocity Velocity
    {
        get => _velocity;
        set
        {
            // An upward speed is a rise. A speed left as it was keeps what it was: a rise that gravity has brought to
            // rest, or past it, is still a rise until the state the player is in turns it into a fall.
            IsRising = value.Y.IsNegative || (value.Y == _velocity.Y && IsRising);
            IsAdrift = IsAdrift && value.Y == _velocity.Y;
            _velocity = value;
        }
    }

    /// <summary>What <see cref="Velocity"/> says; set here directly where whether the player rises or falls is said beside it.</summary>
    private PixelVelocity _velocity;

    /// <summary>
    /// Whether the player is on the way up. Gravity slowing a rise to rest, or past it, does not end it: the state
    /// the player is in does, at the top (<see cref="TurnAtTop"/>), and so does anything that stops them.
    /// </summary>
    public virtual bool IsRising { get; private set; }

    /// <summary>
    /// Whether the player is adrift: left in the air neither rising nor falling, by something that put them there
    /// without starting a fall. Gravity draws an adrift player down as it wears a rise away, with no fastest fall,
    /// and there is no top for a state to turn into a fall: they are adrift until they land, or until something gives
    /// them a rise, a fall or a speed up or down of its own.
    /// </summary>
    public virtual bool IsAdrift { get; private set; }

    /// <summary>
    /// Whether the player is on the way down, at rest too: from a fall from rest (<see cref="FallFromRest"/>) until
    /// they land, are pressed onto the ground, drift or rise. Being on the way down is kept apart from the speed: one
    /// falling from rest is pulled by sand as one who moves, and is not held at its surface as one who stands still.
    /// </summary>
    public virtual bool IsFalling { get; private set; }

    /// <summary>Leaves the player adrift, at rest up and down.</summary>
    public virtual void Drift()
    {
        _velocity = _velocity.WithY(Pixels.Zero);
        (IsRising, IsAdrift, IsFalling) = (false, true, false);
    }

    /// <summary>Whether gravity has slowed the player's rise past rest, so that it is due to become a fall.</summary>
    public virtual bool IsPastTop => IsRising && _velocity.Y > Pixels.Zero;

    /// <summary>Starts the player rising at <paramref name="speed"/>.</summary>
    /// <param name="speed">The speed upward, in pixels an update.</param>
    public virtual void Rise(Pixels speed)
    {
        _velocity = _velocity.WithY(-speed);
        (IsRising, IsAdrift, IsFalling) = (true, false, false);
    }

    /// <summary>Turns the player's way up or down to down, the size of their speed kept: a rise becomes a fall as fast.</summary>
    public virtual void HeadDown()
    {
        _velocity = _velocity.WithY(_velocity.Y.Abs());
        (IsRising, IsAdrift, IsFalling) = (false, false, true);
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
        (IsRising, IsAdrift, IsFalling) = (false, false, true);
    }

    /// <summary>
    /// The speed the player came down onto their feet at on this update, as gravity left it; none when they did not,
    /// or came down in some other way.
    /// </summary>
    public virtual Pixels LandingSpeed { get; private set; }

    /// <summary>The size of the speed the player came down at this update, the way they were held to be going (<see cref="HeldSpeedUpOrDown"/>).</summary>
    private Pixels _landingHeld;

    /// <summary>
    /// The size of the player's speed up or down the way they are held to be going: a fall's is its speed downward; a
    /// rise's, and that of a player adrift, its speed upward, which is less than nothing once gravity has worn it
    /// past rest and they come down.
    /// </summary>
    public virtual Pixels HeldSpeedUpOrDown => IsRising || IsAdrift ? -_velocity.Y : _velocity.Y;

    /// <summary>
    /// Whether the player's speed up or down reads as at least <paramref name="whole"/> whole pixels an update, as
    /// the game reads speeds (<see cref="ISpeedReadings.ReachesWhole"/>). What asks how fast they rise or fall asks this.
    /// </summary>
    /// <param name="whole">The whole pixels an update it must read as.</param>
    /// <returns>Whether it does.</returns>
    public virtual bool MovesUpOrDownAtLeast(int whole) => Readings.ReachesWhole(HeldSpeedUpOrDown, whole);

    /// <summary>Whether the speed the player came down at this update reads as at least <paramref name="whole"/> whole pixels an update, read the same way.</summary>
    /// <param name="whole">The whole pixels an update it must read as.</param>
    /// <returns>Whether it does.</returns>
    public virtual bool LandedAtLeast(int whole) => Readings.ReachesWhole(_landingHeld, whole);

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
        _landingHeld = IsRising || IsAdrift ? -speed : speed;
        _cameDown = true;
        FallFromRest();
        if (keepsSpeedAcross)
            IsFalling = false;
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
        IsFalling = false;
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
    protected virtual IConfiguration Configuration => Room.Session.Configuration;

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
        Room.Session.Definition.BodyMoves(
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
        return Noted(Room.Mover.MoveAcross(Body, distance, options, triedAs, stillToward, feltToward));
    }

    /// <summary>Moves the player's body down through the room's mover, upward when the distance is negative (<see cref="MoveBodyAcross"/>).</summary>
    /// <param name="distance">How far, upward when less than nothing.</param>
    /// <param name="options">How the body meets terrain and solids, as <see cref="BodyMoves"/>.</param>
    /// <returns>How the move went.</returns>
    public virtual MoveResult MoveBodyDown(Pixels distance, MoveOptions options) => Noted(Room.Mover.MoveDown(Body, distance, options));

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

    /// <summary>
    /// Moves the player's middle down by <paramref name="drop"/> whole pixels as they shrink into a smaller form, or as
    /// far as the room leaves room for: the smaller body's own drop, which only the room itself stops. A game says how
    /// the room is felt for.
    /// </summary>
    /// <remarks>Plainly by a move of the body down that only solid ground stops short.</remarks>
    /// <param name="drop">How far, in whole pixels.</param>
    protected internal virtual void DropIntoSmallerForm(int drop) =>
        MoveBodyDown(Pixels.FromWhole(drop), BodyMoves with { StoppedBySolids = false });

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

        return (Noted(Room.Mover.TryAcross(Body, distance, options, out PixelPosition rest)), rest);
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

        return (Noted(Room.Mover.TryDown(Body, distance, options, out PixelPosition rest, shapedAs, stillUp)), rest);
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

    /// <summary>Whether the player's feet are in the room's liquid, whatever their equipment makes of it.</summary>
    public virtual bool FeetAreInLiquid => Room.Liquid is { } liquid && IsIn(liquid, Feet);

    /// <summary>Whether a point of the player is in a liquid the player meets: one held back, as behind glass, is not met (<see cref="Liquid.IsMet"/>).</summary>
    /// <param name="liquid">The room's liquid.</param>
    /// <param name="point">The point, in the room, as the player's feet or head.</param>
    /// <returns>Whether it is.</returns>
    protected virtual bool IsIn(Liquid liquid, PixelPosition point) => liquid.IsMet && liquid.IsSubmerged(point);

    /// <summary>
    /// The speed the player last came down onto ground at, for a landing that is not on their feet. A state that
    /// brings the player down some other way than <see cref="Land"/> says so here.
    /// </summary>
    /// <param name="speed">The speed downward, in pixels an update.</param>
    public virtual void CameDownAt(Pixels speed)
    {
        LandingSpeed = speed;
        _landingHeld = IsRising || IsAdrift ? -speed : speed;
        _cameDown = true;
    }

    /// <summary>Whether the player's feet are in a liquid that hinders them.</summary>
    public virtual bool IsHinderedByLiquid => HinderingLiquid(Feet) is not null;

    /// <summary>Whether the top of the player's body is in a liquid that hinders them.</summary>
    public virtual bool IsWhollyInLiquid => HinderingLiquid(Head) is not null;

    /// <summary>The move values of the state named <paramref name="state"/>, in the medium the player is in.</summary>
    /// <param name="state">The name of the move values, as <see cref="PlayerState.RunningMoves"/>.</param>
    /// <returns>The values.</returns>
    public virtual MoveValues Moves(string state) => Medium.MovesFor(state);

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

    /// <summary>
    /// Adds to the ongoing damage the player takes this update, from something that is touching them. It is taken with
    /// the room's own, unless the player's equipment cancels its source.
    /// </summary>
    /// <param name="source">What does it, by the name the player's values cancel it by.</param>
    /// <param name="hundredths">How much it does on this update, in hundredths of a point of energy, 0 or more.</param>
    public virtual void AddOngoingDamage(string source, int hundredths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentOutOfRangeException.ThrowIfNegative(hundredths);
        if (!IsCancelled(source))
            _addedOngoing += hundredths;
    }

    /// <summary>Gives the player a body power, not yet active.</summary>
    /// <param name="power">The power, which the game keeps hold of to make it active.</param>
    public virtual void AddBodyPower(BodyPower power)
    {
        ArgumentNullException.ThrowIfNull(power);
        _bodyPowers.Add(power);
    }

    /// <summary>The player has come into a room: their values are read the first time, and their weapons are reset with the room.</summary>
    /// <param name="room">The room.</param>
    public virtual void EnterRoom(Room room)
    {
        _room = room;
        _medium = null;
        if (!_valuesLoaded)
        {
            _readings = room.Session.Definition.CreateSpeedReadings();
            _bodyReadings = room.Session.Definition.CreateBodyReadings();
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
        Velocity = velocity;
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
        _input = input;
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
        (LandingSpeed, _landingHeld) = (Pixels.Zero, Pixels.Zero);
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
            _addedOngoing = 0;
        else
            TakeOngoingDamage();
    }

    /// <summary>Whether a state said, on this update, that the player came down onto ground.</summary>
    private bool _cameDown;

    /// <summary>Whether terrain stopped a move down of the player's own on this update, and the tile that last did.</summary>
    private bool _groundStoppedMove;

    /// <summary>The tile that last stopped such a move, in room pixels; null when none has, or it was no single tile.</summary>
    private PixelRect? _stoppedOnTile;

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

    /// <summary>Leaves the liquid's splash, and asks for its sound, as the player's feet cross its surface either way.</summary>
    protected virtual void Splash()
    {
        Liquid? liquid = Room.Liquid;
        bool inLiquid = liquid is not null && IsIn(liquid, Feet);
        bool crossed = _feetWereInLiquid is bool before && before != inLiquid;
        _feetWereInLiquid = inLiquid;
        if (!crossed || liquid is null)
            return;
        if (liquid.Type.SplashEffect.Length > 0)
            Room.Spawn(Effect.Of(FrameTimeline.Read(Room.Content, liquid.Type.SplashEffect), new PixelPosition(Position.X, liquid.Surface)));
        string sound = inLiquid ? liquid.Type.SplashSound : liquid.Type.SplashOutSound;
        if (sound.Length > 0)
            Room.Session.Sounds.Request(sound, channel: "liquid");
        if (Room.TellsLooks)
            Room.Signal(inLiquid ? Engine.Looks.LookSignals.PlayerEnteredLiquid : Engine.Looks.LookSignals.PlayerLeftLiquid, new PixelPosition(Position.X, liquid.Surface), new Engine.Looks.LiquidFacts(liquid.TypeFile));
        OnSplashed(liquid, inLiquid);
    }

    /// <summary>
    /// Called as the player's feet have crossed a liquid's surface, once the splash is left and its sound asked for:
    /// what a game's player asks for here follows the splash's sound. The engine's player does nothing.
    /// </summary>
    /// <param name="liquid">The liquid whose surface was crossed.</param>
    /// <param name="entered">Whether the feet went into it; otherwise they came out.</param>
    protected virtual void OnSplashed(Liquid liquid, bool entered)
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
    /// What the input asks of a player who has a swing, plainly: standing or running, with what it needs, the press of
    /// its action swings (<see cref="SwingingState"/>). Null where it asks none.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The swing; null for none.</returns>
    protected virtual PlayerState? SwingAsked(PlayerState current)
    {
        if (Values.Swing is not { Action.Length: > 0 } swing || IsInputLockedFromState || current is not (StandingState or RunningState))
            return null;
        return _input.WasPressed(new GameAction(swing.Action)) && HasWhatItNeeds(swing.Needs ?? "") ? SwingingState.Of(this) : null;
    }

    /// <summary>Whether the player has dodged in the air since they last stood on the ground: one dodge is theirs until they land.</summary>
    private bool _dodgedInAir;

    /// <summary>
    /// What the input asks of a player who can dodge, plainly: in control, with what it needs, the press of its action
    /// dodges the way they face (<see cref="DodgingState"/>), once in the air until they next stand on the ground. Null
    /// where it asks none.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The dodge; null for none.</returns>
    protected virtual PlayerState? DodgeAsked(PlayerState current)
    {
        if (Values.DodgeAction is not { Length: > 0 } action || Values.DodgeUpdates is not > 0 || Values.DodgeSpeed is null)
            return null;
        if (IsOnGround)
            _dodgedInAir = false;
        if (IsInputLockedFromState || !current.InControl || !_input.WasPressed(new GameAction(action)) || !HasWhatItNeeds(Values.DodgeNeeds ?? ""))
            return null;
        if (!IsOnGround && _dodgedInAir)
            return null;
        _dodgedInAir = !IsOnGround;
        return DodgingState.Of(this, Facing == Facing.Right ? 1 : -1);
    }

    /// <summary>The updates left in which the jump pressed still jumps as from the ground, after walking off a floor.</summary>
    private Countdown _ledgeGrace;

    /// <summary>Begins the grace a player's values give them after walking off a floor (<see cref="PlayerValues.LedgeGraceUpdates"/>).</summary>
    internal virtual void BeginLedgeGrace()
    {
        if (Values.LedgeGraceUpdates is { } updates && updates > 0)
            _ledgeGrace = Countdown.Of(updates + 1);
    }

    /// <summary>The updates left for which a jump pressed in the air is kept for the landing (<see cref="PlayerValues.JumpPressBufferUpdates"/>).</summary>
    private Countdown _jumpPressKept;

    /// <summary>Keeps this update's press of the jump for a landing, where the player's values keep one, and counts down one kept.</summary>
    protected virtual void KeepJumpPress()
    {
        if (Values.JumpPressBufferUpdates is not { } kept || kept <= 0)
            return;
        _jumpPressKept = _input.WasPressed(GameAction.Jump) ? Countdown.Of(kept + 1) : _jumpPressKept.Stepped();
    }

    /// <summary>The most a dash's speed gets to now, by the player's values and what they can do.</summary>
    public virtual Pixels DashCapNow => Pixels.FromNumber(Values.DashBoostNeeds.Length > 0 && Inventory.Can(Values.DashBoostNeeds) ? Values.BoostedDashCap : Values.DashCap);

    /// <summary>Whether the player's dash is at its full speed.</summary>
    public virtual bool DashIsFull => !DashSpeed.IsZero && DashSpeed >= DashCapNow;

    /// <summary>The updates left for which a stored dash is kept.</summary>
    private Countdown _dashStored;

    /// <summary>Whether the player has a dash stored, to be launched by.</summary>
    public virtual bool HasStoredDash => _dashStored.IsRunning;

    /// <summary>
    /// Stores the player's dash, where it is at its full speed and their values let them store one
    /// (<see cref="PlayerValues.StoredDashUpdates"/>): it is kept for that long, whatever becomes of the dash itself.
    /// </summary>
    /// <returns>Whether it was stored.</returns>
    public virtual bool StoreDash()
    {
        if (Values.StoredDashUpdates is not { } updates || updates <= 0 || !DashIsFull)
            return false;
        _dashStored = Countdown.Of(updates);
        return true;
    }

    /// <summary>Spends the dash the player has stored.</summary>
    /// <returns>Whether there was one.</returns>
    public virtual bool SpendStoredDash()
    {
        bool had = HasStoredDash;
        _dashStored = Countdown.Over;
        return had;
    }

    /// <summary>
    /// What the input asks of a player who can store a dash, plainly: running with their dash at its full speed, down
    /// pressed stores it, and the state is then asked itself; on the ground with one stored, the jump pressed spends
    /// it and launches them (<see cref="LaunchedState"/>), ahead where the way ahead is held without up, and
    /// otherwise straight up. Null where it asks neither.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The state asked for; null for none.</returns>
    protected virtual PlayerState? StoredDashAsked(PlayerState current)
    {
        if (Values.StoredDashUpdates is not { } updates || updates <= 0 || IsInputLockedFromState)
            return null;
        if (current is RunningState && _input.WasPressed(GameAction.Down))
        {
            StoreDash();
            return null;
        }

        if (!HasStoredDash || !JumpPressed || current is not (StandingState or CrouchingState or RunningState))
            return null;
        SpendStoredDash();
        return _input.IsHeld(ActionAhead) && !_input.IsHeld(GameAction.Up)
            ? LaunchedState.Of(this, Facing == Facing.Right ? 1 : -1, 0)
            : LaunchedState.Of(this, 0, -1);
    }

    /// <summary>Whether the player may jump off a wall: their values say so and they have what it needs.</summary>
    public virtual bool MayWallJump => Values.CanWallJump == true && HasWhatItNeeds(Values.WallJumpNeeds ?? "");

    /// <summary>How many more times the player may jump again in the air before they next stand on the ground.</summary>
    public virtual int AirJumpsLeft => HasWhatItNeeds(Values.AirJumpNeeds ?? "") ? Math.Max(0, (Values.AirJumps ?? 0) - _airJumpsMade) : 0;

    /// <summary>How many times the player has jumped again in the air since they last stood on the ground, as the plain asking counts them.</summary>
    private int _airJumpsMade;

    /// <summary>
    /// The side of the player a wall they could jump off is on: one within their reach of it
    /// (<see cref="PlayerValues.WallJumpReach"/>), the side behind them looked at first. None with no wall so near.
    /// </summary>
    /// <returns>The side; null for no wall.</returns>
    public virtual Facing? WallToJumpFrom()
    {
        Facing behind = Facing.Opposite();
        return IsWithinReachOfWall(behind, Values.WallJumpReach) ? behind
            : IsWithinReachOfWall(Facing, Values.WallJumpReach) ? Facing
            : null;
    }

    /// <summary>
    /// What the jump pressed in the air asks of a player who is jumping, falling or jumping off a wall, plainly: with a
    /// wall within reach and the player able to jump off walls, they turn their back to it and jump off it
    /// (<see cref="WallJumpingState"/>); otherwise, with a jump in the air left to them, they jump again where they are
    /// (<see cref="JumpingState.InAir"/>). Null where it asks neither, and the state is asked itself. A jump still
    /// gathering itself on the ground is not in the air.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The state asked for; null for none.</returns>
    protected virtual PlayerState? AirMoveAsked(PlayerState current)
    {
        // Only the ground gives the jumps in the air back: a turn, a throw or a launch in the air does not (#5676).
        if (IsOnGround || current is JumpingState { IsGathering: true })
        {
            _airJumpsMade = 0;
            return null;
        }

        if (current is not (JumpingState or FallingState or WallJumpingState))
            return null;

        if (IsInputLockedFromState || !JumpPressed)
            return null;

        // Just off a floor they walked off, the jump is the ground's still, before a wall's or one in the air.
        if (current is FallingState && _ledgeGrace.IsRunning)
        {
            (_ledgeGrace, _jumpPressKept) = (Countdown.Over, Countdown.Over);
            return JumpingState.Of(this);
        }

        if (MayWallJump && WallToJumpFrom() is { } wall)
        {
            Facing = wall.Opposite();
            _jumpPressKept = Countdown.Over;
            return WallJumpingState.Of(this);
        }

        if (AirJumpsLeft <= 0)
            return null;
        _airJumpsMade++;
        _jumpPressKept = Countdown.Over;
        return JumpingState.Of(this, keepsSpeed: true, launchesInAir: true);
    }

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
            Leaving(State, (PlayerState)admitted);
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

    /// <summary>The throw carrying the player, while a hit has thrown them; null otherwise.</summary>
    public virtual Throw? Thrown { get; private set; }

    /// <summary>
    /// Throws the player by a blast of their own at <paramref name="blast"/>, plainly: where their values give such a
    /// throw a length (<see cref="PlayerValues.OwnBlastThrowUpdates"/>) and nothing throws them already, they are
    /// knocked back away from it for that long, unhurt; one right over it is thrown the way behind them.
    /// </summary>
    /// <param name="blast">Where the blast is, in the room.</param>
    /// <returns>Whether a throw was asked for.</returns>
    public virtual bool BeThrownByOwnBlast(PixelPosition blast)
    {
        if (Values.OwnBlastThrowUpdates is not { } updates || updates <= 0 || Thrown is not null)
            return false;
        int away = Position.X.Whole - blast.X.Whole;
        Interrupt(KnockedBackState.Of(this, away > 0 ? Facing.Right : away < 0 ? Facing.Left : Facing.Opposite(), updates));
        return true;
    }

    /// <summary>The grip that holds the player until they break free or it lets them go; none when nothing grips them.</summary>
    public virtual Grip? Grip { get; private set; }

    /// <summary>Seizes the player in <paramref name="grip"/>: they are held (<see cref="SeizedIn"/>), once the game's player has been told (<see cref="OnSeized"/>).</summary>
    /// <param name="grip">The grip, which says how many struggles free them.</param>
    public virtual void Seize(Grip grip)
    {
        ArgumentNullException.ThrowIfNull(grip);
        Grip = grip;
        OnSeized(grip);
        ChangeState(SeizedIn(grip));
    }

    /// <summary>Called as a grip takes hold of the player, before they are put in the state they are held in.</summary>
    /// <param name="grip">The grip.</param>
    protected virtual void OnSeized(Grip grip)
    {
    }

    /// <summary>The state the player is held in by <paramref name="grip"/>: plainly one in which they can do nothing (<see cref="GrippedState"/>).</summary>
    /// <param name="grip">The grip that has taken hold of them.</param>
    /// <returns>The state.</returns>
    protected internal virtual PlayerState SeizedIn(Grip grip) => GrippedState.Of(this);

    /// <summary>What the player's struggles against a grip are counted on, where the game keeps that count itself; null for the grip's own.</summary>
    protected virtual IStruggleCount? StruggleCount => null;

    /// <summary>
    /// Lets the player go from <paramref name="grip"/>, by their struggle or by what held them: they stand, on the
    /// ground or not, aiming ahead, with no speed of their own across and at rest up and down, whatever they were
    /// doing in it. A dash's speed is left them. A grip that no longer holds them lets nothing go.
    /// </summary>
    /// <param name="grip">The grip that lets go or was broken.</param>
    public virtual void LetGoOf(Grip grip)
    {
        ArgumentNullException.ThrowIfNull(grip);
        if (!ReferenceEquals(Grip, grip))
            return;
        Grip = null;
        ChangeState(StandingState.Of(this));
        Aim = Aim.Forward;
        Velocity = Velocity.WithX(Pixels.Zero);
        Drift();
    }

    /// <summary>Tries the player's struggle against the grip that holds them, once they have moved on an update, whatever they do in it: free, they stand.</summary>
    protected virtual void StruggleInGrip()
    {
        if (Grip is { } grip && grip.Struggle(Input, StruggleCount))
            LetGoOf(grip);
    }

    /// <summary>
    /// What of a game's moves the player in place of the state they are in (<see cref="IMovesInStead"/>), while the game
    /// has it do so; null otherwise. A throw moves them ahead of it. Being put into a state from outside
    /// (<see cref="ChangeState"/>) ends it, as it ends a throw.
    /// </summary>
    public virtual IMovesInStead? MovedInsteadBy { get; set; }

    /// <summary>
    /// Begins a throw: from now it moves the player in place of the state they are in, and they rise by the medium's
    /// knockback speed. The state they are in and the game's player are told.
    /// </summary>
    /// <param name="thrown">The throw, its way and its time set.</param>
    internal virtual void BeThrown(Throw thrown)
    {
        ArgumentNullException.ThrowIfNull(thrown);
        Thrown = thrown;
        Rise(Pixels.FromNumber(Medium.KnockbackUpSpeed));
        State.OnThrown(this);
        OnThrown();
    }

    /// <summary>Ends the throw carrying the player, if one is.</summary>
    public virtual void EndThrow() => Thrown = null;

    /// <summary>
    /// Whether the throw that carried the player ran out of time on this update: it moved them, and is over. A game
    /// whose player takes up something on that very update that a knockback's end bears on asks it here.
    /// </summary>
    public virtual bool ThrowRanOut { get; private set; }

    /// <summary>
    /// Ends the throw carrying the player because its time is up, which gives their input back to their state
    /// (<see cref="UnlockInputToState"/>).
    /// </summary>
    internal virtual void EndThrowRunOut()
    {
        (Thrown, ThrowRanOut) = (null, true);
        UnlockInputToState();
    }

    /// <summary>Lets a throw that was carrying the player go on carrying them, as it stands, into the state they have just been put in.</summary>
    /// <param name="thrown">The throw, with the time it has left; nothing is told of it and the rise it gave is left alone.</param>
    internal virtual void GoOnThrown(Throw thrown) => Thrown = thrown;

    /// <summary>Called as a throw takes the player. A game whose player does something of its own as a knockback begins does it here.</summary>
    protected virtual void OnThrown()
    {
    }

    /// <summary>Knocks the player back, away from <paramref name="from"/>, once they have next moved.</summary>
    /// <param name="from">The side what struck them is on.</param>
    public virtual void KnockBack(Facing from) => Interrupt(KnockedBackState.Of(this, from.Opposite()));

    /// <summary>
    /// Knocks the player back, away from <paramref name="from"/>, for <paramref name="updates"/> updates, once they have
    /// next moved. A throw already carrying them is renewed with this one's way and time at once, whatever they are
    /// doing: a knockback asked for outright renews the one under way. Its time is counted as a
    /// fresh one's is, from after their next movement: that movement is a carry of the renewed throw, so the throw is
    /// given an update more for it. A knockback the player still carries with no throw is renewed as the game says
    /// (<see cref="RenewsKnockbackCarried"/>), and none is begun.
    /// </summary>
    /// <param name="from">The side what struck them is on.</param>
    /// <param name="updates">How long the throw lasts, in place of what knockbacks usually last.</param>
    [ModName("knock_back_for")]
    public virtual void KnockBack(Facing from, int updates)
    {
        if (Thrown is { } under)
            under.Renew(from.Opposite(), updates + 1);
        else if (!RenewsKnockbackCarried(updates))
            Interrupt(KnockedBackState.Of(this, from.Opposite(), updates));
    }

    /// <summary>
    /// Renews, for <paramref name="updates"/> updates, a knockback the player is still in though no throw carries them,
    /// one whose movement went back to their pose before its time ran out, and says whether there was one. A
    /// knockback asked for meanwhile begins none of its own.
    /// </summary>
    /// <param name="updates">How long the knockback lasts from now.</param>
    /// <returns>Whether there was one, and it was renewed.</returns>
    /// <remarks>Plainly there is none: a knockback's movement is always its throw's.</remarks>
    protected virtual bool RenewsKnockbackCarried(int updates) => false;

    /// <summary>
    /// Whether a knockback is waiting to begin (<see cref="KnockBack(Facing)"/>): what a game's player would ask of
    /// their own on the same update, a knockback outranks, as bombs may not throw the player as one begins.
    /// </summary>
    public virtual bool KnockbackWaits => _interruption is KnockedBackState;

    /// <summary>
    /// Cuts a knockback short: one still waiting to begin is called off, and a throw carrying the player is left no
    /// more than <paramref name="updates"/> of their movements still to come.
    /// </summary>
    /// <param name="updates">The most movements the throw may still make; one with fewer left keeps those.</param>
    public virtual void EndKnockbackWithin(int updates)
    {
        if (_interruption is KnockedBackState)
            _interruption = null;
        Thrown?.EndWithin(updates);
    }

    /// <summary>The state a runner is in once a wall has stopped them, which the game names.</summary>
    /// <returns>The state.</returns>
    /// <remarks>Plainly standing.</remarks>
    protected internal virtual PlayerState StoppedByWall() => StandingState.Of(this);

    /// <summary>
    /// Whether the player moved through the latest update as one who has run into a wall: the game says, by the state
    /// it has for it. What is used by being run against asks this.
    /// </summary>
    /// <remarks>Plainly one who moved as a runner.</remarks>
    public virtual bool MovedAgainstWall => MovedAs is RunningState;

    /// <summary>Takes hold of the player: they stay where they are put until released.</summary>
    public virtual void Hold() => ChangeState(HeldState.Of(this, State is HeldState held ? held.Was : State));

    /// <summary>
    /// Takes hold of the player as they are: what they were doing is kept beneath the hold, neither left nor played,
    /// with the speed they had, and letting go (<see cref="Release"/>) has them go on in it as though nothing had
    /// happened. A player already held stays held as they are.
    /// </summary>
    /// <param name="shownStill">Whether they are shown still while held (<see cref="HeldState.ShownStill"/>).</param>
    public virtual void HoldAsTheyAre(bool shownStill)
    {
        if (State is HeldState)
            return;
        _interruption = null;
        States.Cover(HeldState.Of(this, State, keepsSpeed: true, shownStill));
    }

    /// <summary>
    /// Puts the player in <paramref name="over"/> on top of what they are doing, which is kept as it is beneath it,
    /// neither left nor played, as a hold that keeps them as they are does (<see cref="HoldAsTheyAre"/>): for a state
    /// of a game's that stops the player where they are and has them go on from there. <see cref="Release"/> takes it
    /// away again. A player whose state already keeps another beneath it is simply put in the state given.
    /// </summary>
    /// <param name="over">The covering state; laid over what they do, it is entered with no form fitted for it.</param>
    public virtual void CoverWith(PlayerState over)
    {
        ArgumentNullException.ThrowIfNull(over);
        if (States.Covers)
        {
            ChangeState(over);
            return;
        }

        _interruption = null;
        States.Cover(over);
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

    /// <summary>Starts the player dying. Play hands over to the game's death on the update the room settles it (<see cref="Core.GameDefinition.CreateDeathMode"/>).</summary>
    public virtual void Die()
    {
        if (State is DyingState)
            return;
        PlayerState from = State;
        OnDying(from);

        // A state whose movement goes on is kept beneath the death, not left, and goes on moving the player; any
        // other is left, a throw that was carrying them going on.
        if (Thrown is null && from is not HeldState && from.MovesOnWhileDying)
            States.Cover(DyingState.Of(this, null, from));
        else
            ChangeState(DyingState.Of(this, Thrown));
    }

    /// <summary>
    /// Called as the player begins to die, still in <paramref name="from"/>, the state they were in. A game whose
    /// player keeps something of what they were doing through their death notes it here.
    /// </summary>
    /// <param name="from">The state they are in as their energy is found gone.</param>
    protected virtual void OnDying(PlayerState from)
    {
    }

    /// <summary>Whether a hit of <paramref name="side"/> is the player's to take.</summary>
    /// <param name="side">Whose hit it is.</param>
    /// <returns>Whether it is: any but the player's own.</returns>
    public virtual bool IsHitBy(HitSide side) => side != HitSide.Player;

    /// <summary>
    /// The update a hit last hurt the player on. Energy lost any other way (a room's heat, a drain, a move that costs
    /// it) leaves it, so what shows a hit (the visor's shake, the energy readout's flash) shows hits alone.
    /// </summary>
    public virtual long HurtAt { get; private set; } = long.MinValue / 2;

    /// <summary>A hit has reached the player, who is hurt by it and knocked back unless something of theirs keeps it off.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">What of the player it reached.</param>
    /// <returns>What came of it.</returns>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        if (IsDying || ShrugsOff(hit))
            return HitResult.Ignored;

        // What the enemies have launched does not meet a body that is an attack at all: a hit a shot delivers
        // (one with a place of its own) lands on nothing, and the body's attack reaches neither the shot nor whoever
        // launched it.
        if (hit.At is not null && _bodyPowers.Any(power => power.IsActive))
            return HitResult.Ignored;

        // A body that is an attack strikes whatever touches it, whether or not hits land on the player just now: this
        // is where an enemy is struck by it.
        if (hit.Carries(HitKind.Contact) && hit.Source is IHittable toucher && BodyPowerStops(toucher))
            return HitResult.Ignored;
        if (!AcceptsHit(hit))
            return HitResult.Ignored;
        // A hit that takes the last of the player's energy is a hit like any other: what follows from having none is
        // settled once, as the update ends (SettleEmptyEnergy).
        Inventory.Lose(Inventory.Energy, DamageFrom(hit));
        _invincible = Countdown.Of(Values.InvincibleUpdates);
        HurtAt = Room.Session.Clock.Updates;
        OnHurt(hit, SideOf(hit));
        if (Room.AnswersMoments)
            Room.Happens(RoomMoments.PlayerHurt, hit.SourceName);
        return HitResult.Hurt;
    }

    /// <summary>
    /// Called on each update that any of the player's own shots meets them (<see cref="Projectile.TurnOnLauncher"/>),
    /// once the player's shots have moved and before the enemies act. The first of them that lies on the player's
    /// hurtbox lands as a hit from where it is, and is gone on its next update with nothing left behind; no more than
    /// one lands on an update.
    /// </summary>
    /// <param name="shots">The shots that meet the player this update, in the room's order.</param>
    protected internal virtual void MeetOwnShots(IReadOnlyList<Projectile> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        if (OwnShotOn(shots) is not { } shot)
            return;
        shot.GoLeavingNothing();
        TakeHit(shot.Hit with { At = shot.Position }, Hurtbox);
    }

    /// <summary>The first of <paramref name="shots"/> whose area lies on the player's hurtbox, by whole pixels; none where none does.</summary>
    /// <param name="shots">Shots of the player's own that meet them.</param>
    /// <returns>The shot; null for none.</returns>
    protected virtual Projectile? OwnShotOn(IReadOnlyList<Projectile> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        PixelRect body = Hurtbox.RoomRect;
        return shots.FirstOrDefault(shot => shot.Area.Overlaps(body));
    }

    /// <summary>
    /// The side a hit comes from, which the player is knocked away from. A hit that says where it is, as a shot's
    /// does, comes from the side of that place, by whole pixels, one level with the player's own counting as from
    /// their left; one that does not comes from behind the way it was travelling; and one with neither, as a spike's,
    /// from the side the player's pose is on (<see cref="PoseFacing"/>).
    /// </summary>
    /// <param name="hit">The hit that landed.</param>
    /// <returns>The side.</returns>
    protected virtual Facing SideOf(Hit hit)
    {
        if (hit.At is { } at)
            return Position.X.Whole >= at.X.Whole ? Facing.Left : Facing.Right;
        return hit.Direction.X.IsZero ? PoseFacing : hit.Direction.X.IsNegative ? Facing.Right : Facing.Left;
    }

    /// <summary>
    /// The side the player's pose is on, as the game has its poses: the way the player faces, but in a pose that
    /// looks one way and goes the other, the way it goes. A hit that says neither where it is nor which way it goes
    /// comes from that side, and others that ask which way the player faces may ask it.
    /// </summary>
    /// <remarks>Plainly the way the player faces.</remarks>
    public virtual Facing PoseFacing => Facing;

    /// <summary>
    /// Takes a hit's energy from the player and nothing more: they are not knocked back and not made invincible. For
    /// something that feeds on the player while it clings to them.
    /// </summary>
    /// <param name="hit">The hit, whose damage the player's equipment lessens as any hit's; it lands though they are invincible.</param>
    public virtual void Sap(Hit hit)
    {
        if (IsDying)
            return;
        Inventory.Lose(Inventory.Energy, DamageFrom(hit));
    }

    /// <summary>
    /// Settles what follows from the player having no energy left. The room asks once in each update, when its
    /// sequences have played: until then a player whose energy is gone plays the update on like any other, is hit
    /// again, and may be given energy back. With none left they are saved if what they are saves them
    /// (<see cref="SurvivesEmptyEnergy"/>), and otherwise die, unless <paramref name="mayDie"/> is false, as when the
    /// update has also taken them into an exit: then they go on with none, to be asked again on a later update.
    /// </summary>
    /// <param name="mayDie">Whether the player may begin to die on this update.</param>
    /// <param name="mayBeSaved">Whether what the player is may save them on this update.</param>
    /// <returns>What was settled.</returns>
    internal virtual EmptyEnergy SettleEmptyEnergy(bool mayDie, bool mayBeSaved = true)
    {
        if (IsDying || Inventory.Amount(Inventory.Energy) > 0)
            return EmptyEnergy.NotGone;
        if (mayBeSaved && SurvivesEmptyEnergy())
            return EmptyEnergy.Saved;
        if (!mayDie)
            return EmptyEnergy.Withheld;
        Die();
        return EmptyEnergy.Dying;
    }

    /// <summary>The energy <paramref name="hit"/> would take from the player as they are equipped now.</summary>
    /// <param name="hit">The hit asked about, which is not delivered.</param>
    /// <returns>How much energy.</returns>
    public virtual int EnergyLostTo(Hit hit) => DamageFrom(hit);

    /// <summary>
    /// Whether the enemies' shots are tried against the player on this update. The room asks once, when all the
    /// shots have moved and its objects have played, before any is tried; none is, once the player is dead or dying.
    /// A game with times at which no shot can reach the player says so here.
    /// </summary>
    /// <returns>Whether they are.</returns>
    protected internal virtual bool BeginEnemyShots() => !IsDying;

    /// <summary>Called when the enemies' shots have all been tried against the player on this update.</summary>
    protected internal virtual void EndEnemyShots()
    {
    }

    /// <summary>
    /// Whether a hit is shrugged off because the player was hurt a moment ago. It is while they are invincible,
    /// unless the game says otherwise.
    /// </summary>
    /// <param name="hit">The hit about to land.</param>
    /// <returns>Whether it is.</returns>
    protected virtual bool ShrugsOff(Hit hit) => IsInvincible;

    /// <summary>Whether a hit can land on the player at the moment: plainly, in any state but one in which they cannot be touched (<see cref="IUntouchable"/>).</summary>
    /// <param name="hit">The hit about to land, which no active body power has met.</param>
    /// <returns>Whether it can.</returns>
    protected virtual bool AcceptsHit(Hit hit) => State is not IUntouchable;

    /// <summary>The energy a hit takes from the player, which the game says: its equipment may lessen a hit.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>How much energy.</returns>
    /// <remarks>Plainly the damage the hit says, as the game's difficulty scales it, divided by the player's armour (<see cref="ArmourDivisor"/>).</remarks>
    protected virtual int DamageFrom(Hit hit) =>
        (Room.Session.Definition.DifficultyOf(Room.Session) is { } difficulty ? difficulty.Taken(hit.Damage) : hit.Damage) / ArmourDivisor;

    /// <summary>
    /// What the player's armour divides damage by: that of the first of their armours whose ability they have
    /// (<see cref="PlayerValues.Armours"/>), and 1 with none.
    /// </summary>
    public virtual int ArmourDivisor => Values.Armours?.FirstOrDefault(armour => Inventory.Can(armour.Ability))?.DividesBy ?? 1;

    /// <summary>Whether the player is low on energy: at or below what their values say (<see cref="PlayerValues.LowEnergy"/>).</summary>
    public virtual bool IsLowOnEnergy => Inventory.Amount(Inventory.Energy) <= Values.LowEnergy;

    /// <summary>Whether the player was low on energy, and not dying, as it was last looked at (<see cref="NoteLowEnergy"/>).</summary>
    private bool _warnedOfLowEnergy;

    /// <summary>
    /// Looks at whether the player is low on energy, once an update, and tells of it as that begins and as it ends
    /// (<see cref="OnLowEnergyChanged"/>). One who is dying is not low.
    /// </summary>
    protected virtual void NoteLowEnergy()
    {
        bool low = IsLowOnEnergy && State is not DyingState;
        if (low == _warnedOfLowEnergy)
            return;
        _warnedOfLowEnergy = low;
        OnLowEnergyChanged(low);
    }

    /// <summary>Forgets that the player was low on energy: one who still is, is told of it again as it is next looked at.</summary>
    protected virtual void ForgetLowEnergy() => _warnedOfLowEnergy = false;

    /// <summary>Called as the player's energy falls low, and as it recovers: a game that warns of it starts and stops its warning here.</summary>
    /// <param name="low">Whether it is low now.</param>
    protected virtual void OnLowEnergyChanged(bool low)
    {
    }

    /// <summary>
    /// Called when the player's energy has run out, before they die. A game that has something to fall back on, such
    /// as a reserve, uses it here and returns true.
    /// </summary>
    /// <returns>Whether they live on.</returns>
    /// <remarks>Plainly, what is left of the player's reserve (<see cref="PlayerValues.ReserveAmount"/>) is poured into their energy at once.</remarks>
    protected virtual bool SurvivesEmptyEnergy()
    {
        if (Values.ReserveAmount is not { Length: > 0 } reserve || Inventory.Amount(reserve) <= 0)
            return false;
        Inventory.Lose(reserve, Inventory.Add(Inventory.Energy, Inventory.Amount(reserve)));
        return true;
    }

    /// <summary>
    /// Called when a hit has hurt the player without killing them: whether it knocks them back, and for how long it
    /// leaves them safe if not the usual, is the game's to say.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="from">The side the hit came from.</param>
    /// <remarks>Plainly a hurt knocks the player back while they are in control.</remarks>
    protected virtual void OnHurt(Hit hit, Facing from)
    {
        if (State.InControl)
            KnockBack(from);
    }

    /// <summary>Makes the player unable to be hurt for <paramref name="updates"/> updates, as after a hit.</summary>
    /// <param name="updates">For how many updates, sixty to a second; 0 ends it.</param>
    public virtual void BeInvincibleFor(int updates) => _invincible = Countdown.Of(updates);

    /// <summary>
    /// Gives the player, asked as an update begins (<see cref="PlayerState.AsUpdateBegins"/>), one update more of being
    /// unable to be hurt, added after the update's count: what is left of it stays as it was over the update, and one
    /// already over runs for that update alone, since the count is raised by one before an update's end takes one off.
    /// </summary>
    public virtual void HoldInvincibleAnUpdate() => _invincibleHeld = true;

    /// <summary>The form named <paramref name="form"/> when the player has one of that name, and otherwise the upright form.</summary>
    /// <param name="form">The form's name, as <see cref="Jumping"/>.</param>
    /// <returns>The form's name.</returns>
    public virtual string FormOr(string form) => HasForm(form) ? form : Standing;

    /// <summary>
    /// Changes the body's form, if the new form fits (<see cref="FitForm"/>), and returns whether the player is in
    /// it. For a change in the midst of a state; the form a state is entered in is the state's to name
    /// (<see cref="PlayerState.EntersIn"/>).
    /// </summary>
    /// <param name="form">The form's name; the one they are in is answered yes at once.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <param name="atOnce">Whether the body has the form's shape from this moment, and not from the player's next update.</param>
    /// <returns>Whether they are in it.</returns>
    public virtual bool TrySetForm(string form, bool aroundMiddle = false, bool atOnce = false)
    {
        if (form == Form)
            return true;

        // A fitting that answers with another form is taken only where a state is being entered (Admit): here, in
        // the midst of a state, the player stays as they are. One that answers with the form they are already in leaves
        // them in it, where the fitting left them, as one that answers with none does.
        FormFit fit = FitForm(form, aroundMiddle);
        if (fit.Form is not null && fit.Form != form && fit.Form != Form)
            return false;
        if (TakeFit(fit) != form)
            return false;

        // A form asked for at once has its body from this moment, for whatever of the update is left to meet.
        if (atOnce)
            PublishForm();
        return true;
    }

    /// <summary>
    /// Changes the body's form within a state, as <see cref="TrySetForm"/> does, but where the fitting answers with
    /// another form than the one asked for and the one they have, takes that answer, as entering a state does
    /// (<see cref="Admit"/>), and returns the state of that form for the player to go on into, plainly aimed; null
    /// otherwise, the form taken or not.
    /// </summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <returns>The state to go on into; null for none.</returns>
    public virtual PlayerState? TakeFormOrItsAnswer(string form, bool aroundMiddle = false)
    {
        if (form == Form)
            return null;
        FormFit fit = FitForm(form, aroundMiddle);
        if (fit.Form is { } answer && answer != form && answer != Form)
        {
            TakeFit(fit);
            Aim = Aim.Forward;
            return StateFor(answer);
        }

        TakeFit(fit);
        return null;
    }

    /// <summary>
    /// Takes <paramref name="form"/> where the player is, with no room felt for it, as a pose set outright: the middle
    /// of the body stays where it is, or, with <paramref name="feetKept"/>, the foot of
    /// the body does and the middle moves by the difference of the two heights. A change of form is no move of the
    /// player's: with the feet kept, the view takes them to have stood as much higher or lower. For a change in the
    /// midst of a state, or one made just before a state is entered whose form it then already is, so that the state
    /// fits nothing (<see cref="PlayerState.EntersIn"/>). With <paramref name="atOnce"/> the body is the new form's
    /// from this moment.
    /// </summary>
    /// <param name="form">The form's name; the one they are in changes nothing.</param>
    /// <param name="feetKept">Whether the feet stay where they are; otherwise the middle does.</param>
    /// <param name="atOnce">Whether the body has the form's shape from this moment, and not from the player's next update.</param>
    public virtual void TakeFormOutright(string form, bool feetKept = false, bool atOnce = false)
    {
        if (form == Form)
            return;
        if (feetKept)
        {
            int lift = HalfHeightOf(Form) - HalfHeightOf(form);
            Room.Session.Camera.ShiftWherePlayerStoodDown(lift);
            Position = new PixelPosition(Position.X, Position.Y + Pixels.FromWhole(lift));
        }

        ApplyForm(form);
        if (atOnce)
            PublishForm();
    }

    /// <summary>Whether the body could take <paramref name="form"/> where it is, as <see cref="TrySetForm"/> would place it.</summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether it would be fitted about the middle, on the ground as in the air.</param>
    /// <returns>Whether it could.</returns>
    public virtual bool CanTakeForm(string form, bool aroundMiddle = false) => FormAnsweredFor(form, aroundMiddle) == form;

    /// <summary>
    /// The form the fitting answers with when <paramref name="form"/> is asked for where the body is, changing
    /// nothing: the form itself where it fits, another where the game's fitting puts the player in one in its place,
    /// and null where they would stay as they are. A question meets nothing: what its tries reached and were stopped
    /// by is no part of what the body met on this update.
    /// </summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether it would be fitted about the middle, on the ground as in the air.</param>
    /// <returns>The form's name; null where they would stay as they are.</returns>
    public virtual string? FormAnsweredFor(string form, bool aroundMiddle = false)
    {
        if (form == Form)
            return form;
        (int reached, int met) = (_reached.Count, _met.Count);
        string? answered = FitForm(form, aroundMiddle).Form;
        _reached.RemoveRange(reached, _reached.Count - reached);
        _met.RemoveRange(met, _met.Count - met);
        return answered;
    }

    /// <summary>
    /// Fits <paramref name="form"/> to the body where it is, changing nothing: the form taken, where that leaves the
    /// player, and whether the view takes them to have stood there. The engine's own fitting takes the first place
    /// the form fits: on the ground with the feet where they are; in the air, or when <paramref name="aroundMiddle"/>
    /// is asked for, with the middle of the body where it is, or failing that the feet, or failing that the head;
    /// and with no such place the player stays as they are. A game whose player fits its forms another way, or is put
    /// in another form when one does not fit, fits them here.
    /// </summary>
    /// <param name="form">The form asked for, another than the one the player is in.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <returns>How the form fits.</returns>
    protected virtual FormFit FitForm(string form, bool aroundMiddle) =>
        PlaceInForm(form, aroundMiddle) is { } place
            ? new FormFit(form, place, place.Y.Whole != Position.Y.Whole)
            : new FormFit(null, Position, false);

    /// <summary>Puts the player where a fitting leaves them, in the form it gives, and returns that form: null when they stay in the form they have.</summary>
    /// <param name="fit">What <see cref="FitForm"/> came to; the player goes to its place even where it gives no form.</param>
    /// <returns>The form's name; null when they stay in the form they have.</returns>
    protected virtual string? TakeFit(FormFit fit)
    {
        // A change of form that moves the middle of the body is not a move of the player's, and it comes once the
        // update's movement is made, whether or not the input asked for the state it is made for: the view takes
        // them to have stood where the change leaves them, and follows nothing of this update's way down.
        if (fit.StoodThere)
            Room.Session.Camera.TakePlayerToHaveStoodAtY(fit.Place.Y.Whole);
        Position = fit.Place;
        if (fit.Form is { } taken)
            ApplyForm(taken);
        return fit.Form;
    }

    /// <summary>
    /// The state the player enters when <paramref name="asked"/> is asked for (<see cref="PlayerState.EntersIn"/>).
    /// A state that names the form it is entered in has that form fitted first: fitted, it is entered; not fitted,
    /// the player stays in the state they are in; answered with another form, the player is in the state that goes
    /// with that form, or stays in the one they are in when it is of that kind already. A form asked for unfitted
    /// (<see cref="FormAsked.Unfitted"/>) is taken where they are and the state entered.
    /// </summary>
    /// <param name="asked">The state asked for, whoever asks it.</param>
    /// <returns>The state to enter; the one the player is in where they stay.</returns>
    protected virtual State<Player> Admit(State<Player> asked)
    {
        // A knockback that arrives while a throw is under way does not begin again: the throw takes its way and its
        // time and goes on as it was, and the player stays in the state they are in.
        if (asked is KnockedBackState renewing && Thrown is { } under)
        {
            renewing.Renew(this, under);
            return States.Current;
        }

        // The low form is not knocked back into a state of the knockback's: it is thrown as it is, in its own state,
        // which goes on being asked its input while the throw moves it.
        if (asked is KnockedBackState knockback && Form == Crawling)
        {
            BeThrown(knockback.ThrowOfLowForm(this));
            return State is CrawlingState ? States.Current : StateFor(Crawling);
        }

        if (asked is not PlayerState state || state.EntersIn(this) is not { } wants || wants.Form == Form)
            return asked;
        if (wants.Unfitted)
        {
            ApplyForm(wants.Form);
            if (wants.AtOnce)
                PublishForm();
            return asked;
        }

        int metBefore = _met.Count;
        string? taken = TakeFit(FitForm(wants.Form, wants.AroundMiddle));
        TakeHitOfBlocksFittedAgainst(metBefore);
        if (taken == wants.Form)
        {
            // A form asked for at once has its body from this moment, as one set at once within a state has.
            if (wants.AtOnce)
                PublishForm();
            return asked;
        }

        // Not entered, a state that waits when its form does not fit goes on waiting to interrupt.
        if (state.WaitsWhenItDoesNotFit)
            _interruption = state;

        if (taken is null)
            return States.Current;
        PlayerState instead = StateFor(taken);
        if (States.Current.GetType() != instead.GetType())
            return instead;

        // Staying in the state of the form the fitting answered with, they are in it plainly: their aim is level, as
        // a crouch taken in place of a taller form is the plain crouch.
        Aim = Aim.Forward;
        return States.Current;
    }

    /// <summary>The state that goes with a form the player was put in when the form a state asked for did not fit.</summary>
    /// <param name="form">The form they have been put in, by its name.</param>
    /// <returns>The state.</returns>
    protected virtual PlayerState StateFor(string form) =>
        form == Crouching ? CrouchingState.Of(this) : form == Crawling ? CrawlingState.Of(this) : StateAtRest();

    /// <summary>Where the player would be in another form: the first place the form fits, or null when it fits nowhere.</summary>
    /// <param name="form">The form's name; one no taller than theirs fits wherever they are.</param>
    /// <param name="aroundMiddle">Whether the middle, the feet and the head are each tried though they stand on the ground.</param>
    /// <returns>The place; null for none.</returns>
    protected virtual PixelPosition? PlaceInForm(string form, bool aroundMiddle)
    {
        int change = HalfHeightOf(form) - HalfHeight;
        PixelPosition keepingFeet = Position + PixelOffset.FromWhole(0, -change);
        PixelPosition keepingHead = Position + PixelOffset.FromWhole(0, change);
        PixelPosition[] candidates = IsOnGround && !aroundMiddle ? [keepingFeet] : [Position, keepingFeet, keepingHead];
        foreach (PixelPosition candidate in candidates)
        {
            if (change <= 0 || Room.Mover.IsFree(BodyRectFor(form).At(candidate), this, BodyMoves))
                return candidate;
        }

        return null;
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
        if (Steering == Steering.Steered)
            speed = Gained(speed, moves).Speed;
        else
            speed = SlowedToRest(speed, moves);
        CarryAcross(speed, heading);
    }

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
        Facing way = heading is { } headed ? (Steering == Steering.Reversing ? headed.Opposite() : headed) : Travel;
        Velocity = Velocity.WithX(way.Toward(speed));
    }

    /// <summary>Brings the player's own speed across to rest and makes them steered. A dash is left as it is.</summary>
    public virtual void ComeToRest()
    {
        Velocity = Velocity.WithX(Pixels.Zero);
        Steering = Steering.Steered;
    }

    /// <summary>Adds the dash's speed into the player's own speed, the way that speed already goes, and leaves no dash.</summary>
    public virtual void FoldDash()
    {
        if (DashSpeed.IsZero)
            return;
        Pixels speed = Velocity.X.Abs() + DashSpeed;
        Velocity = Velocity.WithX(Velocity.X.IsZero ? Travel.Toward(speed) : Velocity.X.IsNegative ? -speed : speed);
        DashSpeed = Pixels.Zero;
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

    /// <summary>
    /// Builds or keeps the player's dash for one update. While <paramref name="building"/>, which a state says when
    /// the player is running freely with the dash action held, the dash gains speed up to its cap and becomes
    /// momentum. Otherwise a dash that became momentum is kept, and one that did not is lost.
    /// </summary>
    /// <param name="building">Whether the dash may gain on this update.</param>
    public virtual void StepDash(bool building)
    {
        // A dash that becomes momentum on this update does so before anything else of the step, and what the step does
        // more (OnDashStepped) goes by it: the boost's count starts afresh before it is read.
        bool builds = building && Values.DashAction.Length > 0;
        if (builds && !HasMomentum)
        {
            HasMomentum = true;
            OnMomentumBegan();
        }

        OnDashStepped();
        if (!builds)
        {
            if (!HasMomentum)
                DashSpeed = Pixels.Zero;
            else if (Values.DashEndsWhenLetGo == true && !DashIsHeld)
                LoseMomentum();
            return;
        }

        Pixels cap = DashCapNow;
        DashSpeed = Readings.IsAtCap(DashSpeed, cap) ? cap : DashSpeed + Pixels.FromNumber(Values.DashAcceleration);
    }

    /// <summary>Whether the dash action is held; a game may hold it for the player.</summary>
    public virtual bool DashIsHeld => Values.DashAction.Length > 0 && _input.IsHeld(new GameAction(Values.DashAction));

    /// <summary>
    /// Leaves the player a dash's speed outright, their momentum as it was: for something of a game's that carries
    /// them at a speed of its own and, broken off, leaves that speed to carry them on as a dash's does.
    /// </summary>
    /// <param name="speed">The dash's speed as a size, in pixels an update; less than nothing is an error.</param>
    public virtual void BeGivenDash(Pixels speed)
    {
        if (speed.IsNegative)
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "A dash's speed is a size, and the way the player goes gives it its way.");
        DashSpeed = speed;
    }

    /// <summary>Ends the player's momentum and their dash with it.</summary>
    public virtual void LoseMomentum()
    {
        DashSpeed = Pixels.Zero;
        EndMomentum();
    }

    /// <summary>Ends the player's momentum and their dash with it as a block that takes momentum has them (<see cref="OnMomentumTakenByBlock"/>).</summary>
    protected virtual void LoseMomentumToBlock()
    {
        DashSpeed = Pixels.Zero;
        bool had = HasMomentum;
        HasMomentum = false;
        OnMomentumTakenByBlock(had);
    }

    /// <summary>
    /// Called as a block that takes momentum (<see cref="BlockType.StopsMomentum"/>) has the player, whether they had
    /// momentum or not (<paramref name="hadMomentum"/>): by default as any other loss of momentum. A game whose blocks
    /// end it by a way of their own, leaving out what its other endings of it do, says so here.
    /// </summary>
    /// <param name="hadMomentum">Whether they had momentum.</param>
    protected virtual void OnMomentumTakenByBlock(bool hadMomentum)
    {
        if (hadMomentum)
            OnMomentumLost();
    }

    /// <summary>
    /// How much of <paramref name="own"/>, the player's own speed across, a block that takes momentum
    /// (<see cref="BlockType.StopsMomentum"/>) leaves them on an update they are in it: plainly none.
    /// </summary>
    /// <param name="own">Their own speed across.</param>
    /// <returns>How much of it they keep.</returns>
    protected virtual Pixels SpeedKeptWhereMomentumIsTaken(Pixels own) => Pixels.Zero;

    /// <summary>
    /// Ends the player's momentum and leaves the dash's speed as it is: it still carries them until something that
    /// keeps a dash only with momentum next looks at it.
    /// </summary>
    public virtual void EndMomentum()
    {
        if (!HasMomentum)
            return;
        HasMomentum = false;
        OnMomentumLost();
    }

    /// <summary>
    /// Called as a state steps the player's dash (<see cref="StepDash"/>), before the step, building or not, and after
    /// a dash that becomes momentum on this update has begun it: on every update whose movement is one that a dash
    /// carries on through. A game whose player's dash at full pace
    /// does something more for as long as they move so says it here.
    /// </summary>
    protected virtual void OnDashStepped()
    {
    }

    /// <summary>Called as a dash becomes momentum.</summary>
    protected virtual void OnMomentumBegan()
    {
    }

    /// <summary>Called as the player's momentum is lost.</summary>
    protected virtual void OnMomentumLost()
    {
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
    /// How far the player moves across this update: their speed, and their dash on top of it in the way they are
    /// going, which at rest is the way they travel.
    /// </summary>
    public virtual Pixels SpeedAcross
    {
        get
        {
            if (DashSpeed.IsZero)
                return Velocity.X;
            bool leftward = Velocity.X.IsZero ? Travel == Facing.Left : Velocity.X.IsNegative;
            return Velocity.X + (leftward ? -DashSpeed : DashSpeed);
        }
    }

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
        Pixels down = IsRising || IsAdrift ? _velocity.Y + Pixels.FromNumber(medium.Gravity) : AfterGravity(_velocity.Y, medium);
        _velocity = _velocity.WithY(down);
    }

    /// <summary>
    /// The gravity of the medium the player is in, as a pull an update: nothing once a move of this update has reached
    /// a block that stops speed up and down (<see cref="BlockType.StopsVerticalSpeed"/>), which stops the player's
    /// gravity with their speed. For a movement of a game's own that gathers speed by gravity.
    /// </summary>
    public virtual Pixels GravityNow => _gravityStopped ? Pixels.Zero : Pixels.FromNumber(Medium.Gravity);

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
        Pixels limit = Pixels.FromNumber(medium.FallSpeedLimit);
        Pixels faster = speed + Pixels.FromNumber(medium.Gravity);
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
        double speed = offWall
            ? (JumpsAreBoosted ? medium.BoostedWallJumpSpeed : medium.WallJumpSpeed)
            : (JumpsAreBoosted ? medium.BoostedJumpSpeed : medium.JumpSpeed);
        return Pixels.FromNumber(speed);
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
    protected internal virtual void OnShotEnded(Projectile shot)
    {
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
            Velocity = Velocity.WithY(Pixels.Zero);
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
    /// them up without being solid otherwise stays as they are.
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
            IsFalling = false;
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
        if (StandsInBlockThatHoldsUp())
            return (true, true);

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
    /// and by the whole of it for one falling.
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
            Pixels landing = !IsFalling && limit > Pixels.Zero && distance > limit ? limit : distance;
            held = held is { } other && other < landing ? other : landing;
        }

        return held;
    }

    /// <summary>
    /// A distance across after the slopes ahead have taken their share of it. A player with no speed up or down, about
    /// to carry the leading edge of their body into sloped ground, moves only the share of the distance each such
    /// slope lets through, counted as the slopes count it: in 256ths of a pixel, the finer part dropped, at each
    /// slope in turn, one that lets the whole of it through among them. Every move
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
        foreach (int share in Room.Terrain.GroundSharesIn(leading, body.Top, body.Bottom))
        {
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
    /// Whether the jump counts as pressed this update: pressed since the update before, or still held from a little
    /// before a landing or the end of a turn on the last update, where the game gives the player that.
    /// </summary>
    public virtual bool JumpPressed => _input.WasPressed(GameAction.Jump) || _jumpBuffered;

    /// <summary>Whether a jump held since before this update counts as pressed on it (<see cref="JumpPressed"/>).</summary>
    public virtual bool JumpIsKept => _jumpBuffered;

    /// <summary>
    /// Lets a jump already held count as pressed afresh on the next update, if it has not been held too long. Called
    /// as the player lands on their feet and as a turn ends, on the ground or in the air. A chance taken starts the
    /// count of how long the jump has been held again, whether or not the press then does anything.
    /// </summary>
    public virtual void ArmJumpBuffer() => _jumpBufferArmed = true;

    /// <summary>
    /// The chance of a held jump counting as pressed afresh: whether it is given for the next update
    /// (<see cref="ArmJumpBuffer"/>), whether the jump counts so on this one, and whether the jump was held on the update
    /// before.
    /// </summary>
    private bool _jumpBufferArmed, _jumpBuffered, _jumpWasHeld;

    /// <summary>Whether this update's landing gives a jump already held the chance to count as pressed on the next (<see cref="LeaveLandingsJumpUntaken"/>).</summary>
    private bool _landingArmsJump;

    /// <summary>How many updates running the jump has been held beyond its first; begun again when a chance is taken.</summary>
    private int _jumpHeldFor;

    /// <summary>Works out, at the start of an update, whether a held jump counts as pressed afresh; the chance is then spent.</summary>
    protected virtual void TakeJumpBuffer()
    {
        // A buffer armed gives the input back to the state, whether or not the jump counts.
        bool armed = _jumpBufferArmed || _landingArmsJump;
        if (armed)
            UnlockInputToState();
        _jumpBuffered = armed && ((_jumpHeldFor != 0 && _jumpHeldFor < Values.JumpBufferUpdates) || _jumpPressKept.IsRunning);
        (_jumpBufferArmed, _landingArmsJump) = (false, false);
        if (_jumpBuffered)
            (_jumpHeldFor, _jumpPressKept) = (0, Countdown.Over);
    }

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

    /// <summary>Counts, at the end of an update, how many updates running the jump has been held beyond its first.</summary>
    protected virtual void CountJumpHeld() => CountJumpHeld(_input);

    /// <summary>Counts how many updates running the jump has been held beyond its first, by <paramref name="input"/>.</summary>
    /// <param name="input">What is held on the update counted.</param>
    [ModName("count_jump_held_by")]
    protected virtual void CountJumpHeld(GameInput input)
    {
        bool held = input.IsHeld(GameAction.Jump);
        _jumpHeldFor = held && _jumpWasHeld ? _jumpHeldFor + 1 : 0;
        _jumpWasHeld = held;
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

    /// <summary>How far the body reaches above and below its middle in a form.</summary>
    /// <param name="form">The form's name; one the player does not have is an error.</param>
    /// <returns>How far, in pixels.</returns>
    public virtual int HalfHeightOf(string form) =>
        Values.Forms.TryGetValue(form, out int halfHeight) ? halfHeight : throw new InvalidOperationException($"The player has no form named \"{form}\".");

    /// <summary>The body's rectangle in a form, from the player's place at its middle.</summary>
    /// <param name="form">The form's name.</param>
    /// <returns>The rectangle.</returns>
    protected virtual PixelRect BodyRectFor(string form) => new(-Values.HalfWidth, -HalfHeightOf(form), Values.HalfWidth * 2, HalfHeightOf(form) * 2);

    /// <summary>
    /// Takes a form. The body and the hurtbox keep the shape they had for the rest of the update: the form's own
    /// shape is theirs from the player's next update on (<see cref="PublishForm"/>), so whatever meets the player
    /// before then meets the body they had. The medium they move in is asked afresh, though: it goes by the feet of
    /// the form they have as it is asked, and those have moved.
    /// </summary>
    /// <param name="form">The form's name, for which room has been felt already where it had to be.</param>
    protected virtual void ApplyForm(string form)
    {
        Form = form;
        _medium = null;
    }

    /// <summary>Puts the body and the hurtbox in the shape of the form the player is in.</summary>
    protected virtual void PublishForm()
    {
        Body.Rect = BodyRectFor(Form);
        Hurtbox.Rect = BodyRectFor(Form);
    }

    /// <summary>Adds a collider the player's scene did not supply.</summary>
    /// <param name="name">What its node is called.</param>
    /// <param name="role">The part it plays: to move by, or to be hit on.</param>
    /// <returns>The collider.</returns>
    protected virtual Collider AddCollider(string name, ColliderRole role)
    {
        var collider = new Collider { Name = name, Role = role };
        AddChild(collider);
        return collider;
    }

    /// <summary>The room's liquid, when <paramref name="point"/> is under it and the player's equipment does not let them move in it as in air.</summary>
    /// <param name="point">The point of the player asked about, in the room.</param>
    /// <returns>The liquid; null for none.</returns>
    protected virtual Liquid? HinderingLiquid(PixelPosition point)
    {
        Liquid? liquid = Room.Liquid;
        return liquid is not null && IsIn(liquid, point) && !Inventory.CanAny(liquid.Type.SlowingCancelledBy) ? liquid : null;
    }

    /// <summary>Works out the medium the player is in.</summary>
    /// <returns>The medium.</returns>
    protected virtual PlayerMedium FindMedium() => MediumAt(Feet);

    /// <summary>The medium a point of the player is in: the liquid it is under, when that hinders them and they have a medium of its name, and otherwise air.</summary>
    /// <param name="point">The point of the player asked about, in the room.</param>
    /// <returns>The medium.</returns>
    protected virtual PlayerMedium MediumAt(PixelPosition point)
    {
        Liquid? liquid = HinderingLiquid(point);
        IReadOnlyList<PlayerMedium> mediums = MediumsInForce;
        PlayerMedium? inLiquid = liquid is null ? null : mediums.FirstOrDefault(medium => medium.MediumName == liquid.Type.Name);
        return inLiquid ?? mediums.First(medium => medium.MediumName == PlayerMedium.Air);
    }

    /// <summary>
    /// The mediums the player moves in now: their own (<see cref="Mediums"/>), unless the game's rules of movement in
    /// force give them others of the same names.
    /// </summary>
    protected virtual IReadOnlyList<PlayerMedium> MediumsInForce => Mediums;

    /// <summary>
    /// How many times over the player's speed across is halved by things clinging to them. Whatever clings raises it
    /// and lowers it again; it is never taken above <see cref="MostSpeedHalvings"/>.
    /// </summary>
    public virtual int SpeedHalvings { get; set; }

    /// <summary>The most times the player's speed across can be halved.</summary>
    [Export]
    public virtual int MostSpeedHalvings { get; set; } = 4;

    /// <summary>
    /// A distance across moved this update, halved as many times as the player is slowed. Their own move across is
    /// (<see cref="MoveAcross"/>); a state that moves them across by a speed of its own asks it of that speed.
    /// </summary>
    /// <param name="distance">The distance, leftward when less than nothing.</param>
    /// <returns>The distance left.</returns>
    public virtual Pixels Slowed(Pixels distance)
    {
        int halvings = Math.Clamp(SpeedHalvings, 0, MostSpeedHalvings);
        return halvings == 0 ? distance : distance.Share(1, 1 << halvings);
    }

    /// <summary>
    /// A distance moved this update, slowed by the liquid the player is in when they have no medium of its name: such
    /// a player moves by air's values and the liquid's own share of them.
    /// </summary>
    /// <param name="distance">The distance along either axis, its sign kept.</param>
    /// <returns>The distance left.</returns>
    protected virtual Pixels InLiquid(Pixels distance)
    {
        Liquid? liquid = HinderingLiquid(Feet);
        if (liquid is null || Medium.MediumName == liquid.Type.Name)
            return distance;
        return distance.IsNegative
            ? -(-distance).Share(liquid.Type.SpeedTimes, liquid.Type.SpeedOver)
            : distance.Share(liquid.Type.SpeedTimes, liquid.Type.SpeedOver);
    }

    /// <summary>
    /// Whether an active body power saves the player from the touch of <paramref name="toucher"/>: the power's hit is
    /// delivered to it there and then. An enemy's touch is then the player's attack on the enemy and never the
    /// enemy's on the player, whatever the enemy makes of the hit: one the power cannot harm does not harm them
    /// either. Anything else that touches them does nothing only when the hit hurt or destroyed it.
    /// </summary>
    /// <param name="toucher">What touches the player, struck on its first enabled hurtbox if it has one.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool BodyPowerStops(IHittable toucher)
    {
        if (!_bodyPowers.Any(power => power.IsActive))
            return false;
        bool harmed = false;
        if (toucher is Node node && toucher.IsHitBy(HitSide.Player)
            && EntityNode.CollidersOf(node).FirstOrDefault(collider => collider.Enabled && collider.Role == ColliderRole.Hurtbox) is { } hurtbox)
        {
            foreach (BodyPower power in _bodyPowers)
            {
                if (!power.IsActive)
                    continue;
                HitResult result = toucher.TakeHit(power.Hit with { Source = this }, hurtbox);
                OnBodyPowerLanded(power, toucher, result);
                if (result is HitResult.Hurt or HitResult.Destroyed)
                {
                    harmed = true;
                    break;
                }
            }
        }

        return harmed || toucher is Enemy;
    }

    /// <summary>
    /// Delivers each active body power's hit to whatever the body touches that is no enemy and nothing an enemy has
    /// launched. An enemy is struck in its own turn, as its touch is tried against the player
    /// (<see cref="BodyPowerStops"/>), and nowhere else: one the player's move has just brought them against is struck
    /// on the next update, when its turn comes. The enemies' shots are not struck at all, as none of them lands on a
    /// body that is an attack.
    /// </summary>
    protected virtual void DeliverBodyPowers()
    {
        foreach (BodyPower power in _bodyPowers)
        {
            if (!power.IsActive)
                continue;
            PixelRect body = BodyRect;
            var reach = new PixelRect(body.Left - 1, body.Top - 1, body.Width + 2, body.Height + 2);
            Hit hit = power.Hit with { Source = this };
            foreach ((IHittable target, Collider _, HitResult result) in Room.DeliverHit(hit, reach, from: this, landsOn: target => target is not Enemy and not Projectile))
                OnBodyPowerLanded(power, target, result);

            Room.Terrain.TakeHit(hit, reach, atOnce: true, breaks: type => BodyBreaks(power, type));
        }
    }

    /// <summary>
    /// Whether the hit of <paramref name="power"/>, delivered by the body to the terrain, breaks a block of
    /// <paramref name="type"/> that its kinds break. The engine's player breaks every one; a game's may spare some by
    /// how the body is as it meets them.
    /// </summary>
    /// <param name="power">The body power whose hit it is.</param>
    /// <param name="type">The type of the block the hit's kinds break.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool BodyBreaks(BodyPower power, BlockType type) => true;

    /// <summary>Called each time an active body power's hit has been delivered to something, with what became of it. The engine's player does nothing.</summary>
    /// <param name="power">The power whose hit it was.</param>
    /// <param name="target">What it was delivered to.</param>
    /// <param name="result">What became of the hit.</param>
    protected virtual void OnBodyPowerLanded(BodyPower power, IHittable target, HitResult result)
    {
    }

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
                Pixels limit = eased ? pulling.Eased.RiseLimit : pulling.RiseLimit;
                if (limit > Pixels.Zero && Velocity.Y < -limit)
                    Velocity = Velocity.WithY(-limit);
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

    /// <summary>
    /// How far a player standing still is taken down by a block's pull on one update: the pull and one pixel more, as a
    /// standing player is pressed to the ground by one pixel more than they go; held to the limit of whatever block
    /// the bottom row of their body would then lie in, where one gives a limit (<see cref="BlockType.StandingLimit"/>),
    /// as sand's surface lets one who stands on it sink only a little at a time. An upward pull is as it is.
    /// </summary>
    /// <param name="pull">What the block gave them to go down by, upward when less than nothing.</param>
    /// <returns>How far down.</returns>
    protected virtual Pixels StandingSink(Pixels pull)
    {
        if (pull.IsNegative)
            return pull;
        Pixels pressed = pull + Pixels.FromWhole(1);
        PixelRect body = BodyRect;
        // The bottom row of the body they have, as far down as the press would carry it in whole pixels.
        int row = body.Bottom - 1 + ((Position.Y + pressed).Whole - Position.Y.Whole);
        // Only one standing still is held to the limit: one falling from rest goes down by the whole press.
        foreach (Block under in IsFalling ? [] : Room.Terrain.BlocksIn(new PixelRect(body.Left, row, body.Width, 1)))
        {
            Pixels limit = under.Type.StandingLimit;
            if (under.Type.Contact == BlockContact.PullsDown && limit > Pixels.Zero && pressed > limit && ActsNow(under))
                pressed = limit;
        }

        return pressed;
    }

    /// <summary>
    /// Takes this update's ongoing damage: what the room does where the player is, and what blocks they touch do, less
    /// whatever their equipment cancels. Parts of a point carry over to later updates. The room's liquid harms them
    /// by where their feet are: while the lowest row of their body is under its surface. A block that hurts whoever
    /// is in it hurts by where they stood as the update began; a solid one, by having stopped a move of theirs on it.
    /// The hit of one they stood in has already landed (<see cref="TakeHitOfBlocksStoodIn"/>); one that stopped a move
    /// lands its hit here.
    /// </summary>
    protected virtual void TakeOngoingDamage()
    {
        int hundredths = _addedOngoing;
        _addedOngoing = 0;
        bool tellsLooks = Room.TellsLooks;
        string? burnedBy = null;
        foreach ((string source, int amount) in Room.OngoingDamageAt(Feet, Stops))
        {
            if (Room.Liquid is { } liquid && source == liquid.Type.Name)
            {
                if (!State.HarmedByLiquid || Inventory.CanAny(liquid.Type.DamageCancelledBy) || IsCancelled(source))
                    continue;

                // What the liquid adds is the game's to say, by what the update has gathered before it.
                hundredths += LiquidDamageAdded(hundredths, amount);
            }
            else
            {
                if (IsCancelled(source))
                    continue;
                hundredths += amount;
            }

            if (amount > 0)
            {
                OnRoomDamage(source);
                if (tellsLooks)
                    burnedBy = source;
            }
        }

        if (burnedBy is not null)
        {
            PixelRect body = BodyRect;
            Room.Signal(Engine.Looks.LookSignals.PlayerBurned, PixelPosition.FromWhole(body.Left + body.Width / 2, body.Top + body.Height / 2), new Engine.Looks.BurnFacts(burnedBy));
        }

        int blockHit = 0;
        // The blocks they were in as the update began, and the solid ones that stopped a move of theirs on it.
        foreach (Block block in _stoodIn.Concat(BlocksMet()).Distinct())
        {
            if (!Harms(block))
                continue;
            hundredths += block.Type.ContactDamageHundredths;
            if (!_stoodIn.Contains(block))
                blockHit = Math.Max(blockHit, block.Type.ContactHit);
        }

        // A block that hits, as a spike does, lands the hardest hit of those touched.
        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);

        // A state that holds ongoing damage gathers it; the first update out of one takes all it gathered.
        if (State.HoldsOngoingDamage)
        {
            _heldOngoing += hundredths;
            return;
        }

        hundredths += _heldOngoing;
        _heldOngoing = 0;
        int points = OngoingPointsTaken(hundredths);
        if (points > 0)
            Inventory.Lose(Inventory.Energy, points);
    }

    /// <summary>
    /// Lands the hit of the blocks the player stands in as the update begins, the hardest of them, before they attack,
    /// the enemies act or they move: the blocks the player is in are looked at with their input, and a spike's air
    /// there makes them unhittable at once, so what touches them later in the update finds them so. Its knockback is
    /// taken as any hurt's is, once they have moved.
    /// </summary>
    protected virtual void TakeHitOfBlocksStoodIn()
    {
        int blockHit = _stoodIn.Where(Harms).Select(block => block.Type.ContactHit).DefaultIfEmpty(0).Max();
        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);
    }

    /// <summary>
    /// Whether a block hurts the player who touches it: it is one that hurts, the player's equipment does not cancel
    /// what blocks do, and it does not spare a body that is an attack while theirs is one.
    /// </summary>
    /// <param name="block">A block the player stands in or has met.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool Harms(Block block) =>
        Hurts(block.Type) && !(block.Type.SparesBodyPowers && _bodyPowers.Any(power => power.IsActive));

    /// <summary>
    /// Whether a block of <paramref name="type"/> hurts the player now: it is one that hurts, under a rule of the game
    /// that holds where it names one, and the player's equipment does not cancel what blocks do.
    /// </summary>
    /// <param name="type">The block's type.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool Hurts(BlockType type) =>
        type.Contact == BlockContact.Hurts && (type.HurtsOnlyUnder.Length == 0 || Room.Session.Decisions.To(type.HurtsOnlyUnder, Room)) && !IsCancelled("blocks");

    /// <summary>
    /// Lands the hit of the blocks a form's fitting was stopped by, those met since there were
    /// <paramref name="metBefore"/>: a block that hits whoever meets it, as a spike does, hits a body fitted against
    /// it as it hits one whose move it stopped. It lands as the fitting is done and not with the update's moves: of
    /// a state entered as an update ends, the knockback it asks for waits for the player's next move, since a form is
    /// fitted only once a knockback has been looked for. What such a block does a little every update is taken with the
    /// next ongoing damage.
    /// </summary>
    /// <param name="metBefore">How many tiles the body had met before the fitting; those after are the fitting's, and are taken off the list.</param>
    protected virtual void TakeHitOfBlocksFittedAgainst(int metBefore)
    {
        List<PixelRect> tiles = _met.GetRange(metBefore, _met.Count - metBefore);
        _met.RemoveRange(metBefore, tiles.Count);
        int blockHit = 0;
        foreach (Block block in tiles.SelectMany(Room.Terrain.BlocksIn).Distinct())
        {
            if (!Hurts(block.Type))
                continue;
            _addedOngoing += block.Type.ContactDamageHundredths;
            blockHit = Math.Max(blockHit, block.Type.ContactHit);
        }

        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);
    }

    /// <summary>
    /// How many whole points this update's ongoing damage takes, of the hundredths of a point that reached the
    /// player. The game says: what it keeps of a part of a point, what its equipment lessens, and when a point is taken.
    /// </summary>
    /// <param name="hundredths">What reached the player on this update, in hundredths of a point.</param>
    /// <returns>How many whole points.</returns>
    /// <remarks>Plainly the hundredths, divided by the player's armour (<see cref="ArmourDivisor"/>), are kept until they make a point.</remarks>
    protected virtual int OngoingPointsTaken(int hundredths)
    {
        _ongoingHundredths += hundredths / ArmourDivisor;
        int points = _ongoingHundredths / 100;
        _ongoingHundredths %= 100;
        return points;
    }

    /// <summary>The hundredths of a point of ongoing damage kept toward the next whole one, as the plain <see cref="OngoingPointsTaken"/> keeps them.</summary>
    private int _ongoingHundredths;

    /// <summary>
    /// What the room's liquid adds to this update's ongoing damage, in hundredths of a point: it does
    /// <paramref name="hundredths"/>, and the update has gathered <paramref name="gathered"/> before it. The game says.
    /// </summary>
    /// <param name="gathered">What the update has gathered before it, in hundredths of a point.</param>
    /// <param name="hundredths">What the liquid does, in hundredths of a point.</param>
    /// <returns>What it adds, in hundredths of a point.</returns>
    /// <remarks>Plainly what the liquid does.</remarks>
    protected virtual int LiquidDamageAdded(int gathered, int hundredths) => hundredths;

    /// <summary>
    /// Called on each update for each thing of the room itself that does the player ongoing damage, its heat or its
    /// liquid, in the order the room names them. The engine's player does nothing.
    /// </summary>
    /// <param name="source">What does the damage, by the name it is cancelled by.</param>
    protected virtual void OnRoomDamage(string source)
    {
    }

    /// <summary>Whether switched-on equipment cancels ongoing damage from a source.</summary>
    /// <param name="source">The source, by its name, as a liquid's or "blocks"; one the values say nothing of is never cancelled.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool IsCancelled(string source) =>
        _ongoingCancelledBy.TryGetValue(source, out IReadOnlyList<string>? abilities) && Inventory.CanAny(abilities);
}
