using Engine.Core;
using Godot;

namespace Engine.Tests.Core;

/// <summary>A filter for the picture's checks, which draws nothing.</summary>
public sealed partial class StandInFilter : PictureFilter
{
    /// <summary>Does nothing with the picture.</summary>
    /// <param name="picture">The game's picture, undrawn.</param>
    /// <param name="size">The size it would be shown at.</param>
    /// <param name="scale">How many of the window's pixels one of the game's would be.</param>
    public override void Show(Texture2D picture, Vector2I size, int scale)
    {
    }
}
