using Engine.Mods;
using Engine.Shared;
using Engine.Values;
using Engine.World;

namespace Engine.Actors;

/// <summary>
/// Swinging: the player's blow, struck from where they stand, as their values give it
/// (<see cref="PlayerValues.Swing"/>). It goes through its poses, each held for its updates, and in each strikes
/// whatever can be hit in that pose's box, which lies ahead of them whichever way they face. A thing is struck once
/// in a swing. What it hurts is pushed back, where the swing pushes (<see cref="Hit.Knockback"/>), and play stops for
/// a few updates as it lands, where the swing stops it (<see cref="Room.StopBriefly"/>). The player stands where they
/// are through it, and stands again when it ends.
/// </summary>
[ModOverridable]
public partial class SwingingState : PlayerState
{
    /// <summary>What this swing has struck already.</summary>
    private readonly HashSet<IHittable> _struck = [];

    /// <summary>How many updates the pose it is in has been held.</summary>
    private int _heldFor;

    /// <summary>Which of its poses it is in, from 0.</summary>
    public virtual int Pose { get; private set; }

    /// <inheritdoc/>
    public override bool InControl => false;

    /// <inheritdoc/>
    public override bool CanAttack => false;

    /// <inheritdoc/>
    public override void Enter(Player owner) => owner.Velocity = PixelVelocity.Zero;

    /// <summary>Where a pose strikes for a player standing where <paramref name="owner"/> does, facing as they do.</summary>
    /// <param name="owner">The player.</param>
    /// <param name="pose">The pose, its box written for one facing right.</param>
    /// <returns>The box, in the room.</returns>
    public virtual PixelRect AreaOf(Player owner, SwingPoseData pose)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(pose);
        int x = owner.Position.X.Whole;
        return new PixelRect(owner.Facing == Facing.Right ? x + pose.X : x - pose.X - pose.Width, owner.Position.Y.Whole + pose.Y, pose.Width, pose.Height);
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        SwingData swing = owner.Values.Swing ?? throw new InvalidOperationException("The player swings, and their values give them no swing.");
        if (swing.Poses.Count == 0)
            return StandingState.Of(owner);
        SwingPoseData pose = swing.Poses[Pose];
        if (pose.Width > 0 && pose.Height > 0)
            Strike(owner, swing, pose);
        _heldFor++;
        if (_heldFor < pose.Updates)
            return null;
        _heldFor = 0;
        Pose++;
        return Pose < swing.Poses.Count ? null : StandingState.Of(owner);
    }

    /// <summary>Strikes what can be hit in a pose's box and has not been struck by this swing.</summary>
    /// <param name="owner">The player.</param>
    /// <param name="swing">The swing.</param>
    /// <param name="pose">The pose it is in.</param>
    protected virtual void Strike(Player owner, SwingData swing, SwingPoseData pose)
    {
        var hit = new Hit(swing.Damage, HitSide.Player, [.. swing.Kinds.Select(kind => new HitKind(kind))])
        {
            Direction = new PixelOffset(Pixels.FromWhole(owner.Facing == Facing.Right ? 1 : -1), Pixels.Zero),
            Source = owner,
            Knockback = swing.Knockback is { } speed && swing.KnockbackUpdates is { } updates ? new HitKnockback(Pixels.FromNumber(speed), updates) : null,
        };
        bool landed = false;
        foreach ((IHittable target, _, HitResult result) in owner.Room.DeliverHit(hit, AreaOf(owner, pose), from: owner, skipping: _struck))
        {
            if (result != HitResult.Ignored)
                _struck.Add(target);
            landed |= result is HitResult.Hurt or HitResult.Destroyed;
        }

        if (landed && swing.StopUpdates is { } stop && stop > 0)
            owner.Room.StopBriefly(stop);
    }
}
