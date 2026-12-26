using Engine.Input;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Jumping off a wall: the player leaves it with no speed of their own across, facing as they did, gains speed by the
/// wall jump's own move values without having to steer, and carries on so for as long as the jump is held. The game's
/// player says when a wall has been found to jump from, and enters it. The jump's taller body is fitted as the
/// state is entered, as any taller form is.
/// </summary>
[ModOverridable]
public partial class WallJumpingState : PlayerState
{
    /// <inheritdoc/>
    public override bool MayLandStill(Player owner) => true;

    /// <summary>A throw that goes on carrying the player in this state carries them by the move values the state itself steers by.</summary>
    public override string? MovesWhenThrown => WallJumpingMoves;

    /// <inheritdoc/>
    public override FormAsked? EntersIn(Player owner) => new FormAsked(owner.FormOr(Player.Jumping), AroundMiddle: true);

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        // The player keeps the way they face and whatever dash carries them; their own speed starts from rest.
        owner.ComeToRest();
        owner.Rise(owner.LaunchSpeed(offWall: true, owner.Form));
        // The wall is behind the way they face: the looks are told of the pixel just past their body on that side.
        if (!owner.Room.TellsLooks)
            return;
        PixelRect body = owner.BodyRect;
        int wallSide = owner.Facing == Engine.Shared.Facing.Right ? body.Left - 1 : body.Left + body.Width;
        owner.Room.Signal(Engine.Looks.LookSignals.PlayerWallJumped, PixelPosition.FromWhole(wallSide, owner.Feet.Y.Whole), new Engine.Looks.WallJumpFacts(Engine.Looks.LookRect.Of(body)));
    }

    /// <summary>It lasts while the jump is held.</summary>
    /// <param name="owner">The jumping player, of whose input only the jump counts.</param>
    public override PlayerState? Asked(Player owner) => owner.Input.IsHeld(GameAction.Jump) ? this : null;

    /// <inheritdoc/>
    public override PlayerState? Unasked(Player owner) => JumpingState.Of(owner, keepsSpeed: true);

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        CutShort(owner);
        owner.StepDash(building: false);
        if (!owner.Decides(PlayerDecisions.WallJumpSteered))
        {
            // A wall jump gains speed across whether or not a direction is held.
            owner.SteerInAir(owner.Moves(WallJumpingMoves));
            if (owner.Steering == Steering.Steered)
                owner.Steering = Steering.Unsteered;
            owner.MoveAcross();
        }
        else
        {
            owner.SteerAndMoveInAir(owner.Moves(WallJumpingMoves));
        }

        return AirStance.FallAndLand(owner, this);
    }

    /// <summary>Left and right held together are read as the way behind.</summary>
    /// <param name="owner">The jumping player, whose facing says which way is behind.</param>
    public override int ReadsBothAcross(Player owner) => -Forward(owner);
}
