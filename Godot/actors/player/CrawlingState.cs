using Engine.Collision;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// The low form: a small body that fits low gaps, moving on the ground and through the air. Up changes back to a
/// crouch where there is room, and so does the jump for a player who cannot jump in this form. On the ground it rolls
/// while a direction is held and stops dead when it is let go. Coming down fast it bounces, twice, before it is on the
/// ground again. Where the game allows it, the low form can jump, and one that lands with the jump held jumps again.
/// </summary>
[ModOverridable]
public partial class CrawlingState : PlayerState
{
    /// <summary>The low form.</summary>
    /// <param name="inAir">
    /// Whether it is entered in the air whatever lies under the player and whatever speed they have: for a game
    /// that has carried the low form through the air and leaves it there, at rest, as at the end
    /// of a throw. Entered so within a pixel of the ground it still falls, and lands by its fall.
    /// </param>
    public CrawlingState(bool inAir = false) => _entersInAir = inAir;

    /// <summary>Whether it is entered in the air whatever lies under the player.</summary>
    private readonly bool _entersInAir;

    /// <summary>Whether the low form is off the ground: fallen off a floor, jumped, or bouncing.</summary>
    private bool _airborne;

    /// <summary>
    /// Whether the low form is off the ground in this state, by what it is doing: fallen off a floor, jumped, or
    /// bouncing. It is the state's own account, kept from one update to the next, and not a look at what lies under
    /// the player now: a game whose enemies choose by what the player is doing asks it.
    /// </summary>
    public virtual bool IsAirborne => _airborne && !_asOnGround;

    /// <summary>
    /// Whether, in the air, it is taken to be on the ground (<see cref="TakeAsOnGround"/>): it rolls and may jump as
    /// on the ground and goes on rising as it was, until it lands, jumps, or moves other than up.
    /// </summary>
    private bool _asOnGround;

    /// <summary>Whether it does what the low form on the ground does: it is on it, or is taken to be.</summary>
    protected virtual bool StandsAsOnGround => !_airborne || _asOnGround;

    /// <summary>
    /// Takes a low form that is in the air to be on the ground from here on, without moving it or changing its
    /// speed: for a game that puts the player in the low form's pose of the ground wherever they are, as one may as a
    /// pause ends in which what lets the low form jump was switched. Until it lands or jumps it rolls
    /// across by the ground's rule, may jump as from the ground, and goes on under gravity; a jump of its own or a
    /// bounce it was in is over. The first of its moves that is not up and meets nothing leaves it falling from rest
    /// and in the air as any low form is, since its movement then reports no rise and no floor. On the ground it
    /// changes nothing.
    /// </summary>
    public virtual void TakeAsOnGround()
    {
        if (_airborne)
            (_asOnGround, _jumping, _bounces) = (true, false, 0);
    }

    /// <summary>Whether it is in a jump of its own.</summary>
    private bool _jumping;

    /// <summary>How many times it has bounced since it last fell.</summary>
    private int _bounces;

    /// <summary>Whether it is rolling along the ground, a direction having been held, and not sitting still.</summary>
    private bool _rolling;

    /// <summary>Whether it is rolling along the ground, a direction having been held, and not sitting still.</summary>
    public virtual bool IsRolling => _rolling;

    /// <summary>What this update's input asked for within the state.</summary>
    private bool _jumpAsked, _turnAsked, _rollAsked;

    /// <summary>
    /// Whether what the input last asked of the low form within the state (<see cref="Asked"/>) changes how it goes:
    /// a turn, a jump of its own, or a roll begun from rest as on the ground. Asked only to go on the way it goes,
    /// it changes nothing. A game that carries the low form along and gives it up as its input changes it asks this,
    /// as a jump by a bomb may.
    /// </summary>
    public virtual bool AskedAChange => _turnAsked || _jumpAsked || (_rollAsked && StandsAsOnGround && !_rolling);

    /// <summary>Whether it had any speed of its own across as this update's input was asked.</summary>
    private bool _hadSpeed;

