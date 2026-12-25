using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The player's way through water drawn in depth (<see cref="RealWater"/>): a point every few pixels they go while
/// their middle is under the surface, with when they passed and how fast, by which the water's shader (<see
/// cref="WaterBody"/>) swirls behind them and lets a few bubbles rise, more the faster they went. It watches them once for
/// each update of the look clock. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed class SwimTrail
{
    /// <summary>How many points are kept, and how many pixels apart along the player's way they lie.</summary>
    private const int Most = 32, Every = 5;

    /// <summary>How many points, by their places, the shader is told together where what was left at them may show.</summary>
    private const int Eight = 8;

    /// <summary>How long what the player leaves at a point lasts, in seconds of the look clock: the water's swirling (54 updates), which outlasts the bubbles.</summary>
    private const double Lasts = 54 / 60.0;

    /// <summary>
    /// How far from a point what the player leaves there shows, in pixels: the water's swirling reaches a little over twenty as
    /// it ends, and a bubble rises less far.
    /// </summary>
    private const float Reach = 22;

    /// <summary>The shader's uniforms, each named once: a point each, and when the last is over.</summary>
    private static readonly StringName[] PointUniforms = [.. Enumerable.Range(0, Most).Select(static at => new StringName($"trail{at}"))];
    private static readonly StringName UntilUniform = "trail_until";
    private static readonly StringName[] WithinUniforms = [.. Enumerable.Range(0, Most / Eight).Select(static at => new StringName($"trail_within{at}"))];

    /// <summary>The points: where the player's middle was, when by the look clock, and how fast they went
    /// there.</summary>
    private readonly Vector4[] _points = new Vector4[Most];
    private int _next;
    private double _until = -1;

    /// <summary>Where what was left at each eight of the points may show, as the shader was last handed it; null before it first was.</summary>
    private readonly Vector4?[] _within = new Vector4?[Most / Eight];

    /// <summary>Whether the points changed since the shader was last handed them.</summary>
    private bool _changed = true;

    /// <summary>Where the player's feet were on the update before; none where they were not watched then.</summary>
    private (double X, double Y)? _feet;

    /// <summary>How far the player has gone under water since the last point.</summary>
    private double _swum;

    /// <summary>Forgets where the player was: they leave no point until they have been watched afresh.</summary>
    public void Forget() => (_feet, _swum) = (null, 0);

    /// <summary>An update of the look clock has been played: the player is followed through <paramref name="water"/> in
    /// <paramref name="room"/>.</summary>
    public void Watch(Liquid water, Room room)
    {
        PixelPosition at = room.Player.Position;
        double x = at.X.ToNumber(), y = at.Y.ToNumber(), feet = y + room.Player.BodyRect.Height / 2.0;
        (double X, double Y)? before = _feet;
        _feet = (x, feet);
        if (before is not { } were)
            return;
        double acrossBy = x - were.X, downBy = feet - were.Y, moved = Math.Sqrt(acrossBy * acrossBy + downBy * downBy);
        _swum = y > water.Surface.ToNumber() + 2 ? _swum + moved : 0;
        if (_swum < Every)
            return;
        float now = room.Session.PlaySeconds;
        _points[_next] = new Vector4((float)x, (float)y, now, (float)Math.Max(moved, 0.01));
        _next = (_next + 1) % Most;
        (_until, _changed, _swum) = (now + Lasts, true, 0);
    }

    /// <summary>The points as a look is told them, each in its place.</summary>
    public IReadOnlyList<Engine.Looks.LiquidWayPoint> Told => [.. _points.Select(static point => new Engine.Looks.LiquidWayPoint(point.X, point.Y, point.Z, point.W))];

    /// <summary>When the last of what the player left at the points is over, by the look clock in seconds; -1 where
    /// none has been laid.</summary>
    public double Until => _until;

    /// <summary>
    /// A frame that draws the water by <paramref name="look"/> at <paramref name="now"/> by the look clock is settled: its
    /// shader is handed the points, where they changed, and where what was left at each eight of them may show, where that did.
    /// </summary>
    public void Settle(ShaderMaterial look, float now)
    {
        for (int at = 0; at < _within.Length; at++)
        {
            Vector4 within = Within(at * Eight, now);
            if (_within[at] == within)
                continue;
            look.SetShaderParameter(WithinUniforms[at], within);
            _within[at] = within;
        }

        if (!_changed)
            return;
        for (int at = 0; at < Most; at++)
            look.SetShaderParameter(PointUniforms[at], _points[at]);
        look.SetShaderParameter(UntilUniform, (float)_until);
        _changed = false;
    }

    /// <summary>
    /// Where what was left at the eight points from the place <paramref name="from"/> on may show at <paramref name="now"/>, in
    /// the room's pixels (left, top, right, bottom): about those not over, an update more given to each; nowhere where all are.
    /// </summary>
    private Vector4 Within(int from, float now)
    {
        Vector4? within = null;
        for (int at = from; at < from + Eight; at++)
        {
            Vector4 point = _points[at];
            if (point.W <= 0 || now < point.Z || now - point.Z > Lasts + 1 / 60.0)
                continue;
            Vector4 all = within ?? new Vector4(point.X, point.Y, point.X, point.Y);
            within = new Vector4(Math.Min(all.X, point.X), Math.Min(all.Y, point.Y), Math.Max(all.Z, point.X), Math.Max(all.W, point.Y));
        }

        return within is { } shown ? shown + new Vector4(-Reach, -Reach, Reach, Reach) : Vector4.Zero;
    }
}
