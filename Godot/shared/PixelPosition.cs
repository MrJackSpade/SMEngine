using Godot;

namespace Engine.Shared;

/// <summary>An exact place in a room: how far right of and how far below the room's top-left corner.</summary>
/// <param name="X">The distance right of the room's left edge.</param>
/// <param name="Y">The distance below the room's top edge.</param>
public readonly record struct PixelPosition(Pixels X, Pixels Y)
{
    /// <summary>The room's top-left corner.</summary>
    public static PixelPosition Origin => default;

    /// <summary>A place on a whole pixel.</summary>
    /// <param name="x">How many pixels right of the room's left edge.</param>
    /// <param name="y">How many pixels below the room's top edge.</param>
    public static PixelPosition FromWhole(int x, int y) => new(Pixels.FromWhole(x), Pixels.FromWhole(y));

    /// <summary>The place <paramref name="offset"/> away from <paramref name="position"/>.</summary>
    /// <param name="position">The place set out from.</param>
    /// <param name="offset">How far, and which way.</param>
    public static PixelPosition operator +(PixelPosition position, PixelOffset offset) =>
        new(position.X + offset.X, position.Y + offset.Y);

    /// <summary>The place <paramref name="offset"/> back from <paramref name="position"/>.</summary>
    /// <param name="position">The place set out from.</param>
    /// <param name="offset">How far, and which way, that place lies from the one given.</param>
    public static PixelPosition operator -(PixelPosition position, PixelOffset offset) =>
        new(position.X - offset.X, position.Y - offset.Y);

    /// <summary>How far, and which way, <paramref name="to"/> lies from <paramref name="from"/>.</summary>
    /// <param name="to">The place the distance ends at.</param>
    /// <param name="from">The place it is measured from.</param>
    public static PixelOffset operator -(PixelPosition to, PixelPosition from) => new(to.X - from.X, to.Y - from.Y);

    /// <summary>
    /// The place as Godot coordinates, for drawing only: the pixel it lies in. A thing is shown at its whole pixel,
    /// unless the game has things shown finely, which is the showing's to know and not the place's
    /// (<see cref="World.EntityNode.Show"/>). Nothing in gameplay reads this back.
    /// </summary>
    public Vector2 ToDisplay() => new(X.Whole, Y.Whole);
}
