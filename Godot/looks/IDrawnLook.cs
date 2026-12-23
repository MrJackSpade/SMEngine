namespace Engine.Looks;

/// <summary>
/// A look that draws (#5311): once for each frame shown, before what takes the game's place is settled, and then told how the
/// frame has settled for it. It writes what it shows of itself only as that changes from the frame before, never twice in a
/// frame, so that a look that stays as it was costs a frame nothing.
/// </summary>
public interface IDrawnLook : ILook
{
    /// <summary>A frame is about to be shown, and the look is shown: it draws, given <paramref name="frame"/>.</summary>
    /// <param name="frame">What every look of the room is given as the frame is drawn.</param>
    void DrawLook(in LookFrame frame);

    /// <summary>
    /// The frame is settled, whether the look is shown (<paramref name="shown"/>), and what its functions were called for in it:
    /// it shows or hides itself as that says, where that is other than it was.
    /// </summary>
    /// <param name="shown">What <see cref="ILook.IsShown"/> answered as the frame began.</param>
    void SettleLook(bool shown);
}
