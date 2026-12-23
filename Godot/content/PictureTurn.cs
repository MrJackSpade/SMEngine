using Godot;

namespace Engine.Content;

/// <summary>
/// How a picture is turned over or around (#4749), as flags done in this order: its rows and columns swapped, then
/// flipped top for bottom, then flipped left for right. Their eight mixes are every chain of flips and rotations: a
/// quarter clockwise is <see cref="SwapAxes"/> and <see cref="FlipX"/>, a quarter anticlockwise <see cref="SwapAxes"/>
/// and <see cref="FlipY"/>, half round both flips. A picture is stored once for all its turns, and each name is listed
/// with the turn that makes what it shows from the file, as its number (<see cref="PictureNames"/>), which the library
/// turns it by as it reads it.
/// </summary>
[Flags]
public enum PictureTurn
{
    /// <summary>As it is.</summary>
    None = 0,

    /// <summary>Flipped left for right.</summary>
    FlipX = 1,

    /// <summary>Flipped top for bottom.</summary>
    FlipY = 2,

    /// <summary>Its rows made its columns: flipped over the diagonal from its top left corner.</summary>
    SwapAxes = 4,
}

/// <summary>Turning by a <see cref="PictureTurn"/>.</summary>
public static class PictureTurns
{
    /// <summary>Every flag a turn holds.</summary>
    public const PictureTurn Every = PictureTurn.SwapAxes | PictureTurn.FlipY | PictureTurn.FlipX;

    /// <summary>Turns <paramref name="image"/>, in place, by <paramref name="turn"/>.</summary>
    /// <param name="image">The picture, whose width and height change places where its axes are swapped.</param>
    /// <param name="turn">The turn; a flag there is not is an error.</param>
    public static void Turn(Image image, PictureTurn turn)
    {
        if ((turn & ~Every) != 0)
            throw new ArgumentOutOfRangeException(nameof(turn), turn, "No such turn.");
        if (turn.HasFlag(PictureTurn.SwapAxes))
        {
            // A quarter clockwise lays its left column along the top, its bottom row first; flipped, the top row first.
            image.Rotate90(ClockDirection.Clockwise);
            image.FlipX();
        }

        if (turn.HasFlag(PictureTurn.FlipY))
            image.FlipY();
        if (turn.HasFlag(PictureTurn.FlipX))
            image.FlipX();
    }

    /// <summary>
    /// What a turn does to a place, as where its across and its down each go: across to <c>AcrossX</c> across and
    /// <c>AcrossY</c> down, down to <c>DownX</c> across and <c>DownY</c> down, each 0, 1 or -1.
    /// </summary>
    /// <param name="turn">The turn.</param>
    private static (int AcrossX, int AcrossY, int DownX, int DownY) WaysOf(PictureTurn turn)
    {
        if ((turn & ~Every) != 0)
            throw new ArgumentOutOfRangeException(nameof(turn), turn, "No such turn.");
        (int acrossX, int acrossY, int downX, int downY) = turn.HasFlag(PictureTurn.SwapAxes) ? (0, 1, 1, 0) : (1, 0, 0, 1);
        if (turn.HasFlag(PictureTurn.FlipY))
            (acrossY, downY) = (-acrossY, -downY);
        if (turn.HasFlag(PictureTurn.FlipX))
            (acrossX, downX) = (-acrossX, -downX);
        return (acrossX, acrossY, downX, downY);
    }

    /// <summary>
    /// What draws a picture of <paramref name="size"/> turned by <paramref name="turn"/> in itself, its corner staying
    /// where it is: the transform to draw the picture as it is under.
    /// </summary>
    /// <param name="turn">The turn.</param>
    /// <param name="size">The picture's size as it is, before it is turned.</param>
    public static Transform2D Within(PictureTurn turn, Vector2I size)
    {
        (int acrossX, int acrossY, int downX, int downY) = WaysOf(turn);
        Vector2 across = new Vector2(acrossX, acrossY) * size.X, down = new Vector2(downX, downY) * size.Y;
        // What is sent left of, or above, the corner is brought back by as far as it reaches.
        var corner = new Vector2(-Math.Min(0, Math.Min(across.X, down.X)), -Math.Min(0, Math.Min(across.Y, down.Y)));
        return new Transform2D(new Vector2(acrossX, acrossY), new Vector2(downX, downY), corner);
    }

    /// <summary>
    /// The pixel of a picture of <paramref name="size"/> that is drawn at <paramref name="drawn"/> once the picture is
    /// turned by <paramref name="turn"/> in itself (<see cref="Within"/>).
    /// </summary>
    /// <param name="turn">The turn.</param>
    /// <param name="drawn">A pixel of the picture as it is drawn, from its corner.</param>
    /// <param name="size">The picture's size as it is, before it is turned.</param>
    public static Vector2I SourceOf(PictureTurn turn, Vector2I drawn, Vector2I size)
    {
        Vector2 from = Within(turn, size).AffineInverse() * (new Vector2(drawn.X, drawn.Y) + new Vector2(0.5f, 0.5f));
        return new Vector2I(Mathf.FloorToInt(from.X), Mathf.FloorToInt(from.Y));
    }

    /// <summary>The one turn that does what <paramref name="first"/> and then <paramref name="second"/> do.</summary>
    /// <param name="first">The turn done first.</param>
    /// <param name="second">The turn done to what the first leaves.</param>
    public static PictureTurn Then(PictureTurn first, PictureTurn second)
    {
        (int ax, int ay, int dx, int dy) = WaysOf(first);
        (int bx, int by, int ex, int ey) = WaysOf(second);
        // Where across and down go under both: the second's done to where the first sends each.
        (int acrossX, int acrossY) = (ax * bx + ay * ex, ax * by + ay * ey);
        (int downX, int downY) = (dx * bx + dy * ex, dx * by + dy * ey);
        bool swaps = acrossX == 0;
        PictureTurn both = swaps ? PictureTurn.SwapAxes : PictureTurn.None;
        // With its axes swapped, what was down lies across and what was across lies down.
        if ((swaps ? downX : acrossX) < 0)
            both |= PictureTurn.FlipX;
        if ((swaps ? acrossY : downY) < 0)
            both |= PictureTurn.FlipY;
        return both;
    }

    /// <summary>
    /// Where <paramref name="place"/> lies once everything is turned by <paramref name="turn"/> about the place all is
    /// measured from: a picture's rectangle turned about the origin of what shows it.
    /// </summary>
    /// <param name="turn">The turn.</param>
    /// <param name="place">A rectangle, in whole pixels, from that origin.</param>
    public static Rect2I About(PictureTurn turn, Rect2I place)
    {
        (int acrossX, int acrossY, int downX, int downY) = WaysOf(turn);
        Vector2I To(Vector2I point) => new(point.X * acrossX + point.Y * downX, point.X * acrossY + point.Y * downY);
        Vector2I one = To(place.Position), other = To(place.End);
        var corner = new Vector2I(Math.Min(one.X, other.X), Math.Min(one.Y, other.Y));
        return new Rect2I(corner, new Vector2I(Math.Abs(one.X - other.X), Math.Abs(one.Y - other.Y)));
    }
}
