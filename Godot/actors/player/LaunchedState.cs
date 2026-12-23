using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Launched by a dash that was stored (<see cref="Player.StoreDash"/>): the player flies in a straight line at the
/// speed their values give (<see cref="Engine.Values.PlayerValues.StoredDashLaunchSpeed"/>), out of their control and
/// with no gravity, until something stops them; then they fall from rest.
/// </summary>
/// <param name="across">The way it flies across: 1 for right, -1 for left, 0 for neither.</param>
/// <param name="down">The way it flies up or down: -1 for up, 1 for down, 0 for neither.</param>
public class LaunchedState(int across, int down) : PlayerState
{
    /// <inheritdoc/>
    public override bool InControl => false;

    /// <inheritdoc/>
    public override void Enter(Player owner) => owner.Velocity = PixelVelocity.Zero;

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        Pixels speed = Pixels.FromNumber(owner.Values.StoredDashLaunchSpeed ?? 0);
        bool stopped = across == 0 && down == 0;
        if (across != 0)
            stopped |= owner.MoveAcrossBy(speed * across).Blocked;
        if (down != 0)
            stopped |= owner.MoveDownBy(speed * down).Blocked;
        if (!stopped)
            return null;
        owner.FallFromRest();
        return new FallingState();
    }
}
