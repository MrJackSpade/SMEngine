using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Held in a grip (<see cref="Grip"/>): the player goes where they are taken and cannot move themselves. Their own
/// speed is at rest while they are held, and they come out of it neither rising nor falling. A knockback waits while
/// they are held. A game whose player does more in a grip, as aiming, gives a state of its own (<see cref="Player.SeizedIn"/>).
/// </summary>
[ModOverridable]
public partial class GrippedState : PlayerState
{
    /// <inheritdoc/>
    public override bool InControl => false;

    /// <inheritdoc/>
    public override bool HoldsOffInterruptions => true;

    /// <inheritdoc/>
    public override void Enter(Player owner) => owner.Velocity = PixelVelocity.Zero;

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner) => null;

    /// <inheritdoc/>
    public override void Exit(Player owner) => owner.Drift();
}