    /// <summary>
    /// Whether this update's move rolled it across as on the ground while it was in the air (<see cref="TakeAsOnGround"/>):
    /// asked nothing, it then comes to rest: it rolls once more, by the ground's rule, and gives way to its rest after
    /// the move, its speed gone.
    /// </summary>
    private bool _rolledInAir;

    /// <inheritdoc/>
    public override bool CanAttack => true;

    /// <inheritdoc/>
    public override FormAsked? EntersIn(Player owner) => new FormAsked(Player.Crawling);

    /// <summary>Whether it is about to be entered again by a player thrown off the ground in it (<see cref="ComeBackOffGround"/>).</summary>
    private bool _comesBackOffGround;

    /// <summary>
    /// Says the low form is about to be entered again, as it was left, by a player something of the game's threw off
    /// the ground in it and kept in the ground's pose meanwhile. Entered so, it counts as on the ground whatever speed
    /// it has, rolling if it rolled, and its first move is the one a throw off the ground leaves it: across by the
    /// ground's rule, not pressed down, and falling from rest in the air from there.
    /// </summary>
    public virtual void ComeBackOffGround() => _comesBackOffGround = true;

    /// <summary>Whether it is about to be entered again by a player still rising in it (<see cref="ComeBackRising"/>).</summary>
    private bool _comesBackRising;

    /// <summary>
    /// Says the low form is about to be entered again by a player something of the game's threw up off the ground in
    /// it, kept in the ground's pose meanwhile, and let go while they still rise. Entered so, it is taken as on the
    /// ground in the air (<see cref="TakeAsOnGround"/>): it rolls by the ground's rule and goes on rising under
    /// gravity at the speed it has.
    /// </summary>
    public virtual void ComeBackRising() => _comesBackRising = true;

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        if (_comesBackRising)
        {
            (_comesBackRising, _airborne, _asOnGround, _jumping, _bounces, _thrown) = (false, true, true, false, 0, false);
            return;
        }

        if (_comesBackOffGround)
        {
            (_comesBackOffGround, _airborne, _asOnGround, _thrown, _thrownInGroundPose) = (false, false, false, true, true);
            return;
        }

