using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Jumping in arcs away from a surface and back to it: off a floor and down again, or off a ceiling and up again. The
/// mover leaps the way it faces with a set speed across, slows as it goes, turns back at the top of the hop or on
/// meeting something, and speeds up until it lands. How fast it rises and falls comes from gravity, or, when a speed
/// curve is given, from the curve.
/// </summary>
public sealed class Hop
{
    /// <summary>How far it travels across each update of a hop.</summary>
    public Pixels AcrossSpeed { get; set; } = Pixels.FromWhole(1);

    /// <summary>The speed away from its surface a hop starts with, when no curve is given.</summary>
    public Pixels UpSpeed { get; set; } = Pixels.FromWhole(3);

    /// <summary>The speed toward its surface gained each update, when no curve is given.</summary>
    public Pixels Gravity { get; set; } = Pixels.FromParts(0, Pixels.FractionsPerPixel / 8);

    /// <summary>The curve the hop's speeds away from and back to its surface come from; null for a hop under gravity.</summary>
    public SpeedCurve? Curve { get; set; }

    /// <summary>With a curve: how far along it the hop moves each update, in 256ths of a mark.</summary>
    public int CurveStep { get; set; } = SpeedCurve.PartsPerMark;

    /// <summary>With a curve: the furthest place along it the fall back reaches, in 256ths of a mark.</summary>
    public int FastestPlace { get; set; } = 64 * SpeedCurve.PartsPerMark;

    /// <summary>
    /// How its moves are tried against what stands in their way: every pixel of the way, so that nothing thin is
    /// passed, unless the game has them tried only where they end.
    /// </summary>
    public WayTried Tries { get; set; } = WayTried.EveryPixel;

    /// <summary>Whether the surface it hops from is above it: a ceiling.</summary>
    public bool FromCeiling { get; set; }

    /// <summary>How many updates it waits on its surface between hops.</summary>
    public int WaitUpdates { get; set; } = 30;

    /// <summary>
    /// Whether it hops by itself when its wait is over. One that does not stays on its surface until it is launched
    /// (<see cref="Launch(IMoves, Pixels)"/>, <see cref="Launch(IMoves, PixelVelocity)"/>): its owner chooses when, and
    /// how high or how fast.
    /// </summary>
    public bool LaunchesItself { get; set; } = true;

    /// <summary>What a hop along a curve does on meeting something on its way out.</summary>
    public HopMeeting OnMeeting { get; set; } = HopMeeting.TurnsBack;

    /// <summary>The updates left before the next hop.</summary>
    private Countdown _wait = Countdown.Over;

    /// <summary>With a curve: where along it the hop is, in 256ths of a mark, whose speed is its next update's.</summary>
    private int _place;

    /// <summary>Whether the hop has turned back toward the surface it left.</summary>
    private bool _returning;

    /// <summary>Whether it is away from its surface.</summary>
    public bool IsInAir { get; private set; }

    /// <summary>
    /// Starts a hop now, the way the mover faces. With a curve, <paramref name="height"/> is how far from its surface
    /// the hop carries it.
    /// </summary>
    /// <param name="mover">What hops; under gravity its speed is set here, and along a curve it is left alone.</param>
    /// <param name="height">How far from the surface it goes, in pixels; not used by a hop under gravity.</param>
    public void Launch(IMoves mover, Pixels height)
    {
        IsInAir = true;
        _returning = false;
        if (Curve is not null)
            _place = Curve.PlaceForClimb(height, CurveStep);
        else
            mover.Velocity = new PixelVelocity(mover.Facing.Toward(AcrossSpeed), FromCeiling ? UpSpeed : -UpSpeed);
    }

    /// <summary>
    /// Starts a hop under gravity now with <paramref name="speed"/>, whatever way the mover faces: for an owner that
    /// chooses each hop's speeds itself. A hop along a curve is launched by its height.
    /// </summary>
    /// <exception cref="InvalidOperationException">The hop goes along a curve.</exception>
    public void Launch(IMoves mover, PixelVelocity speed)
    {
        if (Curve is not null)
            throw new InvalidOperationException("A hop along a curve is launched by its height, not by a speed.");
        IsInAir = true;
        _returning = false;
        mover.Velocity = speed;
    }

    /// <summary>Moves <paramref name="mover"/> for one update: waiting on its surface, or hopping.</summary>
    /// <param name="mover">What hops, by its moving body, in its room.</param>
    /// <returns>What it met on this update, and whether it landed.</returns>
    public MoveReport Step(IMoves mover)
    {
        Mover room = mover.Room.Mover;
        Collider body = mover.MovingBody;
        if (!IsInAir)
        {
            _wait = _wait.Stepped();
            if (_wait.IsRunning || !LaunchesItself)
                return MoveReport.Nothing;
            Launch(mover, UpSpeed);
        }

        return Curve is null ? StepUnderGravity(mover, room, body) : StepAlongCurve(mover, room, body, Curve);
    }

