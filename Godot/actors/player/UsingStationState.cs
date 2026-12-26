using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>Standing at a station while it works: the player does not move or act until the station is done.</summary>
[ModOverridable]
public partial class UsingStationState : PlayerState
{
    /// <summary>Whether the player has turned to face out of the screen, as in a station they stand in.</summary>
    public virtual bool FacingOut { get; }

    /// <summary>At a station.</summary>
    /// <param name="facingOut">Whether the player has turned to face out of the screen.</param>
    public UsingStationState(bool facingOut = false) => FacingOut = facingOut;

    /// <inheritdoc/>
    public override bool CanAttack => false;

    /// <inheritdoc/>
    public override bool InControl => false;

    /// <summary>A station at work is not paused.</summary>
    public override bool LetsPause => false;

    /// <inheritdoc/>
    public override bool InAnothersHands => true;

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        owner.Velocity = PixelVelocity.Zero;
        if (FacingOut)
            owner.TurnToFaceOut();
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner) => null;
}
