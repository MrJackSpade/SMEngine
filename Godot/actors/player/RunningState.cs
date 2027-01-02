using Engine.Collision;
using Engine.Input;
using Engine.Mods;

namespace Engine.Actors;

/// <summary>
/// Running along the ground. Holding the dash action builds a dash on top of the run. A runner whose input asks for
/// nothing goes on running unsteered, slowing, and stands once at rest; one who only aims stands at once.
/// </summary>
[ModOverridable]
public partial class RunningState : PlayerState
{
    /// <summary>A throw that goes on carrying the player once they run carries them by the move values they run by.</summary>
    public override string? MovesWhenThrown => RunningMoves;

    /// <summary>Whether the player had any speed of their own as this update's input was asked.</summary>
    private bool _hadSpeed;

    /// <summary>Where the player aimed as this update's input was asked.</summary>
    private Aim _aimed;

    /// <inheritdoc/>
    public override FormAsked? EntersIn(Player owner) => new FormAsked(Player.Standing);

    /// <inheritdoc/>
    public override PlayerState? Asked(Player owner)
    {
        _aimed = owner.Aim;
        owner.AimFromInput();
        // Whether the run had speed is asked of it as the update began, before the blocks the runner is in took any: the
        // cartridge keeps a run unheld by its momentum before its sand takes that ($91:8304, $84:B408).
        _hadSpeed = !owner.SpeedAcrossAsUpdateBegan.IsZero;
        if (owner.Values.CanCrouch && owner.Values.CrouchWhileRunning && owner.Input.WasPressed(GameAction.Down))
            return owner.Crouch();
        if (owner.JumpPressed)
            return JumpingState.Of(owner);
        if (owner.Intent == 0)
            return owner.Aim == Aim.Forward ? null : StandingState.Of(owner);
        if ((owner.Intent > 0) == (owner.Facing == Engine.Shared.Facing.Right))
            return this;
        if (owner.Values.TurnPictures.Length > 0)
        {
            // A turn keeps the aim the player ran with, whatever the input asked of it on this update: the cartridge picks
            // the turn's pose by the aim of the pose it leaves ($91:F8D3), as a turn from standing does.
            owner.Aim = _aimed;
            return TurningState.Of(owner);
        }
        owner.TurnAround();
        return this;
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        // A dash builds only while running freely: not while a liquid hinders the player.
        owner.StepDash(owner.DashIsHeld && !owner.IsHinderedByLiquid);
        owner.Steer(owner.Moves(RunningMoves));
        MoveResult across = owner.MoveAcross();
        bool grounded = owner.PressToGround();

        // A wall has already brought everything across to rest: the runner stands against it, with ground found under
        // them or not, as the cartridge takes its stop at a wall before a fall; what they stand in then finds the fall.
        if (across.Blocked)
            return owner.StoppedByWall();
        return grounded ? null : FallingState.Of(owner, offFloor: true);
    }

    /// <summary>
    /// With nothing asked of them, a runner who had speed stays running as they were, aiming as they aimed: the
    /// dash's speed is added into their own and lost, their momentum ends, and they slow, unsteered, until at rest.
    /// One who had none stands.
    /// </summary>
    /// <param name="owner">The runner, already moved on this update.</param>
    public override PlayerState? Unasked(Player owner)
    {
        if (!_hadSpeed)
        {
            owner.Steering = Steering.Steered;
            owner.EndMomentum();
            return StandingState.Of(owner);
        }

        owner.Aim = _aimed;
        if (owner.Velocity.X.IsZero)
        {
            owner.Steering = Steering.Steered;
        }
        else
        {
            owner.FoldDash();
            owner.Steering = Steering.Unsteered;
        }

        owner.EndMomentum();
        return null;
    }

    /// <summary>Left and right held together are read as the way ahead: the run goes on.</summary>
    /// <param name="owner">The runner, whose facing says which way is ahead.</param>
    public override int ReadsBothAcross(Player owner) => Forward(owner);
}
