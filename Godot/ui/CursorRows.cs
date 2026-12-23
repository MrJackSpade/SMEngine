using Godot;

namespace Engine.Ui;

/// <summary>
/// The rows of a page laid out one above another across the whole screen,
/// each where its cursor stands down the page. The row the pointer is on is the one whose cursor's place it is nearest
/// down the page: within half the room to the row above and to the row below, the first and the last reaching as far
/// past their cursors as they reach toward the row beside them.
/// </summary>
public static class CursorRows
{
    /// <summary>
    /// The row the pointer is on, standing at <paramref name="at"/> in the coordinates the page lays its rows out in, of
    /// the rows whose cursors stand <paramref name="rowsDown"/> down the page, top to bottom; none when it is on none, has
    /// not been seen, or is off the screen either side.
    /// </summary>
    /// <param name="at">Where the pointer is; null when it has not been seen.</param>
    /// <param name="rowsDown">How far down the page each row's cursor stands, in the screen's pixels, two rows at least.</param>
    /// <param name="screenWidth">How wide the screen the rows lie across is, in its pixels.</param>
    /// <returns>The row, the first being 0; null for none.</returns>
    /// <exception cref="ArgumentException">There are fewer than two rows, or they are not given top to bottom.</exception>
    public static int? At(Vector2? at, IReadOnlyList<int> rowsDown, int screenWidth)
    {
        ArgumentNullException.ThrowIfNull(rowsDown);
        if (rowsDown.Count < 2)
            throw new ArgumentException("A page's rows are found between two or more of them.", nameof(rowsDown));
        for (int row = 1; row < rowsDown.Count; row++)
        {
            if (rowsDown[row] <= rowsDown[row - 1])
                throw new ArgumentException($"The rows are not given top to bottom: row {row + 1} stands at {rowsDown[row]}, above row {row}'s {rowsDown[row - 1]}.", nameof(rowsDown));
        }

        if (at is not { } on || on.X < 0 || on.X >= screenWidth)
            return null;
        for (int row = 0; row < rowsDown.Count; row++)
        {
            float above = (rowsDown[row > 0 ? row : 1] - rowsDown[row > 0 ? row - 1 : 0]) / 2f;
            float below = (rowsDown[row < rowsDown.Count - 1 ? row + 1 : row] - rowsDown[row < rowsDown.Count - 1 ? row : row - 1]) / 2f;
            if (on.Y >= rowsDown[row] - above && on.Y < rowsDown[row] + below)
                return row;
        }

        return null;
    }

    /// <summary>
    /// Flashes row <paramref name="row"/> of the rows whose cursors stand <paramref name="rowsDown"/> down the page, across
    /// the screen, on <paramref name="layout"/>, which lays them out: a tap's showing that it was taken.
    /// </summary>
    /// <param name="layout">The node the page's rows are laid on, which the flash is added over.</param>
    /// <param name="rowsDown">How far down the page each row's cursor stands, top to bottom, two rows at least.</param>
    /// <param name="row">Which of them was tapped, the first being 0.</param>
    /// <param name="screenWidth">How wide the screen the rows lie across is, in its pixels.</param>
    public static void Flash(Node layout, IReadOnlyList<int> rowsDown, int row, int screenWidth)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rowsDown);
        float above = (rowsDown[row > 0 ? row : 1] - rowsDown[row > 0 ? row - 1 : 0]) / 2f;
        float below = (rowsDown[row < rowsDown.Count - 1 ? row + 1 : row] - rowsDown[row < rowsDown.Count - 1 ? row : row - 1]) / 2f;
        TapFlash.Over(layout, new Rect2(0, rowsDown[row] - above, screenWidth, above + below));
    }
}
