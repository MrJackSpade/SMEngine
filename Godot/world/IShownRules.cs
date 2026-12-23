using Godot;

namespace Engine.World;

/// <summary>
/// What a game says of how one room is shown on a display larger than the camera's view (<see cref="ShownView"/>):
/// where the display stands when what it may show is smaller than itself, and which screens it alone is kept from or
/// shown. Each has a plain answer, which a room with nothing to say gives. Presentation alone: the camera, and play
/// with it, go by the room's own screens.
/// </summary>
/// <remarks>
/// A game drawn for its display has nothing to say here. A game whose rooms were drawn for a smaller screen gives a
/// room its rules through its definition (<see cref="Core.GameDefinition.ShownRulesOf"/>), and keeps them with the
/// rooms they are for.
/// </remarks>
public interface IShownRules
{
    /// <summary>Whether a display taller than the camera's view shows nothing lower than the view itself can reach.</summary>
    bool HidesBelowViewRest => false;

    /// <summary>
    /// Whether what the display shows across is read from the row of screens the middle of the camera's view is in
    /// alone, not from every row the view is in.
    /// </summary>
    bool AcrossFromMiddleRow => false;

    /// <summary>Whether a stretch narrower than the display that reaches the room's left edge is shown against the display's left edge, not in its middle.</summary>
    bool AgainstLeft => false;

    /// <summary>Whether a stretch narrower than the display that reaches the room's right edge is shown against the display's right edge, not in its middle.</summary>
    bool AgainstRight => false;

    /// <summary>Whether a stretch shorter than the display that reaches the room's bottom is shown against the display's bottom, not about its middle.</summary>
    bool AgainstBottom => false;

    /// <summary>
    /// Whether the closing of the screen at <paramref name="screen"/> (column and row) wins over another's: where an
    /// open stretch is narrower than the display and it must show a closed screen on one side or the other, it shows
    /// the side without one of these while they are closed.
    /// </summary>
    bool HasPriority(Vector2I screen) => false;

    /// <summary>
    /// Whether the screen at <paramref name="screen"/> is closed to the display alone now: the display keeps out of it
    /// as out of a screen closed to the view, but for the camera's own view in it. When it stops being so the display
    /// glides to show it, as when a screen opens.
    /// </summary>
    bool IsClosedToDisplay(Vector2I screen) => false;

    /// <summary>Whether the screen at <paramref name="screen"/> is shown to the display alone, whatever the room's own screens and the reach it is followed with say of it.</summary>
    bool IsShownToDisplay(Vector2I screen) => false;

    /// <summary>
    /// Whether the display keeps the top of the screen at <paramref name="screen"/> at its own top while the camera's
    /// view rests in it: where the camera lets its view rest lower in the screen than in the one beside it, the
    /// display then holds still as the view comes and goes.
    /// </summary>
    bool IsShownFromTop(Vector2I screen) => false;
}
