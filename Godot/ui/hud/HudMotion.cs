using Godot;

namespace Engine.Ui;

/// <summary>
/// How the HUD moves with the player, in whole pixels of the game. It rests whenever they keep on as they are: a change
/// in their movement (setting off, stopping, a jump, its top, a fall) nudges it up to two pixels against the change,
/// and it settles back within a quarter second; landing sinks it as far as they fell fast, and a hit shakes it.
/// </summary>
internal sealed class HudMotion
{
    /// <summary>How far the player moves in an update at most, in pixels: further than their fastest move, it is a door
    /// that moved them, and no movement to follow.</summary>
    private const double Followed = 48;

    /// <summary>How far a change in the player's movement nudges it at most, and how fast a landing sinks it at most,
    /// in pixels.</summary>
    private const double Nudged = 2, Sinks = 2.2;

    /// <summary>How many updates a hit shakes it for.</summary>
    private const int ShakeUpdates = 12;

    private double _atX, _atY, _speedX, _speedY, _movingX, _movingY, _settledX, _settledY;
    private Vector2I? _last;
    private bool _wasOnGround = true;
    private int _shake, _updates;

    /// <summary>One update on, the player at <paramref name="place"/>, on the ground or not, and hit in it or not.
    /// Gives how far the HUD lies from its place.</summary>
    public Vector2I Step(Vector2I place, bool onGround, bool hit)
    {
        _updates++;
        Vector2I moved = place - (_last ?? place);
        _last = place;
        if (Math.Sqrt((double)moved.X * moved.X + (double)moved.Y * moved.Y) > Followed)
            moved = Vector2I.Zero;
        _movingX += (moved.X - _movingX) * 0.35;
        _movingY += (moved.Y - _movingY) * 0.35;
        _settledX += (_movingX - _settledX) * 0.08;
        _settledY += (_movingY - _settledY) * 0.08;

        double toX = Math.Clamp(-(_movingX - _settledX) * 0.8, -Nudged, Nudged), toY = Math.Clamp(-(_movingY - _settledY) * 0.5, -Nudged, Nudged);
        if (onGround && !_wasOnGround)
            _speedY += Math.Min(Sinks, Math.Max(0, _movingY) * 0.5 + 0.5);
        _wasOnGround = onGround;
        if (hit)
            _shake = ShakeUpdates;
        _speedX = (_speedX + (toX - _atX) * 0.22) * 0.6;
        _speedY = (_speedY + (toY - _atY) * 0.22) * 0.6;
        _atX += _speedX;
        _atY += _speedY;
        double shownX = _atX;
        if (_shake > 0)
        {
            _shake--;
            shownX += (_updates % 4 < 2 ? 1 : -1) * Math.Ceiling(_shake / 6.0);
        }

        return new Vector2I(Whole(shownX), Whole(_atY));
    }

    /// <summary>How far a part of the HUD lies from its place where the HUD does by <paramref name="moved"/>, <paramref name="near"/> times as far.</summary>
    public static Vector2I At(Vector2I moved, double near) => new(Whole(moved.X * near), Whole(moved.Y * near));

    /// <summary>To the nearest whole pixel, a half going away from nought.</summary>
    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