    /// <summary>Moves one update of a hop whose speeds come from a curve.</summary>
    /// <param name="mover">What hops, whose facing is turned about by whatever it meets away from its surface.</param>
    /// <param name="room">What moves things through the room's terrain.</param>
    /// <param name="body">The collider it is moved by.</param>
    /// <param name="curve">Where its speeds away from and back to its surface come from.</param>
    /// <returns>What it met on this update, and whether it landed.</returns>
    private MoveReport StepAlongCurve(IMoves mover, Mover room, Collider body, SpeedCurve curve)
    {
        // Tried only where it ends (Tries), each move goes by the edge it leads with: a hopper the room sets a little
        // way into the surface it hangs from or stands on moves away from it freely, and lands flush against it. Sloped
        // ground that holds things up by their middle is met going up or down under the hopper's middle alone, where
        // it comes to rest against it, and is no part of a move across.
        MoveOptions upOrDown = MoveOptions.AmongBlocks with
        {
            Tries = Tries, Slopes = SlopeTreatment.ClimbUnderMiddle, RestsAgainstSlopes = true,
        };
        MoveOptions across = upOrDown with { Slopes = SlopeTreatment.IgnoreMiddleHeld };
        int away = FromCeiling ? 1 : -1;
        Pixels speed = curve.SpeedAt(_place);
        if (!_returning)
        {
            if (room.MoveDown(body, speed * away, upOrDown).Blocked)
            {
                // Meeting something on the way out turns the hop back, and it does not move across in that update.
                Meet(mover);
                return new MoveReport(false, FromCeiling, !FromCeiling, false, false);
            }

            if (room.MoveAcross(body, mover.Facing.Toward(AcrossSpeed), across).Blocked)
            {
                Meet(mover);
                return new MoveReport(true, false, false, false, false);
            }

            _place -= CurveStep;
            if (_place < 0)
            {
                _place = 0;
                _returning = true;
            }

            return MoveReport.Nothing;
        }

        if (room.MoveDown(body, speed * -away, upOrDown).Blocked)
        {
            IsInAir = false;
            _wait = Countdown.Of(WaitUpdates);
            return new MoveReport(false, !FromCeiling, FromCeiling, false, true);
        }

        bool hitWall = room.MoveAcross(body, mover.Facing.Toward(AcrossSpeed), across).Blocked;
        if (hitWall)
            mover.Facing = mover.Facing.Opposite();
        _place = Math.Min(_place + CurveStep, FastestPlace);
        return new MoveReport(hitWall, false, false, false, false);
    }

    /// <summary>What meeting something on the way out does to a hop along a curve (<see cref="OnMeeting"/>).</summary>
    private void Meet(IMoves mover)
    {
        if (OnMeeting == HopMeeting.GoesOn)
            return;
        if (OnMeeting == HopMeeting.TurnsBack)
            mover.Facing = mover.Facing.Opposite();
        _returning = true;
    }

    /// <summary>Moves one update of a hop under gravity.</summary>
    /// <param name="mover">What hops, whose speed is what gravity acts on.</param>
    /// <param name="room">What moves things through the room's terrain.</param>
    /// <param name="body">The collider it is moved by.</param>
    /// <returns>What it met on this update, and whether it landed.</returns>
    private MoveReport StepUnderGravity(IMoves mover, Mover room, Collider body)
    {
        // Tried as a hop along a curve is.
        MoveOptions air = MoveOptions.AmongBlocks with { Tries = Tries, Slopes = SlopeTreatment.Wall };
        bool hitWall = room.MoveAcross(body, mover.Velocity.X, air).Blocked;
        if (hitWall)
            mover.Velocity = mover.Velocity.WithX(Pixels.Zero);
        bool towardSurface = FromCeiling ? mover.Velocity.Y.IsNegative : !mover.Velocity.Y.IsNegative;
        bool stopped = room.MoveDown(body, mover.Velocity.Y, air).Blocked;
        mover.Velocity = mover.Velocity.WithY(mover.Velocity.Y + (FromCeiling ? -Gravity : Gravity));
        _returning = towardSurface;
        if (!stopped)
            return new MoveReport(hitWall, false, false, false, false);
        if (!towardSurface)
        {
            mover.Velocity = mover.Velocity.WithY(Pixels.Zero);
            return new MoveReport(hitWall, FromCeiling, !FromCeiling, false, false);
        }

        IsInAir = false;
        mover.Velocity = PixelVelocity.Zero;
        _wait = Countdown.Of(WaitUpdates);
        return new MoveReport(hitWall, !FromCeiling, FromCeiling, false, true);
    }
}

/// <summary>What a <see cref="Hop"/> along a curve does on meeting something on its way out.</summary>
public enum HopMeeting
{
    /// <summary>It turns to face the other way and starts back to its surface.</summary>
    TurnsBack,

    /// <summary>It starts back to its surface, facing as it did.</summary>
    FallsBack,

    /// <summary>It goes on with its hop, stopped only for that update.</summary>
    GoesOn,
}
