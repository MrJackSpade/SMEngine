using Engine.Input;
using Engine.Mods;

namespace Engine.Actors;

/// <summary>
/// Falling through the air, having walked off a floor or been let go in the air, until landing. Steering against the
/// way the player faces turns them in the air.
/// </summary>
[ModOverridable]
public partial class FallingState : PlayerState
{
    /// <inheritdoc/>
    public override bool MayLandStill(Player owner) => (Stance?.Aim ?? owner.Aim) == Aim.Forward;

    /// <summary>A throw that goes on carrying the player in this state carries them by the move values the state itself steers by.</summary>
    public override string? MovesWhenThrown => FallingMoves;

    /// <summary>The stance the player last held in this fall, once they have held one, and the one this update's input asks for.</summary>
    private AirStance? _stance;

    /// <summary>The stance this update's input asks for, taken up once the fall has moved.</summary>
    private AirStance _stanceAsked;

    /// <summary>The stance the player was in as the fall began, which the first stance they hold in it changes from.</summary>
    private AirStance _stanceEntered;

    /// <summary>Whether this update's input is read with up and down before the way behind (<see cref="PassesOverBehind"/>).</summary>
    private bool _aimsBeforeTurning;

    /// <summary>How the arm is held in the stance the fall is in: at rest before it has one.</summary>
    public virtual AirArm Arm => _stance?.Arm ?? AirArm.AtRest;

    /// <summary>The stance the player holds in this fall; none before they have held one.</summary>
    public virtual AirStance? Stance => _stance;

    /// <inheritdoc/>
    public override Aim? AimHeldInAir => (_stance ?? _stanceEntered).Aim;

    /// <summary>Whether the player walked off a floor into this fall, and so begins it from rest.</summary>
    private readonly bool _offFloor;

    /// <summary>Whether the fall begins in the plain stance, aiming level with the arm at rest, whatever is held.</summary>
    private readonly bool _begunPlain;

    /// <summary>A fall.</summary>
    /// <param name="offFloor">
    /// Whether the player has walked off a floor, and so falls from rest unless they are rising or keep their speed
    /// off a floor (<see cref="PlayerDecisions.FallKeepsSpeedOffFloor"/>).
    /// </param>
    /// <param name="begunPlain">
    /// Whether the fall begins in the plain stance, aiming level with the arm at rest, whatever is held, as a knockback's
    /// end puts the player ($90:DE48): the stance the input asks for is then the first change of stance, on the fall's
    /// next update, and sets the steering afresh by the dash as it is then.
    /// </param>
    public FallingState(bool offFloor = false, bool begunPlain = false) => (_offFloor, _begunPlain) = (offFloor, begunPlain);

    /// <inheritdoc/>
    public override FormAsked? EntersIn(Player owner) => new FormAsked(AirStance.FormFor(owner, Player.Falling), AroundMiddle: true);

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        if (_offFloor)
            owner.BeginLedgeGrace();
        // Off a floor they fall from rest, unless they keep their speed off a floor, when they are on the way down all the
        // same, the size of that speed kept; one rising goes on rising.
        if (_offFloor && !owner.IsRising)
        {
            if (owner.Decides(PlayerDecisions.FallKeepsSpeedOffFloor))
                owner.HeadDown();
            else
                owner.FallFromRest();
        }
        owner.SteerAfresh();
        _stanceEntered = _begunPlain ? new AirStance(Aim.Forward, AirArm.AtRest) : AirStance.Of(owner, forwardCounts: false);
    }

    /// <inheritdoc/>
    public override PlayerState? Asked(Player owner)
    {
        // The stance held as the update begins decides how its input is read.
        bool armOutOrAimingDown = owner.Aim == Aim.Down || (owner.Aim == Aim.Forward && Arm == AirArm.Out);
        _aimsBeforeTurning = armOutOrAimingDown && owner.Decides(PlayerDecisions.FallAimsBeforeTurning)
            && (owner.Input.IsHeld(GameAction.Down) ? !owner.TurnsFallingWithDownHeld
                : owner.Input.IsHeld(GameAction.Up) || owner.HoldsAimReadBeforeBehindFalling);

        // Aiming straight down, the command to roll up (a scheme's for the down direction pressed afresh, #5254) takes
        // the low form in the air, where the player may take it, before anything else the input asks.
        if (owner.Aim == Aim.Down && owner.MayCrawl && owner.Input.WasPressed(GameAction.Crawl))
            return owner.TakeLowForm();

        // A turn is made aiming as the player aimed before it: what is held with the way behind aims nothing.
        if (AsksToTurnInAir(owner))
            return AirTurningState.Of(owner, fromJump: false);
        owner.AimFromInput();
        AirStance asked = AirStance.Of(owner, forwardCounts: false);
        _stanceAsked = _stance is { } held ? held.Kept(asked) : asked;
        return AirStance.AsksNothing(owner, jumpCounts: false) ? null : this;
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        owner.StepDash(building: false);
        owner.SteerAndMoveInAir(owner.Moves(FallingMoves));

        // The fall moves by the speed it had, and gravity adds to it afterwards: a fall from rest moves nothing in its
        // first update.
        owner.TurnAtTop();
        return AirStance.FallAndLand(owner, this);
    }

    /// <summary>
    /// A change of stance sets the steering afresh, the first from the stance the fall began in, and the body takes the form
    /// of the stance where it fits; where the fitting answers with another form, as a taller one blocked above and below is
    /// answered with the crouch, the player is put in that form's state (<see cref="Player.TakeFormOrItsAnswer"/>).
    /// </summary>
    /// <param name="owner">The falling player, already moved on this update.</param>
    public override PlayerState? CarriedOn(Player owner)
    {
        if (_stanceAsked != (_stance ?? _stanceEntered))
            owner.SteerAfresh();
        _stance = _stanceAsked;
        return owner.TakeFormOrItsAnswer(AirStance.FormFor(owner, Player.Falling), aroundMiddle: true);
    }

    /// <summary>With nothing asked, the aim comes level, and a dash and its momentum are lost.</summary>
    /// <param name="owner">The falling player, already moved on this update.</param>
    public override PlayerState? Unasked(Player owner)
    {
        PlayerState? into = CarriedOn(owner);
        owner.LoseMomentum();
        return into;
    }

    /// <summary>
    /// Left and right held together are read as the way behind by a player falling upright, who turns in the air, and
    /// as the way ahead by one falling in the low form, who falls on as they are. With up or down held as well the
    /// upright one reads them as the way ahead too, and aims on a slant the way they face; an aiming action of the
    /// game's own does not do that in a fall.
    /// </summary>
    /// <param name="owner">The falling player, whose form and whose up and down held decide it.</param>
    public override int ReadsBothAcross(Player owner) =>
        owner.Form == Player.Crawling || owner.Input.IsHeld(GameAction.Up) || owner.Input.IsHeld(GameAction.Down) ? Forward(owner) : -Forward(owner);

    /// <summary>
    /// A fall with the arm held out level, or aiming straight down, reads up and down before the way behind: with
    /// either held, the way behind held with it steers nobody, so the player aims straight up or down the way they
    /// face and does not turn; a player who turns with down held (<see cref="Player.TurnsFallingWithDownHeld"/>) reads
    /// only up so. In any other stance of a fall the way behind turns them whatever is held with it.
    /// </summary>
    /// <param name="owner">The falling player; what is answered was settled as their input was asked.</param>
    public override bool PassesOverBehind(Player owner) => _aimsBeforeTurning;
}
