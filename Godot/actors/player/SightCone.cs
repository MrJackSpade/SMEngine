using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// A cone of sight from an eye: it opens wider each update it is held open, up to its widest, and is turned up and
/// down between its limits. It says what it sees (<see cref="Sees"/>) and the box it lies in
/// (<see cref="BoundsWithin"/>), by which what draws it shows the room as sight sees it
/// (<see cref="Engine.World.Terrain.DrawSeen"/>) clipped to the cone. Its angles are in radians; its way is counted
/// from level ahead, more than nothing for down.
/// </summary>
/// <param name="widest">Half its width when it is fully open.</param>
/// <param name="opensBy">How much of half its width it opens each update.</param>
/// <param name="highest">The furthest up it turns, nothing or less.</param>
/// <param name="lowest">The furthest down it turns, nothing or more.</param>
public sealed class SightCone(double widest, double opensBy, double highest, double lowest)
{
    /// <summary>Half its width now; nothing while it is shut.</summary>
    public double HalfWidth { get; private set; }

    /// <summary>The way it looks, from level ahead, more than nothing for down.</summary>
    public double Way { get; private set; }

    /// <summary>Whether it is open at all.</summary>
    public bool IsOpen => HalfWidth > 0;

    /// <summary>Opens it a little wider, up to its widest.</summary>
    public void Open() => HalfWidth = Math.Min(widest, HalfWidth + opensBy);

    /// <summary>Shuts it, looking level ahead again.</summary>
    public void Shut() => (HalfWidth, Way) = (0, 0);

    /// <summary>Turns it, as far as its limits.</summary>
    /// <param name="by">How far, more than nothing for down.</param>
    public void Turn(double by) => Way = Math.Clamp(Way + by, highest, lowest);

    /// <summary>Whether it sees <paramref name="point"/>, however far off, from <paramref name="eye"/> facing <paramref name="facing"/>.</summary>
    /// <param name="eye">Where it looks from, in the room.</param>
    /// <param name="facing">The way ahead.</param>
    /// <param name="point">The point asked about, in the room.</param>
    public bool Sees(PixelPosition eye, Facing facing, PixelPosition point)
    {
        if (!IsOpen)
            return false;
        double ahead = (point.X.Whole - eye.X.Whole) * (facing == Facing.Right ? 1 : -1), down = point.Y.Whole - eye.Y.Whole;
        return (ahead == 0 && down == 0) || Math.Abs(Math.Atan2(down, ahead) - Way) <= HalfWidth;
    }

    /// <summary>The box the cone lies in as far as <paramref name="reach"/> from <paramref name="eye"/>: what sight can fall on is within it.</summary>
    /// <param name="eye">Where it looks from, in the room.</param>
    /// <param name="facing">The way ahead.</param>
    /// <param name="reach">How far it is drawn, in pixels.</param>
    public PixelRect BoundsWithin(PixelPosition eye, Facing facing, int reach)
    {
        int side = facing == Facing.Right ? 1 : -1;
        (double X, double Y)[] corners =
        [
            (0, 0),
            (Math.Cos(Way - HalfWidth) * reach * side, Math.Sin(Way - HalfWidth) * reach),
            (Math.Cos(Way + HalfWidth) * reach * side, Math.Sin(Way + HalfWidth) * reach),
        ];
        int left = (int)Math.Floor(corners.Min(corner => corner.X)), right = (int)Math.Ceiling(corners.Max(corner => corner.X));
        int top = (int)Math.Floor(corners.Min(corner => corner.Y)), bottom = (int)Math.Ceiling(corners.Max(corner => corner.Y));
        return new PixelRect(eye.X.Whole + left, eye.Y.Whole + top, right - left, bottom - top);
    }
}
