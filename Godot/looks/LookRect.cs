using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>A rectangle of a room, as a look sees it (#5311): its top left corner and its size, in the room's pixels.</summary>
/// <param name="X">How far across the room its left edge is.</param>
/// <param name="Y">How far down the room its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
[ModRecord("rect")]
public sealed record LookRect(double X, double Y, double Width, double Height)
{
    /// <summary>The rectangle <paramref name="rect"/> is.</summary>
    /// <param name="rect">The rectangle, in the room's whole pixels.</param>
    public static LookRect Of(PixelRect rect) => new(rect.Left, rect.Top, rect.Width, rect.Height);
}
