using Engine.Mods;
using Godot;

namespace Engine.Looks;

/// <summary>
/// The pause screen's map page as a look of it sees it (#5932): which area's map it shows, how large a cell is and how far it is
/// zoomed, and where on the page the corner of a cell of an area's own map lies now, as the map is scrolled, so that a look may
/// mark a place on it, as where another player is. A cell is named as the map a look of a room sees names it
/// (<c>seen_map:player_column</c>, <c>player_row</c>); nothing is changed.
/// </summary>
/// <param name="area">The area whose map the page shows.</param>
/// <param name="cell">How many of the page's pixels a cell takes across and down, at a zoom of one.</param>
/// <param name="zoom">How far the map is zoomed now.</param>
/// <param name="placeOf">Where on the page the corner of a cell of an area's own map lies now, by the area, the column and the row.</param>
[ModKind("seen_pause_map", ForLooks = true)]
public sealed partial class SeenPauseMap(string area, int cell, Func<float> zoom, Func<string, int, int, Vector2> placeOf)
{
    /// <summary>The area whose map the page shows, by its name.</summary>
    [ForMods]
    private string Area => area;

    /// <summary>How many of the page's pixels a cell takes across and down, at a zoom of one.</summary>
    [ForMods]
    private int Cell => cell;

    /// <summary>How far the map is zoomed: 1 as it begins.</summary>
    [ForMods]
    private double Zoom => zoom();

    /// <summary>How far across the page the corner of a cell of an area's own map lies now.</summary>
    /// <param name="ofArea">The area, by its name.</param>
    /// <param name="column">The cell's column on that area's own map, as a look of a room is given it.</param>
    /// <param name="row">The cell's row there.</param>
    /// <returns>How far across, in the page's pixels.</returns>
    [ForMods]
    private double AcrossOf(string ofArea, int column, int row) => placeOf(ofArea, column, row).X;

    /// <summary>How far down the page the corner of a cell of an area's own map lies now.</summary>
    /// <param name="ofArea">The area, by its name.</param>
    /// <param name="column">The cell's column on that area's own map, as a look of a room is given it.</param>
    /// <param name="row">The cell's row there.</param>
    /// <returns>How far down, in the page's pixels.</returns>
    [ForMods]
    private double DownOf(string ofArea, int column, int row) => placeOf(ofArea, column, row).Y;
}
