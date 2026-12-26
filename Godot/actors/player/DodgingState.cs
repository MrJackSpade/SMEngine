using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Dodging: a short burst straight ahead, at the speed and for the updates the player's values give
/// (<see cref="Engine.Values.PlayerValues.DodgeSpeed"/>, <see cref="Engine.Values.PlayerValues.DodgeUpdates"/>), out of
/// their control and with no gravity, during which no hit lands on them (<see cref="IUntouchable"/>). It ends when its
/// time is up or something stops it; then they fall from rest, which on a floor is to stand.
/// </summary>
[ModOverridable]
public partial class DodgingState : PlayerState, IUntouchable
{
    /// <summary>The way it goes: 1 for right, -1 for left.</summary>
    private readonly int _across;

    /// <summary>A dodge.</summary>
    /// <param name="across">The way it goes: 1 for right, -1 for left.</param>
    public DodgingState(int across) => _across = across;

    /// <summary>How many updates it has moved.</summary>
    private int _moved;

    /// <inheritdoc/>
    public override bool InControl => false;

    /// <inheritdoc/>
    public override bool CanAttack => false;

    /// <inheritdoc/>
    public override void Enter(Player owner) => owner.Velocity = PixelVelocity.Zero;

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        bool blocked = owner.MoveAcrossBy(Pixels.FromNumber(owner.Values.DodgeSpeed ?? 0) * _across).Blocked;
        _moved++;
        if (!blocked && _moved < (owner.Values.DodgeUpdates ?? 0))
            return null;
        owner.FallFromRest();
        return FallingState.Of(owner);
    }
}