        // One with any speed up or down takes the low form in the air, whatever lies under it: something solid it
        // has sunk into as it curled does not make ground of itself. One adrift takes the form as on the ground: its
        // first move finds no floor and it falls from rest.
        _airborne = _entersInAir || owner.IsRising || !owner.Velocity.Y.IsZero || (!owner.IsAdrift && !owner.IsOnGround);
        _asOnGround = false;
    }

    /// <summary>Whether a throw has carried it since it last moved by itself.</summary>
    private bool _thrown;

    /// <summary>
    /// Thrown, it goes on as it is for as long as the throw carries it, a bounce it was in among the rest: left in
    /// the middle of the throw it is still left in the middle of its bounce. Its bounces are forgotten as the throw
    /// ends, and it comes down from the throw as from any fall.
    /// </summary>
    public override void OnThrown(Player owner) =>
        (_thrown, _thrownInGroundPose) = (true, owner.Decides(PlayerDecisions.ThrowKeepsLowFormsPose) && WasInTheGroundsPoseAsAsked);

    /// <summary>Whether its input asked nothing of it on this update (<see cref="Asked"/> answered nothing).</summary>
    private bool _askedNothing;

    /// <summary>
    /// Whether it was in the ground's pose as its input was asked on this update, before it moved: on the ground, or
    /// taken to be (<see cref="TakeAsOnGround"/>). A throw begun on this update carries it in that pose, whatever its
    /// move on the update found under it, since a low form keeps through a knockback the pose it had as the update
    /// began: thrown in the ground's pose, it goes by the ground's move values and answers its input by the ground's
    /// poses (<see cref="KnockedBackState.ThrowOfLowForm"/>, <see cref="OnThrown"/>).
    /// </summary>
    public virtual bool WasInTheGroundsPoseAsAsked { get; private set; }

    /// <summary>
    /// Whether it goes across in the air as a jump of its own does, by that jump's move values (<see cref="PlayerState.CrawlingJumpingMoves"/>)
    /// and stepping its dash: in one, falling or bouncing too; or, where the player's low form falls as in a jump of its own
    /// (<see cref="PlayerDecisions.LowFormFallsAsJump"/>), falling or bouncing with that jump to hand, as Redux's falling spring
    /// ball has the jump's movement.
    /// </summary>
    /// <param name="owner">The player in the low form.</param>
    /// <returns>Whether it is so.</returns>
    public virtual bool MovesAsJump(Player owner) =>
        _jumping || (owner.Decides(PlayerDecisions.LowFormFallsAsJump) && owner.MayJumpWhileCrawling);

    /// <summary>
    /// Whether the throw carrying it took it in the ground's pose: it was on the ground as the update it was thrown on
    /// began, whatever its move on that update found under it.
    /// </summary>
    private bool _thrownInGroundPose;

    /// <summary>
    /// Its input having asked nothing of it, a thrown ball answers that once the throw has moved it, on every update
    /// of the throw: a low form keeps through a knockback the pose it had as the update it was thrown on began, and
    /// that pose's answer to no input comes after the movement. Thrown in the ground's pose it loses
    /// everything across, as on the ground (<see cref="ComeToRestAcross"/>), so a ball thrown so goes across by the
    /// throw's gain alone on each update; thrown in the air it answers as in the air (<see cref="AnswerNothingAsked"/>).
    /// On the throw's last update it answers nothing, and keeps the speed it has: its input is not answered on the
    /// update its knockback ends.
    /// </summary>
    /// <param name="owner">The player, moved already on this update by the throw.</param>
    public override void WhileMovedInItsPlace(Player owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!_askedNothing || owner.Thrown is not { UpdatesLeft: > 1 } || !owner.Decides(PlayerDecisions.ThrownAnswersInput))
            return;
        if (_thrownInGroundPose)
            ComeToRestAcross(owner);
        else
            AnswerNothingAsked(owner);
    }

    /// <summary>
    /// Left while it is bouncing, as a change of posture leaves it, the bounce is over: the player is left with no
    /// speed up or down, whatever the bounce had given them, and adrift, neither rising nor falling. A change of
    /// posture presses one adrift to the ground, in the air too, where it would let a fall go on.
    /// </summary>
    /// <param name="owner">The player leaving the low form; one not bouncing keeps the speed they have.</param>
    public override void Exit(Player owner)
    {
        if (_bounces == 0)
            return;
        _bounces = 0;
        owner.Drift();
    }

    /// <inheritdoc/>
    public override PlayerState? Asked(Player owner)
    {
        owner.Aim = Aim.Forward;
        GameInput input = owner.Input;
        _hadSpeed = !owner.Velocity.X.IsZero;
        _rolledInAir = false;
        (_jumpAsked, _turnAsked, _rollAsked, _askedNothing) = (false, false, false, false);
        WasInTheGroundsPoseAsAsked = StandsAsOnGround;
        bool jumps = owner.MayJumpWhileCrawling;
        // The way out of the low form is asked for whether or not there is room for it here: the taller body is
        // fitted where this update's movement leaves the player, and with no room there they stay as they are.
        if (input.WasPressed(GameAction.Up) || (!jumps && owner.JumpPressed))
            return owner.LeaveLowForm();
        if (jumps && StandsAsOnGround && owner.JumpPressed)
        {
            _jumpAsked = true;
            return this;
        }

        if (owner.Intent == 0)
        {
            _askedNothing = true;
            return null;
        }

        _turnAsked = (owner.Intent > 0) != (owner.Facing == Facing.Right);
        _rollAsked = true;
        return this;
    }

    /// <summary>What the input asked for within the state takes effect once the low form has moved.</summary>
    /// <param name="owner">The player, who is turned, set rolling or sent up in a jump.</param>
    public override PlayerState? CarriedOn(Player owner)
    {
        if (_turnAsked)
        {
            // Turning, it goes on the old way, reversing, with whatever dash it had added into its speed.
            owner.TurnAround();
            owner.EndMomentum();
        }

        // A roll is taken as on the ground, and by a ball a throw carries in the ground's pose, which goes on answering
        // its input by the ground's poses through the knockback.
        if (_rollAsked && (StandsAsOnGround || (_thrown && _thrownInGroundPose)))
            _rolling = true;
        if (!_jumpAsked || !StandsAsOnGround)
            return null;
        owner.Rise(owner.LaunchSpeed(offWall: false, owner.Form));
        (_airborne, _jumping, _bounces, _asOnGround) = (true, true, 0, false);
        return null;
    }

    /// <summary>
    /// Loses everything across and sits still, no longer rolling: what the low form does on the ground asked nothing,
    /// and what a state that carries it in the ground's pose has it do for the same once that state has moved it.
    /// </summary>
    /// <param name="owner">The player in the low form, whose speed up or down is left alone.</param>
    public virtual void ComeToRestAcross(Player owner)
    {
        owner.StopAcross();
        _rolling = false;
    }

    /// <summary>With no direction held the low form loses everything across (<see cref="AnswerNothingAsked"/>).</summary>
    /// <param name="owner">The player in the low form, already moved on this update.</param>
    public override PlayerState? Unasked(Player owner)
    {
        AnswerNothingAsked(owner);
        return null;
    }

    /// <summary>
    /// The low form's answer to its input asking nothing: it loses everything across on the ground, and in the air
    /// where it can jump, or once it has rolled as on the ground in the air; one that cannot jump keeps falling
    /// unsteered while it has speed, its dash added into that speed.
    /// </summary>
    /// <param name="owner">The player in the low form, already moved on this update.</param>
    protected virtual void AnswerNothingAsked(Player owner)
    {
        if (!_airborne || owner.MayJumpWhileCrawling)
        {
            ComeToRestAcross(owner);
            return;
        }

        if (_rolledInAir)
        {
            ComeToRestAcross(owner);
            owner.Steering = Steering.Steered;
            owner.EndMomentum();
            return;
        }

        if (_hadSpeed && !owner.Velocity.X.IsZero)
        {
            owner.FoldDash();
            owner.Steering = Steering.Unsteered;
        }
        else
        {
            owner.Steering = Steering.Steered;
        }

        owner.EndMomentum();
    }

    /// <summary>
    /// Moves the low form. Rolled off a floor, come down onto something or risen into something, it is as its
    /// movement left it: that outranks whatever the input asked of it on this update, a way out of the form, a turn
    /// or a roll within it and what it does with nothing held alike, and the state says so by naming itself as what
    /// the movement met.
    /// </summary>
    /// <param name="owner">The player in the low form.</param>
    public override PlayerState? Move(Player owner)
    {
        _beforeLanding = null;
        bool afterThrow = _thrown;
        _thrown = false;
        if (afterThrow)
            _bounces = 0;
        bool settled;
        if (afterThrow && _thrownInGroundPose)
        {
            // Thrown off the ground, its first move of its own is not pressed down to find the ground: the throw has
            // left it falling from rest, so it goes on as it is, which is nowhere, and is in the air from here. It was
            // thrown off the ground whatever its move on the update it was thrown on found under it: the ground's
            // pose is kept through a knockback. Where the player keeps their speed off a floor, it is on the way down at once,
            // the size of that speed kept, and falls under gravity on this very move, as any fall does.
            RollAcross(owner);
            (_airborne, _jumping, _bounces) = (true, false, 0);
            if (owner.Decides(PlayerDecisions.FallKeepsSpeedOffFloor))
            {
                owner.HeadDown();
                RiseOrFall(owner);
            }
            else
            {
                owner.FallFromRest();
            }

            settled = true;
        }
        else if (!_airborne)
        {
            settled = MoveOnGround(owner);
        }
        else if (_asOnGround)
        {
            // Taken to be on the ground in the air: across by the ground's rule, and on up or down as it was. A move
            // that is not up and meets nothing finds no floor under the ground's pose: it falls from rest from there,
            // in the air as any low form is, and that outranks what the input asked, a turn among it, as rolling off a
            // floor does. Where a fall keeps its speed off a floor (FallKeepsSpeedOffFloor), the fall from rest takes its
            // first step of gravity on this move, whether it comes of a rise past its top or of one that rose into something.
            _rolledInAir = !RollAcross(owner);
            (settled, bool wentDown) = RiseOrFall(owner);
            if (wentDown && !settled)
            {
                owner.FallFromRest();
                if (owner.Decides(PlayerDecisions.FallKeepsSpeedOffFloor))
                    owner.Fall();
                (_asOnGround, settled) = (false, true);
            }
        }
        else
        {
            settled = MoveInAir(owner);
        }

        return settled ? this : null;
    }

    /// <summary>Moves across as on the ground: rolling, or sitting still but for a dash. Returns whether it sits still.</summary>
    /// <param name="owner">The player in the low form.</param>
    /// <returns>Whether it is so.</returns>
    protected virtual bool RollAcross(Player owner)
    {
        bool still = owner.Steering == Steering.Steered && !_rolling;
        if (still)
        {
            owner.MoveAcross(byDashAlone: true);
        }
        else
        {
            // Its dash builds as a run's does where the player's does so rolling.
            owner.StepDash(building: owner.Decides(PlayerDecisions.RollingBuildsDash) && owner.MayJumpWhileCrawling && owner.DashIsHeld && !owner.IsHinderedByLiquid);
            owner.Steer(owner.Moves(CrawlingMoves));
            owner.MoveAcross();
        }

        return still;
    }

    /// <summary>Rolls along the ground, or sits still. Returns whether it rolled off a floor.</summary>
    /// <param name="owner">The player in the low form, on the ground as the update began.</param>
    /// <returns>Whether it is so.</returns>
    protected virtual bool MoveOnGround(Player owner)
    {
        bool still = RollAcross(owner);
        if (!owner.PressToGround())
        {
            // Rolled off a floor: it falls from rest, unless the player keeps their speed off a floor, when it is on the way
            // down all the same, the size of that speed kept, but where it rises.
            if (!owner.Decides(PlayerDecisions.FallKeepsSpeedOffFloor))
                owner.FallFromRest();
            else if (!owner.IsRising)
                owner.HeadDown();
            (_airborne, _jumping, _bounces) = (true, false, 0);
            return true;
        }

        if (still)
            owner.StopAcross();
        return false;
    }

    /// <summary>Moves through the air: in a jump of its own, falling, or bouncing. Returns whether something stopped it, below or above.</summary>
    /// <param name="owner">The player in the low form, in the air as the update began.</param>
    /// <returns>Whether it is so.</returns>
    protected virtual bool MoveInAir(Player owner)
    {
        bool directionHeld = owner.Input.IsHeld(GameAction.Left) || owner.Input.IsHeld(GameAction.Right);
        if (_jumping && _bounces == 0)
        {
            // A jump of its own is cut short like any jump, and steered with no direction held it does not move across.
            // It moves across as a jump does, its dash stepped though not built: the cartridge's ball in a jump of its
            // own goes by a jump's own movement across ($90:8FB3), whose boost keeps her body an attack ($90:9821).
            CutShort(owner);
            owner.StepDash(building: false);
            owner.SteerAndMoveInAir(owner.Moves(CrawlingJumpingMoves));
        }
        else if (!_jumping && _bounces == 0 && MovesAsJump(owner))
        {
            // A fall the player's low form makes as in a jump of its own is steered as that jump is, and a rise out of one,
            // as a jump again from a landing is, is cut short as that jump is: Redux's falling ball has the jump's movement
            // ($90:A6F1, $90:8FB3), where the cartridge's keeps a fall's, which cuts nothing short ($90:A703, $90:919F).
            CutShort(owner);
            owner.StepDash(building: false);
            owner.SteerAndMoveInAir(owner.Moves(CrawlingJumpingMoves));
        }
        else
        {
            // Falling or bouncing, steered with no direction held it loses everything across. A bounce steps no dash, a
            // jump of its own or not: the cartridge's ball bounces by a movement of its own ($90:A6F1, $90:A703, $90:91D1),
            // and only its move values are the jump's where it moves as one.
            bool asJump = MovesAsJump(owner);
            if (!directionHeld && owner.Steering == Steering.Steered)
                owner.StopAcross();
            owner.SteerInAir(owner.Moves(asJump ? CrawlingJumpingMoves : CrawlingInAirMoves));
            if (!directionHeld && owner.Steering == Steering.Steered)
                owner.ComeToRest();
            owner.MoveAcross();
        }

        // A bounce gives way to what moves the ball from outside, as a pull of sand: it goes by that alone, and comes
        // down as any fall does where that move meets ground or what holds it up.
        if (_bounces > 0 && owner.MoveByGivenAlone() is var (given, downward))
        {
            if (downward && (given.Blocked || owner.IsHeldUpWhereTheyStand))
            {
                Land(owner);
                return true;
            }

            return given.Blocked;
        }

        return RiseOrFall(owner).Stopped;
    }

    /// <summary>
    /// Goes on up or down under gravity, landing where it comes down on something or into what holds it up, and falling
    /// from rest where it rises into something.
    /// </summary>
    /// <param name="owner">The player in the low form, already moved across on this update.</param>
    /// <returns>Whether something stopped it, and whether the move was down, or of no distance; false for one up.</returns>
    protected virtual (bool Stopped, bool WentDown) RiseOrFall(Player owner)
    {
        owner.TurnAtTop();
        bool falling = owner.GoesDownUnderGravity;
        MoveResult down = owner.MoveDownUnderGravity(keepsSpeedWhenStopped: true);
        if (!down.Blocked)
            return (false, falling);
        if (falling)
            Land(owner);
        else
            owner.FallFromRest();
        return (true, falling);
    }

    /// <summary>What it was in the air before this update's move came down, while that landing may yet be left untaken; null otherwise.</summary>
    private (bool Airborne, bool Jumping, int Bounces, bool Rolling, bool AsOnGround)? _beforeLanding;

    /// <summary>
    /// Takes back a landing this update's move made, for what takes the player in its place and keeps the low form as
    /// it was in the air, as something that throws the low form up again on the update it lands does: the throw
    /// outranks the landing. With no landing made on this update it does nothing.
    /// </summary>
    public virtual void TakeBackLanding()
    {
        if (_beforeLanding is { } before)
            (_airborne, _jumping, _bounces, _rolling, _asOnGround) = before;
        _beforeLanding = null;
    }

    /// <summary>
    /// Comes down: a low form that can jump, with the jump held, jumps again at once, moving as it moved before: a jump of
    /// its own again, or a fall, as the cartridge's ball keeps its pose as it jumps again ($91:F25E); one coming down fast
    /// enough bounces, and bounces once more, lower; otherwise it is on the ground, at rest across.
    /// </summary>
    /// <param name="owner">The player in the low form, whose speed down is still the one they came down at.</param>
    protected virtual void Land(Player owner)
    {
        _beforeLanding = (_airborne, _jumping, _bounces, _rolling, _asOnGround);
        _asOnGround = false;
        owner.CameDownAt(owner.Velocity.Y);
        if (owner.MayJumpWhileCrawling && owner.Input.IsHeld(GameAction.Jump))
        {
            _bounces = 0;
            owner.Rise(owner.LaunchSpeed(offWall: false, owner.Form));
            return;
        }

        bool bounces = owner.Values.CrawlBounceSpeed > 0;
        if (bounces && _bounces == 0 && owner.LandedAtLeast(owner.Values.CrawlBounceFallSpeed))
        {
            _bounces = 1;
            owner.Rise(Pixels.FromNumber(owner.Values.CrawlBounceSpeed));
            return;
        }

        if (bounces && _bounces == 1)
        {
            _bounces = 2;
            owner.Rise(Pixels.FromNumber(owner.Values.CrawlSecondBounceSpeed));
            return;
        }

        (_airborne, _jumping, _bounces, _rolling) = (false, false, 0, false);
        owner.FallFromRest();
        owner.ComeToRestLanded();
    }

    /// <summary>
    /// Left and right held together: on the ground they are read as rightward, whichever way the player faces. In
    /// the air a low form that cannot jump reads them as the way ahead; one that can reads them as neither through a
    /// jump of its own, and as the way behind while it falls or bounces.
    /// </summary>
    /// <param name="owner">The player in the low form, whose facing says which way is ahead.</param>
    public override int ReadsBothAcross(Player owner) =>
        StandsAsOnGround ? 1
        : !owner.MayJumpWhileCrawling ? Forward(owner)
        : _jumping && _bounces == 0 ? 0
        : -Forward(owner);
}
